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
                UserSecurityService.Initialize();
                Assert(UserSecurityService.UserCount() == 0, "The isolated user database was not empty.");
                UserSecurityService.ValidatePassword("!@#$%^&*()");
                UserSecurityService.ValidatePassword(new string('x', UserSecurityService.MaximumPasswordLength));
                Assert(PasswordRejected("1234"), "The four-digit numeric password was still accepted.");
                Assert(PasswordRejected(new string('x', UserSecurityService.MaximumPasswordLength + 1)),
                    "A password longer than the configured 16-character maximum was accepted.");

                UserCredentialResult administrator = UserSecurityService.CreateFirstAdministrator("owner", "مدیر آزمون", "SecurePass12345");
                Assert(administrator.Session.Role == "administrator" && !string.IsNullOrWhiteSpace(administrator.RecoveryCode),
                    "First-administrator setup did not return a session and one-time recovery key.");
                Assert(File.Exists(Directory.GetFiles(DatabaseBackupService.BackupDirectory, "*.db").First()),
                    "Creating the first local administrator did not require a verified backup.");
                Assert(UserSecurityService.HasPermission(AppPermission.ManageUsers) &&
                    UserSecurityService.HasPermission(AppPermission.ImportBasketLedger), "Administrator permissions are incomplete.");

                string loginError;
                Assert(UserSecurityService.Authenticate("owner", "incorrect password", out loginError) == null && !string.IsNullOrWhiteSpace(loginError),
                    "An incorrect local password authenticated.");
                AuthenticatedUserSession verified = UserSecurityService.Authenticate(" OWNER ", "SecurePass12345", out loginError);
                Assert(verified != null && verified.UserId == administrator.Session.UserId && loginError.Length == 0,
                    "Case-insensitive local username or salted-password verification failed.");
                UserSecurityService.ActivateSession(verified);

                UserCredentialResult accountant = UserSecurityService.CreateUser("accountant", "حسابدار آزمون", "accountant", "Bookkeep123!");
                UserCredentialResult operatorUser = UserSecurityService.CreateUser("operator", "اپراتور آزمون", "operator", "OperatorPass1234");
                UserCredentialResult viewer = UserSecurityService.CreateUser("viewer", "مشاهده‌گر آزمون", "viewer", "ViewerPass12345");
                Assert(UserSecurityService.UserCount() == 4 && UserSecurityService.LoadUsers().Count == 4,
                    "Local user management failed to round-trip all accounts.");
                Assert(string.IsNullOrWhiteSpace(accountant.RecoveryCode) == false &&
                    !string.IsNullOrWhiteSpace(operatorUser.RecoveryCode) && !string.IsNullOrWhiteSpace(viewer.RecoveryCode),
                    "New accounts did not receive one-time recovery codes.");

                UserSecurityService.ActivateSession(accountant.Session);
                Assert(UserSecurityService.HasPermission(AppPermission.ViewBasketLedger) &&
                    UserSecurityService.HasPermission(AppPermission.EditBasketLedger) &&
                    UserSecurityService.HasPermission(AppPermission.ImportBasketLedger) &&
                    !UserSecurityService.HasPermission(AppPermission.ManageUsers),
                    "Accountant permissions were not least-privilege separated.");
                UserSecurityService.ActivateSession(operatorUser.Session);
                Assert(UserSecurityService.HasPermission(AppPermission.ViewBasketLedger) &&
                    UserSecurityService.HasPermission(AppPermission.EditBasketLedger) &&
                    !UserSecurityService.HasPermission(AppPermission.ImportBasketLedger),
                    "Operator could not edit the ledger or was incorrectly allowed to import files.");
                UserSecurityService.ActivateSession(viewer.Session);
                Assert(UserSecurityService.HasPermission(AppPermission.ViewBasketLedger) &&
                    !UserSecurityService.HasPermission(AppPermission.EditBasketLedger) &&
                    !UserSecurityService.HasPermission(AppPermission.ImportBasketLedger),
                    "View-only permissions were not enforced.");
                bool denied = false;
                try { UserSecurityService.Demand(AppPermission.EditBasketLedger); }
                catch (UnauthorizedAccessException) { denied = true; }
                Assert(denied, "A view-only user passed a write permission demand.");

                UserSecurityService.ActivateSession(administrator.Session);
                UserSecurityService.UpdateUserAccess(operatorUser.Session.UserId, "viewer", true);
                UserSecurityService.ActivateSession(operatorUser.Session);
                Assert(!UserSecurityService.HasPermission(AppPermission.EditBasketLedger) &&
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
                UserCredentialResult reset = UserSecurityService.ResetPasswordWithRecovery("owner", oldRecovery, "NewPass!5678");
                Assert(reset != null && !string.IsNullOrWhiteSpace(reset.RecoveryCode), "One-time recovery did not replace the recovery secret.");
                Assert(UserSecurityService.ResetPasswordWithRecovery("owner", oldRecovery, "AnotherPass12345") == null,
                    "A used recovery code was accepted a second time.");
                AuthenticatedUserSession newLogin = UserSecurityService.Authenticate("owner", "NewPass!5678", out loginError);
                Assert(newLogin != null, "The reset password was not accepted.");

                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT PasswordHash,PasswordSalt,RecoveryHash FROM LocalUsers WHERE Username='owner'";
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
