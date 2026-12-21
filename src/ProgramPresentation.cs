using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Windows.Media;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
namespace TrayLeaf {
 internal static class ProgramPresentation {
  // A bounded cache keeps refreshes cheap and shares frozen images across threads.
  static readonly ConcurrentDictionary<string,Lazy<ImageSource>> icons=new ConcurrentDictionary<string,Lazy<ImageSource>>(StringComparer.OrdinalIgnoreCase);
  internal static void LoadIcon(AppRow row){
   row.Icon=AppIdentity.WindowIcon;if(String.IsNullOrEmpty(row.Path)||row.Path.StartsWith(@"\\")||!File.Exists(row.Path))return;
   if(icons.Count>512)icons.Clear();
   row.Icon=icons.GetOrAdd(row.Path,path=>new Lazy<ImageSource>(()=>ReadIcon(path),LazyThreadSafetyMode.ExecutionAndPublication)).Value;
  }
  static ImageSource ReadIcon(string path){try{using(var icon=System.Drawing.Icon.ExtractAssociatedIcon(path)){if(icon!=null){var image=Imaging.CreateBitmapSourceFromHIcon(icon.Handle,Int32Rect.Empty,BitmapSizeOptions.FromWidthAndHeight(28,28));image.Freeze();return image;}}}catch{}return AppIdentity.WindowIcon;}
  internal static ContextMenu PathMenu(AppRow row,Action<string> report,Action<AppRow> hide=null,Action<AppRow> rename=null,Action<AppRow> args=null){
   var menu=new ContextMenu();var group=new MenuItem{Header="程序路径"};menu.Items.Add(group);
   var open=new MenuItem{Header="打开程序路径",IsEnabled=!String.IsNullOrWhiteSpace(row.Path)};
   var copy=new MenuItem{Header="复制路径",IsEnabled=!String.IsNullOrWhiteSpace(row.Path)};
   open.Click+=delegate{try{string directory=Path.GetDirectoryName(row.Path);if(!Directory.Exists(directory))throw new DirectoryNotFoundException("程序目录不存在");using(var p=Process.Start(new ProcessStartInfo("explorer.exe","\""+directory+"\""){UseShellExecute=true})){}report("已打开："+directory);}catch(Exception ex){report("无法打开程序路径："+ex.Message);}};
   copy.Click+=delegate{try{Clipboard.SetText(row.Path);report("已复制程序路径");}catch(Exception ex){report("复制失败："+ex.Message);}};
   group.Items.Add(open);group.Items.Add(copy);if(hide!=null){var hidden=new MenuItem{Header="隐藏程序"};hidden.Click+=delegate{hide(row);};menu.Items.Add(hidden);}if(rename!=null){var edit=new MenuItem{Header="自定义进程名称"};edit.Click+=delegate{rename(row);};menu.Items.Add(edit);}if(args!=null){var edit=new MenuItem{Header="编辑启动参数"};edit.Click+=delegate{args(row);};menu.Items.Add(edit);}
   // Recycled rows often never open their menu. Do not subscribe to item
   // descriptors until it opens or they will outlive the row and its model.
   UiLanguage.LocalizeWhenOpened(menu);return menu;
  }
  internal static void AttachMenus(DataGrid grid,Action<string> report,Action<AppRow> hide=null,Action<AppRow> rename=null,Action<AppRow> args=null){grid.LoadingRow+=delegate(object sender,DataGridRowEventArgs e){var row=e.Row.Item as AppRow;if(row!=null){var menu=PathMenu(row,report,hide,rename,args);var owner=Window.GetWindow(grid);if(owner!=null)menu.Resources=owner.Resources;e.Row.ContextMenu=menu;}};}
  internal static AppRow Command(AppRow r){var copy=Copy(r);copy.Risk=r.Risk;copy.RiskReason=r.RiskReason;copy.ArgsKnown=r.ArgsKnown;copy.Processes=r.Processes.ToList();copy.ItemId=r.ItemId;copy.Running=r.Running;return copy;}
  internal static AppRow Copy(AppRow r){return new AppRow{Name=r.Name,OriginalName=r.OriginalName,LinkedLaunch=r.LinkedLaunch,ProcessName=r.ProcessName,Path=r.Path,Args=r.Args,Admin=r.Admin,Selected=r.Selected,ArgsKnown=r.ArgsKnown,Risk=r.Risk,Antivirus=r.Antivirus,RiskReason=r.RiskReason,ItemStatus=r.ItemStatus,State=r.State,Icon=r.Icon,Processes=r.Processes.ToList()};}
 }
}

