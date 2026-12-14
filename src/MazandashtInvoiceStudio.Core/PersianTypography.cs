using System;

namespace MazandashtInvoiceStudio.Core
{
    public static class PersianTypography
    {
        public static string Normalize(string text)
        {
            if (text == null) return "";
            var chars = text.ToCharArray();
            int length = 0;
            for (int i = 0; i < chars.Length; i++)
            {
                char value = chars[i];
                if (value == '\u0640') continue; // Arabic tatweel has no place in Persian invoice copy.
                if (value == '\u0643') value = '\u06a9';
                else if (value == '\u064a' || value == '\u0649') value = '\u06cc';
                else if (value == ',' && !(i > 0 && i + 1 < chars.Length && char.IsDigit(chars[i - 1]) && char.IsDigit(chars[i + 1]))) value = '\u060c';
                else if (value == ';') value = '\u061b';
                else if (value == '?' && !(i > 0 && char.IsDigit(chars[i - 1]))) value = '\u061f';
                chars[length++] = value;
            }
            return new string(chars, 0, length);
        }

        public static string Digits(string text) => PersianText.Digits(Normalize(text));
    }
}
