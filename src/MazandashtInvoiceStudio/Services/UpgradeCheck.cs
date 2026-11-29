using System;
using System.IO;
using System.Linq;
namespace MazandashtInvoiceStudio.Services
{
    internal static class UpgradeCheck
    {
        internal static void Run()
        {
            var table=Database.LoadInvoices();
            if(table.Rows.Count!=3)throw new InvalidOperationException("Expected the three original v0.5 smoke invoices after upgrade.");
            bool exact=false,normal=false;
            foreach(System.Data.DataRow row in table.Rows)
            {
                var invoice=Database.LoadInvoiceByUid(Convert.ToString(row["شناسه یکتا"]));

                if(invoice.Lines.Count==2) { if(invoice.Lines[0].TarePerBasket!=0.5m || !invoice.Lines[0].BasketId.HasValue || invoice.Options.TaxPercent!=9 || invoice.Options.Freight!=123)throw new InvalidOperationException("v0.5 catalog snapshot lost.");continue; }
                if(invoice.Lines.Count!=1)throw new InvalidOperationException("Upgrade changed original invoice lines.");
                var line=invoice.Lines[0];
                if(line.Amount==0.02m && line.TarePerBasket==0.1m && line.GrossWeight==0.3m)exact=true;
                if(line.Amount==93000m && invoice.Balance==82500m && line.TarePerBasket==0.5m)normal=true;
                if(line.BasketId.HasValue || line.CargoId.HasValue)throw new InvalidOperationException("Upgrade guessed historical catalog references.");
            }
            if(!exact || !normal || Directory.GetFiles(DatabaseBackupService.BackupDirectory,"BeforeWorkspace-*.db").Length==0)
                throw new InvalidOperationException("Upgrade did not preserve exact snapshots or create backup.");
            File.WriteAllText(Path.Combine(Database.DataDirectory,"upgrade-test.log"),"PASS v0.5 to v0.6; invoices, exact decimals, snapshots and backup preserved");
        }
    }
}
