using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TrayLeaf {
 public sealed partial class Database {
  internal static readonly int[] HistoryPeriods={1,7,30,0};
  internal int RunRetentionDays {get{int d;return Int32.TryParse(Get("runRetentionDays","7"),out d)&&HistoryPeriods.Contains(d)?d:7;}}
  internal void PruneRunHistory(){lock(gate){int d=RunRetentionDays;if(d>0)Execute("DELETE FROM run_log WHERE created < ?",DateTime.Now.AddDays(-d).ToString("yyyy-MM-dd HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture));}}
  internal void SetRunRetention(int days){if(!HistoryPeriods.Contains(days))throw new ArgumentOutOfRangeException("days");
   lock(gate){Execute("BEGIN IMMEDIATE");try{Set("runRetentionDays",days.ToString());PruneRunHistory();Execute("COMMIT");}catch{Execute("ROLLBACK");throw;}}}
  void InitializeRunLog(){lock(gate){Execute("BEGIN IMMEDIATE");try{
   bool first=Query("SELECT 1 FROM sqlite_master WHERE type='table' AND name='run_log'").Count==0;
   Execute("CREATE TABLE IF NOT EXISTS run_log(id INTEGER PRIMARY KEY,created TEXT NOT NULL,kind TEXT NOT NULL,origin TEXT NOT NULL,profile TEXT NOT NULL,done INTEGER NOT NULL DEFAULT 0,note TEXT NOT NULL DEFAULT '')");
   Execute("CREATE TABLE IF NOT EXISTS run_detail(run INTEGER NOT NULL REFERENCES run_log(id) ON DELETE CASCADE,path TEXT COLLATE NOCASE NOT NULL,name TEXT NOT NULL,result TEXT NOT NULL,reason TEXT NOT NULL,PRIMARY KEY(run,path))");
   Execute("CREATE INDEX IF NOT EXISTS run_log_created ON run_log(created)");
   Execute("CREATE INDEX IF NOT EXISTS run_log_lane ON run_log(kind,origin,id)");
   if(first){
    Execute("INSERT INTO run_log(id,created,kind,origin,profile,done) SELECT id,created,'legacy','legacy','',1 FROM batches ORDER BY id DESC LIMIT 100");
    Execute("INSERT OR IGNORE INTO run_detail SELECT i.batch,i.path,i.name,i.status,i.error FROM items i JOIN run_log l ON l.id=i.batch ORDER BY i.id DESC");
   }
   PruneRunHistory();Execute("COMMIT");}catch{Execute("ROLLBACK");throw;}
  }}
  internal long BeginRun(string kind,string origin,string profile,List<AppRow> rows){lock(gate){Execute("BEGIN IMMEDIATE");try{
   Execute("INSERT INTO run_log(created,kind,origin,profile) VALUES(?,?,?,?)",DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture),kind,origin,profile??"");
   long id=sqlite3_last_insert_rowid(db);
   foreach(var row in rows)Execute("INSERT OR IGNORE INTO run_detail VALUES(?,?,?,?,?)",id.ToString(),row.Path,DisplayName(row.Path,row.Name), "unverified","");
   PruneRunHistory();
   Execute("COMMIT");return id;
  }catch{Execute("ROLLBACK");throw;}}}
  internal void FinishRun(long id,List<AppRow> rows,string note){lock(gate){Execute("BEGIN IMMEDIATE");try{
   var log=Query("SELECT kind FROM run_log WHERE id=?",id.ToString()).FirstOrDefault();
   if(log==null){Execute("COMMIT");return;}string kind=log[0];
   foreach(var r in rows.GroupBy(x=>x.Path,StringComparer.OrdinalIgnoreCase).Select(g=>g.First())){
    string result=r.ItemStatus??"unverified";
    bool final=kind=="close"?new[]{"closed","closefailed","cancelled","protected","absent","trigger","office"}.Contains(result):
     new[]{"started","launchfailed","dispatched","skipped","uncertain","trigger"}.Contains(result);
    Execute("UPDATE run_detail SET result=?,reason=? WHERE run=? AND path=?",final?result:"unverified",r.Error,id.ToString(),r.Path);
   }
   Execute("UPDATE run_log SET done=1,note=? WHERE id=?",note,id.ToString());Execute("COMMIT");
  }catch{Execute("ROLLBACK");throw;}}}
 }
 public sealed partial class Controller {
  string ManualProfile(string kind){long id=kind=="close"?activeCloseProfile:activeRestoreProfile;var set=db.ListSets("profile_"+kind).FirstOrDefault(x=>x.Id==id);return set==null?"":set.Name;}
  static string LogResult(string code){
   switch(code){case "closed":return "已关闭";case "started":return "启动成功";case "closefailed":return "关闭失败";case "launchfailed":return "启动失败";
    case "office":return "已跳过 · 办公类";case "protected":case "cancelled":return "已跳过";case "absent":return "未检测到运行实例";case "skipped":return "已在运行";case "dispatched":case "launched":return "已发送启动请求";case "trigger":return "监控程序已保留";case "running":return "运行中";default:return "结果未确认";}
  }
  string historyScope="auto"; bool inRunDetail;long detailRun;
  readonly Dictionary<string,int> historyPages=new Dictionary<string,int>();
  const int HistoryPageSize=20;
  void SetupRunRetention(){
   var retention=Get<ComboBox>("RunRetention");retention.SelectedIndex=Array.IndexOf(Database.HistoryPeriods,db.RunRetentionDays);
   retention.SelectionChanged+=delegate{if(retention.SelectedIndex<0)return;Guard(delegate{db.SetRunRetention(Database.HistoryPeriods[retention.SelectedIndex]);historyPages.Clear();BuildRunIndex();});};
   var upkeep=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromHours(1)};
   upkeep.Tick+=delegate{Guard(delegate{db.PruneRunHistory();if(Get<Grid>("RunHistoryPanel").Visibility==Visibility.Visible&&(!inRunDetail||db.Query("SELECT 1 FROM run_log WHERE id=?",detailRun.ToString()).Count==0))BuildRunIndex();});};
   if(!demo)upkeep.Start();w.Closed+=delegate{upkeep.Stop();};
  }
  void ResetRunHistory(){
   var host=Get<Grid>("RunHistoryPanel");if(host.Visibility!=Visibility.Visible)return;
   host.Visibility=Visibility.Collapsed;Get<DataGrid>("RunDetailGrid").ItemsSource=null;
   Get<StackPanel>("RunIndex").Children.Clear();Get<StackPanel>("RunHistoryTools").Children.Clear();inRunDetail=false;
  }
  void ShowRunHistory(bool fromCurrent){
   if(fromCurrent)Status("");
   db.PruneRunHistory();historyPages.Clear();historyScope=fromCurrent?"manual":"auto";
   Get<Grid>("CurrentPanel").Visibility=Visibility.Collapsed;
   Get<TextBlock>("PageSubtitle").Visibility=Visibility.Collapsed;
   Get<ScrollViewer>("AutomationPanel").Visibility=Visibility.Collapsed;
   Get<Grid>("RunHistoryPanel").Visibility=Visibility.Visible;BuildRunIndex();
  }
  void ShowIndexContent(){
   inRunDetail=false;Text("PageTitle",historyScope=="legacy"?"旧版记录":historyScope=="manual"?"手动记录":"执行历史");
   Get<Grid>("RunDetail").Visibility=Visibility.Collapsed;Get<DataGrid>("RunDetailGrid").ItemsSource=null;
   Get<ScrollViewer>("RunIndexScroll").Visibility=Visibility.Visible;Get<WrapPanel>("RunHistoryActions").Visibility=Visibility.Visible;
  }
  void BackFromRunHistory(){
   if(inRunDetail){ShowIndexContent();return;}
   if(page==0){Navigate(0);return;}
   if(historyScope!="auto"){historyScope="auto";BuildRunIndex();return;}
   Navigate(AutomationPage);
  }
  Button SmallHistoryButton(string text,Action click){
   var b=FeatureUi.Button(text,click,false);b.SetResourceReference(FrameworkElement.StyleProperty,"Compact");
   b.Padding=new Thickness(10,5,10,5);b.VerticalAlignment=VerticalAlignment.Center;return b;
  }
  void BuildRunIndex(){
   ShowIndexContent();var index=Get<StackPanel>("RunIndex");index.Children.Clear();
   var tools=Get<StackPanel>("RunHistoryTools");tools.Children.Clear();
   if(historyScope=="auto"){
    if(db.Query("SELECT 1 FROM run_log WHERE origin='manual' LIMIT 1").Count>0)tools.Children.Add(SmallHistoryButton("手动记录",delegate{historyScope="manual";BuildRunIndex();}));
    if(db.Query("SELECT 1 FROM run_log WHERE kind='legacy' LIMIT 1").Count>0)tools.Children.Add(SmallHistoryButton("旧版记录",delegate{historyScope="legacy";BuildRunIndex();}));
   }
   var columns=new Grid();index.Children.Add(columns);int col=0;
   foreach(string kind in historyScope=="legacy"?new[]{"legacy"}:new[]{"close","restore"}){
    string section=kind=="legacy"?"旧版记录":kind=="restore"?"恢复记录":"关闭记录";string origin=historyScope;string key=origin+":"+kind;
    int pageNo;historyPages.TryGetValue(key,out pageNo);
    // Page batches before joining details: permanent retention must not create an unbounded WPF tree.
    var logs=db.Query("SELECT l.id,l.created,l.kind,l.origin,l.profile,l.done,l.note,count(d.run),sum(CASE WHEN d.result IN ('closed','started') THEN 1 ELSE 0 END) FROM (SELECT * FROM run_log WHERE kind=? AND origin=? ORDER BY id DESC LIMIT ? OFFSET ?) l LEFT JOIN run_detail d ON d.run=l.id GROUP BY l.id ORDER BY l.id DESC",kind,origin,(HistoryPageSize+1).ToString(),(pageNo*HistoryPageSize).ToString());
    if(pageNo>0&&logs.Count==0){historyPages[key]=0;BuildRunIndex();return;}
    columns.ColumnDefinitions.Add(new ColumnDefinition());var lane=new StackPanel{Margin=new Thickness(col==0?0:10,0,col==0&&kind!="legacy"?10:0,0)};
    Grid.SetColumn(lane,col++);columns.Children.Add(lane);
    var heading=FeatureUi.Label(section,false);heading.FontWeight=FontWeights.SemiBold;heading.Margin=new Thickness(0,0,0,8);lane.Children.Add(heading);
    var line=new StackPanel{Orientation=Orientation.Vertical};lane.Children.Add(line);
    foreach(var r in logs.Take(HistoryPageSize)){
     long id=Int64.Parse(r[0]);string date=r[1],profile=r[4],note=r[6];
     var b=SmallHistoryButton("",()=>ShowRunDetail(id,kind,section,date,profile,note));b.Tag=id;
     b.HorizontalAlignment=HorizontalAlignment.Left;b.Margin=new Thickness(0,0,0,6);
     var lines=new StackPanel();var label=FeatureUi.Label(profile.Length==0?date:profile,false);
     label.Tag="UserText";label.TextWrapping=TextWrapping.NoWrap;label.TextTrimming=TextTrimming.CharacterEllipsis;label.FontWeight=FontWeights.SemiBold;label.Margin=new Thickness(0);lines.Children.Add(label);
     string count=kind=="legacy"?UiLanguage.Format("{0} 项",r[7]):r[5]=="0"?UiLanguage.Text("结果未确认"):UiLanguage.Format("成功 {0}/{1}",r[8],r[7]);
     var meta=FeatureUi.Label((profile.Length==0?"":date+" · ")+count,true);meta.Margin=new Thickness(0,2,0,0);meta.SetResourceReference(TextBlock.FontSizeProperty,"FontSize11");lines.Children.Add(meta);
     b.ToolTip=profile.Length==0?date:profile+" · "+date;b.Content=lines;System.Windows.Automation.AutomationProperties.SetName(b,(profile.Length==0?"":profile+" · ")+date+" · "+count);line.Children.Add(b);
    }
    if(pageNo>0||logs.Count>HistoryPageSize){
     var paging=new WrapPanel();lane.Children.Add(paging);var prev=SmallHistoryButton("上一页",delegate{historyPages[key]=pageNo-1;BuildRunIndex();});prev.IsEnabled=pageNo>0;paging.Children.Add(prev);
     var next=SmallHistoryButton("下一页",delegate{historyPages[key]=pageNo+1;BuildRunIndex();});next.IsEnabled=logs.Count>HistoryPageSize;paging.Children.Add(next);
    }
    if(line.Children.Count==0)line.Children.Add(FeatureUi.Label("暂无执行记录",true));
   }
   UiLanguage.Apply(index);UiLanguage.Apply(tools);Get<ScrollViewer>("RunIndexScroll").ScrollToTop();
  }
  void ShowRunDetail(long id,string kind,string section,string date,string profile,string note){
   var rows=new List<AppRow>();
   foreach(var item in db.Query("SELECT path,name,result,reason FROM run_detail WHERE run=? ORDER BY CASE WHEN result IN ('closefailed','launchfailed','uncertain','unverified') THEN 0 WHEN result IN ('protected','cancelled','absent') THEN 1 ELSE 2 END,rowid",id.ToString())){
    var row=new AppRow{Path=item[0],Name=item[1],State=LogResult(item[2]),Error=item[3]};ProgramPresentation.LoadIcon(row);rows.Add(row);
   }
   inRunDetail=true;detailRun=id;Text("PageTitle",section);Get<WrapPanel>("RunHistoryActions").Visibility=Visibility.Collapsed;Get<ScrollViewer>("RunIndexScroll").Visibility=Visibility.Collapsed;
   var info=new List<string>{date};if(!String.IsNullOrEmpty(profile))info.Add(profile);
   if(kind=="legacy")info.Add(UiLanguage.Text("旧版只保存了最后状态，无法还原操作来源和完整结果"));
   if(!String.IsNullOrEmpty(note))info.Add(UiLanguage.Text(note));
   if(rows.Count==0)info.Add(UiLanguage.Text("没有执行项目"));
   Get<TextBlock>("RunDetailNote").Text=String.Join(" · ",info);
   Get<DataGrid>("RunDetailGrid").ItemsSource=rows;Get<Grid>("RunDetail").Visibility=Visibility.Visible;
  }
 }
}
