using System;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;

namespace MazandashtInvoiceStudio.Services
{
    internal static class BankBookService
    {
        private static string Exact(decimal value)=>value.ToString(CultureInfo.InvariantCulture);
        private static void EnsureSchema()
        {
            using(var c=Database.Open())using(var tx=c.BeginTransaction(IsolationLevel.Serializable))using(var q=c.CreateCommand())
            {
                q.Transaction=tx;
                q.CommandText=@"CREATE TABLE IF NOT EXISTS BankReconciliations(
Uid TEXT PRIMARY KEY, BankAccountId INTEGER NOT NULL REFERENCES BankAccounts(Id),
PeriodStart TEXT NOT NULL, PeriodEnd TEXT NOT NULL,
StatementOpeningRialExact TEXT NOT NULL, StatementClosingRialExact TEXT NOT NULL,
MatchedNetRialExact TEXT NOT NULL, DifferenceRialExact TEXT NOT NULL,
Status TEXT NOT NULL CHECK(Status IN ('balanced','difference')),
Notes TEXT NOT NULL DEFAULT '', CreatedAt TEXT NOT NULL);
CREATE TABLE IF NOT EXISTS BankReconciliationItems(
Id INTEGER PRIMARY KEY AUTOINCREMENT,
ReconciliationUid TEXT NOT NULL REFERENCES BankReconciliations(Uid),
BankTransactionId INTEGER NOT NULL REFERENCES BankTransactions(Id),
UNIQUE(BankTransactionId));
CREATE INDEX IF NOT EXISTS IX_BankReconciliations_AccountDate ON BankReconciliations(BankAccountId,PeriodEnd DESC);
CREATE INDEX IF NOT EXISTS IX_BankReconciliationItems_Session ON BankReconciliationItems(ReconciliationUid);
INSERT OR IGNORE INTO SchemaMigrations(Version,AppliedAt,Description)
VALUES(13,@now,'Bank statement reconciliation sessions and immutable matched transaction links');";
                q.Parameters.AddWithValue("@now",DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture));
                q.ExecuteNonQuery();tx.Commit();
            }
        }

        internal static DataTable LoadAccounts()
        {
            var t=new DataTable();using(var c=Database.Open())using(var q=c.CreateCommand())
            {
                q.CommandText=@"SELECT Id,Code AS 'کد حساب',BankName AS 'بانک',AccountTitle AS 'عنوان حساب',
AccountNumber AS 'شماره حساب',Iban AS 'شبا',OpeningBalanceRialExact,OpeningBalanceDate
FROM BankAccounts WHERE IsActive=1 ORDER BY BankName,AccountTitle";
                using(var r=q.ExecuteReader())t.Load(r);
            }
            return t;
        }

        internal static DataTable LoadStatement(long accountId,DateTime from,DateTime to,bool onlyUnreconciled=false)
        {
            if(to.Date<from.Date)throw new ArgumentException("پایان دوره نمی‌تواند قبل از آغاز دوره باشد.");
            EnsureSchema();var t=new DataTable();decimal opening=0m;
            using(var c=Database.Open())
            {
                using(var q=c.CreateCommand())
                {
                    q.CommandText="SELECT OpeningBalanceRialExact FROM BankAccounts WHERE Id=@account";
                    q.Parameters.AddWithValue("@account",accountId);object value=q.ExecuteScalar();
                    if(value==null)throw new InvalidOperationException("حساب بانکی پیدا نشد.");
                    opening=Convert.ToDecimal(Convert.ToString(value,CultureInfo.InvariantCulture),CultureInfo.InvariantCulture);
                }
                using(var q=c.CreateCommand())
                {
                    q.CommandText=@"SELECT Direction,AmountRialExact FROM BankTransactions
WHERE BankAccountId=@account AND TransactionDate<@from ORDER BY TransactionDate,TransactionTime,Id";
                    q.Parameters.AddWithValue("@account",accountId);q.Parameters.AddWithValue("@from",from.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));
                    using(var r=q.ExecuteReader())while(r.Read())
                    {
                        decimal amount=Convert.ToDecimal(Convert.ToString(r.GetValue(1),CultureInfo.InvariantCulture),CultureInfo.InvariantCulture);
                        opening+=r.GetString(0)=="in"?amount:-amount;
                    }
                }
                using(var q=c.CreateCommand())
                {
                    q.CommandText=@"SELECT b.Id,b.Uid,b.TransactionDate,b.TransactionTime,
CASE b.Direction WHEN 'in' THEN 'واریز' ELSE 'برداشت' END AS 'نوع',
b.TransactionType AS 'شرح نوع',b.Description AS 'شرح',b.ExternalReference AS 'شناسه بانکی',
b.AmountRialExact AS 'مبلغ ریال',
CASE WHEN i.Id IS NULL THEN 0 ELSE 1 END AS 'تطبیق شده',
COALESCE(r.Uid,'') AS 'شناسه تطبیق'
FROM BankTransactions b
LEFT JOIN BankReconciliationItems i ON i.BankTransactionId=b.Id
LEFT JOIN BankReconciliations r ON r.Uid=i.ReconciliationUid
WHERE b.BankAccountId=@account AND b.TransactionDate>=@from AND b.TransactionDate<=@to
AND (@unreconciled=0 OR i.Id IS NULL)
ORDER BY b.TransactionDate,b.TransactionTime,b.Id";
                    q.Parameters.AddWithValue("@account",accountId);
                    q.Parameters.AddWithValue("@from",from.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));
                    q.Parameters.AddWithValue("@to",to.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));
                    q.Parameters.AddWithValue("@unreconciled",onlyUnreconciled?1:0);
                    using(var r=q.ExecuteReader())t.Load(r);
                }
            }
            t.ExtendedProperties["OpeningBalanceRial"]=opening;
            return t;
        }

        internal static string Reconcile(long accountId,DateTime from,DateTime to,decimal statementOpeningRial,
            decimal statementClosingRial,IEnumerable<long> transactionIds,string notes)
        {
            if(to.Date<from.Date)throw new ArgumentException("بازه صورت‌حساب نامعتبر است.");
            EnsureSchema();var ids=(transactionIds??Enumerable.Empty<long>()).Distinct().ToList();
            if(ids.Count==0)throw new ArgumentException("حداقل یک تراکنش بانکی برای تطبیق انتخاب کنید.");
            string uid=Guid.NewGuid().ToString("N"),now=DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture);
            using(var c=Database.Open())using(var tx=c.BeginTransaction(IsolationLevel.Serializable))
            {
                decimal matched=0m;
                foreach(long id in ids)
                {
                    using(var q=c.CreateCommand())
                    {
                        q.Transaction=tx;
                        q.CommandText=@"SELECT b.Direction,b.AmountRialExact FROM BankTransactions b
LEFT JOIN BankReconciliationItems i ON i.BankTransactionId=b.Id
WHERE b.Id=@id AND b.BankAccountId=@account AND b.TransactionDate>=@from AND b.TransactionDate<=@to AND i.Id IS NULL";
                        q.Parameters.AddWithValue("@id",id);q.Parameters.AddWithValue("@account",accountId);
                        q.Parameters.AddWithValue("@from",from.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));
                        q.Parameters.AddWithValue("@to",to.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));
                        using(var r=q.ExecuteReader())
                        {
                            if(!r.Read())throw new InvalidOperationException("یکی از تراکنش‌ها متعلق به این حساب یا بازه نیست، یا قبلاً تطبیق شده است.");
                            decimal amount=Convert.ToDecimal(Convert.ToString(r.GetValue(1),CultureInfo.InvariantCulture),CultureInfo.InvariantCulture);
                            matched+=r.GetString(0)=="in"?amount:-amount;
                        }
                    }
                }
                decimal difference=statementClosingRial-(statementOpeningRial+matched);
                using(var q=c.CreateCommand())
                {
                    q.Transaction=tx;q.CommandText=@"INSERT INTO BankReconciliations
(Uid,BankAccountId,PeriodStart,PeriodEnd,StatementOpeningRialExact,StatementClosingRialExact,MatchedNetRialExact,DifferenceRialExact,Status,Notes,CreatedAt)
VALUES(@uid,@account,@from,@to,@opening,@closing,@matched,@difference,@status,@notes,@now)";
                    q.Parameters.AddWithValue("@uid",uid);q.Parameters.AddWithValue("@account",accountId);
                    q.Parameters.AddWithValue("@from",from.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));
                    q.Parameters.AddWithValue("@to",to.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));
                    q.Parameters.AddWithValue("@opening",Exact(statementOpeningRial));q.Parameters.AddWithValue("@closing",Exact(statementClosingRial));
                    q.Parameters.AddWithValue("@matched",Exact(matched));q.Parameters.AddWithValue("@difference",Exact(difference));
                    q.Parameters.AddWithValue("@status",difference==0m?"balanced":"difference");
                    q.Parameters.AddWithValue("@notes",notes??"");q.Parameters.AddWithValue("@now",now);q.ExecuteNonQuery();
                }
                foreach(long id in ids)using(var q=c.CreateCommand())
                {
                    q.Transaction=tx;q.CommandText="INSERT INTO BankReconciliationItems(ReconciliationUid,BankTransactionId) VALUES(@uid,@id)";
                    q.Parameters.AddWithValue("@uid",uid);q.Parameters.AddWithValue("@id",id);q.ExecuteNonQuery();
                }
                using(var q=c.CreateCommand())
                {
                    q.Transaction=tx;q.CommandText="INSERT INTO AuditEvents(EntityType,EntityUid,EventType,AfterJson,Reason,CreatedAt) VALUES('BankReconciliation',@uid,'RECONCILE',@json,@reason,@now)";
                    q.Parameters.AddWithValue("@uid",uid);q.Parameters.AddWithValue("@json","{\"matchedNetRial\":\""+Exact(matched)+"\",\"differenceRial\":\""+Exact(difference)+"\"}");
                    q.Parameters.AddWithValue("@reason",notes??"");q.Parameters.AddWithValue("@now",now);q.ExecuteNonQuery();
                }
                tx.Commit();return uid;
            }
        }

        internal static DataTable TrialBalance(DateTime from,DateTime to)
        {
            if(to.Date<from.Date)throw new ArgumentException("بازه تراز آزمایشی نامعتبر است.");
            var t=new DataTable();using(var c=Database.Open())using(var q=c.CreateCommand())
            {
                q.CommandText=@"SELECT a.AccountCode AS 'کد حساب',a.Name AS 'سرفصل',a.AccountType AS 'نوع',
COALESCE(SUM(CASE WHEN j.Uid IS NOT NULL THEN CAST(l.DebitRialExact AS NUMERIC) ELSE 0 END),0) AS 'بدهکار ریال',
COALESCE(SUM(CASE WHEN j.Uid IS NOT NULL THEN CAST(l.CreditRialExact AS NUMERIC) ELSE 0 END),0) AS 'بستانکار ریال'
FROM AccountingAccounts a LEFT JOIN JournalLines l ON l.AccountId=a.Id
LEFT JOIN JournalEntries j ON j.Uid=l.JournalUid AND j.Status='posted' AND j.EntryDate>=@from AND j.EntryDate<=@to
WHERE a.IsActive=1 GROUP BY a.Id,a.AccountCode,a.Name,a.AccountType ORDER BY a.AccountCode";
                q.Parameters.AddWithValue("@from",from.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));
                q.Parameters.AddWithValue("@to",to.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));
                using(var r=q.ExecuteReader())t.Load(r);
            }
            return t;
        }
    }
}