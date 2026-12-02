using System;
using System.ComponentModel;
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
  static int Session(){using(var me=Process.GetCurrentProcess())return me.SessionId;}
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
    var path=new StringBuilder(32768);int n=path.Capacity;
    if(!QueryFullProcessImageName(h,0,path,ref n))throw new Win32Exception(Marshal.GetLastWin32Error());
    if(!String.Equals(id.Path,path.ToString(),StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("进程路径已变化，已阻止关闭");
    return h;
   }catch{h.Dispose();throw;}
  }
  internal static void End(SafeWaitHandle h){
   if(!TerminateProcess(h,1)){int error=Marshal.GetLastWin32Error();if(Exited(h,0))return;throw new Win32Exception(error);}
   if(!Exited(h,4000))throw new IOException("仍有同路径进程未退出");
  }
 }
}
