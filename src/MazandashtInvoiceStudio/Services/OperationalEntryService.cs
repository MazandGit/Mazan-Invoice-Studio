using System;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.Collections.Generic;

namespace MazandashtInvoiceStudio.Services
{
    internal static class OperationalEntryService
    {
        private static string Exact(decimal value)=>value.ToString(CultureInfo.InvariantCulture);
        private static object Db(object value)=>value??DBNull.Value;

        internal static string PostFinancialOperation(string operationType,long? partyId,decimal amountRial,DateTime at,
            long? bankAccountId,string notes)
        {
            if(operationType!="gratuity"&&operationType!="income"&&operationType!="scale_debt")
                throw new ArgumentException("نوع عملیات مالی پشتیبانی نمی‌شود.");
            if(amountRial<=0m)throw new ArgumentOutOfRangeException(nameof(amountRial),"مبلغ عملیات باید بیشتر از صفر باشد.");
            if((operationType=="gratuity"||operationType=="scale_debt")&&!partyId.HasValue)
                throw new ArgumentException("برای انعام و بدهی باسکول انتخاب طرف حساب الزامی است.");
            if(operationType!="income"&&bankAccountId.HasValue)
                throw new ArgumentException("حساب بانکی مستقیم فقط برای عملیات درآمد مجاز است.");

            string uid=Guid.NewGuid().ToString("N"),now=DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture);
            string date=at.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),time=at.ToString("HH:mm:ss",CultureInfo.InvariantCulture);
            using(var c=Database.Open())using(var tx=c.BeginTransaction(IsolationLevel.Serializable))
            {
                if(partyId.HasValue && Convert.ToInt32(Scalar(c,tx,"SELECT COUNT(*) FROM Customers WHERE Id=@id",("@id",partyId.Value)),CultureInfo.InvariantCulture)!=1)
                    throw new InvalidOperationException("طرف حساب انتخاب‌شده پیدا نشد.");
                if(bankAccountId.HasValue && Convert.ToInt32(Scalar(c,tx,"SELECT COUNT(*) FROM BankAccounts WHERE Id=@id AND IsActive=1",("@id",bankAccountId.Value)),CultureInfo.InvariantCulture)!=1)
                    throw new InvalidOperationException("حساب بانکی انتخاب‌شده فعال نیست.");

                Execute(c,tx,@"INSERT INTO OperationalEntries(Uid,EntryDate,EntryTime,OperationType,PartyId,AmountRialExact,Notes,Status,CreatedAt,UpdatedAt)
VALUES(@uid,@date,@time,@type,@party,@amount,@notes,'posted',@now,@now)",
                    ("@uid",uid),("@date",date),("@time",time),("@type",operationType),("@party",partyId),("@amount",Exact(amountRial)),("@notes",notes??""),("@now",now));

                var lines=new List<JournalLineDraft>();
                if(operationType=="gratuity")
                {
                    lines.Add(new JournalLineDraft{AccountCode="5100",DebitRial=amountRial,Description="هزینه انعام"});
                    lines.Add(new JournalLineDraft{AccountCode="2000",PartyId=partyId,CreditRial=amountRial,Description="بدهی انعام به طرف حساب"});
                }
                else if(operationType=="scale_debt")
                {
                    lines.Add(new JournalLineDraft{AccountCode="1100",PartyId=partyId,DebitRial=amountRial,Description="مطالبه بابت بدهی باسکول"});
                    lines.Add(new JournalLineDraft{AccountCode="4100",CreditRial=amountRial,Description="درآمد خدمات باسکول"});
                }
                else
                {
                    lines.Add(new JournalLineDraft{AccountCode="1000",BankAccountId=bankAccountId,DebitRial=amountRial,Description="دریافت درآمد"});
                    lines.Add(new JournalLineDraft{AccountCode="4100",CreditRial=amountRial,Description="درآمد مجموعه"});
                    if(bankAccountId.HasValue)
                    {
                        Execute(c,tx,@"INSERT INTO BankTransactions(Uid,BankAccountId,TransactionDate,TransactionTime,Direction,TransactionType,AmountRialExact,SourceCurrencyCode,ExternalReference,SourceKey,Description,CreatedAt)
VALUES(@uid,@bank,@date,@time,'in','income',@amount,'IRR','',@source,@description,@now)",
                            ("@uid",Guid.NewGuid().ToString("N")),("@bank",bankAccountId.Value),("@date",date),("@time",time),
                            ("@amount",Exact(amountRial)),("@source","OPERATION:"+uid),("@description",notes??"درآمد مجموعه"),("@now",now));
                    }
                }
                FinancialLedgerService.InsertBalancedJournal(c,tx,at,
                    operationType=="gratuity"?"ثبت انعام":operationType=="scale_debt"?"ثبت بدهی باسکول":"ثبت درآمد",
                    "operational",uid,lines,notes);
                Execute(c,tx,@"INSERT INTO AuditEvents(EntityType,EntityUid,EventType,AfterJson,Reason,CreatedAt)
VALUES('OperationalEntry',@uid,'POST',@after,@reason,@now)",
                    ("@uid",uid),("@after","{\"type\":\""+operationType+"\",\"amountRial\":\""+Exact(amountRial)+"\"}"),("@reason",notes??""),("@now",now));
                tx.Commit();
            }
            return uid;
        }

        // Positive = party owes the business; negative = the business owes the party.
        internal static decimal GetPartyBalance(long partyId)
        {
            using(var c=Database.Open())
            using(var q=c.CreateCommand())
            {
                q.CommandText=@"SELECT l.DebitRialExact,l.CreditRialExact
FROM JournalLines l JOIN JournalEntries j ON j.Uid=l.JournalUid
JOIN AccountingAccounts a ON a.Id=l.AccountId
WHERE l.PartyId=@party AND j.Status='posted' AND a.AccountCode IN ('1100','2000')";
                q.Parameters.AddWithValue("@party",partyId);
                decimal balance=0m;using(var r=q.ExecuteReader())while(r.Read())
                {
                    balance+=Convert.ToDecimal(Convert.ToString(r.GetValue(0),CultureInfo.InvariantCulture),CultureInfo.InvariantCulture);
                    balance-=Convert.ToDecimal(Convert.ToString(r.GetValue(1),CultureInfo.InvariantCulture),CultureInfo.InvariantCulture);
                }
                return balance;
            }
        }

        internal static DataTable LoadPartyLedger(long partyId)
        {
            var table=new DataTable();
            using(var c=Database.Open())using(var q=c.CreateCommand())
            {
                q.CommandText=@"SELECT j.EntryDate,j.Description,a.AccountCode,a.Name,l.DebitRialExact,l.CreditRialExact,j.SourceType,j.SourceUid,j.Uid
FROM JournalLines l JOIN JournalEntries j ON j.Uid=l.JournalUid
JOIN AccountingAccounts a ON a.Id=l.AccountId
WHERE l.PartyId=@party AND a.AccountCode IN ('1100','2000') AND j.Status='posted'
ORDER BY j.EntryDate DESC,j.CreatedAt DESC,l.LineNumber";
                q.Parameters.AddWithValue("@party",partyId);using(var r=q.ExecuteReader())table.Load(r);
            }
            return table;
        }

        private static object Scalar(SQLiteConnection c,SQLiteTransaction tx,string sql,params (string,object)[] values)
        {using(var q=c.CreateCommand()){q.Transaction=tx;q.CommandText=sql;foreach(var v in values)q.Parameters.AddWithValue(v.Item1,Db(v.Item2));return q.ExecuteScalar();}}
        private static void Execute(SQLiteConnection c,SQLiteTransaction tx,string sql,params (string,object)[] values)
        {using(var q=c.CreateCommand()){q.Transaction=tx;q.CommandText=sql;foreach(var v in values)q.Parameters.AddWithValue(v.Item1,Db(v.Item2));q.ExecuteNonQuery();}}
    }
}