using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TempTray
{
    // Alternate test entry point: only synthetic data and offscreen WPF.
    // No HardwareMonitor constructor/Poll, no real configuration, no driver, no setup/updater.
    internal static class OfflineChecks
    {
        private static int checks;
        static void Check(bool value,string label)
        { if(!value)throw new Exception(label); ++checks; }
        static void Same(string got,string want,string label)
        { Check(string.Equals(got,want,StringComparison.Ordinal),label+" (got '"+got+"', expected '"+want+"')"); }
        static T Field<T>(object instance,string name) where T:class
        {
            var f=instance.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Instance);
            Check(f!=null,"Missing field "+name);
            return (T)f.GetValue(instance);
        }
        static string VisibleText(DependencyObject root)
        {
            var label=root as TextBlock;
            if(label!=null)return label.Text+" ";
            var sb=new System.Text.StringBuilder();
            foreach(object child in LogicalTreeHelper.GetChildren(root))
            {
                var node=child as DependencyObject;
                if(node!=null)sb.Append(VisibleText(node));
            }
            return sb.ToString();
        }
        static SensorSnapshot Sample()
        {
            return new SensorSnapshot {
                Timestamp=DateTime.UtcNow,CpuName="Fixture CPU",GpuName="Fixture GPU",
                CpuTempAvailable=true,CpuTempC=63,CpuMinTempC=37,CpuMaxTempC=78,
                CpuCoreTempsC=new[]{45,46,47,48,49,50,51,52},
                CpuLoadPercent=37,CpuPowerW=42.5,CpuClockGhz=4.2,
                CpuLoadAvailable=true,CpuPowerAvailable=true,CpuClockAvailable=true,
                GpuTempAvailable=true,GpuTempC=57,GpuMinTempC=32,GpuMaxTempC=73,
                GpuLoadPercent=24,GpuMemLoadPercent=20,GpuVramUsedBytes=2UL*1024*1024*1024,GpuVramTotalBytes=8UL*1024*1024*1024,
                GpuPowerW=62,GpuFanPercent=0,GpuFanAvailable=true,GpuClockMhz=1700,GpuMemClockMhz=7000,
                GpuLoadAvailable=true,GpuMemLoadAvailable=true,GpuVramAvailable=true,GpuVramTotalAvailable=true,GpuPowerAvailable=true,GpuClockAvailable=true,GpuMemClockAvailable=true,
                CpuTempHistory=new[]{44f,51f,63f},GpuTempHistory=new[]{41f,53f,57f},
                CpuLoadHistory=new[]{5f,12f,37f},GpuLoadHistory=new[]{0f,9f,24f},
                CpuStatusText="valid fixture CPU sensor",GpuStatusText="valid fixture GPU sensor"
            };
        }
        static void ConfigAndThermalFormatting()
        {
            var cfg=new AppConfig();var absent=new SensorSnapshot();
            Check(!absent.CpuTempAvailable&&!absent.GpuTempAvailable&&absent.CpuMinTempC==-1&&absent.GpuMaxTempC==-1,
                  "Default snapshot keeps unavailable sensors and unknown extrema");
            string a=Theme.FormatTemp(99,false,true);Check(a.IndexOfAny("0123456789".ToCharArray())<0,"No invented unavailable temperature");
            Same(Theme.FormatTemp(63,true,false),"63","Real temperature formatting");
            Same(Theme.FormatTemp(0,true,false),"0","Availability flag distinguishes a real zero readout");
            var p=Palette.Create(false);
            Check(Theme.GetTempAccentColor(40,false,cfg,false)==Theme.GetTempAccentColor(120,false,cfg,false),
                  "Unavailable sensor doesn't produce fake heat alert");
            Check(Theme.GetTempAccentColor(cfg.WarmTemp,true,cfg,false)!=Theme.GetTempAccentColor(cfg.CriticalTemp,true,cfg,false),
                  "Actual warning and critical temperatures have distinct accents");
            Color color;
            Check(AppConfig.TryParseHexRgb("#112233",out color)&&color==Color.FromRgb(17,34,51),"Valid custom theme RGB");
            Check(!AppConfig.TryParseHexRgb("#abcd",out color)&&!AppConfig.TryParseHexRgb("oops",out color),"Invalid color safely rejected");
            foreach(WidgetLayoutMode mode in new[]{WidgetLayoutMode.Stacked,WidgetLayoutMode.Horizontal,WidgetLayoutMode.Compact})
            {cfg.SetLayoutMode(mode);Check(cfg.GetLayoutMode()==mode,"Widget layout enum round trips "+mode);}
            cfg.Layout="invalid";Check(cfg.GetLayoutMode()==WidgetLayoutMode.Stacked,"Unknown widget mode safely falls back");
        }
        static void NativeMath()
        {
            int t;
            ulong valid=(1UL<<31)|(37UL<<16);
            Check(SensorValue.TryDecodeIntelDts(valid,100,out t)&&t==63,"Intel digital thermal reading requires status-valid bit and actual TjMax");
            Check(!SensorValue.TryDecodeIntelDts(37UL<<16,100,out t),"Invalid MSR reading cannot report CPU temperature");
            Check(!SensorValue.TryDecodeIntelDts(valid,0,out t),"No verified TjMax means no CPU temperature");
            Check(!SensorValue.TryDecodeIntelDts((1UL<<31)|(127UL<<16),100,out t),"Negative or implausible CPU result rejected");
            Check(SensorValue.IsTemperature(63)&&!SensorValue.IsTemperature(0)&&!SensorValue.IsTemperature(150)&&!SensorValue.IsTemperature(double.NaN)&&!SensorValue.IsTemperature(double.PositiveInfinity),"Temperature validation rejects impossible/unavailable values");
            Check(SensorValue.IsPercent(0)&&SensorValue.IsPercent(100)&&!SensorValue.IsPercent(-1)&&!SensorValue.IsPercent(101)&&!SensorValue.IsPercent(double.NaN),"Percent validation accepts genuine idle zero and rejects bad values");
            double val;
            Check(SensorValue.TryCpuLoad(100,300,100,150,400,150,out val)&&Math.Abs(val-66.6667)<0.001,"CPU delta subtracts idle included in kernel");
            Check(SensorValue.TryCpuLoad(100,300,100,150,350,100,out val)&&val==0,"Genuine CPU idle reports available zero load");
            Check(!SensorValue.TryCpuLoad(100,300,100,90,350,100,out val),"Reset or decreasing counter rejected");
            Check(!SensorValue.TryCpuLoad(100,300,100,100,300,100,out val),"No elapsed CPU delta is unknown not zero");
            Check(!SensorValue.TryCpuLoad(100,300,100,300,350,100,out val),"Idle cannot exceed total CPU elapsed");
            Check(SensorValue.TryCounterPower(1000,2000,0.01,2.0,out val)&&Math.Abs(val-5.0)<0.001,"RAPL energy delta converted to watts");
            Check(SensorValue.TryCounterPower(uint.MaxValue-9,10,0.1,1.0,out val)&&Math.Abs(val-2.0)<0.001,"One legitimate 32-bit RAPL wrap handled");
            Check(!SensorValue.TryCounterPower(100,200,0,1.0,out val)&&!SensorValue.TryCounterPower(100,200,0.1,0,out val),"Invalid energy unit/time never produce watts");
            Check(!SensorValue.TryCounterPower(500000,2,0.01,1.0,out val),"Implausible counter reset not giant fake wattage");
            Same(HardwareMonitor.ShortenCpuName(null),"CPU","Missing hardware identity is generic CPU, never fake model");
            Same(GpuNameHelper.Shorten(null),"GPU","Missing hardware identity is generic GPU, never fake RTX");
        }
        static void InputLanguageFlyout()
        {
            const string cls = "Windows.UI.Core.CoreWindow";
            const string windows = @"C:\Windows";
            const string host = windows + @"\SystemApps\MicrosoftWindows.Client.CBS_cw5n1h2txyewy\TextInputHost.exe";
            Check(TaskbarInterop.IsWindowsInputHostIdentity(cls,host,windows),"System text input flyout recognized");
            Check(!TaskbarInterop.IsWindowsInputHostIdentity("NotCoreWindow",host,windows),"Unexpected host class rejected");
            Check(!TaskbarInterop.IsWindowsInputHostIdentity(cls,@"C:\Temp\TextInputHost.exe",windows),"Unrelated copy with matching name rejected");
            Check(!TaskbarInterop.IsWindowsInputHostIdentity(cls,host.Replace("TextInputHost","SearchHost"),windows),"Other shell apps keep normal behavior");
            Check(TaskbarInterop.InputHostOcclusionOverride(true,true,true,true,true,false,false,false,false)==false,"All taskbar samples visible during input flyout");
            Check(TaskbarInterop.InputHostOcclusionOverride(true,true,false,false,false,true,true,true,false)==false,"Input host may intercept all taskbar samples without hiding the widget");
            Check(TaskbarInterop.InputHostOcclusionOverride(true,true,false,false,false,true,true,true,true)==true,"Input flyout does not reveal a widget hidden over fullscreen");
            Check(TaskbarInterop.InputHostOcclusionOverride(true,true,true,false,true,false,true,false,false)==false,"Every sample accounted for by taskbar or input host");
            Check(!TaskbarInterop.InputHostOcclusionOverride(true,true,false,false,false,false,false,false,false).HasValue,"Unrelated physical coverage is not overridden");
            Check(!TaskbarInterop.InputHostOcclusionOverride(true,true,false,false,false,true,false,true,false).HasValue,"Mixed unrelated coverage keeps normal behavior");
            Check(!TaskbarInterop.InputHostOcclusionOverride(true,true,true,false,false,false,false,true,false).HasValue,"Even one unrelated sample falls through normal policy");
            Check(!TaskbarInterop.InputHostOcclusionOverride(true,false,true,true,true,false,false,false,false).HasValue,"Input flyout on another monitor keeps normal behavior");
            Check(!TaskbarInterop.InputHostOcclusionOverride(false,true,true,true,true,false,false,false,false).HasValue,"Ordinary foreground changes keep normal behavior");
        }

        static void InputSwitchDismissOverlay()
        {
            const string cls = "Shell_InputSwitchDismissOverlay";
            const string windows = @"C:\Windows";
            const string explorer = windows + @"\explorer.exe";
            Check(TaskbarInterop.IsExplorerInputSwitchSurfaceIdentity(cls,explorer,windows,42,42,true),"Explorer input switch dismissal surface recognized");
            Check(!TaskbarInterop.IsExplorerInputSwitchSurfaceIdentity("Shell_TrayWnd",explorer,windows,42,42,true),"Other Explorer classes not treated as input overlays");
            Check(!TaskbarInterop.IsExplorerInputSwitchSurfaceIdentity(cls,@"C:\Temp\explorer.exe",windows,42,42,true),"Untrusted explorer path rejected");
            Check(!TaskbarInterop.IsExplorerInputSwitchSurfaceIdentity(cls,@"C:\Windows\System32\explorer.exe",windows,42,42,true),"Incorrect explorer installation path rejected");
            Check(!TaskbarInterop.IsExplorerInputSwitchSurfaceIdentity(cls,explorer,windows,43,42,true),"Different Explorer PID not trusted");
            Check(!TaskbarInterop.IsExplorerInputSwitchSurfaceIdentity(cls,explorer,windows,42,42,false),"Overlay on another monitor not trusted");
            Check(!TaskbarInterop.IsExplorerInputSwitchSurfaceIdentity(cls,explorer,windows,0,0,true),"Unavailable PID not trusted");
            Check(TaskbarInterop.InputSwitchSurfaceOcclusionOverride(false,false,false,true,true,true,false)==false,"All three sample roots are dismissal overlay while unrelated app stays foreground");
            Check(TaskbarInterop.InputSwitchSurfaceOcclusionOverride(false,false,false,true,true,true,true)==true,"Previously hidden widget is not shown over fullscreen");
            Check(TaskbarInterop.InputSwitchSurfaceOcclusionOverride(true,false,true,false,true,false,false)==false,"Mixed taskbar and verified overlay coverage preserves widget");
            Check(!TaskbarInterop.InputSwitchSurfaceOcclusionOverride(true,false,false,false,true,false,false).HasValue,"Unrelated or off-monitor sample falls through normal policy");
            Check(!TaskbarInterop.InputSwitchSurfaceOcclusionOverride(false,false,false,true,false,true,false).HasValue,"Mixed overlay and unrelated coverage does not override");
            Check(!TaskbarInterop.InputSwitchSurfaceOcclusionOverride(true,true,true,false,false,false,false).HasValue,"No dismissal overlay keeps normal behavior");

            const string topLevel = "Shell_InputSwitchTopLevelWindow";
            Check(TaskbarInterop.IsExplorerInputSwitchSurfaceIdentity(topLevel,explorer,windows,42,42,true),"Explorer input switch top-level surface recognized");
            Check(!TaskbarInterop.IsExplorerInputSwitchSurfaceIdentity(topLevel,@"C:\Temp\explorer.exe",windows,42,42,true),"Top-level surface wrong process image rejected");
            Check(!TaskbarInterop.IsExplorerInputSwitchSurfaceIdentity(topLevel,explorer,windows,43,42,true),"Top-level surface wrong PID rejected");
            Check(!TaskbarInterop.IsExplorerInputSwitchSurfaceIdentity(topLevel,explorer,windows,42,42,false),"Top-level surface wrong monitor rejected");
            Check(!TaskbarInterop.IsExplorerInputSwitchSurfaceIdentity("Shell_InputSwitchUnrelated",explorer,windows,42,42,true),"Input switch prefix alone not trusted");
            foreach (bool initiallyHidden in new[]{false,true})
            {
                bool state = initiallyHidden;
                Check(!TaskbarInterop.InputSwitchSurfaceOcclusionOverride(true,true,true,false,false,false,state).HasValue,
                    "Normal taskbar before input switch uses normal fullscreen policy");
                string[] phases = {topLevel,cls};
                foreach (string phase in phases)
                {
                    bool match = TaskbarInterop.IsExplorerInputSwitchSurfaceIdentity(phase,explorer,windows,42,42,true);
                    // Reproduce trace: all samples hit first the top-level surface, then dismiss surface.
                    // Ordinary no-taskbar-hit fallback hides; verified surface maintains prior state.
                    state = TaskbarInterop.InputSwitchSurfaceOcclusionOverride(false,false,false,match,match,match,state) ?? true;
                    Check(state==initiallyHidden,"Preserve prior state through "+phase+" (hidden="+initiallyHidden+")");
                }
                bool top = TaskbarInterop.IsExplorerInputSwitchSurfaceIdentity(topLevel,explorer,windows,42,42,true);
                bool dismiss = TaskbarInterop.IsExplorerInputSwitchSurfaceIdentity(cls,explorer,windows,42,42,true);
                state = TaskbarInterop.InputSwitchSurfaceOcclusionOverride(false,false,false,top,dismiss,dismiss,state) ?? true;
                Check(state==initiallyHidden,"Exact traced mixed TopLevel and two Dismiss roots preserve prior state");
                state = TaskbarInterop.InputSwitchSurfaceOcclusionOverride(false,true,false,top,false,dismiss,state) ?? true;
                Check(state==initiallyHidden,"Mixed top-level, taskbar, and dismiss roots preserve prior state");
                // Once normal samples return, the override must release state to normal fullscreen policy.
                Check(!TaskbarInterop.InputSwitchSurfaceOcclusionOverride(true,true,true,false,false,false,state).HasValue,
                    "Normal taskbar after input switch releases prior-state override");
            }
        }

        static void ExpandedLanguages()
        {
            string[] codes={"en","ru","uk","es","pt-br","de","fr"};
            Check(Loc.SupportedLanguages.Length==7&&new HashSet<string>(Loc.SupportedLanguages).SetEquals(codes),"All seven locales advertised");
            string[] cultures={"en-US","ru-RU","uk-UA","es-ES","pt-BR","de-DE","fr-FR"};
            var old=Thread.CurrentThread.CurrentUICulture;
            try
            {
                for(int i=0;i<codes.Length;i++)
                {
                    Loc.SetLanguage(codes[i]);Same(Loc.LanguageCode,codes[i],"Explicit locale");
                    Check(!string.IsNullOrEmpty(Loc.GetLanguageName(codes[i])),"Language name present for "+codes[i]);
                    string cancel=Loc.T("\u041e\u0442\u043c\u0435\u043d\u0430","Cancel");
                    if(i>0)Check(cancel!="Cancel","Cancel localized in "+codes[i]);
                    Thread.CurrentThread.CurrentUICulture=new CultureInfo(cultures[i]);Loc.SetLanguage("auto");
                    Same(Loc.LanguageCode,codes[i],"Windows culture follows "+codes[i]);
                }
                Loc.SetLanguage(" PT ");Same(Loc.LanguageCode,"pt-br","Legacy casefolded Portuguese resolves Brazilian locale");
                Loc.SetLanguage("uk");Same(Loc.T("r","e","u"),"u","Explicit Ukrainian translation");
                Loc.SetLanguage("de");Same(Loc.T("r","unknown fixture string"),"unknown fixture string","Unknown literal falls back harmlessly");
            }
            finally{Thread.CurrentThread.CurrentUICulture=old;Loc.SetLanguage("en");}
        }
        static void ExitHoverParity()
        {
            var p=new PopupWindow(new AppConfig());
            try
            {
                foreach(bool light in new[]{false,true})
                {
                    p.SetTheme(light);
                    var exit=Field<Button>(p,"_btnExit");
                    var hover=exit.Template.Triggers[0] as Trigger;
                    Check(hover!=null&&hover.Property==Button.IsMouseOverProperty&&Equals(hover.Value,true),"Exit hover uses only mouse-over state");
                    Check(hover.Setters.Count==1,"Exit hover leaves the normal border and foreground intact like CodexTray");
                    var setter=hover.Setters[0] as Setter;
                    Check(setter!=null&&setter.Property==Border.BackgroundProperty&&setter.TargetName=="bd"&&((SolidColorBrush)setter.Value).Color==Color.FromArgb(0x36,0xEF,0x44,0x44),"Exit hover matches CodexTray's exact red in both themes");
                    Check(((SolidColorBrush)exit.Background).Color==(light?Color.FromArgb(0xE0,0xFF,0xFF,0xFF):Color.FromRgb(0x23,0x26,0x2E)),"Exit idle background is unchanged");
                    var normal=Field<Button>(p,"_btnStyle");
                    var normalHover=normal.Template.Triggers[0] as Trigger;
                    Check(normalHover!=null&&normalHover.Setters.Count==2&&((SolidColorBrush)((Setter)normalHover.Setters[0]).Value).Color==(light?Color.FromRgb(0xFF,0xFF,0xFF):Color.FromRgb(0x2C,0x31,0x3D)),"Non-danger hover is unchanged");
                }
            }
            finally { p.Close(); }
        }
        static void UiSnapshot(string dir)
        {
            Loc.SetLanguage("en");var cfg=new AppConfig();
            var p=new PopupWindow(cfg);
            p.SetTheme(false);
            var valid=Sample();p.UpdateSnapshot(valid);
            var overview=Field<Border>(p,"_overviewPage");
            var graphs=Field<Border>(p,"_graphsPage");
            var chart=Field<SparklineGraph>(p,"_cpuChart");
            var loadchart=Field<SparklineGraph>(p,"_gpuLoadChart");
            Check(!p.GraphsTabSelected&&overview.Visibility==Visibility.Visible&&graphs.Visibility==Visibility.Collapsed,
                  "Metrics tab initially visible, graphs only on demand");
            Check(Field<TextBlock[]>(p,"_coreValLabels").Length==8&&Field<TextBlock[]>(p,"_coreValLabels")[7].Text.Contains("52"),"Eight real CPU fixture core labels present");
            Check(Field<TextBlock>(p,"_cpuTempText").Text.Contains("63")&&Field<TextBlock>(p,"_gpuTempText").Text.Contains("57"),"Both valid temperature readings display accurately");
            Check(Field<TextBlock>(p,"_cpuLoadText").Text.Contains("37%")&&Field<TextBlock>(p,"_gpuLoadText").Text.Contains("24%"),"Both valid loads display accurately");
            p.SelectGraphsTab(true);
            Check(p.GraphsTabSelected&&overview.Visibility==Visibility.Collapsed&&graphs.Visibility==Visibility.Visible,"Graphs segregated from overview metrics");
            Check(object.ReferenceEquals(chart,Field<SparklineGraph>(p,"_cpuChart"))&&object.ReferenceEquals(loadchart,Field<SparklineGraph>(p,"_gpuLoadChart")),
                  "Switching tabs preserves graph instances/history");
            Check(Field<float[]>(chart,"_values").Length==3&&Field<float[]>(loadchart,"_values").Length==3,"Both current history fixture series retained");
            valid.CpuTempHistory=new[]{44f,51f,63f,60f};
            p.UpdateSnapshot(valid);
            Check(Field<float[]>(chart,"_values").Length==4,"Chart still updates on graphs tab");
            p.SelectGraphsTab(false);
            Check(overview.Visibility==Visibility.Visible&&graphs.Visibility==Visibility.Collapsed,"Return to overview with same sensor data");
            var content=(FrameworkElement)p.Content;
            content.Measure(new Size(408,1400));content.Arrange(new Rect(0,0,408,content.DesiredSize.Height));
            double style=Field<Button>(p,"_btnStyle").ActualWidth,autostart=Field<Button>(p,"_btnAutostart").ActualWidth,exit=Field<Button>(p,"_btnExit").ActualWidth;
            Check(style>20&&Math.Abs(style-autostart)<=1&&Math.Abs(style-exit)<=1,"Three footer buttons have equal widths");
            var src=Path.Combine(dir,"portrait-source.png");
            p.SetPreviewPortrait(CustomPortrait.Load(src));
            Check(Field<Image>(p,"_portraitImage").Source!=null&&Field<Image>(p,"_portraitImage").Visibility==Visibility.Visible&&
                  Field<FrameworkElement>(p,"_portraitFallback").Visibility==Visibility.Collapsed,"Synthetic custom portrait appears in its card");
            p.SetPreviewPortrait(null);
            Check(Field<FrameworkElement>(p,"_portraitFallback").Visibility==Visibility.Visible&&Field<Image>(p,"_portraitImage").Visibility==Visibility.Collapsed,"No custom portrait falls back to original icon");

            var unknown=new SensorSnapshot{CpuName="Fake stale",CpuTempC=84,CpuLoadPercent=88,CpuPowerW=99,CpuClockGhz=4.2,
                GpuTempC=91,GpuLoadPercent=77,GpuPowerW=99,GpuClockMhz=1700,GpuVramTotalBytes=8UL*1024*1024*1024};
            p.UpdateSnapshot(unknown);
            Check(NoDigits(Field<TextBlock>(p,"_cpuTempText").Text)&&NoDigits(Field<TextBlock>(p,"_gpuTempText").Text),"Unavailable CPU/GPU temperature never displays a stale or fabricated temperature");
            Check(NoDigits(Field<TextBlock>(p,"_cpuLoadText").Text)&&NoDigits(Field<TextBlock>(p,"_gpuLoadText").Text),"Unavailable load never displays fake zero or stale value");
            Check(NoDigits(Field<TextBlock>(p,"_cpuPowerText").Text)&&NoDigits(Field<TextBlock>(p,"_gpuPowerText").Text)&&
                  NoDigits(Field<TextBlock>(p,"_cpuClockText").Text)&&NoDigits(Field<TextBlock>(p,"_gpuClockText").Text),
                  "Unavailable watts and clocks never show numbers merely because stale numeric fields survive");
            Check(NoDigits(Field<TextBlock>(p,"_gpuVramText").Text),"Unverified stale VRAM capacity cannot be displayed as real");
            // GPU backend can know the installed dedicated capacity without knowing current usage.
            unknown.GpuVramTotalAvailable=true;p.UpdateSnapshot(unknown);
            string vram=Field<TextBlock>(p,"_gpuVramText").Text;
            Check((vram.Contains("- /")||vram.Contains("\u2014 /"))&&vram.Contains("8"),
                  "Known GPU capacity shown without inventing current VRAM usage: "+vram);
            unknown.GpuVramTotalAvailable=false;unknown.GpuVramTotalBytes=0;p.UpdateSnapshot(unknown);
            Check(NoDigits(Field<TextBlock>(p,"_gpuVramText").Text),"Unknown GPU capacity and usage shown as unknown");
            unknown.CpuLoadAvailable=true;unknown.CpuLoadPercent=0;unknown.GpuLoadAvailable=true;unknown.GpuLoadPercent=0;
            unknown.CpuPowerAvailable=true;unknown.CpuPowerW=0;unknown.GpuFanAvailable=true;unknown.GpuFanPercent=0;
            p.UpdateSnapshot(unknown);
            Check(Field<TextBlock>(p,"_cpuLoadText").Text.Contains("0%")&&Field<TextBlock>(p,"_gpuLoadText").Text.Contains("0%"),"Real idle zero is valid, distinct from unavailable");
            Check(Field<TextBlock>(p,"_cpuPowerText").Text.Contains("0")&&Field<TextBlock>(p,"_gpuFanText").Text.Contains("0%"),"Available zero watt and zero RPM percent preserved");
            p.Close();
        }
        static bool NoDigits(string value){return value.IndexOfAny("0123456789".ToCharArray())<0;}
        static void DockContract()
        {
            Check(TaskbarInterop.DockLeftPropName=="TempTray_DockLeftPx"&&TaskbarInterop.DockTrayLeftPropName=="TempTray_DockTrayLeftPx"&&
                  TaskbarInterop.DockUpdatedMsgName=="TempTray_DockUpdated_v1"&&TaskbarInterop.DockPropOffset==0x10000,
                  "Shared CodexTray dock protocol remains byte-for-byte compatible");
            // Algebraic simulation at 100%, 125%, 150%, and a negative monitor origin.
            foreach(double scale in new[]{1.0,1.25,1.5,2.0})
            {
                int tray=-100, w=(int)Math.Round(96*scale),gap=(int)Math.Round(4*scale);
                int tempLeft=tray-gap-w, encoded=tempLeft+TaskbarInterop.DockPropOffset;
                int trayMoved=tray+31, decoded=encoded-TaskbarInterop.DockPropOffset+(trayMoved-tray);
                int codexRight=decoded-gap;
                Check(codexRight<decoded&&decoded+w==trayMoved-gap,"Dock geometry keeps widgets adjacent, non-overlapping at scale "+scale);
            }
            var work=new Rect(-1920,40,1920,1000);var widget=new Rect(-250,1048,100,40);
            Rect bounds=PopupWindow.ComputePopupBounds(widget,work,408,720);
            Check(bounds.Right-12==widget.Right&&bounds.Bottom-12==work.Bottom-8,"Popup above bottom taskbar anchors visible edges, including negative monitor origin");
            Rect shorter=PopupWindow.ComputePopupBounds(widget,work,408,390);
            Check(shorter.Bottom==bounds.Bottom&&shorter.Right==bounds.Right&&shorter.Top>bounds.Top,"Popup content height changes without moving bottom/right anchor");
            widget=new Rect(-250,0,100,40);
            bounds=PopupWindow.ComputePopupBounds(widget,work,408,450);
            Check(bounds.Top+12==widget.Bottom+8&&bounds.Right-12==widget.Right,"Top taskbar places popup below widget");
            widget=new Rect(-1910,1050,100,40);
            bounds=PopupWindow.ComputePopupBounds(widget,work,408,400);
            Check(bounds.Left+12>=work.Left+8&&bounds.Right-12<=work.Right-8,"Near left screen edge visible popup clamps inside work area");
        }
        static void UpdatePolicy(string dir)
        {
            Version version;string tag;
            Check(UpdateChecker.TryReleaseTag("v2.0.0",out version)&&version==new Version(2,0,0,0),"Strict stable version parses");
            foreach(string invalid in new[]{null,"v02.0.0","v2.0","v2.0.0-beta","v2.0.0.1","v2.0.0/../bad","v2.0.0?x=1","V2.0.0","v999999.0.0"})
                Check(!UpdateChecker.TryReleaseTag(invalid,out version),"Malformed/prerelease tag rejected");
            string releaseRoot="https://github.com/MagInIimo/TempTray/releases/";
            string assetUrl=releaseRoot+"download/v2.0.0/TempTray.exe", page=releaseRoot+"tag/v2.0.0";
            Check(UpdateChecker.TryReleaseRedirect(page,out tag)&&tag=="v2.0.0","Exact repository release redirect accepted");
            foreach(string invalid in new[]{page.Replace("https://","http://"),page.Replace("github.com","github.com.evil.example"),page.Replace("MagInIimo","different"),page+"#fragment",page+"?param=1",page.Replace("/tag/","/download/")})
                Check(!UpdateChecker.TryReleaseRedirect(invalid,out tag),"Untrusted release redirect rejected");
            string digest=new string('a',64);
            Check(UpdateChecker.IsSha256(digest)&&!UpdateChecker.IsSha256(new string('z',64))&&!UpdateChecker.IsSha256(new string('0',63)),"SHA-256 requires full hexadecimal digest");
            string asset="{\"name\":\"TempTray.exe\",\"state\":\"uploaded\",\"browser_download_url\":\""+assetUrl+"\",\"digest\":\"sha256:"+digest+"\",\"size\":256000}";
            string meta="{\"tag_name\":\"v2.0.0\",\"draft\":false,\"prerelease\":false,\"assets\":["+asset+"]}";
            VerifiedRelease release;
            Check(UpdateChecker.TryParseReleaseMetadata(meta,"v2.0.0",out release)&&release.Version==new Version(2,0,0,0)&&release.Sha256==digest&&release.DownloadUrl==assetUrl&&release.Size==256000,
                  "Stable exact executable asset has trusted tag/url/hash and bounded declared length");
            foreach(string invalid in new[]{
                meta.Replace("\"draft\":false","\"draft\":true"),meta.Replace("\"prerelease\":false","\"prerelease\":true"),
                meta.Replace("v2.0.0","v9.0.0"),meta.Replace("TempTray.exe","Other.exe"),
                meta.Replace("uploaded","new"),meta.Replace(assetUrl,"https://attacker.example/file.exe"),
                meta.Replace(digest,new string('X',64)),meta.Replace("sha256:","md5:"),meta.Replace("256000","10"),
                meta.Replace("256000","999999999"),meta.Replace(asset,asset+","+asset)})
                Check(!UpdateChecker.TryParseReleaseMetadata(invalid,"v2.0.0",out release),"Update metadata mismatch rejects unsigned or ambiguous asset");
            foreach(string uri in new[]{assetUrl,"https://release-assets.githubusercontent.com/immutable-id?signature=fixture","https://objects.githubusercontent.com/asset"})
                Check(UpdateChecker.IsAssetRedirect(new Uri(uri),assetUrl),"Expected HTTPS repository CDN redirect");
            foreach(string uri in new[]{"http://release-assets.githubusercontent.com/asset","https://release-assets.githubusercontent.com.attacker.example/asset","https://github.com/other.exe","https://user@release-assets.githubusercontent.com/asset","https://release-assets.githubusercontent.com:8443/asset","https://release-assets.githubusercontent.com/asset#fragment"})
                Check(!UpdateChecker.IsAssetRedirect(new Uri(uri),assetUrl),"Unexpected redirect never downloaded");
            string local=Path.Combine(dir,"portrait-source.png");string hash;
            using(var sha=System.Security.Cryptography.SHA256.Create())hash=BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(local))).Replace("-","").ToLowerInvariant();
            Check(UpdateChecker.HasHash(local,hash)&&!UpdateChecker.HasHash(local,new string('0',64)),"Local synthetic file hash verification detects mismatches");
        }
        static void NativeHiddenWindow()
        {
            // Optional local-only fixture. It is never shown or activated, and its unique title
            // cannot be discovered as either real tray widget by the sibling docking protocol.
            var cfg=new AppConfig();var p=new PopupWindow(cfg);
            p.Title="Offline TempTray resize fixture "+Guid.NewGuid().ToString("N");
            try
            {
                p.UpdateSnapshot(Sample());
                Rect work=new Rect(0,0,1800,1000),anchor=new Rect(1540,920,110,40);
                var type=typeof(PopupWindow);
                type.GetField("_hasAnchor",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(p,true);
                type.GetField("_lastAnchorWidgetDip",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(p,anchor);
                type.GetField("_lastWorkAreaDip",BindingFlags.NonPublic|BindingFlags.Instance).SetValue(p,work);
                var place=type.GetMethod("RepositionToAnchor",BindingFlags.NonPublic|BindingFlags.Instance);
                place.Invoke(p,null);
                Check(Math.Abs(p.Left+p.Width-12-anchor.Right)<=1,"Visible card right edge matches fake taskbar anchor");
                var outer=(FrameworkElement)p.Content;
                outer.Measure(new Size(p.Width,double.PositiveInfinity));
                Check(Math.Abs(p.Top+outer.DesiredSize.Height-12-(anchor.Top-8))<=1,"Overview bottom remains anchored above fake widget");
                p.SelectGraphsTab(true);place.Invoke(p,null);outer=(FrameworkElement)p.Content;
                outer.Measure(new Size(p.Width,double.PositiveInfinity));
                Check(Math.Abs(p.Top+outer.DesiredSize.Height-12-(anchor.Top-8))<=1,"Graphs height change preserves bottom anchor");
                IntPtr hwnd=new System.Windows.Interop.WindowInteropHelper(p).EnsureHandle();
                Check(hwnd!=IntPtr.Zero&&!p.IsVisible&&!TaskbarInterop.IsWindowVisible(hwnd),"Native fixture HWND exists but stays hidden");
                int scale=(int)TaskbarInterop.GetDpiForWindow(hwnd); if(scale<72||scale>480)scale=96;
                int w1=(int)Math.Round(p.Width*scale/96.0),h1=(int)Math.Round(outer.DesiredSize.Height*scale/96.0);
                const uint noActivateNoZOrder=0x0010|0x0004;
                Check(TaskbarInterop.SetWindowPos(hwnd,IntPtr.Zero,100,100,w1,h1,noActivateNoZOrder),"Native SetWindowPos sizes test-only HWND");
                TaskbarInterop.RECT r;
                Check(TaskbarInterop.GetWindowRect(hwnd,out r)&&r.Width==w1&&r.Height==h1,"Native window has requested physical pixel size");
                int w2=w1+37,h2=h1-18;
                Check(TaskbarInterop.SetWindowPos(hwnd,IntPtr.Zero,120,110,w2,h2,noActivateNoZOrder)&&TaskbarInterop.GetWindowRect(hwnd,out r)&&r.Width==w2&&r.Height==h2,
                      "Native HWND moves/resizes to new dimensions without foreground activation");
                Check(!TaskbarInterop.IsWindowVisible(hwnd),"Native fixture remained invisible throughout");
            }
            finally{p.Close();}
        }
        static void MakeImage(string path,int w,int h,bool jpeg)
        {
            var pixels=new byte[w*h*4];
            for(int i=0;i<pixels.Length;i+=4){pixels[i+0]=42;pixels[i+1]=85;pixels[i+2]=193;pixels[i+3]=255;}
            var bits=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,pixels,w*4);
            BitmapEncoder encoder=jpeg?(BitmapEncoder)new JpegBitmapEncoder():new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bits));
            using(var f=File.Create(path))encoder.Save(f);
        }
        static void Portrait(string dir)
        {
            string src=Path.Combine(dir,"portrait-source.png"),dest=Path.Combine(dir,"portrait-saved.png");
            string invalid=Path.Combine(dir,"portrait-invalid.png"),large=Path.Combine(dir,"portrait-large.png"),bigDim=Path.Combine(dir,"portrait-big-dimensions.png");
            Check(CustomPortrait.Load(src)==null,"No portrait does not fabricate an image");
            MakeImage(src,420,300,false);byte[] original=File.ReadAllBytes(src);
            var portrait=CustomPortrait.Load(src);
            Check(portrait!=null&&portrait.IsFrozen&&portrait.PixelWidth==portrait.PixelHeight&&portrait.PixelWidth<=256,
                  "Portrait normalizes a wide PNG to frozen bounded square");
            Check(CustomPortrait.Import(src,dest)&&File.Exists(dest),"User-selected bitmap imported to synthetic private copy");
            var prior=File.ReadAllBytes(dest);File.WriteAllText(invalid,"not an image");
            Check(!CustomPortrait.Import(invalid,dest)&&CustomPortrait.Load(invalid)==null&&Equal(prior,File.ReadAllBytes(dest)),
                  "Malformed import preserves previous valid portrait");
            using(var f=File.Create(large))f.SetLength(16L*1024L*1024L+1);
            Check(!CustomPortrait.Import(large,dest)&&Equal(prior,File.ReadAllBytes(dest)),"Oversize compressed image is rejected without replacing portrait");
            MakeImage(bigDim,4097,1,false);
            Check(CustomPortrait.Load(bigDim)==null,"Over-wide image rejected before allocating decoder bitmap");
            string jpeg=Path.Combine(dir,"portrait-source.jpg");MakeImage(jpeg,320,500,true);
            Check(CustomPortrait.Import(jpeg,dest)&&CustomPortrait.Load(dest)!=null,"Tall JPEG imports as normalized local portrait");
            Check(Equal(original,File.ReadAllBytes(src)),"Import never modifies original source");
            Check(CustomPortrait.Clear(dest)&&!File.Exists(dest)&&CustomPortrait.Clear(dest)&&File.Exists(src),"Reset is idempotent and removes only managed synthetic copy");
        }
        static bool Equal(byte[] a,byte[] b)
        {
            if(a.Length!=b.Length)return false;
            for(int i=0;i<a.Length;i++)if(a[i]!=b[i])return false;
            return true;
        }
        static void ButtonContentCenters()
        {
            var popup=new PopupWindow(new AppConfig());
            try
            {
                foreach(bool light in new[]{false,true})
                {
                    popup.SetTheme(light);
                    foreach(string name in new[]{"_btnStyle","_btnAutostart","_btnExit","_btnStacked","_btnIv1","_overviewNav"})
                    {
                        var btn=Field<Button>(popup,name);
                        btn.ApplyTemplate();
                        btn.Measure(new Size(112,btn.Height));
                        btn.Arrange(new Rect(0,0,112,btn.Height));
                        btn.UpdateLayout();
                        var bd=btn.Template.FindName("bd",btn) as Border;
                        var presenter=bd==null?null:bd.Child as ContentPresenter;
                        Check(presenter!=null,"Centered button has its template presenter: "+name);
                        Check(presenter.RenderTransform.Value.IsIdentity,"No manual translation on content: "+name);
                        Check(presenter.HorizontalAlignment==HorizontalAlignment.Center&&presenter.VerticalAlignment==VerticalAlignment.Center,"Both axes aligned center: "+name);
                        var point=presenter.TranslatePoint(new Point(0,0),btn);
                        Check(Math.Abs(point.Y+presenter.ActualHeight/2-btn.ActualHeight/2)<=0.5,"Actual vertical layout center: "+name);
                        Check(Math.Abs(point.X+presenter.ActualWidth/2-btn.ActualWidth/2)<=0.5,"Actual horizontal layout center: "+name);
                    }
                }
            }
            finally { popup.Close(); }
        }
        private static void CoalescedUiWork()
        {
            var pending = new Queue<Action>();
            SensorSnapshot seen = null;
            int applied = 0;
            LatestUiSnapshot mailbox = null;
            mailbox = new LatestUiSnapshot(action => pending.Enqueue(action), snapshot =>
            {
                seen = snapshot;
                applied++;
                if (snapshot.CpuTempC == 99999)
                {
                    mailbox.Publish(new SensorSnapshot { CpuTempC = 1 });
                    mailbox.Publish(new SensorSnapshot { CpuTempC = 2 });
                }
            });
            for (int i = 0; i < 10000; i++)
                mailbox.Publish(new SensorSnapshot { CpuTempC = i });
            Check(pending.Count == 1, "10,000 sensor updates while UI delayed queue exactly one callback");
            Check(mailbox.Latest.CpuTempC == 9999, "Mailbox exposes newest readings before UI drain");
            pending.Dequeue()();
            Check(applied == 1 && seen.CpuTempC == 9999 && pending.Count == 0,
                "UI renders newest snapshot once, not the stale FIFO");
            mailbox.Publish(new SensorSnapshot { CpuTempC = 99999 });
            pending.Dequeue()();
            Check(pending.Count == 1, "Publication during rendering queues at most one more update");
            pending.Dequeue()();
            Check(applied == 3 && seen.CpuTempC == 2 && pending.Count == 0,
                "Newest concurrent update is not lost");
            bool failPost = true;
            var retry = new LatestUiSnapshot(action =>
            {
                if (failPost) throw new InvalidOperationException();
                pending.Enqueue(action);
            }, snapshot => seen = snapshot);
            try { retry.Publish(new SensorSnapshot { CpuTempC = 11 }); }
            catch (InvalidOperationException) { }
            failPost = false;
            retry.Publish(new SensorSnapshot { CpuTempC = 22 });
            Check(pending.Count == 1, "A failed post does not permanently block later refresh");
            pending.Dequeue()();
            Check(seen.CpuTempC == 22, "Later successful delivery retains latest sample");

            var gate = new PositionSyncGate();
            Check(gate.Request(false), "First taskbar event arms one timer");
            bool queuedAgain = false;
            for (int i = 0; i < 10000; i++) queuedAgain |= gate.Request(i == 500);
            Check(!queuedAgain, "10,000 events cannot restart or enqueue an additional timer");
            bool burst;
            Check(gate.Take(out burst) && burst, "A foreground settle request is retained through taskbar chatter");
            Check(!gate.Take(out burst) && !burst, "Drain clears pending and burst");
            Check(gate.Request(false) && gate.Take(out burst) && !burst, "Next non-foreground event does not trigger a settle burst");
        }

        private static void DispatcherInputBeforeSensorBacklog()
        {
            var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
            var frame = new System.Windows.Threading.DispatcherFrame();
            int applied = 0;
            bool inputSeenFirst = false;
            SensorSnapshot latest = null;
            var mailbox = new LatestUiSnapshot(
                action => dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, action),
                snapshot => { applied++; latest = snapshot; });
            // Simulate completions while UI is temporarily occupied; don't burn CPU
            // on the user's actual running workload.
            for (int i = 0; i < 10000; i++)
                mailbox.Publish(new SensorSnapshot { CpuTempC = i });
            dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input,
                new Action(() => inputSeenFirst = applied == 0));
            dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,
                new Action(() => frame.Continue = false));
            System.Windows.Threading.Dispatcher.PushFrame(frame);
            Check(inputSeenFirst, "Real WPF dispatcher processes input before pending telemetry refresh");
            Check(applied == 1 && latest != null && latest.CpuTempC == 9999,
                "Real WPF dispatcher renders only freshest of 10,000 pending samples");
        }

        [STAThread] public static int Main(string[] args)
        {
            try
            {
                if(args.Length<1||args.Length>2)return 2;
                CoalescedUiWork();DispatcherInputBeforeSensorBacklog();ConfigAndThermalFormatting();NativeMath();InputLanguageFlyout();InputSwitchDismissOverlay();ExpandedLanguages();Portrait(args[0]);ExitHoverParity();ButtonContentCenters();UiSnapshot(args[0]);DockContract();UpdatePolicy(args[0]);
                if(args.Length==2&&args[1]=="--native-hidden")NativeHiddenWindow();
                Console.WriteLine("PASS: "+checks+" offline assertions.");return 0;
            }
            catch(Exception e){Console.Error.WriteLine("FAIL: "+e);return 1;}
        }
    }
}
