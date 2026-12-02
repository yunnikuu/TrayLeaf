using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace TrayLeaf {
 public sealed partial class Controller {
  double paletteHue,paletteSat,paletteValue;bool fromField;
  bool pointQueued;double queuedSat,queuedValue;string queuedStop;
  readonly TranslateTransform paletteCursor=new TranslateTransform();
  double paintedHue=Double.NaN;
  void QueuePalettePoint(double s,double v){
   if(gradientStop==null)return;queuedSat=s;queuedValue=v;queuedStop=gradientStop;
   if(!pointQueued){pointQueued=true;CompositionTarget.Rendering+=OnPaletteRender;}
  }
  void OnPaletteRender(object sender,EventArgs e){FlushPalettePoint();}
  void FlushPalettePoint(){
   if(!pointQueued)return;CompositionTarget.Rendering-=OnPaletteRender;pointQueued=false;
   if(queuedStop==gradientStop)SetPalettePoint(queuedSat,queuedValue);
  }
  void SetupColorField(){
   var field=Get<Grid>("GradientField");var hue=Get<Slider>("GradientHue");
   Get<Border>("GradientMarker").RenderTransform=paletteCursor;
   Action<Point> queue=p=>{if(field.ActualWidth>0&&field.ActualHeight>0)QueuePalettePoint(p.X/field.ActualWidth,1-p.Y/field.ActualHeight);};
   field.MouseLeftButtonDown+=(s,e)=>{field.Focus();field.CaptureMouse();queue(e.GetPosition(field));FlushPalettePoint();e.Handled=true;};
   field.MouseMove+=(s,e)=>{if(field.IsMouseCaptured&&e.LeftButton==MouseButtonState.Pressed)queue(e.GetPosition(field));};
   field.MouseLeftButtonUp+=(s,e)=>{if(field.IsMouseCaptured){queue(e.GetPosition(field));FlushPalettePoint();field.ReleaseMouseCapture();e.Handled=true;}};
   field.LostMouseCapture+=delegate{FlushPalettePoint();};field.Unloaded+=delegate{FlushPalettePoint();};
   field.KeyDown+=(s,e)=>{double step=(Keyboard.Modifiers&ModifierKeys.Shift)!=0?.1:.01;
    if(e.Key==Key.Left||e.Key==Key.Right)SetPalettePoint(paletteSat+(e.Key==Key.Left?-step:step),paletteValue);
    else if(e.Key==Key.Down||e.Key==Key.Up)SetPalettePoint(paletteSat,paletteValue+(e.Key==Key.Down?-step:step));else return;e.Handled=true;};
   field.SizeChanged+=delegate{PlaceColorMarker();};
   hue.ValueChanged+=delegate{if(!syncingGradient&&gradientStop!=null){paletteHue=hue.Value;SetPalettePoint(paletteSat,paletteValue);}};
   Click("GradientDropper",delegate{
    if(gradientStop==null)return;string stop=gradientStop;
    Color? pixel=ScreenPixelPicker.Pick(w);if(pixel.HasValue&&stop==gradientStop)Get<TextBox>(stop).Text=RgbHex(pixel.Value);
   });
  }
  static string RgbHex(Color color){return String.Format("#{0:X2}{1:X2}{2:X2}",color.R,color.G,color.B);}
  static Color FieldColor(double h,double s,double v){
   double a=(h%360)/60, c=v*s, x=c*(1-Math.Abs(a%2-1)),m=v-c;
   double r=0,g=0,b=0;switch((int)a){
    case 0:r=c;g=x;break;case 1:r=x;g=c;break;case 2:g=c;b=x;break;
    case 3:g=x;b=c;break;case 4:r=x;b=c;break;default:r=c;b=x;break;
   }return Color.FromRgb((byte)Math.Round((r+m)*255),(byte)Math.Round((g+m)*255),(byte)Math.Round((b+m)*255));
  }
  void PlaceColorMarker(){
   var field=Get<Grid>("GradientField");var marker=Get<Border>("GradientMarker");
   paletteCursor.X=Math.Max(0,field.ActualWidth-marker.Width)*paletteSat;
   paletteCursor.Y=Math.Max(0,field.ActualHeight-marker.Height)*(1-paletteValue);
  }
  void DrawColorField(){
   if(paintedHue!=paletteHue){paintedHue=paletteHue;var brush=new SolidColorBrush(FieldColor(paletteHue,1,1));brush.Freeze();Get<Grid>("GradientField").Background=brush;}PlaceColorMarker();
  }
  void SetPalettePoint(double s,double v){
   if(gradientStop==null)return;paletteSat=Math.Max(0,Math.Min(1,s));paletteValue=Math.Max(0,Math.Min(1,v));
   var input=Get<TextBox>(gradientStop);string hex=RgbHex(FieldColor(paletteHue,paletteSat,paletteValue));
   if(input.Text!=hex){fromField=true;try{input.Text=hex;}finally{fromField=false;}}
   DrawColorField();
  }
  void SyncColorField(Color c){
   if(fromField)return;
   double r=c.R/255.0,g=c.G/255.0,b=c.B/255.0, hi=Math.Max(r,Math.Max(g,b)),lo=Math.Min(r,Math.Min(g,b)),d=hi-lo;
   if(d>0){paletteHue=(360+60*(hi==r?(g-b)/d:hi==g?2+(b-r)/d:4+(r-g)/d))%360;}
   paletteValue=hi;paletteSat=hi==0?0:d/hi;Get<Slider>("GradientHue").Value=paletteHue;DrawColorField();
  }
 }
}
