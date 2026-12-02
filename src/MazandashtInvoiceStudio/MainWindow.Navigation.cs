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
        private void NavigationWindow_Deactivated(object sender, EventArgs e) => CloseNavigation();
        private Popup navigationFlyout;
        private Button navigationOwner;
        private Button navigationAction;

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
            if (navigationFlyout != null) navigationFlyout.IsOpen = false;
            navigationOwner = null;
            navigationAction = null;
        }
        private void OpenNavigation(Button owner)
        {
            if (owner == null || !owner.IsEnabled || navigationOwner == owner) return;
            CloseNavigation();
            navigationOwner = owner;
            var original = (owner.Content as Border)?.Child as Image;
            var icon = new Image { Source = original?.Source, Width = 20, Height = 20 };
            var plate = new Border { Style = (Style)FindResource("NavigationIconPlate"), Child = icon, Margin = new Thickness(4) };
            DockPanel.SetDock(plate, Dock.Right);
            var label = new TextBlock { FlowDirection = FlowDirection.RightToLeft, Text = Convert.ToString(owner.ToolTip), Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 7, 0), TextTrimming = TextTrimming.CharacterEllipsis, Opacity = 0 };
            var content = new DockPanel { FlowDirection = FlowDirection.LeftToRight, LastChildFill = true };
            content.Children.Add(plate); content.Children.Add(label);
            navigationAction = new Button { Style = (Style)FindResource("NavigationExpandedButton"), Content = content, Width = 216, Height = 48, Padding = new Thickness(0), Margin = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = new SolidColorBrush(Color.FromRgb(37, 70, 81)), BorderBrush = new SolidColorBrush(Color.FromRgb(88, 196, 165)), BorderThickness = new Thickness(1), Cursor = Cursors.Hand, Focusable = false };
            AutomationProperties.SetName(navigationAction, AutomationProperties.GetName(owner));
            var action = navigationAction;
            action.MouseLeave += (s, e) => QueueNavigationClose();
            action.Click += (s, e) => { CloseNavigation(); owner.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, owner)); };
            var host = new Grid { Width = 216, Height = 48, FlowDirection = FlowDirection.LeftToRight };
            action.HorizontalAlignment = HorizontalAlignment.Right;
            host.Children.Add(action);
            navigationFlyout = new Popup { PlacementTarget = owner, Placement = PlacementMode.Custom, AllowsTransparency = true, StaysOpen = true, Child = host, FlowDirection = FlowDirection.LeftToRight, CustomPopupPlacementCallback = (popupSize, targetSize, offset) => new[] { new CustomPopupPlacement(new Point(targetSize.Width - popupSize.Width, 0), PopupPrimaryAxis.Horizontal) } };
            navigationFlyout.IsOpen = true;
            int level = AnimationLevel;
            var iconSlide = new TranslateTransform(-3,0); plate.RenderTransform = iconSlide;
            if (level == 0) label.Opacity = 1;
            else
            {
                var duration = AnimationDuration(level);
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                iconSlide.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(0,-3,duration){EasingFunction=ease});
                action.BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation(48, 216, duration) { EasingFunction = ease });
                label.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, duration));
                var slide = new TranslateTransform(8, 0); label.RenderTransform = slide;
                slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(8, 0, duration) { EasingFunction = ease });
            }
        }
    }
}
