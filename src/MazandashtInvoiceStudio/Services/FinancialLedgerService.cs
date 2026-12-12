using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.Linq;

namespace MazandashtInvoiceStudio.Services
{
    internal sealed class ProfitAndLossSummary
    {
        internal decimal Income;
        internal decimal Expense;
        internal decimal NetProfit => Income-Expense;
    }

    internal static class FinancialLedgerService
    {
        private static string Exact(decimal value)=>value.ToString(CultureInfo.InvariantCulture);
        private static object Db(object value)=>value??DBNull.Value;

        internal static long CreateBankAccount(string code,string bankName,string accountTitle,string accountNumber,string iban,
            decimal openingBalanceRial,DateTime openingDate)
        {
            if(string.IsNullOrWhiteSpace(code)||string.IsNullOrWhiteSpace(bankName)||string.IsNullOrWhiteSpace(accountTitle))
                throw new ArgumentException("کد، نام بانک و عنوان حساب الزامی است.");
            if(openingBalanceRial<0)throw new ArgumentOutOfRangeException(nameof(openingBalanceRial));
            string now=DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture);
            using(var c=Database.Open())
            using(var tx=c.BeginTransaction(IsolationLevel.Serializable))
            {
                using(var q=c.CreateCommand())
                {
                    q.Transaction=tx;
                    q.CommandText=@"INSERT INTO BankAccounts(Code,BankName,AccountTitle,AccountNumber,Iban,CurrencyCode,OpeningBalanceRialExact,OpeningBalanceDate,IsActive,CreatedAt,UpdatedAt)
VALUES(@code,@bank,@title,@number,@iban,'IRR',@opening,@date,1,@now,@now);SELECT last_insert_rowid();";
                    q.Parameters.AddWithValue("@code",code.Trim());q.Parameters.AddWithValue("@bank",bankName.Trim());
                    q.Parameters.AddWithValue("@title",accountTitle.Trim());q.Parameters.AddWithValue("@number",accountNumber??"");
                    q.Parameters.AddWithValue("@iban",iban??"");q.Parameters.AddWithValue("@opening",Exact(openingBalanceRial));
                    q.Parameters.AddWithValue("@date",openingDate.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));q.Parameters.AddWithValue("@now",now);
                    long id=Convert.ToInt64(q.ExecuteScalar(),CultureInfo.InvariantCulture);tx.Commit();return id;
                }
            }
        }

        internal static string PostBankTransfer(long fromAccountId,long toAccountId,DateTime date,decimal amountRial,
            decimal feeRial,string externalReference,string notes)
        {
            if(fromAccountId==toAccountId)throw new ArgumentException("حساب مبدأ و مقصد باید متفاوت باشند.");
            if(amountRial<=0)throw new ArgumentOutOfRangeException(nameof(amountRial),"مبلغ انتقال باید بیشتر از صفر باشد.");
            if(feeRial<0)throw new ArgumentOutOfRangeException(nameof(feeRial));
            string uid=Guid.NewGuid().ToString("N"),now=DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture);
            string dateText=date.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),timeText=date.ToString("HH:mm:ss",CultureInfo.InvariantCulture);
            using(var c=Database.Open())
            using(var tx=c.BeginTransaction(IsolationLevel.Serializable))
            {
                EnsureActiveAccount(c,tx,fromAccountId);EnsureActiveAccount(c,tx,toAccountId);
                long bankControl=AccountId(c,tx,"1000"),bankFees=AccountId(c,tx,"5200");
                Execute(c,tx,@"INSERT INTO Transfers(Uid,TransferKind,TransferDate,TransferTime,FromBankAccountId,ToBankAccountId,AmountRialExact,FeeRialExact,Status,Notes,CreatedAt,UpdatedAt)
VALUES(@uid,'bank',@date,@time,@from,@to,@amount,@fee,'posted',@notes,@now,@now)",
                    ("@uid",uid),("@date",dateText),("@time",timeText),("@from",fromAccountId),("@to",toAccountId),
                    ("@amount",Exact(amountRial)),("@fee",Exact(feeRial)),("@notes",notes??""),("@now",now));

                AddBankTransaction(c,tx,Guid.NewGuid().ToString("N"),fromAccountId,dateText,timeText,"out","internal_transfer",
                    amountRial,externalReference,"TRANSFER:"+uid+":OUT",uid,notes,now);
                AddBankTransaction(c,tx,Guid.NewGuid().ToString("N"),toAccountId,dateText,timeText,"in","internal_transfer",
                    amountRial,externalReference,"TRANSFER:"+uid+":IN",uid,notes,now);
                if(feeRial>0)
                    AddBankTransaction(c,tx,Guid.NewGuid().ToString("N"),fromAccountId,dateText,timeText,"out","bank_fee",
                        feeRial,externalReference,"TRANSFER:"+uid+":FEE",uid,"کارمزد انتقال: "+(notes??""),now);

                Execute(c,tx,@"INSERT INTO JournalEntries(Uid,EntryDate,Description,SourceType,SourceUid,Status,CreatedAt)
VALUES(@uid,@date,@description,'bank_transfer',@source,'posted',@now)",
                    ("@uid",Guid.NewGuid().ToString("N")),("@date",dateText),("@description","انتقال داخلی وجه"),("@source",uid),("@now",now));
                string journalUid=Convert.ToString(Scalar(c,tx,"SELECT Uid FROM JournalEntries WHERE SourceType='bank_transfer' AND SourceUid=@uid",("@uid",uid)),CultureInfo.InvariantCulture);
                AddJournalLine(c,tx,journalUid,1,bankControl,null,toAccountId,amountRial,0m,"افزایش موجودی حساب مقصد");
                AddJournalLine(c,tx,journalUid,2,bankControl,null,fromAccountId,0m,amountRial+feeRial,"کاهش موجودی حساب مبدأ");
                if(feeRial>0)AddJournalLine(c,tx,journalUid,3,bankFees,null,fromAccountId,feeRial,0m,"کارمزد انتقال بانکی");
                AssertBalanced(c,tx,journalUid);

                Execute(c,tx,@"INSERT INTO AuditEvents(EntityType,EntityUid,EventType,AfterJson,Reason,CreatedAt)
VALUES('Transfer',@uid,'POST',@after,@reason,@now)",
                    ("@uid",uid),("@after","{\"kind\":\"bank\",\"amountRial\":\""+Exact(amountRial)+"\",\"feeRial\":\""+Exact(feeRial)+"\"}"),
                    ("@reason",notes??""),("@now",now));
                tx.Commit();
            }
            return uid;
        }

        internal static decimal GetBankBookBalance(long bankAccountId)
        {
            using(var c=Database.Open())
            {
                decimal balance=DecimalValue(Scalar(c,null,"SELECT OpeningBalanceRialExact FROM BankAccounts WHERE Id=@id",("@id",bankAccountId)));
                if(Scalar(c,null,"SELECT Id FROM BankAccounts WHERE Id=@id",("@id",bankAccountId))==null)
                    throw new InvalidOperationException("حساب بانکی پیدا نشد.");
                using(var q=c.CreateCommand())
                {
                    q.CommandText="SELECT Direction,AmountRialExact FROM BankTransactions WHERE BankAccountId=@id ORDER BY Id";
                    q.Parameters.AddWithValue("@id",bankAccountId);
                    using(var r=q.ExecuteReader())while(r.Read())
                    {
                        decimal amount=DecimalValue(r.GetValue(1));
                        balance+=r.GetString(0)=="in"?amount:-amount;
                    }
                }
                return balance;
            }
        }

        internal static ProfitAndLossSummary GetProfitAndLoss(DateTime from,DateTime to)
        {
            if(to.Date<from.Date)throw new ArgumentException("پایان دوره نمی‌تواند قبل از آغاز دوره باشد.");
            var result=new ProfitAndLossSummary();
            using(var c=Database.Open())
            using(var q=c.CreateCommand())
            {
                q.CommandText=@"SELECT a.AccountType,l.DebitRialExact,l.CreditRialExact
FROM JournalLines l JOIN JournalEntries j ON j.Uid=l.JournalUid
JOIN AccountingAccounts a ON a.Id=l.AccountId
WHERE j.Status='posted' AND j.EntryDate>=@from AND j.EntryDate<=@to
AND a.AccountType IN ('income','expense')";
                q.Parameters.AddWithValue("@from",from.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));
                q.Parameters.AddWithValue("@to",to.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));
                using(var r=q.ExecuteReader())while(r.Read())
                {
                    decimal debit=DecimalValue(r.GetValue(1)),credit=DecimalValue(r.GetValue(2));
                    if(r.GetString(0)=="income")result.Income+=credit-debit;
                    else result.Expense+=debit-credit;
                }
            }
            return result;
        }

        internal static decimal ConvertRialForDisplay(decimal amountRial,string displayCurrencyCode,DateTime at)
        {
            string code=(displayCurrencyCode??"IRR").Trim().ToUpperInvariant();
            if(code=="IRR")return amountRial;
            if(code=="IRT"||code=="TOMAN")return amountRial/10m;
            using(var c=Database.Open())
            {
                object rate=Scalar(c,null,@"SELECT RateToRialExact FROM ExchangeRates
WHERE FromCurrencyCode=@code AND ToCurrencyCode='IRR' AND EffectiveAt<=@date
ORDER BY EffectiveAt DESC,Id DESC LIMIT 1",
                    ("@code",code),("@date",at.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)));
                if(rate==null)throw new InvalidOperationException("برای ارز نمایشی "+code+" نرخ معتبر ثبت نشده است.");
                decimal rialPerUnit=DecimalValue(rate);
                if(rialPerUnit<=0)throw new InvalidOperationException("نرخ تبدیل ارز معتبر نیست.");
                return amountRial/rialPerUnit;
            }
        }

        private static void EnsureActiveAccount(SQLiteConnection c,SQLiteTransaction tx,long id)
        {
            object value=Scalar(c,tx,"SELECT COUNT(*) FROM BankAccounts WHERE Id=@id AND IsActive=1",("@id",id));
            if(Convert.ToInt32(value,CultureInfo.InvariantCulture)!=1)throw new InvalidOperationException("حساب بانکی مبدأ یا مقصد فعال نیست.");
        }
        private static long AccountId(SQLiteConnection c,SQLiteTransaction tx,string code)
        {
            object value=Scalar(c,tx,"SELECT Id FROM AccountingAccounts WHERE AccountCode=@code AND IsActive=1",("@code",code));
            if(value==null)throw new InvalidOperationException("سرفصل حسابداری سیستمی پیدا نشد: "+code);
            return Convert.ToInt64(value,CultureInfo.InvariantCulture);
        }
        private static void AddBankTransaction(SQLiteConnection c,SQLiteTransaction tx,string uid,long account,string date,string time,
            string direction,string type,decimal amount,string reference,string sourceKey,string transfer,string description,string now)
        {
            Execute(c,tx,@"INSERT INTO BankTransactions(Uid,BankAccountId,TransactionDate,TransactionTime,Direction,TransactionType,AmountRialExact,SourceCurrencyCode,ExternalReference,SourceKey,Description,TransferUid,CreatedAt)
VALUES(@uid,@account,@date,@time,@direction,@type,@amount,'IRR',@reference,@source,@description,@transfer,@now)",
                ("@uid",uid),("@account",account),("@date",date),("@time",time),("@direction",direction),("@type",type),
                ("@amount",Exact(amount)),("@reference",reference??""),("@source",sourceKey),("@description",description??""),("@transfer",transfer),("@now",now));
        }
        private static void AddJournalLine(SQLiteConnection c,SQLiteTransaction tx,string journal,int line,long account,long? party,long? bank,decimal debit,decimal credit,string description)
        {
            Execute(c,tx,@"INSERT INTO JournalLines(JournalUid,LineNumber,AccountId,PartyId,BankAccountId,DebitRialExact,CreditRialExact,Description)
VALUES(@journal,@line,@account,@party,@bank,@debit,@credit,@description)",
                ("@journal",journal),("@line",line),("@account",account),("@party",party),("@bank",bank),
                ("@debit",Exact(debit)),("@credit",Exact(credit)),("@description",description));
        }
        private static void AssertBalanced(SQLiteConnection c,SQLiteTransaction tx,string journal)
        {
            decimal debit=0m,credit=0m;
            using(var q=c.CreateCommand())
            {
                q.Transaction=tx;q.CommandText="SELECT DebitRialExact,CreditRialExact FROM JournalLines WHERE JournalUid=@uid";
                q.Parameters.AddWithValue("@uid",journal);using(var r=q.ExecuteReader())while(r.Read()){debit+=DecimalValue(r.GetValue(0));credit+=DecimalValue(r.GetValue(1));}
            }
            if(debit<=0m||debit!=credit)throw new InvalidOperationException("سند حسابداری نامتوازن است؛ ثبت انتقال انجام نشد.");
        }
        private static decimal DecimalValue(object value)=>Convert.ToDecimal(Convert.ToString(value,CultureInfo.InvariantCulture),CultureInfo.InvariantCulture);
        private static object Scalar(SQLiteConnection c,SQLiteTransaction tx,string sql,params (string,object)[] values)
        {using(var q=c.CreateCommand()){q.Transaction=tx;q.CommandText=sql;foreach(var v in values)q.Parameters.AddWithValue(v.Item1,Db(v.Item2));return q.ExecuteScalar();}}
        private static void Execute(SQLiteConnection c,SQLiteTransaction tx,string sql,params (string,object)[] values)
        {using(var q=c.CreateCommand()){q.Transaction=tx;q.CommandText=sql;foreach(var v in values)q.Parameters.AddWithValue(v.Item1,Db(v.Item2));q.ExecuteNonQuery();}}
    }
}