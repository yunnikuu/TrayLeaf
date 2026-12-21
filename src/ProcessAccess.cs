using System;
using System.ComponentModel;
using System.Collections.Generic;
using System.Threading;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace TrayLeaf {
 // Query identity, terminate and wait on the same handle. Do not request VM access or alter privileges.
 internal static class ProcessAccess {
  const uint QueryLimited=0x1000,Synchronize=0x100000,Terminate=1;
  [DllImport("kernel32.dll",SetLastError=true)]static extern SafeWaitHandle OpenProcess(uint rights,bool inherit,int pid);
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern bool QueryFullProcessImageName(SafeWaitHandle h,int flags,StringBuilder path,ref int length);
  [DllImport("kernel32.dll",SetLastError=true)]static extern bool GetProcessTimes(SafeWaitHandle h,out long created,out long exited,out long kernel,out long user);
  [DllImport("kernel32.dll",SetLastError=true)]static extern uint WaitForSingleObject(SafeWaitHandle h,uint ms);
  [DllImport("kernel32.dll",SetLastError=true)]static extern bool TerminateProcess(SafeWaitHandle h,uint code);
  [DllImport("kernel32.dll")]static extern bool ProcessIdToSessionId(int pid,out int session);
  internal static readonly int CurrentSession=Session();
  static int Session(){
   using(var me=Process.GetCurrentProcess()){
    int session;return ProcessIdToSessionId(me.Id,out session)?session:me.SessionId;
   }
  }
  internal static bool Interactive(int pid,int expected){int actual;return expected>0&&ProcessIdToSessionId(pid,out actual)&&actual==expected;}
  internal static bool Exited(SafeWaitHandle h,uint ms){uint result=WaitForSingleObject(h,ms);if(result==0)return true;if(result==258)return false;throw new Win32Exception(Marshal.GetLastWin32Error());}
  internal static SafeWaitHandle Open(Identity id,bool terminate){
   var h=OpenProcess(QueryLimited|Synchronize|(terminate?Terminate:0),false,id.Pid);
   int error=Marshal.GetLastWin32Error();
   if(h.IsInvalid){h.Dispose();if(error==87)return null;throw new Win32Exception(error);}
   try{
    if(Exited(h,0)){h.Dispose();return null;}
    long birth,exit,kernel,user;if(!GetProcessTimes(h,out birth,out exit,out kernel,out user))throw new Win32Exception(Marshal.GetLastWin32Error());
    if(id.Started<=0||DateTime.FromFileTimeUtc(birth).Ticks!=id.Started)throw new InvalidOperationException("PID 身份已变化或启动时间无法核实，已阻止关闭");
    // Query on the pinned handle. Most paths fit in 512 characters; grow only
    // on ERROR_INSUFFICIENT_BUFFER, never accept a prefix on failure.
    for(int capacity=512;;capacity*=2){
     var path=new StringBuilder(capacity);int n=capacity;
     if(QueryFullProcessImageName(h,0,path,ref n)){
      if(!String.Equals(id.Path,path.ToString(),StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("进程路径已变化，已阻止关闭");
      break;
     }
     int code=Marshal.GetLastWin32Error();
     if(code!=122||capacity>=32768)throw new Win32Exception(code);
    }
    return h;
   }catch{h.Dispose();throw;}
  }
  [DllImport("kernel32.dll",EntryPoint="K32EnumProcesses",ExactSpelling=true)]
  static extern bool EnumProcesses([Out] int[] pids,int capacityBytes,out int writtenBytes);
  // Access denied is not an exit result. Only a complete, fresh system PID list
  // can prove absence here; an unreadable path or an incomplete scan cannot.
  internal static HashSet<int> ConfirmDeniedExits(IEnumerable<Identity> denied){
   var pending=new HashSet<int>();var gone=new HashSet<int>();
   foreach(var id in denied)if(id.Pid>4&&id.Started>0&&!String.IsNullOrEmpty(id.Path))pending.Add(id.Pid);
   if(pending.Count==0)return gone;
   // Match End's exit window, shared by all denied PIDs of this app. Check
   // immediately, then back off while slow helpers finish their own cleanup.
   const int budgetMs=4000;
   var clock=Stopwatch.StartNew();var ids=new int[1024];
   try{
    while(pending.Count>0){
     int bytes,capacity=ids.Length*sizeof(int);
     if(!EnumProcesses(ids,capacity,out bytes)||bytes<=0||bytes>capacity||bytes%sizeof(int)!=0)break;
     if(bytes==capacity){
      if(ids.Length>=1048576)break;
      ids=new int[ids.Length*2];continue;
     }
     foreach(int pid in pending)if(Array.IndexOf(ids,pid,0,bytes/sizeof(int))<0)gone.Add(pid);
     pending.ExceptWith(gone);
     int elapsed=(int)clock.ElapsedMilliseconds;
     if(pending.Count==0||elapsed>=budgetMs)break;
     int interval=elapsed<500?50:elapsed<1500?125:250;
     Thread.Sleep(Math.Min(interval,budgetMs-elapsed));
    }
   }catch(EntryPointNotFoundException){} // Keep the original failure if unavailable.
   return gone;
  }
  internal static void End(SafeWaitHandle h){
   if(!TerminateProcess(h,1)){int error=Marshal.GetLastWin32Error();if(Exited(h,0))return;throw new Win32Exception(error);}
   if(!Exited(h,4000))throw new IOException("仍有同路径进程未退出");
  }
 }
}
