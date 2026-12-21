using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Data;
namespace TrayLeaf {
 internal static class HistoryPresentation {
  sealed class SortState {internal DataGridColumn Active;internal readonly Dictionary<DataGridColumn,ListSortDirection> Directions=new Dictionary<DataGridColumn,ListSortDirection>();}
  static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DataGrid,SortState> states=new System.Runtime.CompilerServices.ConditionalWeakTable<DataGrid,SortState>();
  internal static void Reset(DataGrid grid){var state=states.GetOrCreateValue(grid);state.Active=null;state.Directions.Clear();foreach(var column in grid.Columns)column.SortDirection=column.SortMemberPath=="Name"?(ListSortDirection?)ListSortDirection.Descending:null;ApplyOrder(grid);}
  internal static void Configure(DataGrid grid){
   var name=grid.Columns.FirstOrDefault(c=>c.SortMemberPath=="Name");if(name!=null)name.SortDirection=ListSortDirection.Descending;
   var state=states.GetOrCreateValue(grid);var directions=state.Directions;
   grid.Sorting+=delegate(object sender,DataGridSortingEventArgs e){
    if(String.IsNullOrEmpty(e.Column.SortMemberPath))return;
    e.Handled=true;ListSortDirection direction;
    if(state.Active==e.Column)direction=e.Column.SortDirection==ListSortDirection.Ascending?ListSortDirection.Descending:ListSortDirection.Ascending;
    else if(!directions.TryGetValue(e.Column,out direction))direction=e.Column.SortDirection??ListSortDirection.Ascending;
    directions[e.Column]=direction;state.Active=e.Column;
    // An explicit header sort takes precedence over temporary history/close pins.
    foreach(var row in grid.Items.OfType<AppRow>()){row.HistoryPriority=0;row.ClosePriority=0;}
    foreach(var column in grid.Columns)column.SortDirection=null;e.Column.SortDirection=direction;ApplyOrder(grid);
   };
  }
  internal static void ApplyOrder(DataGrid grid){if(grid.ItemsSource==null)return;var view=CollectionViewSource.GetDefaultView(grid.ItemsSource) as ListCollectionView;if(view==null)return;
   var sorted=grid.Columns.FirstOrDefault(c=>c.SortDirection.HasValue&&!String.IsNullOrEmpty(c.SortMemberPath));
   using(view.DeferRefresh()){view.SortDescriptions.Clear();view.CustomSort=new RowComparer(sorted==null?"Name":sorted.SortMemberPath,sorted==null?ListSortDirection.Descending:sorted.SortDirection.Value,grid.Name=="ProcessGrid"||grid.Name=="RestoreGrid");}
  }
  internal static int CompareProgramNames(AppRow a,AppRow b){return new RowComparer("Name",ListSortDirection.Descending).Compare(a,b);}
  sealed class RowComparer:IComparer {
   readonly string key;readonly int direction;readonly bool selectedFirst;internal RowComparer(string k,ListSortDirection d,bool pinSelection=false){key=k;direction=d==ListSortDirection.Ascending?1:-1;selectedFirst=pinSelection;}
   // Sort the label users actually see, including in the all-processes view.
   static string Name(AppRow r){return (!String.IsNullOrWhiteSpace(r.Name)?r.Name:!String.IsNullOrWhiteSpace(r.ProcessName)?r.ProcessName:!String.IsNullOrWhiteSpace(r.Path)?Path.GetFileName(r.Path):"").Trim();}
   static int NameOrder(AppRow a,AppRow b,int direction){return Text(Name(a),Name(b),direction);}
   // Group by the leading display character, not a Chinese suffix in an English title.
   static bool Chinese(string value){if(String.IsNullOrWhiteSpace(value))return false;char c=value.TrimStart()[0];return (c>=0x3400&&c<=0x9FFF)||(c>=0xF900&&c<=0xFAFF);}
   static int Text(string a,string b,int direction){bool ac=Chinese(a),bc=Chinese(b);if(ac!=bc)return (ac?-1:1)*direction;int n=(ac?StringComparer.CurrentCulture:StringComparer.OrdinalIgnoreCase).Compare(a??"",b??"");return n*direction;}
   static int Source(string value){switch(value??""){case "历史记录":return 0;case "自定义":return 1;case "通知区域":return 2;case "任务栏窗口":return 3;case "全部进程":return 4;case "托盘候选":return 5;default:return 6;}}
   static int State(AppRow r){if(r.Running==false)return r.State=="已关闭"?2:1;if(r.Running==true||r.State=="运行中"||r.State=="启动成功"||r.ItemStatus=="started"||r.ItemStatus=="running"||r.ItemStatus=="skipped")return 0;if(r.ItemStatus=="closed"||r.State=="已关闭")return 2;return 1;}
   public int Compare(object x,object y){var a=x as AppRow;var b=y as AppRow;if(a==null||b==null)return 0;
    int n=selectedFirst?b.Selected.CompareTo(a.Selected):0;if(n!=0)return n;n=b.ClosePriority.CompareTo(a.ClosePriority);if(n!=0)return n;n=b.HistoryPriority.CompareTo(a.HistoryPriority);if(n!=0)return n;
    // The custom glyph points down for Descending; name order follows that visual contract.
    switch(key){case "MemoryMB":n=a.MemoryMB.CompareTo(b.MemoryMB);n*=direction;break;case "Source":n=Source(a.Source).CompareTo(Source(b.Source));n*=direction;break;case "Risk":case "RiskText":n=a.CategoryOrder.CompareTo(b.CategoryOrder);n*=-direction;break;case "State":n=State(a).CompareTo(State(b));n*=-direction;break;case "Admin":n=a.Admin.CompareTo(b.Admin);n*=direction;break;default:n=NameOrder(a,b,-direction);break;}
    if(n!=0)return n;n=StringComparer.OrdinalIgnoreCase.Compare(Name(a),Name(b));if(n!=0)return n;
    n=StringComparer.OrdinalIgnoreCase.Compare(a.ProcessName??"",b.ProcessName??"");if(n!=0)return key=="Name"?n*-direction:n;
    return StringComparer.OrdinalIgnoreCase.Compare(a.Path??"",b.Path??"");
   }
  }
 }
}
