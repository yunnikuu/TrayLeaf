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
namespace TrayLeaf {
 internal sealed class ReleaseNotice {
  internal readonly string Version, Date, Markdown;
  internal ReleaseNotice(string version,string date,string markdown){Version=version;Date=date;Markdown=markdown;}
  // Match the complete version token, never a prefix (1.1.3 != 1.1.30 or -fix2).
  static readonly Regex Header=new Regex(@"^\s{0,3}#{1,6}\s+\[?v?(?<version>\d+\.\d+\.\d+(?:[- ](?:fix|hotfix)\s*\d+)?)\]?(?:\s+(?:[-–—·|]\s*)?(?<date>\d{4}[-./]\d{1,2}[-./]\d{1,2}))?\s*#*\s*$",RegexOptions.IgnoreCase);
  internal static ReleaseNotice Extract(string text,string version){
   var lines=(text??"").Replace("\r\n","\n").Replace('\r','\n').Split('\n');int start=-1,end=lines.Length;string date="",fence=null;
   for(int i=0;i<lines.Length;i++){
    string line=lines[i],trim=line.TrimStart();if(trim.StartsWith("```")||trim.StartsWith("~~~")){string sign=trim.Substring(0,3);if(fence==null)fence=sign;else if(fence==sign)fence=null;continue;}if(fence!=null)continue;
    var match=Header.Match(line);if(!match.Success)continue;
    if(start>=0){end=i;break;}if(!String.Equals(match.Groups["version"].Value,version.TrimStart('v','V'),StringComparison.OrdinalIgnoreCase))continue;
    start=i+1;DateTime parsed;if(DateTime.TryParseExact(match.Groups["date"].Value.Replace('.','-').Replace('/','-'),new[]{"yyyy-M-d","yyyy-MM-dd"},CultureInfo.InvariantCulture,DateTimeStyles.None,out parsed))date=parsed.ToString("yyyy.MM.dd",CultureInfo.InvariantCulture);
   }
   if(start<0)return null;string body=String.Join("\n",lines,start,end-start).Trim();if(body.Length==0)return null;return new ReleaseNotice(version.TrimStart('v','V'),date,body);
  }
  internal static bool Pending(string seen,string current){return !String.Equals(seen,current,StringComparison.OrdinalIgnoreCase);}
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
  internal static Window Build(Window owner,ReleaseNotice note){
   double width=Math.Min(740,Math.Max(340,owner.ActualWidth-56)),height=Math.Min(456,Math.Max(290,owner.ActualHeight-60));
   width=Math.Min(width,SystemParameters.WorkArea.Width-36);height=Math.Min(height,SystemParameters.WorkArea.Height-36);
   var dialog=new Window{Owner=owner,Title=note.Title,Width=width,Height=height,WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false,ResizeMode=ResizeMode.NoResize,FontFamily=owner.FontFamily,FontSize=Math.Max(14,owner.FontSize),Resources=TrayMenuPresentation.ConfirmationResources(owner)};
   var panel=new Grid{Margin=new Thickness(30,18,30,22)};panel.SetResourceReference(Panel.BackgroundProperty,"Surface");
   panel.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});panel.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});panel.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
   var heading=new TextBlock{Name="ReleaseNoticeTitle",Text=note.Title,FontSize=Math.Max(23,owner.FontSize*1.65),FontWeight=FontWeights.SemiBold,TextAlignment=TextAlignment.Left,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,2,0,18)};heading.SetResourceReference(TextBlock.ForegroundProperty,"Text");panel.Children.Add(heading);
   var doc=MarkdownView.Render(note.Markdown,dialog);doc.PagePadding=new Thickness(10,0,10,0);doc.FontSize=dialog.FontSize;doc.Background=Brushes.Transparent;
   var body=new FlowDocumentScrollViewer{Name="ReleaseNoticeMarkdown",Document=doc,IsToolBarVisible=false,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Background=Brushes.Transparent};
   var frame=new Border{BorderThickness=new Thickness(0),Padding=new Thickness(0,12,0,12),Child=body};Grid.SetRow(frame,1);panel.Children.Add(frame);
   var ok=new Button{Name="ReleaseNoticeConfirm",Content="确认",MinWidth=112,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,18,0,0),IsDefault=true};ok.SetResourceReference(FrameworkElement.StyleProperty,"Primary");ok.Click+=delegate{dialog.DialogResult=true;};Grid.SetRow(ok,2);panel.Children.Add(ok);
   var surface=new Border{Child=panel,CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(1)};surface.SetResourceReference(Border.BackgroundProperty,"Surface");surface.SetResourceReference(Border.BorderBrushProperty,"Line");dialog.Content=surface;Chrome.Decorate(dialog,false);UiLanguage.Apply(dialog);return dialog;
  }
 }
 public sealed partial class Controller {
  bool releaseNoticeAttempted,releaseNoticeBusy; ReleaseNotice availableNotice;
  void SetupReleaseNotice(){
   Click("CurrentReleaseNoticeButton",async delegate{await ShowReleaseNotice(true);});
   if(demo)return;
   w.IsVisibleChanged+=delegate{if(w.IsVisible)w.Dispatcher.BeginInvoke(new Action(async delegate{await ShowReleaseNotice(false);}),DispatcherPriority.ApplicationIdle);};
  }
  async Task ShowReleaseNotice(bool manual){
   if(exiting||releaseNoticeBusy||!w.IsVisible)return;
   string version=AppIdentity.ReleaseVersion;
   if(!manual&&(!ReleaseNotice.Pending(db.Get("lastReleaseNoticeVersion",""),version)||releaseNoticeAttempted&&availableNotice==null))return;
   releaseNoticeAttempted=true;releaseNoticeBusy=true;var button=Get<Button>("CurrentReleaseNoticeButton");button.IsEnabled=false;
   try{
    if(availableNotice==null)availableNotice=await ReleaseNotice.Fetch(version,CancellationToken.None);
    if(exiting||!w.IsVisible)return; // Silent startup must not wake the UI.
    var dialog=ReleaseNoticeDialog.Build(w,availableNotice);dialog.ShowDialog();
    if(!exiting&&!demo)db.Set("lastReleaseNoticeVersion",version);
   }catch(Exception){if(manual&&!exiting&&w.IsVisible)ModernDialog.Confirm(w,UiLanguage.Text("暂未获取到此版本的更新内容，请稍后重试"),"",false);}
   finally{releaseNoticeBusy=false;button.IsEnabled=true;}
  }
 }
}
