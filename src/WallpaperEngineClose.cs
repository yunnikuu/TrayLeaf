using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace TrayLeaf {
 internal static class WallpaperEngineClose {
  internal static bool Matches(string path){
   if(String.IsNullOrWhiteSpace(path))return false;
   string file=Path.GetFileName(path);
   if(!String.Equals(file,"wallpaper32.exe",StringComparison.OrdinalIgnoreCase)&&!String.Equals(file,"wallpaper64.exe",StringComparison.OrdinalIgnoreCase))return false;
   // The Steam install folder also identifies the application if Win32 version
   // information is unavailable. Custom install folders use the product name.
   if(String.Equals(Path.GetFileName(Path.GetDirectoryName(path)),"wallpaper_engine",StringComparison.OrdinalIgnoreCase))return true;
   try{return String.Equals(FileVersionInfo.GetVersionInfo(path).ProductName,"Wallpaper Engine",StringComparison.OrdinalIgnoreCase);}
   catch(IOException){return false;}catch(Win32Exception){return false;}catch(UnauthorizedAccessException){return false;}
  }
 }
}
