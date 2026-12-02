using System;
using System.Collections.Generic;
using System.IO;

namespace TrayLeaf {
 // Match executable identity, not editable names, folder names, or substrings.
 internal static class OfficePrograms {
  static readonly HashSet<string> editors=new HashSet<string>(StringComparer.OrdinalIgnoreCase){
   "wps","et","wpp","wpspdf","winword","excel","powerpnt","onenote","visio","msaccess","mspub","winproj",
   "soffice","soffice.bin","swriter","scalc","simpress","sdraw","sbase","desktopeditors",
   "photoshop","adobe premiere pro","afterfx","illustrator","indesign","audition",
   "lightroom","lightroomclassic","davinci resolve","resolve","blender","krita","acad"
  };
  internal static bool Matches(string process,string path){
   string name=String.IsNullOrWhiteSpace(path)?process:Path.GetFileName(path);
   if(String.IsNullOrWhiteSpace(name))return false;
   if(name.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))name=name.Substring(0,name.Length-4);
   return editors.Contains(name);
  }
 }
}
