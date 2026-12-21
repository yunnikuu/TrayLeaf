using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Threading;
namespace TrayLeaf {
 internal static class ReleaseNoticeStartupTests {
  const string Old="lastReleaseNoticeVersion", Installed="lastInstalledReleaseNotice";
  static int failures,shown,fetched;
  static bool offline;
  static string stamp="{FixtureProduct}|12/03/2026|07:19:13";
  static void Check(bool ok,string label){Console.WriteLine((ok?"PASS ":"FAIL ")+label+" [shown="+shown+", fetched="+fetched+"]");if(!ok)failures++;}
  static void Pump(int ms){var frame=new DispatcherFrame();var timer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(ms)};timer.Tick+=delegate{timer.Stop();frame.Continue=false;};timer.Start();Dispatcher.PushFrame(frame);}
  static bool Inject(Controller c,string name,object target){var f=typeof(Controller).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic);if(f==null)return false;f.SetValue(c,target);return true;}
  static FrameworkElement Find(Window dialog,string name){foreach(var item in ScrollActivity.Find<FrameworkElement>(dialog))if(item.Name==name)return item;return null;}
  [STAThread] public static int Main(string[] args){
   var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};var version=AppIdentity.ReleaseVersion;
   using(var db=new Database(args[0])){
    db.Set(Old,version);db.Set(Installed,"");
    Window w;using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("TrayLeaf.MainWindow.xaml"))w=(Window)XamlReader.Load(stream);
    w.Width=840;w.Height=640;w.ShowActivated=false;w.Left=-10000;w.Top=-10000;
    var c=new Controller(app,w,db,false);
    bool supported=Inject(c,"releaseNoticeInstallStamp",(Func<string>)(()=>stamp));
    Inject(c,"releaseNoticeFetcher",(Func<string,CancellationToken,Task<ReleaseNotice>>)((v,token)=>{fetched++;if(offline)throw new IOException("test offline");return Task.FromResult(ReleaseNotice.Extract("## v"+v+" - 2026-12-03\n\n- Fixture release note",v));}));
    typeof(Controller).GetMethod("SetupReleaseNotice",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(c,null);
    var close=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(20)};close.Tick+=delegate{foreach(Window dialog in w.OwnedWindows){if(!dialog.IsVisible)continue;var ok=Find(dialog,"ReleaseNoticeConfirm") as Button;if(ok==null){dialog.Close();continue;}shown++;ok.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));break;}};close.Start();
    Pump(450);Check(shown==0&&fetched==0,"hidden startup does not fetch or show");
    w.Show();Pump(1000);Check(shown==1,"first visible launch shows despite legacy seen marker");
    if(supported){
     Check(db.Get(Installed,"")==version+"|"+stamp,"confirmed popup saves the installation identity");
     w.Hide();w.Show();Pump(450);Check(shown==1&&fetched==1,"no second popup on the same installation");
     w.Hide();stamp="{FixtureProduct}|12/03/2026|07:20:25";offline=true;w.Show();Pump(700);Check(shown==1&&fetched==2&&!db.Get(Installed,"").EndsWith(stamp),"failed fetch leaves reinstall pending");
     offline=false;w.Hide();w.Show();Pump(700);Check(shown==2&&fetched==3&&db.Get(Installed,"").EndsWith(stamp),"reinstall of the same MSI retries and shows once");
     w.Hide();stamp="";w.Show();Pump(700);Check(shown==2&&fetched==3,"portable launch preserves legacy per-version acknowledgement");
     Check(w.FindName("CurrentReleaseNoticeButton")==null&&w.FindName("CurrentHistoryButton") is Button,"history replaces the home release entry without affecting startup notices");
    }
    close.Stop();w.Close();app.Shutdown();
   }
   Console.WriteLine("RESULT "+(failures==0?"PASS":"FAIL "+failures));return failures==0?0:1;
  }
 }
}
