using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace TrayLeaf {
 public sealed partial class Controller {
  static readonly TimeSpan ForegroundRefreshInterval=TimeSpan.FromMinutes(3);
  static readonly TimeSpan LiveGlobalInterval=TimeSpan.FromSeconds(2);
  static readonly TimeSpan LiveTrayInterval=TimeSpan.FromMinutes(5);
  static readonly TimeSpan MemorySampleInterval=TimeSpan.FromMinutes(5);
  DispatcherTimer foregroundRefresh,startupRefresh,liveRowsTimer;
  TimeSpan lastMemorySample;
  bool samplingRows,backgroundDue;
  int liveGeneration;
  bool InTray {get{return traySince.HasValue;}}
  static bool ApplyRestoreStatus(AppRow row,bool running){
   if(row.ItemStatus=="closefailed"||row.ItemStatus=="cancelled"||row.ItemStatus=="prepared"||row.Running==running)return false;
   row.Running=running;
   if(running){
    if(row.Selected)row.Selected=false;
    row.State=row.ItemStatus=="started"?"启动成功":"已在运行";
   }else if(row.ItemStatus!="launchfailed"&&row.ItemStatus!="uncertain"&&row.ItemStatus!="dispatched")row.State="未运行 / 可启动";
   return true;
  }
  // Coalesce a background tick that coincided with an operation. Never queue
  // repeated retries, wake the main window or wait another five minutes.
  async void FlushDeferredLiveRows(){
   if(!backgroundDue||busy||samplingRows||exiting||!InTray)return;
   backgroundDue=false;
   await RefreshLiveRows(trayClock.Elapsed);
  }
  async Task RefreshLiveRows(TimeSpan now){
   if(exiting||samplingRows)return;
   if(busy){if(InTray)backgroundDue=true;return;}
   int generation=liveGeneration;
   // One snapshot for both lists on every page. Keep completed restore results
   // untouched during their five-second hold without pausing current programs.
   var programs=current;
   var restores=HoldingRestoreResults?null:history;
   bool memory=programs.Count!=0&&(InTray||now-lastMemorySample>=MemorySampleInterval);
   samplingRows=true;
   try{
    IEnumerable<AppRow> rows=programs;
    if(restores!=null)rows=rows.Concat(restores);
    var paths=rows.Select(r=>r.Path).Where(p=>!String.IsNullOrWhiteSpace(p)&&LaunchMonitor.CanObserve(p)).ToArray();
    if(paths.Length==0)return;
    var snapshot=await Task.Run(()=>LiveSnapshot.Read(paths,memory));
    // Navigation alone never invalidates a snapshot; changing the lists,
    // starting an operation or changing tray mode does.
    if(snapshot==null||generation!=liveGeneration||exiting||busy)return;
    if(Object.ReferenceEquals(programs,current)){
     ApplyLiveRows(programs,false,snapshot,memory);
     if(memory)lastMemorySample=now;
    }
    if(restores!=null&&!HoldingRestoreResults&&Object.ReferenceEquals(restores,history))ApplyLiveRows(restores,true,snapshot,false);
   }catch(Exception ex){System.Diagnostics.Trace.TraceWarning("TrayLeaf live status: "+ex.Message);}
   finally{samplingRows=false;FlushDeferredLiveRows();}
  }
  void ApplyLiveRows(List<AppRow> rows,bool restore,LiveSnapshot snapshot,bool memory){
   bool statusChanged=false,memoryChanged=false;
   foreach(var r in rows){
    if(String.IsNullOrWhiteSpace(r.Path)||!LaunchMonitor.CanObserve(r.Path))continue;
    LiveSnapshot.Group group;bool running=snapshot.Running.TryGetValue(r.Path,out group);
    bool uncertain=snapshot.UnknownNames.Contains(System.IO.Path.GetFileName(r.Path));
    if(!running&&uncertain)continue;
    if(restore){statusChanged|=ApplyRestoreStatus(r,running);continue;}
    // A service intentionally retained after closing its desktop companion
    // must not make the desktop app appear to have restarted.
    if(running&&r.ItemStatus=="closed"&&r.Processes.Any(p=>p.Service)&&group.Births.All(pair=>pair.Value>0&&r.Processes.Any(p=>p.Service&&p.Pid==pair.Key&&p.Started==pair.Value)))running=false;
    r.NeedsIdentityRefresh=running&&(uncertain||!group.Matches(r.Processes));
    if(r.Running!=running){
     r.Running=running;statusChanged=true;
     if(!running){if(r.State!="已关闭")r.State="未运行";}
     else if(r.ItemStatus!="closefailed"||r.NeedsIdentityRefresh)r.State="运行中";
    }
    double mb=!running?0:memory&&!uncertain&&group.Bytes>=0?group.Bytes/1048576.0:r.MemoryMB;
    if(r.MemoryMB!=mb){r.MemoryMB=mb;memoryChanged=true;}
   }
   if(memoryChanged)Selection();
   if(!statusChanged&&!memoryChanged)return;
   var grid=Get<DataGrid>(restore?"RestoreGrid":"ProcessGrid");
   if(grid.Columns.Any(c=>c.SortDirection.HasValue&&((statusChanged&&c.SortMemberPath=="State")||(memoryChanged&&c.SortMemberPath=="MemoryMB"))))QueueSelectionOrder(restore);
  }
  readonly System.Diagnostics.Stopwatch trayClock=System.Diagnostics.Stopwatch.StartNew();
  TimeSpan? traySince;
  bool statusRefreshRequested;
  void ConfigureStartupRefresh(string[] args,bool autoStartEnabled){
   if(startupRefresh!=null){startupRefresh.Stop();startupRefresh=null;}
   if(!autoStartEnabled||!args.Contains("--startup"))return;
   startupRefresh=new DispatcherTimer(DispatcherPriority.Background,w.Dispatcher){Interval=TimeSpan.FromMinutes(5)};
   startupRefresh.Tick+=delegate{startupRefresh.Stop();RequestStatusRefresh();};
   startupRefresh.Start();
  }
  DispatcherTimer trayHide,pictureIdle;
  WindowState beforeTray=WindowState.Normal;
  WeakReference suspendedPicture;
  string suspendedPath;
  void HideToTray(){
   // A cold --startup has never rendered a frame. Do not show or minimize it.
   if(!w.IsVisible){TrackTrayVisibility(true,trayClock.Elapsed);return;}
   if(trayHide==null){
    trayHide=new DispatcherTimer(DispatcherPriority.Background,w.Dispatcher){Interval=TimeSpan.FromMilliseconds(80)};
    trayHide.Tick+=delegate{
     trayHide.Stop();
     if(exiting||!w.IsVisible||w.WindowState!=WindowState.Minimized)return;
     w.Hide();TrackTrayVisibility(true,trayClock.Elapsed);
    };
   }
   // Hiding inside StateChanged prevents WPF from retiring the full-size
   // layered render surface. Give the compositor a turn, without blocking UI.
   if(trayHide.IsEnabled)return;
   trayHide.Start();
   if(w.WindowState!=WindowState.Minimized){beforeTray=w.WindowState;w.WindowState=WindowState.Minimized;}
  }
  void ReleaseIdlePicture(){
   if(pictureIdle!=null)pictureIdle.Stop();
   if(exiting||(w.IsVisible&&w.WindowState!=WindowState.Minimized))return;
   var image=Get<Image>("BackgroundImage");
   if(image.Source==null||String.IsNullOrEmpty(previewBackground))return;
   suspendedPath=previewBackground;suspendedPicture=new WeakReference(image.Source);image.Source=null;
  }
  void SyncWindowResources(){
   if(exiting)return;
   var image=Get<Image>("BackgroundImage");
   if(!w.IsVisible||w.WindowState==WindowState.Minimized){
    if(image.Source!=null&&!pictureIdle.IsEnabled)pictureIdle.Start();
    return;
   }
   if(trayHide!=null)trayHide.Stop();
   beforeTray=w.WindowState;
   pictureIdle.Stop();
   if(suspendedPicture==null)return;
   var bitmap=suspendedPicture.Target as System.Windows.Media.ImageSource;suspendedPicture=null;
   if(image.Source!=null||previewBackground!=suspendedPath||image.Visibility!=Visibility.Visible)return;
   if(bitmap!=null)image.Source=bitmap;
   else try{LoadBackground(suspendedPath);}catch(Exception ex){
    previewBackground="";PreviewAppearance();System.Diagnostics.Trace.TraceWarning("TrayLeaf background reload: "+ex.Message);
   }
  }
  void TrackTrayVisibility(bool hidden,TimeSpan now){
   if(hidden==InTray)return;
   var since=traySince;traySince=hidden?(TimeSpan?)now:null;
   // HideToTray records entry after WPF's visibility event. Temporary hides
   // (e.g. picking a window) and taskbar minimization do not count as entry.
   ScheduleLiveRows();
   if(since.HasValue&&now-since.Value>TimeSpan.FromMinutes(30))RequestStatusRefresh();
  }
  void ScheduleLiveRows(){
   if(exiting||liveRowsTimer==null)return;
   liveGeneration++;backgroundDue=false;
   liveRowsTimer.Stop();
   liveRowsTimer.Interval=InTray?LiveTrayInterval:LiveGlobalInterval;
   liveRowsTimer.Start();
  }
  void RequestStatusRefresh(){statusRefreshRequested=true;FlushStatusRefresh();}
  async void FlushStatusRefresh(){
   if(!statusRefreshRequested||busy||exiting)return;
   statusRefreshRequested=false;await RefreshProgramStatus(false);
  }
  internal Func<bool> foregroundActiveOverride=null;
  bool CanRefreshInForeground(){return !exiting&&w.IsVisible&&w.WindowState!=WindowState.Minimized&&(foregroundActiveOverride==null?w.IsActive:foregroundActiveOverride());}
  void SetupForegroundRefresh(){
   if(foregroundRefresh!=null)return;
   foregroundRefresh=new DispatcherTimer(DispatcherPriority.Background,w.Dispatcher){Interval=ForegroundRefreshInterval};
   foregroundRefresh.Tick+=async delegate{await RefreshInForeground();};
   liveRowsTimer=new DispatcherTimer(DispatcherPriority.Background,w.Dispatcher);
   liveRowsTimer.Tick+=async delegate{await RefreshLiveRows(trayClock.Elapsed);};
   ScheduleLiveRows();
   w.Activated+=delegate{SyncForegroundRefresh();};
   w.Deactivated+=delegate{SyncForegroundRefresh();};
   pictureIdle=new DispatcherTimer(DispatcherPriority.Background,w.Dispatcher){Interval=TimeSpan.FromSeconds(30)};
   pictureIdle.Tick+=delegate{ReleaseIdlePicture();};
   w.StateChanged+=delegate{SyncWindowResources();SyncForegroundRefresh();};
   w.IsVisibleChanged+=delegate{if(w.IsVisible)TrackTrayVisibility(false,trayClock.Elapsed);SyncWindowResources();SyncForegroundRefresh();};
   w.Closed+=delegate{if(trayHide!=null)trayHide.Stop();pictureIdle.Stop();liveGeneration++;liveRowsTimer.Stop();foregroundRefresh.Stop();if(startupRefresh!=null)startupRefresh.Stop();statusRefreshRequested=false;};
   SyncWindowResources();SyncForegroundRefresh();
  }
  void SyncForegroundRefresh(){
   // Only full discovery depends on window focus.
   if(!CanRefreshInForeground()){foregroundRefresh.Stop();foregroundRefresh.Interval=ForegroundRefreshInterval;}
   else if(!foregroundRefresh.IsEnabled)foregroundRefresh.Start();
  }
  async Task RefreshInForeground(){
   if(!CanRefreshInForeground()){SyncForegroundRefresh();return;}
   // Other commands are never interrupted. Retry once the operation gate is free.
   if(busy){foregroundRefresh.Interval=TimeSpan.FromSeconds(5);return;}
   foregroundRefresh.Interval=ForegroundRefreshInterval;
   await RefreshProgramStatus(true);
  }
  async Task RefreshProgramStatus(bool foregroundOnly){
   SetBusy(true);
   try{
    await Scan(false);
    if(exiting||page!=1||HoldingRestoreResults||(foregroundOnly&&!CanRefreshInForeground()))return;
    int visit=pageVisit;var rows=history;
    var paths=rows.Select(r=>r.Path).Where(p=>!String.IsNullOrWhiteSpace(p)&&LaunchMonitor.CanObserve(p)).ToArray();
    if(paths.Length==0)return;
    var snapshot=await Task.Run(()=>LiveSnapshot.Read(paths,false));
    if(snapshot==null||exiting||visit!=pageVisit||page!=1||!Object.ReferenceEquals(rows,history)||HoldingRestoreResults||(foregroundOnly&&!CanRefreshInForeground()))return;
    bool changed=false;
    foreach(var row in rows){
     if(!LaunchMonitor.CanObserve(row.Path))continue;
     bool running=snapshot.Running.ContainsKey(row.Path);
     if(!running&&snapshot.UnknownNames.Contains(System.IO.Path.GetFileName(row.Path)))continue;
     changed|=ApplyRestoreStatus(row,running);
    }
    if(changed)HistoryPresentation.ApplyOrder(Get<DataGrid>("RestoreGrid"));
   }catch(Exception ex){System.Diagnostics.Trace.TraceWarning("TrayLeaf status refresh: "+ex.Message);}
   finally{SetBusy(false);}
  }
 }
}
