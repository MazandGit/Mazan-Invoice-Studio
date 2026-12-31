using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Data;
using MazandashtInvoiceStudio.Services;
using MazandashtInvoiceStudio.Views;

namespace MazandashtInvoiceStudio
{
    internal sealed class QuickAddChoice
    {
        internal static readonly QuickAddChoice Instance = new QuickAddChoice();
        private const string Caption = "+ افزودن سریع";

        public string Name => Caption;
        public string Label => Caption;
        public string DisplayLabel => Caption;
        public string InvoiceRowLabel => Caption;
        public string Code => "";
        public int? Id => null;
        public override string ToString() => Caption;

        private QuickAddChoice() { }
    }

    internal static class QuickAddItems
    {
        internal static List<object> WithOption(IEnumerable items, bool allowed)
        {
            var result = items == null ? new List<object>() : items.Cast<object>().Where(item => item != null).ToList();
            if (allowed && !result.Any(IsChoice)) result.Add(QuickAddChoice.Instance);
            return result;
        }

        internal static bool IsChoice(object item) => item is QuickAddChoice;

        internal static bool CanAdd(QuickAddEntity entity)
        {
            switch (entity)
            {
                case QuickAddEntity.Account: return UserSecurityService.HasPermission(AppPermission.ManageAccounts);
                case QuickAddEntity.Cargo:
                case QuickAddEntity.Basket:
                case QuickAddEntity.Product: return UserSecurityService.HasPermission(AppPermission.ManageCatalog);
                case QuickAddEntity.PaymentMethod:
                case QuickAddEntity.Bank: return UserSecurityService.HasPermission(AppPermission.ManageSettings);
                default: return false;
            }
        }

        internal static QuickAddResult Show(Window owner, QuickAddEntity entity, string defaultPartyRole = null, int? linkBasketToCargoId = null)
        {
            UserSecurityService.Demand(PermissionFor(entity));
            var dialog = new QuickAddWindow(entity, defaultPartyRole, linkBasketToCargoId);
            if (owner != null) dialog.Owner = owner;
            return dialog.ShowDialog() == true ? dialog.Result : null;
        }

        internal static AppPermission PermissionFor(QuickAddEntity entity)
        {
            switch (entity)
            {
                case QuickAddEntity.Account: return AppPermission.ManageAccounts;
                case QuickAddEntity.Cargo:
                case QuickAddEntity.Basket:
                case QuickAddEntity.Product: return AppPermission.ManageCatalog;
                case QuickAddEntity.PaymentMethod:
                case QuickAddEntity.Bank: return AppPermission.ManageSettings;
                default: throw new System.ArgumentOutOfRangeException(nameof(entity));
            }
        }
    }

    /// <summary>Appends the authorized quick-add action to collection-valued WPF selectors.</summary>
    public sealed class QuickAddItemsConverter : IValueConverter, IMultiValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            QuickAddEntity entity = ParseEntity(parameter);
            return QuickAddItems.WithOption(value as IEnumerable, QuickAddItems.CanAdd(entity));
        }

        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            QuickAddEntity entity = ParseEntity(parameter);
            bool contextAvailable = entity != QuickAddEntity.Basket ||
                (values != null && values.Length > 1 && values[1] != null && values[1] != DependencyProperty.UnsetValue);
            return QuickAddItems.WithOption(values != null && values.Length > 0 ? values[0] as IEnumerable : null,
                contextAvailable && QuickAddItems.CanAdd(entity));
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
            targetTypes.Select(type => Binding.DoNothing).ToArray();

        private static QuickAddEntity ParseEntity(object parameter)
        {
            string name = System.Convert.ToString(parameter, CultureInfo.InvariantCulture);
            return Enum.TryParse(name, true, out QuickAddEntity entity) ? entity : QuickAddEntity.Account;
        }
    }

    internal enum QuickAddEntity
    {
        Account,
        Cargo,
        Basket,
        Product,
        PaymentMethod,
        Bank
    }

    internal sealed class QuickAddResult
    {
        internal string Code { get; set; } = "";
        internal int? Id { get; set; }
        internal string Name { get; set; } = "";
        internal object Item { get; set; }
    }

}
