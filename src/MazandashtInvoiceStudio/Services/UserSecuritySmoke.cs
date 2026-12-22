using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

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
