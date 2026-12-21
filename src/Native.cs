using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
namespace TrayLeaf {
 public static class Native {
  [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr hwnd);
  public delegate bool EnumProc(IntPtr h,IntPtr p);
  [StructLayout(LayoutKind.Sequential)]public struct POINT {public int X,Y;}
  [StructLayout(LayoutKind.Sequential)]public struct RECT {public int Left,Top,Right,Bottom;}
  [StructLayout(LayoutKind.Sequential)]public struct ICONID {public uint cbSize;public IntPtr hWnd;public uint uID;public Guid guidItem;}
  [DllImport("user32.dll")]public static extern bool EnumWindows(EnumProc callback,IntPtr p);
  [DllImport("user32.dll")]static extern bool EnumChildWindows(IntPtr parent,EnumProc cb,IntPtr p);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]public static extern IntPtr FindWindow(string cls,string title);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string title);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]public static extern int GetClassName(IntPtr h,StringBuilder text,int n);
  [DllImport("user32.dll")]public static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
  [DllImport("user32.dll")]public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")]public static extern IntPtr GetWindow(IntPtr h,uint command);
  [DllImport("user32.dll")]public static extern IntPtr GetAncestor(IntPtr h,uint flags);
  [DllImport("user32.dll")]public static extern IntPtr WindowFromPoint(POINT p);
  [DllImport("user32.dll")]public static extern bool GetCursorPos(out POINT p);
  [DllImport("user32.dll")]public static extern short GetAsyncKeyState(int key);
  [DllImport("user32.dll")]public static extern bool PostMessage(IntPtr h,uint msg,IntPtr w,IntPtr l);
  [DllImport("user32.dll",SetLastError=true)]public static extern bool RegisterHotKey(IntPtr h,int id,uint mods,uint key);
  [DllImport("user32.dll")]public static extern bool UnregisterHotKey(IntPtr h,int id);
  [DllImport("user32.dll",SetLastError=true)]static extern IntPtr SendMessageTimeout(IntPtr h,uint msg,IntPtr w,IntPtr l,uint flags,uint timeout,out IntPtr result);
  [DllImport("kernel32.dll",SetLastError=true)]static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
  [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr handle);
  [DllImport("kernel32.dll",SetLastError=true)]static extern IntPtr VirtualAllocEx(IntPtr h,IntPtr addr,UIntPtr size,uint type,uint protect);
  [DllImport("kernel32.dll")]static extern bool VirtualFreeEx(IntPtr h,IntPtr addr,UIntPtr size,uint type);
  [DllImport("kernel32.dll",SetLastError=true)]static extern bool ReadProcessMemory(IntPtr h,IntPtr addr,byte[] buffer,int size,out IntPtr read);
  [DllImport("kernel32.dll",SetLastError=true)]static extern bool IsProcessCritical(IntPtr h,out bool critical);
  internal static bool KnownNonCritical(IntPtr handle){try{bool critical;return IsProcessCritical(handle,out critical)&&!critical;}catch(EntryPointNotFoundException){return false;}}
  [DllImport("shell32.dll")]static extern int Shell_NotifyIconGetRect(ref ICONID id,out RECT rect);
  [DllImport("shell32.dll")]static extern int SHGetKnownFolderPath(ref Guid id,uint flags,IntPtr token,out IntPtr path);
  public static uint Pid(IntPtr h){uint id;GetWindowThreadProcessId(h,out id);return id;}
  public static string Class(IntPtr h){var b=new StringBuilder(256);GetClassName(h,b,b.Capacity);return b.ToString();}
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern bool QueryFullProcessImageName(IntPtr process,int flags,System.Text.StringBuilder path,ref int size);
  // SystemBasicProcessInformation avoids allocating per-thread objects on every
  // automation tick. Older systems or an unfamiliar layout use the managed scan.
  [StructLayout(LayoutKind.Sequential)]
  struct BasicProcess {
   internal uint Next;
   internal IntPtr Id,ParentId;
   internal ulong Sequence;
   internal ushort NameBytes,MaxNameBytes;
   internal IntPtr Name;
  }
  [DllImport("ntdll.dll",ExactSpelling=true)]
  static extern int NtQuerySystemInformation(int kind,IntPtr buffer,int capacity,out int used);
  static volatile bool basicProcessUnavailable;
  internal static bool? MatchRunningPath(HashSet<string> paths){
   var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   foreach(string path in paths)names.Add(System.IO.Path.GetFileName(path));
   return WalkProcessNames((pid,name)=>names.Contains(name)&&paths.Contains(ProcessPath(pid)));
  }
  // true: predicate matched; false: completed; null: caller must fall back.
  internal static bool? WalkProcessNames(Func<int,string,bool> visit){
   if(basicProcessUnavailable||IntPtr.Size!=8)return null;
   const int BasicProcessInformation=252,LengthMismatch=unchecked((int)0xc0000004),InvalidClass=unchecked((int)0xc0000003);
   int header=Marshal.SizeOf(typeof(BasicProcess));
   for(int capacity=65536;capacity<=4*1024*1024;capacity*=2){
    IntPtr buffer=Marshal.AllocHGlobal(capacity);
    try{
     int used;int status=NtQuerySystemInformation(BasicProcessInformation,buffer,capacity,out used);
     if(status==LengthMismatch)continue;
     if(status==InvalidClass)basicProcessUnavailable=true;
     if(status!=0||used<header||used>capacity)return null;
     int offset=0;bool sawName=false;
     while(offset<=used-header){
      var entry=(BasicProcess)Marshal.PtrToStructure(IntPtr.Add(buffer,offset),typeof(BasicProcess));
      if(entry.Next!=0&&(entry.Next<header||entry.Next>used-offset-header))return null;
      if(entry.NameBytes!=0){
       long pos=entry.Name.ToInt64()-buffer.ToInt64();
       if((entry.NameBytes&1)!=0||entry.NameBytes>entry.MaxNameBytes||pos<0||pos>used-entry.NameBytes)return null;
       string name=Marshal.PtrToStringUni(entry.Name,entry.NameBytes/2);
       if(entry.Id.ToInt64()<0||entry.Id.ToInt64()>Int32.MaxValue)return null;
       sawName=true;
       if(visit((int)entry.Id,name))return true;
      }
      if(entry.Next==0)return sawName?(bool?)false:null;
      offset+=(int)entry.Next;
     }
     return null;
    }catch(EntryPointNotFoundException){basicProcessUnavailable=true;return null;}
    finally{Marshal.FreeHGlobal(buffer);}
   }
   return null;
  }
  [StructLayout(LayoutKind.Sequential)]
  struct MemoryCounters {
   internal uint Size,Faults;
   internal UIntPtr PeakWorkingSet,WorkingSet,PeakPaged,Paged,PeakNonPaged,NonPaged,Pagefile,PeakPagefile;
  }
  [DllImport("kernel32.dll",EntryPoint="K32GetProcessMemoryInfo",ExactSpelling=true)]
  static extern bool ReadMemoryCounters(IntPtr process,out MemoryCounters counters,uint size);
  public static string ProcessPath(int pid){
   IntPtr process=OpenProcess(0x1000,false,(uint)pid);if(process==IntPtr.Zero)return null;
   try{return ImagePath(process);}finally{CloseHandle(process);}
  }
  // Read identity and optional working set on one query-only handle. A missing
  // reading is unknown, never a zero working set or proof of termination.
  internal static string LiveIdentity(int pid,bool memory,StringBuilder scratch,out long started,out long bytes){
   started=0;bytes=-1;IntPtr h=OpenProcess(0x1000,false,(uint)pid);if(h==IntPtr.Zero)return null;
   try{
    long birth,end,kernel,user;
    if(GetProcessTimes(h,out birth,out end,out kernel,out user)&&birth>0)started=DateTime.FromFileTimeUtc(birth).Ticks;
    MemoryCounters counters;
    if(memory&&ReadMemoryCounters(h,out counters,(uint)Marshal.SizeOf(typeof(MemoryCounters))))bytes=(long)counters.WorkingSet.ToUInt64();
    return ImagePath(h,scratch);
   }finally{CloseHandle(h);}
  }
  static string ImagePath(IntPtr process,StringBuilder scratch=null){
    const int InsufficientBuffer=122;
    for(int capacity=512;capacity<=32768;capacity*=2){
     int size=capacity;var path=capacity==512&&scratch!=null?scratch.Clear():new StringBuilder(capacity);
     if(QueryFullProcessImageName(process,0,path,ref size))return path.ToString();
     if(Marshal.GetLastWin32Error()!=InsufficientBuffer)break;
    }
    return null;
  }
  [DllImport("kernel32.dll")]static extern bool GetProcessTimes(IntPtr process,out long start,out long exit,out long kernel,out long user);
  public static bool Critical(uint pid){long unused;return ReadProcessIdentity(pid,out unused);}
  internal static bool ReadProcessIdentity(uint pid,out long started){
   started=0;IntPtr h=OpenProcess(0x1000,false,pid);if(h==IntPtr.Zero)return false;
   try{
    long birth,exit,kernel,user;
    if(GetProcessTimes(h,out birth,out exit,out kernel,out user)&&birth>0)started=DateTime.FromFileTimeUtc(birth).Ticks;
    bool critical;return IsProcessCritical(h,out critical)&&critical;
   }catch(EntryPointNotFoundException){return false;}finally{CloseHandle(h);}
  }
  public static bool IconRect(IntPtr hwnd,uint uid,Guid guid){ICONID n=new ICONID{cbSize=(uint)Marshal.SizeOf(typeof(ICONID)),hWnd=hwnd,uID=uid,guidItem=guid};RECT r;return Shell_NotifyIconGetRect(ref n,out r)==0&&r.Right>r.Left&&r.Bottom>r.Top;}
  public static string ExpandKnownFolder(string path){if(String.IsNullOrEmpty(path))return "";path=Environment.ExpandEnvironmentVariables(path);if(path.StartsWith("{")){int end=path.IndexOf('}');Guid guid;if(end>0&&Guid.TryParse(path.Substring(0,end+1),out guid)){IntPtr p;if(SHGetKnownFolderPath(ref guid,0,IntPtr.Zero,out p)==0){try{return Marshal.PtrToStringUni(p)+path.Substring(end+1);}finally{Marshal.FreeCoTaskMem(p);}}}}return path;}
  public static Dictionary<uint,List<IntPtr>> WindowOwners(){var all=new Dictionary<uint,List<IntPtr>>();Action<IntPtr> add=delegate(IntPtr h){uint p=Pid(h);if(!all.ContainsKey(p))all[p]=new List<IntPtr>();if(all[p].Count<256)all[p].Add(h);};EnumWindows(delegate(IntPtr h,IntPtr p){add(h);EnumChildWindows(h,delegate(IntPtr c,IntPtr q){add(c);return true;},IntPtr.Zero);return true;},IntPtr.Zero);IntPtr last=IntPtr.Zero;for(int i=0;i<4096;i++){last=FindWindowEx(new IntPtr(-3),last,null,null);if(last==IntPtr.Zero)break;add(last);}return all;}
  public static HashSet<int> VisiblePids(){var ids=new HashSet<int>();EnumWindows(delegate(IntPtr h,IntPtr p){string c=Class(h);if(IsWindowVisible(h)&&GetWindow(h,4)==IntPtr.Zero&&c!="Shell_TrayWnd"&&c!="Progman"&&c!="WorkerW"&&c!="NotifyIconOverflowWindow"&&c!="TopLevelWindowForOverflowXamlIsland")ids.Add((int)Pid(h));return true;},IntPtr.Zero);return ids;}
  public static HashSet<int> ToolbarPids(){var ids=new HashSet<int>();foreach(string cls in new[]{"Shell_TrayWnd","NotifyIconOverflowWindow","Shell_SecondaryTrayWnd"}){IntPtr root=FindWindow(cls,null);if(root==IntPtr.Zero)continue;EnumChildWindows(root,delegate(IntPtr h,IntPtr p){if(Class(h)!="ToolbarWindow32")return true;IntPtr count;if(SendMessageTimeout(h,0x418,IntPtr.Zero,IntPtr.Zero,2,400,out count)==IntPtr.Zero)return true;IntPtr process=OpenProcess(0x38|0x1000,false,Pid(h));if(process==IntPtr.Zero)return true;IntPtr mem=VirtualAllocEx(process,IntPtr.Zero,(UIntPtr)32,0x3000,4);try{if(mem==IntPtr.Zero)return true;for(int i=0;i<Math.Min(count.ToInt64(),256);i++){IntPtr result,read;if(SendMessageTimeout(h,0x417,(IntPtr)i,mem,2,400,out result)==IntPtr.Zero||result==IntPtr.Zero)continue;byte[] button=new byte[32];if(!ReadProcessMemory(process,mem,button,32,out read)||read.ToInt64()!=32)continue;long data=BitConverter.ToInt64(button,16);if(data==0)continue;byte[] tray=new byte[16];if(!ReadProcessMemory(process,new IntPtr(data),tray,16,out read))continue;IntPtr owner=new IntPtr(BitConverter.ToInt64(tray,0));uint id=Pid(owner);if(id!=0)ids.Add((int)id);}}finally{if(mem!=IntPtr.Zero)VirtualFreeEx(process,mem,UIntPtr.Zero,0x8000);CloseHandle(process);}return true;},IntPtr.Zero);}return ids;}
 }
}
