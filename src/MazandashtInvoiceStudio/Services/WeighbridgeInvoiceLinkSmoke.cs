using System;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    internal static class WeighbridgeInvoiceLinkSmoke
    {
        internal static void Run()
        {
            string originalDirectory = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            string originalSkipCatalog = Environment.GetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG");
            string testDirectory = Path.Combine(Path.GetTempPath(), "Mazan-Weighbridge-Invoice-Smoke-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(testDirectory);
            try
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", testDirectory);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG", "1");
                VerifyLegacyDateSnapshotBackfill();
                Database.Initialize();
                Assert(MaxMigrationVersion() >= InvoiceLineEventDateUpgrade.Version && HasColumn("InvoiceLines", "WeighbridgeEventDateFA"),
                    "The isolated smoke database did not reach the event-date snapshot schema.");

                string accountCode = "WB-SMOKE-001";
                string accountName = "حساب ساختگی باسکول";
                DateTime time = new DateTime(2026, 8, 17, 13, 12, 11, DateTimeKind.Local);
                WeighbridgeLedgerEntry defaults = WeighbridgeInvoiceLinkService.CreateQuickEntry(
                    accountCode, accountName, "purchase", time, "۱۲ ب ۳۴۵ ۶۷", "قائم‌شهر");
                Assert(defaults.EventDateFA == Core.JalaliDate.Format(time.Date) && defaults.EventTime == "13:12:11" &&
                    defaults.OperationDisplay == "خرید" && defaults.AccountCode == accountCode && defaults.AccountDisplay == accountName &&
                    defaults.VehiclePlate == "12 ب 345 67" && defaults.DestinationCity == "قائم‌شهر",
                    "Quick invoice entry did not default the current local date/time, operation and selected party.");

                long invoicesBeforeManual = Count("Invoices");
                long linesBeforeManual = Count("InvoiceLines");
                long paymentsBeforeManual = Count("Payments");
                long customersBeforeManual = Count("Customers");
                long keysBeforeManual = Count("FinancialImportKeys");
                WeighbridgeLedgerEntry firstEntry = Entry(defaults, "پرتقال آزمایشی", "3", "100.125001");
                firstEntry.EventDateFA = "1404/09/12";
                firstEntry.DriverName = "رانندهٔ ردیف مستقل";
                firstEntry.DriverPhone = "09121112222";
                string firstManualBackup = WeighbridgeLedgerService.SaveManual(firstEntry, out string firstManualRecordId);
                Assert(!string.IsNullOrWhiteSpace(firstManualBackup) && File.Exists(firstManualBackup) &&
                    !string.IsNullOrWhiteSpace(firstManualRecordId) &&
                    WeighbridgeLedgerService.LoadRows().Any(row => row.RecordId == firstManualRecordId),
                    "Manual weighbridge save did not return its persisted record ID separately from the backup path.");
                WeighbridgeLedgerRecord independentRecord = WeighbridgeLedgerService.LoadRows().Single(row => row.RecordId == firstManualRecordId);
                Assert(string.IsNullOrWhiteSpace(independentRecord.InvoiceUid) && independentRecord.WorkflowStatus == "محاسبه نشده" &&
                    independentRecord.VehiclePlate == "12 ب 345 67" && independentRecord.DriverName == "رانندهٔ ردیف مستقل" &&
                    independentRecord.DriverPhone == "09121112222" && independentRecord.DestinationCity == "قائم‌شهر",
                    "An independently registered weighbridge row must begin unlinked in the initial state and retain its plate, driver and destination.");
                WeighbridgeLedgerEntry secondDefaults = WeighbridgeInvoiceLinkService.CreateQuickEntry(
                    accountCode, accountName, "purchase", time.AddSeconds(1), "12 ب 345 67");
                Assert(secondDefaults.DriverName == "رانندهٔ ردیف مستقل" && secondDefaults.DriverPhone == "09121112222",
                    "Quick weighbridge entry did not restore the latest driver combination when a saved plate was found.");
                WeighbridgeLedgerService.SaveManual(Entry(secondDefaults, "نارنگی آزمایشی", "2", "75.5"));
                WeighbridgeLedgerEntry saleDefaults = WeighbridgeInvoiceLinkService.CreateQuickEntry(accountCode, accountName, "sale", time.AddSeconds(2));
                WeighbridgeLedgerService.SaveManual(Entry(saleDefaults, "لیمو آزمایشی", "1", "25"));
                WeighbridgeLedgerEntry invalidSaleAmount = Entry(saleDefaults, "فروش با مبلغ نامعتبر", "1", "25");
                invalidSaleAmount.Amount = "10000";
                int rowsBeforeInvalidAmount = WeighbridgeLedgerService.LoadRows().Count;
                bool invalidSaleAmountRejected = false;
                try { WeighbridgeLedgerService.SaveManual(invalidSaleAmount); }
                catch (InvalidOperationException ex) { invalidSaleAmountRejected = ex.Message.Contains("فقط برای عملیات"); }
                Assert(invalidSaleAmountRejected && WeighbridgeLedgerService.LoadRows().Count == rowsBeforeInvalidAmount,
                    "The manual persistence boundary accepted an amount for a sale operation or left a row behind.");

                WeighbridgeLedgerEntry incomeDefaults = WeighbridgeInvoiceLinkService.CreateQuickEntry(accountCode, accountName, "purchase", time.AddSeconds(3));
                WeighbridgeLedgerEntry incomeEntry = Entry(incomeDefaults, "درآمد آزمایشی", "1", "25");
                incomeEntry.OperationDisplay = "درآمد";
                incomeEntry.Amount = "۱۲۵۰۰۰";
                WeighbridgeLedgerService.SaveManual(incomeEntry, out string incomeRecordId);
                WeighbridgeLedgerRecord storedIncome = WeighbridgeLedgerService.LoadRows().Single(row => row.RecordId == incomeRecordId);
                Assert(storedIncome.OperationDisplay == "درآمد" && storedIncome.Amount == "125000",
                    "A permitted manual income amount did not survive persistence and reload.");

                var importSource = new DataTable();
                foreach (string header in new[] { "Date", "Time", "Operation", "Account Code", "Account Name", "Citrus Type", "Basket Count", "Scale Weight" })
                    importSource.Columns.Add(header);
                importSource.Rows.Add(incomeDefaults.EventDateFA, time.AddSeconds(4).ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                    "فروش", accountCode, accountName, "محصول وارداتی", "1", "25");
                WeighbridgeImportPlan tamperedImport = WeighbridgeImportWizard.BuildPreview(importSource,
                    WeighbridgeImportWizard.SuggestMapping(importSource));
                Assert(!tamperedImport.HasErrors, "A valid amount-free batch import could not be prepared for the persistence-boundary smoke test.");
                tamperedImport = WeighbridgeImportService.Analyze(tamperedImport);
                Assert(tamperedImport.CanCommit && tamperedImport.PersistenceOperations.Count == 1,
                    "A valid batch import did not produce one persistence operation.");
                tamperedImport.PersistenceOperations[0].Payload["WEIGH.AMOUNT_IRR"] = "10000";
                int rowsBeforeTamperedImport = WeighbridgeLedgerService.LoadRows().Count;
                bool tamperedImportRejected = false;
                try { WeighbridgeImportService.Commit(tamperedImport); }
                catch (InvalidOperationException ex) { tamperedImportRejected = ex.Message.Contains("فقط برای عملیات"); }
                Assert(tamperedImportRejected && WeighbridgeLedgerService.LoadRows().Count == rowsBeforeTamperedImport,
                    "The batch commit boundary accepted a sale amount or persisted the tampered row.");

                Assert(Count("Invoices") == invoicesBeforeManual && Count("InvoiceLines") == linesBeforeManual &&
                    Count("Payments") == paymentsBeforeManual && Count("Customers") == customersBeforeManual &&
                    Count("FinancialImportKeys") == keysBeforeManual,
                    "Manual weighbridge entries changed invoice, payment, customer or financial-import tables.");

                AuthenticatedUserSession originalSession = UserSecurityService.CurrentSession;
                try
                {
                    UserSecurityService.ActivateSession(new AuthenticatedUserSession
                    {
                        UserId = "weighbridge-operator-service-smoke", Username = "weighbridge-operator-service-smoke",
                        DisplayName = "اپراتور آزمون سرویس باسکول", Role = "operator", IsTestSession = true
                    });
                    Assert(UserSecurityService.HasPermission(AppPermission.ViewWeighbridgeLedger) &&
                        UserSecurityService.HasPermission(AppPermission.EditWeighbridgeLedger) &&
                        !UserSecurityService.HasPermission(AppPermission.ImportWeighbridgeLedger),
                        "The operator role did not separate manual editing from batch-import authorization.");
                    WeighbridgeLedgerEntry operatorDefaults = WeighbridgeInvoiceLinkService.CreateQuickEntry(
                        "WB-SMOKE-OPERATOR", "حساب اپراتور آزمون", "purchase", time.AddMinutes(1));
                    string operatorRecordId;
                    WeighbridgeLedgerService.SaveManual(Entry(operatorDefaults, "محصول اپراتور آزمون", "1", "12.5"),
                        out operatorRecordId);
                    Assert(!string.IsNullOrWhiteSpace(operatorRecordId) &&
                        WeighbridgeLedgerService.LoadRows().Any(row => row.RecordId == operatorRecordId),
                        "The operator could not use the authorized manual-write path without batch-import permission.");
                    bool operatorImportDenied = false;
                    try { WeighbridgeImportService.CommitBatch(null); }
                    catch (UnauthorizedAccessException) { operatorImportDenied = true; }
                    Assert(operatorImportDenied, "The operator passed the direct batch-import service boundary.");
                }
                finally
                {
                    if (originalSession != null) UserSecurityService.ActivateSession(originalSession);
                    else UserSecurityService.ClearSession();
                }

                var available = WeighbridgeInvoiceLinkService.LoadRowsForAccount(accountCode, "", "purchase");
                Assert(available.Count == 2 && available.All(row => row.OperationDisplay == "خرید" && string.IsNullOrWhiteSpace(row.InvoiceUid)),
                    "Selecting a party did not return only its available rows for the matching invoice direction.");
                WeighbridgeLedgerRecord first = available.Single(row => row.ProductDisplay == "پرتقال آزمایشی");
                WeighbridgeLedgerRecord second = available.Single(row => row.ProductDisplay == "نارنگی آزمایشی");
                Assert(first.RecordId == firstManualRecordId, "The returned manual-record ID did not identify the selected ledger row.");
                Assert(first.BasketTypeDisplay == "سبد حمل آزمایشی" && first.ManualTareKg == "0.5",
                    "The independent weighbridge row did not retain its transport basket type and tare snapshot.");
                VerifyBasketTypeResolution();

                Invoice invoice = NewInvoice(accountCode, accountName, "خرید");
                invoice.Lines.Add(Line(first, 1000m));
                long invoicesBeforeLink = Count("Invoices");
                long basketTransactionsBeforeLink = Count("BasketTransactions");
                AuthenticatedUserSession originalLinkSession = UserSecurityService.CurrentSession;
                bool viewerInvoiceLinkDenied = false;
                try
                {
                    UserSecurityService.ActivateSession(new AuthenticatedUserSession
                    {
                        UserId = "weighbridge-viewer-link-smoke", Username = "weighbridge-viewer-link-smoke",
                        DisplayName = "مشاهده‌گر آزمون پیوند باسکول", Role = "viewer", IsTestSession = true
                    });
                    try { Database.SaveInvoice(invoice); }
                    catch (UnauthorizedAccessException) { viewerInvoiceLinkDenied = true; }
                }
                finally
                {
                    if (originalLinkSession != null) UserSecurityService.ActivateSession(originalLinkSession);
                    else UserSecurityService.ClearSession();
                }
                Assert(viewerInvoiceLinkDenied && Count("Invoices") == invoicesBeforeLink,
                    "A view-only user wrote an invoice or weighbridge link through Database.SaveInvoice.");
                AssertRow(first.RecordId, "", "محاسبه نشده", "پرتقال آزمایشی", "3", "100.125001");

                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "UPDATE WeighbridgeRows SET GrossWeightExact='not-a-number' WHERE RecordID=@id";
                    command.Parameters.AddWithValue("@id", first.RecordId);
                    command.ExecuteNonQuery();
                }
                bool invalidWeighbridgeValueRejected = false;
                try { Database.SaveInvoice(invoice); }
                catch (InvalidOperationException) { invalidWeighbridgeValueRejected = true; }
                finally
                {
                    using (var connection = Database.Open())
                    using (var command = connection.CreateCommand())
                    {
                        command.CommandText = "UPDATE WeighbridgeRows SET GrossWeightExact='100.125001' WHERE RecordID=@id";
                        command.Parameters.AddWithValue("@id", first.RecordId);
                        command.ExecuteNonQuery();
                    }
                }
                Assert(invalidWeighbridgeValueRejected && Count("Invoices") == invoicesBeforeLink,
                    "An invalid exact weighbridge column bypassed the payload-integrity guard or left an invoice behind.");
                Database.SaveInvoice(invoice);
                Invoice loaded = Database.LoadInvoiceByUid(invoice.Uid);
                Assert(loaded != null && loaded.Lines.Count == 1 && loaded.Lines[0].WeighbridgeRecordId == first.RecordId &&
                    loaded.Lines[0].BasketCount == 3 && loaded.Lines[0].WeighbridgeEventDateFA == first.EventDateFA &&
                    loaded.Lines[0].WeighbridgeEventDateLabel == "۱۴۰۴/۰۹/۱۲" &&
                    !string.IsNullOrWhiteSpace(loaded.Lines[0].WeighbridgePayloadHashSnapshot) &&
                    loaded.Lines[0].WeighbridgeInvoiceUidSnapshot == invoice.Uid &&
                    loaded.Options.VehiclePlate == "" && loaded.Options.DriverName == "" && loaded.Options.DriverPhone == "",
                    "The selected weighbridge basket count, event-date snapshot, source link or hash did not survive an invoice save/load.");
                WeighbridgeLedgerRecord linkedDriverRow = WeighbridgeLedgerService.LoadRows().Single(row => row.RecordId == first.RecordId);
                Assert(linkedDriverRow.InvoiceUid == invoice.Uid && linkedDriverRow.VehiclePlate == "12 ب 345 67" &&
                    linkedDriverRow.DriverName == "رانندهٔ ردیف مستقل" && linkedDriverRow.DriverPhone == "09121112222",
                    "Linking a weighbridge row to a purchase invoice overwrote its row-scoped plate or driver payload.");
                Assert(Count("BasketTransactions") == basketTransactionsBeforeLink,
                    "Linking a purchase weighbridge row created a basket-ledger transaction for transport packaging.");
                Invoice stale = Database.LoadInvoiceByUid(invoice.Uid);
                AssertRow(first.RecordId, invoice.Uid, WeighbridgeInvoiceLinkService.DraftLinkedWorkflowStatus, "پرتقال آزمایشی", "3", "100.125001");

                loaded.Lines[0].ProductName = "پرتقال ممتاز آزمایشی";
                loaded.Lines[0].BasketCount = 4;
                loaded.Lines[0].GrossWeight = 101.750m;
                Database.SaveInvoice(loaded);
                AssertRow(first.RecordId, invoice.Uid, WeighbridgeInvoiceLinkService.DraftLinkedWorkflowStatus, "پرتقال ممتاز آزمایشی", "4", "101.75");
                AssertEvent("WEIGH_INVOICE_EDIT", first.RecordId);

                stale.Lines[0].BasketCount = 5;
                bool staleEditRejected = false;
                try { Database.SaveInvoice(stale); }
                catch (InvalidOperationException) { staleEditRejected = true; }
                Assert(staleEditRejected, "A stale invoice overwrote a weighbridge row changed after the invoice was loaded.");
                AssertRow(first.RecordId, invoice.Uid, WeighbridgeInvoiceLinkService.DraftLinkedWorkflowStatus, "پرتقال ممتاز آزمایشی", "4", "101.75");

                var invoiceRows = WeighbridgeInvoiceLinkService.LoadRowsForAccount(accountCode, invoice.Uid, "purchase");
                Assert(invoiceRows.Count == 2 && invoiceRows.Any(row => row.RecordId == first.RecordId) && invoiceRows.Any(row => row.RecordId == second.RecordId),
                    "The selected party's invoice did not retain its own linked row and the other free matching row.");

                loaded.Status = "صادرشده";
                Database.SaveInvoice(loaded);
                AssertRow(first.RecordId, invoice.Uid, WeighbridgeInvoiceLinkService.InvoicedWorkflowStatus,
                    "پرتقال ممتاز آزمایشی", "4", "101.75");
                AssertEvent("WEIGH_INVOICE_ISSUE", first.RecordId);

                Invoice issued = Database.LoadInvoiceByUid(invoice.Uid);
                issued.Lines[0].GrossWeight = 202m;
                bool issuedEditRejected = false;
                try { Database.SaveInvoice(issued); }
                catch (InvalidOperationException) { issuedEditRejected = true; }
                Assert(issuedEditRejected, "Editing a linked issued invoice bypassed the explicitly out-of-scope correction stage.");
                AssertRow(first.RecordId, invoice.Uid, WeighbridgeInvoiceLinkService.InvoicedWorkflowStatus,
                    "پرتقال ممتاز آزمایشی", "4", "101.75");

                Invoice duplicate = NewInvoice(accountCode, accountName, "خرید");
                duplicate.Lines.Add(Line(first, 1000m));
                bool secondInvoiceRejected = false;
                try { Database.SaveInvoice(duplicate); }
                catch (InvalidOperationException) { secondInvoiceRejected = true; }
                Assert(secondInvoiceRejected, "A weighbridge row was linked to more than one invoice.");

                WeighbridgeLedgerEntry thirdDefaults = WeighbridgeInvoiceLinkService.CreateQuickEntry(
                    accountCode, accountName, "purchase", time.AddSeconds(5));
                WeighbridgeLedgerService.SaveManual(Entry(thirdDefaults, "سیب آزمایشی", "4", "90"), out string thirdRecordId);
                WeighbridgeLedgerEntry fourthDefaults = WeighbridgeInvoiceLinkService.CreateQuickEntry(
                    accountCode, accountName, "purchase", time.AddSeconds(6));
                WeighbridgeLedgerService.SaveManual(Entry(fourthDefaults, "گلابی آزمایشی", "5", "110"), out string fourthRecordId);
                WeighbridgeLedgerRecord third = WeighbridgeLedgerService.LoadRows().Single(row => row.RecordId == thirdRecordId);
                WeighbridgeLedgerRecord fourth = WeighbridgeLedgerService.LoadRows().Single(row => row.RecordId == fourthRecordId);

                Invoice multipleLinks = NewInvoice(accountCode, accountName, "خرید");
                multipleLinks.Lines.Add(Line(third, 1000m));
                multipleLinks.Lines.Add(Line(fourth, 1000m));
                Database.SaveInvoice(multipleLinks);
                Invoice savedMultipleLinks = Database.LoadInvoiceByUid(multipleLinks.Uid);
                Assert(savedMultipleLinks != null && savedMultipleLinks.Lines.Count == 2 &&
                    savedMultipleLinks.Lines.All(line => !string.IsNullOrWhiteSpace(line.WeighbridgeRecordId)) &&
                    savedMultipleLinks.Lines.Select(line => line.WeighbridgeRecordId).Distinct().Count() == 2 &&
                    WeighbridgeLedgerService.LoadRows().Count(row => row.InvoiceUid == multipleLinks.Uid) == 2,
                    "A purchase invoice could not retain a separate weighbridge row for each linked line.");

                Invoice autoPurchase = NewInvoice(accountCode, accountName, "خرید");
                autoPurchase.Options.VehiclePlate = "۱۲ ب ۳۴۵ ۶۷";
                autoPurchase.Options.DriverName = "رانندهٔ فاکتور خرید؛ نباید ذخیره شود";
                autoPurchase.Options.DriverPhone = "09121234567";
                autoPurchase.Options.DestinationCity = "ساری";
                autoPurchase.Lines.Add(new InvoiceLine
                {
                    ProductName = "نارنج خودکار آزمایشی", BasketName = "سبد خودکار", BasketCount = 3,
                    TarePerBasket = .25m, GrossWeight = 80.125m, Price = 900m
                });
                autoPurchase.Lines.Add(new InvoiceLine
                {
                    ProductName = "نارنگی خودکار آزمایشی", BasketName = "سبد آبی", BasketCount = 2,
                    TarePerBasket = .5m, GrossWeight = 60.75m, Price = 850m
                });
                Database.SaveInvoice(autoPurchase);
                Invoice savedAutoPurchase = Database.LoadInvoiceByUid(autoPurchase.Uid);
                var autoRows = WeighbridgeLedgerService.LoadRows().Where(row => row.InvoiceUid == autoPurchase.Uid).ToList();
                Assert(savedAutoPurchase != null && savedAutoPurchase.Lines.Count == 2 &&
                    savedAutoPurchase.Lines.All(line => !string.IsNullOrWhiteSpace(line.WeighbridgeRecordId) &&
                        autoRows.Any(row => row.RecordId == line.WeighbridgeRecordId &&
                            line.WeighbridgeEventDateFA == row.EventDateFA &&
                            line.BasketCount == int.Parse(row.BasketCount, CultureInfo.InvariantCulture))) &&
                    savedAutoPurchase.Options.VehiclePlate == "" && savedAutoPurchase.Options.DriverName == "" && savedAutoPurchase.Options.DriverPhone == "" &&
                    autoRows.Count == 2 && autoRows.Select(row => row.RecordId).Distinct().Count() == 2 &&
                    autoRows.All(row => row.VehiclePlate == "" && row.DriverName == "" && row.DriverPhone == "") &&
                    autoRows.Any(row => row.AccountCode == accountCode && row.AccountDisplay == accountName &&
                        row.ProductDisplay == "نارنج خودکار آزمایشی" && row.BasketCount == "3" && row.GrossWeight == "80.125" &&
                        row.DestinationCity == "ساری" && !string.IsNullOrWhiteSpace(row.EventDateFA) && !string.IsNullOrWhiteSpace(row.EventTime)) &&
                    autoRows.Any(row => row.AccountCode == accountCode && row.AccountDisplay == accountName &&
                        row.ProductDisplay == "نارنگی خودکار آزمایشی" && row.BasketCount == "2" && row.GrossWeight == "60.75"),
                    "Saving a purchase draft did not create one row per invoice line while keeping invoice-level plate/driver data out of the purchase and its generated weighbridge rows.");
                Database.SaveInvoice(autoPurchase);
                Assert(WeighbridgeLedgerService.LoadRows().Count(row => row.InvoiceUid == autoPurchase.Uid) == 2,
                    "Saving the same purchase draft more than once created duplicate weighbridge rows.");
                autoPurchase.Status = "صادرشده";
                Database.SaveInvoice(autoPurchase);
                var issuedAutoRows = WeighbridgeLedgerService.LoadRows().Where(row => row.InvoiceUid == autoPurchase.Uid).ToList();
                Assert(issuedAutoRows.Count == 2 && issuedAutoRows.All(row =>
                    row.WorkflowStatus == WeighbridgeInvoiceLinkService.InvoicedWorkflowStatus),
                    "Issuing a purchase invoice did not issue every line's linked weighbridge row.");
                foreach (WeighbridgeLedgerRecord row in issuedAutoRows) AssertEvent("WEIGH_INVOICE_ISSUE", row.RecordId);

                Invoice pendingSale = NewInvoice(accountCode, accountName, "فروش");
                pendingSale.Lines.Add(new InvoiceLine { ProductName = "فروش بدون ردیف انتخابی", GrossWeight = 42m, Price = 500m });
                Database.SaveInvoice(pendingSale);
                Invoice savedPendingSale = Database.LoadInvoiceByUid(pendingSale.Uid);
                Assert(savedPendingSale != null && savedPendingSale.Lines.All(line => string.IsNullOrWhiteSpace(line.WeighbridgeRecordId)) &&
                    !WeighbridgeLedgerService.LoadRows().Any(row => row.InvoiceUid == pendingSale.Uid),
                    "Saving a sale guessed a one-row-per-invoice or combined-weight policy before the outbound workflow was defined.");

                Invoice draftToUnlink = NewInvoice(accountCode, accountName, "خرید");
                draftToUnlink.Lines.Add(Line(second, 900m));
                Database.SaveInvoice(draftToUnlink);
                Invoice staleLink = Database.LoadInvoiceByUid(draftToUnlink.Uid);
                draftToUnlink.Lines[0].WeighbridgeRecordId = "";
                bool implicitUnlinkRejected = false;
                try { Database.SaveInvoice(draftToUnlink); }
                catch (InvalidOperationException) { implicitUnlinkRejected = true; }
                Assert(implicitUnlinkRejected, "A normal invoice save silently detached the weighbridge row without the explicit unlink action.");
                AssertRow(second.RecordId, draftToUnlink.Uid, WeighbridgeInvoiceLinkService.DraftLinkedWorkflowStatus, "نارنگی آزمایشی", "2", "75.5");
                Database.SaveInvoiceAfterWeighbridgeUnlink(draftToUnlink);
                AssertRow(second.RecordId, "", "محاسبه نشده", "نارنگی آزمایشی", "2", "75.5");
                bool staleRelinkRejected = false;
                try { Database.SaveInvoice(staleLink); }
                catch (InvalidOperationException) { staleRelinkRejected = true; }
                Assert(staleRelinkRejected, "A stale invoice silently re-linked a row that had already been explicitly unlinked.");
                AssertRow(second.RecordId, "", "محاسبه نشده", "نارنگی آزمایشی", "2", "75.5");
                AssertEvent("WEIGH_INVOICE_UNLINK", second.RecordId);

                WeighbridgeLedgerRecord saleRow = WeighbridgeLedgerService.LoadRows()
                    .Single(row => row.ProductDisplay == "لیمو آزمایشی" && row.OperationDisplay == "فروش");
                Invoice saleInvoice = NewInvoice(accountCode, accountName, "فروش");
                saleInvoice.ManualNetAmount = 25m;
                saleInvoice.Lines.Add(Line(saleRow, 1000m));
                Database.SaveInvoice(saleInvoice);
                Invoice loadedSale = Database.LoadInvoiceByUid(saleInvoice.Uid);
                Assert(loadedSale != null && loadedSale.Options.Kind == "sale" && loadedSale.Lines.Count == 1 &&
                    loadedSale.Lines[0].WeighbridgeRecordId == saleRow.RecordId &&
                    loadedSale.Lines[0].WeighbridgeInvoiceUidSnapshot == saleInvoice.Uid,
                    "A weighbridge sales row did not retain its one-to-one invoice UID link after reload.");
                loadedSale.Lines[0].ProductName = "لیمو ممتاز آزمایشی";
                loadedSale.Lines[0].BasketCount = 2;
                loadedSale.Lines[0].GrossWeight = 26m;
                Database.SaveInvoice(loadedSale);
                AssertRow(saleRow.RecordId, saleInvoice.Uid, WeighbridgeInvoiceLinkService.DraftLinkedWorkflowStatus, "لیمو ممتاز آزمایشی", "2", "25");
                AssertEvent("WEIGH_INVOICE_EDIT", saleRow.RecordId);

                loadedSale.Status = "صادرشده";
                bool mismatchedGrossWeightIssueRejected = false;
                try { Database.SaveInvoice(loadedSale); }
                catch (InvalidOperationException ex) { mismatchedGrossWeightIssueRejected = ex.Message.Contains("وزن ناخالص"); }
                Assert(mismatchedGrossWeightIssueRejected &&
                    Database.LoadInvoiceByUid(saleInvoice.Uid)?.Status == "پیش‌نویس",
                    "Issuing a linked sale with a gross weight different from its outbound scale reading was not blocked transactionally.");
                AssertRow(saleRow.RecordId, saleInvoice.Uid, WeighbridgeInvoiceLinkService.DraftLinkedWorkflowStatus,
                    "لیمو ممتاز آزمایشی", "2", "25");

                loadedSale.Status = "پیش‌نویس";
                loadedSale.Lines[0].GrossWeight = 25m;
                Database.SaveInvoice(loadedSale);
                loadedSale.Status = "صادرشده";
                Database.SaveInvoice(loadedSale);
                Invoice issuedSale = Database.LoadInvoiceByUid(saleInvoice.Uid);
                Assert(issuedSale.InvoiceAmountSnapshot == 25m && issuedSale.Total == 25m &&
                    issuedSale.Lines[0].WeighbridgeRecordId == saleRow.RecordId,
                    "Issuing a sales invoice from the linked weighbridge row changed its independent amount snapshot or source link.");
                AssertRow(saleRow.RecordId, saleInvoice.Uid, WeighbridgeInvoiceLinkService.InvoicedWorkflowStatus,
                    "لیمو ممتاز آزمایشی", "2", "25");
                AssertEvent("WEIGH_INVOICE_ISSUE", saleRow.RecordId);

                WeighbridgeLedgerEntry saleSecondDefaults = WeighbridgeInvoiceLinkService.CreateQuickEntry(
                    accountCode, accountName, "sale", time.AddSeconds(7));
                WeighbridgeLedgerService.SaveManual(Entry(saleSecondDefaults, "کیوی آزمایشی", "1", "12.5"), out string saleSecondRecordId);
                WeighbridgeLedgerEntry saleThirdDefaults = WeighbridgeInvoiceLinkService.CreateQuickEntry(
                    accountCode, accountName, "sale", time.AddSeconds(8));
                WeighbridgeLedgerService.SaveManual(Entry(saleThirdDefaults, "انار آزمایشی", "2", "18"), out string saleThirdRecordId);
                WeighbridgeLedgerRecord saleSecond = WeighbridgeLedgerService.LoadRows().Single(row => row.RecordId == saleSecondRecordId);
                WeighbridgeLedgerRecord saleThird = WeighbridgeLedgerService.LoadRows().Single(row => row.RecordId == saleThirdRecordId);
                Invoice explicitlyLinkedSaleRows = NewInvoice(accountCode, accountName, "فروش");
                explicitlyLinkedSaleRows.ManualNetAmount = 75m;
                explicitlyLinkedSaleRows.Lines.Add(Line(saleSecond, 1000m));
                explicitlyLinkedSaleRows.Lines.Add(Line(saleThird, 1000m));
                Database.SaveInvoice(explicitlyLinkedSaleRows);
                Assert(WeighbridgeLedgerService.LoadRows().Count(row => row.InvoiceUid == explicitlyLinkedSaleRows.Uid) == 2,
                    "A sale invoice could not preserve multiple explicitly selected scale rows without an automatic weight aggregation policy.");
                explicitlyLinkedSaleRows.Status = "صادرشده";
                Database.SaveInvoice(explicitlyLinkedSaleRows);
                Assert(WeighbridgeLedgerService.LoadRows().Where(row => row.InvoiceUid == explicitlyLinkedSaleRows.Uid).All(row =>
                    row.WorkflowStatus == WeighbridgeInvoiceLinkService.InvoicedWorkflowStatus),
                    "Issuing a sale invoice did not update each explicitly linked outbound scale row.");

                string invoiceDateSnapshot = loaded.Lines[0].WeighbridgeEventDateFA;
                string changedSourceDate = Core.JalaliDate.Format(new DateTime(2000, 1, 1));
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT PayloadJson,PayloadHash FROM WeighbridgeRows WHERE RecordID=@id";
                    command.Parameters.AddWithValue("@id", first.RecordId);
                    using (var reader = command.ExecuteReader())
                    {
                        Assert(reader.Read(), "The linked source row disappeared before the date-snapshot check.");
                        var payload = WeighbridgeImportService.ReadStoredPayload(reader.GetString(0), reader.GetString(1));
                        payload["WEIGH.EVENT_DATE"] = changedSourceDate;
                        string json = WeighbridgeImportService.SerializePayload(payload);
                        string hash = WeighbridgeImportService.HashPayload(payload);
                        reader.Close();
                        using (var update = connection.CreateCommand())
                        {
                            update.CommandText = "UPDATE WeighbridgeRows SET EventDateFA=@date,PayloadJson=@payload,PayloadHash=@hash WHERE RecordID=@id";
                            update.Parameters.AddWithValue("@date", changedSourceDate);
                            update.Parameters.AddWithValue("@payload", json);
                            update.Parameters.AddWithValue("@hash", hash);
                            update.Parameters.AddWithValue("@id", first.RecordId);
                            Assert(update.ExecuteNonQuery() == 1, "The source event date could not be changed for the snapshot regression check.");
                        }
                    }
                }
                Invoice afterSourceDateChange = Database.LoadInvoiceByUid(invoice.Uid);
                Assert(afterSourceDateChange != null && afterSourceDateChange.Lines.Count == 1 &&
                    afterSourceDateChange.Lines[0].WeighbridgeEventDateFA == invoiceDateSnapshot &&
                    afterSourceDateChange.Lines[0].WeighbridgeEventDateFA != changedSourceDate &&
                    WeighbridgeLedgerService.LoadRows().Single(row => row.RecordId == first.RecordId).EventDateFA == changedSourceDate,
                    "Changing the linked ledger event date changed the saved invoice-line date instead of preserving its link-time snapshot.");
            }
            finally
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", originalDirectory);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG", originalSkipCatalog);
                try { if (Directory.Exists(testDirectory)) Directory.Delete(testDirectory, true); }
                catch { }
            }
        }

        private static void VerifyLegacyDateSnapshotBackfill()
        {
            string activeDirectory = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            string migrationDirectory = Path.Combine(activeDirectory ?? Path.GetTempPath(), "LegacyEventDateMigration");
            try
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", migrationDirectory);
                Directory.CreateDirectory(migrationDirectory);
                using (var connection = new SQLiteConnection("Data Source=" + Database.DbPath + ";Version=3;Pooling=False;"))
                {
                    connection.Open();
                    using (var command = connection.CreateCommand())
                    {
                        command.CommandText = @"CREATE TABLE SchemaMigrations(Version INTEGER PRIMARY KEY,AppliedAt TEXT NOT NULL,Description TEXT NOT NULL);
CREATE TABLE InvoiceLines(Id INTEGER PRIMARY KEY,WeighbridgeRecordId TEXT);
CREATE TABLE WeighbridgeRows(RecordID TEXT PRIMARY KEY,EventDateFA TEXT NOT NULL);";
                        command.ExecuteNonQuery();
                    }
                    using (var command = connection.CreateCommand())
                    {
                        command.CommandText = "INSERT INTO SchemaMigrations(Version,AppliedAt,Description) VALUES(26,'legacy','v26')";
                        command.ExecuteNonQuery();
                        command.CommandText = "INSERT INTO WeighbridgeRows(RecordID,EventDateFA) VALUES('LEGACY-DATE-ROW','1404/09/12')";
                        command.ExecuteNonQuery();
                        command.CommandText = "INSERT INTO InvoiceLines(Id,WeighbridgeRecordId) VALUES(1,'LEGACY-DATE-ROW')";
                        command.ExecuteNonQuery();
                    }
                }

                InvoiceLineEventDateUpgrade.Migrate();
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT WeighbridgeEventDateFA FROM InvoiceLines WHERE Id=1";
                    Assert(Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture) == "1404/09/12" &&
                        MaxMigrationVersion() == InvoiceLineEventDateUpgrade.Version,
                        "The v27 migration did not backfill a linked invoice line's historical weighbridge event date.");
                }
            }
            finally
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", activeDirectory);
                try { if (Directory.Exists(migrationDirectory)) Directory.Delete(migrationDirectory, true); }
                catch { }
            }
        }

        private static int MaxMigrationVersion()
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COALESCE(MAX(Version),0) FROM SchemaMigrations";
                return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
            }
        }

        private static bool HasColumn(string table, string columnName)
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "PRAGMA table_info(" + table + ")";
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        if (string.Equals(Convert.ToString(reader["name"], CultureInfo.InvariantCulture), columnName, StringComparison.OrdinalIgnoreCase))
                            return true;
                return false;
            }
        }

        private static WeighbridgeLedgerEntry Entry(WeighbridgeLedgerEntry defaults, string product, string count, string gross)
        {
            return new WeighbridgeLedgerEntry
            {
                EventDateFA = defaults.EventDateFA,
                EventTime = defaults.EventTime,
                OperationDisplay = defaults.OperationDisplay,
                AccountCode = defaults.AccountCode,
                AccountDisplay = defaults.AccountDisplay,
                ProductDisplay = product,
                BasketTypeDisplay = "سبد حمل آزمایشی",
                BasketCount = count,
                ManualTareKg = "0.5",
                GrossWeight = gross,
                VehiclePlate = string.IsNullOrWhiteSpace(defaults.VehiclePlate) ? "12 ب 345 67" : defaults.VehiclePlate,
                DriverName = defaults.DriverName,
                DriverPhone = defaults.DriverPhone,
                DestinationCity = defaults.DestinationCity
            };
        }

        private static Invoice NewInvoice(string code, string name, string kind)
        {
            var invoice = new Invoice
            {
                InvoiceNumber = "WB-SMOKE-" + Guid.NewGuid().ToString("N").Substring(0, 10),
                CustomerCode = code,
                CustomerName = name,
                Status = "پیش‌نویس"
            };
            invoice.Options.Kind = kind == "خرید" ? "purchase" : "sale";
            return invoice;
        }

        private static InvoiceLine Line(WeighbridgeLedgerRecord record, decimal price)
        {
            return new InvoiceLine
            {
                WeighbridgeRecordId = record.RecordId,
                WeighbridgePayloadHashSnapshot = record.PayloadHash,
                WeighbridgeInvoiceUidSnapshot = record.InvoiceUid ?? "",
                ProductName = record.ProductDisplay,
                BasketCount = int.Parse(record.BasketCount, CultureInfo.InvariantCulture),
                GrossWeight = decimal.Parse(record.GrossWeight, CultureInfo.InvariantCulture),
                BasketName = record.BasketTypeDisplay,
                TarePerBasket = decimal.Parse(record.ManualTareKg, CultureInfo.InvariantCulture),
                Price = price
            };
        }

        private static void VerifyBasketTypeResolution()
        {
            var record = new WeighbridgeLedgerRecord
            {
                ProductDisplay = "پرتقال چندسبدی", ProductGroupDisplay = "پرتقال", BasketTypeDisplay = "سبد آبی",
                BasketCount = "3", GrossWeight = "100", ManualTareKg = ""
            };
            var products = new[]
            {
                new CatalogProduct { Name = "پرتقال چندسبدی", CargoName = "پرتقال", BasketId = 1, BasketName = "سبد سبز", TareKg = .5m },
                new CatalogProduct { Name = "پرتقال چندسبدی", CargoName = "پرتقال", BasketId = 2, BasketName = "سبد آبی", TareKg = .75m }
            };
            var baskets = new[]
            {
                new Basket { Id = 1, Name = "سبد سبز", TareKg = .5m },
                new Basket { Id = 2, Name = "سبد آبی", TareKg = .75m }
            };
            var line = new InvoiceLine();
            WeighbridgeInvoiceProductResolver.ApplyToLine(line, record, products, baskets, 0m, "nearest", true);
            Assert(line.BasketName == "سبد آبی" && line.BasketId == 2 && line.BasketCount == 3 &&
                line.TarePerBasket == .75m && line.BasketTareTotal == 2.25m && line.WeightBeforeLoss == 97.75m,
                "Weighbridge basket type did not select the matching tare and calculate fruit weight independently of product name.");

            record.ManualTareKg = ".625";
            var manualTareLine = new InvoiceLine();
            WeighbridgeInvoiceProductResolver.ApplyToLine(manualTareLine, record, products, baskets, 0m, "nearest", true);
            Assert(manualTareLine.TarePerBasket == .625m && manualTareLine.BasketTareTotal == 1.875m &&
                manualTareLine.WeightBeforeLoss == 98.125m,
                "Explicit weighbridge tare did not take precedence over the catalog basket tare.");

            record.BasketTypeDisplay = "سبد ثبت‌نشده";
            record.ManualTareKg = "";
            bool missingTareRejected = false;
            try { WeighbridgeInvoiceProductResolver.ApplyToLine(new InvoiceLine(), record, products, baskets, 0m, "nearest", true); }
            catch (InvalidOperationException) { missingTareRejected = true; }
            Assert(missingTareRejected, "A weighbridge row with an unknown transport basket and no explicit tare was linked with an unverified zero tare.");
            record.ManualTareKg = "-0.1";
            bool negativeTareRejected = false;
            try { WeighbridgeInvoiceProductResolver.ApplyToLine(new InvoiceLine(), record, products, baskets, 0m, "nearest", true); }
            catch (InvalidOperationException) { negativeTareRejected = true; }
            Assert(negativeTareRejected, "A negative manual basket tare was accepted for invoice calculation.");
        }

        private static void AssertRow(string recordId, string invoiceUid, string status,
            string product, string basketCount, string grossWeight)
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"SELECT InvoiceUid,WorkflowStatus,ProductDisplay,BasketCountExact,GrossWeightExact,PayloadJson,PayloadHash
FROM WeighbridgeRows WHERE RecordID=@id";
                command.Parameters.AddWithValue("@id", recordId);
                using (var reader = command.ExecuteReader())
                {
                    Assert(reader.Read(), "Expected weighbridge row was missing.");
                    string savedInvoiceUid = reader.IsDBNull(0) ? "" : reader.GetString(0);
                    Assert(savedInvoiceUid == (invoiceUid ?? "") && reader.GetString(1) == status &&
                        reader.GetString(2) == product && reader.GetString(3) == basketCount && reader.GetString(4) == grossWeight,
                        "Invoice save did not update the expected weighbridge record values or workflow state.");
                    var payload = WeighbridgeImportService.ReadStoredPayload(reader.GetString(5), reader.GetString(6));
                    Assert(payload["WEIGH.PRODUCT_DISPLAY"] == product && payload["WEIGH.BASKET_TYPE_DISPLAY"] == "سبد حمل آزمایشی" &&
                        payload["WEIGH.MANUAL_TARE_KG"] == "0.5" && payload["WEIGH.BASKET_COUNT"] == basketCount &&
                        payload["WEIGH.GROSS_WEIGHT_KG"] == grossWeight,
                        "The updated weighbridge payload, basket-type/tare snapshot or integrity hash did not round-trip.");
                }
            }
        }

        private static void AssertEvent(string eventType, string recordId)
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COUNT(*) FROM OperationEvents WHERE EventType=@type AND ReferenceID=@id AND Module='Weighbridge'";
                command.Parameters.AddWithValue("@type", eventType);
                command.Parameters.AddWithValue("@id", recordId);
                Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) > 0,
                    "Expected invoice-to-weighbridge audit event was missing: " + eventType);
            }
        }

        private static long Count(string table)
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COUNT(*) FROM " + table;
                return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
