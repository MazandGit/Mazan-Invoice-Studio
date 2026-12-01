using System;
using System.Data;
namespace MazandashtInvoiceStudio.Services
{
    internal static class DefaultCatalog
    {
        internal static void Create()
        {
            DatabaseBackupService.CreateBackup();
            using(var c=Database.Open())using(var tx=c.BeginTransaction(IsolationLevel.Serializable))using(var q=c.CreateCommand())
            {
                q.Transaction=tx;
                q.CommandText="SELECT (SELECT COUNT(*) FROM CargoTypes)+(SELECT COUNT(*) FROM Baskets)";if(Convert.ToInt32(q.ExecuteScalar())!=0)return;
                foreach(var name in new[]{"پرتقال تامسون","پرتقال والنسیا","پرتقال خونی","پرتقال محلی","نارنگی انشو","نارنگی کلمانتین","نارنگی پیج","نارنج","لیمو شیرین","لیمو ترش","گریپ‌فروت"})
                {q.Parameters.Clear();q.CommandText="INSERT INTO CargoTypes(Name,LossExact,PriceExact,IsActive) VALUES(@name,'0','0',1)";q.Parameters.AddWithValue("@name",name);q.ExecuteNonQuery();}
                foreach(var item in new[]{new[]{"سبد پلاستیکی ۵۰۰ گرمی","0.5","#70A9D6"},new[]{"سبد پلاستیکی ۷۰۰ گرمی","0.7","#88B58D"},new[]{"سبد پلاستیکی ۱۰۰۰ گرمی","1","#E1B86A"},new[]{"کارتن ۳۰۰ گرمی","0.3","#CDA987"}})
                {q.Parameters.Clear();q.CommandText="INSERT INTO Baskets(Name,TareExact,ColorHex,IsActive) VALUES(@name,@tare,@color,1)";q.Parameters.AddWithValue("@name",item[0]);q.Parameters.AddWithValue("@tare",item[1]);q.Parameters.AddWithValue("@color",item[2]);q.ExecuteNonQuery();}
                q.Parameters.Clear();q.CommandText="INSERT INTO CargoBaskets(CargoId,BasketId,ProductName,IsActive) SELECT c.Id,b.Id,c.Name||' ـ '||b.Name,1 FROM CargoTypes c CROSS JOIN Baskets b WHERE c.Name IN ('پرتقال تامسون','نارنگی انشو') AND b.TareExact='0.5'";q.ExecuteNonQuery();tx.Commit();
            }
        }
    }
}
