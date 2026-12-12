using System;
using System.Data;
using System.Data.SQLite;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Models;
using MazandashtInvoiceStudio.Services;

namespace MazandashtInvoiceStudio
{
    public partial class WeighbridgeWindow : Window
    {
        private DataTable allRows;
        private string editingUid;
        private bool loading;

        public WeighbridgeWindow()
        {
            InitializeComponent();
            DateBox.Text=PersianText.Digits(JalaliDate.Format(DateTime.Today));
            TimeBox.Text=DateTime.Now.ToString("HH:mm",CultureInfo.InvariantCulture);
            OperationCombo.SelectedIndex=0;
            LoadLookups();
            Reload();
        }

        private void LoadLookups()
        {
            var parties=new DataTable();
            using(var c=Database.Open())using(var q=c.CreateCommand())
            {
                q.CommandText="SELECT Id,Code,Name,PartyRole FROM Customers ORDER BY Name";
                using(var r=q.ExecuteReader())parties.Load(r);
            }
            PartyCombo.ItemsSource=parties.DefaultView;
            PartyCombo.DisplayMemberPath="Name";PartyCombo.SelectedValuePath="Id";
            ProductCombo.ItemsSource=Catalog.Products();
            ProductCombo.DisplayMemberPath="Name";
        }

        private void Reload()
        {
            try
            {
                allRows=WeighbridgeService.LoadAll();
                ApplySearch();
                StatusText.Text="دفتر باسکول به‌روزرسانی شد. محاسبه‌نشده‌ها و موارد در انتظار بررسی در ابتدای دفتر هستند.";
            }
            catch(Exception ex){UiNotice.Show("بارگذاری دفتر باسکول ناموفق بود: "+ex.Message);}
        }

        private void ApplySearch()
        {
            if(allRows==null)return;
            string term=(SearchBox.Text??"").Trim();
            DataTable view=allRows.Clone();
            foreach(DataRow row in allRows.Rows)
            {
                if(term.Length==0||new[]{"PartyNameSnapshot","PlateNumber","ProductNameSnapshot","GroupName","SubgroupName","Notes"}
                    .Any(column=>Convert.ToString(row[column]).IndexOf(term,StringComparison.CurrentCultureIgnoreCase)>=0))
                    view.ImportRow(row);
            }
            EntriesGrid.ItemsSource=view.DefaultView;
            CountText.Text=view.Rows.Count.ToString(CultureInfo.InvariantCulture)+" ردیف";
        }

        private bool TryNumber(TextBox box,string label,out decimal value)
        {
            if(!LocalizedNumberParser.TryParseDecimal(box.Text,out value))
            {
                UiNotice.Show("مقدار "+label+" معتبر نیست.");box.Focus();box.SelectAll();return false;
            }
            return true;
        }

        private bool TryBuildDraft(out WeighbridgeEntryDraft draft)
        {
            draft=null;
            if(!JalaliDate.TryParse(DateBox.Text,DateTime.Today,out DateTime date))
            {UiNotice.Show("تاریخ شمسی معتبر نیست.");DateBox.Focus();DateBox.SelectAll();return false;}
            if(!TimeSpan.TryParse(TimeBox.Text,CultureInfo.InvariantCulture,out TimeSpan time)||time<TimeSpan.Zero||time>=TimeSpan.FromDays(1))
            {UiNotice.Show("ساعت باید به شکل ساعت:دقیقه وارد شود.");TimeBox.Focus();TimeBox.SelectAll();return false;}
            if(!(PartyCombo.SelectedItem is DataRowView party))
            {UiNotice.Show("طرف حساب را انتخاب کنید.");PartyCombo.Focus();return false;}
            if(!(ProductCombo.SelectedItem is CatalogProduct product))
            {UiNotice.Show("محصول را انتخاب کنید.");ProductCombo.Focus();return false;}
            if(!TryNumber(BasketCountBox,"تعداد سبد",out decimal baskets)||baskets<0||baskets!=Decimal.Truncate(baskets)||baskets>int.MaxValue)
            {UiNotice.Show("تعداد سبد باید عدد صحیح نامنفی باشد.");BasketCountBox.Focus();return false;}
            if(!TryNumber(GrossWeightBox,"وزن باسکول",out decimal gross))return false;
            if(!TryNumber(TareBox,"وزن هر سبد",out decimal tare))return false;
            string operation=Convert.ToString(((ComboBoxItem)OperationCombo.SelectedItem).Tag);
            draft=new WeighbridgeEntryDraft
            {
                At=date.Date+time,
                OperationType=operation,
                Direction=operation=="purchase"?"in":"out",
                PlateNumber=PlateBox.Text.Trim(),
                PartyId=Convert.ToInt64(party["Id"],CultureInfo.InvariantCulture),
                PartyName=Convert.ToString(party["Name"]),
                CargoId=product.CargoId,
                BasketId=product.BasketId,
                ProductName=product.Name,
                GroupName=GroupBox.Text.Trim(),
                SubgroupName=SubgroupBox.Text.Trim(),
                BasketCount=Convert.ToInt32(baskets,CultureInfo.InvariantCulture),
                GrossWeightKg=gross,
                TarePerBasketKg=tare,
                AmountRial=0m,
                Notes=NotesBox.Text.Trim()
            };
            return true;
        }

        private void Save_Click(object sender,RoutedEventArgs e)
        {
            if(!TryBuildDraft(out WeighbridgeEntryDraft draft))return;
            try
            {
                if(string.IsNullOrEmpty(editingUid))
                {
                    WeighbridgeService.Create(draft);
                    StatusText.Text="ردیف باسکول ثبت شد.";
                }
                else
                {
                    string reason=Prompt("دلیل اصلاح باسکول","اصلاح اطلاعات ثبت‌شده");
                    if(string.IsNullOrWhiteSpace(reason))return;
                    WeighbridgeService.Update(editingUid,draft,reason);
                    StatusText.Text="ردیف باسکول اصلاح شد و سابقه تغییر ثبت گردید.";
                }
                ClearForm();Reload();
            }
            catch(Exception ex){UiNotice.Show("ثبت یا اصلاح باسکول انجام نشد: "+ex.Message);}
        }

        private void ProductCombo_SelectionChanged(object sender,SelectionChangedEventArgs e)
        {
            if(loading||!(ProductCombo.SelectedItem is CatalogProduct product))return;
            TareBox.Text=product.TareKg.ToString(CultureInfo.InvariantCulture);
        }

        private void OperationCombo_SelectionChanged(object sender,SelectionChangedEventArgs e)
        {
            if(StatusText!=null&&OperationCombo.SelectedItem is ComboBoxItem item)
                StatusText.Text=Convert.ToString(item.Tag)=="purchase"?"عملیات خرید: ورود بار":"عملیات فروش: خروج بار";
        }

        private void ClearForm()
        {
            loading=true;
            editingUid=null;EditStateText.Text="ردیف جدید";SaveButton.Content="✓ تأیید و ثبت";
            DateBox.Text=PersianText.Digits(JalaliDate.Format(DateTime.Today));
            TimeBox.Text=DateTime.Now.ToString("HH:mm",CultureInfo.InvariantCulture);
            OperationCombo.SelectedIndex=0;PartyCombo.SelectedIndex=-1;ProductCombo.SelectedIndex=-1;
            GroupBox.Clear();SubgroupBox.Clear();BasketCountBox.Text="0";GrossWeightBox.Clear();TareBox.Text="0";PlateBox.Clear();NotesBox.Clear();
            loading=false;
        }

        private void Clear_Click(object sender,RoutedEventArgs e)=>ClearForm();
        private void Refresh_Click(object sender,RoutedEventArgs e){LoadLookups();Reload();}

        private void EditSelected_Click(object sender,RoutedEventArgs e)
        {
            var row=EntriesGrid.SelectedItem as DataRowView;
            if(row==null){UiNotice.Show("ابتدا یک ردیف باسکول انتخاب کنید.");return;}
            if(Convert.ToString(row["Status"])=="invoiced"||Convert.ToString(row["Status"])=="voided")
            {UiNotice.Show("باسکول فاکتورشده یا باطل‌شده قابل اصلاح مستقیم نیست.");return;}
            try
            {
                loading=true;editingUid=Convert.ToString(row["Uid"]);
                DateBox.Text=PersianText.Digits(JalaliDate.Format(DateTime.ParseExact(Convert.ToString(row["EntryDate"]),"yyyy-MM-dd",CultureInfo.InvariantCulture)));
                TimeBox.Text=Convert.ToString(row["EntryTime"]).Substring(0,5);
                OperationCombo.SelectedIndex=Convert.ToString(row["OperationType"])=="purchase"?0:1;
                PartyCombo.SelectedValue=row["PartyId"];
                ProductCombo.SelectedItem=ProductCombo.Items.OfType<CatalogProduct>().FirstOrDefault(p=>p.CargoId==(row["CargoId"]==DBNull.Value?(int?)null:Convert.ToInt32(row["CargoId"],CultureInfo.InvariantCulture))&&p.BasketId==(row["BasketId"]==DBNull.Value?(int?)null:Convert.ToInt32(row["BasketId"],CultureInfo.InvariantCulture)));
                GroupBox.Text=Convert.ToString(row["GroupName"]);SubgroupBox.Text=Convert.ToString(row["SubgroupName"]);
                BasketCountBox.Text=Convert.ToString(row["BasketCount"]);GrossWeightBox.Text=Convert.ToString(row["GrossWeightExact"]);
                TareBox.Text=Convert.ToString(row["TarePerBasketExact"]);PlateBox.Text=Convert.ToString(row["PlateNumber"]);NotesBox.Text=Convert.ToString(row["Notes"]);
                EditStateText.Text="در حال اصلاح ردیف "+editingUid.Substring(0,8);SaveButton.Content="ذخیره اصلاحات";
                loading=false;
            }
            catch(Exception ex){loading=false;UiNotice.Show("بارگذاری ردیف برای اصلاح ناموفق بود: "+ex.Message);}
        }

        private void ReviewSelected_Click(object sender,RoutedEventArgs e)=>ChangeStatus("review","ارجاع برای بررسی");
        private void ApproveSelected_Click(object sender,RoutedEventArgs e)=>ChangeStatus("approved","تأیید باسکول");
        private void VoidSelected_Click(object sender,RoutedEventArgs e)
        {
            string reason=Prompt("ابطال ردیف باسکول","دلیل ابطال را وارد کنید");
            if(!string.IsNullOrWhiteSpace(reason))ChangeStatus("voided",reason);
        }

        private void ChangeStatus(string status,string reason)
        {
            var row=EntriesGrid.SelectedItem as DataRowView;
            if(row==null){UiNotice.Show("ابتدا یک ردیف انتخاب کنید.");return;}
            try{WeighbridgeService.SetStatus(Convert.ToString(row["Uid"]),status,reason);Reload();}
            catch(Exception ex){UiNotice.Show("تغییر وضعیت انجام نشد: "+ex.Message);}
        }

        private void EntriesGrid_PreviewMouseRightButtonDown(object sender,MouseButtonEventArgs e)
        {
            var row=ItemsControl.ContainerFromElement(EntriesGrid,e.OriginalSource as DependencyObject) as DataGridRow;
            if(row!=null){row.IsSelected=true;row.Focus();}
        }
        private void EntriesGrid_MouseDoubleClick(object sender,MouseButtonEventArgs e)=>EditSelected_Click(sender,e);
        private void SearchBox_TextChanged(object sender,TextChangedEventArgs e)=>ApplySearch();

        private string Prompt(string title,string hint)
        {
            var dialog=new Window{Title=title,Owner=this,Width=480,Height=210,WindowStartupLocation=WindowStartupLocation.CenterOwner,
                ResizeMode=ResizeMode.NoResize,FlowDirection=FlowDirection.RightToLeft,FontFamily=new FontFamily("Vazirmatn")};
            var panel=new StackPanel{Margin=new Thickness(16)};
            panel.Children.Add(new TextBlock{Text=hint,Margin=new Thickness(0,0,0,8)});
            var input=new TextBox{Height=36,Text=hint};panel.Children.Add(input);
            var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,14,0,0)};
            var ok=new Button{Content="تأیید",Width=90,Padding=new Thickness(10,6,10,6),IsDefault=true};
            var cancel=new Button{Content="انصراف",Width=90,Padding=new Thickness(10,6,10,6),Margin=new Thickness(8,0,0,0),IsCancel=true};
            ok.Click+=(s,e)=>dialog.DialogResult=true;buttons.Children.Add(ok);buttons.Children.Add(cancel);panel.Children.Add(buttons);dialog.Content=panel;
            return dialog.ShowDialog()==true?input.Text.Trim():null;
        }

        private void GoodsTransfer_Click(object sender,RoutedEventArgs e)
        {
            var dialog=new Window{Title="انتقال کالا از مبدأ به مقصد",Owner=this,Width=560,Height=620,WindowStartupLocation=WindowStartupLocation.CenterOwner,
                FlowDirection=FlowDirection.RightToLeft,Background=Brushes.White,FontFamily=new FontFamily("Vazirmatn")};
            var panel=new StackPanel{Margin=new Thickness(18)};
            ComboBox from=PartyPicker(),to=PartyPicker(),product=ProductPicker();
            TextBox count=Field("تعداد سبد","0"),gross=Field("وزن باسکول (کیلوگرم)",""),tare=Field("وزن هر سبد (کیلوگرم)","0.5");
            TextBox plate=Field("شماره پلاک",""),notes=Field("توضیحات","");
            AddField(panel,"مبدأ",from);AddField(panel,"مقصد",to);AddField(panel,"محصول",product);
            AddField(panel,"تعداد سبد",count);AddField(panel,"وزن باسکول",gross);AddField(panel,"وزن هر سبد",tare);
            AddField(panel,"شماره پلاک",plate);AddField(panel,"توضیحات",notes);
            var save=new Button{Content="تأیید و ثبت انتقال دوطرفه",Height=42,Margin=new Thickness(0,14,0,0),Background=new SolidColorBrush(Color.FromRgb(22,131,74)),Foreground=Brushes.White,FontWeight=FontWeights.Bold};
            save.Click+=(s,args)=>
            {
                try
                {
                    if(!(from.SelectedItem is DataRowView f)||!(to.SelectedItem is DataRowView t)||!(product.SelectedItem is CatalogProduct p))throw new InvalidOperationException("مبدأ، مقصد و محصول را انتخاب کنید.");
                    if(!LocalizedNumberParser.TryParseDecimal(count.Text,out decimal baskets)||baskets<0||baskets!=Decimal.Truncate(baskets)||baskets>int.MaxValue)throw new InvalidOperationException("تعداد سبد معتبر نیست.");
                    if(!LocalizedNumberParser.TryParseDecimal(gross.Text,out decimal kg)||!LocalizedNumberParser.TryParseDecimal(tare.Text,out decimal tareKg))throw new InvalidOperationException("وزن معتبر نیست.");
                    var result=WeighbridgeService.CreateGoodsTransfer(Convert.ToInt64(f["Id"]),Convert.ToInt64(t["Id"]),DateTime.Now,plate.Text,p.CargoId,p.BasketId,p.Name,"","",
                        Convert.ToInt32(baskets),kg,tareKg,notes.Text);
                    UiNotice.Show("انتقال به‌صورت دوطرفه ثبت شد.\nشناسه انتقال: "+result.TransferUid+"\nخروج مبدأ و ورود مقصد ایجاد شدند.");
                    dialog.DialogResult=true;
                }
                catch(Exception ex){UiNotice.Show("ثبت انتقال انجام نشد: "+ex.Message);}
            };
            panel.Children.Add(save);dialog.Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            if(dialog.ShowDialog()==true)Reload();
        }

        private ComboBox PartyPicker()
        {
            var table=new DataTable();using(var c=Database.Open())using(var q=c.CreateCommand()){q.CommandText="SELECT Id,Name FROM Customers ORDER BY Name";using(var r=q.ExecuteReader())table.Load(r);}
            return new ComboBox{ItemsSource=table.DefaultView,DisplayMemberPath="Name",SelectedValuePath="Id",Height=34,Margin=new Thickness(0,0,0,8)};
        }
        private ComboBox ProductPicker()=>new ComboBox{ItemsSource=Catalog.Products(),DisplayMemberPath="Name",Height=34,Margin=new Thickness(0,0,0,8)};
        private static TextBox Field(string label,string value)=>new TextBox{Text=value,Height=34,Margin=new Thickness(0,0,0,8)};
        private static void AddField(Panel panel,string label,Control control){panel.Children.Add(new TextBlock{Text=label,Margin=new Thickness(0,0,0,4)});panel.Children.Add(control);}
    }
}