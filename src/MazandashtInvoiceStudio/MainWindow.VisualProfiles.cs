using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Services;
namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private VisualHardware visualHardware;
        private VisualHardware Hardware => visualHardware ?? (visualHardware=VisualHardware.Capture());
        private int appliedVisualLevel=-1;
        private static Brush FrozenBrush(Brush brush){brush.Freeze();return brush;}
        private static SolidColorBrush Solid(string hex)=>(SolidColorBrush)FrozenBrush(new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)));
        private static readonly Brush[] VisualIconBrushes={
            Solid("#263E49"),
            FrozenBrush(new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#3C6170"),(Color)ColorConverter.ConvertFromString("#223F4C"),45)),
            FrozenBrush(new LinearGradientBrush(new GradientStopCollection {new GradientStop((Color)ColorConverter.ConvertFromString("#7DA4B2"),0),new GradientStop((Color)ColorConverter.ConvertFromString("#365E70"),0.42),new GradientStop((Color)ColorConverter.ConvertFromString("#1D3541"),1)},45))
        };
        private static readonly Brush[] VisualFlyoutBrushes={
            Solid("#233E49"),Solid("#254651"),
            FrozenBrush(new LinearGradientBrush((Color)ColorConverter.ConvertFromString("#406D7A"),(Color)ColorConverter.ConvertFromString("#193D4B"),90))
        };
        private void ApplyVisualProfile()
        {
            int level=AnimationLevel;
            if(appliedVisualLevel==level)return;
            CloseNavigation();StopInlineAnimation();
            appliedVisualLevel=level;
            Application.Current.Resources["VisualIconBackground"]=VisualIconBrushes[level];
            QuickPanel.Effect=level==2 && Hardware.RenderTier>0?new DropShadowEffect {BlurRadius=12,ShadowDepth=2,Opacity=0.22}:null;
            RenderOptions.SetBitmapScalingMode(WorkspaceRoot,level==2?BitmapScalingMode.HighQuality:BitmapScalingMode.LowQuality);
        }
        private static void StartVisualAnimation(IAnimatable target,DependencyProperty property,double from,double to,int level)
        {
            var animation=new DoubleAnimation(from,to,AnimationDuration(level)) {EasingFunction=new CubicEase {EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop};
            Timeline.SetDesiredFrameRate(animation,VisualProfilePolicy.FramesPerSecond(level));
            target.BeginAnimation(property,animation);
        }
        private void StopInlineAnimation()
        {
            InlinePanel.BeginAnimation(UIElement.OpacityProperty,null);
            if(InlinePanel.RenderTransform is TranslateTransform motion)motion.BeginAnimation(TranslateTransform.YProperty,null);
            InlinePanel.RenderTransform=Transform.Identity;InlinePanel.Opacity=1;
        }
        private FrameworkElement VisualProfileEditor(out ComboBox selection)
        {
            visualHardware=VisualHardware.Capture();
            var panel=new StackPanel();
            selection=Choice(new[]{"ساده · بدون حرکت و سایه؛ مناسب سیستم ضعیف","متعادل · حرکت کوتاه، حداکثر ۳۰ فریم","پیشرفته · شیشه‌ای، حرکت کامل، حداکثر ۶۰ فریم"},AnimationLevel);
            selection.Tag="AnimationLevel";selection.Name="VisualProfileChoice";
            panel.Children.Add(Label("کیفیت ظاهر، آیکون‌ها و انیمیشن"));panel.Children.Add(selection);
            panel.Children.Add(Label("ساده: رنگ تخت و بدون جلوهٔ متحرک. متعادل: گرادیان ملایم و حرکت کوتاه. پیشرفته: آیکون شیشه‌ای، جابه‌جایی عنوان و سایه در صورت پشتیبانی گرافیک."));
            var info=Label(Hardware.Description);info.Name="VisualHardwareSummary";panel.Children.Add(info);
            var row=new WrapPanel();var check=new Button {Content="بررسی دوباره رم",Name="RefreshVisualHardware"};var recommend=new Button {Content="انتخاب حالت پیشنهادی",Name="RecommendVisualProfile"};row.Children.Add(check);row.Children.Add(recommend);panel.Children.Add(row);
            var choice=selection;
            check.Click+=(sender,args)=>{visualHardware=VisualHardware.Capture();info.Text=Hardware.Description;};
            recommend.Click+=(sender,args)=>{visualHardware=VisualHardware.Capture();choice.SelectedIndex=Hardware.Recommended;info.Text=Hardware.Description+"؛ برای اعمال، ذخیره را بزنید.";};
            panel.Children.Add(Label("پیشنهاد از رم آزاد و توان گرافیکی همین لحظه به دست می‌آید؛ انتخاب ذخیره‌شده خودکار تغییر نمی‌کند. مصرف اصلی رم به حجم اطلاعات بازشده هم وابسته است. اطلاعات منابع هنگام بازکردن تنظیمات یا درخواست شما به‌روز می‌شود؛ پایش پیوسته در پس‌زمینه نداریم."));
            return panel;
        }
    }
}
