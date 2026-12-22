using System;
using System.Security.Cryptography;
using System.Text;

namespace MazandashtInvoiceStudio.Services
{
    /// <summary>
    /// Stores an optional local sign-in preference. The password is DPAPI-protected
    /// for the current Windows user and remains separate from the account password hash.
    /// </summary>
    internal static class LoginPreference
    {
        private const string RememberedUsernameSettingKey = "RememberedLoginUsername";
        internal const string ProtectedPasswordSettingKey = "RememberedLoginPasswordProtected.v1";
        private static readonly byte[] PasswordEntropy = Encoding.UTF8.GetBytes("Mazan.InvoiceStudio.LoginPreference.v1");

        internal static string LoadRememberedUsername() =>
            (Database.GetSetting(RememberedUsernameSettingKey, "") ?? "").Trim();

        internal static string LoadRememberedPassword()
        {
            string username = LoadRememberedUsername();
            string protectedValue = Database.GetSetting(ProtectedPasswordSettingKey, "");
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(protectedValue))
            {
                if (!string.IsNullOrWhiteSpace(protectedValue)) ClearRememberedPassword();
                return "";
            }

            try
            {
                byte[] encrypted = Convert.FromBase64String(protectedValue);
                byte[] clear = ProtectedData.Unprotect(encrypted, PasswordEntropy, DataProtectionScope.CurrentUser);
                try { return new UTF8Encoding(false, true).GetString(clear); }
                finally { Array.Clear(clear, 0, clear.Length); }
            }
            catch (Exception ex) when (ex is FormatException || ex is CryptographicException || ex is DecoderFallbackException)
            {
                // A copied profile, changed Windows account, or damaged blob must never block sign-in.
                ClearRememberedPassword();
                return "";
            }
        }

        internal static void SaveRememberedUsername(string username)
        {
            string normalized = (username ?? "").Trim();
            string previous = LoadRememberedUsername();
            if (normalized.Length == 0)
            {
                ClearRememberedCredentials();
                return;
            }
            if (!string.Equals(previous, normalized, StringComparison.OrdinalIgnoreCase))
                ClearRememberedPassword();
            Database.SetSetting(RememberedUsernameSettingKey, normalized);
        }

        internal static void SaveRememberedCredentials(string username, string password)
        {
            string normalized = (username ?? "").Trim();
            if (normalized.Length == 0 || string.IsNullOrEmpty(password))
                throw new ArgumentException("نام کاربری و گذرواژه برای ذخیرهٔ اختیاری لازم‌اند.");

            byte[] clear = Encoding.UTF8.GetBytes(password);
            try
            {
                byte[] protectedBytes = ProtectedData.Protect(clear, PasswordEntropy, DataProtectionScope.CurrentUser);
                try
                {
                    SaveRememberedUsername(normalized);
                    Database.SetSetting(ProtectedPasswordSettingKey, Convert.ToBase64String(protectedBytes));
                }
                finally { Array.Clear(protectedBytes, 0, protectedBytes.Length); }
            }
            finally { Array.Clear(clear, 0, clear.Length); }
        }

        internal static void ApplyRememberedCredentials(bool enabled, string username, string password)
        {
            if (!enabled)
            {
                ClearRememberedCredentials();
                return;
            }
            SaveRememberedCredentials(username, password);
        }

        internal static void ClearRememberedPassword() => Database.SetSetting(ProtectedPasswordSettingKey, "");

        internal static void ClearRememberedCredentials()
        {
            ClearRememberedPassword();
            Database.SetSetting(RememberedUsernameSettingKey, "");
        }
    }
}
