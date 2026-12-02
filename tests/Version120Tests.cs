using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using TrayLeaf;

static class Version120Tests {
 static int passed, failed;
 static readonly string A=@"C:\Fixture\Alpha.exe", B=@"C:\Fixture\Beta.exe", C=@"C:\Fixture\Gamma.exe";
 static AppRow Row(string path,string args="",bool chosen=true){return new AppRow{Path=path,ProcessName=Path.GetFileName(path),Name=Path.GetFileNameWithoutExtension(path),Args=args,Selected=chosen};}
 static void ForceFixture(OperationService ops,AppRow row){
   var method=typeof(OperationService).GetMethods(BindingFlags.NonPublic|BindingFlags.Instance).Single(x=>x.Name=="CloseAutomatically");
   method.Invoke(ops,method.GetParameters().Length==2?new object[]{row,true}:new object[]{row});
 }
 static void Check(string name,Action test){try{test();Console.WriteLine("PASS "+name);passed++;}catch(Exception ex){Console.WriteLine("FAIL "+name+": "+(ex.InnerException??ex).Message);failed++;}}
 static void Expect(bool ok,string message){if(!ok)throw new Exception(message);}
 static object Call(object obj,string name,params object[] args){var method=obj.GetType().GetMethods(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).SingleOrDefault(x=>x.Name==name&&x.GetParameters().Length==args.Length);if(method==null)throw new Exception("Missing "+name);return method.Invoke(obj,args);}
 static List<AppRow> Pending(Database db){return (List<AppRow>)Call(new OperationService(db),"PendingHistory");}
 static Database SessionDatabase(string path){var ctor=typeof(Database).GetConstructor(new[]{typeof(string),typeof(bool)});return ctor==null?new Database(path):(Database)ctor.Invoke(new object[]{path,true});}
 static List<AppRow> LastPending(Database db){return (List<AppRow>)Call(new OperationService(db),"LastPendingHistory");}
 static void FinishQueue(Database db,AppRow[] rows,params string[] alreadyRunning){
  var ops=new OperationService(db);if(typeof(OperationService).GetMethods(BindingFlags.Instance|BindingFlags.NonPublic).Any(m=>m.Name=="ResolvePending"&&m.GetParameters().Length==2))Call(ops,"ResolvePending",rows,Running(alreadyRunning));
  else Call(ops,"ResolvePending",(object)rows);
 }
 static AppRow Closed(Database db,AppRow row){var ops=new OperationService(db);long batch=db.Batch(new List<AppRow>{row});row.ItemId=ops.History(batch).Single().ItemId;ops.State(row,"closed","");db.MapClosedForRestore(new[]{row});return row;}
 static HashSet<string> Running(params string[] paths){return new HashSet<string>(paths,StringComparer.OrdinalIgnoreCase);}
 [STAThread] static int Main(string[] args){
  if(args.Length==1&&args[0]=="--trayleaf-no-window-fixture"){System.Threading.Thread.Sleep(45000);return 0;}
  string folder=Path.Combine(args[0],Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
  new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
  using(var db=new Database(Path.Combine(folder,"settings.db"))){
   Check("journal keeps close and restore outcomes independent and survives reopening",()=>{
    var one=Row(A);var two=Row(B);var rows=new List<AppRow>{one,two};
    long close=(long)Call(db,"BeginRun","close","auto","PUBG",rows);
    one.ItemStatus="closed";two.ItemStatus="protected";two.Error="fixture service";Call(db,"FinishRun",close,rows,"");
    long restore=(long)Call(db,"BeginRun","restore","auto","Separate profile",rows);
    one.ItemStatus="started";two.ItemStatus="dispatched";Call(db,"FinishRun",restore,rows,"");
    using(var read=new Database(db.FilePath)){
     var logs=read.Query("select kind,profile from run_log order by id");
     var results=read.Query("select name,result,reason from run_detail order by run,rowid");
     Expect(logs.Count==2&&logs[0][1]=="PUBG"&&logs[1][0]=="restore"&&results[0][1]=="closed"&&results[1][2]=="fixture service"&&results[3][1]=="dispatched","close history was overwritten or skip reason lost");
    }
   });
   Check("office category follows executable identity, never user labels",()=>{
    foreach(string file in new[]{"wps.exe","et.exe","wpp.exe","Photoshop.exe","Adobe Premiere Pro.exe","WINWORD.EXE","soffice.bin"}){
     var r=Row(Path.Combine(@"C:\Fixture",file));r.Name="User alias";Expect(r.RiskText=="办公类",file+" not recognized");
     r.Risk=true;Expect(r.RiskText=="系统 / 服务","risk must take priority");r.Antivirus=true;Expect(r.RiskText=="杀毒软件","security takes priority");
    }
    var other=Row(@"C:\Fixture\Photoshop\PhotoshopUpdater.exe");other.Name="Photoshop";Expect(other.RiskText=="普通应用","false positive");
   });
   Check("office fixture survives default mode, forced mode still rejects protected identities",()=>{
    string exe=Path.GetFullPath(Path.Combine(folder,"Photoshop.exe"));File.Copy(typeof(Version120Tests).Assembly.Location,exe,true);
    using(var p=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe,"--trayleaf-no-window-fixture"){UseShellExecute=false,CreateNoWindow=true})){
     try{var r=Row(exe);var id=new Identity{Pid=p.Id,Started=p.StartTime.ToUniversalTime().Ticks,Path=exe};r.Processes.Add(id);var ops=new OperationService(db);
      Call(ops,"CloseAutomatically",r,false);Expect(r.ItemStatus=="office"&&!p.HasExited,"work app not skipped");
      id.Service=true;Call(ops,"CloseAutomatically",r,true);Expect(r.ItemStatus=="cancelled"&&!p.HasExited,"service protection bypassed");id.Service=false;
      Call(ops,"CloseAutomatically",r,true);Expect(r.ItemStatus=="closed"&&p.HasExited,"consented work-app fixture not closed: "+r.ItemStatus+" "+r.Error);
      var notice=typeof(Controller).GetMethod("AutoCloseNotice",BindingFlags.Static|BindingFlags.NonPublic);
      Expect(((string)notice.Invoke(null,new object[]{2,1,3,2})).Contains("配置中含2个办公类程序 防止关闭后的数据丢失已自动跳过"),"skip count omitted");
     }finally{if(!p.HasExited){p.Kill();p.WaitForExit(3000);}}
    }
   });
   Check("retention boundaries, cascade, permanent beyond 100 and restart",()=>{
    string file=Path.Combine(folder,"retention.db");
    using(var store=new Database(file)){
     var prop=typeof(Database).GetProperty("RunRetentionDays",BindingFlags.Instance|BindingFlags.NonPublic);Expect(prop!=null&&(int)prop.GetValue(store,null)==7,"default must be seven days");
     Closed(store,Row(A));var rows=new List<AppRow>{Row(B)};double[] ds={-.5,-2,-8,-31};Call(store,"SetRunRetention",0);
     foreach(var days in ds){long id=(long)Call(store,"BeginRun","close","auto","Retention",rows);store.Execute("UPDATE run_log SET created=? WHERE id=?",DateTime.Now.AddDays(days).ToString("yyyy-MM-dd HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture),id.ToString());}
     Call(store,"SetRunRetention",30);Expect(store.Query("SELECT id FROM run_log").Count==3,"30-day boundary");
     Call(store,"SetRunRetention",7);Expect(store.Query("SELECT id FROM run_log").Count==2,"7-day boundary");
     Call(store,"SetRunRetention",1);Expect(store.Query("SELECT id FROM run_log").Count==1&&store.Query("SELECT run FROM run_detail").Count==1&&Pending(store).Any(x=>x.Path==A),"1-day boundary or pending restore damaged");
     Call(store,"SetRunRetention",0);for(int i=0;i<105;i++)Call(store,"BeginRun","restore","auto","Forever",rows);
     store.Execute("UPDATE run_log SET created='2000-01-01 00:00:00'");}
    using(var reopened=new Database(file)){Expect(reopened.Query("SELECT count(*) FROM run_log").Single()[0]=="106","permanent must survive restart and count limit");}
   });
   Check("mixed service group selects only verified current-session desktop identities",()=>{
    var row=Row(A);row.Risk=true;var service=new Identity{Pid=100,Path=A,Started=30};var desktop=new Identity{Pid=101,Path=A,Started=31};
    var type=typeof(Identity);type.GetField("Service").SetValue(service,true);type.GetField("Session").SetValue(service,0);type.GetField("Session").SetValue(desktop,1);
    row.Processes.Add(service);row.Processes.Add(desktop);
    var scope=typeof(ProcessService).GetMethod("DesktopPart",BindingFlags.Static|BindingFlags.NonPublic);
    var result=(AppRow)scope.Invoke(null,new object[]{row,1,true});
    Expect(result!=null&&result.Processes.Count==1&&result.Processes[0].Pid==101&&row.Processes.Count==2&&!result.Risk,"mixed group must leave the service untouched");
    Expect(scope.Invoke(null,new object[]{row,1,false})==null,"incomplete service scan must fail closed");
    row.Antivirus=true;Expect(scope.Invoke(null,new object[]{row,1,true})==null,"security protection must apply to the entire group");
   });
   Check("automatic close terminates both verified windowless fixture instances",()=>{
    var children=new List<System.Diagnostics.Process>();string exe=typeof(Version120Tests).Assembly.Location;var row=Row(exe);
    try{for(int i=0;i<2;i++){var p=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe,"--trayleaf-no-window-fixture"){UseShellExecute=false,CreateNoWindow=true});children.Add(p);row.Processes.Add(new Identity{Pid=p.Id,Started=p.StartTime.ToUniversalTime().Ticks,Path=exe});}
     var ops=new OperationService(db);ForceFixture(ops,row);
     Expect(row.ItemStatus=="closed"&&children.All(p=>p.HasExited),"windowless app survived automation");
    }finally{foreach(var p in children){try{if(!p.HasExited){p.Kill();p.WaitForExit(3000);}}finally{p.Dispose();}}}
   });
   Check("one stale instance does not suppress other matching instances",()=>{
    var children=new List<System.Diagnostics.Process>();string exe=typeof(Version120Tests).Assembly.Location;var row=Row(exe);
    try{for(int i=0;i<2;i++){var p=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe,"--trayleaf-no-window-fixture"){UseShellExecute=false,CreateNoWindow=true});children.Add(p);row.Processes.Add(new Identity{Pid=p.Id,Started=p.StartTime.ToUniversalTime().Ticks+(i==0?1000:0),Path=exe});}
     ForceFixture(new OperationService(db),row);Expect(!children[0].HasExited&&children[1].HasExited&&row.ItemStatus=="closefailed"&&row.Error.Contains(children[0].Id.ToString()),"stale identity must survive, verified sibling must exit and failed PID must be reported");
    }finally{foreach(var p in children){try{if(!p.HasExited){p.Kill();p.WaitForExit(3000);}}finally{p.Dispose();}}}
   });
   Check("legacy batches import once without inventing an operation or counting new runs twice",()=>{
    string legacy=Path.Combine(folder,"legacy.db");
    using(var old=new Database(legacy)){Closed(old,Row(A));old.Execute("DROP TABLE run_detail");old.Execute("DROP TABLE run_log");}
    using(var upgraded=new Database(legacy)){
     var old=upgraded.Query("SELECT l.kind,l.origin,d.result FROM run_log l JOIN run_detail d ON d.run=l.id").Single();
     Expect(old[0]=="legacy"&&old[1]=="legacy"&&old[2]=="closed","old batch must be labeled honestly");
     var rows=new List<AppRow>{Row(B)};long id=(long)Call(upgraded,"BeginRun","restore","manual","",rows);
     rows[0].ItemStatus="closed";Call(upgraded,"FinishRun",id,rows,"fixture interruption");
     Expect(upgraded.Query("SELECT result FROM run_detail WHERE run=?",id.ToString()).Single()[0]=="unverified","old close state must not become restore success");
    }
    using(var reopened=new Database(legacy)){Expect(reopened.Query("SELECT id FROM run_log").Count==2,"restart duplicated history");}
   });
   Check("protected and unverified applications remain ineligible",()=>{
    var row=Row(A);row.Processes.Add(new Identity{Pid=12345,Started=123,Path=A});
    row.Risk=true;Expect(!OperationService.CanCloseAutomatically(row),"system or service");row.Risk=false;row.Antivirus=true;Expect(!OperationService.CanCloseAutomatically(row),"security");row.Antivirus=false;row.Processes[0].Started=0;Expect(!OperationService.CanCloseAutomatically(row),"missing identity");
   });
   Check("pending merges separate closes and deduplicates case-insensitively",()=>{
    Closed(db,Row(A,"--old"));Closed(db,Row(B));var latest=Closed(db,Row(A.ToLowerInvariant(),"--new"));
    var pending=Pending(db);Expect(pending.Count==2&&pending.Single(x=>x.Path.Equals(A,StringComparison.OrdinalIgnoreCase)).ItemId==latest.ItemId&&pending[0].Args=="--new","pending should contain the latest Alpha and the original Beta");
   });
   Check("pending choices survive a close and remain beyond ten history batches",()=>{
    var beta=Pending(db).Single(x=>x.Path==B);beta.Selected=false;db.SaveHistoryChoice(beta);
    for(int i=0;i<12;i++)Closed(db,Row(C,i.ToString()));
    var pending=Pending(db);Expect(pending.Count==3&&!pending.Single(x=>x.Path==B).Selected&&pending.First().Args=="11","pending entries must outlive the ten individual history batches");
   });
   Check("partial restore rotates leftovers out of the active list",()=>{
    var ops=new OperationService(db);var alpha=Pending(db).Single(x=>x.Path.Equals(A,StringComparison.OrdinalIgnoreCase));ops.State(alpha,"started","");
    FinishQueue(db,new[]{alpha});Expect(Pending(db).Count==0,"partial restore left rows in the active queue");
    var last=LastPending(db);Expect(last.Count==2&&last.All(x=>!x.Path.Equals(A,StringComparison.OrdinalIgnoreCase))&&last.Single(x=>x.Path==C).Args=="11","incorrect remainder");
   });
   Check("fresh process starts empty; inspecting or reactivating does not clear this session",()=>{
    string path=Path.Combine(folder,"sessions.db");using(var one=SessionDatabase(path)){Closed(one,Row(A));Closed(one,Row(B));using(var inspect=new Database(path)){Expect(Pending(inspect).Count==2,"inspection cleared session");}}
    using(var two=SessionDatabase(path)){Expect(Pending(two).Count==0,"previous process leaked into current pending list");Expect(two.Query("SELECT id FROM batches").Count==2,"lost historical batches");
     Closed(two,Row(C));Expect(Pending(two).Single().Path==C,"new close not isolated");}
   });
   Check("last pending expires only on next nonempty restore; history and profile metadata survive",()=>{
    string path=Path.Combine(folder,"last.db");using(var one=SessionDatabase(path)){
     one.Set("linkProfiles","1");var target=Row(C,"--linked");target.Admin=true;one.SaveAssociation(Row(A),target,true);
     Closed(one,Row(A));Closed(one,Row(C));Closed(one,Row(A));Closed(one,Row(B));Closed(one,Row(@"C:\Fixture\Already.exe"));
     var attempted=Pending(one).Single(x=>x.Path==B);new OperationService(one).State(attempted,"started","");
     FinishQueue(one,new[]{attempted},@"C:\Fixture\Already.exe");Expect(Pending(one).Count==0,"active list not cleared");
     var last=LastPending(one).Single();Expect(last.Path==C&&last.Args=="--linked"&&last.Admin,"duplicate target or lost launch metadata");
     for(int i=0;i<12;i++)Closed(one,Row(B));one.Prune();Expect(LastPending(one).Single().Path==C,"history cap deleted last pending");}
    using(var two=SessionDatabase(path)){Expect(!Pending(two).Any()&&LastPending(two).Single().Path==C,"restart merged or erased explicit remainder");
     FinishQueue(two,new AppRow[0]);Expect(LastPending(two).Count==1,"empty action consumed history");
     var retry=LastPending(two).Single();new OperationService(two).State(retry,"launchfailed","fixture");
     FinishQueue(two,new[]{retry});Expect(!LastPending(two).Any()&&!Pending(two).Any(),"consumed record reappeared");}
   });
   Check("association remains disabled until explicitly enabled and coalesces launch targets",()=>{
    Closed(db,Row(B));Closed(db,Row(C));
    db.SaveAssociation(Row(A),Row(C,"--linked"),true);Expect(!db.LinkedProfilesEnabled,"enabling an association must not turn on linked profiles");
    Closed(db,Row(A));Expect(Pending(db).Any(x=>x.Path==A),"off means the original path");
    db.Set("linkProfiles","1");Closed(db,Row(A));var pending=Pending(db);Expect(pending.Count==2&&pending.All(x=>x.Path!=A)&&pending.Single(x=>x.Path==C).Args=="--linked","linked close replaces the original and deduplicates the target");
   });
   Check("automatic recovery substitutes only matching chosen entries and copies arguments",()=>{
    long id=db.SaveProfile("restore","Fixture",new[]{Row(B,"--keep"),Row(A,"--replace"),Row(@"C:\Fixture\Unchecked.exe","",false)},0);
    var rows=(List<AppRow>)Call(db,"AutomationRestoreRows",id,new[]{A});Expect(rows.Count==2&&rows.Single(x=>x.Path==B).Args=="--keep"&&rows.Single(x=>x.Path==C).Args=="--linked","unrelated entries and linked command arguments must survive");
   });
   Check("automation fires once per observed start and last exit",()=>{
    var type=typeof(AppRow).Assembly.GetType("TrayLeaf.AutomationCycle",true);var cycle=Activator.CreateInstance(type,true);
    foreach(var sample in new[]{false,true,true,true,false,false,false}){var observed=Call(cycle,"Observe",sample).ToString();trace.Add(observed);}
    Expect(String.Join(",",trace)=="None,None,Close,None,None,Restore,None","expected one debounced close and restore");
   });
   Check("automation does not act on programs already running when enabled",()=>{
    var cycle=Activator.CreateInstance(typeof(AppRow).Assembly.GetType("TrayLeaf.AutomationCycle",true),true);
    foreach(bool sample in new[]{true,true,false,false})Expect(Call(cycle,"Observe",sample).ToString()=="None","initial running processes do not start a cycle");
   });
   Check("appearance preserves image preference while switching to gradient and glass",()=>{
    Window w;using(var stream=typeof(AppRow).Assembly.GetManifestResourceStream("TrayLeaf.MainWindow.xaml"))w=(Window)XamlReader.Load(stream);
    var controller=new Controller(Application.Current,w,db,true);Call(controller,"SetupModern");Call(controller,"Setup100");
    try{
     var styles=(ComboBox)w.FindName("WindowStyleInput");var gradient=(StackPanel)w.FindName("GradientOptions");
     ((TextBox)w.FindName("BackgroundPath")).Text=@"C:\Fixture\stored.png";((ComboBox)w.FindName("WindowTintInput")).SelectedIndex=1;
     styles.SelectedIndex=2;Expect(styles.IsEnabled&&gradient.Visibility==Visibility.Visible&&w.Resources["Canvas"] is LinearGradientBrush,"image and tint must not lock gradient");
     styles.SelectedIndex=1;Expect(styles.IsEnabled&&NativeBackdrop.Enabled(w)&&((Image)w.FindName("BackgroundImage")).Visibility==Visibility.Collapsed,"glass uses its own background");
     styles.SelectedIndex=0;Expect(((TextBox)w.FindName("BackgroundPath")).Text.EndsWith("stored.png")&&((Image)w.FindName("BackgroundImage")).Visibility==Visibility.Visible,"default restores existing image settings");
    }finally{w.Close();}
   });
  }
  CheckAutomationPage(folder);
  Console.WriteLine("RESULT "+passed+" passed "+failed+" failed");return failed==0?0:1;
 }
 static T Find<T>(Window w,string name) where T:DependencyObject {return w.FindName(name) as T;}
 static bool Under(DependencyObject element,DependencyObject parent){
  if(parent==null)return false;
  while(element!=null){if(Object.ReferenceEquals(element,parent))return true;element=LogicalTreeHelper.GetParent(element);}return false;
 }
 static void PumpUi(Window w,int ms){var frame=new System.Windows.Threading.DispatcherFrame();var stop=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(ms)};stop.Tick+=delegate{stop.Stop();frame.Continue=false;};stop.Start();System.Windows.Threading.Dispatcher.PushFrame(frame);w.UpdateLayout();}
 static void Click(Button button){Expect(button!=null,"missing standalone automation navigation button");button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
 static void CheckAutomationPage(string folder){
  Window w;using(var stream=typeof(AppRow).Assembly.GetManifestResourceStream("TrayLeaf.MainWindow.xaml"))w=(Window)XamlReader.Load(stream);
  using(var db=new Database(Path.Combine(folder,"automation-page.db"))){
   var controller=new Controller(Application.Current,w,db,true);
   long close=db.SaveProfile("close","Close fixture",new[]{Row(B)},0);
   long restore=db.SaveProfile("restore","Restore fixture",new[]{Row(C)},0);
   db.Set("automationProfile:close",close.ToString());db.Set("automationProfile:restore",restore.ToString());db.Set("automationTrigger:"+A,"1");
   try{
    Call(controller,"SetupModern");Call(controller,"Setup100");Call(controller,"SetupAutomation");UiLanguage.Apply(w);
    var automation=Find<Button>(w,"NavAutomation");var panel=Find<FrameworkElement>(w,"AutomationPanel");var settings=Find<Grid>(w,"SettingsHost");
    var linked=(Button)typeof(Controller).GetField("navAssociation",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(controller);
    var links=(Grid)typeof(Controller).GetField("associationPanel",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(controller);
    Check("restore page clears immediately; the separate remainder is replaced on the next restore",()=>{
     var context=System.Threading.SynchronizationContext.Current;System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(w.Dispatcher));
     var ops=new OperationService(db);controller.restoreOperation=(r,running)=>{string result=r.Path==C?"launchfailed":"started";ops.State(r,result,result=="launchfailed"?"fixture":"");r.Running=result=="started";return OperationService.StateText(result);};
     controller.verifyRestored=(r,o)=>System.Threading.Tasks.Task.FromResult(0);
     Action<System.Threading.Tasks.Task> wait=t=>{var timer=System.Diagnostics.Stopwatch.StartNew();while(!t.IsCompleted&&timer.Elapsed.TotalSeconds<20)PumpUi(w,12);Expect(t.IsCompleted,"restore timed out");t.GetAwaiter().GetResult();};
     try{
      Closed(db,Row(A));Closed(db,Row(B,"--keep"));Closed(db,Row(C));Call(controller,"ReloadHistory",0L);var grid=Find<DataGrid>(w,"RestoreGrid");var combo=Find<ComboBox>(w,"BatchCombo");
      grid.Items.Cast<AppRow>().Single(x=>x.Path==B).Selected=false;
      wait((System.Threading.Tasks.Task)Call(controller,"RestoreCore"));Expect(grid.Items.Count==0&&((BatchInfo)combo.SelectedItem).Id==0,"old list remained visible after partial restore");
      var special=combo.Items.Cast<BatchInfo>().Single(x=>x.Id<0);Expect(special.ToString()=="上次待恢复 · 2 项","missing count or label");
      Call(controller,"ReloadHistory",special.Id);Expect(grid.Items.Cast<AppRow>().Any(x=>x.Path==B&&x.Args=="--keep")&&grid.Items.Cast<AppRow>().Any(x=>x.Path==C&&x.CanRestore),"could not reopen remainder");
      string d=@"C:\Fixture\Delta.exe",e=@"C:\Fixture\Echo.exe";Closed(db,Row(d));Closed(db,Row(e));
      wait((System.Threading.Tasks.Task)Call(controller,"RestoreRows",new List<AppRow>{Pending(db).Single(x=>x.Path==d)},true));
      Expect(grid.Items.Count==0&&LastPending(db).Single().Path==e,"automated restore merged the expired snapshot");
      Call(controller,"ReloadHistory",special.Id);grid.Items.Cast<AppRow>().Single().Selected=true;
      wait((System.Threading.Tasks.Task)Call(controller,"RestoreCore"));Expect(grid.Items.Count==0&&!combo.Items.Cast<BatchInfo>().Any(x=>x.Id<0)&&combo.Items.Cast<BatchInfo>().Any(x=>x.Id>0),"consumed entry not deleted or normal history lost");
     }finally{controller.restoreOperation=null;controller.verifyRestored=null;System.Threading.SynchronizationContext.SetSynchronizationContext(context);}
    });
    Check("inline history: two compact lanes, latest first, sidebar and back remain usable",()=>{
     var host=Find<Grid>(w,"RunHistoryPanel");Expect(host!=null,"history uses a blocking window");
     Click(automation);var button=Find<Button>(w,"AutomationHistory");Expect(button.VerticalAlignment==VerticalAlignment.Center,"history entry stretches");
     var rows=new List<AppRow>{Row(A),Row(B)};long id=(long)Call(db,"BeginRun","close","auto","Fixture profile",rows);
     rows[0].ItemStatus="closed";rows[1].ItemStatus="closefailed";rows[1].Error="Fixture failure";Call(db,"FinishRun",id,rows,"");
     long newer=(long)Call(db,"BeginRun","close","auto","Newer",rows);long restored=(long)Call(db,"BeginRun","restore","auto","Restore",rows);
     Click(button);var index=Find<StackPanel>(w,"RunIndex");var columns=index.Children.OfType<Grid>().SingleOrDefault();
     Expect(host.Visibility==Visibility.Visible&&columns!=null&&columns.ColumnDefinitions.Count==2&&Application.Current.Windows.OfType<Window>().All(q=>q==w||!q.IsVisible),"expected two inline history columns");
     var lanes=columns.Children.OfType<StackPanel>().ToList();var first=Nodes(lanes[0]).OfType<Button>().ToList();
     Expect(Grid.GetColumn(lanes[0])==0&&Grid.GetColumn(lanes[1])==1&&((StackPanel)first[0].Parent).Orientation==Orientation.Vertical&&Object.Equals(first[0].Tag,newer)&&Nodes(lanes[1]).OfType<Button>().Any(b=>Object.Equals(b.Tag,restored)),"wrong lane or order");
     Expect(Grid.GetColumn(Find<Button>(w,"RunHistoryBack"))==0&&Grid.GetColumn(Find<WrapPanel>(w,"RunHistoryActions"))==1,"back must be on the left");
     Click(first.First(b=>Object.Equals(b.Tag,id)));var grid=Find<DataGrid>(w,"RunDetailGrid");var row=grid.Items.OfType<AppRow>().First();
     Expect(grid.IsReadOnly&&grid.Columns.Count==2&&row.Path==B&&row.Icon!=null&&row.State=="关闭失败"&&row.Error=="Fixture failure","missing status, path, icon or failure reason");
     Click(Find<Button>(w,"RunHistoryBack"));Expect(index.Visibility==Visibility.Visible,"back did not reopen index");
     Click(first.First(b=>Object.Equals(b.Tag,id)));Click(linked);Expect(host.Visibility==Visibility.Collapsed&&links.Visibility==Visibility.Visible,"sidebar did not navigate from detail");
     Click(automation);Click(button);Click(Find<Button>(w,"RunHistoryBack"));Expect(panel.Visibility==Visibility.Visible&&host.Visibility==Visibility.Collapsed,"back did not return to Automation");
    });
    Check("manual and legacy records remain accessible, labels localize in three languages",()=>{
     var host=Find<Grid>(w,"RunHistoryPanel");Expect(host!=null,"missing history page");Click(automation);
     var rows=new List<AppRow>{Row(A)};long manual=(long)Call(db,"BeginRun","close","manual","Manual fixture",rows);
     long legacy=(long)Call(db,"BeginRun","legacy","legacy","",rows);
     Click(Find<Button>(w,"AutomationHistory"));
     var tools=Find<StackPanel>(w,"RunHistoryTools");var index=Find<StackPanel>(w,"RunIndex");
     Click(tools.Children.OfType<Button>().First(b=>Convert.ToString(b.Content)=="手动记录"));
     Expect(Nodes(index).OfType<Button>().Any(b=>Object.Equals(b.Tag,manual)),"manual close unavailable");
     Click(Find<Button>(w,"RunHistoryBack"));Click(tools.Children.OfType<Button>().First(b=>Convert.ToString(b.Content)=="旧版记录"));
     Click(Nodes(index).OfType<Button>().First(b=>Object.Equals(b.Tag,legacy)));
     Expect(Find<TextBlock>(w,"RunDetailNote").Text.Contains("无法还原"),"legacy ambiguity lost");
     Click(Find<Button>(w,"RunHistoryBack"));Click(Find<Button>(w,"RunHistoryBack"));
     try{UiLanguage.Set("en");
      Expect(Nodes(index).OfType<TextBlock>().Any(b=>b.Text=="Close history")&&Convert.ToString(Find<Button>(w,"GradientDropper").Content)=="Pick from screen","English labels");
      UiLanguage.Set("zh-Hant");Expect(Nodes(index).OfType<TextBlock>().Any(b=>b.Text=="關閉記錄")&&Convert.ToString(Find<Button>(w,"GradientDropper").Content)=="螢幕取色","Traditional Chinese labels");}
     finally{UiLanguage.Set("zh-Hans");Click(automation);}
    });
    Check("history columns page independently and retention selection applies immediately",()=>{
     var combo=Find<ComboBox>(w,"RunRetention");Expect(combo!=null&&combo.SelectedIndex==1,"default retention control");
     Click(automation);Click(Find<Button>(w,"AutomationHistory"));
     combo.SelectedIndex=3;Expect(db.Get("runRetentionDays","")=="0","permanent selection not persisted");
     long old=(long)Call(db,"BeginRun","close","auto","Old page",new List<AppRow>{Row(A)});
     for(int i=0;i<21;i++)Call(db,"BeginRun","close","auto","Page "+i,new List<AppRow>{Row(A)});
     Click(Find<Button>(w,"RunHistoryBack"));Click(Find<Button>(w,"AutomationHistory"));
     var index=Find<StackPanel>(w,"RunIndex");var grid=index.Children.OfType<Grid>().Single();var left=(StackPanel)grid.Children[0];var right=(StackPanel)grid.Children[1];
     var restoreIds=Nodes(right).OfType<Button>().Where(b=>b.Tag is long).Select(b=>(long)b.Tag).ToArray();
     Expect(Nodes(left).OfType<Button>().Count(b=>b.Tag is long)==20,"page must be bounded");
     Click(Nodes(left).OfType<Button>().First(b=>Convert.ToString(b.Content)=="下一页"));grid=index.Children.OfType<Grid>().Single();
     Expect(Nodes(grid.Children[0]).OfType<Button>().Any(b=>Object.Equals(b.Tag,old))&&restoreIds.SequenceEqual(Nodes(grid.Children[1]).OfType<Button>().Where(b=>b.Tag is long).Select(b=>(long)b.Tag)),"columns cannot page independently");
     db.Execute("UPDATE run_log SET created='2000-01-01 00:00:00' WHERE id=?",old.ToString());combo.SelectedIndex=0;
     Expect(db.Query("SELECT 1 FROM run_log WHERE id=?",old.ToString()).Count==0&&db.Get("runRetentionDays","")=="1","shortening retention must prune now");
     combo.SelectedIndex=1;Click(automation);
    });
    Check("HSV palette keeps inactive stop, supports black, white and hue changes",()=>{
     var hue=Find<Slider>(w,"GradientHue");Expect(hue!=null&&Find<Button>(w,"GradientDropper")!=null,"no palette/eyedropper");
     var end=Find<TextBox>(w,"GradientEnd");string prior=Find<TextBox>(w,"GradientStart").Text;
     Click(Find<Button>(w,"GradientEndPick"));hue.Value=120;Call(controller,"SetPalettePoint",1.0,1.0);Expect(end.Text=="#00FF00","hue did not select green");
     Call(controller,"SetPalettePoint",1.0,0.0);Expect(end.Text=="#000000","black corner");
     Call(controller,"SetPalettePoint",0.0,1.0);Expect(end.Text=="#FFFFFF"&&prior==Find<TextBox>(w,"GradientStart").Text,"white corner or inactive stop");
     Click(Find<Button>(w,"GradientEndPick"));
    });
    Check("eyedropper samples a known desktop pixel and Escape leaves no selection",()=>{
     var picker=typeof(Controller).Assembly.GetType("TrayLeaf.ScreenPixelPicker");Expect(picker!=null,"no screen picker");
     var expected=Color.FromRgb(53,139,76);var patch=new Window{Width=150,Height=110,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
      WindowStartupLocation=WindowStartupLocation.CenterScreen,Background=new SolidColorBrush(expected),Topmost=true,ShowInTaskbar=false};
     try{
      patch.Show();patch.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(delegate{}));
      var point=patch.PointToScreen(new Point(70,50));var sample=new System.Drawing.Point((int)point.X,(int)point.Y);
      for(int k=0;k<20;k++){
       if(Object.Equals(expected,picker.GetMethod("ReadPixel",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{sample})))break;
       patch.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(delegate{}));System.Threading.Thread.Sleep(25);
      }
      var actual=picker.GetMethod("ReadPixel",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{sample});
      Expect(Object.Equals(expected,actual),"fixture not visible before sampling: "+actual+" @"+sample);
      foreach(bool cancel in new[]{false,true}){
       bool exercised=false;using(var timer=new System.Windows.Forms.Timer{Interval=120}){
        timer.Tick+=delegate{var layer=System.Windows.Forms.Application.OpenForms.Cast<System.Windows.Forms.Form>().FirstOrDefault(f=>f.GetType()==picker);if(layer==null)return;timer.Stop();
         try{if(cancel){var msg=new System.Windows.Forms.Message();Call(layer,"ProcessCmdKey",msg,System.Windows.Forms.Keys.Escape);}
          else Call(layer,"HandleRelease",System.Windows.Forms.MouseButtons.Left,sample);exercised=true;}
         finally{if(!exercised)layer.Close();}
        };timer.Start();
        var result=(Color?)picker.GetMethod("Pick",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{patch});
        Expect(exercised&&(cancel?!result.HasValue:result==expected),"pixel or cancellation mismatch: "+result);
       }
       Expect(!System.Windows.Forms.Application.OpenForms.Cast<System.Windows.Forms.Form>().Any(f=>f.GetType()==picker),"overlay leaked");
      }
     }finally{patch.Close();}
    });
    Check("force toggle requires first timed consent, re-prompts without delay, cancel never enables",()=>{
     var toggle=Find<CheckBox>(w,"AutoForceInput");Expect(toggle!=null&&toggle.IsChecked!=true,"force must default off");
     foreach(int round in new[]{0,1,2,3}){
      bool initiallyEnabled=false,found=false,tooSoon=false;var watch=System.Diagnostics.Stopwatch.StartNew();
      var poll=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(70)};
      poll.Tick+=delegate{
       var d=Application.Current.Windows.OfType<Window>().FirstOrDefault(x=>x!=w&&x.Title=="强制关闭所选进程");if(d==null)return;
       var yes=Nodes(d).OfType<Button>().FirstOrDefault(b=>Convert.ToString(b.Content).StartsWith("同意"));
       if(yes==null||watch.Elapsed.TotalSeconds>9){poll.Stop();d.Close();return;}
       if(!found){initiallyEnabled=yes.IsEnabled;found=true;}
       if(round==1&&!yes.IsEnabled)return;
       if(round==1)tooSoon=watch.Elapsed.TotalSeconds<5;
       poll.Stop();if(round==0||round==2)d.Close();else Click(yes);
      };poll.Start();try{toggle.IsChecked=true;w.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(delegate{}));}finally{poll.Stop();}
      Expect(found&&initiallyEnabled==(round>=2)&&!tooSoon,"unexpected consent timing in round "+round);
      Expect((toggle.IsChecked==true)==(round==1||round==3)&&db.Get("automationForce","0")==((round==1||round==3)?"1":"0"),"consent not reflected in preference");
      if(toggle.IsChecked==true)toggle.IsChecked=false;
     }
    });
    Check("dismissed consent shows the actual off rail and thumb; consent text scales",()=>{
     var toggle=Find<CheckBox>(w,"AutoForceInput");Click(automation);
     w.ShowInTaskbar=false;w.ShowActivated=false;w.Show();w.UpdateLayout();toggle.ApplyTemplate();
     bool pendingOff=false,legible=false;var oldFont=w.FontSize;w.FontSize=16;
     var poll=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(125)};
     poll.Tick+=delegate{var d=Application.Current.Windows.OfType<Window>().FirstOrDefault(q=>q!=w&&q.Title=="强制关闭所选进程");if(d==null)return;
      poll.Stop();pendingOff=toggle.IsChecked==false;var body=Nodes(d).OfType<TextBlock>().First(t=>t.Text.Contains("开启本选项"));
      legible=body.FontSize>=w.FontSize*1.15&&body.TextWrapping==TextWrapping.Wrap;d.Close();};
     poll.Start();try{toggle.IsChecked=true;PumpUi(w,450);}finally{poll.Stop();w.FontSize=oldFont;}
     var thumb=(Border)toggle.Template.FindName("Knob",toggle);var rail=(Border)toggle.Template.FindName("Rail",toggle);
     var x=thumb.TranslatePoint(new Point(0,0),rail).X;Console.WriteLine("METRIC consent pendingOff="+pendingOff+" thumbX="+x+" largeBody="+legible);
     Expect(toggle.IsChecked==false&&x<8&&Object.Equals(rail.Background,w.Resources["Line"])&&pendingOff&&legible,"dismissal left a mismatched visual state or small text");
     w.Hide();
    });
    Check("one automation backing covers the title, actions and notifications without changing their opacity",()=>{
     Click(automation);var card=Find<Border>(w,"AutomationSurface");Expect(card!=null,"no backing behind automation text");
     foreach(string n in new[]{"AutomationHeading","AutomationInput","AutoForceInput","AutomationHistory","AutomationTriggers","AutomationCloseProfile","AutomationRestoreProfile","AutomationNotifyCloseInput","AutomationNotifyRestoreInput"})
      Expect(Under(w.FindName(n) as DependencyObject,card),"outside backing: "+n);
     var header=Find<FrameworkElement>(w,"SharedPageHeading");Expect(header.Visibility==Visibility.Collapsed&&card.Opacity==1&&card.Padding.Left>=12&&card.CornerRadius.TopLeft>0,"duplicated title, dimmed controls or no inset");
     Click(Find<Button>(w,"AutomationHistory"));Expect(header.Visibility==Visibility.Visible&&panel.Visibility==Visibility.Collapsed,"history header missing");Click(Find<Button>(w,"RunHistoryBack"));
     Call(controller,"Navigate",1);Expect(panel.Visibility==Visibility.Collapsed&&header.Visibility==Visibility.Visible,"backing leaked to another page");Click(automation);
    });
    Check("automation backing follows light/dark, glass and adjustable panels; captions stay readable",()=>{
     var card=Find<Border>(w,"AutomationSurface");Expect(card!=null,"no automation surface");var styles=Find<ComboBox>(w,"WindowStyleInput");var modes=Find<ComboBox>(w,"ThemeInput");var slider=Find<Slider>(w,"PanelTransparency");
     int mode=modes.SelectedIndex,style=styles.SelectedIndex;double level=slider.Value;
     Func<Color> surface=()=>((SolidColorBrush)card.Background).Color;
     var picture=Find<Image>(w,"BackgroundImage");var oldPicture=picture.Source;var photoOpacity=Find<Slider>(w,"BackgroundOpacity");double savedOpacity=photoOpacity.Value;
     try{slider.Value=12;photoOpacity.Value=.8;picture.Source=new DrawingImage(new GeometryDrawing(Brushes.Gray,null,new RectangleGeometry(new Rect(0,0,4,4))));
      foreach(int theme in new[]{0,1})foreach(int styleIndex in new[]{0,1,2}){
      modes.SelectedIndex=theme;styles.SelectedIndex=styleIndex;Call(controller,"PreviewAppearance");Color fill=surface(),ink=((SolidColorBrush)w.Resources["AutomationCaption"]).Color;Expect(fill.A>0&&fill.A<230,"panel must remain translucent");
      var extreme=theme==0?Colors.Black:Colors.White;Color composite=ThemeManager.Blend(fill,extreme,fill.A/255.0);
      double ratio=(double)typeof(Controller).GetMethod("Contrast",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{ink,composite});
      Console.WriteLine("METRIC surface theme="+theme+" style="+styleIndex+" alpha="+fill.A+" contrast="+ratio.ToString("F2",System.Globalization.CultureInfo.InvariantCulture));Expect(ratio>=4.5,"low caption contrast");
     }
     styles.SelectedIndex=2;slider.Value=100;Expect(surface().A==0,"transparency setting ignored");slider.Value=0;Expect(surface().A==255,"opaque endpoint ignored");}
     finally{picture.Source=oldPicture;photoOpacity.Value=savedOpacity;slider.Value=level;styles.SelectedIndex=style;modes.SelectedIndex=mode;Call(controller,"PreviewAppearance");}
    });
    Check("automation follows linked launch in the main sidebar",()=>{
     var sidebar=Find<Button>(w,"NavRestore").Parent as StackPanel;
     Expect(automation!=null&&sidebar!=null&&sidebar.Children.IndexOf(linked)+1==sidebar.Children.IndexOf(automation)&&sidebar.Children.IndexOf(automation)<sidebar.Children.IndexOf(Find<Button>(w,"NavSettings")),"main sidebar must place Automation immediately after Linked launch and before Settings");
    });
    Check("automation controls and notices are not in Settings",()=>{
     Expect(panel!=null&&Object.ReferenceEquals(panel.Parent,settings.Parent),"Automation must be a full main page, not a Settings subsection");
     foreach(string name in new[]{"AutomationInput","AutomationTriggers","AutomationPickButton","AutomationBrowseButton","AutomationCloseProfile","AutomationRestoreProfile","AutomationNotifyCloseInput","AutomationNotifyRestoreInput"})
      Expect(Under(Find<DependencyObject>(w,name),panel)&&!Under(Find<DependencyObject>(w,name),settings),name+" must belong to Automation only");
     Expect(Under(Find<CheckBox>(w,"LinkProfilesInput"),settings)&&Under(Find<CheckBox>(w,"NotifyOperationsInput"),settings),"linked profiles and manual notification settings must stay where they were");
    });
    Check("automation click opens and highlights only its own page",()=>{
     Click(linked);Expect(links.Visibility==Visibility.Visible,"linked page should still open");
     Click(automation);Expect(panel.Visibility==Visibility.Visible&&links.Visibility==Visibility.Collapsed&&settings.Visibility==Visibility.Collapsed&&Find<Grid>(w,"CurrentPanel").Visibility==Visibility.Collapsed,"Automation should replace the other main pages");
     Expect(Find<TextBlock>(w,"PageTitle").Text=="自动化"&&Find<TextBlock>(w,"PageSubtitle").Visibility==Visibility.Collapsed&&Object.Equals(automation.BorderBrush,w.Resources["Accent"])&&!Object.Equals(linked.BorderBrush,w.Resources["Accent"]),"only Automation should have the selected accent and page title");
     Call(controller,"Status","test status");Expect(Find<Border>(w,"StatusBar").Visibility==Visibility.Collapsed,"operation footer must not appear on Automation");
     Call(controller,"Navigate",2);Expect(settings.Visibility==Visibility.Visible&&panel.Visibility==Visibility.Collapsed&&Find<TextBlock>(w,"PageSubtitle").Visibility==Visibility.Visible&&!Object.Equals(automation.BorderBrush,w.Resources["Accent"]),"Settings must replace Automation without a stale selection");
    });
    Check("automation page uses the existing profile, trigger and notification preferences",()=>{
     Click(automation);var enable=Find<CheckBox>(w,"AutomationInput");var closeNotice=Find<CheckBox>(w,"AutomationNotifyCloseInput");var restoreNotice=Find<CheckBox>(w,"AutomationNotifyRestoreInput");
     Expect(enable.IsChecked==false&&closeNotice.IsChecked==true&&restoreNotice.IsChecked==true&&Find<CheckBox>(w,"NotifyOperationsInput").IsChecked==false,"moving the controls must keep independent defaults");
     Expect(((SavedSet)Find<ComboBox>(w,"AutomationCloseProfile").SelectedItem).Id==close&&((SavedSet)Find<ComboBox>(w,"AutomationRestoreProfile").SelectedItem).Id==restore&&Find<StackPanel>(w,"AutomationTriggers").Children.Count==1,"existing selections and monitored app must load on this page");
     enable.IsChecked=true;closeNotice.IsChecked=false;Call(controller,"Navigate",0);Click(automation);
     Expect(db.Get("automationEnabled","")=="1"&&db.Get("automationNotifyClose","")=="0"&&restoreNotice.IsChecked==true&&enable.IsChecked==true&&closeNotice.IsChecked==false,"edits must apply immediately and survive navigation without resetting other options");
    });
    Check("gradient transparency is live, independent and saved",()=>{
     var slider=Find<Slider>(w,"GradientTransparency");Expect(slider!=null,"missing gradient transparency slider");
     var styles=Find<ComboBox>(w,"WindowStyleInput");var photo=Find<Slider>(w,"BackgroundOpacity");double photoValue=photo.Value;
     styles.SelectedIndex=2;slider.Value=35;var brush=(LinearGradientBrush)w.Resources["Canvas"];
     Expect(brush.GradientStops.All(s=>s.Color.A==166)&&photo.Value==photoValue&&w.Opacity==1,"only the gradient should change alpha");
     Call(controller,"SaveModern");styles.SelectedIndex=0;styles.SelectedIndex=2;
     Expect(db.Get("gradientTransparency","")=="35"&&slider.Value==35,"gradient preference lost");
    });
    Check("gradient uses a visible light tint, quieter dark stops and readable labels",()=>{
     var styles=Find<ComboBox>(w,"WindowStyleInput");var modes=Find<ComboBox>(w,"ThemeInput");
     var a=Find<TextBox>(w,"GradientStart");var b=Find<TextBox>(w,"GradientEnd");var priorA=a.Text;var priorB=b.Text;
     try{
      styles.SelectedIndex=2;a.Text="#182433";b.Text="#314D64";modes.SelectedIndex=0;
      var stops=((LinearGradientBrush)w.Resources["Canvas"]).GradientStops;Color left=stops[0].Color,right=stops[1].Color;
      Expect(right.B-left.B>=6&&left.R>=175,"default light gradient is indistinguishable or too strong: "+left+" / "+right);
      modes.SelectedIndex=1;stops=((LinearGradientBrush)w.Resources["Canvas"]).GradientStops;
      Expect(stops[1].Color.B<70&&stops[1].Color.B>=55,"dark gradient should be slightly less pronounced");
      foreach(int mode in new[]{0,1}){modes.SelectedIndex=mode;a.Text="#FF1040";b.Text="#2040FF";
       foreach(var s in ((LinearGradientBrush)w.Resources["Canvas"]).GradientStops)foreach(string key in new[]{"Text","Muted"}){
        var m=typeof(Controller).GetMethod("Contrast",BindingFlags.Static|BindingFlags.NonPublic);
        Expect((double)m.Invoke(null,new object[]{s.Color,((SolidColorBrush)w.Resources[key]).Color})>=4.5,"contrast regression");}}
     }finally{a.Text=priorA;b.Text=priorB;}
    });
    Check("photo and gradient panels are less transparent without changing user alpha or glass",()=>{
     var styles=Find<ComboBox>(w,"WindowStyleInput");var opacity=Find<Slider>(w,"BackgroundOpacity");var trans=Find<Slider>(w,"GradientTransparency");
     double saved=trans.Value;styles.SelectedIndex=2;
     Func<byte> surface=()=>((SolidColorBrush)w.Resources["Surface"]).Color.A;
     Expect(surface()>=220&&surface()<=235&&trans.Value==saved,"gradient card alpha");
     var photo=Find<Image>(w,"BackgroundImage");var old=photo.Source;double prev=opacity.Value;
     try{styles.SelectedIndex=0;photo.Source=new DrawingImage(new GeometryDrawing(Brushes.Gray,null,new RectangleGeometry(new Rect(0,0,2,2))));opacity.Value=.73;Call(controller,"PreviewAppearance");
      Expect(surface()>=220&&surface()<=235&&Math.Abs(photo.Opacity-.73)<.001,"photo card or image opacity changed");
      styles.SelectedIndex=1;Expect(surface()==78,"glass should not change");
     }finally{photo.Source=old;opacity.Value=prev;styles.SelectedIndex=2;}
    });
    Check("palette motion updates stops without rebuilding theme resources",()=>{
     var styles=Find<ComboBox>(w,"WindowStyleInput");styles.SelectedIndex=2;var start=Find<TextBox>(w,"GradientStart");var end=Find<TextBox>(w,"GradientEnd");
     string other=end.Text;w.ShowInTaskbar=false;w.ShowActivated=false;w.Show();Call(controller,"Navigate",2);Click(Find<Button>(w,"GradientStartPick"));Find<Grid>(w,"GradientField").BringIntoView();PumpUi(w,100);int resets=0,replacements=0;var clock=System.Diagnostics.Stopwatch.StartNew();
     for(int i=0;i<128;i++){object ink=w.Resources["Text"],ramp=w.Resources["Canvas"];Call(controller,"SetPalettePoint",i/127.0,.70);
      if(!Object.ReferenceEquals(ink,w.Resources["Text"]))resets++;if(!Object.ReferenceEquals(ramp,w.Resources["Canvas"]))replacements++;}
     clock.Stop();Console.WriteLine("METRIC palette128 elapsedMs="+clock.Elapsed.TotalMilliseconds.ToString("F1",System.Globalization.CultureInfo.InvariantCulture)+" themeResets="+resets+" brushReplacements="+replacements);
     Click(Find<Button>(w,"GradientStartPick"));Expect(resets==0&&replacements==0&&end.Text==other,"palette rebuilt unrelated resources or changed the inactive stop");
    });
    Check("queued drag samples coalesce and the final color persists",()=>{
     var start=Find<TextBox>(w,"GradientStart");string original=start.Text;
     Click(Find<Button>(w,"GradientStartPick"));try{
      for(int i=0;i<80;i++)Call(controller,"QueuePalettePoint",i/80.0,.5);Call(controller,"QueuePalettePoint",0.0,1.0);
      Expect(start.Text==original,"drag should use the latest sample on the next render");
      PumpUi(w,150);Expect(start.Text=="#FFFFFF","next render did not apply the latest pointer sample");
      Call(controller,"QueuePalettePoint",0.0,0.0);Call(controller,"FlushPalettePoint");Expect(start.Text=="#000000","final release sample lost");
      PumpUi(w,400);Expect(db.Get("gradientStart","")=="#000000","final color was not automatically persisted");
     }finally{Click(Find<Button>(w,"GradientStartPick"));}
    });
    Check("panel transparency: full range, current and earlier presets, persistence and isolated effects",()=>{
     var slider=Find<Slider>(w,"PanelTransparency");Expect(slider!=null,"missing panel transparency control");
     var styles=Find<ComboBox>(w,"WindowStyleInput");var backdrop=Find<Slider>(w,"GradientTransparency");
     Func<string,byte> alpha=k=>((SolidColorBrush)w.Resources[k]).Color.A;
     styles.SelectedIndex=2;var gradient=w.Resources["Canvas"];double saved=backdrop.Value;
     Expect(slider.Minimum==0&&slider.Maximum==100&&slider.Value==12&&alpha("Surface")==224,"default did not match current panel");
     slider.Value=0;Expect(alpha("Surface")==255,"0 percent must be opaque");slider.Value=18;Expect(alpha("Surface")==208&&alpha("Subtle")==205,"previous appearance not reachable");
     slider.Value=100;Expect(alpha("Surface")==0&&alpha("Subtle")==0&&alpha("PopupSurface")==255&&Object.ReferenceEquals(gradient,w.Resources["Canvas"])&&backdrop.Value==saved,"100 percent or independent gradient/menus");
     styles.SelectedIndex=1;Expect(alpha("Surface")==78,"glass changed");styles.SelectedIndex=2;Expect(alpha("Surface")==0,"preference lost on style change");
     slider.Value=36;PumpUi(w,450);Expect(db.Get("panelTransparency","")=="36","not automatically saved");
     var photo=Find<Image>(w,"BackgroundImage");var opacity=Find<Slider>(w,"BackgroundOpacity");var old=photo.Source;double was=opacity.Value;
     try{styles.SelectedIndex=0;photo.Source=new DrawingImage(new GeometryDrawing(Brushes.Gray,null,new RectangleGeometry(new Rect(0,0,2,2))));opacity.Value=.73;Call(controller,"PreviewAppearance");slider.Value=100;
      Expect(Find<StackPanel>(w,"PanelTransparencyOptions").Visibility==Visibility.Visible&&alpha("Surface")==0&&photo.Opacity==.73,"photo layer or its opacity not independent");
      slider.Value=12;photo.Source=null;Call(controller,"PreviewAppearance");Expect(Find<StackPanel>(w,"PanelTransparencyOptions").Visibility==Visibility.Collapsed&&alpha("Surface")==255,"plain default mode was altered");
     }finally{slider.Value=12;photo.Source=old;opacity.Value=was;styles.SelectedIndex=2;}
    });
    Check("inline color mixer edits only its active gradient stop",()=>{
     var mixer=Find<FrameworkElement>(w,"GradientMixer");Expect(mixer!=null,"native color picker still present");
     var start=Find<TextBox>(w,"GradientStart");var end=Find<TextBox>(w,"GradientEnd");string prior=end.Text;
     Click(Find<Button>(w,"GradientStartPick"));Find<Slider>(w,"GradientRed").Value=200;
     Expect(mixer.Visibility==Visibility.Visible&&start.Text.StartsWith("#C8")&&end.Text==prior,"active stop was not updated");
     Click(Find<Button>(w,"GradientStartPick"));Expect(mixer.Visibility==Visibility.Collapsed,"mixer must close in place");
    });
    Check("monitored rows show a program icon, alias and rename control",()=>{
     db.SetAlias(A,"Fixture alias");Call(controller,"PaintAutomationTriggers");
     var row=Find<StackPanel>(w,"AutomationTriggers").Children.Cast<DependencyObject>().First();
     var nodes=Nodes(row).ToList();Expect(nodes.OfType<Image>().Any(i=>i.Source!=null)&&nodes.OfType<TextBlock>().Any(t=>t.Text=="Fixture alias")&&nodes.OfType<Button>().Any(b=>Convert.ToString(b.Content)=="重命名"),"missing icon, alias or rename action");
    });
    Check("both automation profile editors use the selected shared set ID",()=>{
     foreach(var kind in new[]{"close","restore"}){
      var combo=Find<ComboBox>(w,kind=="close"?"AutomationCloseProfile":"AutomationRestoreProfile");
      var edit=Find<Button>(w,kind=="close"?"AutomationEditClose":"AutomationEditRestore");
      Expect(edit!=null&&edit.IsEnabled,"missing enabled edit action");
      var selected=(SavedSet)combo.SelectedItem;var duplicate=db.SaveProfile(kind,"Other "+kind,new[]{Row(A)},0);
      controller.scanPrograms=(all,candidates,custom)=>new ScanResult();
      new System.Windows.Interop.WindowInteropHelper(w).EnsureHandle();
      bool opened=false;string problem=null;
      w.Dispatcher.BeginInvoke(new Action(delegate{
       var editor=Application.Current.Windows.OfType<ProfileEditor>().FirstOrDefault();if(editor==null)return;
       try{opened=true;Expect(editor.ProfileName==selected.Name,"wrong editor");
        editor.Rows.First().Args="--edited";Click(Nodes((DependencyObject)editor.Content).OfType<Button>().First(b=>Convert.ToString(b.Content)=="保存配置"));
       }catch(Exception ex){problem=ex.Message;editor.Close();}
      }));
      Click(edit);
      Expect(opened&&problem==null&&db.LoadSet(selected.Id).Any(r=>r.Args=="--edited")&&db.LoadSet(duplicate).All(r=>r.Args!="--edited"),"shared set not updated in place: "+problem);
      combo.SelectedIndex=0;Expect(!edit.IsEnabled,"none must disable edit");
     }
    });
    string shots=Environment.GetEnvironmentVariable("TRAYLEAF_UI_QA");
    if(!String.IsNullOrWhiteSpace(shots)){
     Directory.CreateDirectory(shots);w.ShowInTaskbar=false;w.ShowActivated=false;w.Show();w.Width=1120;w.Height=790;
     Find<ComboBox>(w,"WindowStyleInput").SelectedIndex=0;Click(automation);Capture(w,Path.Combine(shots,"automation.png"));
     var sample=new DrawingGroup();using(var ctx=sample.Open()){
      ctx.DrawRectangle(new LinearGradientBrush(Colors.LightSkyBlue,Colors.MidnightBlue,24),null,new Rect(0,0,1100,800));
      ctx.DrawEllipse(Brushes.LightPink,null,new Point(480,350),345,283);ctx.DrawEllipse(Brushes.SeaGreen,null,new Point(1020,700),410,160);}
     var photo=Find<Image>(w,"BackgroundImage");var oldPhoto=photo.Source;var opacity=Find<Slider>(w,"BackgroundOpacity");double oldOpacity=opacity.Value;
     Find<ComboBox>(w,"ThemeInput").SelectedIndex=1;photo.Source=new DrawingImage(sample);opacity.Value=.9;Call(controller,"PreviewAppearance");Capture(w,Path.Combine(shots,"automation-photo.png"));
     photo.Source=oldPhoto;opacity.Value=oldOpacity;Call(controller,"PreviewAppearance");
     Click(Find<Button>(w,"AutomationHistory"));Capture(w,Path.Combine(shots,"history-index.png"));
     var batch=Nodes(Find<StackPanel>(w,"RunIndex")).OfType<Button>().FirstOrDefault(b=>Convert.ToString(b.ToolTip).StartsWith("Fixture profile"));
     if(batch!=null){Click(batch);Capture(w,Path.Combine(shots,"history-detail.png"));}
     Call(controller,"Navigate",2);Find<ComboBox>(w,"ThemeInput").SelectedIndex=1;Find<ComboBox>(w,"WindowStyleInput").SelectedIndex=2;
     Click(Find<Button>(w,"GradientEndPick"));Find<Border>(w,"GradientMixer").BringIntoView();Capture(w,Path.Combine(shots,"gradient.png"));
    }
    Check("automation title, navigation and switch localize live",()=>{
     Click(automation);var title=Find<TextBlock>(w,"PageTitle");var label=((StackPanel)automation.Content).Children.OfType<TextBlock>().Single();var toggle=Find<CheckBox>(w,"AutomationInput");var pick=Find<Button>(w,"AutomationPickButton");var notice=Find<CheckBox>(w,"AutomationNotifyRestoreInput");
     UiLanguage.Set("en");Expect(title.Text=="Automation"&&label.Text=="Automation"&&Convert.ToString(toggle.Content)=="Enable automation"&&Convert.ToString(pick.Content)=="Add monitored app"&&Convert.ToString(notice.Content)=="Automation restore notifications","English Automation labels must be complete");
     UiLanguage.Set("zh-Hant");Expect(title.Text=="自動化"&&label.Text=="自動化"&&Convert.ToString(toggle.Content)=="啟用自動化"&&Convert.ToString(pick.Content)=="新增監控程式"&&Convert.ToString(notice.Content)=="自動化還原通知","Traditional Chinese Automation labels must be complete");
    });
   }finally{UiLanguage.Set("zh-Hans");w.Close();}
  }
 }
 static IEnumerable<DependencyObject> Nodes(DependencyObject root){yield return root;foreach(var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())foreach(var node in Nodes(child))yield return node;}
 static void Capture(Window w,string path){
  w.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(delegate{}));w.UpdateLayout();
  var content=(FrameworkElement)w.Content;var b=new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(content.ActualWidth),(int)Math.Ceiling(content.ActualHeight),96,96,PixelFormats.Pbgra32);b.Render(content);
  var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(b));using(var stream=File.Create(path))png.Save(stream);
 }
 static readonly List<string> trace=new List<string>();
}
