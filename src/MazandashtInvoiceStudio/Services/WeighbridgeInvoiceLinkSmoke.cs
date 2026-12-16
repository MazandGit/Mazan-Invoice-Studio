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
                Database.Initialize();
                Assert(Count("SchemaMigrations") >= 13, "The isolated smoke database did not reach schema v13.");

                string accountCode = "WB-SMOKE-001";
                string accountName = "حساب ساختگی باسکول";
                DateTime time = new DateTime(2026, 8, 17, 13, 12, 11, DateTimeKind.Local);
                WeighbridgeLedgerEntry defaults = WeighbridgeInvoiceLinkService.CreateQuickEntry(accountCode, accountName, "purchase", time);
                Assert(defaults.EventDateFA == Core.JalaliDate.Format(time.Date) && defaults.EventTime == "13:12:11" &&
                    defaults.OperationDisplay == "خرید" && defaults.AccountCode == accountCode && defaults.AccountDisplay == accountName,
                    "Quick invoice entry did not default the current local date/time, operation and selected party.");

                long invoicesBeforeManual = Count("Invoices");
                long linesBeforeManual = Count("InvoiceLines");
                long paymentsBeforeManual = Count("Payments");
                long customersBeforeManual = Count("Customers");
                long keysBeforeManual = Count("FinancialImportKeys");
                WeighbridgeLedgerService.SaveManual(Entry(defaults, "پرتقال آزمایشی", "3", "100.125001"));
                WeighbridgeLedgerEntry secondDefaults = WeighbridgeInvoiceLinkService.CreateQuickEntry(accountCode, accountName, "purchase", time.AddSeconds(1));
                WeighbridgeLedgerService.SaveManual(Entry(secondDefaults, "نارنگی آزمایشی", "2", "75.5"));
                WeighbridgeLedgerEntry saleDefaults = WeighbridgeInvoiceLinkService.CreateQuickEntry(accountCode, accountName, "sale", time.AddSeconds(2));
                WeighbridgeLedgerService.SaveManual(Entry(saleDefaults, "لیمو آزمایشی", "1", "25"));
                WeighbridgeLedgerEntry incompleteDefaults = WeighbridgeInvoiceLinkService.CreateQuickEntry(
                    accountCode, accountName, "sale", time.AddSeconds(4));
                WeighbridgeLedgerEntry incompleteEntry = Entry(incompleteDefaults, "", "", "");
                incompleteEntry.VehiclePlate = "";
                string incompleteBackup = WeighbridgeLedgerService.SaveManual(incompleteEntry);
                WeighbridgeLedgerRecord incomplete = WeighbridgeLedgerService.LoadRows()
                    .Single(row => row.EventDateFA == incompleteDefaults.EventDateFA && row.EventTime == incompleteDefaults.EventTime);
                Assert(File.Exists(incompleteBackup) && !incomplete.IsComplete && incomplete.WorkflowStatus == "در حال بررسی",
                    "The ledger did not persist an incomplete manual row in the review state.");
                bool incompleteApprovalRejected = false;
                try { WeighbridgeApprovalService.ApproveForInvoice(incomplete.RecordId, incomplete.PayloadHash,
                    incomplete.WorkflowStatus, incomplete.InvoiceUid); }
                catch (InvalidOperationException) { incompleteApprovalRejected = true; }
                Assert(incompleteApprovalRejected && WeighbridgeLedgerService.LoadRows()
                    .Single(row => row.RecordId == incomplete.RecordId).WorkflowStatus == "در حال بررسی",
                    "An incomplete manual row was approved or its review status changed after rejection.");

                string sparseDate = Core.JalaliDate.Format(time.Date);
                string sparseTime = time.AddSeconds(5).ToString("HH:mm:ss", CultureInfo.InvariantCulture);
                var sparseSource = new DataTable("SparseWeighbridgeImport") { Locale = CultureInfo.InvariantCulture };
                sparseSource.Columns.Add("Date");
                sparseSource.Columns.Add("Time");
                sparseSource.Rows.Add(sparseDate, sparseTime);
                WeighbridgeImportPlan sparseImport = WeighbridgeImportWizard.BuildPreview(sparseSource,
                    WeighbridgeImportWizard.SuggestMapping(sparseSource));
                Assert(!sparseImport.HasErrors && sparseImport.ValidRows == 1 && sparseImport.IncompleteRows == 1,
                    "A sparse workbook row with a valid natural key was not retained for review.");
                sparseImport = WeighbridgeImportService.Analyze(sparseImport);
                Assert(sparseImport.CanCommit && sparseImport.DatabaseAddedRows == 1,
                    "A sparse workbook row was not prepared as an independently reviewable insert.");
                string sparseBackup = WeighbridgeImportService.Commit(sparseImport);
                WeighbridgeLedgerRecord sparseSaved = WeighbridgeLedgerService.LoadRows().Single(row =>
                    row.EventDateFA == sparseDate && row.EventTime == sparseTime);
                Assert(File.Exists(sparseBackup) && !sparseSaved.IsComplete && sparseSaved.WorkflowStatus == "در حال بررسی",
                    "The workbook import did not persist a sparse row as incomplete review data.");

                Assert(Count("Invoices") == invoicesBeforeManual && Count("InvoiceLines") == linesBeforeManual &&
                    Count("Payments") == paymentsBeforeManual && Count("Customers") == customersBeforeManual &&
                    Count("FinancialImportKeys") == keysBeforeManual,
                    "Manual weighbridge entries changed invoice, payment, customer or financial-import tables.");

                WeighbridgeLedgerRecord firstUnapproved = WeighbridgeLedgerService.LoadRows()
                    .Single(row => row.ProductDisplay == "پرتقال آزمایشی");
                WeighbridgeLedgerRecord secondUnapproved = WeighbridgeLedgerService.LoadRows()
                    .Single(row => row.ProductDisplay == "نارنگی آزمایشی");
                var unapprovedRows = WeighbridgeInvoiceLinkService.LoadRowsForAccount(accountCode, "", "purchase");
                Assert(firstUnapproved.WorkflowStatus == "محاسبه نشده" && secondUnapproved.WorkflowStatus == "محاسبه نشده" &&
                    unapprovedRows.Count == 0,
                    "A complete manual row became available for invoice linking without explicit approval.");

                Invoice unapprovedLink = NewInvoice(accountCode, accountName, "خرید");
                unapprovedLink.Lines.Add(Line(secondUnapproved, 1000m));
                long invoicesBeforeUnapprovedLink = Count("Invoices");
                bool unapprovedLinkRejected = false;
                try { Database.SaveInvoice(unapprovedLink); }
                catch (InvalidOperationException) { unapprovedLinkRejected = true; }
                Assert(unapprovedLinkRejected && Count("Invoices") == invoicesBeforeUnapprovedLink,
                    "The invoice save accepted a complete but unapproved weighbridge row or left an invoice behind.");

                string firstApprovalBackup = WeighbridgeApprovalService.ApproveForInvoice(firstUnapproved.RecordId,
                    firstUnapproved.PayloadHash, firstUnapproved.WorkflowStatus, firstUnapproved.InvoiceUid);
                Assert(File.Exists(firstApprovalBackup), "Explicit weighbridge approval did not create its required backup.");
                WeighbridgeLedgerRecord first = WeighbridgeLedgerService.LoadRows().Single(row => row.RecordId == firstUnapproved.RecordId);
                bool staleApprovalRejected = false;
                try { WeighbridgeApprovalService.ApproveForInvoice(firstUnapproved.RecordId, firstUnapproved.PayloadHash,
                    firstUnapproved.WorkflowStatus, firstUnapproved.InvoiceUid); }
                catch (InvalidOperationException) { staleApprovalRejected = true; }
                Assert(staleApprovalRejected && first.WorkflowStatus == WeighbridgeApprovalService.ApprovedWorkflowStatus,
                    "A stale approval overwrote an already approved row or failed to preserve its approval.");
                AssertEvent("WEIGH_APPROVAL", first.RecordId);
                string secondApprovalBackup = WeighbridgeApprovalService.ApproveForInvoice(secondUnapproved.RecordId,
                    secondUnapproved.PayloadHash, secondUnapproved.WorkflowStatus, secondUnapproved.InvoiceUid);
                Assert(File.Exists(secondApprovalBackup), "The second complete row could not be independently approved.");
                WeighbridgeLedgerRecord second = WeighbridgeLedgerService.LoadRows().Single(row => row.RecordId == secondUnapproved.RecordId);
                string secondOriginalHash = second.PayloadHash;
                string samePayloadBackup = WeighbridgeImportService.UpdateManualEntry(second.RecordId, second.PayloadHash,
                    second.WorkflowStatus, second.InvoiceUid, Entry(secondDefaults, "نارنگی آزمایشی", "2", "75.5"));
                WeighbridgeLedgerRecord samePayloadEdit = WeighbridgeLedgerService.LoadRows().Single(row => row.RecordId == second.RecordId);
                Assert(File.Exists(samePayloadBackup) && samePayloadEdit.PayloadHash == secondOriginalHash &&
                    samePayloadEdit.WorkflowStatus == WeighbridgeApprovalService.ApprovedWorkflowStatus,
                    "An unchanged manual edit did not preserve its explicit approval and payload hash.");

                WeighbridgeLedgerEntry changedSecond = Entry(secondDefaults, "نارنگی آزمایشی", "2", "75.5");
                changedSecond.Description = "ویرایش پس از تأیید";
                string secondChangedHash = samePayloadEdit.PayloadHash;
                string changedPayloadBackup = WeighbridgeImportService.UpdateManualEntry(samePayloadEdit.RecordId,
                    samePayloadEdit.PayloadHash, samePayloadEdit.WorkflowStatus, samePayloadEdit.InvoiceUid, changedSecond);
                WeighbridgeLedgerRecord secondReview = WeighbridgeLedgerService.LoadRows().Single(row => row.RecordId == second.RecordId);
                Assert(File.Exists(changedPayloadBackup) && secondReview.WorkflowStatus == "در حال بررسی" &&
                    secondReview.PayloadHash != secondChangedHash &&
                    WeighbridgeInvoiceLinkService.LoadRowsForAccount(accountCode, "", "purchase").All(row => row.RecordId != second.RecordId),
                    "A changed manual payload did not revoke approval and hide the row from invoice linking.");
                bool staleManualEditRejected = false;
                try { WeighbridgeImportService.UpdateManualEntry(secondReview.RecordId, secondChangedHash,
                    WeighbridgeApprovalService.ApprovedWorkflowStatus, "", changedSecond); }
                catch (InvalidOperationException) { staleManualEditRejected = true; }
                Assert(staleManualEditRejected, "A stale manual edit overwrote a changed or re-reviewed weighbridge row.");
                WeighbridgeApprovalService.ApproveForInvoice(secondReview.RecordId, secondReview.PayloadHash,
                    secondReview.WorkflowStatus, secondReview.InvoiceUid);
                second = WeighbridgeLedgerService.LoadRows().Single(row => row.RecordId == secondReview.RecordId);

                WeighbridgeLedgerEntry importDefaults = WeighbridgeInvoiceLinkService.CreateQuickEntry(
                    accountCode, accountName, "purchase", time.AddSeconds(3));
                WeighbridgeLedgerEntry importEntry = Entry(importDefaults, "کیوی وارداتی", "1", "44.25");
                importEntry.Description = "ردیف وارداتی آزمایشی";
                WeighbridgeLedgerService.SaveManual(importEntry);
                WeighbridgeLedgerRecord importRecord = WeighbridgeLedgerService.LoadRows()
                    .Single(row => row.EventDateFA == importEntry.EventDateFA && row.EventTime == importEntry.EventTime);
                WeighbridgeApprovalService.ApproveForInvoice(importRecord.RecordId, importRecord.PayloadHash,
                    importRecord.WorkflowStatus, importRecord.InvoiceUid);
                importRecord = WeighbridgeLedgerService.LoadRows().Single(row => row.RecordId == importRecord.RecordId);
                string importApprovedHash = importRecord.PayloadHash;
                WeighbridgeImportPlan unchangedImport = BuildImportPlan(importRecord, WeighbridgeImportWizard.MergeDuplicateAction);
                Assert(!unchangedImport.HasErrors && unchangedImport.CanCommit,
                    "An unchanged duplicate import was not prepared as a safe no-change operation.");
                WeighbridgeImportService.Commit(unchangedImport);
                WeighbridgeLedgerRecord unchangedImportedRow = WeighbridgeLedgerService.LoadRows().Single(row => row.RecordId == importRecord.RecordId);
                Assert(unchangedImportedRow.WorkflowStatus == WeighbridgeApprovalService.ApprovedWorkflowStatus &&
                    unchangedImportedRow.PayloadHash == importApprovedHash,
                    "An unchanged workbook import did not preserve the explicit approval.");
                WeighbridgeImportPlan changedImport = BuildImportPlan(unchangedImportedRow,
                    WeighbridgeImportWizard.ReplaceDuplicateAction, descriptionOverride: "تغییر از واردسازی آزمایشی");
                Assert(!changedImport.HasErrors && changedImport.CanCommit,
                    "A changed duplicate import was not prepared for explicit replacement.");
                WeighbridgeImportService.Commit(changedImport);
                WeighbridgeLedgerRecord changedImportedRow = WeighbridgeLedgerService.LoadRows().Single(row => row.RecordId == importRecord.RecordId);
                Assert(changedImportedRow.WorkflowStatus == "در حال بررسی" && changedImportedRow.PayloadHash != importApprovedHash &&
                    WeighbridgeInvoiceLinkService.LoadRowsForAccount(accountCode, "", "purchase").All(row => row.RecordId != importRecord.RecordId),
                    "A changed workbook import retained approval or remained available for invoice linking.");

                var available = WeighbridgeInvoiceLinkService.LoadRowsForAccount(accountCode, "", "purchase");
                Assert(available.Count == 2 && available.All(row => row.OperationDisplay == "خرید" &&
                    string.IsNullOrWhiteSpace(row.InvoiceUid) && row.WorkflowStatus == WeighbridgeApprovalService.ApprovedWorkflowStatus),
                    "The invoice picker did not expose only explicitly approved rows for the matching party and direction.");

                Invoice invoice = NewInvoice(accountCode, accountName, "خرید");
                invoice.Lines.Add(Line(first, 1000m));
                long invoicesBeforeLink = Count("Invoices");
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
                    !string.IsNullOrWhiteSpace(loaded.Lines[0].WeighbridgePayloadHashSnapshot) &&
                    loaded.Lines[0].WeighbridgeInvoiceUidSnapshot == invoice.Uid,
                    "The one-to-one weighbridge source link or its hash snapshot did not survive an invoice save/load.");
                Invoice stale = Database.LoadInvoiceByUid(invoice.Uid);
                AssertRow(first.RecordId, invoice.Uid, WeighbridgeApprovalService.ApprovedWorkflowStatus,
                    "پرتقال آزمایشی", "3", "100.125001");

                loaded.Lines[0].ProductName = "پرتقال ممتاز آزمایشی";
                loaded.Lines[0].BasketCount = 4;
                loaded.Lines[0].GrossWeight = 101.750m;
                Database.SaveInvoice(loaded);
                AssertRow(first.RecordId, invoice.Uid, "در حال بررسی", "پرتقال ممتاز آزمایشی", "4", "101.75");
                AssertEvent("WEIGH_INVOICE_EDIT", first.RecordId);

                stale.Lines[0].BasketCount = 5;
                bool staleEditRejected = false;
                try { Database.SaveInvoice(stale); }
                catch (InvalidOperationException) { staleEditRejected = true; }
                Assert(staleEditRejected, "A stale invoice overwrote a weighbridge row changed after the invoice was loaded.");
                AssertRow(first.RecordId, invoice.Uid, "در حال بررسی", "پرتقال ممتاز آزمایشی", "4", "101.75");

                var invoiceRows = WeighbridgeInvoiceLinkService.LoadRowsForAccount(accountCode, invoice.Uid, "purchase");
                Assert(invoiceRows.Count == 2 && invoiceRows.Any(row => row.RecordId == first.RecordId) && invoiceRows.Any(row => row.RecordId == second.RecordId),
                    "The selected party's invoice did not retain its own linked row and the other free matching row.");

                Invoice issueWithoutReapproval = Database.LoadInvoiceByUid(invoice.Uid);
                issueWithoutReapproval.Status = "صادرشده";
                bool issueWithoutReapprovalRejected = false;
                try { Database.SaveInvoice(issueWithoutReapproval); }
                catch (InvalidOperationException) { issueWithoutReapprovalRejected = true; }
                Assert(issueWithoutReapprovalRejected && Database.LoadInvoiceByUid(invoice.Uid).Status == "پیش‌نویس",
                    "A changed weighbridge payload was issued without a fresh independent approval.");

                Invoice unlinkForReapproval = Database.LoadInvoiceByUid(invoice.Uid);
                unlinkForReapproval.Lines[0].WeighbridgeRecordId = "";
                unlinkForReapproval.Lines[0].WeighbridgePayloadHashSnapshot = null;
                unlinkForReapproval.Lines[0].WeighbridgeInvoiceUidSnapshot = null;
                Database.SaveInvoiceAfterWeighbridgeUnlink(unlinkForReapproval);
                AssertRow(first.RecordId, "", "در حال بررسی", "پرتقال ممتاز آزمایشی", "4", "101.75");
                WeighbridgeLedgerRecord released = WeighbridgeLedgerService.LoadRows().Single(row => row.RecordId == first.RecordId);
                WeighbridgeApprovalService.ApproveForInvoice(released.RecordId, released.PayloadHash,
                    released.WorkflowStatus, released.InvoiceUid);
                WeighbridgeLedgerRecord reapproved = WeighbridgeLedgerService.LoadRows().Single(row => row.RecordId == first.RecordId);
                Assert(reapproved.WorkflowStatus == WeighbridgeApprovalService.ApprovedWorkflowStatus,
                    "Explicit re-approval after unlink did not restore invoice eligibility.");
                Invoice relink = Database.LoadInvoiceByUid(invoice.Uid);
                relink.Lines[0].WeighbridgeRecordId = reapproved.RecordId;
                relink.Lines[0].WeighbridgePayloadHashSnapshot = reapproved.PayloadHash;
                relink.Lines[0].WeighbridgeInvoiceUidSnapshot = reapproved.InvoiceUid ?? "";
                Database.SaveInvoice(relink);
                loaded = Database.LoadInvoiceByUid(invoice.Uid);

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

                Invoice multipleLinks = NewInvoice(accountCode, accountName, "خرید");
                multipleLinks.Lines.Add(Line(second, 1000m));
                multipleLinks.Lines.Add(Line(first, 1000m));
                bool multipleRowsRejected = false;
                try { Database.SaveInvoice(multipleLinks); }
                catch (InvalidOperationException) { multipleRowsRejected = true; }
                Assert(multipleRowsRejected, "One invoice accepted more than one weighbridge row.");

                Invoice draftToUnlink = NewInvoice(accountCode, accountName, "خرید");
                draftToUnlink.Lines.Add(Line(second, 900m));
                Database.SaveInvoice(draftToUnlink);
                Invoice staleLink = Database.LoadInvoiceByUid(draftToUnlink.Uid);
                draftToUnlink.Lines[0].WeighbridgeRecordId = "";
                bool implicitUnlinkRejected = false;
                try { Database.SaveInvoice(draftToUnlink); }
                catch (InvalidOperationException) { implicitUnlinkRejected = true; }
                Assert(implicitUnlinkRejected, "A normal invoice save silently detached the weighbridge row without the explicit unlink action.");
                AssertRow(second.RecordId, draftToUnlink.Uid, WeighbridgeApprovalService.ApprovedWorkflowStatus,
                    "نارنگی آزمایشی", "2", "75.5");
                Database.SaveInvoiceAfterWeighbridgeUnlink(draftToUnlink);
                AssertRow(second.RecordId, "", WeighbridgeApprovalService.ApprovedWorkflowStatus,
                    "نارنگی آزمایشی", "2", "75.5");
                bool staleRelinkRejected = false;
                try { Database.SaveInvoice(staleLink); }
                catch (InvalidOperationException) { staleRelinkRejected = true; }
                Assert(staleRelinkRejected, "A stale invoice silently re-linked a row that had already been explicitly unlinked.");
                AssertRow(second.RecordId, "", WeighbridgeApprovalService.ApprovedWorkflowStatus,
                    "نارنگی آزمایشی", "2", "75.5");
                AssertEvent("WEIGH_INVOICE_UNLINK", second.RecordId);
            }
            finally
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", originalDirectory);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG", originalSkipCatalog);
                try { if (Directory.Exists(testDirectory)) Directory.Delete(testDirectory, true); }
                catch { }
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
                BasketCount = count,
                GrossWeight = gross,
                VehiclePlate = "12 ب 345 67"
            };
        }

        private static WeighbridgeImportPlan BuildImportPlan(WeighbridgeLedgerRecord record,
            string duplicateAction, string productOverride = null, string descriptionOverride = null)
        {
            var source = new DataTable("ApprovedWeighbridgeImport") { Locale = CultureInfo.InvariantCulture };
            var mapping = new System.Collections.Generic.Dictionary<string, string>(StringComparer.Ordinal);
            var values = new System.Collections.Generic.Dictionary<string, string>(StringComparer.Ordinal);
            Action<string, string, string> add = (header, key, value) =>
            {
                source.Columns.Add(header, typeof(string));
                mapping.Add(header, key);
                values.Add(header, value ?? "");
            };
            add("Date", "WEIGH.EVENT_DATE", record.EventDateFA);
            add("Time", "WEIGH.EVENT_TIME", record.EventTime);
            add("Operation", "WEIGH.OPERATION_DISPLAY", record.OperationDisplay);
            add("Account Code", "WEIGH.ACCOUNT_CODE", record.AccountCode);
            add("Account Name", "WEIGH.ACCOUNT_DISPLAY", record.AccountDisplay);
            add("Product Group", "WEIGH.PRODUCT_GROUP_DISPLAY", record.ProductGroupDisplay);
            add("Product Subgroup", "WEIGH.PRODUCT_SUBGROUP_DISPLAY", record.ProductSubgroupDisplay);
            add("Product", "WEIGH.PRODUCT_DISPLAY", productOverride ?? record.ProductDisplay);
            add("Basket Count", "WEIGH.BASKET_COUNT", record.BasketCount);
            add("Scale Weight", "WEIGH.GROSS_WEIGHT_KG", record.GrossWeight);
            add("Vehicle Plate", "WEIGH.VEHICLE_PLATE", record.VehiclePlate);
            add("Transport Cost", "WEIGH.TRANSPORT_COST_IRR", record.TransportCost);
            add("Description", "WEIGH.DESCRIPTION", descriptionOverride ?? record.Description);
            DataRow row = source.NewRow();
            foreach (var value in values) row[value.Key] = value.Value;
            source.Rows.Add(row);

            WeighbridgeImportPlan plan = WeighbridgeImportWizard.BuildPreview(source, mapping);
            foreach (DataRow previewRow in plan.Preview.Rows)
                previewRow[WeighbridgeImportWizard.DuplicateActionColumn] = duplicateAction;
            return WeighbridgeImportService.Analyze(plan);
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
                BasketName = "سبد ساختگی",
                TarePerBasket = .5m,
                Price = price
            };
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
                    Assert(payload["WEIGH.PRODUCT_DISPLAY"] == product && payload["WEIGH.BASKET_COUNT"] == basketCount &&
                        payload["WEIGH.GROSS_WEIGHT_KG"] == grossWeight,
                        "The updated weighbridge payload or integrity hash did not round-trip.");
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
