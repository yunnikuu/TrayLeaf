using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using Microsoft.Win32;
namespace TrayLeaf {
 public class Identity {public int Pid,Session=-1;public bool Service,Critical;public long Started;public string Path;}
 public class AppRow:INotifyPropertyChanged {
  public event PropertyChangedEventHandler PropertyChanged;
  void Change(string n){var h=PropertyChanged;if(h!=null)h(this,new PropertyChangedEventArgs(n));}
  bool selected,admin;string args="",state="",error="";
  public string Error {get{return error;}set{error=value??"";Change("Error");}}
  public bool Selected {get{return selected;}set{selected=value;Change("Selected");}}
  public bool Admin {get{return admin;}set{admin=value;Change("Admin");}}
  public string Args {get{return args;}set{args=value??"";Change("Args");}}
  public string State {get{return state;}set{state=value;Change("State");}}
  string name;public string OriginalName;public string Name {get{return name;}set{name=value;Change("Name");}} public string ProcessName {get;set;}public string Path {get;set;} public string Source {get;set;}
  public int ClosePriority {get;set;} public int HistoryPriority {get;set;} internal string HistoryOriginalSource;
   internal bool ClassificationKnown;public bool Risk {get;set;}public bool Antivirus {get;set;}public bool CanSelect {get{return !Antivirus;}}public string RiskReason {get;set;} public bool ArgsKnown {get;set;}
  internal bool LinkedLaunch,NeedsIdentityRefresh;
  double memoryMB;
  public double MemoryMB {get{return memoryMB;}set{if(memoryMB==value)return;memoryMB=value;Change("MemoryMB");Change("Memory");}}
  public string Memory {get{return MemoryMB>0?MemoryMB.ToString("N0")+" MB":"—";}}
  public string PidText {get{return String.Join(", ",Processes.Select(x=>x.Pid.ToString()).ToArray());}}
  public string Hint {get{return String.IsNullOrEmpty(Path)?"无法读取路径 / PID "+PidText:Path;}}
   public bool Office {get{return OfficePrograms.Matches(ProcessName,Path);}}
  internal int CategoryOrder {get{return Antivirus?3:Risk?2:Office?1:0;}}
  public string RiskText {get{return Antivirus?"杀毒软件":Risk?"系统 / 服务":Office?"办公类":"普通应用";}}
  public ImageSource Icon {get;set;}
  public List<Identity> Processes=new List<Identity>();public long ItemId;string itemStatus;public string ItemStatus {get{return itemStatus;}set{itemStatus=value;Change("CanRestore");}}
  bool? running;
  public bool? Running {get{return running;}set{running=value;Change("Running");Change("CanRestore");}}
  public bool CanRestore {get{if(Running==true||ItemStatus=="launching"||ItemStatus=="launched")return false;return Running==false||ItemStatus=="closed"||ItemStatus=="launchfailed"||ItemStatus=="configured";}}
 }
 public class ProcInfo {public int Id,Parent,Session=-1;public string Name,Path,Command;public long Started;public double Memory;public bool Service,Critical;}
 public class ScanResult {public List<AppRow> Rows=new List<AppRow>();public string Note="";public int Candidates;public bool ServiceClassificationKnown;}
 // This sample is for display only. It never creates closeable identities.
 internal sealed class LiveSnapshot {
  internal sealed class Group {
   internal readonly Dictionary<int,long> Births=new Dictionary<int,long>();
   internal long Bytes;
   internal bool Matches(List<Identity> ids){
    if(Births.Count!=ids.Count)return false;
    foreach(var id in ids){long birth;if(!Births.TryGetValue(id.Pid,out birth)||birth<=0||birth!=id.Started)return false;}
    return true;
   }
  }
  internal readonly Dictionary<string,Group> Running=new Dictionary<string,Group>(StringComparer.OrdinalIgnoreCase);
  internal readonly HashSet<string> UnknownNames=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  internal static LiveSnapshot Read(string[] paths,bool memory){
   var result=new LiveSnapshot();var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   foreach(string path in paths)names.Add(Path.GetFileName(path));
   if(names.Count==0)return result;
   // Reuse the common short-path buffer within a single read, not across threads.
   var scratch=new System.Text.StringBuilder(512);
   Func<int,string,bool> visit=(pid,name)=>{
    if(!names.Contains(name))return false;
    if(String.Equals(name,"windhawk.exe",StringComparison.OrdinalIgnoreCase)&&!ProcessAccess.Interactive(pid,ProcessAccess.CurrentSession))return false;
    long birth,bytes;string path=Native.LiveIdentity(pid,memory,scratch,out birth,out bytes);
    if(String.IsNullOrEmpty(path)){result.UnknownNames.Add(name);return false;}
    Group group;if(!result.Running.TryGetValue(path,out group))result.Running.Add(path,group=new Group());
    group.Births[pid]=birth;
    if(memory)group.Bytes=bytes<0||group.Bytes<0?-1:group.Bytes+bytes;
    return false;
   };
   if(!Native.WalkProcessNames(visit).HasValue){
    // Older Windows builds do not expose SystemBasicProcessInformation.
    result=new LiveSnapshot();
    var processes=Process.GetProcesses();
    try{
     foreach(var p in processes){
      try{
       string name=p.ProcessName;
       visit(p.Id,names.Contains(name)?name:names.Contains(name+".exe")?name+".exe":name+".com");
      }catch(InvalidOperationException){}catch(Win32Exception){return null;}
     }
    }finally{foreach(var p in processes)p.Dispose();}
   }
   return result;
  }
 }
 public static class ProcessService {
  public static bool Elevated {get {using(var id=WindowsIdentity.GetCurrent())return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);}}
  public static List<ProcInfo> Snapshot(out string note) {bool known;return Snapshot(out note,out known);}
  static List<ProcInfo> Snapshot(out string note,out bool serviceKnown) {
   int ownPid;using(var self=Process.GetCurrentProcess())ownPid=self.Id;
   var list=new List<ProcInfo>();string serviceNote="",processNote="";
   var serviceTask=Task.Run(()=>{var ids=new HashSet<int>();try{using(var search=new ManagementObjectSearcher("SELECT ProcessId FROM Win32_Service WHERE ProcessId > 0"))using(var items=search.Get())foreach(ManagementObject m in items)using(m)ids.Add(Convert.ToInt32(m["ProcessId"]));}catch(Exception ex){serviceNote="服务识别受限："+ex.Message;}return ids;});
   // The WMI query already visits all processes. Read session and working set
   // there instead of materializing all threads in a second system snapshot.
   try{
    using(var search=new ManagementObjectSearcher("SELECT ProcessId,ParentProcessId,Name,ExecutablePath,CommandLine,SessionId,WorkingSetSize FROM Win32_Process"))
    using(var items=search.Get())foreach(ManagementObject m in items)using(m){
     int pid=Convert.ToInt32(m["ProcessId"]);if(pid==ownPid)continue;
     object session=m["SessionId"];
     list.Add(new ProcInfo{Id=pid,Parent=Convert.ToInt32(m["ParentProcessId"]),Name=Convert.ToString(m["Name"]),
      Path=Convert.ToString(m["ExecutablePath"]),Command=m["CommandLine"] as string,
      Session=session==null?-1:Convert.ToInt32(session),Memory=Convert.ToUInt64(m["WorkingSetSize"])/1048576.0});
    }
   }catch(Exception ex){
    processNote="进程参数读取受限："+ex.Message;list.Clear();
    foreach(var p in Process.GetProcesses())using(p){
     try{if(p.Id!=ownPid)list.Add(new ProcInfo{Id=p.Id,Name=p.ProcessName+".exe",Path="",Session=p.SessionId,Memory=p.WorkingSet64/1048576.0});}
     catch(InvalidOperationException){}catch(Win32Exception){}
    }
   }
   long sampledBy=DateTime.UtcNow.Ticks;
   var services=serviceTask.GetAwaiter().GetResult();
   Parallel.ForEach(list,new ParallelOptions{MaxDegreeOfParallelism=4},info=>{
    info.Service=services.Contains(info.Id);
    long started;info.Critical=Native.ReadProcessIdentity((uint)info.Id,out started);
    // Use the full-resolution creation time, not the rounded WMI timestamp.
    if(started>0&&started<=sampledBy)info.Started=started;
    if(String.IsNullOrEmpty(info.Path))info.Path=Native.ProcessPath(info.Id);
   });
   serviceKnown=String.IsNullOrEmpty(serviceNote);note=(serviceNote+" "+processNote).Trim();
   return list;
  }
  public static ScanResult Scan(bool all,bool candidates) {return Scan(all,candidates,new string[0]);}
  public static ScanResult Scan(bool all,bool candidates,IEnumerable<string> customPaths) {
   var custom=new HashSet<string>(customPaths,StringComparer.OrdinalIgnoreCase);
   string note;bool serviceKnown;var procs=Snapshot(out note,out serviceKnown);var result=new ScanResult{Note=note,ServiceClassificationKnown=serviceKnown};var exact=new HashSet<int>();var probable=new HashSet<int>();var visible=new HashSet<int>();
   if(!all){visible=Native.VisiblePids();exact=Native.ToolbarPids();Dictionary<uint,List<IntPtr>> owners=null;
    try{using(var key=Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings")){if(key!=null)foreach(string sub in key.GetSubKeyNames())using(var k=key.OpenSubKey(sub)){if(k==null)continue;string path=Native.ExpandKnownFolder(Convert.ToString(k.GetValue("ExecutablePath")));if(String.IsNullOrEmpty(path))continue;var matched=procs.Where(x=>!String.IsNullOrEmpty(x.Path)&&String.Equals(x.Path,path,StringComparison.OrdinalIgnoreCase)).ToList();if(matched.Count==0)continue;Guid guid;bool hasGuid=Guid.TryParse(Convert.ToString(k.GetValue("IconGuid")),out guid);if(hasGuid&&Native.IconRect(IntPtr.Zero,0,guid)){foreach(var x in matched)exact.Add(x.Id);continue;}object uidValue=k.GetValue("UID");foreach(var x in matched){bool confirmed=false;if(uidValue!=null){if(owners==null)owners=Native.WindowOwners();List<IntPtr> windows;if(owners.TryGetValue((uint)x.Id,out windows)){uint uid=Convert.ToUInt32(uidValue);foreach(IntPtr h in windows)if(Native.IconRect(h,uid,Guid.Empty)){confirmed=true;break;}}}if(confirmed)exact.Add(x.Id);else probable.Add(x.Id);}}}}
    catch(Exception ex){result.Note+=" 托盘识别受限："+ex.Message;}
   }
   result.Candidates=probable.Except(exact).Except(visible).Count();
   var filtered=procs.Where(x=>all||custom.Contains(x.Path??"")||visible.Contains(x.Id)||exact.Contains(x.Id)||(candidates&&probable.Contains(x.Id))).ToList();
   foreach(var group in filtered.GroupBy(x=>String.IsNullOrEmpty(x.Path)?"pid:"+x.Id:x.Path,StringComparer.OrdinalIgnoreCase)){
    var list=procs.Where(x=>!String.IsNullOrEmpty(group.First().Path)&&String.Equals(x.Path,group.First().Path,StringComparison.OrdinalIgnoreCase)).ToList();if(list.Count==0)list=group.ToList();
    var main=LaunchProcess(list,new HashSet<int>(group.Select(x=>x.Id)));string name=System.IO.Path.GetFileNameWithoutExtension(main.Name);
    try{if(!String.IsNullOrEmpty(main.Path)&&!main.Path.StartsWith(@"\\")){string desc=FileVersionInfo.GetVersionInfo(main.Path).FileDescription;if(!String.IsNullOrWhiteSpace(desc))name=desc;}}catch{}
    bool antivirus=list.Any(x=>Policy.IsAntivirus(x.Name,x.Path));bool risk=list.Any(x=>Policy.HighRisk(x.Name,x.Service,x.Critical))||antivirus;var row=new AppRow{Name=name,ProcessName=main.Name,Path=main.Path??"",Args=LaunchArguments(main.Path,Policy.Arguments(main.Command)),ArgsKnown=main.Command!=null,Risk=risk,Antivirus=antivirus,RiskReason=antivirus?"杀毒类软件不支持关闭喵":list.Any(x=>x.Critical)?"Windows 标记的关键进程":list.Any(x=>x.Service)?"Windows 服务进程（强制关闭可能中断系统服务）":risk?"系统基础或安全相关进程":"",MemoryMB=list.Sum(x=>x.Memory),Source=custom.Contains(main.Path??"")?"自定义":all?"全部进程":group.Any(x=>exact.Contains(x.Id))?"通知区域":group.Any(x=>visible.Contains(x.Id))?"任务栏窗口":"托盘候选",State="运行中"};
    row.ClassificationKnown=serviceKnown;row.Processes=list.Select(x=>new Identity{Pid=x.Id,Session=x.Session,Service=x.Service,Critical=x.Critical,Started=x.Started,Path=x.Path??""}).ToList();result.Rows.Add(row);
   }
   result.Rows=result.Rows.OrderBy(x=>x.ProcessName,StringComparer.OrdinalIgnoreCase).ToList();return result;
  }
  internal static ProcInfo LaunchProcess(List<ProcInfo> list,HashSet<int> preferred){return list.OrderBy(x=>x.Service?1:0).ThenBy(x=>String.IsNullOrWhiteSpace(x.Command)?1:0).ThenBy(x=>preferred.Contains(x.Id)?0:1).ThenBy(x=>list.Any(p=>p.Id==x.Parent)?1:0).ThenBy(x=>x.Id).First();}
  internal static string LaunchArguments(string path,string args){if(String.Equals(System.IO.Path.GetFileName(path??""),"windhawk.exe",StringComparison.OrdinalIgnoreCase)&&String.Equals((args??"").Trim().Trim('"'),"-service",StringComparison.OrdinalIgnoreCase))return "-tray-only";return args??"";}
  static bool Verify(Process p,Identity expected) {
   if(p.HasExited)return false;
   // Open and pin the process handle before checking identity; keep this object through Kill.
   IntPtr handle=p.Handle;
   if(expected.Started<=0||p.StartTime.ToUniversalTime().Ticks!=expected.Started)throw new InvalidOperationException("PID 身份已变化或启动时间无法核实，已阻止关闭");
   if(!String.IsNullOrEmpty(expected.Path)&&!String.Equals(p.MainModule.FileName,expected.Path,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("进程路径已变化，已阻止关闭");
   return true;
  }
  public static bool Alive(Identity id){using(var h=ProcessAccess.Open(id,false)){return h!=null;}}
  internal static AppRow DesktopPart(AppRow row,int session,bool serviceKnown){
   if(!serviceKnown||session<=0||row.Antivirus||Policy.IsAntivirus(row.ProcessName,row.Path)||Policy.HighRisk(row.ProcessName,false,false))return null;
   if(!row.Processes.Any(x=>x.Service)||row.Processes.Any(x=>x.Critical))return null;
   var desktop=row.Processes.Where(x=>!x.Service&&x.Session==session&&x.Started>0&&String.Equals(x.Path,row.Path,StringComparison.OrdinalIgnoreCase)).ToList();
   if(desktop.Count==0||row.Processes.Any(x=>!x.Service&&x.Session==session&&!desktop.Contains(x)))return null;
   var app=ProgramPresentation.Copy(row);app.Processes=desktop;app.Risk=false;app.RiskReason="服务已保留";return app;
  }
  public static int Graceful(AppRow row){return Graceful(row,2500);}
  internal static int Graceful(AppRow row,int waitMs) {
   // A tray-only application may own hidden top-level windows but no MainWindowHandle.
   // Only post to windows owned by the recorded identities; never send a desktop-wide close.
   bool requested=false;
   foreach(var id in row.Processes)try{using(var handle=ProcessAccess.Open(id,false)){
    if(handle==null)continue;
    Native.EnumWindows(delegate(IntPtr hwnd,IntPtr unused){
     if(Native.Pid(hwnd)==(uint)id.Pid&&!ProcessAccess.Exited(handle,0))
      requested=Native.PostMessage(hwnd,0x0010,IntPtr.Zero,IntPtr.Zero)||requested;
     return true;
    },IntPtr.Zero);
   }}catch(ArgumentException){}
   if(!requested)return row.Processes.Count(Alive);
   var clock=Stopwatch.StartNew();
   while(clock.ElapsedMilliseconds<waitMs){if(!row.Processes.Any(Alive))return 0;Thread.Sleep(50);}
   return row.Processes.Count(Alive);
  }
  internal static void ForceVerifiedApp(AppRow row){
   var errors=new Dictionary<Identity,string>();var denied=new List<Identity>();
   using(var self=Process.GetCurrentProcess())foreach(var id in row.Processes){
    try{
     if(id.Pid<=4||id.Pid==self.Id||id.Service||id.Critical)throw new InvalidOperationException("自动化不会关闭系统、服务或安全程序");
     using(var h=ProcessAccess.Open(id,true)){if(h==null)continue;
      if(!ProcessAccess.Interactive(id.Pid,ProcessAccess.CurrentSession)||!Native.KnownNonCritical(h.DangerousGetHandle()))throw new InvalidOperationException("自动化不会关闭系统、服务或安全程序");
      ProcessAccess.End(h);
     }
    }catch(Exception ex){try{if(!Alive(id))continue;}catch(Exception){}
     errors[id]=ex.Message;var win=ex as Win32Exception;if(win!=null&&win.NativeErrorCode==5)denied.Add(id);}
   }
   // A packaged app can have children with different ACLs. Try normal window close
   // only for verified user-session identities, and reconcile after the parent exits.
   var fallback=ProgramPresentation.Command(row);fallback.Processes=new List<Identity>();
   foreach(var id in denied)try{using(var h=ProcessAccess.Open(id,false)){
    if(h!=null&&ProcessAccess.Interactive(id.Pid,ProcessAccess.CurrentSession)&&Native.KnownNonCritical(h.DangerousGetHandle()))fallback.Processes.Add(id);
   }}catch(Win32Exception){}catch(InvalidOperationException){}
   if(fallback.Processes.Count>0)try{Graceful(fallback);}catch(Win32Exception){}catch(InvalidOperationException){}
   foreach(var id in errors.Keys.ToList())try{if(!Alive(id))errors.Remove(id);}catch(Win32Exception){}catch(InvalidOperationException){}
   // Some helpers finish asynchronously when another instance exits. A denied
   // query must not keep their old error in a successful or partially failed row.
   if(errors.Count!=0&&denied.Count!=0){
    var exited=ProcessAccess.ConfirmDeniedExits(denied.Where(errors.ContainsKey));
    foreach(var id in denied)if(exited.Contains(id.Pid))errors.Remove(id);
   }
   if(errors.Count!=0)throw new IOException(String.Join("; ",errors.Select(e=>"PID "+e.Key.Pid+": "+e.Value)));
  }
  public static void Force(AppRow row) {
   foreach(var id in row.Processes){if(id.Pid<=4||id.Pid==Process.GetCurrentProcess().Id)throw new InvalidOperationException("该系统保留进程或工具自身不能通过此工具结束");try{using(var p=Process.GetProcessById(id.Pid)){if(Verify(p,id)){p.Kill();if(!p.WaitForExit(4000))throw new IOException("结束请求已发送，但进程仍未退出");}}}catch(ArgumentException){}}
  }
  public static HashSet<string> RunningPaths(){
   var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   // No thread or working-set data is needed when checking launch results.
   bool? complete=Native.WalkProcessNames((pid,name)=>{
    AddRunningPath(paths,pid,String.Equals(name,"windhawk.exe",StringComparison.OrdinalIgnoreCase));
    return false;
   });
   if(complete.HasValue)return paths;
   // Never mix a partial snapshot with a fresh one on an older Windows build.
   paths.Clear();
   foreach(var p in Process.GetProcesses())using(p){
    try{AddRunningPath(paths,p.Id,String.Equals(p.ProcessName,"windhawk",StringComparison.OrdinalIgnoreCase));}
    catch(InvalidOperationException){}catch(Win32Exception){}
   }
   return paths;
  }
  static void AddRunningPath(HashSet<string> paths,int pid,bool windhawk){
   if(windhawk&&!ProcessAccess.Interactive(pid,ProcessAccess.CurrentSession))return;
   string path=Native.ProcessPath(pid);
   if(!String.IsNullOrEmpty(path))paths.Add(path);
  }
  public static bool IsRunning(string path){return !String.IsNullOrWhiteSpace(path)&&RunningPaths().Contains(path);}
  public static void Launch(string path,string args,bool admin) {
   if(!System.IO.Path.IsPathRooted(path)||!File.Exists(path))throw new FileNotFoundException("程序路径无效或文件不存在",path);
   if(args!=null&&(args.IndexOf('\0')>=0||args.Length>30000))throw new ArgumentException("启动参数无效或过长");
   args=LaunchArguments(path,args);
   string dir=System.IO.Path.GetDirectoryName(path);
   if(admin){var si=new ProcessStartInfo(path,args??""){UseShellExecute=true,Verb="runas",WorkingDirectory=dir};using(var p=Process.Start(si)){}return;}
   if(!Elevated){using(var p=Process.Start(new ProcessStartInfo(path,args??""){UseShellExecute=!String.Equals(System.IO.Path.GetExtension(path),".exe",StringComparison.OrdinalIgnoreCase),WorkingDirectory=dir})){}return;}
   Exception failure=null;
   var t=new Thread(delegate(){
    object shellWindows=null,desktop=null,document=null,application=null;
    try{
     // Use the desktop's Shell as before. IDispatch avoids building a runtime
     // C# call site on every cold launch. Do not retry a dispatched request.
     shellWindows=Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39")));
     var byRef=new ParameterModifier(5);byRef[0]=byRef[1]=byRef[3]=true;
     desktop=shellWindows.GetType().InvokeMember("FindWindowSW",BindingFlags.InvokeMethod,null,shellWindows,
      new object[]{0,0,8,0,1},new[]{byRef},null,null);
     if(desktop==null)throw new InvalidOperationException("未找到标准权限的桌面 Shell");
     document=desktop.GetType().InvokeMember("Document",BindingFlags.GetProperty,null,desktop,null);
     application=document.GetType().InvokeMember("Application",BindingFlags.GetProperty,null,document,null);
     application.GetType().InvokeMember("ShellExecute",BindingFlags.InvokeMethod,null,application,new object[]{path,args??"",dir,"open",1});
    }catch(TargetInvocationException ex){failure=ex.InnerException??ex;}
    catch(Exception ex){failure=ex;}
    finally{foreach(object o in new[]{application,document,desktop,shellWindows})if(o!=null&&Marshal.IsComObject(o))Marshal.ReleaseComObject(o);}
   });
   t.IsBackground=true;t.SetApartmentState(ApartmentState.STA);t.Start();if(!t.Join(15000))throw new TimeoutException("桌面 Shell 启动请求超时，请先检查程序是否已启动，避免重复执行");if(failure!=null)throw new InvalidOperationException("普通权限启动失败（未回退为管理员启动）："+failure.Message,failure);
  }
 }
}
