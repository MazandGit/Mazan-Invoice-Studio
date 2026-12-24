using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using MazandashtInvoiceStudio.Models;

namespace MazandashtInvoiceStudio.Services
{
    internal static class UserSecuritySmoke
    {
        private static void Assert(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }

        private static bool PasswordRejected(string value)
        {
            try { UserSecurityService.ValidatePassword(value); return false; }
            catch (ArgumentException) { return true; }
        }

        internal static void Run()
        {
            string originalDirectory = Environment.GetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR");
            string originalSkipCatalog = Environment.GetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG");
            AuthenticatedUserSession originalSession = UserSecurityService.CurrentSession;
            string fixture = Path.Combine(Path.GetTempPath(), "Mazan-User-Security-Smoke-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(fixture);
            try
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", fixture);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG", "1");
                Database.Initialize();
                bool legacySchemaHasParentColumn = false;
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "PRAGMA table_info(LocalUsers)";
                    using (var reader = command.ExecuteReader())
                        while (reader.Read())
                            if (string.Equals(reader.GetString(1), "ParentUserId", StringComparison.OrdinalIgnoreCase)) legacySchemaHasParentColumn = true;
                }
                Assert(!legacySchemaHasParentColumn,
                    "The isolated database did not retain the pre-hierarchy local-user schema for migration coverage.");
                UserSecurityService.Initialize();
                const string rememberedPassword = "RememberSmoke123!";
                LoginPreference.ApplyRememberedCredentials(true, "  remembered-user  ", rememberedPassword);
                string protectedRememberedPassword = Database.GetSetting(LoginPreference.ProtectedPasswordSettingKey, "");
                Assert(LoginPreference.LoadRememberedUsername() == "remembered-user" &&
                    LoginPreference.LoadRememberedPassword() == rememberedPassword,
                    "The optional login preference did not round-trip the selected username and password.");
                Assert(!string.IsNullOrWhiteSpace(protectedRememberedPassword) && protectedRememberedPassword != rememberedPassword &&
                    !protectedRememberedPassword.Contains(rememberedPassword),
                    "The optional remembered password was not stored as an opaque protected blob.");
                LoginPreference.ApplyRememberedCredentials(false, "remembered-user", rememberedPassword);
                Assert(LoginPreference.LoadRememberedUsername() == "" && LoginPreference.LoadRememberedPassword() == "",
                    "Opting out did not clear both remembered credentials.");
                bool parentColumnAdded = false;
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "PRAGMA table_info(LocalUsers)";
                    using (var reader = command.ExecuteReader())
                        while (reader.Read())
                            if (string.Equals(reader.GetString(1), "ParentUserId", StringComparison.OrdinalIgnoreCase)) parentColumnAdded = true;
                }
                Assert(parentColumnAdded, "The user-security migration did not add ParentUserId to an existing local account database.");
                Assert(UserSecurityService.UserCount() == 0, "The isolated user database was not empty.");
                bool nonCanonicalBootstrapRejected = false;
                try { UserSecurityService.CreateFirstAdministrator("owner", "مدیر آزمون", "SecurePass12345"); }
                catch (ArgumentException) { nonCanonicalBootstrapRejected = true; }
                Assert(nonCanonicalBootstrapRejected && UserSecurityService.UserCount() == 0,
                    "First-run setup accepted a root administrator other than the requested developer account.");
                UserSecurityService.ValidatePassword("!@#$%^&*()");
                UserSecurityService.ValidatePassword(new string('x', UserSecurityService.MaximumPasswordLength));
                Assert(PasswordRejected("1234"), "The four-digit numeric password was still accepted.");
                Assert(PasswordRejected(new string('x', UserSecurityService.MaximumPasswordLength + 1)),
                    "A password longer than the configured 16-character maximum was accepted.");

                UserCredentialResult administrator = UserSecurityService.CreateFirstAdministrator(
                    UserSecurityService.DeveloperAdministratorUsername, UserSecurityService.DeveloperAdministratorDisplayName, "SecurePass12345");
                Assert(administrator.Session.Role == "administrator" && administrator.Session.ParentUserId == "" &&
                    UserSecurityService.IsGlobalAdministrator() && !string.IsNullOrWhiteSpace(administrator.RecoveryCode),
                    "First-administrator setup did not create the named global administrator or return a one-time recovery key.");
                Assert(File.Exists(Directory.GetFiles(DatabaseBackupService.BackupDirectory, "*.db").First()),
                    "Creating the first local administrator did not require a verified backup.");
                Assert(UserSecurityService.HasPermission(AppPermission.ManageUsers) &&
                    UserSecurityService.HasPermission(AppPermission.ImportBasketLedger) &&
                    UserSecurityService.HasPermission(AppPermission.ViewWeighbridgeLedger) &&
                    UserSecurityService.HasPermission(AppPermission.EditWeighbridgeLedger) &&
                    UserSecurityService.HasPermission(AppPermission.ImportWeighbridgeLedger), "Administrator permissions are incomplete.");

                string loginError;
                AuthenticatedUserSession processSessionBeforeAuthentication = UserSecurityService.CurrentSession;
                Assert(UserSecurityService.Authenticate(UserSecurityService.DeveloperAdministratorUsername, "incorrect password", out loginError) == null &&
                    !string.IsNullOrWhiteSpace(loginError) && ReferenceEquals(processSessionBeforeAuthentication, UserSecurityService.CurrentSession),
                    "An incorrect local password authenticated or changed the process-wide desktop session.");
                AuthenticatedUserSession verified = UserSecurityService.Authenticate(" MAJIDEISAPOUR ", "SecurePass12345", out loginError);
                Assert(verified != null && verified.UserId == administrator.Session.UserId && loginError.Length == 0 &&
                    ReferenceEquals(processSessionBeforeAuthentication, UserSecurityService.CurrentSession),
                    "Case-insensitive local username or salted-password verification failed, or authentication replaced the process-wide session.");
                UserSecurityService.ActivateSession(verified);

                UserCredentialResult accountant = UserSecurityService.CreateUser("accountant", "حسابدار آزمون", "accountant", "Bookkeep123!");
                UserCredentialResult operatorUser = UserSecurityService.CreateUser("operator", "اپراتور آزمون", "operator", "OperatorPass1234");
                UserCredentialResult viewer = UserSecurityService.CreateUser("viewer", "مشاهده‌گر آزمون", "viewer", "ViewerPass12345");
                Assert(UserSecurityService.UserCount() == 4 && UserSecurityService.LoadUsers().Count == 4,
                    "Local user management failed to round-trip all accounts.");
                var defaultIssuedInvoicePermissions = UserSecurityService.LoadUsers().ToDictionary(user => user.Username, StringComparer.OrdinalIgnoreCase);
                Assert(defaultIssuedInvoicePermissions["accountant"].CanEditIssuedInvoices &&
                    !defaultIssuedInvoicePermissions["operator"].CanEditIssuedInvoices &&
                    !defaultIssuedInvoicePermissions["viewer"].CanEditIssuedInvoices,
                    "Issued-invoice edit access did not follow the role defaults.");
                var issuedPermissionFixture = new Invoice
                {
                    InvoiceNumber = "ISSUED-EDIT-PERMISSION-SMOKE",
                    CustomerName = "طرف حساب آزمون مجوز",
                    Status = "صادرشده",
                    Options = new InvoiceOptions { Kind = "purchase", Currency = "تومان" }
                };
                Database.SaveInvoice(issuedPermissionFixture);
                UserSecurityService.ActivateSession(operatorUser.Session);
                bool issuedEditDeniedByDefault = false;
                try
                {
                    Invoice deniedEdit = Database.LoadInvoiceByUid(issuedPermissionFixture.Uid);
                    deniedEdit.Notes = "تغییر بدون مجوز";
                    Database.SaveInvoice(deniedEdit);
                }
                catch (UnauthorizedAccessException) { issuedEditDeniedByDefault = true; }
                Assert(issuedEditDeniedByDefault && Database.LoadInvoiceByUid(issuedPermissionFixture.Uid).Notes == "",
                    "The invoice persistence layer accepted an issued-invoice edit without the explicit permission.");
                Database.RecordInvoicePrintSubmission(issuedPermissionFixture.Uid);
                Database.RecordInvoicePrintSubmission(issuedPermissionFixture.Uid);
                Assert(Database.LoadInvoiceByUid(issuedPermissionFixture.Uid).Status == "ارسال‌شده برای چاپ",
                    "A read-only invoice user could not record a print submission without issued-invoice edit permission.");
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT COUNT(1) FROM InvoiceHistory WHERE InvoiceUid=@uid AND Event='PRINT_SUBMITTED'";
                    command.Parameters.AddWithValue("@uid", issuedPermissionFixture.Uid);
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 2,
                        "Repeated print submissions were not retained in invoice history.");
                }
                UserSecurityService.ActivateSession(administrator.Session);
                UserSecurityService.UpdateUserAccess(operatorUser.Session.UserId, "operator", true, true, true);
                UserSecurityService.ActivateSession(operatorUser.Session);
                Assert(UserSecurityService.HasPermission(AppPermission.EditInvoices) &&
                    UserSecurityService.HasPermission(AppPermission.EditIssuedInvoices),
                    "An explicit issued-invoice edit grant was not enforced for an invoice editor.");
                Invoice permittedEdit = Database.LoadInvoiceByUid(issuedPermissionFixture.Uid);
                permittedEdit.Notes = "تغییر مجاز";
                Database.SaveInvoice(permittedEdit);
                Assert(Database.LoadInvoiceByUid(issuedPermissionFixture.Uid).Notes == "تغییر مجاز",
                    "The invoice persistence layer rejected an explicitly permitted issued-invoice edit.");
                bool issuedDowngradeRejected = false;
                try
                {
                    Invoice downgraded = Database.LoadInvoiceByUid(issuedPermissionFixture.Uid);
                    downgraded.Status = "پیش‌نویس";
                    Database.SaveInvoice(downgraded);
                }
                catch (InvalidOperationException) { issuedDowngradeRejected = true; }
                bool printedStatusRegressionRejected = false;
                try
                {
                    Invoice regressed = Database.LoadInvoiceByUid(issuedPermissionFixture.Uid);
                    regressed.Status = "صادرشده";
                    Database.SaveInvoice(regressed);
                }
                catch (InvalidOperationException) { printedStatusRegressionRejected = true; }
                Assert(issuedDowngradeRejected && printedStatusRegressionRejected &&
                    Database.LoadInvoiceByUid(issuedPermissionFixture.Uid).Status == "ارسال‌شده برای چاپ",
                    "An issued invoice was downgraded or moved backward from the print-submitted status.");

                UserSecurityService.ActivateSession(administrator.Session);
                var issuedSaleSnapshotFixture = new Invoice
                {
                    InvoiceNumber = "ISSUED-SALE-SNAPSHOT-PERMISSION-SMOKE",
                    CustomerName = "فروش آزمون Snapshot",
                    Status = "صادرشده",
                    ManualNetAmount = 1250m,
                    Options = new InvoiceOptions { Kind = "sale", Currency = "تومان" }
                };
                Database.SaveInvoice(issuedSaleSnapshotFixture);
                UserSecurityService.ActivateSession(operatorUser.Session);
                bool issuedKindChangeRejected = false;
                try
                {
                    Invoice changedKind = Database.LoadInvoiceByUid(issuedSaleSnapshotFixture.Uid);
                    changedKind.Options.Kind = "purchase";
                    Database.SaveInvoice(changedKind);
                }
                catch (InvalidOperationException) { issuedKindChangeRejected = true; }
                bool issuedSnapshotChangeRejected = false;
                try
                {
                    Invoice changedSnapshot = Database.LoadInvoiceByUid(issuedSaleSnapshotFixture.Uid);
                    changedSnapshot.InvoiceAmountSnapshot = 1251m;
                    Database.SaveInvoice(changedSnapshot);
                }
                catch (InvalidOperationException) { issuedSnapshotChangeRejected = true; }
                bool issuedManualAmountChangeRejected = false;
                try
                {
                    Invoice changedManualAmount = Database.LoadInvoiceByUid(issuedSaleSnapshotFixture.Uid);
                    changedManualAmount.ManualNetAmount = 1251m;
                    Database.SaveInvoice(changedManualAmount);
                }
                catch (InvalidOperationException) { issuedManualAmountChangeRejected = true; }
                Invoice unchangedSaleSnapshot = Database.LoadInvoiceByUid(issuedSaleSnapshotFixture.Uid);
                Assert(issuedKindChangeRejected && issuedSnapshotChangeRejected && issuedManualAmountChangeRejected &&
                    unchangedSaleSnapshot.Options.Kind == "sale" && unchangedSaleSnapshot.ManualNetAmount == 1250m &&
                    unchangedSaleSnapshot.InvoiceAmountSnapshot == 1250m,
                    "The issued-invoice edit permission changed the invoice kind, manual sale amount, or immutable amount snapshot.");

                UserSecurityService.ActivateSession(administrator.Session);
                var paymentPermissionFixture = new Invoice
                {
                    InvoiceNumber = "ISSUED-PAYMENT-PERMISSION-SMOKE",
                    CustomerName = "طرف حساب آزمون پرداخت",
                    Status = "صادرشده",
                    Options = new InvoiceOptions { Kind = "purchase", Currency = "تومان" }
                };
                paymentPermissionFixture.Payments.Add(new Payment
                {
                    Method = "نقدی", Amount = 25m, PaymentDate = DateTime.Today, ConfirmationState = "confirmed"
                });
                Database.SaveInvoice(paymentPermissionFixture);
                UserSecurityService.ActivateSession(operatorUser.Session);
                Assert(!UserSecurityService.HasPermission(AppPermission.ManagePayments),
                    "The operator unexpectedly received independent payment-management authority.");
                Invoice nonPaymentEdit = Database.LoadInvoiceByUid(paymentPermissionFixture.Uid);
                nonPaymentEdit.Notes = "یادداشت مجاز بدون تغییر پرداخت";
                Database.SaveInvoice(nonPaymentEdit);
                bool paymentEditDenied = false;
                try
                {
                    Invoice changedPayment = Database.LoadInvoiceByUid(paymentPermissionFixture.Uid);
                    changedPayment.Payments[0].Amount = 26m;
                    Database.SaveInvoice(changedPayment);
                }
                catch (UnauthorizedAccessException) { paymentEditDenied = true; }
                Invoice unchangedPayment = Database.LoadInvoiceByUid(paymentPermissionFixture.Uid);
                bool settlementPaymentEditDenied = false;
                try
                {
                    SettlementSession unauthorizedSettlement = PaymentSettlementService.Load(paymentPermissionFixture.Uid);
                    unauthorizedSettlement.Invoice.Payments[0].Amount = 27m;
                    PaymentSettlementService.Save(unauthorizedSettlement);
                }
                catch (UnauthorizedAccessException) { settlementPaymentEditDenied = true; }
                Invoice unchangedPaymentAfterSettlement = Database.LoadInvoiceByUid(paymentPermissionFixture.Uid);
                Assert(paymentEditDenied && settlementPaymentEditDenied && unchangedPayment.Payments.Count == 1 &&
                    unchangedPayment.Payments[0].Amount == 25m && unchangedPayment.Notes == "یادداشت مجاز بدون تغییر پرداخت" &&
                    unchangedPaymentAfterSettlement.Payments[0].Amount == 25m,
                    "An issued-invoice editor without ManagePayments changed payment data or could not save unrelated authorized edits.");

                UserSecurityService.ActivateSession(administrator.Session);
                var draftDeletePermissionFixture = new Invoice
                {
                    InvoiceNumber = "DRAFT-DELETE-PERMISSION-SMOKE",
                    CustomerName = "طرف حساب آزمون حذف",
                    Status = "پیش‌نویس"
                };
                Database.SaveInvoice(draftDeletePermissionFixture);
                UserSecurityService.ActivateSession(operatorUser.Session);
                bool draftDeletionDenied = false;
                try { Database.DeleteDraftInvoice(draftDeletePermissionFixture.Uid); }
                catch (UnauthorizedAccessException) { draftDeletionDenied = true; }
                Assert(draftDeletionDenied && Database.LoadInvoiceByUid(draftDeletePermissionFixture.Uid) != null,
                    "An invoice editor without DeleteDrafts deleted a draft.");
                UserSecurityService.ActivateSession(administrator.Session);
                Database.DeleteDraftInvoice(draftDeletePermissionFixture.Uid);

                UserSecurityService.ActivateSession(administrator.Session);
                UserSecurityService.UpdateUserAccess(operatorUser.Session.UserId, "operator", true, false, true);
                UserSecurityService.ActivateSession(operatorUser.Session);
                Assert(!UserSecurityService.HasPermission(AppPermission.EditIssuedInvoices),
                    "An explicit issued-invoice edit denial did not override the role default.");
                bool explicitIssuedEditDenied = false;
                try
                {
                    Invoice deniedByOverride = Database.LoadInvoiceByUid(issuedPermissionFixture.Uid);
                    deniedByOverride.Notes = "تغییر پس از منع صریح";
                    Database.SaveInvoice(deniedByOverride);
                }
                catch (UnauthorizedAccessException) { explicitIssuedEditDenied = true; }
                Assert(explicitIssuedEditDenied && Database.LoadInvoiceByUid(issuedPermissionFixture.Uid).Notes == "تغییر مجاز",
                    "An explicit issued-invoice edit denial was not enforced by the invoice persistence layer.");
                UserSecurityService.ActivateSession(administrator.Session);
                UserSecurityService.UpdateUserAccess(operatorUser.Session.UserId, "operator", true, null, true);
                UserSecurityService.ActivateSession(operatorUser.Session);
                Assert(!UserSecurityService.HasPermission(AppPermission.EditIssuedInvoices),
                    "Removing an explicit issued-invoice edit rule did not restore the role default.");
                UserSecurityService.ActivateSession(administrator.Session);
                UserSecurityService.UpdateUserAccess(viewer.Session.UserId, "viewer", true, true, true);
                UserSecurityService.ActivateSession(viewer.Session);
                Assert(!UserSecurityService.HasPermission(AppPermission.EditInvoices) &&
                    !UserSecurityService.HasPermission(AppPermission.EditIssuedInvoices),
                    "An issued-invoice override bypassed the base invoice-edit permission.");
                UserSecurityService.ActivateSession(administrator.Session);
                UserSecurityService.UpdateUserAccess(viewer.Session.UserId, "viewer", true, null, true);
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "UPDATE LocalUsers SET ParentUserId=NULL WHERE UserId=@id";
                    command.Parameters.AddWithValue("@id", accountant.Session.UserId);
                    command.ExecuteNonQuery();
                }
                UserSecurityService.Initialize();
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT COALESCE(ParentUserId,'') FROM LocalUsers WHERE UserId=@id";
                    command.Parameters.AddWithValue("@id", accountant.Session.UserId);
                    Assert(Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture) == administrator.Session.UserId,
                        "The hierarchy migration did not restore the historical creating-manager relationship.");
                }
                Assert(string.IsNullOrWhiteSpace(accountant.RecoveryCode) == false &&
                    !string.IsNullOrWhiteSpace(operatorUser.RecoveryCode) && !string.IsNullOrWhiteSpace(viewer.RecoveryCode),
                    "New accounts did not receive one-time recovery codes.");
                Assert(accountant.Session.ParentUserId == administrator.Session.UserId &&
                    UserSecurityService.LoadUsers().All(user => user.ParentUserId == administrator.Session.UserId || user.UserId == administrator.Session.UserId),
                    "The root administrator's direct accounts were not persisted as children in the hierarchy.");

                UserCredentialResult branchManager = UserSecurityService.CreateUser("branch-manager", "مدیر شاخهٔ آزمون", "administrator", "BranchBoss123!");
                Assert(branchManager.Session.ParentUserId == administrator.Session.UserId,
                    "A new middle manager was not assigned to the creating global administrator.");
                UserSecurityService.ActivateSession(branchManager.Session);
                Assert(!UserSecurityService.IsGlobalAdministrator() && UserSecurityService.HasPermission(AppPermission.ManageUsers) &&
                    UserSecurityService.LoadUsers().Count == 1,
                    "A middle manager did not receive management permission scoped to their own subtree.");
                bool ancestorDenied = false;
                try { UserSecurityService.UpdateUserAccess(administrator.Session.UserId, "viewer", true); }
                catch (UnauthorizedAccessException) { ancestorDenied = true; }
                Assert(ancestorDenied, "A middle manager could modify the global administrator.");
                bool siblingDenied = false;
                try { UserSecurityService.UpdateUserAccess(accountant.Session.UserId, "viewer", true); }
                catch (UnauthorizedAccessException) { siblingDenied = true; }
                Assert(siblingDenied, "A middle manager could modify an account outside their subtree.");

                UserCredentialResult branchViewer = UserSecurityService.CreateUser("branch-viewer", "مشاهده‌گر شاخهٔ آزمون", "viewer", "BranchViewer123!");
                UserCredentialResult leafManager = UserSecurityService.CreateUser("leaf-manager", "مدیر برگ آزمون", "administrator", "LeafManager123!");
                UserSecurityService.ActivateSession(leafManager.Session);
                UserCredentialResult leafViewer = UserSecurityService.CreateUser("leaf-viewer", "مشاهده‌گر برگ آزمون", "viewer", "LeafViewer123!");
                var leafScope = UserSecurityService.LoadUsers();
                Assert(leafScope.Count == 2 && leafScope.Any(user => user.UserId == leafManager.Session.UserId && user.TreeDepth == 0) &&
                    leafScope.Any(user => user.UserId == leafViewer.Session.UserId && user.TreeDepth == 1 && user.ParentUserId == leafManager.Session.UserId),
                    "A nested manager did not see its own indented subtree and direct parent relationship.");
                bool leafSiblingDenied = false;
                try { UserSecurityService.SetUserRole(branchViewer.Session.UserId, "operator"); }
                catch (UnauthorizedAccessException) { leafSiblingDenied = true; }
                Assert(leafSiblingDenied, "A nested manager could modify a sibling branch.");

                UserSecurityService.ActivateSession(branchManager.Session);
                var branchScope = UserSecurityService.LoadUsers();
                Assert(branchScope.Count == 4 && branchScope[0].UserId == branchManager.Session.UserId &&
                    branchScope.Any(user => user.UserId == leafViewer.Session.UserId && user.TreeDepth == 2 &&
                        user.ManagerDisplayName == leafManager.Session.DisplayName && user.TreeDisplayName.StartsWith("\u00A0", StringComparison.Ordinal)) &&
                    branchScope.All(user => user.UserId != accountant.Session.UserId && user.UserId != administrator.Session.UserId),
                    "A middle manager could not see exactly its hierarchical descendant tree.");
                UserSecurityService.UpdateUserAccess(leafViewer.Session.UserId, "viewer", false);
                Assert(!UserSecurityService.LoadUsers().Single(user => user.UserId == leafViewer.Session.UserId).IsActive,
                    "A middle manager could not update an account in its own subtree.");
                UserSecurityService.ActivateSession(administrator.Session);
                Assert(UserSecurityService.LoadUsers().Count == 8,
                    "The global administrator could not view every branch of the user tree.");
                UserSecurityService.UpdateUserAccess(leafViewer.Session.UserId, "viewer", true);

                UserSecurityService.ActivateSession(accountant.Session);
                Assert(UserSecurityService.HasPermission(AppPermission.ViewInvoices) &&
                    UserSecurityService.HasPermission(AppPermission.EditInvoices) &&
                    UserSecurityService.HasPermission(AppPermission.ViewWeighbridgeLedger) &&
                    UserSecurityService.HasPermission(AppPermission.EditWeighbridgeLedger) &&
                    UserSecurityService.HasPermission(AppPermission.ImportWeighbridgeLedger) &&
                    UserSecurityService.HasPermission(AppPermission.ViewBasketLedger) &&
                    UserSecurityService.HasPermission(AppPermission.EditBasketLedger) &&
                    UserSecurityService.HasPermission(AppPermission.ImportBasketLedger) &&
                    UserSecurityService.HasPermission(AppPermission.ViewEmployeeLedger) &&
                    UserSecurityService.HasPermission(AppPermission.EditEmployeeLedger) &&
                    UserSecurityService.HasPermission(AppPermission.ManagePayments) &&
                    !UserSecurityService.HasPermission(AppPermission.ManageEmployees) &&
                    !UserSecurityService.HasPermission(AppPermission.ManageUsers),
                    "Accountant permissions were not least-privilege separated, including the employee work ledger.");
                UserSecurityService.ActivateSession(operatorUser.Session);
                Assert(UserSecurityService.HasPermission(AppPermission.ViewInvoices) &&
                    UserSecurityService.HasPermission(AppPermission.EditInvoices) &&
                    UserSecurityService.HasPermission(AppPermission.ViewWeighbridgeLedger) &&
                    UserSecurityService.HasPermission(AppPermission.EditWeighbridgeLedger) &&
                    !UserSecurityService.HasPermission(AppPermission.ImportWeighbridgeLedger) &&
                    UserSecurityService.HasPermission(AppPermission.ViewBasketLedger) &&
                    UserSecurityService.HasPermission(AppPermission.EditBasketLedger) &&
                    !UserSecurityService.HasPermission(AppPermission.ImportBasketLedger) &&
                    !UserSecurityService.HasPermission(AppPermission.ViewEmployeeLedger) &&
                    !UserSecurityService.HasPermission(AppPermission.EditEmployeeLedger),
                    "Operator received an unintended import or employee work-ledger permission, or incorrect ledger access.");
                UserSecurityService.ActivateSession(viewer.Session);
                Assert(UserSecurityService.HasPermission(AppPermission.ViewInvoices) &&
                    !UserSecurityService.HasPermission(AppPermission.EditInvoices) &&
                    UserSecurityService.HasPermission(AppPermission.ViewWeighbridgeLedger) &&
                    !UserSecurityService.HasPermission(AppPermission.EditWeighbridgeLedger) &&
                    !UserSecurityService.HasPermission(AppPermission.ImportWeighbridgeLedger) &&
                    UserSecurityService.HasPermission(AppPermission.ViewBasketLedger) &&
                    !UserSecurityService.HasPermission(AppPermission.EditBasketLedger) &&
                    !UserSecurityService.HasPermission(AppPermission.ImportBasketLedger) &&
                    !UserSecurityService.HasPermission(AppPermission.ViewEmployeeLedger) &&
                    !UserSecurityService.HasPermission(AppPermission.EditEmployeeLedger),
                    "View-only permissions were not enforced for the weighbridge, basket and employee work ledgers.");
                bool denied = false;
                try { UserSecurityService.Demand(AppPermission.EditBasketLedger); }
                catch (UnauthorizedAccessException) { denied = true; }
                bool weighbridgeEditDenied = false;
                try { UserSecurityService.Demand(AppPermission.EditWeighbridgeLedger); }
                catch (UnauthorizedAccessException) { weighbridgeEditDenied = true; }
                bool weighbridgeImportDenied = false;
                try { UserSecurityService.Demand(AppPermission.ImportWeighbridgeLedger); }
                catch (UnauthorizedAccessException) { weighbridgeImportDenied = true; }
                Assert(denied && weighbridgeEditDenied && weighbridgeImportDenied,
                    "A view-only user passed a basket or weighbridge write/import permission demand.");

                UserSecurityService.ActivateSession(administrator.Session);
                UserSecurityService.UpdateUserAccess(operatorUser.Session.UserId, "viewer", true);
                UserSecurityService.ActivateSession(operatorUser.Session);
                Assert(!UserSecurityService.HasPermission(AppPermission.EditBasketLedger) &&
                    !UserSecurityService.HasPermission(AppPermission.EditWeighbridgeLedger) &&
                    !UserSecurityService.HasPermission(AppPermission.ImportWeighbridgeLedger) &&
                    UserSecurityService.CurrentSession.Role == "viewer",
                    "A role change was not enforced immediately by an already-authenticated session.");
                UserSecurityService.ActivateSession(administrator.Session);
                UserSecurityService.UpdateUserAccess(viewer.Session.UserId, "viewer", false);
                UserSecurityService.ActivateSession(viewer.Session);
                Assert(!UserSecurityService.HasPermission(AppPermission.ViewBasketLedger) && UserSecurityService.CurrentSession == null,
                    "A disabled account retained access in an existing session.");
                UserSecurityService.ActivateSession(administrator.Session);
                UserSecurityService.UpdateUserAccess(viewer.Session.UserId, "viewer", true);

                UserSecurityService.ActivateSession(administrator.Session);
                bool selfChangeRejected = false;
                try { UserSecurityService.UpdateUserAccess(administrator.Session.UserId, "viewer", false); }
                catch (InvalidOperationException) { selfChangeRejected = true; }
                Assert(selfChangeRejected, "The current administrator changed their own role or active state.");
                bool lastAdminRejected = false;
                UserSecurityService.ActivateSession(new AuthenticatedUserSession
                {
                    UserId = "separate-supervisor-session", Username = "supervisor", DisplayName = "مدیر تأییدشده", Role = "administrator", IsTestSession = true
                });
                try { UserSecurityService.UpdateUserAccess(administrator.Session.UserId, "operator", true); }
                catch (InvalidOperationException) { lastAdminRejected = true; }
                Assert(lastAdminRejected, "The last active administrator could be demoted.");

                UserSecurityService.ActivateSession(administrator.Session);
                string oldRecovery = administrator.RecoveryCode;
                UserCredentialResult reset = UserSecurityService.ResetPasswordWithRecovery(UserSecurityService.DeveloperAdministratorUsername, oldRecovery, "NewPass!5678");
                Assert(reset != null && !string.IsNullOrWhiteSpace(reset.RecoveryCode), "One-time recovery did not replace the recovery secret.");
                Assert(UserSecurityService.ResetPasswordWithRecovery(UserSecurityService.DeveloperAdministratorUsername, oldRecovery, "AnotherPass12345") == null,
                    "A used recovery code was accepted a second time.");
                AuthenticatedUserSession newLogin = UserSecurityService.Authenticate(UserSecurityService.DeveloperAdministratorUsername, "NewPass!5678", out loginError);
                Assert(newLogin != null, "The reset password was not accepted.");

                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT PasswordHash,PasswordSalt,RecoveryHash FROM LocalUsers WHERE Username='majideisapour'";
                    using (var reader = command.ExecuteReader())
                    {
                        Assert(reader.Read(), "Administrator credential row is missing.");
                        byte[] hash = (byte[])reader[0]; byte[] salt = (byte[])reader[1]; byte[] recoveryHash = (byte[])reader[2];
                        Assert(hash.Length == 32 && salt.Length == 32 && recoveryHash.Length == 32,
                            "Local credentials are not stored as salted PBKDF2 hashes.");
                        Assert(!hash.SequenceEqual(System.Text.Encoding.UTF8.GetBytes("NewPass!5678")),
                            "A local password was stored as plaintext.");
                    }
                    command.CommandText = "SELECT COUNT(*) FROM LocalUserAudit WHERE EventType IN ('FIRST_ADMIN_CREATED','USER_CREATED','PASSWORD_RESET')";
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) >= 5,
                        "Local account management changes were not audited.");
                    command.CommandText = "SELECT COUNT(*) FROM LocalUserAudit WHERE EventType='USER_ISSUED_INVOICE_EDIT_ACCESS_CHANGED'";
                    Assert(Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) >= 5,
                        "Issued-invoice edit permission grants, denials and inheritance resets were not audited.");
                }
                Assert(UserSecurityService.HasActiveAdministrator(), "A local administrator is not active after recovery.");
            }
            finally
            {
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_DATA_DIR", originalDirectory);
                Environment.SetEnvironmentVariable("MAZAN_INVOICE_SKIP_DEFAULT_CATALOG", originalSkipCatalog);
                try { Database.Initialize(); UserSecurityService.Initialize(); } catch { }
                if (originalSession != null) UserSecurityService.ActivateSession(originalSession);
                else UserSecurityService.ClearSession();
                try { if (Directory.Exists(fixture)) Directory.Delete(fixture, true); } catch { }
            }
        }
    }
}
