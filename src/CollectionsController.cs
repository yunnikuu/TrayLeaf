using System;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
namespace TrayLeaf {
 public sealed partial class Controller {
  bool loadingCollections;
  long activeCloseProfile,activeRestoreProfile;
  readonly HashSet<string> closeHistoryPaths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  void ApplyHistoryPins(){foreach(var row in current){if(closeHistoryPaths.Contains(row.Path??"")){if(row.HistoryOriginalSource==null)row.HistoryOriginalSource=row.Source;row.Source="历史记录";row.HistoryPriority=1;}else{if(row.HistoryOriginalSource!=null)row.Source=row.HistoryOriginalSource;row.HistoryOriginalSource=null;row.HistoryPriority=0;}}}
  void PinClosedRows(IEnumerable<AppRow> rows){var paths=new HashSet<string>(rows.Select(r=>r.Path??""),StringComparer.OrdinalIgnoreCase);foreach(var r in current)r.ClosePriority=paths.Contains(r.Path??"")?1:0;
   var grid=Get<DataGrid>("ProcessGrid");HistoryPresentation.ApplyOrder(grid);grid.Dispatcher.BeginInvoke(new Action(()=>{if(grid.Items.Count>0)grid.ScrollIntoView(grid.Items[0]);}),DispatcherPriority.Loaded);
  }
  void CompleteClose(long batch,int done,int total,int visit){db.Prune();ReloadHistory(0);ReloadCollections();var failed=ops.History(batch).Where(r=>r.ItemStatus!="closed").Select(r=>r.Name).ToList();FinishCloseProgress(done,total,visit);VisitStatus(visit,CloseSummary(done,total)+(done<total&&failed.Count>0?"；未关闭："+String.Join("、",failed):""));}
  static string CloseSummary(int done,int total){return done==total?"共计 "+total+" 个程序，已全部关闭":"共计 "+total+" 个程序，已关闭 "+done+" 个，未关闭 "+(total-done)+" 个；请查看状态";}
  void SetupCollections(){
   HistoryPresentation.Configure(Get<DataGrid>("ProcessGrid"));HistoryPresentation.Configure(Get<DataGrid>("RestoreGrid"));
   foreach(string kind in new[]{"close","restore"}){
    string prefix=kind=="close"?"Close":"Restore";string captured=kind;
    ConfigureProfileSelection(Get<ComboBox>(prefix+"ProfileCombo"),()=>{if(!loadingCollections&&!busy)Guard(()=>ApplyProfile(captured));});
    Click("Save"+prefix+"ProfileButton",delegate{SaveProfile(captured,false,null);});
    Click("Edit"+prefix+"ProfileButton",delegate{SaveProfile(captured,true,null);});
    Click("Delete"+prefix+"ProfileButton",delegate{DeleteProfile(captured);});
   }
   ConfigureProfileSelection(Get<ComboBox>("CloseHistoryCombo"),delegate{if(loadingCollections||busy)return;Guard(delegate{var set=Get<ComboBox>("CloseHistoryCombo").SelectedItem as SavedSet;if(set!=null)ApplyCloseRows(db.LoadSet(set.Id),"关闭历史");});});
   ProgramPresentation.AttachMenus(Get<DataGrid>("ProcessGrid"),Status,row=>HideRows(new[]{row}),RenameMain);ProgramPresentation.AttachMenus(Get<DataGrid>("RestoreGrid"),Status,null,RenameMain,EditRestoreArgs);
   ReloadCollections();
  }
  static void ConfigureProfileSelection(ComboBox combo,Action apply){bool open=false,confirmed=false;object prior=null;
   combo.DropDownOpened+=delegate{open=true;confirmed=false;prior=combo.SelectedItem;};
   combo.AddHandler(Mouse.PreviewMouseUpEvent,new MouseButtonEventHandler(delegate(object sender,MouseButtonEventArgs e){
    if(!open||e.ChangedButton!=MouseButton.Left)return;
    var item=ItemsControl.ContainerFromElement(combo,e.OriginalSource as DependencyObject) as ComboBoxItem;
    if(item!=null)confirmed=true;
   }),true);
   combo.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){if(!open)return;if(e.Key==Key.Escape)confirmed=false;else if(e.Key==Key.Enter||e.Key==Key.Return)confirmed=true;};
   combo.SelectionChanged+=delegate{if(!open)apply();};
   combo.DropDownClosed+=delegate{bool commit=confirmed;if(!commit)combo.SelectedItem=prior;open=false;confirmed=false;if(commit)apply();};
  }
  void ReloadCollections(){loadingCollections=true;try{
   Get<ComboBox>("CloseHistoryCombo").ItemsSource=db.ListSets("history_close");
   foreach(string kind in new[]{"close","restore"}){var combo=Get<ComboBox>(kind=="close"?"CloseProfileCombo":"RestoreProfileCombo");var old=combo.SelectedItem as SavedSet;var sets=db.ListSets("profile_"+kind);combo.ItemsSource=sets;combo.SelectedItem=sets.FirstOrDefault(x=>old!=null&&x.Id==old.Id)??sets.FirstOrDefault();}
  }finally{loadingCollections=false;}ReloadAutomationProfiles();UpdateAutomationTimer();}
  ProfileEditor CreateSharedProfileEditor(string kind,SavedSet set){
   var editor=new ProfileEditor(w,kind,set.Name,db.LoadSet(set.Id),(name,values)=>db.SaveProfile(kind,name,values,set.Id),PickProfilePrograms);
   editor.SetCandidateProvider(AssociationCandidates);return editor;
  }
  void SaveProfile(string kind,bool edit,List<AppRow> supplied){if(busy)return;var combo=Get<ComboBox>(kind=="close"?"CloseProfileCombo":"RestoreProfileCombo");var selected=combo.SelectedItem as SavedSet;
   if(edit&&selected==null){Status("先选择要编辑的配置");return;}
   var rows=edit?db.LoadSet(selected.Id):(supplied??(kind=="close"?current:history)).Where(r=>r.Selected).Select(ProgramPresentation.Copy).ToList();
   if(rows.Count==0){Status("请先勾选要保存的程序");return;}long saved=edit?selected.Id:0;Window dialog;
   if(edit)dialog=CreateSharedProfileEditor(kind,selected);
   else dialog=new ProfileNameDialog(w,"",delegate(string name){saved=db.SaveProfile(kind,name,rows,0);});
   if(dialog.ShowDialog()==true){ReloadCollections();loadingCollections=true;try{combo.SelectedItem=((System.Collections.IEnumerable)combo.ItemsSource).Cast<SavedSet>().FirstOrDefault(x=>x.Id==saved);}finally{loadingCollections=false;}ApplyProfile(kind);Selection();Status("配置已保存");}
  }
  void DeleteProfile(string kind){if(busy)return;var set=Get<ComboBox>(kind=="close"?"CloseProfileCombo":"RestoreProfileCombo").SelectedItem as SavedSet;if(set==null){Status("先选择要删除的配置");return;}
   if(!Ask(UiLanguage.Format("确定删除配置“{0}”？\n此操作不能撤销，不会删除程序或历史记录",set.Name),"删除配置"))return;
   db.DeleteProfile(kind,set.Id);ReloadCollections();Status(UiLanguage.Format("已删除配置：{0}",set.Name));
  }
  void ApplyProfile(string kind){if(busy)return;var set=Get<ComboBox>(kind=="close"?"CloseProfileCombo":"RestoreProfileCombo").SelectedItem as SavedSet;if(set==null){Status("先选择一个配置");return;}
   var rows=db.LoadSet(set.Id);if(kind=="close"){ApplyCloseRows(rows,"关闭配置");activeCloseProfile=set.Id;return;}
   CancelPendingRefresh();activeRestoreProfile=set.Id;
   loading=true;try{Get<ComboBox>("BatchCombo").SelectedItem=null;}finally{loading=false;}
   history=rows;foreach(var r in history){r.ClosePriority=r.Selected?1:0;r.ItemId=0;r.ItemStatus="configured";r.State="未运行 / 可启动";LoadIcon(r);Wire(r,true);}
   Get<DataGrid>("RestoreGrid").ItemsSource=history;HistoryPresentation.ApplyOrder(Get<DataGrid>("RestoreGrid"));UpdateRestoreProgress();Status(UiLanguage.Format("已应用恢复配置“{0}”；勾选项将在点击“开启所选程序”时启动",set.Name));
  }
  void ApplyCloseRows(List<AppRow> rows,string source){
   activeCloseProfile=0;
   bool fromHistory=source=="关闭历史";closeHistoryPaths.Clear();ApplyHistoryPins();
   var byPath=rows.Where(r=>!String.IsNullOrWhiteSpace(r.Path)).GroupBy(r=>r.Path,StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>g.Last(),StringComparer.OrdinalIgnoreCase);
   if(fromHistory){foreach(string path in byPath.Keys){closeHistoryPaths.Add(path);db.Set("custom:"+path,"1");}Get<TextBox>("Search").Text="";}
   foreach(var r in current){AppRow saved;r.Antivirus=Policy.IsAntivirus(r.ProcessName,r.Path);r.Selected=false;if(byPath.TryGetValue(r.Path??"",out saved)){r.Args=saved.Args;r.Admin=saved.Admin;r.Antivirus=r.Antivirus||Policy.IsAntivirus(saved.ProcessName,saved.Path);r.Selected=!r.Antivirus&&(fromHistory||saved.Selected);db.RememberLaunch(r);}}
   foreach(var saved in byPath.Values.Where(s=>!current.Any(r=>String.Equals(r.Path,s.Path,StringComparison.OrdinalIgnoreCase)))){
    var r=ProgramPresentation.Copy(saved);r.ItemId=0;r.ItemStatus=null;r.Source="自定义";r.State="请刷新识别";r.Antivirus=Policy.IsAntivirus(r.ProcessName,r.Path);r.Risk=r.Antivirus||r.Risk;r.Selected=!r.Antivirus&&(fromHistory||saved.Selected);db.Set("custom:"+r.Path,"1");db.AllowProgram(r);db.SaveManaged(r.Path,r.Name,r.Args,r.Admin,r.Selected);db.RememberLaunch(r);LoadIcon(r);Wire(r,false);current.Add(r);
   }
   ApplyHistoryPins();PinClosedRows(current.Where(r=>r.Selected));Get<DataGrid>("ProcessGrid").ItemsSource=null;Get<DataGrid>("ProcessGrid").ItemsSource=current;ApplyFilter();Status("");
  }
 }
}
