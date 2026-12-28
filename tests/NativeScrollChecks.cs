using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
namespace TempTray {
class ScrollReview {
 static T Field<T>(PopupWindow p,string n){return (T)typeof(PopupWindow).GetField(n,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(p);}
 static void Pump(int ms){var frame=new DispatcherFrame();var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(ms)};timer.Tick+=delegate{timer.Stop();frame.Continue=false;};timer.Start();Dispatcher.PushFrame(frame);}
 static void Check(bool ok,string s){if(!ok)throw new Exception(s);Console.WriteLine("PASS "+s);}
 static void Run(bool small) {
  Loc.SetLanguage("en");var cfg=new AppConfig();
  var snap=new SensorSnapshot{CpuName="Synthetic CPU",GpuName="Synthetic GPU",CpuTempAvailable=true,GpuTempAvailable=true,CpuTempC=48,GpuTempC=55,CpuLoadAvailable=true,GpuLoadAvailable=true,CpuLoadPercent=18,GpuLoadPercent=9,CpuCoreTempsC=new int[]{46,48,45,47,44,46,45,43},CpuTempHistory=new float[]{36,42,45,48},GpuTempHistory=new float[]{52,53,55,55},CpuLoadHistory=new float[]{12,15,12,18},GpuLoadHistory=new float[]{7,10,9,9}};
  var popup=new PopupWindow(cfg){Title="TempTray scrollbar fixture (no real sensors)",ShowActivated=false,Topmost=false,Opacity=0,Left=-4000,Top=-3000,IsHitTestVisible=false};
  popup.UpdateSnapshot(snap);
  var scroll=Field<ScrollViewer>(popup,"_tabScroll");
  Rect work=new Rect(-5000,-4000,2000,small?360:1200),widget=new Rect(-3100,work.Bottom+5,120,40);
  var sw=Stopwatch.StartNew();int visibleFrames=0,badFrames=0;
  Action sample=delegate {
    if(popup.IsVisible&&popup.Opacity>=.99){
      visibleFrames++;
      bool bar=scroll.ComputedVerticalScrollBarVisibility==Visibility.Visible;
      if(bar!=small)badFrames++;
      Console.WriteLine((small?"small ":"normal ")+sw.ElapsedMilliseconds+"ms opacity="+popup.Opacity+" bar="+scroll.ComputedVerticalScrollBarVisibility+" extent/viewport="+scroll.ExtentHeight+"/"+scroll.ViewportHeight);
    }
  };
  var polling=new DispatcherTimer(DispatcherPriority.Render){Interval=TimeSpan.FromMilliseconds(20)};
  polling.Tick+=delegate{sample();};polling.Start();
  popup.ShowPreparedPopup(widget,work,false);
  Check(popup.Opacity==0,"opening uses transparent native HWND until final layout");
  Pump(125);
  Check(popup.Opacity==1&&popup.IsVisible,"final layout revealed");
  Check(visibleFrames>0&&badFrames==0&&scroll.ComputedVerticalScrollBarVisibility==(small?Visibility.Visible:Visibility.Collapsed),"cold Overview every revealed frame has correct scrollbar");
  if(small){scroll.ScrollToVerticalOffset(40);Pump(35);Check(scroll.VerticalOffset>0&&scroll.ExtentHeight>scroll.ViewportHeight,"small window retains usable scrollbar");}
  badFrames=0;visibleFrames=0;popup.SelectGraphsTab(true);Pump(280);popup.SelectGraphsTab(false);Pump(280);polling.Stop();
  Check(visibleFrames>0&&badFrames==0,"both tab transitions and return to Overview keep proper scrollbar without transient");
  popup.ClosePopup();popup.ShowPreparedPopup(widget,work,false);popup.ClosePopup();Pump(45);
  Check(!popup.IsVisible,"closed before reveal stays hidden");
  popup.ShowPreparedPopup(widget,work,false);Pump(120);
  Check(popup.IsVisible&&popup.Opacity==1&&scroll.ComputedVerticalScrollBarVisibility==(small?Visibility.Visible:Visibility.Collapsed),"reopen after cancelling first reveal remains correct");
  popup.Close();
 }
 [STAThread] static void Main(){Run(false);Run(true);}
}
}
