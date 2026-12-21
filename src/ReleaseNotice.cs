using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
namespace TrayLeaf {
 internal sealed class ReleaseNotice {
  internal readonly string Version, Date, Markdown;
  internal ReleaseNotice(string version,string date,string markdown){Version=version;Date=date;Markdown=markdown;}
  // Group by the complete numeric version, not by date or release suffix.
  const string NumericVersion=@"\d+\.\d+\.\d+";
  static readonly Regex Header=new Regex(@"^[ \t]{0,3}#{1,6}[ \t]+\[?v?(?<version>"+NumericVersion+@")(?<suffix>[- ](?:alpha|beta|rc|fix|hotfix)(?:[-. \t]*\d+)?)?\]?(?:\s+(?:[-–—·|]\s*)?(?<date>\d{4}[-./]\d{1,2}[-./]\d{1,2}))?\s*#*\s*$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  internal static ReleaseNotice Extract(string text,string version){
   var target=Regex.Match(version??"",@"^v?("+NumericVersion+@")(?:$|[- ])",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
   if(!target.Success)return null;
   var lines=(text??"").Replace("\r\n","\n").Replace('\r','\n').Split('\n');
   var sections=new System.Collections.Generic.List<string>();int start=-1;string formalDate="",fence=null;DateTime latest=DateTime.MinValue;
   for(int i=0;i<=lines.Length;i++){
    Match match=null;
    if(i<lines.Length){
     string trimmed=lines[i].TrimStart();
     if(trimmed.StartsWith("```")||trimmed.StartsWith("~~~")){string sign=trimmed.Substring(0,3);if(fence==null)fence=sign;else if(fence==sign)fence=null;continue;}
     if(fence!=null)continue;
     match=Header.Match(lines[i]);if(!match.Success)continue;
    }
    if(start>=0){string body=String.Join("\n",lines,start+1,i-start-1).Trim();if(body.Length!=0)sections.Add(lines[start].Trim()+"\n\n"+body);start=-1;}
    if(match==null||!String.Equals(match.Groups["version"].Value,target.Groups[1].Value,StringComparison.Ordinal))continue;
    start=i;DateTime parsed;
    if(DateTime.TryParseExact(match.Groups["date"].Value.Replace('.','-').Replace('/','-'),"yyyy-M-d",CultureInfo.InvariantCulture,DateTimeStyles.None,out parsed)){
     if(parsed>latest)latest=parsed;
     if(!match.Groups["suffix"].Success)formalDate=parsed.ToString("yyyy.MM.dd",CultureInfo.InvariantCulture);
    }
   }
   if(sections.Count==0)return null;
   string date=formalDate.Length>0?formalDate:latest==DateTime.MinValue?"":latest.ToString("yyyy.MM.dd",CultureInfo.InvariantCulture);
   return new ReleaseNotice(version.TrimStart('v','V'),date,String.Join("\n\n",sections));
  }
  internal static bool Pending(string seen,string current){return !String.Equals(seen,current,StringComparison.OrdinalIgnoreCase);}
  internal static string ReadInstallStamp(){
   try{
    using(var key=Registry.CurrentUser.OpenSubKey(@"Software\TrayLeaf\Installer")){
     if(key==null)return "";
     string folder=key.GetValue("InstallPath") as string,stamp=key.GetValue("ReleaseNoticeInstallStamp") as string;
     if(String.IsNullOrWhiteSpace(folder)||String.IsNullOrWhiteSpace(stamp))return "";
     return String.Equals(Path.GetFullPath(folder).TrimEnd('\\','/'),Path.GetDirectoryName(StartupManager.Exe),StringComparison.OrdinalIgnoreCase)?stamp:"";
    }
   }catch(ArgumentException){return "";}catch(IOException){return "";}catch(UnauthorizedAccessException){return "";}catch(System.Security.SecurityException){return "";}catch(NotSupportedException){return "";}
  }
  internal string Title{get {return "v"+Version+" "+UiLanguage.Text("更新内容")+(String.IsNullOrEmpty(Date)?"":" - "+Date);}}
  internal static string[] Sources(){return new[]{"https://raw.githubusercontent.com/yunnikuu/TrayLeaf/main/CHANGELOG.md","https://github.com/yunnikuu/TrayLeaf/raw/refs/heads/main/CHANGELOG.md","https://cdn.jsdelivr.net/gh/yunnikuu/TrayLeaf@main/CHANGELOG.md",UpdateService.PublicMirror+"https://raw.githubusercontent.com/yunnikuu/TrayLeaf/main/CHANGELOG.md"};}
  internal static async Task<ReleaseNotice> Fetch(string version,CancellationToken token){
   return await FetchWithTransport(version,UpdateService.GetText,token);
  }
  internal static async Task<ReleaseNotice> FetchWithTransport(string version,Func<string,int,CancellationToken,Task<string>> transport,CancellationToken token){
   string text=await UpdateService.FetchFromSources(Sources(),10000,1100,transport,value=>{if(Extract(value,version)==null)throw new IOException("没有找到当前版本的更新内容");return value;},token);return Extract(text,version);
  }
 }
 internal static class ReleaseNoticeDialog {
  // Keep a readable tint even if the owner is configured to be very transparent.
  static Color Denser(Color color,double opacity){color.A=(byte)Math.Min(255,Math.Max(224,Math.Round(color.A*opacity)+15));return color;}
  static Image AddBackground(Window owner,ResourceDictionary resources){
   var canvas=owner.TryFindResource("Canvas") as Brush;
   var gradient=canvas as GradientBrush;
   bool glass=NativeBackdrop.Enabled(owner);
   resources["GlassEnabled"]=glass;
   foreach(var key in new[]{"Accent","AccentText","AccentSoft"}){var brush=owner.TryFindResource(key) as Brush;if(brush!=null)resources[key]=brush;}
   if(glass){
    // DesktopGlass replaces the chrome root background after its first captured frame.
    // Keep the initial canvas opaque and the same tint/color as the owner.
    var source=canvas as SolidColorBrush;if(source!=null){var tint=source.Color;tint.A=255;resources["Canvas"]=new SolidColorBrush(tint);}
    return null;
   }
   if(gradient!=null){
    var copy=(GradientBrush)gradient.CloneCurrentValue();
    foreach(var stop in copy.GradientStops)stop.Color=Denser(stop.Color,gradient.Opacity);
    copy.Opacity=1;copy.Freeze();resources["Canvas"]=copy;return null;
   }
   var image=owner.FindName("BackgroundImage") as Image;
   bool pictured=!NativeBackdrop.Enabled(owner)&&image!=null&&image.IsVisible&&image.Source!=null&&image.Opacity>0;
   var plain=canvas as SolidColorBrush;
   if(plain!=null){var tint=plain.Color;if(pictured)tint=Denser(tint,plain.Opacity);else tint.A=255;resources["Canvas"]=new SolidColorBrush(tint);}
   if(!pictured)return null;
   var picture=new Image{Name="ReleaseNoticeBackgroundImage",Source=image.Source,Stretch=Stretch.UniformToFill,Opacity=Math.Min(.12,image.Opacity*.20),IsHitTestVisible=false};
   var effect=image.Effect;if(effect!=null)picture.Effect=(System.Windows.Media.Effects.Effect)effect.CloneCurrentValue();
   return picture;
  }
  internal static Window Build(Window owner,ReleaseNotice note){
   double width=Math.Min(740,Math.Max(340,owner.ActualWidth-56)),height=Math.Min(520,Math.Max(290,owner.ActualHeight-60));
   width=Math.Min(width,SystemParameters.WorkArea.Width-36);height=Math.Min(height,SystemParameters.WorkArea.Height-36);
   var dialog=new Window{Owner=owner,Title=note.Title,Width=width,Height=height,WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false,ResizeMode=ResizeMode.NoResize,FontFamily=owner.FontFamily,FontSize=Math.Max(14,owner.FontSize),Resources=TrayMenuPresentation.ConfirmationResources(owner)};
   var background=AddBackground(owner,dialog.Resources);
   var panel=new Grid{Margin=new Thickness(30,18,30,22)};
   panel.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});panel.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});panel.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
   var heading=new TextBlock{Name="ReleaseNoticeTitle",Text=note.Title,FontSize=Math.Max(23,owner.FontSize*1.65),FontWeight=FontWeights.SemiBold,TextAlignment=TextAlignment.Left,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,2,0,18)};heading.SetResourceReference(TextBlock.ForegroundProperty,"Text");panel.Children.Add(heading);
   var doc=MarkdownView.Render(note.Markdown,dialog);doc.PagePadding=new Thickness(10,0,10,0);doc.FontSize=dialog.FontSize;doc.Background=Brushes.Transparent;
   var body=new FlowDocumentScrollViewer{Name="ReleaseNoticeMarkdown",Document=doc,IsToolBarVisible=false,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Background=Brushes.Transparent};
   body.Loaded+=delegate{
    foreach(var bar in ScrollActivity.Find<System.Windows.Controls.Primitives.ScrollBar>(body))
     if(bar.Orientation==Orientation.Vertical){bar.MinWidth=0;bar.Width=8;bar.MaxWidth=8;}
   };
   var frame=new Border{BorderThickness=new Thickness(0),Padding=new Thickness(0,12,0,12),Child=body};Grid.SetRow(frame,1);panel.Children.Add(frame);
   var ok=new Button{Name="ReleaseNoticeConfirm",Content="确认",MinWidth=112,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,18,0,0),IsDefault=true};ok.SetResourceReference(FrameworkElement.StyleProperty,"Primary");ok.Click+=delegate{dialog.DialogResult=true;};Grid.SetRow(ok,2);panel.Children.Add(ok);
   var layered=new Grid{ClipToBounds=true};if(background!=null)layered.Children.Add(background);layered.Children.Add(panel);var surface=new Border{Child=layered,CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(1)};surface.SetResourceReference(Border.BorderBrushProperty,"Line");dialog.Content=surface;Chrome.Decorate(dialog,false);((Panel)dialog.Content).SetResourceReference(Panel.BackgroundProperty,"Canvas");UiLanguage.Apply(dialog);return dialog;
  }
 }
 public sealed partial class Controller {
  bool releaseNoticeBusy; ReleaseNotice availableNotice;
  internal Func<string> releaseNoticeInstallStamp=ReleaseNotice.ReadInstallStamp;
  internal Func<string,CancellationToken,Task<ReleaseNotice>> releaseNoticeFetcher=ReleaseNotice.Fetch;
  string releaseNoticeCachedIdentity;
  bool CanShowReleaseNotice(){return !exiting&&w.IsVisible&&w.WindowState!=WindowState.Minimized;}
  void SetupReleaseNotice(){
   if(demo)return;
   w.IsVisibleChanged+=delegate{QueueReleaseNotice();};
   w.StateChanged+=delegate{QueueReleaseNotice();};
  }
  void QueueReleaseNotice(){if(CanShowReleaseNotice())w.Dispatcher.BeginInvoke(new Action(async delegate{await ShowReleaseNotice();}),DispatcherPriority.ApplicationIdle);}
  async Task ShowReleaseNotice(){
   if(releaseNoticeBusy||!CanShowReleaseNotice())return;
   releaseNoticeBusy=true;
   try{
    string version=AppIdentity.ReleaseVersion, stamp=releaseNoticeInstallStamp();
    bool installed=!String.IsNullOrWhiteSpace(stamp);
    string key=installed?"lastInstalledReleaseNotice":"lastReleaseNoticeVersion";
    string identity=installed?version+"|"+stamp:version;
    if(!ReleaseNotice.Pending(db.Get(key,""),identity))return;
    if(availableNotice==null||releaseNoticeCachedIdentity!=identity){availableNotice=await releaseNoticeFetcher(version,CancellationToken.None);releaseNoticeCachedIdentity=identity;}
    if(!CanShowReleaseNotice())return; // Silent startup must not wake the UI.
    var dialog=ReleaseNoticeDialog.Build(w,availableNotice);
    if(dialog.ShowDialog()==true&&!exiting&&!demo)db.Set(key,identity);
   }catch(Exception ex){System.Diagnostics.Trace.TraceWarning("TrayLeaf release notice: "+ex.Message);}
   finally{releaseNoticeBusy=false;}
  }
 }
}
