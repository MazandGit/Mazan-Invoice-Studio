using System.Globalization;
using System.Text;
namespace MazandashtInvoiceStudio.Core
{
    public static class OperationalVolumeKey
    {
        public static string Create(string invoiceUid,string productName,string basketName)
        {
            var key=new StringBuilder();
            Append(key,invoiceUid);
            Append(key,productName);
            Append(key,basketName);
            return key.ToString();
        }
        private static void Append(StringBuilder key,string value)
        {
            value=value??string.Empty;
            key.Append(value.Length.ToString(CultureInfo.InvariantCulture));
            key.Append(':');
            key.Append(value);
            key.Append('|');
        }
    }
}
