using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace MazandashtInvoiceStudio.Services
{
    internal enum AppPermission
    {
        ViewInvoices,
        EditInvoices,
        IssueInvoices,
        DeleteDrafts,
        ManagePayments,
        ManageAccounts,
        ManageCatalog,
        ManageBankLedger,
        ViewBasketLedger,
        EditBasketLedger,
        ImportBasketLedger,
        ViewMiscPurchases,
        EditMiscPurchases,
        ImportData,
        ManageSettings,
        ManageUsers,
        ViewReports
    }

    internal sealed class AuthenticatedUserSession
    {
        internal string UserId { get; set; } = "";
        internal string Username { get; set; } = "";
        internal string DisplayName { get; set; } = "";
        internal string Role { get; set; } = "viewer";
        internal bool IsTestSession { get; set; }
    }

    internal sealed class UserCredentialResult
    {
        internal AuthenticatedUserSession Session { get; set; }
        internal string RecoveryCode { get; set; } = "";
    }

    internal sealed class UserAccountSummary
    {
        internal string UserId { get; set; } = "";
        internal string Username { get; set; } = "";
        internal string DisplayName { get; set; } = "";
        internal string Role { get; set; } = "";
        internal bool IsActive { get; set; }
        internal DateTime CreatedAtUtc { get; set; }
        internal string RoleLabel => UserSecurityService.RoleLabel(Role);
        internal string ActiveLabel => IsActive ? "فعال" : "غیرفعال";
        internal string CreatedAtLabel => MazandashtInvoiceStudio.Core.PersianText.Digits(CreatedAtUtc.ToLocalTime().ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture));
    }

    /// <summary>Offline local accounts and least-privilege role checks. No network identity service is used.</summary>
    internal static class UserSecurityService
    {
        private const int PasswordIterations = 180000;
        internal const int MinimumPasswordLength = 8;
        internal const int MaximumPasswordLength = 16;
        private const int LockoutThreshold = 5;
        private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);
        private static readonly object SessionLock = new object();
        private static AuthenticatedUserSession currentSession;

        internal static AuthenticatedUserSession CurrentSession
        {
            get { lock (SessionLock) return currentSession; }
        }
        internal static string CurrentDisplayName => CurrentSession?.DisplayName;
        internal static string[] Roles => new[] { "administrator", "accountant", "operator", "viewer" };

        internal static void Initialize(bool createSchema = true)
        {
            if (!createSchema) return;
            Directory.CreateDirectory(Database.DataDirectory);
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"
CREATE TABLE IF NOT EXISTS LocalUsers(
    UserId TEXT PRIMARY KEY NOT NULL,
    Username TEXT NOT NULL COLLATE NOCASE UNIQUE,
    DisplayName TEXT NOT NULL,
    Role TEXT NOT NULL CHECK(Role IN ('administrator','accountant','operator','viewer')),
    PasswordSalt BLOB NOT NULL,
    PasswordHash BLOB NOT NULL,
    PasswordIterations INTEGER NOT NULL CHECK(PasswordIterations>=100000),
    RecoverySalt BLOB NOT NULL,
    RecoveryHash BLOB NOT NULL,
    IsActive INTEGER NOT NULL DEFAULT 1 CHECK(IsActive IN (0,1)),
    FailedLoginCount INTEGER NOT NULL DEFAULT 0 CHECK(FailedLoginCount>=0),
    LockedUntilUtc TEXT,
    CreatedAtUtc TEXT NOT NULL,
    UpdatedAtUtc TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS IX_LocalUsers_RoleActive ON LocalUsers(Role,IsActive);
CREATE TABLE IF NOT EXISTS LocalUserAudit(
    EventId INTEGER PRIMARY KEY AUTOINCREMENT,
    UserId TEXT NOT NULL,
    EventType TEXT NOT NULL,
    ActorUserId TEXT NOT NULL DEFAULT '',
    CreatedAtUtc TEXT NOT NULL,
    Details TEXT NOT NULL DEFAULT ''
);
CREATE INDEX IF NOT EXISTS IX_LocalUserAudit_UserDate ON LocalUserAudit(UserId,CreatedAtUtc DESC);";
                command.ExecuteNonQuery();
            }
        }

        internal static int UserCount()
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COUNT(*) FROM LocalUsers";
                return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
            }
        }

        internal static UserCredentialResult CreateFirstAdministrator(string username, string displayName, string password)
        {
            ValidateIdentity(username, displayName);
            ValidatePassword(password);
            string userId = Guid.NewGuid().ToString("N");
            string recovery = CreateRecoveryCode();
            byte[] passwordSalt = RandomBytes(32);
            byte[] recoverySalt = RandomBytes(32);
            byte[] passwordHash = HashSecret(password, passwordSalt, PasswordIterations);
            byte[] recoveryHash = HashSecret(NormalizeRecoveryCode(recovery), recoverySalt, PasswordIterations);
            string now = UtcNow();
            string backup = DatabaseBackupService.CreateBackup();
            try
            {
                using (var connection = Database.Open())
                using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
                {
                    using (var command = connection.CreateCommand())
                    {
                        command.Transaction = transaction;
                        command.CommandText = "SELECT COUNT(*) FROM LocalUsers";
                        if (Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) != 0)
                            throw new InvalidOperationException("مدیر نخست پیش‌تر ساخته شده است؛ برای ورود از فرم ورود استفاده کنید.");
                    }
                    InsertUser(connection, transaction, userId, NormalizeUsername(username), displayName.Trim(), "administrator",
                        passwordSalt, passwordHash, recoverySalt, recoveryHash, now);
                    InsertAudit(connection, transaction, userId, "FIRST_ADMIN_CREATED", "راه‌اندازی مدیر نخستین");
                    transaction.Commit();
                }
            }
            catch { throw; }
            var session = new AuthenticatedUserSession
            {
                UserId = userId,
                Username = NormalizeUsername(username),
                DisplayName = displayName.Trim(),
                Role = "administrator"
            };
            ActivateSession(session);
            return new UserCredentialResult { Session = session, RecoveryCode = recovery };
        }

        internal static UserCredentialResult CreateUser(string username, string displayName, string role, string password)
        {
            Demand(AppPermission.ManageUsers);
            ValidateIdentity(username, displayName);
            ValidateRole(role);
            ValidatePassword(password);
            string userId = Guid.NewGuid().ToString("N");
            string recovery = CreateRecoveryCode();
            byte[] passwordSalt = RandomBytes(32);
            byte[] recoverySalt = RandomBytes(32);
            byte[] passwordHash = HashSecret(password, passwordSalt, PasswordIterations);
            byte[] recoveryHash = HashSecret(NormalizeRecoveryCode(recovery), recoverySalt, PasswordIterations);
            string backup = RequireBackup("ایجاد کاربر محلی");
            try
            {
                using (var connection = Database.Open())
                using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
                {
                    InsertUser(connection, transaction, userId, NormalizeUsername(username), displayName.Trim(), role,
                        passwordSalt, passwordHash, recoverySalt, recoveryHash, UtcNow());
                    InsertAudit(connection, transaction, userId, "USER_CREATED", "ایجاد حساب با نقش «" + RoleLabel(role) + "»");
                    transaction.Commit();
                }
            }
            catch { throw; }
            return new UserCredentialResult
            {
                Session = new AuthenticatedUserSession { UserId = userId, Username = NormalizeUsername(username), DisplayName = displayName.Trim(), Role = role },
                RecoveryCode = recovery
            };
        }

        internal static AuthenticatedUserSession Authenticate(string username, string password, out string error)
        {
            error = "نام کاربری یا گذرواژه نادرست است.";
            string normalized = NormalizeUsername(username);
            if (normalized.Length == 0 || password == null) return null;
            string id, display, role, lockedText;
            byte[] salt, expected;
            int iterations, failures;
            bool active;
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"SELECT UserId,DisplayName,Role,PasswordSalt,PasswordHash,PasswordIterations,
IsActive,FailedLoginCount,COALESCE(LockedUntilUtc,'') FROM LocalUsers WHERE Username=@username COLLATE NOCASE";
                command.Parameters.AddWithValue("@username", normalized);
                using (var reader = command.ExecuteReader())
                {
                    if (!reader.Read())
                    {
                        HashSecret(password, new byte[32], PasswordIterations);
                        return null;
                    }
                    id = reader.GetString(0); display = reader.GetString(1); role = reader.GetString(2);
                    salt = (byte[])reader[3]; expected = (byte[])reader[4]; iterations = reader.GetInt32(5);
                    active = reader.GetInt32(6) == 1; failures = reader.GetInt32(7); lockedText = reader.GetString(8);
                }
            }
            if (!active) { error = "این حساب غیرفعال است؛ با مدیر سامانه تماس بگیرید."; return null; }
            if (DateTime.TryParse(lockedText, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTime lockedUntil) &&
                lockedUntil.ToUniversalTime() > DateTime.UtcNow)
            { error = "تعداد تلاش‌های ناموفق زیاد است؛ پس از پایان زمان قفل دوباره تلاش کنید."; return null; }

            byte[] actual = HashSecret(password, salt, iterations);
            if (!FixedTimeEquals(expected, actual))
            {
                int next = failures + 1;
                string lockUntil = next >= LockoutThreshold ? DateTime.UtcNow.Add(LockoutDuration).ToString("o", CultureInfo.InvariantCulture) : null;
                using (var connection = Database.Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "UPDATE LocalUsers SET FailedLoginCount=@count,LockedUntilUtc=@locked,UpdatedAtUtc=@now WHERE UserId=@id";
                    command.Parameters.AddWithValue("@count", next >= LockoutThreshold ? 0 : next);
                    command.Parameters.AddWithValue("@locked", string.IsNullOrEmpty(lockUntil) ? (object)DBNull.Value : lockUntil);
                    command.Parameters.AddWithValue("@now", UtcNow()); command.Parameters.AddWithValue("@id", id);
                    command.ExecuteNonQuery();
                }
                return null;
            }

            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "UPDATE LocalUsers SET FailedLoginCount=0,LockedUntilUtc=NULL,UpdatedAtUtc=@now WHERE UserId=@id";
                command.Parameters.AddWithValue("@now", UtcNow()); command.Parameters.AddWithValue("@id", id);
                command.ExecuteNonQuery();
            }
            error = "";
            return new AuthenticatedUserSession { UserId = id, Username = normalized, DisplayName = display, Role = role };
        }

        internal static UserCredentialResult ResetPasswordWithRecovery(string username, string recoveryCode, string nextPassword)
        {
            string normalized = NormalizeUsername(username);
            ValidatePassword(nextPassword);
            string id, role;
            byte[] recoverySalt, recoveryHash;
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT UserId,Role,RecoverySalt,RecoveryHash FROM LocalUsers WHERE Username=@username COLLATE NOCASE AND IsActive=1";
                command.Parameters.AddWithValue("@username", normalized);
                using (var reader = command.ExecuteReader())
                {
                    if (!reader.Read()) return null;
                    id = reader.GetString(0); role = reader.GetString(1); recoverySalt = (byte[])reader[2]; recoveryHash = (byte[])reader[3];
                }
            }
            byte[] candidate = HashSecret(NormalizeRecoveryCode(recoveryCode), recoverySalt, PasswordIterations);
            if (!FixedTimeEquals(recoveryHash, candidate)) return null;
            string replacement = CreateRecoveryCode();
            byte[] newPasswordSalt = RandomBytes(32);
            byte[] newRecoverySalt = RandomBytes(32);
            byte[] newPasswordHash = HashSecret(nextPassword, newPasswordSalt, PasswordIterations);
            byte[] newRecoveryHash = HashSecret(NormalizeRecoveryCode(replacement), newRecoverySalt, PasswordIterations);
            string backup = RequireBackup("بازیابی گذرواژه");
            try
            {
                using (var connection = Database.Open())
                using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = @"UPDATE LocalUsers SET PasswordSalt=@salt,PasswordHash=@hash,PasswordIterations=@iterations,
RecoverySalt=@recoverySalt,RecoveryHash=@recoveryHash,FailedLoginCount=0,LockedUntilUtc=NULL,UpdatedAtUtc=@now
WHERE UserId=@id AND RecoveryHash=@expected";
                    command.Parameters.AddWithValue("@salt", newPasswordSalt); command.Parameters.AddWithValue("@hash", newPasswordHash);
                    command.Parameters.AddWithValue("@iterations", PasswordIterations); command.Parameters.AddWithValue("@recoverySalt", newRecoverySalt);
                    command.Parameters.AddWithValue("@recoveryHash", newRecoveryHash); command.Parameters.AddWithValue("@now", UtcNow());
                    command.Parameters.AddWithValue("@id", id); command.Parameters.AddWithValue("@expected", recoveryHash);
                    if (command.ExecuteNonQuery() != 1) throw new InvalidOperationException("کد بازیابی هم‌زمان استفاده شد؛ دوباره درخواست دهید.");
                    InsertAudit(connection, transaction, id, "PASSWORD_RESET", "بازیابی یک‌بارهٔ گذرواژه");
                    transaction.Commit();
                }
            }
            catch { throw; }
            var session = new AuthenticatedUserSession { UserId = id, Username = normalized, DisplayName = DisplayNameFor(id), Role = role };
            ActivateSession(session);
            return new UserCredentialResult { Session = session, RecoveryCode = replacement };
        }

        internal static List<UserAccountSummary> LoadUsers()
        {
            Demand(AppPermission.ManageUsers);
            var users = new List<UserAccountSummary>();
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT UserId,Username,DisplayName,Role,IsActive,CreatedAtUtc FROM LocalUsers ORDER BY CreatedAtUtc,Username";
                using (var reader = command.ExecuteReader())
                    while (reader.Read()) users.Add(new UserAccountSummary
                    {
                        UserId = reader.GetString(0), Username = reader.GetString(1), DisplayName = reader.GetString(2),
                        Role = reader.GetString(3), IsActive = reader.GetInt32(4) == 1,
                        CreatedAtUtc = DateTime.Parse(reader.GetString(5), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
                    });
            }
            return users;
        }

        internal static void SetUserRole(string userId, string role)
        {
            Demand(AppPermission.ManageUsers); ValidateRole(role);
            SetUserProperty(userId, "Role", role, "USER_ROLE_CHANGED", "تغییر نقش به «" + RoleLabel(role) + "»");
        }

        internal static void SetUserActive(string userId, bool isActive)
        {
            UserAccountSummary current = LoadUsers().FirstOrDefault(user => user.UserId == userId);
            if (current == null) throw new InvalidOperationException("حساب کاربری پیدا نشد.");
            UpdateUserAccess(userId, current.Role, isActive);
        }

        internal static void UpdateUserAccess(string userId, string role, bool isActive)
        {
            Demand(AppPermission.ManageUsers);
            ValidateRole(role);
            if (string.Equals(CurrentSession?.UserId, userId, StringComparison.Ordinal))
                throw new InvalidOperationException("نقش و وضعیت حساب جاری را نمی‌توان از همین نشست تغییر داد.");
            if ((!isActive || role != "administrator") && IsLastActiveAdministrator(userId))
                throw new InvalidOperationException("نمی‌توان آخرین مدیر فعال سامانه را حذف یا غیرفعال کرد.");

            string backup = RequireBackup("تغییر نقش یا وضعیت کاربر");
            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "SELECT Role,IsActive FROM LocalUsers WHERE UserId=@id";
                command.Parameters.AddWithValue("@id", userId);
                string previousRole;
                bool previousActive;
                using (var reader = command.ExecuteReader())
                {
                    if (!reader.Read()) throw new InvalidOperationException("حساب کاربری پیدا نشد.");
                    previousRole = reader.GetString(0);
                    previousActive = reader.GetInt32(1) == 1;
                }
                command.Parameters.Clear();
                command.CommandText = "UPDATE LocalUsers SET Role=@role,IsActive=@active,UpdatedAtUtc=@now WHERE UserId=@id";
                command.Parameters.AddWithValue("@role", role);
                command.Parameters.AddWithValue("@active", isActive ? 1 : 0);
                command.Parameters.AddWithValue("@now", UtcNow());
                command.Parameters.AddWithValue("@id", userId);
                if (command.ExecuteNonQuery() != 1) throw new InvalidOperationException("حساب کاربری پیدا نشد.");
                if (!string.Equals(previousRole, role, StringComparison.Ordinal))
                    InsertAudit(connection, transaction, userId, "USER_ROLE_CHANGED", "تغییر نقش به «" + RoleLabel(role) + "»");
                if (previousActive != isActive)
                    InsertAudit(connection, transaction, userId, isActive ? "USER_ACTIVATED" : "USER_DEACTIVATED",
                        isActive ? "فعال‌سازی حساب" : "غیرفعال‌سازی حساب");
                transaction.Commit();
            }
        }

        internal static bool HasPermission(AppPermission permission)
        {
            AuthenticatedUserSession session = CurrentSession;
            if (session == null) return false;
            if (session.IsTestSession) return RoleAllows(session.Role, permission);

            string username = "", displayName = "", role = "";
            bool active = false;
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT Username,DisplayName,Role,IsActive FROM LocalUsers WHERE UserId=@id";
                command.Parameters.AddWithValue("@id", session.UserId);
                using (var reader = command.ExecuteReader())
                {
                    if (reader.Read())
                    {
                        username = reader.GetString(0);
                        displayName = reader.GetString(1);
                        role = reader.GetString(2);
                        active = reader.GetInt32(3) == 1;
                    }
                }
            }
            lock (SessionLock)
            {
                if (currentSession == null || !string.Equals(currentSession.UserId, session.UserId, StringComparison.Ordinal))
                    return false;
                if (!active)
                {
                    currentSession = null;
                    return false;
                }
                currentSession.Username = username;
                currentSession.DisplayName = displayName;
                currentSession.Role = role;
                session = currentSession;
            }
            return RoleAllows(session.Role, permission);
        }

        internal static void Demand(AppPermission permission)
        {
            if (!HasPermission(permission))
                throw new UnauthorizedAccessException("دسترسی این حساب برای این عملیات مجاز نیست.");
        }

        internal static void ActivateSession(AuthenticatedUserSession session)
        {
            if (session == null) throw new ArgumentNullException(nameof(session));
            ValidateRole(session.Role);
            lock (SessionLock) currentSession = session;
        }

        internal static void ClearSession() { lock (SessionLock) currentSession = null; }

        internal static string RoleLabel(string role)
        {
            switch (role)
            {
                case "administrator": return "مدیر سامانه";
                case "accountant": return "حسابدار";
                case "operator": return "اپراتور";
                case "viewer": return "فقط مشاهده";
                default: return "نقش نامعتبر";
            }
        }

        internal static bool HasActiveAdministrator()
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COUNT(*) FROM LocalUsers WHERE Role='administrator' AND IsActive=1";
                return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) > 0;
            }
        }

        private static bool RoleAllows(string role, AppPermission permission)
        {
            if (role == "administrator") return true;
            if (role == "accountant") return permission != AppPermission.ManageUsers && permission != AppPermission.ManageSettings;
            if (role == "operator") return permission == AppPermission.ViewInvoices || permission == AppPermission.EditInvoices ||
                permission == AppPermission.ViewBasketLedger || permission == AppPermission.EditBasketLedger ||
                permission == AppPermission.ViewMiscPurchases || permission == AppPermission.EditMiscPurchases ||
                permission == AppPermission.ViewReports;
            if (role == "viewer") return permission == AppPermission.ViewInvoices || permission == AppPermission.ViewBasketLedger ||
                permission == AppPermission.ViewMiscPurchases || permission == AppPermission.ViewReports;
            return false;
        }

        private static void SetUserProperty(string userId, string column, string value, string eventType, string details)
        {
            if (column != "Role") throw new ArgumentOutOfRangeException(nameof(column));
            if (string.Equals(CurrentSession?.UserId, userId, StringComparison.Ordinal))
                throw new InvalidOperationException("نقش حساب جاری قابل تغییر نیست.");
            if (value != "administrator" && IsLastActiveAdministrator(userId))
                throw new InvalidOperationException("نمی‌توان نقش آخرین مدیر فعال سامانه را حذف کرد.");
            string backup = RequireBackup("تغییر نقش کاربر");
            try
            {
                using (var connection = Database.Open())
                using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    command.CommandText = "UPDATE LocalUsers SET Role=@role,UpdatedAtUtc=@now WHERE UserId=@id";
                    command.Parameters.AddWithValue("@role", value); command.Parameters.AddWithValue("@now", UtcNow()); command.Parameters.AddWithValue("@id", userId);
                    if (command.ExecuteNonQuery() != 1) throw new InvalidOperationException("حساب کاربری پیدا نشد.");
                    InsertAudit(connection, transaction, userId, eventType, details);
                    transaction.Commit();
                }
            }
            catch { throw; }
        }

        private static bool IsLastActiveAdministrator(string userId)
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"SELECT CASE WHEN EXISTS(
    SELECT 1 FROM LocalUsers target
    WHERE target.UserId=@id AND target.Role='administrator' AND target.IsActive=1
      AND NOT EXISTS(SELECT 1 FROM LocalUsers other WHERE other.Role='administrator' AND other.IsActive=1 AND other.UserId<>target.UserId)
) THEN 1 ELSE 0 END";
                command.Parameters.AddWithValue("@id", userId);
                return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) == 1;
            }
        }

        private static string DisplayNameFor(string userId)
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT DisplayName FROM LocalUsers WHERE UserId=@id";
                command.Parameters.AddWithValue("@id", userId);
                return Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture) ?? "";
            }
        }

        private static void InsertUser(SQLiteConnection connection, SQLiteTransaction transaction, string userId,
            string username, string displayName, string role, byte[] passwordSalt, byte[] passwordHash,
            byte[] recoverySalt, byte[] recoveryHash, string now)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"INSERT INTO LocalUsers
(UserId,Username,DisplayName,Role,PasswordSalt,PasswordHash,PasswordIterations,RecoverySalt,RecoveryHash,IsActive,FailedLoginCount,CreatedAtUtc,UpdatedAtUtc)
VALUES(@id,@username,@name,@role,@salt,@hash,@iterations,@recoverySalt,@recoveryHash,1,0,@now,@now)";
                command.Parameters.AddWithValue("@id", userId); command.Parameters.AddWithValue("@username", username);
                command.Parameters.AddWithValue("@name", displayName); command.Parameters.AddWithValue("@role", role);
                command.Parameters.AddWithValue("@salt", passwordSalt); command.Parameters.AddWithValue("@hash", passwordHash);
                command.Parameters.AddWithValue("@iterations", PasswordIterations); command.Parameters.AddWithValue("@recoverySalt", recoverySalt);
                command.Parameters.AddWithValue("@recoveryHash", recoveryHash); command.Parameters.AddWithValue("@now", now);
                command.ExecuteNonQuery();
            }
        }

        private static void InsertAudit(SQLiteConnection connection, SQLiteTransaction transaction, string userId, string eventType, string details)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "INSERT INTO LocalUserAudit(UserId,EventType,ActorUserId,CreatedAtUtc,Details) VALUES(@id,@event,@actor,@date,@details)";
                command.Parameters.AddWithValue("@id", userId ?? ""); command.Parameters.AddWithValue("@event", eventType ?? "");
                command.Parameters.AddWithValue("@actor", CurrentSession?.UserId ?? ""); command.Parameters.AddWithValue("@date", UtcNow());
                command.Parameters.AddWithValue("@details", details ?? ""); command.ExecuteNonQuery();
            }
        }

        private static string RequireBackup(string operation)
        {
            try
            {
                string backup = DatabaseBackupService.CreateBackup();
                if (string.IsNullOrWhiteSpace(backup) || !File.Exists(backup)) throw new IOException("فایل پشتیبان پیدا نشد.");
                return backup;
            }
            catch (Exception ex) { throw new InvalidOperationException("برای " + operation + " تهیهٔ پشتیبان الزامی است؛ تغییری اعمال نشد.", ex); }
        }

        private static void ValidateIdentity(string username, string displayName)
        {
            string normalized = NormalizeUsername(username);
            if (normalized.Length < 3 || normalized.Length > 50 || normalized.Any(ch => !(char.IsLetterOrDigit(ch) || ch == '.' || ch == '_' || ch == '-')))
                throw new ArgumentException("نام کاربری باید ۳ تا ۵۰ نویسه و فقط شامل حرف، عدد، نقطه، خط تیره یا زیرخط باشد.", nameof(username));
            if (string.IsNullOrWhiteSpace(displayName) || displayName.Trim().Length > 120 || displayName.Any(char.IsControl))
                throw new ArgumentException("نام نمایشی معتبر نیست.", nameof(displayName));
        }

        internal static void ValidatePassword(string password)
        {
            if (string.IsNullOrWhiteSpace(password) || password.Length < MinimumPasswordLength ||
                password.Length > MaximumPasswordLength || password.Any(char.IsControl))
                throw new ArgumentException("گذرواژه باید بین ۸ تا ۱۶ نویسه باشد و نویسهٔ کنترلی نداشته باشد.", nameof(password));
        }

        private static void ValidateRole(string role)
        {
            if (!Roles.Contains(role, StringComparer.Ordinal)) throw new ArgumentException("نقش حساب کاربری معتبر نیست.", nameof(role));
        }

        private static string NormalizeUsername(string username) => (username ?? "").Trim().ToLowerInvariant();
        private static string NormalizeRecoveryCode(string value) => new string((value ?? "").Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        private static string UtcNow() => DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);

        private static string CreateRecoveryCode()
        {
            byte[] bytes = RandomBytes(24);
            return string.Concat(bytes.Select(value => value.ToString("X2", CultureInfo.InvariantCulture)));
        }

        private static byte[] RandomBytes(int count)
        {
            var bytes = new byte[count];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            return bytes;
        }

        private static byte[] HashSecret(string secret, byte[] salt, int iterations)
        {
            using (var derive = new Rfc2898DeriveBytes(secret ?? "", salt ?? new byte[32], iterations, HashAlgorithmName.SHA256))
                return derive.GetBytes(32);
        }

        private static bool FixedTimeEquals(byte[] left, byte[] right)
        {
            if (left == null || right == null || left.Length != right.Length) return false;
            int difference = 0;
            for (int i = 0; i < left.Length; i++) difference |= left[i] ^ right[i];
            return difference == 0;
        }
    }
}
