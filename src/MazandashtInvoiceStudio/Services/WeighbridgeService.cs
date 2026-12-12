using System;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.Linq;

namespace MazandashtInvoiceStudio.Services
{
    internal sealed class WeighbridgeEntryDraft
    {
        internal DateTime At;
        internal string OperationType;
        internal string Direction;
        internal string PlateNumber;
        internal long? PartyId;
        internal string PartyName;
        internal int? CargoId;
        internal int? BasketId;
        internal string ProductName;
        internal string GroupName;
        internal string SubgroupName;
        internal int BasketCount;
        internal decimal GrossWeightKg;
        internal decimal TarePerBasketKg;
        internal decimal AmountRial;
        internal string Notes;
    }

    internal sealed class GoodsTransferResult
    {
        internal string TransferUid;
        internal string SourceWeighbridgeUid;
        internal string DestinationWeighbridgeUid;
    }

    internal static class WeighbridgeService
    {
        private static string Exact(decimal value)=>value.ToString(CultureInfo.InvariantCulture);
        private static object Db(object value)=>value??DBNull.Value;

        internal static string Create(WeighbridgeEntryDraft draft)
        {
            Validate(draft);
            string uid=Guid.NewGuid().ToString("N"),now=DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture);
            using(var c=Database.Open())
            using(var tx=c.BeginTransaction(IsolationLevel.Serializable))
            {
                string partyName=ResolvePartyName(c,tx,draft.PartyId,draft.PartyName);
                InsertWeighbridge(c,tx,uid,draft,partyName,"uncomputed",null,now);
                InsertOperational(c,tx,Guid.NewGuid().ToString("N"),draft,partyName,uid,null,null,"posted",now);
                Audit(c,tx,"Weighbridge",uid,"CREATE",null,Snapshot(draft,partyName,"uncomputed"),"ثبت باسکول",now);
                tx.Commit();
            }
            return uid;
        }

        internal static void Update(string uid,WeighbridgeEntryDraft draft,string reason)
        {
            if(string.IsNullOrWhiteSpace(uid))throw new ArgumentException("شناسه باسکول الزامی است.");
            Validate(draft);
            if(string.IsNullOrWhiteSpace(reason))throw new ArgumentException("دلیل اصلاح باسکول الزامی است.");
            string now=DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture);
            using(var c=Database.Open())
            using(var tx=c.BeginTransaction(IsolationLevel.Serializable))
            {
                string status=Convert.ToString(Scalar(c,tx,"SELECT Status FROM WeighbridgeEntries WHERE Uid=@uid",("@uid",uid)),CultureInfo.InvariantCulture);string transferUid=Convert.ToString(Scalar(c,tx,"SELECT COALESCE(TransferUid,'') FROM WeighbridgeEntries WHERE Uid=@uid",("@uid",uid)),CultureInfo.InvariantCulture);
                if(string.IsNullOrEmpty(status))throw new InvalidOperationException("ردیف باسکول پیدا نشد.");
                if(status=="invoiced"||status=="voided")throw new InvalidOperationException("باسکول فاکتورشده یا باطل‌شده بدون گردش اصلاحیه قابل ویرایش نیست.");if(!string.IsNullOrEmpty(transferUid))throw new InvalidOperationException("ردیف انتقالی باید از مسیر اصلاح گروه انتقال ویرایش شود.");
                string before=Convert.ToString(Scalar(c,tx,"SELECT Status||'|'||COALESCE(InvoiceUid,'') FROM WeighbridgeEntries WHERE Uid=@uid",("@uid",uid)),CultureInfo.InvariantCulture);
                string partyName=ResolvePartyName(c,tx,draft.PartyId,draft.PartyName);
                UpdateWeighbridge(c,tx,uid,draft,partyName,now);
                Execute(c,tx,@"UPDATE OperationalEntries SET EntryDate=@date,EntryTime=@time,OperationType=@operation,Direction=@direction,PartyId=@party,
ProductNameSnapshot=@product,GroupName=@group,SubgroupName=@subgroup,BasketCount=@count,GrossWeightExact=@gross,AmountRialExact=@amount,Notes=@notes,UpdatedAt=@now
WHERE WeighbridgeUid=@uid",
                    ("@date",draft.At.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)),("@time",draft.At.ToString("HH:mm:ss",CultureInfo.InvariantCulture)),
                    ("@operation",draft.OperationType),("@direction",draft.Direction),("@party",draft.PartyId),("@product",draft.ProductName??""),
                    ("@group",draft.GroupName??""),("@subgroup",draft.SubgroupName??""),("@count",draft.BasketCount),("@gross",Exact(draft.GrossWeightKg)),
                    ("@amount",Exact(draft.AmountRial)),("@notes",draft.Notes??""),("@now",now),("@uid",uid));
                Audit(c,tx,"Weighbridge",uid,"UPDATE",before,Snapshot(draft,partyName,status),reason,now);
                tx.Commit();
            }
        }

        internal static void SetStatus(string uid,string status,string reason="")
        {
            if(status!="uncomputed"&&status!="review"&&status!="approved"&&status!="voided")
                throw new ArgumentException("وضعیت باسکول نامعتبر است؛ وضعیت فاکتورشده فقط از مسیر اتصال به فاکتور ایجاد می‌شود.");
            if(status=="voided"&&string.IsNullOrWhiteSpace(reason))throw new ArgumentException("برای ابطال باسکول، دلیل الزامی است.");
            string now=DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture);
            using(var c=Database.Open())using(var tx=c.BeginTransaction(IsolationLevel.Serializable))
            {
                string before=Convert.ToString(Scalar(c,tx,"SELECT Status||'|'||COALESCE(InvoiceUid,'') FROM WeighbridgeEntries WHERE Uid=@uid",("@uid",uid)),CultureInfo.InvariantCulture);
                if(string.IsNullOrEmpty(before))throw new InvalidOperationException("ردیف باسکول پیدا نشد.");
                string current=Convert.ToString(Scalar(c,tx,"SELECT Status FROM WeighbridgeEntries WHERE Uid=@uid",("@uid",uid)),CultureInfo.InvariantCulture);
                if(current=="invoiced"||current=="voided")throw new InvalidOperationException("وضعیت باسکول فاکتورشده یا باطل‌شده قابل تغییر مستقیم نیست.");if(!string.IsNullOrEmpty(Convert.ToString(Scalar(c,tx,"SELECT COALESCE(TransferUid,'') FROM WeighbridgeEntries WHERE Uid=@uid",("@uid",uid)),CultureInfo.InvariantCulture)))throw new InvalidOperationException("وضعیت دو سمت انتقال باید هم‌زمان تغییر کند.");
                Execute(c,tx,"UPDATE WeighbridgeEntries SET Status=@status,UpdatedAt=@now,VoidedAt=@voided,VoidReason=@reason WHERE Uid=@uid",
                    ("@status",status),("@now",now),("@voided",status=="voided"?now:null),("@reason",status=="voided"?reason:""),("@uid",uid));
                if(status=="voided")Execute(c,tx,"UPDATE OperationalEntries SET Status='voided',UpdatedAt=@now WHERE WeighbridgeUid=@uid",("@now",now),("@uid",uid));
                Audit(c,tx,"Weighbridge",uid,status=="voided"?"VOID":"STATUS",before,"{\"status\":\""+status+"\"}",reason,now);
                tx.Commit();
            }
        }

        internal static void AttachToInvoice(string weighbridgeUid,string invoiceUid,int invoiceLineId,string reason="")
        {
            if(string.IsNullOrWhiteSpace(weighbridgeUid)||string.IsNullOrWhiteSpace(invoiceUid)||invoiceLineId<=0)
                throw new ArgumentException("شناسه باسکول، فاکتور و ردیف فاکتور الزامی است.");
            string now=DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture);
            using(var c=Database.Open())using(var tx=c.BeginTransaction(IsolationLevel.Serializable))
            {
                using(var q=c.CreateCommand())
                {
                    q.Transaction=tx;q.CommandText=@"SELECT w.Status,w.PartyId,i.CustomerId,w.TransferUid,
(SELECT COUNT(*) FROM InvoiceLines l WHERE l.Id=@line AND l.InvoiceUid=@invoice)
FROM WeighbridgeEntries w JOIN Invoices i ON i.Uid=@invoice WHERE w.Uid=@uid";
                    q.Parameters.AddWithValue("@line",invoiceLineId);q.Parameters.AddWithValue("@invoice",invoiceUid);q.Parameters.AddWithValue("@uid",weighbridgeUid);
                    using(var r=q.ExecuteReader())
                    {
                        if(!r.Read())throw new InvalidOperationException("باسکول یا فاکتور پیدا نشد.");
                        string status=r.GetString(0);long? party=r.IsDBNull(1)?(long?)null:r.GetInt64(1);long? customer=r.IsDBNull(2)?(long?)null:r.GetInt64(2);
                        if(status=="invoiced"||status=="voided")throw new InvalidOperationException("باسکول قبلاً فاکتور شده یا باطل است.");if(!r.IsDBNull(3))throw new InvalidOperationException("ردیف انتقالی به‌صورت مستقل به فاکتور متصل نمی‌شود.");
                        if(party.HasValue&&customer.HasValue&&party.Value!=customer.Value)throw new InvalidOperationException("طرف حساب باسکول با طرف حساب فاکتور یکسان نیست.");
                        if(r.GetInt32(4)!=1)throw new InvalidOperationException("ردیف فاکتور انتخاب‌شده به این سند تعلق ندارد.");
                    }
                }
                string before=Convert.ToString(Scalar(c,tx,"SELECT Status||'|'||COALESCE(InvoiceUid,'') FROM WeighbridgeEntries WHERE Uid=@uid",("@uid",weighbridgeUid)),CultureInfo.InvariantCulture);
                Execute(c,tx,"UPDATE WeighbridgeEntries SET Status='invoiced',InvoiceUid=@invoice,InvoiceLineId=@line,UpdatedAt=@now WHERE Uid=@uid",
                    ("@invoice",invoiceUid),("@line",invoiceLineId),("@now",now),("@uid",weighbridgeUid));
                Execute(c,tx,"UPDATE OperationalEntries SET InvoiceUid=@invoice,UpdatedAt=@now WHERE WeighbridgeUid=@uid",
                    ("@invoice",invoiceUid),("@now",now),("@uid",weighbridgeUid));
                Audit(c,tx,"Weighbridge",weighbridgeUid,"INVOICE_LINK",before,"{\"invoiceUid\":\""+invoiceUid+"\",\"lineId\":"+invoiceLineId.ToString(CultureInfo.InvariantCulture)+"}",reason,now);
                tx.Commit();
            }
        }

        internal static DataTable LoadAll()
        {
            var table=new DataTable();
            using(var c=Database.Open())using(var q=c.CreateCommand())
            {
                q.CommandText=@"SELECT Uid,EntryDate,EntryTime,OperationType,CASE OperationType WHEN 'purchase' THEN 'خرید' ELSE 'فروش' END AS OperationLabel,
Direction,PlateNumber,PartyId,PartyNameSnapshot,CargoId,BasketId,ProductNameSnapshot,GroupName,SubgroupName,
BasketCount,GrossWeightExact,TarePerBasketExact,NetWeightExact,AmountRialExact,Status,
CASE Status WHEN 'uncomputed' THEN 'محاسبه‌نشده' WHEN 'review' THEN 'در انتظار بررسی' WHEN 'approved' THEN 'تأییدشده' WHEN 'invoiced' THEN 'فاکتورشده' ELSE 'باطل‌شده' END AS StatusLabel,InvoiceUid,Notes
FROM WeighbridgeEntries
ORDER BY CASE Status WHEN 'uncomputed' THEN 0 WHEN 'review' THEN 1 WHEN 'approved' THEN 2 WHEN 'invoiced' THEN 3 ELSE 4 END,
EntryDate DESC,EntryTime DESC,CreatedAt DESC";
                using(var r=q.ExecuteReader())table.Load(r);
            }
            return table;
        }

        internal static DataTable LoadForParty(long partyId)
        {
            var table=new DataTable();
            using(var c=Database.Open())using(var q=c.CreateCommand())
            {
                q.CommandText=@"SELECT Uid,EntryDate,EntryTime,OperationType,Direction,PlateNumber,ProductNameSnapshot,GroupName,SubgroupName,
BasketCount,GrossWeightExact,TarePerBasketExact,NetWeightExact,AmountRialExact,Status,InvoiceUid,Notes
FROM WeighbridgeEntries WHERE PartyId=@party
ORDER BY CASE Status WHEN 'uncomputed' THEN 0 WHEN 'review' THEN 1 WHEN 'approved' THEN 2 WHEN 'invoiced' THEN 3 ELSE 4 END,
EntryDate DESC,EntryTime DESC,CreatedAt DESC";
                q.Parameters.AddWithValue("@party",partyId);using(var r=q.ExecuteReader())table.Load(r);
            }
            return table;
        }

        internal static GoodsTransferResult CreateGoodsTransfer(long fromPartyId,long toPartyId,DateTime at,string plateNumber,
            int? cargoId,int? basketId,string productName,string groupName,string subgroupName,int basketCount,
            decimal grossWeightKg,decimal tarePerBasketKg,string notes)
        {
            if(fromPartyId<=0||toPartyId<=0||fromPartyId==toPartyId)throw new ArgumentException("مبدأ و مقصد انتقال باید دو طرف حساب متفاوت باشند.");
            if(string.IsNullOrWhiteSpace(productName))throw new ArgumentException("انتخاب محصول برای انتقال الزامی است.");
            if(basketCount<0||grossWeightKg<0m||tarePerBasketKg<0m||grossWeightKg-basketCount*tarePerBasketKg<0m)
                throw new ArgumentException("تعداد سبد، وزن باسکول یا وزن خالص انتقال معتبر نیست.");
            string transfer=Guid.NewGuid().ToString("N"),source=Guid.NewGuid().ToString("N"),destination=Guid.NewGuid().ToString("N");
            string now=DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture),date=at.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),time=at.ToString("HH:mm:ss",CultureInfo.InvariantCulture);
            using(var c=Database.Open())using(var tx=c.BeginTransaction(IsolationLevel.Serializable))
            {
                string fromName=ResolvePartyName(c,tx,fromPartyId,null),toName=ResolvePartyName(c,tx,toPartyId,null);
                Execute(c,tx,@"INSERT INTO Transfers(Uid,TransferKind,TransferDate,TransferTime,FromPartyId,ToPartyId,CargoId,BasketId,ProductNameSnapshot,
BasketCount,GrossWeightExact,AmountRialExact,FeeRialExact,Status,Notes,CreatedAt,UpdatedAt)
VALUES(@uid,'goods',@date,@time,@from,@to,@cargo,@basket,@product,@count,@gross,'0','0','posted',@notes,@now,@now)",
                    ("@uid",transfer),("@date",date),("@time",time),("@from",fromPartyId),("@to",toPartyId),("@cargo",cargoId),("@basket",basketId),
                    ("@product",productName??""),("@count",basketCount),("@gross",Exact(grossWeightKg)),("@notes",notes??""),("@now",now));
                var sourceDraft=new WeighbridgeEntryDraft{At=at,OperationType="sale",Direction="out",PlateNumber=plateNumber,PartyId=fromPartyId,PartyName=fromName,
                    CargoId=cargoId,BasketId=basketId,ProductName=productName,GroupName=groupName,SubgroupName=subgroupName,BasketCount=basketCount,GrossWeightKg=grossWeightKg,TarePerBasketKg=tarePerBasketKg,Notes=notes};
                var destinationDraft=new WeighbridgeEntryDraft{At=at,OperationType="purchase",Direction="in",PlateNumber=plateNumber,PartyId=toPartyId,PartyName=toName,
                    CargoId=cargoId,BasketId=basketId,ProductName=productName,GroupName=groupName,SubgroupName=subgroupName,BasketCount=basketCount,GrossWeightKg=grossWeightKg,TarePerBasketKg=tarePerBasketKg,Notes=notes};
                InsertWeighbridge(c,tx,source,sourceDraft,fromName,"approved",transfer,now);
                InsertWeighbridge(c,tx,destination,destinationDraft,toName,"approved",transfer,now);
                InsertOperational(c,tx,Guid.NewGuid().ToString("N"),sourceDraft,fromName,source,transfer,toPartyId,"posted",now,"transfer");
                InsertOperational(c,tx,Guid.NewGuid().ToString("N"),destinationDraft,toName,destination,transfer,fromPartyId,"posted",now,"transfer");
                Audit(c,tx,"Transfer",transfer,"CREATE_GOODS_TRANSFER",null,"{\"fromPartyId\":"+fromPartyId.ToString(CultureInfo.InvariantCulture)+",\"toPartyId\":"+toPartyId.ToString(CultureInfo.InvariantCulture)+",\"sourceUid\":\""+source+"\",\"destinationUid\":\""+destination+"\"}",notes,now);
                tx.Commit();
            }
            return new GoodsTransferResult{TransferUid=transfer,SourceWeighbridgeUid=source,DestinationWeighbridgeUid=destination};
        }

        private static void Validate(WeighbridgeEntryDraft d)
        {
            if(d==null)throw new ArgumentNullException(nameof(d));
            if(d.OperationType!="purchase"&&d.OperationType!="sale")throw new ArgumentException("نوع باسکول فقط خرید یا فروش است.");
            string expected=d.OperationType=="purchase"?"in":"out";
            if(d.Direction!=expected)throw new ArgumentException("جهت باسکول با نوع عملیات خرید/فروش سازگار نیست.");
            if(d.BasketCount<0||d.GrossWeightKg<0m||d.TarePerBasketKg<0m||d.AmountRial<0m)throw new ArgumentException("تعداد سبد، وزن یا مبلغ منفی مجاز نیست.");
            if(d.GrossWeightKg-d.BasketCount*d.TarePerBasketKg<0m)throw new ArgumentException("وزن خالص پس از کسر وزن سبدها منفی می‌شود.");
            if(string.IsNullOrWhiteSpace(d.ProductName))throw new ArgumentException("انتخاب محصول الزامی است.");
        }

        private static string ResolvePartyName(SQLiteConnection c,SQLiteTransaction tx,long? partyId,string fallback)
        {
            if(!partyId.HasValue)return fallback??"";
            object name=Scalar(c,tx,"SELECT Name FROM Customers WHERE Id=@id",("@id",partyId.Value));
            if(name==null)throw new InvalidOperationException("طرف حساب انتخاب‌شده پیدا نشد.");
            return Convert.ToString(name,CultureInfo.InvariantCulture);
        }
        private static void InsertWeighbridge(SQLiteConnection c,SQLiteTransaction tx,string uid,WeighbridgeEntryDraft d,string partyName,string status,string transfer,string now)
        {
            decimal net=d.GrossWeightKg-d.BasketCount*d.TarePerBasketKg;
            Execute(c,tx,@"INSERT INTO WeighbridgeEntries(Uid,EntryDate,EntryTime,OperationType,Direction,PlateNumber,PartyId,PartyNameSnapshot,CargoId,BasketId,
ProductNameSnapshot,GroupName,SubgroupName,BasketCount,GrossWeightExact,TarePerBasketExact,NetWeightExact,AmountRialExact,Notes,Status,TransferUid,CreatedAt,UpdatedAt)
VALUES(@uid,@date,@time,@operation,@direction,@plate,@party,@partyName,@cargo,@basket,@product,@group,@subgroup,@count,@gross,@tare,@net,@amount,@notes,@status,@transfer,@now,@now)",
                ("@uid",uid),("@date",d.At.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)),("@time",d.At.ToString("HH:mm:ss",CultureInfo.InvariantCulture)),
                ("@operation",d.OperationType),("@direction",d.Direction),("@plate",d.PlateNumber??""),("@party",d.PartyId),("@partyName",partyName??""),
                ("@cargo",d.CargoId),("@basket",d.BasketId),("@product",d.ProductName??""),("@group",d.GroupName??""),("@subgroup",d.SubgroupName??""),
                ("@count",d.BasketCount),("@gross",Exact(d.GrossWeightKg)),("@tare",Exact(d.TarePerBasketKg)),("@net",Exact(net)),
                ("@amount",Exact(d.AmountRial)),("@notes",d.Notes??""),("@status",status),("@transfer",transfer),("@now",now));
        }
        private static void UpdateWeighbridge(SQLiteConnection c,SQLiteTransaction tx,string uid,WeighbridgeEntryDraft d,string partyName,string now)
        {
            decimal net=d.GrossWeightKg-d.BasketCount*d.TarePerBasketKg;
            Execute(c,tx,@"UPDATE WeighbridgeEntries SET EntryDate=@date,EntryTime=@time,OperationType=@operation,Direction=@direction,PlateNumber=@plate,
PartyId=@party,PartyNameSnapshot=@partyName,CargoId=@cargo,BasketId=@basket,ProductNameSnapshot=@product,GroupName=@group,SubgroupName=@subgroup,
BasketCount=@count,GrossWeightExact=@gross,TarePerBasketExact=@tare,NetWeightExact=@net,AmountRialExact=@amount,Notes=@notes,UpdatedAt=@now WHERE Uid=@uid",
                ("@date",d.At.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)),("@time",d.At.ToString("HH:mm:ss",CultureInfo.InvariantCulture)),
                ("@operation",d.OperationType),("@direction",d.Direction),("@plate",d.PlateNumber??""),("@party",d.PartyId),("@partyName",partyName??""),
                ("@cargo",d.CargoId),("@basket",d.BasketId),("@product",d.ProductName??""),("@group",d.GroupName??""),("@subgroup",d.SubgroupName??""),
                ("@count",d.BasketCount),("@gross",Exact(d.GrossWeightKg)),("@tare",Exact(d.TarePerBasketKg)),("@net",Exact(net)),
                ("@amount",Exact(d.AmountRial)),("@notes",d.Notes??""),("@now",now),("@uid",uid));
        }
        private static void InsertOperational(SQLiteConnection c,SQLiteTransaction tx,string uid,WeighbridgeEntryDraft d,string partyName,string weighbridgeUid,
            string transfer,long? counterparty,string status,string now,string overrideOperation=null)
        {
            Execute(c,tx,@"INSERT INTO OperationalEntries(Uid,EntryDate,EntryTime,OperationType,Direction,PartyId,CounterpartyPartyId,ProductNameSnapshot,GroupName,SubgroupName,
BasketCount,GrossWeightExact,AmountRialExact,Notes,Status,WeighbridgeUid,TransferUid,CreatedAt,UpdatedAt)
VALUES(@uid,@date,@time,@operation,@direction,@party,@counterparty,@product,@group,@subgroup,@count,@gross,@amount,@notes,@status,@weighbridge,@transfer,@now,@now)",
                ("@uid",uid),("@date",d.At.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture)),("@time",d.At.ToString("HH:mm:ss",CultureInfo.InvariantCulture)),
                ("@operation",overrideOperation??d.OperationType),("@direction",d.Direction),("@party",d.PartyId),("@counterparty",counterparty),
                ("@product",d.ProductName??""),("@group",d.GroupName??""),("@subgroup",d.SubgroupName??""),("@count",d.BasketCount),
                ("@gross",Exact(d.GrossWeightKg)),("@amount",Exact(d.AmountRial)),("@notes",d.Notes??""),("@status",status),
                ("@weighbridge",weighbridgeUid),("@transfer",transfer),("@now",now));
        }
        private static string Snapshot(WeighbridgeEntryDraft d,string party,string status)
            =>"{\"date\":\""+d.At.ToString("o",CultureInfo.InvariantCulture)+"\",\"operation\":\""+d.OperationType+"\",\"direction\":\""+d.Direction+
              "\",\"party\":\""+(party??"")+"\",\"product\":\""+(d.ProductName??"")+"\",\"basketCount\":"+d.BasketCount.ToString(CultureInfo.InvariantCulture)+
              ",\"gross\":\""+Exact(d.GrossWeightKg)+"\",\"tare\":\""+Exact(d.TarePerBasketKg)+"\",\"net\":\""+Exact(d.GrossWeightKg-d.BasketCount*d.TarePerBasketKg)+
              "\",\"status\":\""+status+"\"}";
        private static void Audit(SQLiteConnection c,SQLiteTransaction tx,string type,string uid,string eventType,string before,string after,string reason,string now)
        {
            Execute(c,tx,"INSERT INTO AuditEvents(EntityType,EntityUid,EventType,BeforeJson,AfterJson,Reason,CreatedAt) VALUES(@type,@uid,@event,@before,@after,@reason,@now)",
                ("@type",type),("@uid",uid),("@event",eventType),("@before",before),("@after",after),("@reason",reason??""),("@now",now));
        }
        private static object Scalar(SQLiteConnection c,SQLiteTransaction tx,string sql,params (string,object)[] values)
        {using(var q=c.CreateCommand()){q.Transaction=tx;q.CommandText=sql;foreach(var v in values)q.Parameters.AddWithValue(v.Item1,Db(v.Item2));return q.ExecuteScalar();}}
        private static void Execute(SQLiteConnection c,SQLiteTransaction tx,string sql,params (string,object)[] values)
        {using(var q=c.CreateCommand()){q.Transaction=tx;q.CommandText=sql;foreach(var v in values)q.Parameters.AddWithValue(v.Item1,Db(v.Item2));q.ExecuteNonQuery();}}
    }
}