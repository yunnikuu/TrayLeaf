using System;using System.ComponentModel;using System.Globalization;using System.Linq;using System.Runtime.InteropServices;using System.Threading;using System.Windows;using System.Windows.Controls;using System.Windows.Media;using System.Windows.Threading;
namespace TrayLeaf {
 public sealed partial class Controller {
  int liveSettingsVisit;bool liveReady,liveSaving,styleReady,rescanAfterSettings;DispatcherTimer liveTimer;CheckBox linkedSwitch,closePrompt;bool startupAuto,startupAdmin;
  void Setup100(){NativeBackdrop.Attach(w);SetupAssociations();Click("ManageNamesButton",ManageNames);linkedSwitch=Get<CheckBox>("LinkProfilesInput");closePrompt=Get<CheckBox>("CloseWindowPromptInput");UpdateLinkedSwitch();closePrompt.IsChecked=Setting("closeWindowPrompt",true);
   startupAuto=Get<CheckBox>("AutoStartInput").IsChecked==true;startupAdmin=Get<CheckBox>("RunAsAdminInput").IsChecked==true;
   Get<ComboBox>("WindowStyleInput").SelectedIndex=WindowStylePreference.IndexFromStored((int)Number("windowStyle",0,0,3));Get<TextBox>("GradientStart").Text=db.Get("gradientStart","#182433");Get<TextBox>("GradientEnd").Text=db.Get("gradientEnd","#314D64");styleReady=true;
   SetupGradientEditor();
   Click("GradientStartPick",()=>PickGradient("GradientStart"));Click("GradientEndPick",()=>PickGradient("GradientEnd"));
   Get<ComboBox>("WindowStyleInput").SelectionChanged+=delegate{PreviewAppearance();};
   liveTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(220)};liveTimer.Tick+=delegate{liveTimer.Stop();SaveLiveSettings();};
   foreach(string n in new[]{"ConfirmCloseInput","ConfirmHideInput","ConfirmForceInput","ShowCandidates","MinimizeToTray","LaunchHidden","AutoStartInput","RunAsAdminInput","AutoCheckUpdateInput","LinkProfilesInput","CloseWindowPromptInput"}){var c=Get<CheckBox>(n);c.Checked+=delegate{ScheduleLiveSettings();};c.Unchecked+=delegate{ScheduleLiveSettings();};}
   foreach(string n in new[]{"FontFamilyInput","ThemeInput","AccentInput","WindowTintInput","LanguageInput","WindowStyleInput"})Get<ComboBox>(n).SelectionChanged+=delegate{ScheduleLiveSettings();};
   foreach(string n in new[]{"FontScaleInput","RadiusInput","BackgroundOpacity","BackgroundBlur"})Get<Slider>(n).ValueChanged+=delegate{ScheduleLiveSettings();};Get<TextBox>("BackgroundPath").TextChanged+=delegate{PreviewAppearance();ScheduleLiveSettings();};
   Get<Button>("SettingsProfiles").Click+=delegate{RefreshProfileLinks();};SetupAbout100();PreviewAppearance();liveReady=true;
   w.Closed+=delegate{FlushPalettePoint();FlushGradientPreferences();liveTimer.Stop();if(updateDownload!=null)updateDownload.Cancel();};
  }
  void ScheduleLiveSettings(){if(!liveReady||initializing||liveSaving)return;liveSettingsVisit=pageVisit;liveTimer.Stop();liveTimer.Start();}
  void SaveLiveSettings(){if(!liveReady||initializing||liveSaving)return;liveTimer.Stop();liveSaving=true;bool priorCandidates=Setting("candidates",false);try{SaveSettings();if(priorCandidates!=Setting("candidates",false)&&!demo){rescanAfterSettings=true;w.Dispatcher.BeginInvoke(new Action(RefreshLiveRecognition));}startupAuto=Get<CheckBox>("AutoStartInput").IsChecked==true;startupAdmin=Get<CheckBox>("RunAsAdminInput").IsChecked==true;VisitStatus(liveSettingsVisit,"设置已即时生效并自动保存");}catch(Exception ex){Get<CheckBox>("AutoStartInput").IsChecked=startupAuto;Get<CheckBox>("RunAsAdminInput").IsChecked=startupAdmin;editClose=closeKey;editRestore=restoreKey;Get<TextBox>("CloseHotkeyInput").Text=closeKey.ToString();Get<TextBox>("RestoreHotkeyInput").Text=restoreKey.ToString();Error(new InvalidOperationException("设置未能生效，失败项已还原："+ex.Message,ex));}finally{liveSaving=false;}}
  void RefreshLiveRecognition(){if(!rescanAfterSettings||busy||demo)return;rescanAfterSettings=false;Refresh();}
  void UpdateLinkedSwitch(){var toggle=Get<CheckBox>("LinkProfilesInput");if(toggle==null)return;bool old=liveSaving;liveSaving=true;try{toggle.IsChecked=db.LinkedProfilesEnabled;}finally{liveSaving=old;}}
  void RefreshProfileLinks(){var host=Get<StackPanel>("ProfileLinksHost");if(host==null)return;host.Children.Clear();var closes=db.ListSets("profile_close");if(closes.Count==0){host.Children.Add(FeatureUi.Label("暂无关闭配置，可在当前程序页保存配置",true));return;}foreach(var close in closes){long id=close.Id;var grid=new Grid{Margin=new Thickness(0,12,0,8)};grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});var label=FeatureUi.Label(close.Name,false);label.Tag="UserText";label.VerticalAlignment=VerticalAlignment.Center;grid.Children.Add(label);var options=db.ListSets("profile_restore");var none=new SavedSet{Id=0,Kind="unlinked",Name="不关联"};options.Insert(0,none);var combo=new ComboBox{ItemsSource=options,ItemTemplate=w.Resources["SavedCollectionLabel"] as DataTemplate,Margin=new Thickness(12,0,0,0)};combo.SelectedItem=options.FirstOrDefault(x=>x.Id==db.LinkedRestoreProfile(id))??none;ConfigureProfileSelection(combo,delegate{var restore=combo.SelectedItem as SavedSet;if(restore==null)return;Guard(delegate{if(restore.Id==0)db.Execute("DELETE FROM profile_links WHERE close_id=?",id.ToString());else db.LinkProfiles(id,restore.Id);Status("配置关联已更新");});});Grid.SetColumn(combo,1);grid.Children.Add(combo);host.Children.Add(grid);}}
  void HandleMainClose(object sender,CancelEventArgs e){if(exiting)return;e.Cancel=true;if(busy){Status("操作仍在进行中，完成后可退出；现在可最小化到托盘");HideToTray();return;}if(liveTimer!=null&&liveTimer.IsEnabled)SaveLiveSettings();bool minimize=Setting("closeWindowMinimize",true);if(Setting("closeWindowPrompt",true)){
    var d=CloseWindowDialog.Build(w);var choice=(CloseWindowChoice)d.Tag;d.ShowDialog();if(!choice.Minimize.HasValue)return;minimize=choice.Minimize.Value;db.Set("closeWindowMinimize",minimize?"1":"0");if(choice.Suppress.IsChecked==true){db.Set("closeWindowPrompt","0");if(closePrompt!=null)closePrompt.IsChecked=false;}
   }if(minimize)HideToTray();else{exiting=true;w.Dispatcher.BeginInvoke(new Action(Exit));}}
  string gradientStop;bool syncingGradient;
  void SetupGradientEditor(){
   var slider=Get<Slider>("GradientTransparency");slider.Value=Number("gradientTransparency",9,0,80);
   var panels=Get<Slider>("PanelTransparency");panels.Value=Number("panelTransparency",12,0,100);
   gradientSaveTimer=new DispatcherTimer(DispatcherPriority.Background,w.Dispatcher){Interval=TimeSpan.FromMilliseconds(300)};
   gradientSaveTimer.Tick+=delegate{if(!Get<Border>("GradientMixer").IsMouseCaptureWithin&&!slider.IsMouseCaptureWithin&&!panels.IsMouseCaptureWithin)FlushGradientPreferences();};
   panels.ValueChanged+=delegate{UpdatePanelLayers(panels.Value);QueueGradientPreference("panelTransparency",panels.Value.ToString(CultureInfo.InvariantCulture));};
   slider.ValueChanged+=delegate{UpdateGradientCanvas();QueueGradientPreference("gradientTransparency",slider.Value.ToString(CultureInfo.InvariantCulture));};
   foreach(string name in new[]{"GradientStart","GradientEnd"}){
    string stop=name;var input=Get<TextBox>(stop);
    input.TextChanged+=delegate{Color valid;if(!TryColor(input.Text,out valid)){if(canvasRamp!=null)Status("渐变色号需为 #RRGGBB，输入完成后自动生效");return;}RenderGradientStop(stop);UpdateGradientCanvas();QueueGradientPreference(stop=="GradientStart"?"gradientStart":"gradientEnd",input.Text);};RenderGradientStop(stop);
   }
  }
  DispatcherTimer gradientSaveTimer;
  readonly System.Collections.Generic.Dictionary<string,string> gradientEdits=new System.Collections.Generic.Dictionary<string,string>();
  void QueueGradientPreference(string key,string value){
   if(!liveReady||liveSaving)return;gradientEdits[key]=value;gradientSaveTimer.Stop();gradientSaveTimer.Start();
  }
  void FlushGradientPreferences(){
   if(gradientSaveTimer!=null)gradientSaveTimer.Stop();if(gradientEdits.Count==0)return;
   Guard(delegate{foreach(var kv in gradientEdits)db.Set(kv.Key,kv.Value);gradientEdits.Clear();});
  }
  void RenderGradientStop(string stop){
   Color c;if(!TryColor(Get<TextBox>(stop).Text,out c))return;
   Get<Border>(stop+"Swatch").Background=new SolidColorBrush(c);
   if(gradientStop!=stop)return;
   syncingGradient=true;try{Get<Slider>("GradientRed").Value=c.R;Get<Slider>("GradientGreen").Value=c.G;Get<Slider>("GradientBlue").Value=c.B;SyncColorField(c);}finally{syncingGradient=false;}
  }
  void EnsureGradientMixer(){
   var palette=Get<WrapPanel>("GradientPalette");
   if(palette.Children.Count!=0)return;
   SetupColorField();
   foreach(string channel in new[]{"Red","Green","Blue"})Get<Slider>("Gradient"+channel).ValueChanged+=delegate{
    if(syncingGradient||gradientStop==null)return;
    Get<TextBox>(gradientStop).Text=String.Format("#{0:X2}{1:X2}{2:X2}",(int)Get<Slider>("GradientRed").Value,(int)Get<Slider>("GradientGreen").Value,(int)Get<Slider>("GradientBlue").Value);
   };
   foreach(string hex in new[]{"#182433","#314D64","#256B63","#669786","#426D9A","#8277AA","#B87776","#D9B77C","#E6EBEF"}){
    string value=hex;Color color;TryColor(value,out color);
    var b=new Button{ToolTip=value,Margin=new Thickness(0,0,5,4),Padding=new Thickness(4),MinWidth=28,MinHeight=28,Content=new Border{Width=18,Height=18,CornerRadius=new CornerRadius(4),Background=new SolidColorBrush(color)}};
    System.Windows.Automation.AutomationProperties.SetName(b,value);
    b.Click+=delegate{if(gradientStop!=null)Get<TextBox>(gradientStop).Text=value;};palette.Children.Add(b);
   }
  }
  void PickGradient(string input){
   EnsureGradientMixer();
   FlushPalettePoint();gradientStop=gradientStop==input?null:input;
   Get<Border>("GradientMixer").Visibility=gradientStop==null?Visibility.Collapsed:Visibility.Visible;
   foreach(string stop in new[]{"GradientStart","GradientEnd"})Get<Button>(stop+"Pick").SetResourceReference(Control.BorderBrushProperty,gradientStop==stop?"Accent":"Line");
   if(gradientStop!=null)RenderGradientStop(gradientStop);
  }
  static bool TryColor(string input,out Color color){uint n;color=Colors.Transparent;
   if(input==null||input.Length!=7||input[0]!='#'||!UInt32.TryParse(input.Substring(1),NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out n))return false;
   color=Color.FromRgb((byte)(n>>16),(byte)(n>>8),(byte)n);return true;
  }
  static readonly double[] srgbLight=Enumerable.Range(0,256).Select(n=>{double x=n/255d;return x<=.04045?x/12.92:Math.Pow((x+.055)/1.055,2.4);}).ToArray();
  static double Lightness(Color c){return .2126*srgbLight[c.R]+.7152*srgbLight[c.G]+.0722*srgbLight[c.B];}
  static double Contrast(Color a,Color b){double x=Lightness(a),y=Lightness(b);return (Math.Max(x,y)+.05)/(Math.Min(x,y)+.05);}
  static Color LightGradientColor(Color color){
   // Preserve a little more hue after blending into the light canvas, not more glare.
   double l=.2126*color.R+.7152*color.G+.0722*color.B;
   Func<byte,byte> tint=x=>(byte)Math.Max(0,Math.Min(255,Math.Round(l+(x-l)*1.20)));
   return Color.FromRgb(tint(color.R),tint(color.G),tint(color.B));
  }
  LinearGradientBrush canvasRamp;bool rampDark;Color rampText,rampMuted,rampBase;
  void UpdateGradientCanvas(){
   if(canvasRamp==null)return;
   Color a,b;bool startOk=TryColor(Get<TextBox>("GradientStart").Text,out a),endOk=TryColor(Get<TextBox>("GradientEnd").Text,out b);
   // While typing an incomplete hex value, keep that stop's last valid color.
   if(startOk)lastStart=a;if(endOk)lastEnd=b;a=lastStart;b=lastEnd;
   if(!rampDark){a=LightGradientColor(a);b=LightGradientColor(b);}
   double amount=rampDark?.60:.24;
   while(amount>.02&&(Contrast(ThemeManager.Blend(a,rampBase,amount),rampText)<4.5||Contrast(ThemeManager.Blend(a,rampBase,amount),rampMuted)<4.5||Contrast(ThemeManager.Blend(b,rampBase,amount),rampText)<4.5||Contrast(ThemeManager.Blend(b,rampBase,amount),rampMuted)<4.5))amount-=.02;
   if(rampDark)amount*=.84;
   a=ThemeManager.Blend(a,rampBase,amount);b=ThemeManager.Blend(b,rampBase,amount);a.A=b.A=(byte)Math.Round(255*(1-Get<Slider>("GradientTransparency").Value/100.0));
   if(canvasRamp.IsFrozen){canvasRamp=canvasRamp.Clone();w.Resources["Canvas"]=canvasRamp;}
   var stops=canvasRamp.GradientStops;if(stops[0].Color!=a)stops[0].Color=a;if(stops[1].Color!=b)stops[1].Color=b;
  }
  Color lastStart=Color.FromRgb(24,36,51),lastEnd=Color.FromRgb(49,77,100);
  static readonly string[] panelKeys={"Canvas","Sidebar","Surface","Subtle","Hover","AutomationBacking"};
  static readonly byte[] panelDefault={228,171,224,221,237,184},panelPrevious={222,155,208,205,229,167};
  readonly SolidColorBrush[] panelLayers=new SolidColorBrush[panelKeys.Length];
  // Preserve each surface's visual weight. 12% matches the shipped default;
  // 18% restores the previous appearance. The slider endpoints are literal.
  static byte PanelAlpha(int index,double value){
   double t=Math.Max(0,Math.Min(100,value)),a=panelDefault[index],b=panelPrevious[index];
   return (byte)Math.Round(t<=12?255+(a-255)*t/12:t<=18?a+(b-a)*(t-12)/6:b*(100-t)/82);
  }
  void UpdatePanelLayers(double value){
   for(int i=0;i<panelLayers.Length;i++){
    var brush=panelLayers[i];if(brush==null)continue;var c=brush.Color;byte alpha=PanelAlpha(i,value);if(c.A==alpha)continue;
    c.A=alpha;
    if(brush.IsFrozen){var next=new SolidColorBrush(c);w.Resources[panelKeys[i]]=panelLayers[i]=next;}else brush.Color=c;
   }
  }
  void ApplyWindowStyle(){
   var popup=w.Resources["Surface"] as SolidColorBrush;
   if(popup!=null){var color=popup.Color;color.A=255;var solid=new SolidColorBrush(color);solid.Freeze();w.Resources["PopupSurface"]=solid;w.Resources["StatusSurface"]=solid;}
   if(!styleReady)return;
   int style=WindowStylePreference.StoredFromIndex(Get<ComboBox>("WindowStyleInput").SelectedIndex);
   bool glass=style==1,gradientMode=style==3;
   Get<StackPanel>("GradientOptions").Visibility=gradientMode?Visibility.Visible:Visibility.Collapsed;
   Get<StackPanel>("WindowTintOptions").Visibility=style==0?Visibility.Visible:Visibility.Collapsed;
   Get<Border>("BackgroundOptions").Visibility=style==0?Visibility.Visible:Visibility.Collapsed;
   var image=Get<Image>("BackgroundImage");image.Visibility=style==0?Visibility.Visible:Visibility.Collapsed;
   bool photo=style==0&&image.Source!=null&&image.Opacity>0;
   if(gradientMode){
    rampDark=ThemeManager.IsDark(Get<ComboBox>("ThemeInput").SelectedIndex.ToString());
    rampBase=rampDark?Color.FromRgb(21,27,26):Color.FromRgb(243,246,245);
    rampText=((SolidColorBrush)w.Resources["Text"]).Color;rampMuted=((SolidColorBrush)w.Resources["Muted"]).Color;
    if(!rampDark){rampMuted=ThemeManager.Blend(rampMuted,rampText,.60);w.Resources["Muted"]=new SolidColorBrush(rampMuted);}
    if(canvasRamp==null||canvasRamp.IsFrozen)canvasRamp=new LinearGradientBrush(lastStart,lastEnd,35);
    UpdateGradientCanvas();w.Resources["Canvas"]=canvasRamp;w.Resources["Sidebar"]=Brushes.Transparent;
   }else canvasRamp=null;
   var note=Get<TextBlock>("StyleConflictNote");note.Visibility=glass?Visibility.Visible:Visibility.Collapsed;
   w.Resources["GlassEnabled"]=glass;Get<Border>("BackgroundVeil").Opacity=photo?.12:0;
   // A single translucent backing, not a translucent container: glyphs and controls stay crisp.
   var automationTint=((SolidColorBrush)w.Resources["Surface"]).Color;automationTint.A=120;
   var plainBacking=new SolidColorBrush(automationTint);plainBacking.Freeze();w.Resources["AutomationBacking"]=plainBacking;
   var caption=new SolidColorBrush(ThemeManager.Blend(((SolidColorBrush)w.Resources["Text"]).Color,((SolidColorBrush)w.Resources["Muted"]).Color,.80));caption.Freeze();w.Resources["AutomationCaption"]=caption;
   Array.Clear(panelLayers,0,panelLayers.Length);
   Get<StackPanel>("PanelTransparencyOptions").Visibility=photo||gradientMode?Visibility.Visible:Visibility.Collapsed;
   if(glass||photo||gradientMode){
    double level=Get<Slider>("PanelTransparency").Value;
    for(int i=0;i<panelKeys.Length;i++){
     string key=panelKeys[i];var original=w.Resources[key] as SolidColorBrush;if(original==null||gradientMode&&(key=="Sidebar"||key=="Canvas"))continue;
     Color tint=original.Color;tint.A=glass?(byte)(key=="Canvas"?30:key=="Sidebar"?55:key=="Surface"||key=="AutomationBacking"?78:70):PanelAlpha(i,level);
     var brush=new SolidColorBrush(tint);if(glass)brush.Freeze();else panelLayers[i]=brush;w.Resources[key]=brush;
    }
   }
   if(glass)w.Resources["Muted"]=ThemeManager.Brush(ThemeManager.IsDark(Get<ComboBox>("ThemeInput").SelectedIndex.ToString())?"#DCE8E0":"#293C33");
   NativeBackdrop.ApplyAll(w,glass);
  }
 }
 internal static class WindowStylePreference {
  // Keep stored IDs stable: old 2 (acrylic) becomes glass; gradient remains 3.
  internal static int IndexFromStored(int value){return value==3?2:value==1||value==2?1:0;}
  internal static int StoredFromIndex(int value){return value==2?3:value==1?1:0;}
 }
 internal static class NativeBackdrop {
  [StructLayout(LayoutKind.Sequential)]struct Accent {public int State,Flags,Color,Animation;}
  [StructLayout(LayoutKind.Sequential)]struct Data {public int Attribute;public IntPtr Pointer;public int Size;}
  [DllImport("user32.dll")]static extern int SetWindowCompositionAttribute(IntPtr window,ref Data data);
  [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
  internal static bool SystemTransparencyEnabled(){try{using(var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))return Convert.ToInt32(key==null?1:key.GetValue("EnableTransparency",1))!=0;}catch{return true;}}
  internal static bool Enabled(Window w){return w.Resources.Contains("GlassEnabled")&&w.Resources["GlassEnabled"] is bool&&(bool)w.Resources["GlassEnabled"];}
  internal static void Attach(Window w){w.SourceInitialized+=delegate{Apply(w,Enabled(w));};}
  internal static void ApplyAll(Window owner,bool glass){Apply(owner,glass);if(Application.Current!=null)foreach(Window child in Application.Current.Windows)if(child!=owner&&Object.ReferenceEquals(child.Resources,owner.Resources))Apply(child,glass);}
  internal static void Apply(Window window,bool glass){
   var handle=new System.Windows.Interop.WindowInteropHelper(window).Handle;if(handle==IntPtr.Zero)return;
   // Layered windows keep rounded-edge pixels truly transparent, not black.
   if(window.AllowsTransparency){DesktopGlass.Set(window,glass);Chrome.Round(window,Chrome.Radius);return;}
   var chrome=System.Windows.Shell.WindowChrome.GetWindowChrome(window);if(chrome!=null)chrome.GlassFrameThickness=new Thickness(0);
   var source=System.Windows.Interop.HwndSource.FromHwnd(handle);if(source!=null&&source.CompositionTarget!=null)source.CompositionTarget.BackgroundColor=Colors.Transparent;
   try{int backdrop=1;DwmSetWindowAttribute(handle,38,ref backdrop,4);int dark=((SolidColorBrush)window.Resources["Text"]).Color.R>128?1:0;DwmSetWindowAttribute(handle,20,ref dark,4);int round=1;DwmSetWindowAttribute(handle,33,ref round,4);}catch(EntryPointNotFoundException){}
   // Native blur is a compatibility fallback. The live texture does not depend on it.
   var accent=new Accent{State=glass?3:0,Flags=0,Color=0};IntPtr pointer=Marshal.AllocHGlobal(Marshal.SizeOf(accent));try{Marshal.StructureToPtr(accent,pointer,false);var data=new Data{Attribute=19,Pointer=pointer,Size=Marshal.SizeOf(accent)};SetWindowCompositionAttribute(handle,ref data);}catch(EntryPointNotFoundException){}finally{Marshal.FreeHGlobal(pointer);}
   DesktopGlass.Set(window,glass);Chrome.Round(window,Chrome.Radius);
  }
 }
}
