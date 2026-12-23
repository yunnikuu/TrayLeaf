using System;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace TrayLeaf {
 internal static class TablePresentation {
  internal static void Configure(Window window,params DataGrid[] grids) {
   Action fit=delegate {foreach(var grid in grids){grid.RowHeight=Double.NaN;grid.MinRowHeight=Math.Ceiling(Math.Max(58,window.FontFamily.LineSpacing*window.FontSize*2+20));grid.ColumnHeaderHeight=Double.NaN;foreach(var column in grid.Columns){
    string header=Convert.ToString(column.Header);if(header.Length==0)continue;
    double minimum=Measure(window,header)+52;
    if(column.SortMemberPath=="Source"||column.SortMemberPath=="Source.Source")minimum=Math.Max(minimum,SourceMinimum(window));
    if(column.SortMemberPath=="State")minimum=Math.Max(minimum,grid.Name=="ProcessGrid"?140:180);
     if(column.SortMemberPath=="MemoryMB")minimum=Math.Max(minimum,Measure(window,"123,456 MB")+28);
    // A user can resize every column, but not below the label/value safety width.
    double floor=column.Width.IsStar?(grid.Name=="RestoreGrid"?230:170):80;
    column.MinWidth=Math.Max(floor,Math.Ceiling(minimum));
   }}};
   fit();
   window.DpiChanged+=delegate{fit();};
   DependencyPropertyDescriptor.FromProperty(FrameworkElement.LanguageProperty,typeof(Window)).AddValueChanged(window,delegate{fit();});
   DependencyPropertyDescriptor.FromProperty(Control.FontFamilyProperty,typeof(Window)).AddValueChanged(window,delegate{fit();});
   DependencyPropertyDescriptor.FromProperty(Control.FontSizeProperty,typeof(Window)).AddValueChanged(window,delegate{fit();});
  }
  // Reserve cell padding, TextBlock margins and pixel rounding even before a row is realized.
  internal static double SourceMinimum(Window window){
   double width=0;
   foreach(var label in new[]{"通知区域","任务栏窗口","全部进程","托盘候选","自定义","历史记录"})
    width=Math.Max(width,Measure(window,UiLanguage.Text(label)));
   return Math.Ceiling(width)+24;
  }
  static double Measure(Window window,string text){return new FormattedText(text,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface(window.FontFamily,FontStyles.Normal,FontWeights.Normal,FontStretches.Normal),window.FontSize,Brushes.Black,VisualTreeHelper.GetDpi(window).PixelsPerDip).WidthIncludingTrailingWhitespace;}
 }
}
