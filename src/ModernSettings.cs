using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Net;
namespace TrayLeaf {
 public sealed partial class Controller {
 bool appearanceReady;string previewBackground="",releaseUrl;int settingTab;
 double Number(string key,double value,double min,double max){double x;return Double.TryParse(db.Get(key,value.ToString(CultureInfo.InvariantCulture)),NumberStyles.Float,CultureInfo.InvariantCulture,out x)&&!Double.IsNaN(x)&&!Double.IsInfinity(x)?Math.Max(min,Math.Min(max,x)):value;}
 void SetupModern(){MigratePalette098();
 double fontScale;if(!Double.TryParse(db.Get("fontScale","100"),NumberStyles.Float,CultureInfo.InvariantCulture,out fontScale))fontScale=100;var scaleInput=Get<Slider>("FontScaleInput");scaleInput.Value=Math.Max(85,Math.Min(150,fontScale));w.FontSize=13*scaleInput.Value/100;scaleInput.ValueChanged+=delegate{w.FontSize=13*scaleInput.Value/100;};
Chrome.Radius=Number("cornerRadius",16,0,32);Chrome.Decorate(w,true);Get<Border>("WindowSurface").CornerRadius=new CornerRadius(Chrome.Radius);Get<Image>("AboutIcon").Source=AppIdentity.BrandImage;
 Get<ComboBox>("ThemeInput").SelectedIndex=(int)Number("theme",0,0,2);Get<ComboBox>("AccentInput").SelectedIndex=(int)Number("accent",0,0,ThemeManager.Accents.Length-1);Get<Slider>("RadiusInput").Value=Chrome.Radius;Get<Slider>("BackgroundOpacity").Value=Number("backgroundOpacity",.25,0,.90);Get<Slider>("BackgroundBlur").Value=Number("backgroundBlur",12,0,40);Get<TextBox>("BackgroundPath").Text=db.Get("backgroundPath","");
 Get<CheckBox>("AutoStartInput").IsChecked=demo?Setting("autoStart",false):StartupManager.Enabled;Get<CheckBox>("RunAsAdminInput").IsChecked=demo?Setting("runAsAdmin",true):StartupManager.PreferAdmin;
 Click("MinimizeWindow",delegate{w.WindowState=WindowState.Minimized;});Click("MaximizeWindow",delegate{w.WindowState=w.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;});Click("CloseWindow",delegate{w.Close();});
 w.StateChanged+=delegate{Get<System.Windows.Shapes.Path>("MaximizeGlyph").Data=Geometry.Parse(w.WindowState==WindowState.Maximized?"M3,1 H11 V9 M1,3 H9 V11 H1 Z":"M1,1 H11 V11 H1 Z");};
 Get<Grid>("TitleBar").MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){if(e.ClickCount==2){w.WindowState=w.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;return;}try{w.DragMove();}catch{}};
 string[] tabs={"Appearance","General","Hidden","Hotkeys","Data","Profiles"};for(int i=0;i<tabs.Length;i++){int n=i;Click("Settings"+tabs[i],delegate{SelectSettings(n);});}
 Click("NavAbout",delegate{Navigate(3);});Click("OpenProjectButton",delegate{OpenUrl(UpdateService.ProjectUrl);});Click("OpenReleaseButton",delegate{if(releaseUrl!=null)OpenUrl(releaseUrl);});Click("CheckUpdateButton",CheckUpdates);Click("OpenDataButton",delegate{System.Diagnostics.Process.Start("explorer.exe","\""+Path.GetDirectoryName(db.FilePath)+"\"");});
 Click("ChooseBackgroundButton",delegate{var dialog=new Microsoft.Win32.OpenFileDialog{Filter=UiLanguage.Text("图片 (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp"),CheckFileExists=true};if(dialog.ShowDialog(w)==true){try{LoadBackground(dialog.FileName);Get<TextBox>("BackgroundPath").Text=dialog.FileName;}catch(Exception ex){Error(ex);}}});Click("ClearBackgroundButton",delegate{Get<TextBox>("BackgroundPath").Text="";PreviewAppearance();});
 Get<ComboBox>("ThemeInput").SelectionChanged+=delegate{PreviewAppearance();};Get<ComboBox>("AccentInput").SelectionChanged+=delegate{PreviewAppearance();};foreach(string n in new[]{"RadiusInput","BackgroundOpacity","BackgroundBlur"})Get<Slider>(n).ValueChanged+=delegate{PreviewAppearance();};
 Microsoft.Win32.SystemEvents.UserPreferenceChanged+=SystemThemeChanged;w.Closed+=delegate{Microsoft.Win32.SystemEvents.UserPreferenceChanged-=SystemThemeChanged;};Get<Grid>("ShellGrid").SizeChanged+=delegate{ClipBackground();};appearanceReady=true;PreviewAppearance();SelectSettings(0);
 }
 void ClipBackground(){var shell=Get<Grid>("ShellGrid");shell.Clip=new RectangleGeometry(new Rect(0,0,Math.Max(0,shell.ActualWidth),Math.Max(0,shell.ActualHeight)),Math.Max(0,Chrome.Radius-1),Math.Max(0,Chrome.Radius-1));}
 void SystemThemeChanged(object sender,Microsoft.Win32.UserPreferenceChangedEventArgs e){w.Dispatcher.BeginInvoke(new Action(delegate{if(Get<ComboBox>("ThemeInput").SelectedIndex==2)PreviewAppearance();}));}
 void SelectSettings(int n){settingTab=n;string[] tabs={"Appearance","General","Hidden","Hotkeys","Data","Profiles"};for(int i=0;i<tabs.Length;i++){Get<StackPanel>(tabs[i]+"Section").Visibility=n==i?Visibility.Visible:Visibility.Collapsed;var button=Get<Button>("Settings"+tabs[i]);button.Background=Brushes.Transparent;button.SetResourceReference(Control.BorderBrushProperty,n==i?"Accent":"TransparentNavigationBorder");button.SetResourceReference(Control.ForegroundProperty,n==i?"Accent":"Muted");}Get<ScrollViewer>("SettingsPanel").ScrollToTop();}
 void PreviewAppearance(){if(!appearanceReady)return;ThemeManager.Apply(w,Get<ComboBox>("ThemeInput").SelectedIndex.ToString(),Get<ComboBox>("AccentInput").SelectedIndex);var tint=Get<ComboBox>("WindowTintInput");bool defaultStyle=WindowStylePreference.StoredFromIndex(Get<ComboBox>("WindowStyleInput").SelectedIndex)==0;ThemeManager.ApplyWindowTint(w,Get<ComboBox>("ThemeInput").SelectedIndex.ToString(),defaultStyle?Math.Max(0,tint.SelectedIndex):0);double radius=Get<Slider>("RadiusInput").Value;Chrome.Radius=radius;Get<Border>("WindowSurface").CornerRadius=new CornerRadius(radius);Chrome.Round(w,radius);ClipBackground();PaintNavigation();var image=Get<Image>("BackgroundImage");image.Opacity=Get<Slider>("BackgroundOpacity").Value;((BlurEffect)image.Effect).Radius=Get<Slider>("BackgroundBlur").Value;Text("RadiusLabel",radius.ToString("0")+" px");Text("OpacityLabel",image.Opacity.ToString("P0"));Text("BlurLabel",((BlurEffect)image.Effect).Radius.ToString("0")+" px");string path=defaultStyle?Get<TextBox>("BackgroundPath").Text:"";if(styleReady&&path!=previewBackground)try{LoadBackground(path);}catch(Exception ex){Status("背景图片不可用："+ex.Message);}PaintNavigation();ApplyWindowStyle();}
 long previewBytes;DateTime previewWritten;
 internal void LoadBackground(string path){
  var image=Get<Image>("BackgroundImage");
  if(String.IsNullOrWhiteSpace(path)){image.Source=null;previewBackground="";return;}
  var file=new FileInfo(path);
  if(!file.Exists)throw new FileNotFoundException("图片已移动或删除");
  if(file.Length>40*1024*1024)throw new IOException("请选择小于 40 MB 的背景图片");
  if(image.Source!=null&&path==previewBackground&&previewBytes==file.Length&&previewWritten==file.LastWriteTimeUtc)return;
  const int maxEdge=1920;int width,height;
  using(var stream=file.OpenRead()){
   var frame=BitmapDecoder.Create(stream,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None).Frames[0];
   width=frame.PixelWidth;height=frame.PixelHeight;
  }
  var bitmap=new BitmapImage();
  using(var stream=file.OpenRead()){
   bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;
   if(width>=height&&width>maxEdge)bitmap.DecodePixelWidth=maxEdge;
   else if(height>maxEdge)bitmap.DecodePixelHeight=maxEdge;
   bitmap.StreamSource=stream;bitmap.EndInit();bitmap.Freeze();
  }
  image.Source=bitmap;previewBackground=path;previewBytes=file.Length;previewWritten=file.LastWriteTimeUtc;
 }
 void SaveModern(){db.Set("linkProfiles",Get<CheckBox>("LinkProfilesInput").IsChecked==true?"1":"0");db.Set("closeWindowPrompt",Get<CheckBox>("CloseWindowPromptInput").IsChecked==true?"1":"0");db.Set("windowStyle",WindowStylePreference.StoredFromIndex(Get<ComboBox>("WindowStyleInput").SelectedIndex).ToString());Color c;if(TryColor(Get<TextBox>("GradientStart").Text,out c))db.Set("gradientStart",Get<TextBox>("GradientStart").Text);if(TryColor(Get<TextBox>("GradientEnd").Text,out c))db.Set("gradientEnd",Get<TextBox>("GradientEnd").Text);var language=Get<ComboBox>("LanguageInput");db.Set("uiLanguage",UiLanguage.CodeFromIndex(language.SelectedIndex));db.Set("windowTint",Get<ComboBox>("WindowTintInput").SelectedIndex.ToString());db.Set("autoCheckUpdates",Get<CheckBox>("AutoCheckUpdateInput").IsChecked==true?"1":"0");db.Set("fontScale",Get<Slider>("FontScaleInput").Value.ToString(CultureInfo.InvariantCulture));try{if(WindowStylePreference.StoredFromIndex(Get<ComboBox>("WindowStyleInput").SelectedIndex)==0)LoadBackground(Get<TextBox>("BackgroundPath").Text);}catch{Get<TextBox>("BackgroundPath").Text="";LoadBackground("");VisitStatus(liveSettingsVisit,"背景图片已失效，已恢复默认背景；其他设置正常保存");}db.Set("autoStart",Get<CheckBox>("AutoStartInput").IsChecked==true?"1":"0");db.Set("runAsAdmin",Get<CheckBox>("RunAsAdminInput").IsChecked==true?"1":"0");db.Set("theme",Get<ComboBox>("ThemeInput").SelectedIndex.ToString());db.Set("accent",Get<ComboBox>("AccentInput").SelectedIndex.ToString());foreach(var pair in new[]{new[]{"gradientTransparency","GradientTransparency"},new[]{"cornerRadius","RadiusInput"},new[]{"backgroundOpacity","BackgroundOpacity"},new[]{"backgroundBlur","BackgroundBlur"}})db.Set(pair[0],Get<Slider>(pair[1]).Value.ToString(CultureInfo.InvariantCulture));db.Set("backgroundPath",Get<TextBox>("BackgroundPath").Text);}
 void PaintNavigation(){var buttons=new[]{Get<Button>("NavCurrent"),Get<Button>("NavRestore"),Get<Button>("NavSettings"),Get<Button>("NavAbout"),navAssociation,Get<Button>("NavAutomation")};for(int i=0;i<buttons.Length;i++){var b=buttons[i];if(b==null)continue;b.SetResourceReference(Control.ForegroundProperty,i==page?"Accent":"Muted");b.Background=Brushes.Transparent;b.SetResourceReference(Control.BorderBrushProperty,i==page?"Accent":"TransparentNavigationBorder");}}
 void OpenUrl(string url){System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url){UseShellExecute=true});}
  async void CheckUpdates(){if(releaseUrl!=null||updateDownload!=null)await DownloadLatestUpdate();else await CheckForUpdates(false);}
 }
}
