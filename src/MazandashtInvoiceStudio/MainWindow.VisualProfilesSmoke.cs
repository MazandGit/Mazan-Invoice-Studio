using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MazandashtInvoiceStudio.Core;
using MazandashtInvoiceStudio.Services;
namespace MazandashtInvoiceStudio
{
    public partial class MainWindow
    {
        internal void RunVisualProfilesSmoke()
        {
            string previous=Database.GetSetting("AnimationLevel","1");
            var records=new List<string>();
            try
            {
                for(int level=0;level<3;level++)
                {
                    App.SetSmokeProgress("visual profiles: level "+level+" setup; dispatcher shutdown="+Dispatcher.HasShutdownStarted);
                    Database.SetSetting("AnimationLevel",level.ToString());ApplyVisualProfile();Pump();
                    var background=Application.Current.Resources["VisualIconBackground"] as Brush;
                    if(background==null||!background.IsFrozen||(level==0)!=(background is SolidColorBrush))throw new InvalidOperationException("Visual profile did not select a shared frozen icon surface.");
                    if((QuickPanel.Effect!=null)!=(level==2&&Hardware.RenderTier>0))throw new InvalidOperationException("Shadow effect survived in an inexpensive profile.");
                    long baseline;using(var process=Process.GetCurrentProcess())baseline=process.WorkingSet64;
                    long peak=baseline;var clock=Stopwatch.StartNew();
                    for(int i=0;i<15;i++)
                    {
                        App.SetSmokeProgress("visual profiles: level "+level+", interaction "+i+" opening flyout");
                        TransferNavButton.Focus();OpenNavigation(TransferNavButton);Pump();
                        var action=navigationAction;
                        if(action==null||action.HasAnimatedProperties!=(level>0)||(navigationIconMotion!=null)!=(level==2))throw new InvalidOperationException("Navigation animation budget disagrees with profile.");
                        if(i==0)
                        {
                            // Finish the bounded interaction before capturing its stable appearance.
                            var deadline=DateTime.UtcNow.AddMilliseconds(300);while(DateTime.UtcNow<deadline){Pump();System.Threading.Thread.Sleep(10);}Pump();
                            var bitmap=new RenderTargetBitmap(216,48,96,96,PixelFormats.Pbgra32);bitmap.Render(action);
                            using(var output=File.Create(Path.Combine(Database.DataDirectory,"v120-profile-"+level+".png"))){var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));encoder.Save(output);}
                        }
                        App.SetSmokeProgress("visual profiles: level "+level+", interaction "+i+" before CloseNavigation");
                        CloseNavigation();
                        App.SetSmokeProgress("visual profiles: level "+level+", interaction "+i+" after CloseNavigation");
                        Pump();
                        App.SetSmokeProgress("visual profiles: level "+level+", interaction "+i+" after close pump; checking animation clocks");
                        bool retainedAnimation=action.HasAnimatedProperties;
                        App.SetSmokeProgress("visual profiles: level "+level+", interaction "+i+" animation-clock check complete; checking popup child");
                        bool retainedVisual=navigationFlyout.Child!=null;
                        App.SetSmokeProgress("visual profiles: level "+level+", interaction "+i+" popup-child check complete");
                        if(retainedAnimation||retainedVisual)throw new InvalidOperationException("Closed navigation retained animation clocks or visual trees.");
                        App.SetSmokeProgress("visual profiles: level "+level+", interaction "+i+" sampling working set");
                        long currentWorkingSet;using(var process=Process.GetCurrentProcess())currentWorkingSet=process.WorkingSet64;
                        peak=Math.Max(peak,currentWorkingSet);
                        App.SetSmokeProgress("visual profiles: level "+level+", interaction "+i+" complete");
                    }
                    App.SetSmokeProgress("visual profiles: level "+level+" interactions complete; starting inline-panel animation");
                    AnimateInlinePanel();
                    App.SetSmokeProgress("visual profiles: level "+level+" inline-panel animation call returned; checking budget");
                    bool panelAnimated=InlinePanel.HasAnimatedProperties;
                    App.SetSmokeProgress("visual profiles: level "+level+" inline-panel animation check returned ("+panelAnimated+"); closing panel");
                    if(panelAnimated!=(level>0))throw new InvalidOperationException("Panel did not follow profile animation budget.");
                    InlineClose_Click(this,new RoutedEventArgs());
                    App.SetSmokeProgress("visual profiles: level "+level+" inline-panel close returned; checking clock release");
                    if(InlinePanel.HasAnimatedProperties)throw new InvalidOperationException("Panel animation did not release its clock.");
                    clock.Stop();records.Add("{\"level\":"+level+",\"fps_limit\":"+VisualProfilePolicy.FramesPerSecond(level)+",\"baseline_working_set_bytes\":"+baseline+",\"peak_working_set_bytes\":"+peak+",\"interaction_ms\":"+clock.ElapsedMilliseconds+",\"closed_popup_released\":true}");
                }
                Appearance_Click(this,new RoutedEventArgs());Pump();var panel=InlineContent.Content as StackPanel;
                var choice=panel.Children.OfType<ComboBox>().Single(c=>Equals(c.Tag,"AnimationLevel"));
                if(choice.Items.Count!=3||!panel.Children.OfType<TextBlock>().Any(t=>t.Name=="VisualHardwareSummary"))throw new InvalidOperationException("Visual profile settings omit choices or hardware evidence.");
                panel.Children.OfType<WrapPanel>().SelectMany(r=>r.Children.OfType<Button>()).Single(b=>b.Name=="RecommendVisualProfile").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(choice.SelectedIndex!=Hardware.Recommended)throw new InvalidOperationException("Hardware recommendation did not select the suggested profile.");
                choice.SelectedIndex=0;panel.Children.OfType<Button>().Last().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(AnimationLevel!=0||appliedVisualLevel!=0)throw new InvalidOperationException("Simple profile was not saved and applied immediately.");
                SaveWorkspaceImage("v120-appearance-settings.png");InlineClose_Click(this,new RoutedEventArgs());
                var reopened=new MainWindow();if(reopened.AnimationLevel!=0||reopened.appliedVisualLevel!=0)throw new InvalidOperationException("Saved visual profile was not restored by a new workspace.");reopened.Close();
                File.WriteAllText(Path.Combine(Database.DataDirectory,"visual-profiles-evidence.json"),"{\"render_tier\":"+Hardware.RenderTier+",\"total_memory_bytes\":"+Hardware.TotalMemory+",\"available_memory_bytes\":"+Hardware.AvailableMemory+",\"samples\":["+string.Join(",",records)+"]}");
            }
            finally{Database.SetSetting("AnimationLevel",previous);ApplyVisualProfile();CloseNavigation();}
        }
    }
}
