using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using System.Runtime.InteropServices;
namespace TrayLeaf {
 internal static class Chrome {
 [DllImport("gdi32.dll")]static extern IntPtr CreateRoundRectRgn(int a,int b,int c,int d,int e,int f);
 [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr o);
 [DllImport("user32.dll")]static extern int SetWindowRgn(IntPtr h,IntPtr r,bool redraw);
 internal static double Radius=16;
 [StructLayout(LayoutKind.Sequential)]struct NativeRect {internal int Left,Top,Right,Bottom;}
 [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out NativeRect rect);
 internal static void Round(Window w,double radius){
  Action apply=delegate{var h=new WindowInteropHelper(w).Handle;if(h==IntPtr.Zero)return;var scale=VisualTreeHelper.GetDpi(w);double value=w.WindowState==WindowState.Maximized?0:Math.Max(0,radius);
   var content=w.Content as FrameworkElement;var panel=content as Panel;if(panel!=null&&panel.Background==null)panel.SetResourceReference(Panel.BackgroundProperty,"Canvas");if(content!=null)content.Clip=new RectangleGeometry(new Rect(0,0,Math.Max(0,content.ActualWidth),Math.Max(0,content.ActualHeight)),value,value);
   if(w.AllowsTransparency||value<1){SetWindowRgn(h,IntPtr.Zero,true);return;}NativeRect rect;if(!GetWindowRect(h,out rect))return;
   var r=CreateRoundRectRgn(0,0,rect.Right-rect.Left+1,rect.Bottom-rect.Top+1,(int)Math.Round(value*2*scale.DpiScaleX),(int)Math.Round(value*2*scale.DpiScaleY));if(r!=IntPtr.Zero&&SetWindowRgn(h,r,true)==0)DeleteObject(r);
  };
  apply();if(!w.Dispatcher.HasShutdownStarted)w.Dispatcher.BeginInvoke(apply,System.Windows.Threading.DispatcherPriority.Render);
 }
 internal static void Dialog(Window w,bool resize){Decorate(w,resize);if(resize)Wrap(w);UiLanguage.Apply(w);}
 internal static void Wrap(Window w){var content=w.Content as UIElement;if(content==null)return;var grid=new Grid();grid.RowDefinitions.Add(new RowDefinition{Height=new GridLength(42)});grid.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});var title=new Grid{Background=Brushes.Transparent,Margin=new Thickness(18,0,8,0)};var close=new Button{Name="DialogCloseButton",HorizontalAlignment=HorizontalAlignment.Right,Width=32,Height=32,Padding=new Thickness(0),Margin=new Thickness(0,5,0,5),Background=Brushes.Transparent,BorderBrush=Brushes.Transparent,BorderThickness=new Thickness(0),ToolTip="关闭",Style=DialogCloseStyle()};close.SetResourceReference(Control.ForegroundProperty,"Muted");close.Content=System.Windows.Markup.XamlReader.Parse("<Path xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' Width='12' Height='12' Stretch='None' Data='M1,1 L11,11 M11,1 L1,11' Stroke='{Binding Foreground,RelativeSource={RelativeSource AncestorType=Button}}' StrokeThickness='1.2' SnapsToDevicePixels='True'/>");System.Windows.Automation.AutomationProperties.SetName(close,"关闭弹窗");close.Click+=delegate{w.Close();};title.Children.Add(close);title.MouseLeftButtonDown+=delegate{try{w.DragMove();}catch{}};w.Content=null;grid.Children.Add(title);Grid.SetRow(content,1);grid.Children.Add(content);w.Content=grid;ModernDialog.CompactCaption(w);}
 // Explicit template keeps the popup titlebar independent of the filled content-button style.
 static Style DialogCloseStyle(){return (Style)System.Windows.Markup.XamlReader.Parse("<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Setter Property='Focusable' Value='False'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border Background='Transparent' BorderThickness='0'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border></ControlTemplate></Setter.Value></Setter><Style.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter Property='Opacity' Value='0.75'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter Property='Opacity' Value='0.55'/></Trigger></Style.Triggers></Style>");}
 internal static void Decorate(Window w,bool resize){NativeBackdrop.Attach(w);w.WindowStyle=WindowStyle.None;if(new WindowInteropHelper(w).Handle==IntPtr.Zero)w.AllowsTransparency=true;w.Background=Brushes.Transparent;w.SetResourceReference(Control.ForegroundProperty,"Text");TextOptions.SetTextFormattingMode(w,TextFormattingMode.Ideal);TextOptions.SetTextRenderingMode(w,TextRenderingMode.Auto);WindowChrome.SetWindowChrome(w,new WindowChrome{CaptionHeight=0,ResizeBorderThickness=new Thickness(resize?6:0),GlassFrameThickness=new Thickness(0),CornerRadius=new CornerRadius(0)});w.SourceInitialized+=delegate{Round(w,Radius);};w.SizeChanged+=delegate{Round(w,Radius);};w.StateChanged+=delegate{Round(w,Radius);};if(resize)return;var content=w.Content as UIElement;if(content==null)return;var root=new Grid();root.RowDefinitions.Add(new RowDefinition{Height=new GridLength(42)});root.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});var title=new Grid{Background=Brushes.Transparent,Margin=new Thickness(18,0,8,0)};var close=new Button{Name="DialogCloseButton",HorizontalAlignment=HorizontalAlignment.Right,Width=32,Height=32,Padding=new Thickness(0),Margin=new Thickness(0,5,0,5),Background=Brushes.Transparent,BorderBrush=Brushes.Transparent,BorderThickness=new Thickness(0),ToolTip="关闭",Style=DialogCloseStyle()};close.SetResourceReference(Control.ForegroundProperty,"Muted");close.Content=System.Windows.Markup.XamlReader.Parse("<Path xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' Width='12' Height='12' Stretch='None' Data='M1,1 L11,11 M11,1 L1,11' Stroke='{Binding Foreground,RelativeSource={RelativeSource AncestorType=Button}}' StrokeThickness='1.2' SnapsToDevicePixels='True'/>");System.Windows.Automation.AutomationProperties.SetName(close,"关闭弹窗");close.Click+=delegate{w.Close();};title.Children.Add(close);title.MouseLeftButtonDown+=delegate{try{w.DragMove();}catch{}};w.Content=null;root.Children.Add(title);Grid.SetRow(content,1);root.Children.Add(content);w.Content=root;ModernDialog.CompactCaption(w);}
 }
 internal static class StartupNotice {
 internal static void Show(string text,string title){var app=Application.Current??new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};Window shell;using(var stream=typeof(Entry).Assembly.GetManifestResourceStream("TrayLeaf.MainWindow.xaml"))shell=(Window)System.Windows.Markup.XamlReader.Load(stream);ThemeManager.Apply(shell,"2",0);ModernDialog.Confirm(shell,text,title,false);}
 }
 internal static class ModernDialog {
 internal static bool Confirm(Window owner,string text,string title,bool confirmation){return Build(owner,text,title,confirmation,false).ShowDialog()==true;}
 internal static bool ConfirmClose(Window owner,string text,string title,out bool suppress){return ConfirmOptional(owner,text,title,out suppress);}
 internal static bool ConfirmOptional(Window owner,string text,string title,out bool suppress){var d=Build(owner,text,title,true,true);bool accepted=d.ShowDialog()==true;suppress=accepted&&((CheckBox)d.Tag).IsChecked==true;return accepted;}
 internal static Window Build(Window owner,string text,string title,bool confirmation,bool allowSuppression){
  Button unused;return BuildWithButton(owner,text,title,confirmation,allowSuppression,out unused);
 }
 internal static Window BuildWithButton(Window owner,string text,string title,bool confirmation,bool allowSuppression,out Button accept,double bodySize=0){
  var d=new Window{Owner=owner.IsLoaded?owner:null,Title=title,Width=Math.Min(520*Math.Max(1,owner.FontSize/13d),SystemParameters.WorkArea.Width-48),SizeToContent=SizeToContent.Height,MinHeight=260,MaxHeight=Math.Max(300,SystemParameters.WorkArea.Height-60),ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false,FontFamily=owner.FontFamily,FontSize=owner.FontSize,Resources=TrayMenuPresentation.ConfirmationResources(owner)};
  var p=new StackPanel{Margin=new Thickness(28,30,28,28),Background=(Brush)d.Resources["Surface"]};p.Children.Add(new TextBlock{Text=title,Visibility=String.IsNullOrWhiteSpace(title)?Visibility.Collapsed:Visibility.Visible,FontSize=22,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,36,0)});
  var scroll=new ScrollViewer{MinHeight=92,MaxHeight=Math.Max(150,SystemParameters.WorkArea.Height-300),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalContentAlignment=VerticalAlignment.Center,Margin=new Thickness(0,18,0,24)};var message=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
  if(bodySize>0){message.FontSize=bodySize*owner.FontSize/13d;message.LineHeight=Math.Ceiling(message.FontSize*Math.Max(1.5,owner.FontFamily.LineSpacing));}
  scroll.Content=message;p.Children.Add(scroll);
  var footer=new Grid();footer.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});footer.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});p.Children.Add(footer);
  if(confirmation&&allowSuppression){var box=new CheckBox{Name="SuppressConfirmation",Content="不再提示",IsChecked=false,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,16,0)};box.SetResourceReference(Control.ForegroundProperty,"Text");System.Windows.Automation.AutomationProperties.SetName(box,"不再提示此确认");footer.Children.Add(box);d.Tag=box;}
  var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};Grid.SetColumn(buttons,1);footer.Children.Add(buttons);
  if(confirmation){var no=new Button{Content="取消",IsCancel=true,MinWidth=84};buttons.Children.Add(no);}var yes=new Button{Content=confirmation?"确认":"知道了",Style=(Style)d.FindResource("Primary"),MinWidth=96,IsDefault=!confirmation};accept=yes;buttons.Children.Add(yes);yes.Click+=delegate{d.DialogResult=true;};d.Content=p;Chrome.Decorate(d,false);
  CompactCaption(d);UiLanguage.Apply(d);return d;
 }
 internal static void CompactCaption(Window d){var root=d.Content as Grid;if(root==null||root.RowDefinitions.Count<2)return;root.RowDefinitions[0].Height=new GridLength(0);var caption=root.Children[0] as FrameworkElement;if(caption!=null){caption.Height=42;caption.VerticalAlignment=VerticalAlignment.Top;Grid.SetRowSpan(caption,2);Panel.SetZIndex(caption,1);}}
 }
 internal static class CloseConfirmation {
  internal static bool Required(Database db){return db.Get("confirmClose","1")=="1";}
  internal static void Remember(Database db,bool confirmed,bool suppress){if(confirmed&&suppress)db.Set("confirmClose","0");}
 }
 internal static class ConfirmationPreference {
  internal static bool Required(Database db,string key){return db.Get(key,"1")=="1";}
  internal static void Remember(Database db,string key,bool confirmed,bool suppress){if(confirmed&&suppress)db.Set(key,"0");}
 }
}
