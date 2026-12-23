using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Controls.Primitives;
namespace TrayLeaf { internal static class WindowSizing {
 internal static void ApplyDefault(Window w,Rect area){w.MinWidth=Math.Min(1040,Math.Max(640,area.Width-32));w.MinHeight=Math.Min(680,Math.Max(440,area.Height-32));w.Width=Math.Min(1240,Math.Max(w.MinWidth,area.Width-32));w.Height=Math.Min(820,Math.Max(w.MinHeight,area.Height-32));}

 // The window dimensions are already in DIPs. Adapt spacing, not the user's text scale.
 internal static void ConfigureLayout(Window w){
  var nav=(StackPanel)((Button)w.FindName("NavCurrent")).Parent;
  var side=(UniformGrid)w.FindName("SettingsSide");
  var heading=(StackPanel)w.FindName("SharedPageHeading");
  var brand=(StackPanel)w.FindName("BrandPanel");
  var icon=(Image)w.FindName("BrandIcon");
  var toolbar=(Grid)w.FindName("SearchToolbar");
  ArrangeSearch(toolbar,(FrameworkElement)w.FindName("SearchField"),(Viewbox)w.FindName("CommandFit"),w);
  ArrangeProfile(w,"Close","ClearActions");ArrangeProfile(w,"Restore","RestoreRefreshActions");
  var palette=(Grid)w.FindName("PaletteBar");
  var language=(ComboBox)w.FindName("LanguageInput");
  var fontBar=(Grid)w.FindName("FontChoiceBar");
  Action arrangePreferences=delegate{
   bool narrow=palette.ActualWidth<26*w.FontSize;
   Grid.SetColumnSpan(language,narrow?2:1);
   Grid.SetColumnSpan(palette.Children[0],narrow?2:1);
   ((StackPanel)palette.Children[0]).Margin=narrow?new Thickness(0,0,0,8):new Thickness(0,0,16,0);
   Place((FrameworkElement)palette.Children[1],narrow);
   fontBar.ColumnDefinitions[2].Width=narrow?new GridLength(0):new GridLength(1,GridUnitType.Star);
  };
  palette.SizeChanged+=delegate{arrangePreferences();};
  int last=-1;
  Action apply=delegate{
   double height=w.ActualHeight>0?w.ActualHeight:w.Height;
   double width=w.ActualWidth>0?w.ActualWidth:w.Width;
   double extra=Math.Max(0,w.FontFamily.LineSpacing*w.FontSize-18);
   bool compact=height<660+extra*10||width<1000;
   bool shortView=height<560+extra*9||width<820;
   bool slim=height<658+extra*15;
   bool stacked=width<850+extra*17;
   int mode=(compact?1:0)|(shortView?2:0)|(slim?4:0)|(stacked?8:0);
   if(mode==last)return;last=mode;
   brand.Margin=slim?new Thickness(16,10,16,10):new Thickness(24,34,20,34);
   brand.Orientation=slim?Orientation.Horizontal:Orientation.Vertical;
   icon.Width=icon.Height=slim?32:44;
   ((TextBlock)w.FindName("BrandTitle")).Visibility=slim?Visibility.Collapsed:Visibility.Visible;
   var caption=(TextBlock)w.FindName("BrandCaption");caption.VerticalAlignment=VerticalAlignment.Center;
   caption.Margin=new Thickness(slim?10:0,0,0,0);caption.SetResourceReference(TextBlock.FontSizeProperty,slim?"FontSize17":"FontSize10");
   ((StackPanel)w.FindName("IdentityPanel")).Margin=slim?new Thickness(12,6,12,6):new Thickness(22,18,22,18);
   ((Border)w.FindName("NavSeparator")).Margin=slim?new Thickness(16,6,16,6):new Thickness(24,18,24,18);
   w.Resources["TableHeaderPadding"]=compact?new Thickness(12,5,12,5):new Thickness(12,13,12,13);
   side.Columns=stacked?2:1;
   side.Margin=stacked?new Thickness(0,0,0,6):new Thickness(0,0,18,0);
   Grid.SetColumnSpan(side,stacked?2:1);Grid.SetRowSpan(side,stacked?1:2);
   var settings=(ScrollViewer)w.FindName("SettingsPanel");
   Grid.SetColumn(settings,stacked?0:1);Grid.SetColumnSpan(settings,stacked?2:1);
   foreach(var panel in new Panel[]{nav,side})foreach(UIElement child in panel.Children){
    var b=child as Button;if(b==null)continue;
    b.Padding=slim||panel==side&&stacked?new Thickness(7,4,7,4):new Thickness(14,12,14,12);
    if(panel==nav)b.Margin=slim?new Thickness(8,2,8,2):new Thickness(12,3,12,3);
   }
   // Keep the selected navigation label visible on shallow work areas without squeezing the table.
   if(shortView)heading.Visibility=Visibility.Collapsed;else heading.ClearValue(UIElement.VisibilityProperty);
   heading.Margin=compact?new Thickness(0,2,0,8):new Thickness(0,20,0,24);
   ((Grid)w.FindName("MainBody")).Margin=compact?new Thickness(12,0,12,8):new Thickness(28,0,28,18);
   ((TextBlock)w.FindName("HeadingCaption")).Visibility=shortView?Visibility.Visible:Visibility.Collapsed;
   ((TextBlock)w.FindName("Tagline")).Visibility=shortView?Visibility.Collapsed:Visibility.Visible;
   var input=(TextBox)w.FindName("Search");
   if(compact)input.Padding=new Thickness(0);else input.ClearValue(Control.PaddingProperty);
   w.Resources["SearchInset"]=compact?new Thickness(36,4,11,4):new Thickness(36,9,11,9);
   toolbar.Margin=new Thickness(0,0,0,compact?5:14);
   foreach(string name in new[]{"CountBar","CloseOptions","RestoreProfileBar","HistoryBar"})
    ((FrameworkElement)w.FindName(name)).Margin=new Thickness(0,0,0,compact?5:name=="HistoryBar"?10:12);
   foreach(string name in new[]{"CurrentFooter","RestoreFooter"})
    ((FrameworkElement)w.FindName(name)).Margin=new Thickness(0,compact?6:16,0,0);
   foreach(string name in new[]{"RefreshButton","AddButton","PickButton","ResetSelectionButton","CurrentHistoryButton","SaveCloseProfileButton","EditCloseProfileButton","DeleteCloseProfileButton","SelectNoneButton","EditButton","ForgetButton","CloseButton","SaveRestoreProfileButton","EditRestoreProfileButton","DeleteRestoreProfileButton","ReloadHistoryButton","RefreshRestoreButton","EditRestoreButton","SelectRestoreButton","RestoreButton"}){
    var button=(Button)w.FindName(name);
    if(compact)button.Padding=new Thickness(7,3,7,3);
    else if(name=="CurrentHistoryButton"||name=="ResetSelectionButton")button.Padding=new Thickness(10,4,10,4);
    else if(name=="SelectNoneButton")button.Padding=new Thickness(8,5,8,5);
    else button.ClearValue(Control.PaddingProperty);
   }
   foreach(string name in new[]{"ScanMode","CloseProfileCombo","CloseHistoryCombo","RestoreProfileCombo","BatchCombo"}){
    var combo=(ComboBox)w.FindName(name);if(compact)combo.Padding=new Thickness(8,3,8,3);else combo.ClearValue(Control.PaddingProperty);
   }
   var status=(Border)w.FindName("StatusBar");status.Margin=new Thickness(0,compact?4:14,0,0);status.Padding=compact?new Thickness(8,3,8,3):new Thickness(12,9,12,9);
   ((TextBlock)w.FindName("StatusText")).TextWrapping=shortView?TextWrapping.NoWrap:TextWrapping.Wrap;
  };
  w.SizeChanged+=delegate{apply();};
  foreach(var prop in new[]{Control.FontSizeProperty,Control.FontFamilyProperty})
   DependencyPropertyDescriptor.FromProperty(prop,typeof(Window)).AddValueChanged(w,delegate{apply();arrangePreferences();});
  apply();
 }
 // Measure the unscaled command group. Only constrain its width on shallow screens;
 // when that would make controls too small, move it below the search field instead.
 internal static void ArrangeSearch(Grid toolbar,FrameworkElement search,Viewbox fit,Window w){
  var commands=(FrameworkElement)fit.Child;
  Action arrangeSearch=delegate{
   double available=Math.Max(0,toolbar.ActualWidth-190);
   bool wrap=available<commands.ActualWidth*(w.ActualHeight<570 ? 0.73 : 1);
   fit.MaxWidth=wrap?Double.PositiveInfinity:available;
   Place(fit,wrap);Grid.SetColumnSpan(search,wrap?2:1);
   search.Margin=wrap?new Thickness(0,0,0,5):new Thickness(0,0,18,0);
  };
  toolbar.SizeChanged+=delegate{arrangeSearch();};commands.SizeChanged+=delegate{arrangeSearch();};
  w.SizeChanged+=delegate{arrangeSearch();};
 }
 static void Place(FrameworkElement group,bool wrap){
  Grid.SetColumn(group,wrap?0:1);Grid.SetColumnSpan(group,wrap?2:1);Grid.SetRow(group,wrap?1:0);
 }
 static void ArrangeProfile(Window w,string prefix,string secondary){
  var bar=(Grid)w.FindName(prefix+"ProfileBar");var left=(WrapPanel)w.FindName(prefix+"ProfileActions");
  var right=(WrapPanel)w.FindName(secondary);var combo=(ComboBox)w.FindName(prefix+"ProfileCombo");
  Action arrange=delegate{
   if(!bar.IsVisible||bar.ActualWidth<=0)return;
   double required=6;
   foreach(FrameworkElement child in left.Children)if(child!=combo)required+=child.DesiredSize.Width;
   double actions=right.Margin.Left;
   foreach(FrameworkElement child in right.Children)actions+=child.DesiredSize.Width;
   bool split=required+actions+128>bar.ActualWidth;
   Place(right,split);Grid.SetColumnSpan(left,split?2:1);
   right.Margin=new Thickness(10,split?5:0,0,0);
   combo.Width=Math.Max(112,Math.Min(190,Math.Floor(bar.ActualWidth-required-(split?0:actions)-8)));
  };
  bar.SizeChanged+=delegate{arrange();};bar.IsVisibleChanged+=delegate{if(bar.IsVisible)w.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,arrange);};
  foreach(var group in new[]{left,right})foreach(FrameworkElement child in group.Children)if(child!=combo)child.SizeChanged+=delegate{arrange();};
 }
}}
