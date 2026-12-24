using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Data.SQLite;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    internal sealed class SettlementSession
    {
        internal Invoice Invoice;
        internal string Revision;
    }

    internal static class PaymentSettlementService
    {
        internal static SettlementSession Load(string uid)
        {
            UserSecurityService.Demand(AppPermission.ViewInvoices);
            string before;
            using(var c=Database.Open()) before=Snapshot(c,null,uid);
            var invoice=Database.LoadInvoiceByUid(uid);
            using(var c=Database.Open())
                if(before!=Snapshot(c,null,uid))throw new InvalidOperationException("پرداخت‌ها همزمان تغییر کرده‌اند؛ پنل را دوباره باز کنید.");
            if(invoice==null || invoice.Status=="پیش‌نویس")throw new InvalidOperationException("برای پیش‌نویس از جدول پرداخت‌های فرم استفاده کنید.");
            return new SettlementSession {Invoice=invoice,Revision=before};
        }

        internal static string Save(SettlementSession session)
        {
            UserSecurityService.Demand(AppPermission.ViewInvoices);
            UserSecurityService.Demand(AppPermission.ManagePayments);
            if (session?.Invoice == null) throw new ArgumentNullException(nameof(session));
            foreach(var payment in session.Invoice.Payments)payment.Validate();
            string backup=DatabaseBackupService.CreateBackup();
            using(var c=Database.Open())
            using(var tx=c.BeginTransaction(IsolationLevel.Serializable))
            {
                string before=Snapshot(c,tx,session.Invoice.Uid);
                if(before!=session.Revision)throw new InvalidOperationException("سند یا پرداخت‌ها از زمان بازشدن پنل تغییر کرده‌اند؛ پنل را دوباره باز کنید. چیزی ذخیره نشد.");
                var previousEvidenceKeys=new HashSet<string>(StringComparer.Ordinal);
                using(var q=c.CreateCommand())
                {
                    q.Transaction=tx;q.CommandText="SELECT EvidenceKey FROM Payments WHERE InvoiceUid=@uid";q.Parameters.AddWithValue("@uid",session.Invoice.Uid);
                    using(var r=q.ExecuteReader())while(r.Read())if(!r.IsDBNull(0)&&!string.IsNullOrWhiteSpace(r.GetString(0)))previousEvidenceKeys.Add(r.GetString(0));
                }
                using(var q=c.CreateCommand())
                {
                    q.Transaction=tx;q.CommandText="DELETE FROM Payments WHERE InvoiceUid=@uid";q.Parameters.AddWithValue("@uid",session.Invoice.Uid);q.ExecuteNonQuery();
                }
                var retainedEvidenceKeys=new HashSet<string>(StringComparer.Ordinal);
                foreach(var payment in session.Invoice.Payments)
                using(var q=c.CreateCommand())
                {
                    q.Transaction=tx;
                    if(string.IsNullOrWhiteSpace(payment.EvidenceKey))payment.EvidenceKey=Guid.NewGuid().ToString("N");
                    retainedEvidenceKeys.Add(payment.EvidenceKey);
                    q.CommandText=@"INSERT INTO Payments(InvoiceUid,Method,Amount,AmountExact,PaymentDate,Bank,TrackingCode,ChequeNumber,DueDate,Notes,ConfirmationState,EvidenceKey)
VALUES(@uid,@method,@amount,@exact,@paid,@bank,@tracking,@cheque,@due,@notes,@state,@evidenceKey)";
                    q.Parameters.AddWithValue("@uid",session.Invoice.Uid);q.Parameters.AddWithValue("@method",payment.Method);
                    q.Parameters.AddWithValue("@amount",payment.Amount);q.Parameters.AddWithValue("@exact",payment.Amount.ToString(CultureInfo.InvariantCulture));
                    q.Parameters.AddWithValue("@paid",(object)payment.PaymentDate?.ToString("s",CultureInfo.InvariantCulture)??DBNull.Value);
                    q.Parameters.AddWithValue("@bank",payment.Bank??"");q.Parameters.AddWithValue("@tracking",payment.TrackingCode??"");
                    q.Parameters.AddWithValue("@cheque",payment.ChequeNumber??"");q.Parameters.AddWithValue("@due",(object)payment.DueDate?.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)??DBNull.Value);
                    q.Parameters.AddWithValue("@notes",payment.Notes??"");q.Parameters.AddWithValue("@state",payment.ConfirmationState);
                    q.Parameters.AddWithValue("@evidenceKey",payment.EvidenceKey);q.ExecuteNonQuery();
                }
                foreach(string evidenceKey in previousEvidenceKeys)
                    if(!retainedEvidenceKeys.Contains(evidenceKey))
                    using(var q=c.CreateCommand())
                    {
                        q.Transaction=tx;q.CommandText="DELETE FROM EvidenceAttachments WHERE OwnerType='PAYMENT' AND OwnerId=@key AND AttachmentKind='RECEIPT'";
                        q.Parameters.AddWithValue("@key",evidenceKey);q.ExecuteNonQuery();
                    }
                using(var q=c.CreateCommand())
                {
                    q.Transaction=tx;q.CommandText="UPDATE Invoices SET UpdatedAt=@now WHERE Uid=@uid";
                    q.Parameters.AddWithValue("@uid",session.Invoice.Uid);q.Parameters.AddWithValue("@now",DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture));q.ExecuteNonQuery();
                }
                string after=Snapshot(c,tx,session.Invoice.Uid);
                using(var q=c.CreateCommand())
                {
                    q.Transaction=tx;q.CommandText="INSERT INTO InvoiceHistory(InvoiceUid,Event,Details,CreatedAt) VALUES(@uid,'SETTLEMENT_UPDATE',@details,@now)";
                    q.Parameters.AddWithValue("@uid",session.Invoice.Uid);
                    q.Parameters.AddWithValue("@details","BEFORE (length-prefixed fields):\n"+before+"\nAFTER:\n"+after);
                    q.Parameters.AddWithValue("@now",DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture));q.ExecuteNonQuery();
                }
                tx.Commit();
            }
            return backup;
        }

        private static string Snapshot(SQLiteConnection c,SQLiteTransaction tx,string uid)
        {
            var text=new StringBuilder();
            foreach(string sql in new[]{"SELECT Uid,Status,UpdatedAt FROM Invoices WHERE Uid=@uid","SELECT Method,AmountExact,PaymentDate,Bank,TrackingCode,ChequeNumber,DueDate,Notes,ConfirmationState FROM Payments WHERE InvoiceUid=@uid ORDER BY Id"})
            using(var q=c.CreateCommand())
            {
                q.Transaction=tx;q.CommandText=sql;q.Parameters.AddWithValue("@uid",uid);
                using(var r=q.ExecuteReader())while(r.Read())
                {
                    for(int i=0;i<r.FieldCount;i++)
                    {
                        string value=r.IsDBNull(i)?"":Convert.ToString(r[i],CultureInfo.InvariantCulture);
                        text.Append(r.GetName(i)).Append('=').Append(value.Length).Append(':').Append(value).Append(';');
                    }
                    text.AppendLine();
                }
            }
            if(text.Length==0)throw new InvalidOperationException("فاکتور پیدا نشد.");
            return text.ToString();
        }
    }
}
