using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio.Views
{
    /// <summary>Small modal editor used by operational master-data pickers; it does not replace their owning windows.</summary>
    internal sealed class QuickAddWindow : Window
    {
        private readonly QuickAddEntity entity;
        private readonly string defaultPartyRole;
        private readonly int? linkBasketToCargoId;
        private readonly StackPanel fields = new StackPanel();
        private readonly TextBlock errorText = new TextBlock { Foreground = Brush("#A52A2A"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 8, 2, 3) };
        private readonly Dictionary<string, TextBox> textBoxes = new Dictionary<string, TextBox>(StringComparer.Ordinal);
        private readonly Dictionary<string, ComboBox> comboBoxes = new Dictionary<string, ComboBox>(StringComparer.Ordinal);
        private bool loadingProductReferences;
        private string suggestedProductName = "";

        internal QuickAddResult Result { get; private set; }

        internal QuickAddWindow(QuickAddEntity entity, string defaultPartyRole = null, int? linkBasketToCargoId = null)
        {
            UserSecurityService.Demand(QuickAddItems.PermissionFor(entity));
            this.entity = entity;
            this.defaultPartyRole = defaultPartyRole;
            this.linkBasketToCargoId = linkBasketToCargoId;
            Title = TitleFor(entity);
            Width = entity == QuickAddEntity.Product ? 560 : 460;
            MinWidth = Width;
            MaxHeight = 760;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            FlowDirection = FlowDirection.RightToLeft;
            Background = Brush("#F3F7F5");
            FontFamily = Application.Current?.TryFindResource("AppFont") as FontFamily;

            var root = new DockPanel { Margin = new Thickness(18) };
            var heading = new TextBlock
            {
                Text = TitleFor(entity), FontSize = 20, FontWeight = FontWeights.Bold,
                Foreground = Brush("#174536"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(1, 0, 1, 5)
            };
            DockPanel.SetDock(heading, Dock.Top);
            root.Children.Add(heading);

            var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
            var save = new Button { Content = "ذخیره و انتخاب", MinWidth = 128, MinHeight = 34, Margin = new Thickness(3), Padding = new Thickness(10, 4, 10, 4), Background = Brush("#176B5B"), Foreground = Brushes.White, IsDefault = true };
            var cancel = new Button { Content = "انصراف", MinWidth = 88, MinHeight = 34, Margin = new Thickness(3), Padding = new Thickness(10, 4, 10, 4), IsCancel = true };
            save.Click += Save_Click;
            cancel.Click += (sender, args) => DialogResult = false;
            actions.Children.Add(save);
            actions.Children.Add(cancel);
            DockPanel.SetDock(actions, Dock.Bottom);
            root.Children.Add(actions);

            var body = new StackPanel();
            body.Children.Add(new TextBlock
            {
                Text = "این پنجره فقط برای افزودن همین مورد است؛ پنجرهٔ دفتر یا صفحهٔ فعلی باز می‌ماند.",
                TextWrapping = TextWrapping.Wrap, Foreground = Brush("#526762"), Margin = new Thickness(1, 1, 1, 10)
            });
            body.Children.Add(fields);
            body.Children.Add(errorText);
            var scroll = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, MaxHeight = 620 };
            root.Children.Add(scroll);
            Content = root;

            BuildFields();
        }

        private void BuildFields()
        {
            switch (entity)
            {
                case QuickAddEntity.Account:
                    AddTextField("نام *", "firstName");
                    AddTextField("نام خانوادگی *", "lastName");
                    AddTextField("شماره موبایل *", "phone", leftToRight: true);
                    AddTextField("کد ملی · اختیاری", "national", leftToRight: true, maxLength: 10);
                    AddTextField("ایمیل · اختیاری", "email", leftToRight: true, maxLength: 254);
                    AddComboField("نوع حساب", "partyRole", AccountRoles(), defaultPartyRole ?? "هر دو");
                    break;
                case QuickAddEntity.Cargo:
                    AddTextField("نام مرکبات *", "name", maxLength: 120);
                    AddTextField("افت پیش‌فرض ٪", "loss", "0");
                    AddTextField("فی پیش‌فرض", "price", "0");
                    break;
                case QuickAddEntity.Basket:
                    AddTextField("نام سبد *", "name", maxLength: 120);
                    AddTextField("وزن خالی هر سبد · کیلوگرم", "tare", "0");
                    break;
                case QuickAddEntity.Product:
                    AddComboField("نوع مرکبات", "cargo", null, null, "Name");
                    AddComboField("سبد ثبت‌شده", "basket", null, null, "DisplayLabel");
                    AddTextField("نام محصول · اختیاری", "name", maxLength: 200);
                    AddProductReferenceChoices();
                    break;
                case QuickAddEntity.PaymentMethod:
                    AddTextField("نام روش پرداخت *", "name", maxLength: 80);
                    break;
                case QuickAddEntity.Bank:
                    AddTextField("نام بانک *", "name", maxLength: 120);
                    AddTextField("عنوان صاحب حساب · اختیاری", "accountTitle", maxLength: 160);
                    AddTextField("شماره حساب / شبا · اختیاری", "accountNumber", leftToRight: true, maxLength: 100);
                    break;
                default: throw new ArgumentOutOfRangeException(nameof(entity));
            }
        }

        private void AddProductReferenceChoices()
        {
            loadingProductReferences = true;
            try
            {
                comboBoxes["cargo"].ItemsSource = QuickAddItems.WithOption(Catalog.Loads(), QuickAddItems.CanAdd(QuickAddEntity.Cargo));
                comboBoxes["basket"].ItemsSource = new List<Basket>();
            }
            finally { loadingProductReferences = false; }
            comboBoxes["cargo"].SelectionChanged += ProductReference_Changed;
            comboBoxes["basket"].SelectionChanged += ProductReference_Changed;
            textBoxes["name"].TextChanged += (sender, args) =>
            {
                if (!string.IsNullOrWhiteSpace(textBoxes["name"].Text) && textBoxes["name"].Text != suggestedProductName)
                    suggestedProductName = "";
            };
        }

        private void ProductReference_Changed(object sender, SelectionChangedEventArgs args)
        {
            if (loadingProductReferences || !(sender is ComboBox source)) return;
            bool cargo = source == comboBoxes["cargo"];
            CargoType currentCargo = comboBoxes["cargo"].SelectedItem as CargoType;
            Basket currentBasket = comboBoxes["basket"].SelectedItem as Basket;
            if (QuickAddItems.IsChoice(source.SelectedItem))
            {
                object previous = args.RemovedItems.Count > 0 ? args.RemovedItems[0] : null;
                try
                {
                    if (!cargo && currentCargo == null)
                        throw new ArgumentException("برای افزودن سبد، ابتدا نوع مرکبات را انتخاب کنید.");
                    QuickAddResult created = QuickAddItems.Show(this,
                        cargo ? QuickAddEntity.Cargo : QuickAddEntity.Basket,
                        linkBasketToCargoId: cargo ? (int?)null : currentCargo.Id);
                    RefreshProductReferences(
                        cargo ? created?.Item as CargoType ?? previous as CargoType : currentCargo,
                        cargo ? currentBasket : created?.Item as Basket ?? previous as Basket);
                    if (created != null) errorText.Text = "";
                }
                catch (Exception ex)
                {
                    RefreshProductReferences(cargo ? previous as CargoType : currentCargo,
                        cargo ? currentBasket : previous as Basket);
                    errorText.Text = "افزودن مرجع انجام نشد: " + ex.Message;
                }
                return;
            }

            try
            {
                if (cargo) RefreshProductReferences(currentCargo, currentBasket);
                else SuggestProductName();
                errorText.Text = "";
            }
            catch (Exception ex)
            {
                errorText.Text = "بازخوانی فهرست مرکبات و سبدها انجام نشد: " + ex.Message;
            }
        }

        private void RefreshProductReferences(CargoType selectedCargo, Basket selectedBasket)
        {
            loadingProductReferences = true;
            try
            {
                comboBoxes["cargo"].ItemsSource = QuickAddItems.WithOption(Catalog.Loads(), QuickAddItems.CanAdd(QuickAddEntity.Cargo));
                IEnumerable<Basket> eligibleBaskets = selectedCargo == null
                    ? Enumerable.Empty<Basket>()
                    : Catalog.Baskets(selectedCargo.Id);
                comboBoxes["basket"].ItemsSource = QuickAddItems.WithOption(eligibleBaskets,
                    selectedCargo != null && QuickAddItems.CanAdd(QuickAddEntity.Basket));
                comboBoxes["cargo"].SelectedItem = selectedCargo == null ? null : comboBoxes["cargo"].Items
                    .Cast<object>().OfType<CargoType>().FirstOrDefault(item => item.Id == selectedCargo.Id);
                comboBoxes["basket"].SelectedItem = selectedBasket == null ? null : comboBoxes["basket"].Items
                    .Cast<object>().OfType<Basket>().FirstOrDefault(item => item.Id == selectedBasket.Id);
            }
            finally { loadingProductReferences = false; }
            SuggestProductName();
        }

        private void SuggestProductName()
        {
            var cargo = comboBoxes["cargo"].SelectedItem as CargoType;
            var basket = comboBoxes["basket"].SelectedItem as Basket;
            if (cargo == null || basket == null) return;
            TextBox name = textBoxes["name"];
            if (string.IsNullOrWhiteSpace(name.Text) || name.Text == suggestedProductName)
            {
                suggestedProductName = cargo.Name + " - " + basket.Name;
                name.Text = suggestedProductName;
            }
        }

        private List<string> AccountRoles()
        {
            if (defaultPartyRole == "فروشنده") return new List<string> { "فروشنده", "هر دو" };
            return new List<string> { "خریدار", "فروشنده", "هر دو", "نامشخص" };
        }

        private void AddTextField(string caption, string key, string value = "", bool leftToRight = false, int maxLength = 0)
        {
            var panel = new StackPanel { Margin = new Thickness(2, 2, 2, 5) };
            panel.Children.Add(new TextBlock { Text = caption, Foreground = Brush("#405A4E"), Margin = new Thickness(1, 0, 1, 2) });
            var box = new TextBox
            {
                Text = value, MinHeight = 32, Margin = new Thickness(1), Padding = new Thickness(7, 4, 7, 4),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            if (leftToRight) box.FlowDirection = FlowDirection.LeftToRight;
            if (maxLength > 0) box.MaxLength = maxLength;
            panel.Children.Add(box);
            fields.Children.Add(panel);
            textBoxes[key] = box;
        }

        private void AddComboField(string caption, string key, IEnumerable<string> values, string selected, string displayMemberPath = null)
        {
            var panel = new StackPanel { Margin = new Thickness(2, 2, 2, 5) };
            panel.Children.Add(new TextBlock { Text = caption, Foreground = Brush("#405A4E"), Margin = new Thickness(1, 0, 1, 2) });
            var box = new ComboBox { MinHeight = 32, Margin = new Thickness(1), VerticalContentAlignment = VerticalAlignment.Center };
            if (values != null) box.ItemsSource = values.ToList();
            if (!string.IsNullOrWhiteSpace(displayMemberPath)) box.DisplayMemberPath = displayMemberPath;
            if (selected != null) box.SelectedItem = selected;
            panel.Children.Add(box);
            fields.Children.Add(panel);
            comboBoxes[key] = box;
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                UserSecurityService.Demand(QuickAddItems.PermissionFor(entity));
                switch (entity)
                {
                    case QuickAddEntity.Account: SaveAccount(); break;
                    case QuickAddEntity.Cargo: SaveCargo(); break;
                    case QuickAddEntity.Basket: SaveBasket(); break;
                    case QuickAddEntity.Product: SaveProduct(); break;
                    case QuickAddEntity.PaymentMethod: SavePaymentMethod(); break;
                    case QuickAddEntity.Bank: SaveBank(); break;
                    default: throw new ArgumentOutOfRangeException(nameof(entity));
                }
                DialogResult = true;
            }
            catch (Exception ex)
            {
                errorText.Text = "ذخیره انجام نشد: " + ex.Message;
            }
        }

        private void SaveAccount()
        {
            string role = Convert.ToString(comboBoxes["partyRole"].SelectedItem, CultureInfo.InvariantCulture);
            if (string.IsNullOrWhiteSpace(role)) throw new ArgumentException("نوع حساب را انتخاب کنید.");
            if (defaultPartyRole == "فروشنده" && role != "فروشنده" && role != "هر دو")
                throw new ArgumentException("برای این فهرست، نقش فروشنده یا هر دو را انتخاب کنید.");
            string code = AccountService.Save(textBoxes["firstName"].Text, textBoxes["lastName"].Text,
                textBoxes["phone"].Text, textBoxes["national"].Text, role: role, email: textBoxes["email"].Text);
            Customer account = LoadAccount(code);
            if (account == null) throw new InvalidOperationException("حساب ذخیره شد اما از پایگاه داده بازخوانی نشد.");
            Result = new QuickAddResult { Code = account.Code, Name = account.Name, Item = account };
        }

        private static Customer LoadAccount(string code)
        {
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT Id,Code,Name,Phone,COALESCE(Details,''),COALESCE(PartyRole,'نامشخص'),COALESCE(Email,'') FROM Customers WHERE Code=@code";
                command.Parameters.AddWithValue("@code", code);
                using (var reader = command.ExecuteReader())
                {
                    if (!reader.Read()) return null;
                    return new Customer
                    {
                        Id = reader.GetInt32(0), Code = reader.GetString(1), Name = reader.GetString(2), Phone = reader.GetString(3),
                        Details = reader.GetString(4), PartyRole = reader.GetString(5), Email = reader.GetString(6)
                    };
                }
            }
        }

        private void SaveCargo()
        {
            string name = textBoxes["name"].Text.Trim();
            decimal loss = Number("loss");
            decimal price = Number("price");
            int id = Catalog.SaveCargo(name, loss, price);
            CargoType cargo = Catalog.LoadsForManagement().FirstOrDefault(item => item.Id == id);
            if (cargo == null) throw new InvalidOperationException("نوع مرکبات ذخیره شد اما بازخوانی نشد.");
            Result = new QuickAddResult { Id = id, Name = cargo.Name, Item = cargo };
        }

        private void SaveBasket()
        {
            string name = textBoxes["name"].Text.Trim();
            decimal tare = Number("tare");
            int id = Catalog.SaveBasket(name, tare);
            if (linkBasketToCargoId.HasValue)
                Catalog.AllowBasket(linkBasketToCargoId.Value, id);
            Basket basket = Catalog.BasketsForManagement().FirstOrDefault(item => item.Id == id);
            if (basket == null) throw new InvalidOperationException("سبد ذخیره شد اما بازخوانی نشد.");
            Result = new QuickAddResult { Id = id, Name = basket.Name, Item = basket };
        }

        private void SaveProduct()
        {
            var cargo = comboBoxes["cargo"].SelectedItem as CargoType;
            var basket = comboBoxes["basket"].SelectedItem as Basket;
            if (cargo == null || basket == null) throw new ArgumentException("نوع مرکبات و سبد فعال را انتخاب کنید.");
            Catalog.SaveProductCombination(cargo.Id, basket.Id, textBoxes["name"].Text, true);
            CatalogProduct product = Catalog.Products().FirstOrDefault(item => item.CargoId == cargo.Id && item.BasketId == basket.Id);
            if (product == null) throw new InvalidOperationException("محصول ذخیره شد اما در فهرست فعال بازخوانی نشد.");
            Result = new QuickAddResult { Id = product.BasketId, Name = product.Name, Item = product };
        }

        private void SavePaymentMethod()
        {
            string name = Required("name", "نام روش پرداخت الزامی است.");
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "INSERT INTO PaymentMethodCatalog(Name,IsActive,SortOrder) VALUES(@name,1,COALESCE((SELECT MAX(SortOrder)+1 FROM PaymentMethodCatalog),0))";
                command.Parameters.AddWithValue("@name", name);
                command.ExecuteNonQuery();
            }
            PaymentMethods.Reload();
            Result = new QuickAddResult { Name = name, Item = name };
        }

        private void SaveBank()
        {
            string name = Required("name", "نام بانک الزامی است.");
            using (var connection = Database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "INSERT INTO Banks(Name,AccountTitle,AccountNumber,IsActive,SortOrder) VALUES(@name,@title,@number,1,COALESCE((SELECT MAX(SortOrder)+1 FROM Banks),0))";
                command.Parameters.AddWithValue("@name", name);
                command.Parameters.AddWithValue("@title", textBoxes["accountTitle"].Text.Trim());
                command.Parameters.AddWithValue("@number", textBoxes["accountNumber"].Text.Trim());
                command.ExecuteNonQuery();
            }
            BankMethods.Reload();
            Result = new QuickAddResult { Name = name, Item = name };
        }

        private decimal Number(string key)
        {
            if (!LocalizedNumberParser.TryParseDecimal(textBoxes[key].Text, out decimal value) || value < 0m)
                throw new ArgumentException("عدد نامنفی با رقم فارسی یا لاتین وارد کنید.");
            return value;
        }

        private string Required(string key, string message)
        {
            string value = (textBoxes[key].Text ?? "").Trim();
            if (value.Length == 0) throw new ArgumentException(message);
            return value;
        }

        private static string TitleFor(QuickAddEntity entity)
        {
            switch (entity)
            {
                case QuickAddEntity.Account: return "افزودن سریع طرف حساب";
                case QuickAddEntity.Cargo: return "افزودن سریع نوع مرکبات";
                case QuickAddEntity.Basket: return "افزودن سریع سبد";
                case QuickAddEntity.Product: return "افزودن سریع محصول";
                case QuickAddEntity.PaymentMethod: return "افزودن سریع روش پرداخت";
                case QuickAddEntity.Bank: return "افزودن سریع بانک";
                default: return "افزودن سریع";
            }
        }

        private static Brush Brush(string color) => (Brush)new BrushConverter().ConvertFromString(color);
    }
}
