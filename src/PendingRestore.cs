using System;
using System.Collections.Generic;
using System.Linq;

namespace TrayLeaf {
 public sealed partial class Database {
  // This boundary belongs to the current app session, like pending_restore.
  bool rollPendingAtNextClose;
  void InitializePendingRestore(){lock(gate){Execute("BEGIN IMMEDIATE");try{
   Execute("CREATE TABLE IF NOT EXISTS pending_restore(source TEXT PRIMARY KEY COLLATE NOCASE,item_id INTEGER NOT NULL REFERENCES items(id) ON DELETE CASCADE)");
   Execute("CREATE TABLE IF NOT EXISTS previous_restore(item_id INTEGER PRIMARY KEY REFERENCES items(id) ON DELETE CASCADE)");
   // Older builds must not backfill past closes into a new session on downgrade.
   if(Get("pendingRestoreMigrated","0")!="1")Set("pendingRestoreMigrated","1");
   Execute("COMMIT");
  }catch{Execute("ROLLBACK");throw;}}}
  internal const string LatestPending="SELECT MAX(i.id) id FROM pending_restore p JOIN items i ON i.id=p.item_id GROUP BY i.path COLLATE NOCASE";
  internal bool ResolveRestoredPending(IEnumerable<AppRow> attempted,HashSet<string> running){
   var results=attempted.ToList();if(results.Count==0)return false;
   var resolved=new HashSet<string>(running,StringComparer.OrdinalIgnoreCase);
   foreach(var r in results)if(r.ItemStatus=="started"||r.ItemStatus=="dispatched"||r.ItemStatus=="skipped"||r.ItemStatus=="running")resolved.Add(r.Path);
   lock(gate){Execute("BEGIN IMMEDIATE");try{
    var current=Query("SELECT i.id,i.path FROM items i JOIN ("+LatestPending+") t ON t.id=i.id");
    bool changed=current.Count!=0||Query("SELECT 1 FROM previous_restore LIMIT 1").Count!=0;
    Execute("DELETE FROM previous_restore");
    foreach(var row in current)if(resolved.Contains(row[1]))Execute("DELETE FROM pending_restore WHERE item_id IN (SELECT id FROM items WHERE path=? COLLATE NOCASE)",row[1]);
    Execute("COMMIT");
    rollPendingAtNextClose=current.Any(row=>!resolved.Contains(row[1]));
    return changed;
   }catch{Execute("ROLLBACK");throw;}}
  }
  internal bool PendingRolloverScheduled{get{lock(gate)return rollPendingAtNextClose;}}
  void RollPendingBeforeClose(HashSet<string> running){
   var current=Query("SELECT i.id,i.path FROM items i JOIN ("+LatestPending+") t ON t.id=i.id");
   foreach(var row in current)if(running==null||!running.Contains(row[1])){
    RemovePreviousPendingPath(row[1]);
    Execute("INSERT OR IGNORE INTO previous_restore(item_id) VALUES(?)",row[0]);
   }
   Execute("DELETE FROM pending_restore");
  }
  void RemovePreviousPendingPath(string path){
   Execute("DELETE FROM previous_restore WHERE item_id IN (SELECT id FROM items WHERE path=? COLLATE NOCASE)",path);
  }
  internal void AddPendingRestore(string source,long id){
   Execute("INSERT OR REPLACE INTO pending_restore(source,item_id) VALUES(?,?)",source,id.ToString());
  }
 }
 public sealed partial class OperationService {
  internal List<AppRow> PendingHistory(){
   return db.Query("SELECT i.id,i.name,i.path,i.args,i.admin,i.status,i.error,i.chosen,i.linked FROM items i JOIN ("+Database.LatestPending+") latest ON latest.id=i.id ORDER BY i.id DESC").Select(HistoryRow).ToList();
  }
  internal List<AppRow> LastPendingHistory(){
   return db.Query("SELECT i.id,i.name,i.path,i.args,i.admin,i.status,i.error,i.chosen,i.linked FROM previous_restore p JOIN items i ON i.id=p.item_id ORDER BY i.id DESC").Select(x=>{
    var row=HistoryRow(x);row.Running=false;
    if(row.ItemStatus!="launchfailed"&&row.ItemStatus!="uncertain"){row.ItemStatus="closed";row.State=StateText("closed");}
    return row;
   }).ToList();
  }
  internal bool ResolvePending(IEnumerable<AppRow> rows,HashSet<string> runningPaths){return db.ResolveRestoredPending(rows,runningPaths);}
 }
}
