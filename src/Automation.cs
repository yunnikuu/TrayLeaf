using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace TrayLeaf {
 internal enum AutomationAction { None, Close, Restore }

 internal sealed class AutomationCycle {
  bool? active;
  bool armed;
  int samples;
  internal AutomationAction Observe(bool running){
   if(!active.HasValue){active=running;return AutomationAction.None;}
   if(active.Value==running){samples=0;return AutomationAction.None;}
   if(++samples<2)return AutomationAction.None;
   active=running;samples=0;
   if(running){armed=true;return AutomationAction.Close;}
   if(!armed)return AutomationAction.None;
   armed=false;return AutomationAction.Restore;
  }
 }

 public sealed partial class OperationService {
  static readonly int selfPid=System.Diagnostics.Process.GetCurrentProcess().Id;
  internal static bool CanCloseAutomatically(AppRow row){
   return !row.Risk&&!row.Antivirus&&!Policy.HighRisk(row.ProcessName,false,false)&&
    !Policy.IsAntivirus(row.ProcessName,row.Path)&&row.Processes.Count>0&&
    !String.IsNullOrWhiteSpace(row.Path)&&row.Processes.All(p=>!p.Service&&!p.Critical&&p.Pid>4&&p.Pid!=selfPid&&p.Started>0&&String.Equals(p.Path,row.Path,StringComparison.OrdinalIgnoreCase));
  }
  internal string CloseAutomatically(AppRow row,bool force){
   try{
    if(!CanCloseAutomatically(row)){State(row,"cancelled","自动化不会关闭系统、服务或安全程序");return "关闭已取消";}
    if(row.Office&&!force){State(row,"office","为防止数据丢失，已跳过办公类程序");return "已跳过";}
    if(wallpaperEngineDetected(row.Path))return CloseWallpaperEngine(row);
    if(force)ProcessService.ForceVerifiedApp(row);
    else if(ProcessService.Graceful(row)>0){State(row,"closefailed","程序未响应正常退出请求，未强制结束");return "关闭失败";}
    // Each verified handle has already signaled exit; no second broad-access PID lookup.
    return MarkClosed(row);
   }catch(Exception ex){return CloseFailure(row,ex);}
  }
 }

 public sealed partial class Controller {
  DispatcherTimer automationTimer;
  AutomationCycle automationCycle=new AutomationCycle();
  bool checkingAutomation,loadingAutomation;
  readonly HashSet<string> automationCloseSources=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  readonly string[] noticeKeys={"notifyOperations","automationNotifyClose","automationNotifyRestore"};
  readonly string[] noticeInputs={"NotifyOperationsInput","AutomationNotifyCloseInput","AutomationNotifyRestoreInput"};

  const string ForceConsentText="开启本选项则默认您已同意在打开监控程序时自动结束所选配置内的所有进程\n请确保关闭的程序内没有因意外关闭导致数据丢失的程序 否则概不负责";
  internal static Window ForceConsentWindow(Window owner,bool first,out Button accept){
   var dialog=ModernDialog.BuildWithButton(owner,UiLanguage.Text(ForceConsentText)+"\n\n"+UiLanguage.Text("系统关键进程、服务、安全软件和监控程序仍受保护"),"强制关闭所选进程",true,false,out accept,16);
   var yes=accept;yes.IsDefault=false;yes.Content=UiLanguage.Text("同意");
   if(first){
    var clock=new Stopwatch();var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(120)};
    yes.IsEnabled=false;yes.Content=UiLanguage.Format("同意（{0} 秒）",5);
    timer.Tick+=delegate{int left=Math.Max(0,5-(int)clock.Elapsed.TotalSeconds);yes.Content=left==0?UiLanguage.Text("同意"):UiLanguage.Format("同意（{0} 秒）",left);if(left==0){yes.IsEnabled=true;timer.Stop();}};
    dialog.ContentRendered+=delegate{clock.Start();timer.Start();};dialog.Closed+=delegate{timer.Stop();};
   }return dialog;
  }
  bool ForceAutomationEnabled(){return Setting("automationForce",false)&&Setting("automationForceConsent",false);}
  void SetupForceAutomation(){
   var input=Get<CheckBox>("AutoForceInput");input.IsChecked=ForceAutomationEnabled();bool pending=false,reflecting=false;
   input.Checked+=delegate{
    if(reflecting||pending)return;pending=true;
    // Finish WPF's Checked transition first. A modal dispatcher inside that transition
    // can replay the "on" storyboard after the preference has already been reverted.
    w.Dispatcher.BeginInvoke(DispatcherPriority.Send,new Action(delegate{
     try{
      if(exiting||input.IsChecked!=true)return;
      reflecting=true;input.SetCurrentValue(CheckBox.IsCheckedProperty,false);
      Button yes;var d=ForceConsentWindow(w,!Setting("automationForceConsent",false),out yes);
      if(d.ShowDialog()==true&&yes.IsEnabled){db.Set("automationForceConsent","1");db.Set("automationForce","1");}
     }finally{reflecting=true;try{input.SetCurrentValue(CheckBox.IsCheckedProperty,ForceAutomationEnabled());}finally{reflecting=false;pending=false;}}
    }));
   };
   input.Unchecked+=delegate{if(!reflecting)db.Set("automationForce","0");};
  }
  void SetupAutomation(){
   SetupForceAutomation();SetupRunRetention();
   Click("NavAutomation",delegate{Navigate(AutomationPage);});
   Click("CurrentHistoryButton",delegate{ShowRunHistory(true);});Click("AutomationHistory",delegate{ShowRunHistory(false);});Click("RunHistoryBack",BackFromRunHistory);
   ((DataGridTemplateColumn)Get<DataGrid>("RunDetailGrid").Columns[0]).CellTemplate=((DataGridTemplateColumn)Get<DataGrid>("RestoreGrid").Columns[1]).CellTemplate;
   ScrollActivity.Attach(Get<ScrollViewer>("AutomationPanel"));
   automationTimer=new DispatcherTimer(DispatcherPriority.Background,w.Dispatcher){Interval=TimeSpan.FromSeconds(2)};
   automationTimer.Tick+=async delegate{await CheckAutomation();};w.Closed+=delegate{automationTimer.Stop();};
   var enabled=Get<CheckBox>("AutomationInput");enabled.IsChecked=Setting("automationEnabled",false);
   enabled.Checked+=delegate{SaveAutomationEnabled();};enabled.Unchecked+=delegate{SaveAutomationEnabled();};
   for(int i=0;i<noticeKeys.Length;i++){
    string key=noticeKeys[i];var toggle=Get<CheckBox>(noticeInputs[i]);toggle.IsChecked=Setting(key,i>0);
    RoutedEventHandler save=delegate{Guard(()=>db.Set(key,toggle.IsChecked==true?"1":"0"));};
    toggle.Checked+=save;toggle.Unchecked+=save;
   }
   foreach(string kind in new[]{"close","restore"}){
    var combo=AutomationCombo(kind);
    var edit=Get<Button>(kind=="close"?"AutomationEditClose":"AutomationEditRestore");
    combo.SelectionChanged+=delegate{var selected=combo.SelectedItem as SavedSet;edit.IsEnabled=selected!=null&&selected.Id>0;};
    edit.Click+=delegate{Guard(delegate{
     var selected=combo.SelectedItem as SavedSet;if(busy||selected==null||selected.Id<=0)return;
     if(CreateSharedProfileEditor(kind,selected).ShowDialog()!=true)return;
     ReloadCollections();RefreshProfileLinks();
     var manual=Get<ComboBox>(kind=="close"?"CloseProfileCombo":"RestoreProfileCombo").SelectedItem as SavedSet;
     if(manual!=null&&manual.Id==selected.Id&&(kind=="close"?activeCloseProfile:activeRestoreProfile)==selected.Id)ApplyProfile(kind);
    });};
    ConfigureProfileSelection(combo,delegate{if(loadingAutomation)return;var set=combo.SelectedItem as SavedSet;if(set==null)return;
     Guard(delegate{db.Set("automationProfile:"+kind,set.Id.ToString());ResetAutomation();});});
   }
   Click("AutomationPickButton",delegate{
    if(busy)return;Window picker=null;
    picker=CreateProgramPicker(w,"选择监控程序",row=>{if(AddAutomationTrigger(row.Path))picker.DialogResult=true;},false);picker.ShowDialog();
   });
   Click("AutomationBrowseButton",delegate{
    if(busy)return;var picker=new Microsoft.Win32.OpenFileDialog{Filter=UiLanguage.Text("可执行文件 (*.exe)|*.exe"),CheckFileExists=true};
    if(picker.ShowDialog(w)==true)AddAutomationTrigger(picker.FileName);
   });
   UpdateAutomationTimer();
  }
  bool automationPageReady;
  void EnsureAutomationPage(){
   if(automationPageReady||automationTimer==null)return;
   automationPageReady=true;
   try{ReloadAutomationProfiles();PaintAutomationTriggers();}
   catch{automationPageReady=false;throw;}
  }
  ComboBox AutomationCombo(string kind){return Get<ComboBox>(kind=="close"?"AutomationCloseProfile":"AutomationRestoreProfile");}
  long AutomationProfile(string kind){long id;return Int64.TryParse(db.Get("automationProfile:"+kind,"0"),out id)?id:0;}
  List<string> AutomationTriggers(){return db.Query("SELECT substr(key,19) FROM settings WHERE key LIKE 'automationTrigger:%' AND value='1' ORDER BY key COLLATE NOCASE").Select(r=>r[0]).ToList();}
  bool AddAutomationTrigger(string path){
   if(String.IsNullOrWhiteSpace(path)||!Path.IsPathRooted(path)||!String.Equals(Path.GetExtension(path),".exe",StringComparison.OrdinalIgnoreCase)||!File.Exists(path))return false;
   path=Path.GetFullPath(path);
   if(!AutomationTriggers().Contains(path,StringComparer.OrdinalIgnoreCase)){db.Set("automationTrigger:"+path,"1");ResetAutomation();PaintAutomationTriggers();}
   return true;
  }
  void PaintAutomationTriggers(){
   if(!automationPageReady)return;
   var host=Get<StackPanel>("AutomationTriggers");host.Children.Clear();
   foreach(string path in AutomationTriggers()){
    string value=path;var row=new DockPanel{Margin=new Thickness(0,0,0,4)};
    var remove=FeatureUi.Button("移除",()=>{if(busy)return;Guard(delegate{db.Execute("DELETE FROM settings WHERE key=?","automationTrigger:"+value);ResetAutomation();PaintAutomationTriggers();});},false);
    DockPanel.SetDock(remove,Dock.Right);row.Children.Add(remove);
    var item=new AppRow{Path=value,ProcessName=Path.GetFileName(value),Name=Path.GetFileNameWithoutExtension(value)};
    db.ApplyName(item);ProgramPresentation.LoadIcon(item);
    var rename=FeatureUi.Button("重命名",()=>RenameProgram(w,item),false);DockPanel.SetDock(rename,Dock.Right);row.Children.Add(rename);
    var icon=new Image{Source=item.Icon,Width=28,Height=28,Margin=new Thickness(2,0,12,0),VerticalAlignment=VerticalAlignment.Center};
    DockPanel.SetDock(icon,Dock.Left);row.Children.Add(icon);
    var info=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,5,12,5),ToolTip=value};
    var label=new TextBlock{Text=item.Name,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis,Tag="UserText"};
    var pathLabel=new TextBlock{Text=value,TextTrimming=TextTrimming.CharacterEllipsis,Tag="UserText"};
    pathLabel.SetResourceReference(TextBlock.ForegroundProperty,"AutomationCaption");pathLabel.SetResourceReference(TextBlock.FontSizeProperty,"FontSize11");
    info.Children.Add(label);info.Children.Add(pathLabel);row.Children.Add(info);host.Children.Add(row);
   }
  }
  void ReloadAutomationProfiles(){
   if(!automationPageReady)return;
   loadingAutomation=true;try{foreach(string kind in new[]{"close","restore"}){
    var options=db.ListSets("profile_"+kind);var none=new SavedSet{Id=0,Kind="unlinked",Name="不关联"};
    options.Insert(0,none);var combo=AutomationCombo(kind);combo.ItemsSource=options;long saved=AutomationProfile(kind);
    combo.SelectedItem=options.FirstOrDefault(x=>x.Id==saved)??none;
   }}finally{loadingAutomation=false;}
  }
  void SaveAutomationEnabled(){Guard(delegate{db.Set("automationEnabled",Get<CheckBox>("AutomationInput").IsChecked==true?"1":"0");ResetAutomation();UpdateAutomationTimer();});}
  void ResetAutomation(){automationCycle=new AutomationCycle();automationCloseSources.Clear();UpdateAutomationTimer();}
  void UpdateAutomationTimer(){if(automationTimer==null)return;if(!demo&&!initializing&&!exiting&&tray!=null&&Setting("automationEnabled",false)&&AutomationTriggers().Count>0&&(AutomationProfile("close")!=0||AutomationProfile("restore")!=0))automationTimer.Start();else automationTimer.Stop();}
  static bool IsTriggerRunning(HashSet<string> triggers){
   if(triggers.Count==0)return false;
   bool? match=Native.MatchRunningPath(triggers);
   if(match.HasValue)return match.Value;
   // Keep the managed fallback for unavailable or incomplete snapshots.
   var names=new HashSet<string>(triggers.Select(Path.GetFileNameWithoutExtension),StringComparer.OrdinalIgnoreCase);
   bool running=false;
   foreach(var p in Process.GetProcesses())using(p){if(running)continue;try{if(names.Contains(p.ProcessName)&&triggers.Contains(Native.ProcessPath(p.Id)))running=true;}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}}
   return running;
  }
  async Task CheckAutomation(){
   if(busy||checkingAutomation||exiting||Application.Current.Windows.Cast<Window>().Any(x=>x!=w&&x.IsVisible))return;
   checkingAutomation=true;bool ownsBusy=false;AutomationAction action=AutomationAction.None;int requested=0;
   long log=0;var audit=new List<AppRow>();string runError="";
   try{
    var cycle=automationCycle;var triggers=new HashSet<string>(AutomationTriggers(),StringComparer.OrdinalIgnoreCase);
    if(triggers.Count==0)return;
    bool active=await Task.Run(()=>IsTriggerRunning(triggers));
    if(busy||exiting||cycle!=automationCycle||Application.Current.Windows.Cast<Window>().Any(x=>x!=w&&x.IsVisible))return;
    action=cycle.Observe(active);if(action==AutomationAction.None)return;
    bool restore=action==AutomationAction.Restore;string kind=restore?"restore":"close";long id=AutomationProfile(kind);
     var profile=db.ListSets("profile_"+kind).FirstOrDefault(x=>x.Id==id);if(profile==null)return;
    SetBusy(true);ownsBusy=true;
    if(restore){
     audit=db.AutomationRestoreRows(id,automationCloseSources);
     log=db.BeginRun(kind,"auto",profile.Name,audit);
     foreach(var row in audit){row.ItemStatus=triggers.Contains(row.Path)?"trigger":"configured";row.Error="";}
     var rows=audit.Where(r=>r.ItemStatus!="trigger").ToList();requested=rows.Count;
     foreach(var row in rows)row.State="未运行 / 可启动";
     if(rows.Count>0)await RestoreRows(rows,true);else NotifyOperation(true,true,0,0);
     automationCloseSources.Clear();
    }else{
     automationCloseSources.Clear();
     audit=db.LoadSet(id).Where(x=>x.Selected).GroupBy(x=>x.Path,StringComparer.OrdinalIgnoreCase).Select(g=>g.First()).ToList();
     foreach(var row in audit){row.ItemStatus="unverified";row.Error="";}
     log=db.BeginRun(kind,"auto",profile.Name,audit);
     var snapshot=await Task.Run(()=>scanPrograms(true,false,new string[0]));
     bool stillRunning=await Task.Run(()=>IsTriggerRunning(triggers));if(cycle!=automationCycle||exiting||!stillRunning){runError="监控状态已改变，未执行关闭";return;}
     var rows=new List<AppRow>();bool force=ForceAutomationEnabled();
     for(int i=0;i<audit.Count;i++){
      var saved=audit[i];if(triggers.Contains(saved.Path)){saved.ItemStatus="trigger";continue;}
      var match=snapshot.Rows.FirstOrDefault(x=>String.Equals(x.Path,saved.Path,StringComparison.OrdinalIgnoreCase));
      if(!force&&(match??saved).Office){saved.ItemStatus="office";saved.Error="为防止数据丢失，已跳过办公类程序";continue;}
      if(match==null){saved.ItemStatus="absent";continue;}
      if(!snapshot.ServiceClassificationKnown){saved.ItemStatus="protected";saved.Error="服务身份未能核实";continue;}
      var row=ProcessService.DesktopPart(match,ProcessAccess.CurrentSession,true)??match;
      if(!OperationService.CanCloseAutomatically(row)){saved.ItemStatus="protected";saved.Error=String.IsNullOrEmpty(row.RiskReason)?"进程身份未能核实":row.RiskReason;continue;}
      row.Args=saved.Args;row.Admin=saved.Admin;row.Selected=true;row.ItemStatus="unverified";row.Error="";audit[i]=row;rows.Add(row);
     }
     requested=rows.Count;int succeeded=rows.Count==0?0:await CloseRows(rows,true,force);
     automationCloseSources.UnionWith(rows.Where(r=>r.ItemStatus=="closed").Select(r=>r.Path));
     NotifyAutoClose(requested,succeeded,audit.Count-requested,audit.Count(r=>r.ItemStatus=="office"));
    }
   }catch(Exception ex){
    runError=ex.Message;Debug.WriteLine(ex);
    if(action==AutomationAction.Close)NotifyAutoClose(requested,audit.Count(r=>r.ItemStatus=="closed"),Math.Max(0,audit.Count-requested),audit.Count(r=>r.ItemStatus=="office"));
    else if(action==AutomationAction.Restore)NotifyOperation(true,true,requested,0);
   }finally{try{if(log!=0)db.FinishRun(log,audit,runError);}finally{try{if(ownsBusy)SetBusy(false);}finally{checkingAutomation=false;}}}
  }
  internal static string AutoCloseNotice(int attempted,int success,int skipped,int office){
   string message=UiLanguage.Format("关闭 {0}，失败 {1}，跳过 {2}",success,attempted-success,skipped);
   return office==0?message:message+"\n"+UiLanguage.Format("配置中含{0}个办公类程序 防止关闭后的数据丢失已自动跳过",office);
  }
  void NotifyAutoClose(int attempted,int success,int skipped,int office){
   if(tray==null||exiting||!Setting("automationNotifyClose",true))return;
   try{tray.ShowBalloonTip(3500,UiLanguage.Text("轻羽归栈 · 自动化"),AutoCloseNotice(attempted,success,skipped,office),Forms.ToolTipIcon.Info);}catch(InvalidOperationException){}
  }
  // Linked attempts overlap the success/failure totals. A skipped, running or
  // unselected target was not launched; dispatch alone is not confirmed success.
  internal static string LinkedRestoreNotice(List<AppRow> rows){
   if(rows==null)return null;
   int ok=0,failed=0,linked=0;
   foreach(var r in rows){
    switch(r.ItemStatus){
     case "started":ok++;break;
     case "launchfailed":case "uncertain":failed++;break;
     case "dispatched":break;
     default:continue;
    }
    if(r.LinkedLaunch)linked++;
   }
   return linked==0?null:UiLanguage.Format("成功{0}，失败{1}，关联启动执行{2}",ok,failed,linked);
  }
  void NotifyOperation(bool restore,bool automated,int total,int succeeded,List<AppRow> results=null){
   if(tray==null||exiting)return;
   string key=automated?(restore?"automationNotifyRestore":"automationNotifyClose"):"notifyOperations";
   if(!Setting(key,automated))return;
   string title=automated?"轻羽归栈 · 自动化":"轻羽归栈";
   string linked=restore?LinkedRestoreNotice(results):null;
   string message=linked??UiLanguage.Format(restore?"已执行恢复：共计 {0} 个应用程序，成功恢复 {1} 个":"已执行关闭：共计 {0} 个应用程序，成功关闭 {1} 个",total,succeeded);
   if(linked==null&&restore&&automated&&total>succeeded)message+="\n"+UiLanguage.Text("已运行、仅发送请求或失败的项目不计入成功数");
   try{tray.ShowBalloonTip(3500,UiLanguage.Text(title),message,Forms.ToolTipIcon.Info);}catch(InvalidOperationException){}
  }
 }
}
