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

    internal sealed class JournalLineDraft
    {
        internal string AccountCode;
        internal long? PartyId;
        internal long? BankAccountId;
        internal decimal DebitRial;
        internal decimal CreditRial;
        internal string Description;
    }

    internal static class FinancialLedgerService
    {
        private static string Exact(decimal value)=>value.ToString(CultureInfo.InvariantCulture);
        private static object Db(object value)=>value??DBNull.Value;

        internal static string PostJournal(DateTime date,string description,string sourceType,string sourceUid,
            System.Collections.Generic.IEnumerable<JournalLineDraft> lines,string reason="")
        {
            if(string.IsNullOrWhiteSpace(sourceType)||string.IsNullOrWhiteSpace(sourceUid))
                throw new ArgumentException("نوع و شناسه منبع سند حسابداری الزامی است.");
            using(var c=Database.Open())
            using(var tx=c.BeginTransaction(IsolationLevel.Serializable))
            {
                string uid=InsertBalancedJournal(c,tx,date,description,sourceType,sourceUid,lines,reason);
                tx.Commit();
                return uid;
            }
        }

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

                var transferLines=new List<JournalLineDraft>
                {
                    new JournalLineDraft{AccountCode="1000",BankAccountId=toAccountId,DebitRial=amountRial,Description="افزایش موجودی حساب مقصد"},
                    new JournalLineDraft{AccountCode="1000",BankAccountId=fromAccountId,CreditRial=amountRial+feeRial,Description="کاهش موجودی حساب مبدأ"}
                };
                if(feeRial>0)transferLines.Add(new JournalLineDraft{AccountCode="5200",BankAccountId=fromAccountId,DebitRial=feeRial,Description="کارمزد انتقال بانکی"});
                string journalUid=InsertBalancedJournal(c,tx,date,"انتقال داخلی وجه","bank_transfer",uid,transferLines,notes);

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
                object opening=Scalar(c,null,"SELECT OpeningBalanceRialExact FROM BankAccounts WHERE Id=@id",("@id",bankAccountId));
                if(opening==null)throw new InvalidOperationException("حساب بانکی پیدا نشد.");
                decimal balance=DecimalValue(opening);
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

        internal static Tuple<decimal,string> ResolveRateToRial(string sourceCurrencyCode,DateTime at)
        {
            string code=(sourceCurrencyCode??"IRR").Trim().ToUpperInvariant();
            if(code=="ریال"||code=="RIAL"||code=="IRR")return Tuple.Create(1m,"");
            if(code=="تومان"||code=="TOMAN"||code=="IRT")return Tuple.Create(10m,"");
            if(code=="دلار")code="USD";
            if(code=="یورو")code="EUR";
            if(code=="درهم")code="AED";
            if(code=="پوند")code="GBP";
            using(var c=Database.Open())using(var q=c.CreateCommand())
            {
                q.CommandText=@"SELECT RateToRialExact,EffectiveAt FROM ExchangeRates
WHERE FromCurrencyCode=@code AND ToCurrencyCode='IRR' AND EffectiveAt<=@date
ORDER BY EffectiveAt DESC,Id DESC LIMIT 1";
                q.Parameters.AddWithValue("@code",code);
                q.Parameters.AddWithValue("@date",at.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));
                using(var reader=q.ExecuteReader())
                {
                    if(!reader.Read())throw new InvalidOperationException("برای ارز مبدأ "+code+" نرخ معتبر ثبت نشده است.");
                    decimal rialPerUnit=DecimalValue(reader.GetValue(0));
                    if(rialPerUnit<=0m)throw new InvalidOperationException("نرخ تبدیل ارز معتبر نیست.");
                    return Tuple.Create(rialPerUnit,Convert.ToString(reader.GetValue(1),CultureInfo.InvariantCulture));
                }
            }
        }

        internal static decimal ConvertDisplayToRial(decimal displayAmount,string displayCurrencyCode,DateTime at)
        {
            var rate=ResolveRateToRial(displayCurrencyCode,at);
            return checked(displayAmount*rate.Item1);
        }

        // All persisted amounts remain IRR. Display conversion is a read-only projection using the
        // latest rate effective on the requested display date; it never writes back to the ledger.
        internal static string DisplayCurrencyCode()
        {
            string code=Database.GetSetting("DisplayCurrencyCode","IRR");
            return string.IsNullOrWhiteSpace(code)?"IRR":code.Trim().ToUpperInvariant();
        }

        internal static string DisplayCurrencyLabel()
        {
            string label=Database.GetSetting("DisplayCurrencySymbol","ریال");
            return string.IsNullOrWhiteSpace(label)?"ریال":label.Trim();
        }

        internal static int DisplayCurrencyDecimals()
        {
            return int.TryParse(Database.GetSetting("DisplayCurrencyDecimals","0"),NumberStyles.Integer,
                CultureInfo.InvariantCulture,out int value)?Math.Max(0,Math.Min(4,value)):0;
        }

        internal static decimal ConvertRialForDisplay(decimal amountRial,string displayCurrencyCode,DateTime displayDate)
        {
            string code=string.IsNullOrWhiteSpace(displayCurrencyCode)?DisplayCurrencyCode():displayCurrencyCode.Trim();
            DateTime date=displayDate==DateTime.MinValue?DateTime.Today:displayDate.Date;
            if(string.Equals(code,"IRR",StringComparison.OrdinalIgnoreCase)||string.Equals(code,"RIAL",StringComparison.OrdinalIgnoreCase))
                return amountRial;
            var rate=ResolveRateToRial(code,date);
            return checked(amountRial/rate.Item1);
        }

        internal static decimal ConvertRialForDisplay(decimal amountRial)
            =>ConvertRialForDisplay(amountRial,DisplayCurrencyCode(),DateTime.Today);

        internal static string InsertBalancedJournal(SQLiteConnection c,SQLiteTransaction tx,DateTime date,string description,
            string sourceType,string sourceUid,System.Collections.Generic.IEnumerable<JournalLineDraft> sourceLines,string reason)
        {
            var lines=(sourceLines??Enumerable.Empty<JournalLineDraft>()).ToList();
            if(lines.Count<2)throw new InvalidOperationException("سند حسابداری حداقل باید دو سطر داشته باشد.");
            decimal debit=0m,credit=0m;
            foreach(var line in lines)
            {
                if(line==null||line.DebitRial<0||line.CreditRial<0||(line.DebitRial>0&&line.CreditRial>0)||
                   (line.DebitRial==0&&line.CreditRial==0)||string.IsNullOrWhiteSpace(line.AccountCode))
                    throw new InvalidOperationException("هر سطر سند باید فقط یک سمت بدهکار یا بستانکار مثبت داشته باشد.");
                debit+=line.DebitRial;credit+=line.CreditRial;
            }
            if(debit<=0m||debit!=credit)throw new InvalidOperationException("جمع بدهکار و بستانکار سند حسابداری برابر نیست.");
            string uid=Guid.NewGuid().ToString("N"),now=DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture);
            Execute(c,tx,@"INSERT INTO JournalEntries(Uid,EntryDate,Description,SourceType,SourceUid,Status,CreatedAt)
VALUES(@uid,@date,@description,@type,@source,'draft',@now)",
                ("@uid",uid),("@date",date.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)),
                ("@description",description??""),("@type",sourceType),("@source",sourceUid),("@now",now));
            int number=0;
            foreach(var line in lines)
                AddJournalLine(c,tx,uid,++number,AccountId(c,tx,line.AccountCode),line.PartyId,line.BankAccountId,
                    line.DebitRial,line.CreditRial,line.Description??"");
            AssertBalanced(c,tx,uid);
            Execute(c,tx,"UPDATE JournalEntries SET Status='posted' WHERE Uid=@uid",("@uid",uid));
            Execute(c,tx,@"INSERT INTO AuditEvents(EntityType,EntityUid,EventType,AfterJson,Reason,CreatedAt)
VALUES('JournalEntry',@uid,'POST',@after,@reason,@now)",
                ("@uid",uid),("@after","{\"sourceType\":\""+sourceType+"\",\"sourceUid\":\""+sourceUid+"\",\"debitRial\":\""+Exact(debit)+"\",\"creditRial\":\""+Exact(credit)+"\"}"),
                ("@reason",reason??""),("@now",now));
            return uid;
        }

        private static void EnsureActiveAccount(SQLiteConnection c,SQLiteTransaction tx,long id)
        {
            object value=Scalar(c,tx,"SELECT COUNT(*) FROM BankAccounts WHERE Id=@id AND IsActive=1",("@id",id));
            if(Convert.ToInt32(value,CultureInfo.InvariantCulture)!=1)throw new InvalidOperationException("حساب بانکی مبدأ یا مقصد فعال نیست.");
        }
        internal static long AccountId(SQLiteConnection c,SQLiteTransaction tx,string code)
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