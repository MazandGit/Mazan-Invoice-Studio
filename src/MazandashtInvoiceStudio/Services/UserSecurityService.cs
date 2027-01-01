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
        EditIssuedInvoices,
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
        ViewEmployees,
        ManageEmployees,
        ViewEmployeeLedger,
        EditEmployeeLedger,
        ViewWeighbridgeLedger,
        EditWeighbridgeLedger,
        ImportWeighbridgeLedger,
        ViewReports
    }

    internal sealed class AuthenticatedUserSession
    {
        internal string UserId { get; set; } = "";
        internal string Username { get; set; } = "";
        internal string DisplayName { get; set; } = "";
        internal string Role { get; set; } = "viewer";
        internal string ParentUserId { get; set; } = "";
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
        internal string ParentUserId { get; set; } = "";
        internal string ManagerDisplayName { get; set; } = "";
        internal int TreeDepth { get; set; }
        internal bool IsActive { get; set; }
        internal bool? EditIssuedInvoicesOverride { get; set; }
        internal bool CanEditIssuedInvoices { get; set; }
        internal string EditIssuedInvoicesLabel => !UserSecurityService.DefaultPermissionForRole(Role, AppPermission.EditInvoices)
            ? (EditIssuedInvoicesOverride == true ? "تنظیم شده؛ بدون ویرایش پایه" : "ممنوع؛ نقش فقط‌خواندنی")
            : EditIssuedInvoicesOverride.HasValue
                ? (EditIssuedInvoicesOverride.Value ? "مجاز؛ دسترسی صریح" : "ممنوع؛ دسترسی صریح")
                : (CanEditIssuedInvoices ? "مجاز؛ مطابق نقش" : "ممنوع؛ مطابق نقش");
        internal DateTime CreatedAtUtc { get; set; }
        internal string RoleLabel => Role == "administrator"
            ? (string.IsNullOrWhiteSpace(ParentUserId) ? "مدیر کل" : "مدیر زیرمجموعه")
            : UserSecurityService.RoleLabel(Role);
        internal string ManagerLabel => string.IsNullOrWhiteSpace(ParentUserId)
            ? "بدون مدیر بالادست" : (string.IsNullOrWhiteSpace(ManagerDisplayName) ? "مدیر نامشخص" : ManagerDisplayName);
        internal string TreeDisplayName => new string('\u00A0', Math.Min(Math.Max(TreeDepth, 0), 12) * 2) +
            (TreeDepth > 0 ? "↳ " : "") + DisplayName;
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
        internal const string DeveloperAdministratorUsername = "majideisapour";
        internal const string DeveloperAdministratorDisplayName = "مجید عیسی‌پور";

        internal static AuthenticatedUserSession CurrentSession
        {
            get { lock (SessionLock) return currentSession; }
        }
        internal static string CurrentDisplayName => CurrentSession?.DisplayName;
        internal static string[] Roles => new[] { "administrator", "accountant", "operator", "viewer" };
        internal static bool IsGlobalAdministrator()
        {
            AuthenticatedUserSession session = CurrentSession;
            if (session == null) return false;
            if (session.IsTestSession)
                return session.Role == "administrator" && string.IsNullOrWhiteSpace(session.ParentUserId);

            string role = "", parentUserId = "";
            bool active = false;
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT Role,COALESCE(ParentUserId,''),IsActive FROM LocalUsers WHERE UserId=@id";
                command.Parameters.AddWithValue("@id", session.UserId);
                using (var reader = command.ExecuteReader())
                    if (reader.Read())
                    {
                        role = reader.GetString(0);
                        parentUserId = reader.GetString(1);
                        active = reader.GetInt32(2) == 1;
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
                currentSession.Role = role;
                currentSession.ParentUserId = parentUserId;
                session = currentSession;
            }
            return session.Role == "administrator" && string.IsNullOrWhiteSpace(session.ParentUserId);
        }

        internal static void Initialize(bool createSchema = true)
        {
            if (!createSchema) return;
            Directory.CreateDirectory(Database.DataDirectory);
            using (var connection = Database.Open())
            {
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = @"
CREATE TABLE IF NOT EXISTS LocalUsers(
    UserId TEXT PRIMARY KEY NOT NULL,
    Username TEXT NOT NULL COLLATE NOCASE UNIQUE,
    DisplayName TEXT NOT NULL,
    Role TEXT NOT NULL CHECK(Role IN ('administrator','accountant','operator','viewer')),
    ParentUserId TEXT NULL,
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
CREATE INDEX IF NOT EXISTS IX_LocalUserAudit_UserDate ON LocalUserAudit(UserId,CreatedAtUtc DESC);
CREATE TABLE IF NOT EXISTS LocalUserPermissionOverrides(
    UserId TEXT NOT NULL REFERENCES LocalUsers(UserId) ON DELETE CASCADE,
    PermissionCode TEXT NOT NULL CHECK(PermissionCode IN ('EDIT_ISSUED_INVOICES')),
    IsAllowed INTEGER NOT NULL CHECK(IsAllowed IN (0,1)),
    UpdatedAtUtc TEXT NOT NULL,
    PRIMARY KEY(UserId,PermissionCode)
);";
                    command.ExecuteNonQuery();
                }
                EnsureHierarchySchema(connection);
            }
        }

        private static void EnsureHierarchySchema(SQLiteConnection connection)
        {
            bool hasParentColumn = false;
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "PRAGMA table_info(LocalUsers)";
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                        if (string.Equals(Convert.ToString(reader["name"], CultureInfo.InvariantCulture), "ParentUserId", StringComparison.OrdinalIgnoreCase))
                            hasParentColumn = true;
            }
            if (!hasParentColumn)
            {
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "ALTER TABLE LocalUsers ADD COLUMN ParentUserId TEXT NULL";
                    command.ExecuteNonQuery();
                }
            }
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"CREATE INDEX IF NOT EXISTS IX_LocalUsers_ParentActive ON LocalUsers(ParentUserId,IsActive);
UPDATE LocalUsers
SET ParentUserId=(SELECT audit.ActorUserId FROM LocalUserAudit audit
    INNER JOIN LocalUsers manager ON manager.UserId=audit.ActorUserId
    WHERE audit.UserId=LocalUsers.UserId AND audit.EventType='USER_CREATED'
      AND audit.ActorUserId<>'' AND audit.ActorUserId<>LocalUsers.UserId
    ORDER BY audit.CreatedAtUtc LIMIT 1)
WHERE ParentUserId IS NULL
  AND EXISTS(SELECT 1 FROM LocalUserAudit audit
    INNER JOIN LocalUsers manager ON manager.UserId=audit.ActorUserId
    WHERE audit.UserId=LocalUsers.UserId AND audit.EventType='USER_CREATED'
      AND audit.ActorUserId<>'' AND audit.ActorUserId<>LocalUsers.UserId);";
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
            if (!string.Equals(NormalizeUsername(username), DeveloperAdministratorUsername, StringComparison.Ordinal) ||
                !string.Equals((displayName ?? "").Trim(), DeveloperAdministratorDisplayName, StringComparison.Ordinal))
                throw new ArgumentException("مدیر کل نخست باید با نام کاربری majideisapour و نام نمایشی مجید عیسی‌پور ساخته شود.");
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
                    InsertUser(connection, transaction, userId, NormalizeUsername(username), displayName.Trim(), "administrator", null,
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
                Role = "administrator",
                ParentUserId = ""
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
            AuthenticatedUserSession actor = CurrentSession;
            if (actor == null || actor.IsTestSession || string.IsNullOrWhiteSpace(actor.UserId))
                throw new UnauthorizedAccessException("ایجاد حساب فقط از نشست واقعی مدیر مجاز است.");
            string parentUserId = actor.UserId;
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
                    DemandCurrentManager(actor.UserId, connection, transaction);
                    InsertUser(connection, transaction, userId, NormalizeUsername(username), displayName.Trim(), role, parentUserId,
                        passwordSalt, passwordHash, recoverySalt, recoveryHash, UtcNow());
                    InsertAudit(connection, transaction, userId, "USER_CREATED", "ایجاد حساب با نقش «" + RoleLabel(role) + "»؛ مدیر مستقیم=" + parentUserId);
                    transaction.Commit();
                }
            }
            catch { throw; }
            return new UserCredentialResult
            {
                Session = new AuthenticatedUserSession
                {
                    UserId = userId, Username = NormalizeUsername(username), DisplayName = displayName.Trim(),
                    Role = role, ParentUserId = parentUserId
                },
                RecoveryCode = recovery
            };
        }

        /// <summary>Verifies a local account and returns a candidate session without activating the process-wide desktop session.</summary>
        internal static AuthenticatedUserSession Authenticate(string username, string password, out string error)
        {
            error = "نام کاربری یا گذرواژه نادرست است.";
            string normalized = NormalizeUsername(username);
            if (normalized.Length == 0 || password == null) return null;
            string id, display, role, parentUserId, lockedText;
            byte[] salt, expected;
            int iterations, failures;
            bool active;
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = @"SELECT UserId,DisplayName,Role,COALESCE(ParentUserId,''),PasswordSalt,PasswordHash,PasswordIterations,
IsActive,FailedLoginCount,COALESCE(LockedUntilUtc,'') FROM LocalUsers WHERE Username=@username COLLATE NOCASE";
                command.Parameters.AddWithValue("@username", normalized);
                using (var reader = command.ExecuteReader())
                {
                    if (!reader.Read())
                    {
                        HashSecret(password, new byte[32], PasswordIterations);
                        return null;
                    }
                    id = reader.GetString(0); display = reader.GetString(1); role = reader.GetString(2); parentUserId = reader.GetString(3);
                    salt = (byte[])reader[4]; expected = (byte[])reader[5]; iterations = reader.GetInt32(6);
                    active = reader.GetInt32(7) == 1; failures = reader.GetInt32(8); lockedText = reader.GetString(9);
                }
            }
            if (!active) { error = "این حساب غیرفعال است؛ با مدیر بالادست خود تماس بگیرید."; return null; }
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
            return new AuthenticatedUserSession { UserId = id, Username = normalized, DisplayName = display, Role = role, ParentUserId = parentUserId };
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
            string parentUserId = "";
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COALESCE(ParentUserId,'') FROM LocalUsers WHERE UserId=@id";
                command.Parameters.AddWithValue("@id", id);
                parentUserId = Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture) ?? "";
            }
            var session = new AuthenticatedUserSession
            {
                UserId = id, Username = normalized, DisplayName = DisplayNameFor(id), Role = role, ParentUserId = parentUserId
            };
            ActivateSession(session);
            return new UserCredentialResult { Session = session, RecoveryCode = replacement };
        }

        internal static List<UserAccountSummary> LoadUsers()
        {
            Demand(AppPermission.ManageUsers);
            AuthenticatedUserSession actor = CurrentSession;
            using (var connection = Database.Open())
            {
                List<UserAccountSummary> allUsers = ReadUserAccounts(connection, null);
                if (actor == null) throw new UnauthorizedAccessException("نشست مدیر برای نمایش کاربران معتبر نیست.");
                bool showAll = actor.IsTestSession ||
                    (actor.Role == "administrator" && string.IsNullOrWhiteSpace(actor.ParentUserId));
                if (showAll) return ArrangeUserTree(allUsers, null, true);
                return ArrangeUserTree(allUsers, actor.UserId, false);
            }
        }

        private static List<UserAccountSummary> ReadUserAccounts(SQLiteConnection connection, SQLiteTransaction transaction)
        {
            var users = new List<UserAccountSummary>();
            using (var command = connection.CreateCommand())
            {
                if (transaction != null) command.Transaction = transaction;
                command.CommandText = @"SELECT user.UserId,user.Username,user.DisplayName,user.Role,COALESCE(user.ParentUserId,''),
COALESCE(manager.DisplayName,''),user.IsActive,user.CreatedAtUtc,editPermission.IsAllowed
FROM LocalUsers user LEFT JOIN LocalUsers manager ON manager.UserId=user.ParentUserId
LEFT JOIN LocalUserPermissionOverrides editPermission ON editPermission.UserId=user.UserId AND editPermission.PermissionCode='EDIT_ISSUED_INVOICES'
ORDER BY user.CreatedAtUtc,user.Username";
                using (var reader = command.ExecuteReader())
                    while (reader.Read())
                    {
                        string role = reader.GetString(3);
                        bool? permissionOverride = reader.IsDBNull(8) ? (bool?)null : reader.GetInt32(8) == 1;
                        users.Add(new UserAccountSummary
                        {
                            UserId = reader.GetString(0), Username = reader.GetString(1), DisplayName = reader.GetString(2),
                            Role = role, ParentUserId = reader.GetString(4), ManagerDisplayName = reader.GetString(5),
                            IsActive = reader.GetInt32(6) == 1,
                            EditIssuedInvoicesOverride = permissionOverride,
                            CanEditIssuedInvoices = EffectivePermissionForRole(role, AppPermission.EditIssuedInvoices, permissionOverride),
                            CreatedAtUtc = DateTime.Parse(reader.GetString(7), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
                        });
                    }
            }
            return users;
        }

        private static List<UserAccountSummary> ArrangeUserTree(List<UserAccountSummary> users, string rootUserId, bool includeAll)
        {
            var byId = users.ToDictionary(user => user.UserId, StringComparer.Ordinal);
            var childrenByParent = users.GroupBy(user => user.ParentUserId ?? "", StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.OrderBy(user => user.CreatedAtUtc)
                    .ThenBy(user => user.Username, StringComparer.OrdinalIgnoreCase).ToList(), StringComparer.Ordinal);
            var result = new List<UserAccountSummary>();
            var visited = new HashSet<string>(StringComparer.Ordinal);

            Action<UserAccountSummary, int> appendTree = (root, depth) =>
            {
                var pending = new Stack<Tuple<UserAccountSummary, int>>();
                pending.Push(Tuple.Create(root, depth));
                while (pending.Count > 0)
                {
                    Tuple<UserAccountSummary, int> entry = pending.Pop();
                    UserAccountSummary user = entry.Item1;
                    if (!visited.Add(user.UserId)) continue;
                    user.TreeDepth = entry.Item2;
                    result.Add(user);
                    if (!childrenByParent.TryGetValue(user.UserId, out List<UserAccountSummary> children)) continue;
                    for (int index = children.Count - 1; index >= 0; index--)
                        pending.Push(Tuple.Create(children[index], entry.Item2 + 1));
                }
            };

            if (!includeAll)
            {
                if (byId.TryGetValue(rootUserId ?? "", out UserAccountSummary root)) appendTree(root, 0);
                return result;
            }

            foreach (UserAccountSummary root in users.Where(user => string.IsNullOrWhiteSpace(user.ParentUserId) || !byId.ContainsKey(user.ParentUserId))
                .OrderBy(user => user.CreatedAtUtc).ThenBy(user => user.Username, StringComparer.OrdinalIgnoreCase))
                appendTree(root, 0);
            // Keep malformed/orphaned/cyclic records visible to the global administrator without trusting their ancestry.
            foreach (UserAccountSummary unvisited in users.OrderBy(user => user.CreatedAtUtc)
                .ThenBy(user => user.Username, StringComparer.OrdinalIgnoreCase))
                if (!visited.Contains(unvisited.UserId)) appendTree(unvisited, 0);
            return result;
        }

        private static void DemandCurrentManager(string managerUserId, SQLiteConnection connection, SQLiteTransaction transaction)
        {
            AuthenticatedUserSession actor = CurrentSession;
            if (actor == null || actor.IsTestSession || !string.Equals(actor.UserId, managerUserId, StringComparison.Ordinal))
                throw new UnauthorizedAccessException("نشست مدیر برای ایجاد کاربر معتبر نیست.");
            UserAccountSummary manager = ReadUserAccounts(connection, transaction)
                .FirstOrDefault(user => string.Equals(user.UserId, managerUserId, StringComparison.Ordinal));
            if (manager == null || !manager.IsActive || manager.Role != "administrator")
                throw new UnauthorizedAccessException("مدیر ایجادکننده غیرفعال شده یا دیگر دسترسی مدیریتی ندارد.");
        }

        private static void DemandCanManageUser(string userId)
        {
            AuthenticatedUserSession actor = CurrentSession;
            if (actor != null && actor.IsTestSession) return;
            using (var connection = Database.Open()) DemandCanManageUser(userId, connection, null);
        }

        private static void DemandCanManageUser(string userId, SQLiteConnection connection, SQLiteTransaction transaction)
        {
            AuthenticatedUserSession actor = CurrentSession;
            if (actor == null) throw new UnauthorizedAccessException("نشست مدیر برای این عملیات معتبر نیست.");
            if (actor.IsTestSession) return;
            List<UserAccountSummary> allUsers = ReadUserAccounts(connection, transaction);
            var byId = allUsers.ToDictionary(user => user.UserId, StringComparer.Ordinal);
            if (!byId.TryGetValue(actor.UserId, out UserAccountSummary manager) || !manager.IsActive || manager.Role != "administrator")
                throw new UnauthorizedAccessException("مدیر جاری غیرفعال شده یا دیگر دسترسی مدیریتی ندارد.");
            if (!byId.TryGetValue(userId ?? "", out UserAccountSummary target))
                throw new UnauthorizedAccessException("این حساب خارج از محدودهٔ مدیریت شماست یا دیگر در دسترس نیست.");
            if (string.IsNullOrWhiteSpace(manager.ParentUserId)) return;

            var visited = new HashSet<string>(StringComparer.Ordinal);
            UserAccountSummary current = target;
            while (!string.IsNullOrWhiteSpace(current.ParentUserId))
            {
                string parentId = current.ParentUserId;
                if (string.Equals(parentId, manager.UserId, StringComparison.Ordinal)) return;
                if (!visited.Add(parentId) || !byId.TryGetValue(parentId, out current)) break;
            }
            throw new UnauthorizedAccessException("فقط می‌توانید کاربران زیرمجموعهٔ مستقیم یا غیرمستقیم خود را مدیریت کنید.");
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
            UpdateUserAccess(userId, role, isActive, null, false);
        }

        internal static void UpdateUserAccess(string userId, string role, bool isActive,
            bool? editIssuedInvoicesOverride, bool updateEditIssuedInvoicesOverride)
        {
            Demand(AppPermission.ManageUsers);
            ValidateRole(role);
            if (string.Equals(CurrentSession?.UserId, userId, StringComparison.Ordinal))
                throw new InvalidOperationException("نقش، وضعیت و مجوزهای حساب جاری را نمی‌توان از همین نشست تغییر داد.");
            DemandCanManageUser(userId);
            if ((!isActive || role != "administrator") && IsLastGlobalAdministrator(userId))
                throw new InvalidOperationException("نمی‌توان آخرین مدیر کل فعال را حذف یا غیرفعال کرد.");

            string backup = RequireBackup(updateEditIssuedInvoicesOverride
                ? "تغییر نقش، وضعیت یا مجوز ویرایش فاکتور صادرشدهٔ کاربر"
                : "تغییر نقش یا وضعیت کاربر");
            using (var connection = Database.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                DemandCanManageUser(userId, connection, transaction);
                if ((!isActive || role != "administrator") && IsLastGlobalAdministrator(userId, connection, transaction))
                    throw new InvalidOperationException("نمی‌توان آخرین مدیر کل فعال را حذف یا غیرفعال کرد.");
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
                bool? previousEditIssuedOverride = ReadPermissionOverride(connection, transaction, userId, AppPermission.EditIssuedInvoices);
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

                if (updateEditIssuedInvoicesOverride && previousEditIssuedOverride != editIssuedInvoicesOverride)
                {
                    command.Parameters.Clear();
                    if (editIssuedInvoicesOverride.HasValue)
                    {
                        command.CommandText = @"INSERT OR REPLACE INTO LocalUserPermissionOverrides
(UserId,PermissionCode,IsAllowed,UpdatedAtUtc) VALUES(@id,'EDIT_ISSUED_INVOICES',@allowed,@now)";
                        command.Parameters.AddWithValue("@id", userId);
                        command.Parameters.AddWithValue("@allowed", editIssuedInvoicesOverride.Value ? 1 : 0);
                        command.Parameters.AddWithValue("@now", UtcNow());
                        command.ExecuteNonQuery();
                        InsertAudit(connection, transaction, userId, "USER_ISSUED_INVOICE_EDIT_ACCESS_CHANGED",
                            editIssuedInvoicesOverride.Value ? "مجوز صریح ویرایش فاکتور صادرشده فعال شد" : "مجوز صریح ویرایش فاکتور صادرشده برداشته شد");
                    }
                    else
                    {
                        command.CommandText = "DELETE FROM LocalUserPermissionOverrides WHERE UserId=@id AND PermissionCode='EDIT_ISSUED_INVOICES'";
                        command.Parameters.AddWithValue("@id", userId);
                        command.ExecuteNonQuery();
                        InsertAudit(connection, transaction, userId, "USER_ISSUED_INVOICE_EDIT_ACCESS_CHANGED",
                            "مجوز ویرایش فاکتور صادرشده به دسترسی پیش‌فرض نقش بازگشت");
                    }
                }
                transaction.Commit();
            }
        }

        internal static bool HasPermission(AppPermission permission)
        {
            AuthenticatedUserSession session = CurrentSession;
            if (session == null) return false;
            if (session.IsTestSession) return EffectivePermissionForRole(session.Role, permission, null);

            string username = "", displayName = "", role = "", parentUserId = "";
            bool active = false;
            bool? explicitPermission = null;
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT Username,DisplayName,Role,COALESCE(ParentUserId,''),IsActive FROM LocalUsers WHERE UserId=@id";
                command.Parameters.AddWithValue("@id", session.UserId);
                using (var reader = command.ExecuteReader())
                {
                    if (reader.Read())
                    {
                        username = reader.GetString(0);
                        displayName = reader.GetString(1);
                        role = reader.GetString(2);
                        parentUserId = reader.GetString(3);
                        active = reader.GetInt32(4) == 1;
                    }
                }
                explicitPermission = ReadPermissionOverride(connection, null, session.UserId, permission);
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
                currentSession.ParentUserId = parentUserId;
                session = currentSession;
            }
            return EffectivePermissionForRole(session.Role, permission, explicitPermission);
        }

        private static bool? ReadPermissionOverride(SQLiteConnection connection, SQLiteTransaction transaction,
            string userId, AppPermission permission)
        {
            if (permission != AppPermission.EditIssuedInvoices || string.IsNullOrWhiteSpace(userId)) return null;
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "SELECT IsAllowed FROM LocalUserPermissionOverrides WHERE UserId=@id AND PermissionCode='EDIT_ISSUED_INVOICES'";
                command.Parameters.AddWithValue("@id", userId);
                object value = command.ExecuteScalar();
                return value == null || value == DBNull.Value ? (bool?)null : Convert.ToInt32(value, CultureInfo.InvariantCulture) == 1;
            }
        }

        internal static bool DefaultPermissionForRole(string role, AppPermission permission)
        {
            return RoleAllows(role, permission);
        }

        internal static bool EffectivePermissionForRole(string role, AppPermission permission, bool? explicitOverride)
        {
            if (permission != AppPermission.EditIssuedInvoices) return RoleAllows(role, permission);
            return RoleAllows(role, AppPermission.EditInvoices) &&
                (explicitOverride ?? RoleAllows(role, AppPermission.EditIssuedInvoices));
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
                case "administrator": return "مدیر";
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
                command.CommandText = "SELECT COUNT(*) FROM LocalUsers WHERE Role='administrator' AND ParentUserId IS NULL AND IsActive=1";
                return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) > 0;
            }
        }

        private static bool RoleAllows(string role, AppPermission permission)
        {
            if (role == "administrator") return true;
            if (role == "accountant") return permission != AppPermission.ManageUsers && permission != AppPermission.ManageSettings &&
                permission != AppPermission.ManageEmployees;
            if (role == "operator") return permission == AppPermission.ViewEmployees ||
                permission == AppPermission.ViewInvoices || permission == AppPermission.EditInvoices ||
                permission == AppPermission.ViewWeighbridgeLedger || permission == AppPermission.EditWeighbridgeLedger ||
                permission == AppPermission.ViewBasketLedger || permission == AppPermission.EditBasketLedger ||
                permission == AppPermission.ViewMiscPurchases || permission == AppPermission.EditMiscPurchases ||
                permission == AppPermission.ViewReports;
            if (role == "viewer") return permission == AppPermission.ViewInvoices ||
                permission == AppPermission.ViewWeighbridgeLedger || permission == AppPermission.ViewBasketLedger ||
                permission == AppPermission.ViewMiscPurchases || permission == AppPermission.ViewReports;
            return false;
        }

        private static void SetUserProperty(string userId, string column, string value, string eventType, string details)
        {
            if (column != "Role") throw new ArgumentOutOfRangeException(nameof(column));
            if (string.Equals(CurrentSession?.UserId, userId, StringComparison.Ordinal))
                throw new InvalidOperationException("نقش حساب جاری قابل تغییر نیست.");
            DemandCanManageUser(userId);
            if (value != "administrator" && IsLastGlobalAdministrator(userId))
                throw new InvalidOperationException("نمی‌توان نقش آخرین مدیر کل فعال را حذف کرد.");
            string backup = RequireBackup("تغییر نقش کاربر");
            try
            {
                using (var connection = Database.Open())
                using (var transaction = connection.BeginTransaction(IsolationLevel.Serializable))
                using (var command = connection.CreateCommand())
                {
                    command.Transaction = transaction;
                    DemandCanManageUser(userId, connection, transaction);
                    if (value != "administrator" && IsLastGlobalAdministrator(userId, connection, transaction))
                        throw new InvalidOperationException("نمی‌توان نقش آخرین مدیر کل فعال را حذف کرد.");
                    command.CommandText = "UPDATE LocalUsers SET Role=@role,UpdatedAtUtc=@now WHERE UserId=@id";
                    command.Parameters.AddWithValue("@role", value); command.Parameters.AddWithValue("@now", UtcNow()); command.Parameters.AddWithValue("@id", userId);
                    if (command.ExecuteNonQuery() != 1) throw new InvalidOperationException("حساب کاربری پیدا نشد.");
                    InsertAudit(connection, transaction, userId, eventType, details);
                    transaction.Commit();
                }
            }
            catch { throw; }
        }

        private static bool IsLastGlobalAdministrator(string userId)
        {
            using (var connection = Database.Open()) return IsLastGlobalAdministrator(userId, connection, null);
        }

        private static bool IsLastGlobalAdministrator(string userId, SQLiteConnection connection, SQLiteTransaction transaction)
        {
            using (var command = connection.CreateCommand())
            {
                if (transaction != null) command.Transaction = transaction;
                command.CommandText = @"SELECT CASE WHEN EXISTS(
    SELECT 1 FROM LocalUsers target
    WHERE target.UserId=@id AND target.Role='administrator' AND target.ParentUserId IS NULL AND target.IsActive=1
      AND NOT EXISTS(SELECT 1 FROM LocalUsers other
        WHERE other.Role='administrator' AND other.ParentUserId IS NULL AND other.IsActive=1 AND other.UserId<>target.UserId)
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
            string username, string displayName, string role, string parentUserId, byte[] passwordSalt, byte[] passwordHash,
            byte[] recoverySalt, byte[] recoveryHash, string now)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = @"INSERT INTO LocalUsers
(UserId,Username,DisplayName,Role,ParentUserId,PasswordSalt,PasswordHash,PasswordIterations,RecoverySalt,RecoveryHash,IsActive,FailedLoginCount,CreatedAtUtc,UpdatedAtUtc)
VALUES(@id,@username,@name,@role,@parent,@salt,@hash,@iterations,@recoverySalt,@recoveryHash,1,0,@now,@now)";
                command.Parameters.AddWithValue("@id", userId); command.Parameters.AddWithValue("@username", username);
                command.Parameters.AddWithValue("@name", displayName); command.Parameters.AddWithValue("@role", role);
                command.Parameters.AddWithValue("@parent", string.IsNullOrWhiteSpace(parentUserId) ? (object)DBNull.Value : parentUserId);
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

        internal static void RecordActionAudit(SQLiteConnection connection, SQLiteTransaction transaction,
            string actorUserId, string eventType, string details)
        {
            if (connection == null) throw new ArgumentNullException(nameof(connection));
            if (transaction == null) throw new ArgumentNullException(nameof(transaction));
            if (string.IsNullOrWhiteSpace(actorUserId))
                throw new UnauthorizedAccessException("برای ثبت ممیزی، کاربر واردشده مشخص نیست؛ تغییری ثبت نشد.");

            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "INSERT INTO LocalUserAudit(UserId,EventType,ActorUserId,CreatedAtUtc,Details) VALUES(@id,@event,@actor,@date,@details)";
                command.Parameters.AddWithValue("@id", actorUserId);
                command.Parameters.AddWithValue("@event", eventType ?? "");
                command.Parameters.AddWithValue("@actor", actorUserId);
                command.Parameters.AddWithValue("@date", UtcNow());
                command.Parameters.AddWithValue("@details", details ?? "");
                command.ExecuteNonQuery();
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
