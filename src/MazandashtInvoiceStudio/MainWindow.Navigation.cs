using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        private void NavigationInvoked(object sender, RoutedEventArgs e) => CloseNavigation();
        private void NavigationWindow_Deactivated(object sender, EventArgs e)
        {
            CloseNavigation();
            if (InvoiceToolsPopup?.IsOpen == true) CloseInvoiceTools_Click(this, new RoutedEventArgs());
        }
        private Popup navigationFlyout;
        private Button navigationOwner;
        private Button navigationAction;
        private TextBlock navigationLabel;
        private TranslateTransform navigationIconMotion,navigationLabelMotion;

        private void NavigationFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (e.NewFocus == sender) OpenNavigation(sender as Button);
            else QueueNavigationClose();
        }
        private void QueueNavigationClose()
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                if (navigationOwner == null || navigationOwner.IsMouseOver || navigationOwner.IsKeyboardFocused || navigationAction?.IsMouseOver == true) return;
                CloseNavigation();
            }));
        }
        private void CloseNavigation()
        {
            navigationAction?.BeginAnimation(FrameworkElement.WidthProperty,null);
            navigationLabel?.BeginAnimation(UIElement.OpacityProperty,null);
            navigationIconMotion?.BeginAnimation(TranslateTransform.XProperty,null);
            navigationLabelMotion?.BeginAnimation(TranslateTransform.XProperty,null);
            if (navigationFlyout != null){navigationFlyout.IsOpen=false;navigationFlyout.Child=null;}
            navigationLabel=null;navigationIconMotion=null;navigationLabelMotion=null;
            navigationOwner = null;
            navigationAction = null;
        }
        private void OpenNavigation(Button owner)
        {
            ApplyVisualProfile();
            if (owner == null || !owner.IsEnabled || navigationOwner == owner) return;
            CloseNavigation();
            navigationOwner = owner;
            var originalPlate = owner.Content as Border;
            var original = originalPlate?.Child as Image;
            var icon = new Image { Source = original?.Source, Width = 20, Height = 20 };
            var plate = new Border
            {
                Style = (Style)FindResource("NavigationIconPlate"),
                Background = originalPlate?.Background ?? (Brush)FindResource("VisualIconBackground"),
                Child = icon,
                Margin = new Thickness(4)
            };
            DockPanel.SetDock(plate, Dock.Right);
            var label = new TextBlock { FlowDirection = FlowDirection.RightToLeft, Text = Convert.ToString(owner.ToolTip), Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 7, 0), TextTrimming = TextTrimming.CharacterEllipsis, Opacity = 1 };
            navigationLabel=label;
            var content = new DockPanel { FlowDirection = FlowDirection.LeftToRight, LastChildFill = true };
            content.Children.Add(plate); content.Children.Add(label);
            navigationAction = new Button { Style = (Style)FindResource("NavigationExpandedButton"), Content = content, Width = 216, Height = 48, Padding = new Thickness(0), Margin = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = VisualFlyoutBrushes[AnimationLevel], BorderBrush = new SolidColorBrush(Color.FromRgb(88, 196, 165)), BorderThickness = new Thickness(1), Cursor = Cursors.Hand, Focusable = false };
            AutomationProperties.SetName(navigationAction, AutomationProperties.GetName(owner));
            var action = navigationAction;
            bool expandLeft = Grid.GetColumn(NavigationRail) == 0;
            action.HorizontalAlignment = expandLeft ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            action.MouseLeave += (s, e) => QueueNavigationClose();
            action.Click += (s, e) => { CloseNavigation(); owner.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, owner)); };
            var host = new Grid { Width = 216, Height = 48, FlowDirection = FlowDirection.LeftToRight };
            host.Children.Add(action);
            navigationFlyout = new Popup
            {
                PlacementTarget = owner,
                Placement = PlacementMode.Custom,
                AllowsTransparency = true,
                StaysOpen = true,
                Child = host,
                FlowDirection = FlowDirection.LeftToRight,
                CustomPopupPlacementCallback = (popupSize, targetSize, offset) => new[]
                {
                    new CustomPopupPlacement(new Point(expandLeft ? -popupSize.Width : 0, 0), PopupPrimaryAxis.Horizontal)
                }
            };
            navigationFlyout.IsOpen = true;
            int level = AnimationLevel;
            if (level > 0)
            {
                StartVisualAnimation(action,FrameworkElement.WidthProperty,48,216,level);
                StartVisualAnimation(label,UIElement.OpacityProperty,0,1,level);
                if(level==2)
                {
                    navigationIconMotion=new TranslateTransform(-3,0);plate.RenderTransform=navigationIconMotion;
                    navigationLabelMotion=new TranslateTransform(0,0);label.RenderTransform=navigationLabelMotion;
                    StartVisualAnimation(navigationIconMotion,TranslateTransform.XProperty,0,-3,level);
                    StartVisualAnimation(navigationLabelMotion,TranslateTransform.XProperty,8,0,level);
                }
            }
        }
    }
}
