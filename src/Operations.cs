using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
namespace TrayLeaf {
 public sealed partial class OperationService {
  readonly Database db;
  public OperationService(Database database){db=database;}
  public long Prepare(List<AppRow> rows) {
   foreach(var r in rows) if(String.IsNullOrWhiteSpace(r.Path)||!File.Exists(r.Path))throw new IOException("无法保存可恢复的程序路径："+r.Name+"；未关闭任何程序");
   foreach(var row in rows)row.Args=ProcessService.LaunchArguments(row.Path,row.Args);
   long batch=db.Batch(rows);var ids=db.Query("SELECT id FROM items WHERE batch=? ORDER BY id",batch.ToString());
   for(int i=0;i<rows.Count;i++){rows[i].ItemId=Int64.Parse(ids[i][0]);rows[i].ItemStatus="prepared";}
   return batch;
  }
  public long PrepareLaunch(List<AppRow> rows){
   long batch=db.Batch(rows,false);var ids=db.Query("SELECT id FROM items WHERE batch=? ORDER BY id",batch.ToString());
   for(int i=0;i<rows.Count;i++){rows[i].ItemId=Int64.Parse(ids[i][0]);State(rows[i],"closed","");db.RememberLaunch(rows[i]);}return batch;
  }
  public void State(AppRow row,string state,string error) {db.Execute("UPDATE items SET status=?,error=? WHERE id=?",state,error??"",row.ItemId.ToString());row.ItemStatus=state;row.Error=error;}
  internal Func<string,bool> wallpaperEngineDetected=WallpaperEngineClose.Matches;
  internal Func<AppRow,int> wallpaperEngineExit=row=>ProcessService.Graceful(row,8000);
  string CloseWallpaperEngine(AppRow row){
   // Do not turn a clean-exit request into a termination: the app reports it as
   // an abnormal previous exit on the next launch.
   if(wallpaperEngineExit(row)>0){
    const string message="Wallpaper Engine 未正常退出，未强制结束；可通过其托盘图标退出";
    State(row,"closefailed",message);return "关闭失败："+message;
   }
   State(row,"closed","");return "已关闭";
  }
  string MarkClosed(AppRow row){
   State(row,"closed",row.RiskReason=="服务已保留"?row.RiskReason:"");return "已关闭";
  }
  string CloseFailure(AppRow row,Exception error){
   // Normal close and the manual post-check may also race with shutdown. Only
   // reconcile native access denial, never identity, policy or other failures.
   var win=error as Win32Exception;
   if(win!=null&&win.NativeErrorCode==5&&row.Processes.Count>0){
    var gone=ProcessAccess.ConfirmDeniedExits(row.Processes);
    if(row.Processes.All(id=>gone.Contains(id.Pid)))return MarkClosed(row);
   }
   State(row,"closefailed",error.Message);return "关闭失败："+error.Message;
  }
  public string Close(AppRow row,Func<AppRow,bool> permitForce) {
   if(row.Antivirus||Policy.IsAntivirus(row.ProcessName,row.Path)){State(row,"cancelled","杀毒类软件不支持关闭喵");return "杀毒类软件不支持关闭喵";}
   try {
    if(CanCloseAutomatically(row)&&wallpaperEngineDetected(row.Path))return CloseWallpaperEngine(row);
    bool ordinary=!row.Risk&&CanCloseAutomatically(row);int remaining;
    try{remaining=ProcessService.Graceful(row);}
    catch(Win32Exception){if(!ordinary)throw;remaining=1;}
    catch(InvalidOperationException){if(!ordinary)throw;remaining=1;}
    if(remaining>0) {
     if(row.Risk&&!permitForce(row)){State(row,"cancelled","已放弃强制关闭；可能已有部分同路径进程退出");return "已取消 / 部分退出";}
     if(ordinary)ProcessService.ForceVerifiedApp(row);else ProcessService.Force(row);
    }
    if(row.Processes.Any(ProcessService.Alive))throw new IOException("仍有同路径进程未退出");
    return MarkClosed(row);
   }catch(Exception ex){return CloseFailure(row,ex);}
  }
  public string Restore(AppRow row) {return Restore(row,null);}
  public string Restore(AppRow row,HashSet<string> runningPaths) {
   if(!row.CanRestore)return "该记录不可恢复";
   try {
    row.Args=ProcessService.LaunchArguments(row.Path,row.Args);db.RememberLaunch(row);
    if(runningPaths==null?ProcessService.IsRunning(row.Path):runningPaths.Contains(row.Path??"")){row.Running=true;row.Selected=false;State(row,"skipped","同路径程序已经运行，未重复启动");return "已在运行 / 跳过";}
    db.Execute("UPDATE items SET args=?,admin=? WHERE id=?",row.Args,row.Admin?"1":"0",row.ItemId.ToString());
    State(row,"launching","");ProcessService.Launch(row.Path,row.Args,row.Admin);
    // Shell/UAC 返回只说明请求成功，不保证应用继续运行。
    row.Running=null;if(runningPaths!=null)runningPaths.Add(row.Path);State(row,"launched","");return "已发送启动请求";
   }catch(TimeoutException ex){State(row,"uncertain",ex.Message);return "启动请求超时 / 需核查";}catch(Exception ex){State(row,"launchfailed",ex.Message);return "启动失败："+ex.Message;}
  }
  public void RefreshStatuses(IEnumerable<AppRow> rows,HashSet<string> runningPaths){
   foreach(var row in rows){bool running=!String.IsNullOrWhiteSpace(row.Path)&&runningPaths.Contains(row.Path);row.Running=running;
    if(running){bool started=row.ItemStatus=="started";State(row,started?"started":"running","");row.State=started?"启动成功":"已在运行";row.Selected=false;}
    else if(row.ItemStatus=="configured"){row.State="未运行 / 可启动";}
    else if(row.ItemStatus=="launchfailed"){row.State="启动失败";}
    else {State(row,"closed","");row.State="未运行 / 可启动";}
   }
  }
  static AppRow HistoryRow(string[] x){return new AppRow {ItemId=Int64.Parse(x[0]),Name=x[1],ProcessName=Path.GetFileName(x[2]),Path=x[2],Args=x[3],Admin=x[4]=="1",ItemStatus=x[5],State=StateText(x[5]),Selected=x[7]=="1",LinkedLaunch=x[8]=="1",RiskReason=x[6],Error=x[6],ArgsKnown=true};}
  public List<AppRow> History(long batch) {return db.Query("SELECT id,name,path,args,admin,status,error,chosen,linked FROM items WHERE batch=? ORDER BY id",batch.ToString()).Select(HistoryRow).ToList();}
  public static string StateText(string state){switch(state){case "closed":return "待恢复";case "launched":return "已发送启动请求";case "dispatched":return "成功发送请求";case "started":return "启动成功";case "running":return "已在运行";case "launchfailed":return "启动失败 / 可重试";case "closefailed":return "关闭失败";case "cancelled":return "关闭已取消";case "skipped":return "已在运行 / 跳过";case "uncertain":return "操作中断 / 需核查";default:return state;}}
  public void RecoverInterrupted(){db.Execute("UPDATE items SET status='uncertain',error='上次操作中断；请核查程序是否运行，必要时手动开启；' WHERE status IN ('prepared','launching','launched')");}
 }
}

