using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Forms=System.Windows.Forms;
using MediaColor=System.Windows.Media.Color;

namespace TrayLeaf {
 // A temporary input surface per monitor. No global hooks, desktop snapshots or background polling.
 internal sealed class ScreenPixelPicker : Forms.Form {
  [DllImport("user32.dll")]static extern bool GetPhysicalCursorPos(out Point p);
  [DllImport("user32.dll")]static extern IntPtr GetDC(IntPtr hwnd);
  [DllImport("user32.dll")]static extern int ReleaseDC(IntPtr hwnd,IntPtr dc);
  [DllImport("gdi32.dll")]static extern uint GetPixel(IntPtr dc,int x,int y);
  [DllImport("dwmapi.dll")]static extern int DwmFlush();
  readonly Action<Point?> finish;
  ScreenPixelPicker(Rectangle bounds,Action<Point?> action){
   finish=action;StartPosition=Forms.FormStartPosition.Manual;FormBorderStyle=Forms.FormBorderStyle.None;
   AutoScaleMode=Forms.AutoScaleMode.None;ShowInTaskbar=false;TopMost=true;KeyPreview=true;
   BackColor=Color.Black;Opacity=0.012;Bounds=bounds;Cursor=Forms.Cursors.Cross;
  }
  protected override void OnMouseUp(Forms.MouseEventArgs e){base.OnMouseUp(e);Point p;HandleRelease(e.Button,GetPhysicalCursorPos(out p)?(Point?)p:null);}
  internal void HandleRelease(Forms.MouseButtons button,Point? p){if(button==Forms.MouseButtons.Right)finish(null);else if(button==Forms.MouseButtons.Left)finish(p);}
  protected override bool ProcessCmdKey(ref Forms.Message m,Forms.Keys key){if(key==Forms.Keys.Escape){finish(null);return true;}return base.ProcessCmdKey(ref m,key);}
  sealed class Owner : Forms.IWin32Window {public IntPtr Handle{get;set;}}
  internal static MediaColor? ReadPixel(Point p){
   IntPtr dc=GetDC(IntPtr.Zero);if(dc==IntPtr.Zero)return null;
   try{uint raw=GetPixel(dc,p.X,p.Y);if(raw==UInt32.MaxValue)return null;return MediaColor.FromRgb((byte)raw,(byte)(raw>>8),(byte)(raw>>16));}
   finally{ReleaseDC(IntPtr.Zero,dc);}
  }
  internal static MediaColor? Pick(System.Windows.Window w){
   var hwnd=new WindowInteropHelper(w).EnsureHandle();
   var screens=Forms.Screen.AllScreens;var main=Forms.Screen.FromHandle(hwnd);
   var layers=new System.Collections.Generic.List<ScreenPixelPicker>();MediaColor? selected=null;bool ended=false,unreadable=false;
   Action<Point?> finish=p=>{
    if(ended)return;ended=true;
    try{if(p.HasValue){
     // Keep activation and Z-order unchanged until we read the underlying pixel.
     foreach(var layer in layers)layer.Opacity=0;
     DwmFlush();selected=ReadPixel(p.Value);unreadable=!selected.HasValue;
    }}finally{layers[0].DialogResult=Forms.DialogResult.OK;}
   };
   try{
    var first=new ScreenPixelPicker(main.Bounds,finish);layers.Add(first);
    foreach(var s in screens)if(s.DeviceName!=main.DeviceName)layers.Add(new ScreenPixelPicker(s.Bounds,finish));
    first.Shown+=delegate{for(int i=1;i<layers.Count;i++)layers[i].Show(first);first.Activate();};
    first.ShowDialog(new Owner{Handle=hwnd});
   }finally{for(int i=layers.Count-1;i>=0;i--){layers[i].Hide();layers[i].Dispose();}}
   if(unreadable)ModernDialog.Confirm(w,"无法读取该位置的颜色","",false);
   return selected;
  }
 }
}
