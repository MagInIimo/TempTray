using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace TempTray
{
    public static class Program
    {
        private const string MutexName = "Global\\TempTray_SingleInstance_v1";
        private const string ExitEventName = "Global\\TempTray_ExitSignal_v1";

        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                TaskbarInterop.SetProcessDpiAwarenessContext(TaskbarInterop.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
            }
            catch
            {
            }

            bool noElevate = false;
            bool runSetup = false;
            bool portable = false;
            if (args != null && args.Length > 0)
            {
                string cmd = args[0].ToLowerInvariant();
                if (cmd == "--startup")
                {
                    if (!TaskbarInterop.IsStartupApprovedEnabled())
                        return 0;
                    if (TaskbarInterop.IsAutostartTaskInstalled())
                        TaskbarInterop.RunAutostartTask();
                    return 0;
                }
                if (cmd == "--diag")
                {
                    return RunDiagnostics();
                }
                if (cmd == "--check-update")
                {
                    string tag, url;
                    bool hasUpd = UpdateChecker.TryCheckLatest(out tag, out url);
                    Console.WriteLine("Current: v" + UpdateChecker.GetCurrentVersionString() + " | UpdateAvailable: " + hasUpd + (hasUpd ? (" | Latest: " + tag + " | " + url) : ""));
                    return 0;
                }
                if (cmd == "--preview" && args.Length >= 2)
                {
                    return RenderPreviews(args[1]);
                }
                if (cmd == "--exit")
                {
                    return SignalExistingExit();
                }
                if (cmd == "--gen-icon" && args.Length >= 2)
                {
                    IconGenerator.Generate(args[1]);
                    return 0;
                }
                if (cmd == "--setup")
                {
                    runSetup = true;
                }
                if (cmd == "--setup-auto")
                {
                    if (HardwareMonitor.CheckIsElevated())
                        return SelfSetup.RunElevatedSetupGui(true);
                    return TryRelaunchSelfElevated("--setup-auto") ? 0 : 1;
                }
                if (cmd == "--update-silent")
                {
                    if (HardwareMonitor.CheckIsElevated())
                        return SelfSetup.RunSilentUpdate(args);
                    return 1; // an update worker never requests additional elevation
                }
                if (cmd == "--uninstall")
                {
                    if (HardwareMonitor.CheckIsElevated())
                    {
                        Loc.SetLanguage(AppConfig.Load().Language);
                        SelfSetup.UninstallAndExit(null);
                        return 0;
                    }
                    return TryRelaunchSelfElevated("--uninstall") ? 0 : 1;
                }
                if (cmd == "--no-elevate")
                {
                    noElevate = true;
                }
                if (cmd == "--portable")
                {
                    portable = true;
                }
            }

            // Explicit elevated self-setup mode (single-file installer!)
            if (runSetup)
            {
                if (HardwareMonitor.CheckIsElevated())
                    return SelfSetup.RunElevatedSetupGui();
                return TryRelaunchSelfElevated("--setup") ? 0 : 0;
            }

            // Single-file zero-config UX: if a user double-clicks a lone TempTray.exe downloaded anywhere
            // outside C:\Program Files\TempTray, auto-install (with PawnIO + autostart) in one UAC click!
            if (!portable && !noElevate && SelfSetup.NeedsSelfInstall())
            {
                if (HardwareMonitor.CheckIsElevated())
                {
                    return SelfSetup.RunElevatedSetupGui();
                }
                if (SelfSetup.TryRelaunchForSetup())
                {
                    return 0;
                }
                // User declined UAC — continue in portable GPU-only mode so something still works cleanly!
            }

            // If launched manually from Program Files without admin rights, delegate to the elevated
            // on-demand Scheduled Task (zero UAC prompt, full CPU sensors!), or prompt UAC once if task missing.
            if (!noElevate && !HardwareMonitor.CheckIsElevated())
            {
                if (TaskbarInterop.IsAutostartTaskInstalled() && TaskbarInterop.RunAutostartTask())
                    return 0;
                if (!portable && TryRelaunchSelfElevated(null))
                    return 0;
            }

            bool createdNew;
            Mutex mutex;
            try
            {
                mutex = new Mutex(true, MutexName, out createdNew);
            }
            catch
            {
                // Fallback to per-session mutex if Global namespace ACL blocks non-admin vs admin
                mutex = new Mutex(true, "Local\\TempTray_SingleInstance_v1", out createdNew);
            }

            if (!createdNew)
            {
                return 0;
            }

            using (mutex)
            {
                TempTrayApp app = new TempTrayApp();
                return app.Run();
            }
        }

        private static bool TryRelaunchSelfElevated(string arguments)
        {
            try
            {
                string exe = Process.GetCurrentProcess().MainModule.FileName;
                ProcessStartInfo psi = string.IsNullOrEmpty(arguments)
                    ? new ProcessStartInfo(exe)
                    : new ProcessStartInfo(exe, arguments);
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                Process.Start(psi);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static int SignalExistingExit()
        {
            try
            {
                EventWaitHandle ev;
                if (EventWaitHandle.TryOpenExisting(ExitEventName, out ev))
                {
                    ev.Set();
                    ev.Close();
                }
            }
            catch { }
            try
            {
                EventWaitHandle ev2;
                if (EventWaitHandle.TryOpenExisting("Local\\TempTray_ExitSignal_v1", out ev2))
                {
                    ev2.Set();
                    ev2.Close();
                }
            }
            catch { }
            return 0;
        }

        private static int RunDiagnostics()
        {
            try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }
            using (HardwareMonitor mon = new HardwareMonitor(10))
            {
                // Warm up two reads so CPU load % and RAPL watts are populated
                mon.Poll();
                Thread.Sleep(600);
                SensorSnapshot s = mon.Poll();

                Console.WriteLine("Elevated: " + s.IsElevated);
                Console.WriteLine("PawnIO Ready: " + s.PawnIoReady);
                Console.WriteLine("CPU Name: " + s.CpuName);
                Console.WriteLine("CPU TempAvailable: " + s.CpuTempAvailable + " TempC: " + s.CpuTempC + " TjMax: " + s.CpuTjMaxC + " TccOffset: " + s.CpuTccOffsetC);
                Console.WriteLine("CPU Load: " + (s.CpuLoadAvailable ? s.CpuLoadPercent.ToString("0.0", CultureInfo.InvariantCulture)+"%" : "N/A") + " Power: " + (s.CpuPowerAvailable?s.CpuPowerW.ToString("0.0", CultureInfo.InvariantCulture)+"W":"N/A") + " Clock: " + (s.CpuClockAvailable?s.CpuClockGhz.ToString("0.00", CultureInfo.InvariantCulture)+"GHz":"N/A"));
                Console.WriteLine("CPU Status: " + s.CpuStatusText);
                Console.WriteLine("CPU Diag: " + s.CpuDiagnostic);
                if (s.CpuCoreTempsC != null && s.CpuCoreTempsC.Length > 0)
                {
                    Console.WriteLine("CPU Cores: " + string.Join(", ", s.CpuCoreTempsC));
                }
                Console.WriteLine("GPU Name: " + s.GpuName);
                Console.WriteLine("GPU TempAvailable: " + s.GpuTempAvailable + " TempC: " + s.GpuTempC);
                Console.WriteLine("GPU Load: " + (s.GpuLoadAvailable?s.GpuLoadPercent+"%":"N/A") + " MemLoad: " + (s.GpuMemLoadAvailable?s.GpuMemLoadPercent+"%":"N/A") + " Fan: " + (s.GpuFanAvailable ? (s.GpuFanPercent + "%") : "N/A"));
                Console.WriteLine("GPU Power: " + (s.GpuPowerAvailable?s.GpuPowerW.ToString("0.0", CultureInfo.InvariantCulture)+"W":"N/A") + " Clock: " + (s.GpuClockAvailable?s.GpuClockMhz+"MHz":"N/A") + " MemClock: " + (s.GpuMemClockAvailable?s.GpuMemClockMhz+"MHz":"N/A"));
                Console.WriteLine("GPU VRAM: " + (s.GpuVramAvailable?Theme.FormatVramGb(s.GpuVramUsedBytes)+" / "+Theme.FormatVramGb(s.GpuVramTotalBytes)+" GB": s.GpuVramTotalAvailable ? "N/A / "+Theme.FormatVramGb(s.GpuVramTotalBytes)+" GB" : "N/A"));
                Console.WriteLine("GPU Status: " + s.GpuStatusText);
                Console.WriteLine("Autostart Task Installed: " + TaskbarInterop.IsAutostartTaskInstalled());
            }
            return 0;
        }

        private static int RenderPreviews(string outDir)
        {
            Directory.CreateDirectory(outDir);
            AppConfig cfg = new AppConfig();
            WidgetWindow dummy = new WidgetWindow(cfg);

            SensorSnapshot normal = new SensorSnapshot
            {
                CpuName = "Intel Core i7-9700F",
                CpuTempAvailable = true,
                CpuTempC = 48,
                CpuMinTempC = 41,
                CpuMaxTempC = 64,
                CpuLoadPercent = 18,
                CpuLoadAvailable = true,
                CpuPowerW = 34.2,
                CpuPowerAvailable = true,
                CpuClockGhz = 4.50,
                CpuClockAvailable = true,
                CpuCoreTempsC = new int[] { 46, 48, 45, 47, 44, 46, 45, 43 },
                CpuTempHistory = new float[] { 42, 43, 45, 44, 46, 49, 51, 48, 47, 46, 45, 47, 50, 52, 55, 53, 50, 49, 48, 47, 46, 47, 48, 50, 49, 48, 47, 48, 49, 48 },
                CpuLoadHistory = new float[] { 12, 16, 22, 19, 28, 36, 45, 31, 24, 21, 18, 25, 39, 52, 64, 48, 33, 27, 22, 19, 16, 20, 24, 29, 23, 19, 17, 21, 20, 18 },
                PawnIoReady = true,
                IsElevated = true,
                GpuName = "RTX 2080",
                GpuTempAvailable = true,
                GpuTempC = 55,
                GpuMinTempC = 47,
                GpuMaxTempC = 69,
                GpuLoadPercent = 9,
                GpuLoadAvailable = true,
                GpuVramUsedBytes = (ulong)(2.0 * 1024 * 1024 * 1024),
                GpuVramTotalBytes = (ulong)(8.0 * 1024 * 1024 * 1024),
                GpuVramAvailable = true,
                GpuVramTotalAvailable = true,
                GpuPowerW = 68.7,
                GpuPowerAvailable = true,
                GpuFanAvailable = true,
                GpuFanPercent = 38,
                GpuClockMhz = 1515,
                GpuClockAvailable = true,
                GpuTempHistory = new float[] { 49, 50, 51, 51, 52, 53, 54, 55, 56, 55, 54, 54, 53, 54, 55, 56, 57, 56, 55, 54, 54, 55, 55, 56, 55, 55, 54, 55, 55, 55 },
                GpuLoadHistory = new float[] { 4, 5, 7, 6, 8, 12, 15, 11, 9, 7, 6, 8, 10, 14, 18, 12, 9, 8, 6, 5, 6, 7, 9, 11, 9, 8, 7, 9, 10, 9 }
            };

            SensorSnapshot hot = new SensorSnapshot
            {
                CpuName = "Intel Core i7-9700F",
                CpuTempAvailable = true,
                CpuTempC = 91,
                CpuMinTempC = 41,
                CpuMaxTempC = 93,
                CpuLoadPercent = 96,
                CpuLoadAvailable = true,
                CpuPowerW = 112.4,
                CpuPowerAvailable = true,
                CpuClockGhz = 4.60,
                CpuClockAvailable = true,
                CpuCoreTempsC = new int[] { 89, 91, 88, 90, 86, 89, 87, 85 },
                PawnIoReady = true,
                IsElevated = true,
                GpuName = "RTX 2080",
                GpuTempAvailable = true,
                GpuTempC = 78,
                GpuMinTempC = 47,
                GpuMaxTempC = 79,
                GpuLoadPercent = 99,
                GpuLoadAvailable = true,
                GpuVramUsedBytes = (ulong)(6.4 * 1024 * 1024 * 1024),
                GpuVramTotalBytes = (ulong)(8.0 * 1024 * 1024 * 1024),
                GpuVramAvailable = true,
                GpuVramTotalAvailable = true,
                GpuPowerW = 215.0,
                GpuPowerAvailable = true,
                GpuFanAvailable = true,
                GpuFanPercent = 76,
                GpuClockMhz = 1860,
                GpuClockAvailable = true
            };

            // Render a realistic simulated Windows 11 taskbar strip for each mode
            cfg.SetLayoutMode(WidgetLayoutMode.Stacked);
            SaveTaskbarStrip(dummy, normal, cfg, Path.Combine(outDir, "widget_stacked.png"), false);

            cfg.SetLayoutMode(WidgetLayoutMode.Horizontal);
            cfg.ShowLabels = true;
            SaveTaskbarStrip(dummy, normal, cfg, Path.Combine(outDir, "widget_horizontal.png"), false);

            cfg.ShowLabels = false;
            SaveTaskbarStrip(dummy, normal, cfg, Path.Combine(outDir, "widget_horizontal_nolabels.png"), false);
            SaveTaskbarStrip(dummy, hot, cfg, Path.Combine(outDir, "widget_horizontal_nolabels_hot.png"), false);

            cfg.SetLayoutMode(WidgetLayoutMode.Stacked);
            cfg.ShowLabels = false;
            SaveTaskbarStrip(dummy, normal, cfg, Path.Combine(outDir, "widget_stacked_nolabels.png"), false);

            cfg.ShowLabels = true;
            cfg.SetLayoutMode(WidgetLayoutMode.Compact);
            SaveTaskbarStrip(dummy, normal, cfg, Path.Combine(outDir, "widget_compact.png"), false);

            cfg.SetLayoutMode(WidgetLayoutMode.Stacked);
            SaveTaskbarStrip(dummy, hot, cfg, Path.Combine(outDir, "widget_hot.png"), false);

            // Popup dark preview (RU + EN)
            Loc.SetLanguage("ru");
            PopupWindow pop = new PopupWindow(cfg);
            UIElement popEl = pop.BuildPreviewElement(normal, cfg, false);
            SaveElementPng(popEl, 408, 0, Path.Combine(outDir, "popup_dark.png"), Color.FromRgb(0x10, 0x12, 0x16), 2.0);
            SaveElementPng(pop.BuildPreviewElement(normal,cfg,false,null,true),408,0,Path.Combine(outDir,"popup_graphs_ru.png"),Color.FromRgb(0x10,0x12,0x16),2.0);

            Loc.SetLanguage("en");
            PopupWindow popEn = new PopupWindow(cfg);
            UIElement popEnEl = popEn.BuildPreviewElement(normal, cfg, false);
            SaveElementPng(popEnEl, 408, 0, Path.Combine(outDir, "popup_en.png"), Color.FromRgb(0x10, 0x12, 0x16), 2.0);
            SaveElementPng(popEn.BuildPreviewElement(normal,cfg,false,null,true),408,0,Path.Combine(outDir,"popup_graphs_en.png"),Color.FromRgb(0x10,0x12,0x16),2.0);

            // Popup non-admin preview
            Loc.SetLanguage("ru");
            SensorSnapshot noAdmin = new SensorSnapshot
            {
                CpuName = "Intel Core i7-9700F",
                CpuTempAvailable = false,
                CpuNeedsAdmin = true,
                CpuLoadPercent = 12,
                CpuLoadAvailable = true,
                CpuStatusText = "Нужны права администратора",
                GpuName = "RTX 2080",
                GpuTempAvailable = true,
                GpuTempC = 55,
                GpuMinTempC = 54,
                GpuMaxTempC = 56,
                GpuLoadPercent = 9,
                GpuLoadAvailable = true,
                GpuVramUsedBytes = (ulong)(2.0 * 1024 * 1024 * 1024),
                GpuVramTotalBytes = (ulong)(8.0 * 1024 * 1024 * 1024),
                GpuVramAvailable = true,
                GpuVramTotalAvailable = true,
                GpuPowerW = 68.7,
                GpuPowerAvailable = true,
                GpuFanAvailable = true,
                GpuFanPercent = 38,
                GpuClockMhz = 1515,
                GpuClockAvailable = true,
                GpuTempHistory = new float[] { 55, 55, 56, 55, 55, 54, 55 }
            };
            UIElement popNoAdmin = pop.BuildPreviewElement(noAdmin, cfg, false);
            SaveElementPng(popNoAdmin, 408, 0, Path.Combine(outDir, "popup_noadmin.png"), Color.FromRgb(0x10, 0x12, 0x16), 2.0);

            UIElement supportEl = PopupWindow.BuildSupportDialogContent(false, null);
            SaveElementPng(supportEl, 486, 0, Path.Combine(outDir, "support_dialog.png"), Color.FromRgb(0x10, 0x12, 0x16), 2.0);

            Loc.SetLanguage("en");
            UIElement supportEnEl = PopupWindow.BuildSupportDialogContent(false, null);
            SaveElementPng(supportEnEl, 486, 0, Path.Combine(outDir, "support_dialog_en.png"), Color.FromRgb(0x10, 0x12, 0x16), 2.0);

            Loc.SetLanguage("ru");
            AppConfig pvColorCfg = new AppConfig();
            pvColorCfg.PillStyle = "custom";
            pvColorCfg.PillCustomColor = "#1D4ED8";
            pvColorCfg.PillCustomOpacity = 65;
            pvColorCfg.PillShowBorder = true;
            UIElement colorDlgEl = WidgetWindow.BuildCustomPillColorContent(pvColorCfg, false, null, null, null);
            SaveElementPng(colorDlgEl, 376, 360, Path.Combine(outDir, "color_dialog.png"), Color.FromRgb(0x10, 0x12, 0x16), 2.0);

            UIElement popUpdEl = pop.BuildPreviewElement(normal, cfg, false, "v1.0.1");
            SaveElementPng(popUpdEl, 408, 0, Path.Combine(outDir, "popup_update.png"), Color.FromRgb(0x10, 0x12, 0x16), 2.0);

            return 0;
        }

        private static void SaveTaskbarStrip(WidgetWindow w, SensorSnapshot snap, AppConfig cfg, string path, bool isLight)
        {
            // Clean minimal taskbar pill showcase (no mock tray clock or language indicator)
            Grid strip = new Grid();
            strip.Width = 280;
            strip.Height = 48;
            strip.Background = Theme.FreezeBrush(isLight ? Color.FromRgb(0xEC, 0xEE, 0xF2) : Color.FromRgb(0x18, 0x18, 0x1B));

            FrameworkElement widgetEl = (FrameworkElement)w.BuildVisualElementForPreview(snap, cfg, isLight, false);
            widgetEl.HorizontalAlignment = HorizontalAlignment.Center;
            widgetEl.VerticalAlignment = VerticalAlignment.Center;
            strip.Children.Add(widgetEl);

            SaveElementPng(strip, 280, 48, path, isLight ? Color.FromRgb(0xEC, 0xEE, 0xF2) : Color.FromRgb(0x18, 0x18, 0x1B), 2.0);
        }

        private static UIElement MakeMockTrayText(string txt, bool isLight, double fontSize, double width)
        {
            return new TextBlock
            {
                Text = txt,
                FontFamily = Theme.UiFont,
                FontSize = fontSize,
                Foreground = Theme.FreezeBrush(isLight ? Color.FromRgb(0x22, 0x22, 0x22) : Color.FromRgb(0xEE, 0xEE, 0xEE)),
                Width = width,
                TextAlignment = TextAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        private static void SaveElementPng(UIElement el, double width, double height, string path, Color bg, double scale)
        {
            Border wrap = new Border();
            wrap.Width = width;
            wrap.Background = Theme.FreezeBrush(bg);
            wrap.Child = el;
            wrap.Measure(new Size(width, double.PositiveInfinity));
            double finalH = Math.Max(height, wrap.DesiredSize.Height);
            wrap.Arrange(new Rect(0, 0, width, finalH));
            wrap.UpdateLayout();

            RenderTargetBitmap rtb = new RenderTargetBitmap(
                (int)Math.Ceiling(width * scale),
                (int)Math.Ceiling(finalH * scale),
                96.0 * scale,
                96.0 * scale,
                PixelFormats.Pbgra32);
            rtb.Render(wrap);

            PngBitmapEncoder enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using (FileStream fs = File.Create(path))
            {
                enc.Save(fs);
            }
        }
    }

    // Latest-only delivery: native sampling never creates an unbounded WPF work queue.
    internal sealed class LatestUiSnapshot
    {
        private readonly Action<Action> _post;
        private readonly Action<SensorSnapshot> _apply;
        private volatile SensorSnapshot _latest;
        private int _scheduled;

        internal LatestUiSnapshot(Action<Action> post, Action<SensorSnapshot> apply)
        { _post = post; _apply = apply; }

        internal SensorSnapshot Latest { get { return _latest; } }

        internal void Publish(SensorSnapshot snapshot)
        {
            _latest = snapshot;
            if (Interlocked.CompareExchange(ref _scheduled, 1, 0) != 0) return;
            try { _post(Drain); }
            catch { Interlocked.Exchange(ref _scheduled, 0); throw; }
        }

        private void Drain()
        {
            // Clear before reading latest: any concurrent publisher either becomes
            // this sample or schedules one more drain. No stale FIFO replay.
            Interlocked.Exchange(ref _scheduled, 0);
            SensorSnapshot snapshot = _latest;
            if (snapshot != null) _apply(snapshot);
        }
    }

    // WinEvent hooks are installed on the dispatcher thread. Merge bursts into
    // a single timed position check; preserve a foreground/minimize settle burst.
    internal sealed class PositionSyncGate
    {
        private bool _pending, _burst;
        internal bool Request(bool burst)
        {
            _burst |= burst;
            if (_pending) return false;
            _pending = true;
            return true;
        }

        internal bool Take(out bool burst)
        {
            burst = _burst;
            bool pending = _pending;
            _pending = _burst = false;
            return pending;
        }
    }

    public sealed class TempTrayApp : Application
    {
        private AppConfig _config;
        private HardwareMonitor _monitor;
        private bool _isElevated;
        private int _historyCapacity;
        private WidgetWindow _widget;
        private PopupWindow _popup;
        private Timer _pollTimer;
        private Timer _updateTimer;
        private DispatcherTimer _positionTimer;
        private DispatcherTimer _delayedSyncTimer;
        private DispatcherTimer _eventSyncTimer;
        private readonly PositionSyncGate _positionSyncGate = new PositionSyncGate();
        private TaskbarInterop.WinEventDelegate _winEventDelegate;
        private IntPtr _fgHook;
        private IntPtr _minHook;
        private IntPtr _cloakHook;
        private IntPtr _tbStateHook;
        private IntPtr _tbLocationHook;
        private uint _tbHookPid;
        private uint _tbHookTid;
        private TaskbarInterop.WinEventDelegate _tbLocationDelegate;
        private int _burstSyncStep;
        private EventWaitHandle _exitEvent;
        private RegisteredWaitHandle _exitWaitReg;

        private LatestUiSnapshot _snapshotQueue;
        private SensorSnapshot _lastWidgetSnap;
        private int _pollingFlag;
        private int _resetMinMaxPending;
        private int _checkingUpdate;
        private int _updatingFlag;
        private DateTime _lastUpdateCheckUtc = DateTime.MinValue;
        private string _availableUpdateTag;
        private int _autostartBusy;
        private bool _autostartState;
        private bool _taskInstalled;
        private bool _widgetVisible;
        private uint _myPid;
        private SensorSnapshot _lastPopupSnap;
        private int _lastLeft = int.MinValue;
        private int _lastTop = int.MinValue;
        private int _lastW = int.MinValue;
        private int _lastH = int.MinValue;
        private int _lastPublishedDockLeft = int.MinValue;
        private int _lastPublishedTrayLeft = int.MinValue;
        private IntPtr _lastTaskbarHwnd = IntPtr.Zero;
        private bool _recreatingWidget;
        private volatile bool _shuttingDown;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            ShutdownMode = ShutdownMode.OnExplicitShutdown;

            DispatcherUnhandledException += delegate(object sender, DispatcherUnhandledExceptionEventArgs exArgs)
            {
                LogFatalError("Dispatcher", exArgs.Exception);
                exArgs.Handled = true;
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs exArgs)
            {
                LogFatalError("AppDomain", exArgs.ExceptionObject as Exception);
            };

            _config = AppConfig.Load();
            Loc.SetLanguage(_config.Language);
            _isElevated = HardwareMonitor.CheckIsElevated();
            _historyCapacity = _config.HistorySize;
            _snapshotQueue = new LatestUiSnapshot(
                action => Dispatcher.BeginInvoke(DispatcherPriority.Background, action),
                ApplyLatestSnapshot);

            _popup = new PopupWindow(_config);
            _myPid = (uint)Process.GetCurrentProcess().Id;

            CreateAndWireWidget();
            WirePopupEvents();
            RegisterExitEvent();

            // Start offscreen so the pill HWND never flashes at WPF's default (130, 130) even on startup in fullscreen
            _widget.Left = -32000;
            _widget.Top = -32000;
            _widget.Show();
            _widgetVisible = true;
            UpdatePositionAndZOrder(true);

            // Immediate initial poll & autostart status check on background thread
            SchedulePollNow();
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool taskExists = TaskbarInterop.IsAutostartTaskInstalled();
                bool enabled = taskExists && TaskbarInterop.IsAutostartEnabledFast();
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (_shuttingDown) return;
                    _taskInstalled = taskExists;
                    _autostartState = enabled;
                    if (_widget != null) _widget.InvalidateAutostartCache(enabled);
                    _popup.SetAutostartState(enabled);
                }));
            });

            _pollTimer = new Timer(OnPollTick, null, _config.IntervalMs, _config.IntervalMs);
            _updateTimer = new Timer(OnUpdateCheckTick, null, 10000, 30 * 60 * 1000);

            _positionTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher);
            _positionTimer.Interval = TimeSpan.FromMilliseconds(150);
            _positionTimer.Tick += delegate { UpdatePositionAndZOrder(false); };
            _positionTimer.Start();

            // Event-driven fullscreen/taskbar sync: reacts in <10ms to Win key, Start Menu, Alt+Tab, game launch, or minimize!
            _delayedSyncTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher);
            _delayedSyncTimer.Tick += OnBurstSyncTick;
            _eventSyncTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher);
            _eventSyncTimer.Interval = TimeSpan.FromMilliseconds(35);
            _eventSyncTimer.Tick += delegate
            {
                _eventSyncTimer.Stop();
                bool burst;
                if (_shuttingDown || !_positionSyncGate.Take(out burst)) return;
                UpdatePositionAndZOrder(false);
                if (burst) StartBurstSync();
            };
            InstallWinEventHooks();
        }

        private void QueuePositionSync(bool burst)
        {
            if (_shuttingDown || _eventSyncTimer == null) return;
            if (_positionSyncGate.Request(burst)) _eventSyncTimer.Start();
        }

        private void StartBurstSync()
        {
            if (_delayedSyncTimer == null) return;
            _delayedSyncTimer.Stop();
            _burstSyncStep = 0;
            _delayedSyncTimer.Interval = TimeSpan.FromMilliseconds(35);
            _delayedSyncTimer.Start();
        }

        private void OnBurstSyncTick(object sender, EventArgs e)
        {
            if (_shuttingDown)
            {
                _delayedSyncTimer.Stop();
                return;
            }
            UpdatePositionAndZOrder(false);
            _burstSyncStep++;
            if (_burstSyncStep == 1) _delayedSyncTimer.Interval = TimeSpan.FromMilliseconds(70);
            else if (_burstSyncStep == 2) _delayedSyncTimer.Interval = TimeSpan.FromMilliseconds(105);
            else if (_burstSyncStep == 3) _delayedSyncTimer.Interval = TimeSpan.FromMilliseconds(140);
            else _delayedSyncTimer.Stop();
        }

        private void InstallWinEventHooks()
        {
            try
            {
                _winEventDelegate = OnWinEvent;
                uint flags = TaskbarInterop.WINEVENT_OUTOFCONTEXT | TaskbarInterop.WINEVENT_SKIPOWNPROCESS;
                _fgHook = TaskbarInterop.SetWinEventHook(
                    TaskbarInterop.EVENT_SYSTEM_FOREGROUND,
                    TaskbarInterop.EVENT_SYSTEM_FOREGROUND,
                    IntPtr.Zero,
                    _winEventDelegate,
                    0,
                    0,
                    flags);
                _minHook = TaskbarInterop.SetWinEventHook(
                    TaskbarInterop.EVENT_SYSTEM_MINIMIZESTART,
                    TaskbarInterop.EVENT_SYSTEM_MINIMIZEEND,
                    IntPtr.Zero,
                    _winEventDelegate,
                    0,
                    0,
                    flags);
                _cloakHook = TaskbarInterop.SetWinEventHook(
                    TaskbarInterop.EVENT_OBJECT_CLOAKED,
                    TaskbarInterop.EVENT_OBJECT_UNCLOAKED,
                    IntPtr.Zero,
                    _winEventDelegate,
                    0,
                    0,
                    flags);
            }
            catch
            {
            }
        }

        private void EnsureTaskbarLocationHook(IntPtr tbHwnd)
        {
            if (tbHwnd == IntPtr.Zero) return;
            uint pid;
            uint tid = TaskbarInterop.GetWindowThreadProcessId(tbHwnd, out pid);
            if (pid == 0 || tid == 0) return;
            if (_tbLocationHook != IntPtr.Zero && _tbHookPid == pid && _tbHookTid == tid) return;

            try
            {
                if (_tbStateHook != IntPtr.Zero)
                {
                    TaskbarInterop.UnhookWinEvent(_tbStateHook);
                    _tbStateHook = IntPtr.Zero;
                }
                if (_tbLocationHook != IntPtr.Zero)
                {
                    TaskbarInterop.UnhookWinEvent(_tbLocationHook);
                    _tbLocationHook = IntPtr.Zero;
                }
                if (_tbLocationDelegate == null)
                    _tbLocationDelegate = OnTaskbarLocationEvent;
                _tbHookPid = pid;
                _tbHookTid = tid;
                uint flags = TaskbarInterop.WINEVENT_OUTOFCONTEXT | TaskbarInterop.WINEVENT_SKIPOWNPROCESS;
                _tbStateHook = TaskbarInterop.SetWinEventHook(
                    TaskbarInterop.EVENT_OBJECT_SHOW,
                    TaskbarInterop.EVENT_OBJECT_REORDER,
                    IntPtr.Zero,
                    _tbLocationDelegate,
                    pid,
                    tid,
                    flags);
                _tbLocationHook = TaskbarInterop.SetWinEventHook(
                    TaskbarInterop.EVENT_OBJECT_LOCATIONCHANGE,
                    TaskbarInterop.EVENT_OBJECT_LOCATIONCHANGE,
                    IntPtr.Zero,
                    _tbLocationDelegate,
                    pid,
                    tid,
                    flags);
            }
            catch
            {
            }
        }

        private void OnTaskbarLocationEvent(
            IntPtr hWinEventHook,
            uint eventType,
            IntPtr hwnd,
            int idObject,
            int idChild,
            uint dwEventThread,
            uint dwmsEventTime)
        {
            if (_shuttingDown || idObject != 0 || idChild != 0) return;
            QueuePositionSync(false);
        }

        private void OnWinEvent(
            IntPtr hWinEventHook,
            uint eventType,
            IntPtr hwnd,
            int idObject,
            int idChild,
            uint dwEventThread,
            uint dwmsEventTime)
        {
            if (_shuttingDown) return;
            bool isCloakEvent = (eventType == TaskbarInterop.EVENT_OBJECT_CLOAKED ||
                                 eventType == TaskbarInterop.EVENT_OBJECT_UNCLOAKED);
            if (isCloakEvent && (idObject != 0 || idChild != 0 || !TaskbarInterop.IsRelevantCloakWindow(hwnd)))
                return;
            QueuePositionSync(!isCloakEvent);
        }

        private void CreateAndWireWidget()
        {
            WidgetWindow w = new WidgetWindow(_config);
            _widget = w;
            SensorSnapshot snapshot = _snapshotQueue.Latest;
            _lastWidgetSnap = null;
            if (snapshot != null)
            {
                w.UpdateSnapshot(snapshot);
                _lastWidgetSnap = snapshot;
            }
            w.InvalidateAutostartCache(_autostartState);

            w.MenuOpening += delegate
            {
                if (_popup.IsVisible) _popup.ClosePopup();
                SyncAutostartFromSystem();
            };
            w.TogglePopupRequested += TogglePopup;
            w.OpenPopupRequested += delegate { if (!_popup.IsVisible) OpenPopup(); };
            w.LayoutChanged += delegate(WidgetLayoutMode mode)
            {
                _config.SetLayoutMode(mode);
                _config.Save();
                if (_widget != null) _widget.ApplyConfigChanges();
                _popup.UpdateToggleHighlights();
                UpdatePositionAndZOrder(true);
            };
            w.IntervalChanged += ApplyInterval;
            w.GapChanged += delegate(int gap)
            {
                if (gap < -40) gap = -40;
                if (gap > 400) gap = 400;
                _config.GapPx = gap;
                _config.Save();
                UpdatePositionAndZOrder(true);
            };
            w.ToggleLabelsRequested += delegate
            {
                _config.ShowLabels = !_config.ShowLabels;
                _config.Save();
                if (_widget != null) _widget.ApplyConfigChanges();
                UpdatePositionAndZOrder(true);
            };
            w.PillStyleChanged += delegate(string style)
            {
                _config.PillStyle = style;
                _config.UseSubtleBackground = (style != "transparent");
                _config.Save();
                if (_widget != null) _widget.ApplyConfigChanges();
            };
            w.CustomPillColorRequested += OpenCustomPillColorDialog;
            w.ToggleFullscreenHideRequested += delegate
            {
                _config.HideInFullscreen = !_config.HideInFullscreen;
                _config.Save();
                UpdatePositionAndZOrder(true);
            };
            w.ResetMinMaxRequested += ResetMinMax;
            w.ToggleAutostartRequested += ToggleAutostart;
            w.LanguageChanged += delegate(string lang)
            {
                _config.Language = lang;
                _config.Save();
                Loc.SetLanguage(lang);
                if (_widget != null)
                {
                    _widget.ApplyConfigChanges();
                    SensorSnapshot languageSnapshot = _snapshotQueue.Latest;
                    if (languageSnapshot != null)
                    {
                        _widget.UpdateSnapshot(languageSnapshot);
                        _lastWidgetSnap = languageSnapshot;
                    }
                }
                _popup.RefreshLanguage();
                if (_popup.IsVisible)
                {
                    IntPtr tbHwnd;
                    TaskbarInterop.RECT tbRect, trayRect;
                    double scale = TaskbarInterop.TryGetTaskbarAnchors(out tbHwnd, out tbRect, out trayRect)
                        ? TaskbarInterop.GetTaskbarDpiScale(tbHwnd) : 1.0;
                    Rect widgetDip = new Rect(_lastLeft / scale, _lastTop / scale, _lastW / scale, _lastH / scale);
                    _popup.UpdateAnchorIfVisible(widgetDip, SystemParameters.WorkArea);
                }
            };
            w.ElevateRequested += RunElevatedSetupOrRelaunch;
            w.ExitRequested += ShutdownApp;
            w.TaskbarRecreated += delegate { UpdatePositionAndZOrder(true); };
            w.DisplayChanged += delegate
            {
                UpdatePositionAndZOrder(true);
                if (_delayedSyncTimer != null)
                {
                    _delayedSyncTimer.Stop();
                    _delayedSyncTimer.Start();
                }
            };
            w.ThemeChanged += delegate { _popup.SetTheme(TaskbarInterop.IsSystemLightTheme()); };
            w.Closed += OnWidgetClosed;
        }

        private void OnWidgetClosed(object sender, EventArgs e)
        {
            if (_shuttingDown || _recreatingWidget) return;
            _recreatingWidget = true;
            _widget = null;
            _widgetVisible = false;
            _lastLeft = int.MinValue;
            _lastPublishedDockLeft = int.MinValue;
            _lastPublishedTrayLeft = int.MinValue;
            Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(delegate
            {
                try
                {
                    if (_shuttingDown) return;
                    CreateAndWireWidget();
                    _widget.Left = -32000;
                    _widget.Top = -32000;
                    _widget.Show();
                    _widgetVisible = true;
                    UpdatePositionAndZOrder(true);
                }
                finally
                {
                    _recreatingWidget = false;
                }
            }));
        }

        private void WirePopupEvents()
        {
            _popup.LayoutChanged += delegate(WidgetLayoutMode mode)
            {
                _config.SetLayoutMode(mode);
                _config.Save();
                if (_widget != null) _widget.ApplyConfigChanges();
                _popup.UpdateToggleHighlights();
                UpdatePositionAndZOrder(true);
            };
            _popup.IntervalChanged += ApplyInterval;
            _popup.ResetMinMaxRequested += ResetMinMax;
            _popup.StyleDialogRequested += delegate
            {
                _popup.ClosePopup();
                OpenCustomPillColorDialog();
            };
            _popup.PortraitRequested += delegate
            {
                _popup.ClosePopup();
                if (_widget != null && CustomPortrait.Choose(_widget)) _popup.RefreshPortrait();
            };
            _popup.ToggleAutostartRequested += ToggleAutostart;
            _popup.ElevateRequested += RunElevatedSetupOrRelaunch;
            _popup.InstallPawnIoRequested += delegate
            {
                _popup.ClosePopup();
                try
                {
                    string exe = Process.GetCurrentProcess().MainModule.FileName;
                    ProcessStartInfo psi = new ProcessStartInfo(exe, "--setup");
                    psi.UseShellExecute = true;
                    if (!HardwareMonitor.CheckIsElevated())
                        psi.Verb = "runas";
                    Process.Start(psi);
                }
                catch { }
            };
            _popup.UpdateRequested += TriggerInPlaceUpdate;
            _popup.ExitRequested += ShutdownApp;
            _popup.IsVisibleChanged += delegate { if (_widget != null) _widget.SetPopupOpen(_popup.IsVisible); };
        }

        private void RegisterExitEvent()
        {
            try
            {
                bool created;
                _exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "Global\\TempTray_ExitSignal_v1", out created);
            }
            catch
            {
                bool created;
                _exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\TempTray_ExitSignal_v1", out created);
            }

            _exitWaitReg = ThreadPool.RegisterWaitForSingleObject(
                _exitEvent,
                delegate(object state, bool timedOut)
                {
                    Dispatcher.BeginInvoke(new Action(ShutdownApp));
                },
                null,
                -1,
                true);
        }

        private void OpenCustomPillColorDialog()
        {
            WidgetWindow.ShowCustomPillColorDialog(_config, TaskbarInterop.IsSystemLightTheme(), delegate
            {
                if (_widget != null) _widget.ApplyConfigChanges();
            });
        }

        private void ApplyInterval(int ms)
        {
            _config.IntervalMs = ms;
            _config.Save();
            if (_pollTimer != null)
                _pollTimer.Change(0, ms);
            _popup.UpdateToggleHighlights();
        }

        private void OnUpdateCheckTick(object state)
        {
            if (_shuttingDown) return;
            if (Interlocked.Exchange(ref _checkingUpdate, 1) == 1) return;
            try
            {
                _lastUpdateCheckUtc = DateTime.UtcNow;
                string tag, url;
                if (UpdateChecker.TryCheckLatest(out tag, out url))
                {
                    if (!string.Equals(_availableUpdateTag, tag, StringComparison.Ordinal))
                    {
                        _availableUpdateTag = tag;
                        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                        {
                            if (_shuttingDown) return;
                            if (_popup != null) _popup.SetAvailableUpdate(tag, url);
                            if (_widget != null) _widget.SetAvailableUpdate(tag);
                        }));
                    }

                    // Background checks only advertise a release. Installing and restarting
                    // elevated code always requires an explicit user click.
                }
            }
            finally
            {
                Interlocked.Exchange(ref _checkingUpdate, 0);
            }
        }

        private void OpenOfficialRelease(string tag)
        {
            try { Process.Start(new ProcessStartInfo(UpdateChecker.ReleasePage(tag)) { UseShellExecute = true }); }
            catch { }
        }

        private void TriggerInPlaceUpdate()
        {
            if (_shuttingDown) return;
            if (Interlocked.Exchange(ref _updatingFlag, 1) == 1) return;
            string requestedTag = _availableUpdateTag;
            Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(delegate
            {
                if (_popup != null) _popup.SetUpdateInProgress(true);
            }));
            ThreadPool.QueueUserWorkItem(delegate
            {
                VerifiedUpdate update = null;
                bool handedOff = false;
                try
                {
                    string dlErr;
                    if (!UpdateChecker.DownloadVerifiedUpdate(requestedTag, out update, out dlErr))
                    {
                        Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(delegate
                        {
                            if (_shuttingDown) return;
                            MessageBox.Show(_popup,
                                Loc.T("Безопасная установка из приложения недоступна. Открываю официальную страницу релиза; текущая версия останется запущенной.",
                                      "Verified in-app installation is unavailable. Opening the official release page; the current version will remain running."),
                                "TempTray", MessageBoxButton.OK, MessageBoxImage.Information);
                            OpenOfficialRelease(requestedTag);
                        }));
                        return;
                    }
                    bool approved = update.TrustedPublisher;
                    if (!approved)
                    {
                        // A GitHub digest proves integrity of the exact official repository asset,
                        // but is not an independent publisher signature. Explicit consent, default No.
                        Dispatcher.Invoke(new Action(delegate
                        {
                            if (_shuttingDown) return;
                            string message = string.Format(Loc.T(
                                "TempTray {0}: SHA-256 совпадает с официальным релизом GitHub, но подпись издателя не подтверждена.\n\nУстановка запустит новый файл с правами администратора.\nSHA-256: {1}\n\nУстановить обновление?",
                                "TempTray {0}: SHA-256 matches the official GitHub release, but the publisher signature is not independently verified.\n\nInstalling will run the new file with administrator privileges.\nSHA-256: {1}\n\nInstall this update?"),
                                update.Release.Tag, update.Release.Sha256);
                            approved = MessageBox.Show(_popup, message, "TempTray", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
                        }));
                    }
                    if (!approved || _shuttingDown) return;
                    string launchErr;
                    if (UpdateChecker.LaunchSilentUpdateInstaller(update, approved, out launchErr))
                    {
                        handedOff = true;
                        Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(ShutdownApp));
                        return;
                    }
                    Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(delegate
                    {
                        if (!_shuttingDown) MessageBox.Show(_popup,
                            Loc.T("Не удалось подготовить безопасную установку. Текущая версия останется запущенной.",
                                  "Could not prepare a safe update. The current version will remain running."),
                            "TempTray", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }));
                }
                finally
                {
                    if (!handedOff) UpdateChecker.Discard(update);
                    if (!handedOff) Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(delegate
                    { if (!_shuttingDown && _popup != null) _popup.SetUpdateInProgress(false); }));
                    if (!handedOff) Interlocked.Exchange(ref _updatingFlag, 0);
                }
            });
        }

        private void ResetMinMax()
        {
            // Poll owns the hardware lock. Never wait for a driver call on the UI.
            Interlocked.Exchange(ref _resetMinMaxPending, 1);
            SchedulePollNow();
        }

        private void SchedulePollNow()
        {
            ThreadPool.QueueUserWorkItem(OnPollTick);
        }

        private void OnPollTick(object state)
        {
            if (_shuttingDown) return;
            if (Interlocked.Exchange(ref _pollingFlag, 1) == 1) return;
            try
            {
                if (_shuttingDown) return;
                // Driver discovery/initialization may itself take time; also run it off UI.
                if (_monitor == null) _monitor = new HardwareMonitor(_historyCapacity);
                if (_shuttingDown) return;
                if (Interlocked.Exchange(ref _resetMinMaxPending, 0) == 1)
                    _monitor.ResetMinMax();
                SensorSnapshot snap = _monitor.Poll();
                if (!_shuttingDown) _snapshotQueue.Publish(snap);
            }
            catch
            {
            }
            finally
            {
                Interlocked.Exchange(ref _pollingFlag, 0);
            }
        }

        private void ApplyLatestSnapshot(SensorSnapshot snap)
        {
            if (_shuttingDown) return;
            if (_widget != null && !object.ReferenceEquals(_lastWidgetSnap, snap))
            {
                _widget.UpdateSnapshot(snap);
                _lastWidgetSnap = snap;
            }
            if (_popup != null && _popup.IsVisible && !object.ReferenceEquals(_lastPopupSnap, snap))
            {
                _popup.UpdateSnapshot(snap);
                _lastPopupSnap = snap;
            }
        }

        private void TogglePopup()
        {
            if (_popup.IsVisible)
            {
                _popup.ClosePopup();
                return;
            }
            if ((DateTime.UtcNow - _popup.LastClosedUtc).TotalMilliseconds < 150)
            {
                return;
            }
            OpenPopup();
        }

        private void SyncAutostartFromSystem()
        {
            bool enabled = _taskInstalled && TaskbarInterop.IsAutostartEnabledFast();
            _autostartState = enabled;
            _widget.InvalidateAutostartCache(enabled);
            _popup.SetAutostartState(enabled);
        }

        private void OpenPopup()
        {
            _widget.CloseOpenMenu();
            SyncAutostartFromSystem();
            if ((DateTime.UtcNow - _lastUpdateCheckUtc).TotalMinutes >= 10.0)
                ThreadPool.QueueUserWorkItem(OnUpdateCheckTick);
            IntPtr tbHwnd;
            TaskbarInterop.RECT tbRect;
            TaskbarInterop.RECT trayRect;
            double scale = 1.0;
            if (TaskbarInterop.TryGetTaskbarAnchors(out tbHwnd, out tbRect, out trayRect))
            {
                scale = TaskbarInterop.GetTaskbarDpiScale(tbHwnd);
            }

            SensorSnapshot snapshot = _snapshotQueue.Latest;
            if (snapshot != null && !object.ReferenceEquals(snapshot, _lastPopupSnap))
            {
                _popup.UpdateSnapshot(snapshot);
                _lastPopupSnap = snapshot;
            }

            Rect widgetDip = new Rect(_lastLeft / scale, _lastTop / scale, _lastW / scale, _lastH / scale);
            Rect workArea = SystemParameters.WorkArea;
            _popup.ShowAboveAnchor(widgetDip, workArea);
        }

        private void UpdatePositionAndZOrder(bool force)
        {
            if (_shuttingDown || _widget == null) return;
            IntPtr myHwnd = _widget.Handle;
            if (myHwnd == IntPtr.Zero) return;

            IntPtr tbHwnd;
            TaskbarInterop.RECT tbRect;
            TaskbarInterop.RECT trayRect;
            bool ok = TaskbarInterop.TryGetTaskbarAnchors(out tbHwnd, out tbRect, out trayRect);

            double scale = ok ? TaskbarInterop.GetTaskbarDpiScale(tbHwnd) : 1.0;
            Size dipSz = _widget.GetDesiredDipSize();
            int wPx = (int)Math.Round(dipSz.Width * scale);
            int hPx = ok ? Math.Min(tbRect.Height - 4, (int)Math.Round(dipSz.Height * scale)) : (int)Math.Round(dipSz.Height * scale);
            if (ok && hPx < 24) hPx = tbRect.Height;
            int gapPx = (int)Math.Round(_config.GapPx * scale);

            int rightPx = 0;
            int leftPx = 0;
            int topPx = 0;
            bool validAnchor = ok && tbRect.Height >= 24 && tbRect.Height <= 120 && trayRect.Left > tbRect.Left;
            if (validAnchor)
            {
                rightPx = trayRect.Left - gapPx;
                leftPx = rightPx - wPx;
                topPx = tbRect.Top + (tbRect.Height - hPx) / 2;

                // Always publish our exact target dock slot to sibling widgets (CodexTray), even while hidden
                // in fullscreen or starting inside a fullscreen game, so zero overlap can ever happen!
                if (leftPx != _lastPublishedDockLeft || trayRect.Left != _lastPublishedTrayLeft)
                {
                    _lastPublishedDockLeft = leftPx;
                    _lastPublishedTrayLeft = trayRect.Left;
                    TaskbarInterop.PublishDockAnchor(myHwnd, leftPx, trayRect.Left);
                    TaskbarInterop.NotifyCodexTrayDockUpdated();
                }
            }

            if (ok)
                EnsureTaskbarLocationHook(tbHwnd);

            // Instant 0 ms hide during fullscreen / auto-hide taskbar, and instant 0 ms show the moment
            // Shell_TrayWnd returns above the foreground window — no GWLP_HWNDPARENT (Win 11 isolates
            // Shell_TrayWnd in its own Z-band) and no 100 ms artificial delay!
            bool obscured = !ok || TaskbarInterop.IsTaskbarHiddenOrObscured(tbHwnd, tbRect, _config.HideInFullscreen, !_widgetVisible, _myPid);
            if (obscured)
            {
                if (_widgetVisible)
                {
                    TaskbarInterop.SetWindowPos(myHwnd, TaskbarInterop.HWND_TOPMOST, 0, 0, 0, 0,
                        TaskbarInterop.SWP_NOMOVE | TaskbarInterop.SWP_NOSIZE | TaskbarInterop.SWP_NOACTIVATE | TaskbarInterop.SWP_HIDEWINDOW);
                    _widgetVisible = false;
                }
                return;
            }

            if (!validAnchor)
            {
                rightPx = trayRect.Left - gapPx;
                leftPx = rightPx - wPx;
                topPx = tbRect.Top + (tbRect.Height - hPx) / 2;
            }

            bool needsShow = !_widgetVisible;
            bool movedOrResized = force ||
                leftPx != _lastLeft ||
                topPx != _lastTop ||
                wPx != _lastW ||
                hPx != _lastH ||
                tbHwnd != _lastTaskbarHwnd;

            bool droppedBelowTaskbar = !TaskbarInterop.IsWindowAboveAnother(myHwnd, tbHwnd);

            if (movedOrResized || needsShow || droppedBelowTaskbar)
            {
                _lastLeft = leftPx;
                _lastTop = topPx;
                _lastW = wPx;
                _lastH = hPx;
                _lastTaskbarHwnd = tbHwnd;

                double targetDipW = wPx / scale;
                double targetDipH = hPx / scale;
                if (movedOrResized &&
                    (Math.Abs(_widget.Width - targetDipW) > 0.1 || Math.Abs(_widget.Height - targetDipH) > 0.1))
                {
                    _widget.Width = targetDipW;
                    _widget.Height = targetDipH;
                }

                if (needsShow)
                {
                    // Place & lay out while hidden, then reveal atomically in 1 frame with DWM transitions off
                    if (movedOrResized)
                    {
                        TaskbarInterop.SetWindowPos(myHwnd, TaskbarInterop.HWND_TOPMOST, leftPx, topPx, wPx, hPx,
                            TaskbarInterop.SWP_NOACTIVATE);
                        _widget.UpdateLayout();
                    }
                    TaskbarInterop.SetWindowPos(myHwnd, TaskbarInterop.HWND_TOPMOST, 0, 0, 0, 0,
                        TaskbarInterop.SWP_NOMOVE | TaskbarInterop.SWP_NOSIZE | TaskbarInterop.SWP_NOACTIVATE | TaskbarInterop.SWP_SHOWWINDOW);
                }
                else
                {
                    uint flags = TaskbarInterop.SWP_NOACTIVATE;
                    if (!movedOrResized) flags |= TaskbarInterop.SWP_NOMOVE | TaskbarInterop.SWP_NOSIZE;
                    TaskbarInterop.SetWindowPos(myHwnd, TaskbarInterop.HWND_TOPMOST, leftPx, topPx, wPx, hPx, flags);
                }
                _widgetVisible = true;

                if (movedOrResized && _popup != null && _popup.IsVisible)
                {
                    Rect widgetDip = new Rect(_lastLeft / scale, _lastTop / scale, _lastW / scale, _lastH / scale);
                    _popup.UpdateAnchorIfVisible(widgetDip, SystemParameters.WorkArea);
                }
            }
        }

        private void ToggleAutostart()
        {
            if (Interlocked.Exchange(ref _autostartBusy, 1) == 1)
                return;

            bool currentEnabled = _taskInstalled && TaskbarInterop.IsAutostartEnabledFast();
            bool targetEnabled = !currentEnabled;

            if (!_isElevated && (targetEnabled && !_taskInstalled))
            {
                Interlocked.Exchange(ref _autostartBusy, 0);
                RunElevatedSetupOrRelaunch();
                return;
            }

            // Instant optimistic UI update (0 ms!) — writes HKCU\Run + StartupApproved\Run in sync with Task Manager.
            _autostartState = targetEnabled;
            _widget.InvalidateAutostartCache(targetEnabled);
            _popup.SetAutostartState(targetEnabled);

            string exePath = Process.GetCurrentProcess().MainModule.FileName;
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool ok = true;
                string err = "";
                try
                {
                    if (targetEnabled && _isElevated)
                    {
                        ok = TaskbarInterop.RegisterAutostartTaskElevated(exePath, out err);
                        if (ok) _taskInstalled = true;
                    }
                    if (ok)
                    {
                        ok = TaskbarInterop.SetRunEntryEnabled(exePath, targetEnabled, out err);
                    }

                    if (!ok)
                        LogFatalError(targetEnabled ? "EnableAutostart" : "DisableAutostart", new Exception(err));

                    bool actual = _taskInstalled && TaskbarInterop.IsAutostartEnabledFast();
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (_shuttingDown) return;
                        _autostartState = actual;
                        _widget.InvalidateAutostartCache(actual);
                        _popup.SetAutostartState(actual);
                    }));
                }
                finally
                {
                    Interlocked.Exchange(ref _autostartBusy, 0);
                }
            });
        }

        private void RunElevatedSetupOrRelaunch()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string[] scripts = new string[]
            {
                Path.Combine(baseDir, "Install.ps1"),
                Path.Combine(Directory.GetParent(baseDir.TrimEnd('\\')) != null ? Directory.GetParent(baseDir.TrimEnd('\\')).FullName : baseDir, "Install.ps1")
            };

            string installScript = null;
            for (int i = 0; i < scripts.Length; i++)
            {
                if (File.Exists(scripts[i]))
                {
                    installScript = scripts[i];
                    break;
                }
            }

            try
            {
                if (!_isElevated && TaskbarInterop.IsAutostartTaskInstalled())
                {
                    if (TaskbarInterop.RunAutostartTask())
                    {
                        ShutdownApp();
                        return;
                    }
                }
                if (installScript != null)
                {
                    ProcessStartInfo psi = new ProcessStartInfo(
                        "powershell.exe",
                        "-NoProfile -ExecutionPolicy Bypass -File \"" + installScript + "\"");
                    psi.UseShellExecute = true;
                    psi.Verb = "runas";
                    Process.Start(psi);
                }
                else
                {
                    string exe = Process.GetCurrentProcess().MainModule.FileName;
                    ProcessStartInfo psi = new ProcessStartInfo(exe);
                    psi.UseShellExecute = true;
                    psi.Verb = "runas";
                    Process.Start(psi);
                    ShutdownApp();
                }
            }
            catch
            {
            }
        }

        private static void LogFatalError(string source, Exception ex)
        {
            try
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "TempTray");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string line = string.Format("[{0:yyyy-MM-dd HH:mm:ss}] [{1}] {2}{3}",
                    DateTime.Now, source, ex != null ? ex.ToString() : "null", Environment.NewLine);
                File.AppendAllText(Path.Combine(dir, "error.log"), line);
            }
            catch
            {
            }
        }

        private void ShutdownApp()
        {
            if (_shuttingDown) return;
            _shuttingDown = true;

            try { if (_delayedSyncTimer != null) _delayedSyncTimer.Stop(); } catch { }
            try { if (_eventSyncTimer != null) _eventSyncTimer.Stop(); } catch { }
            try { if (_tbStateHook != IntPtr.Zero) { TaskbarInterop.UnhookWinEvent(_tbStateHook); _tbStateHook = IntPtr.Zero; } } catch { }
            try { if (_tbLocationHook != IntPtr.Zero) { TaskbarInterop.UnhookWinEvent(_tbLocationHook); _tbLocationHook = IntPtr.Zero; } } catch { }
            try { if (_fgHook != IntPtr.Zero) { TaskbarInterop.UnhookWinEvent(_fgHook); _fgHook = IntPtr.Zero; } } catch { }
            try { if (_minHook != IntPtr.Zero) { TaskbarInterop.UnhookWinEvent(_minHook); _minHook = IntPtr.Zero; } } catch { }
            try { if (_cloakHook != IntPtr.Zero) { TaskbarInterop.UnhookWinEvent(_cloakHook); _cloakHook = IntPtr.Zero; } } catch { }
            try { if (_positionTimer != null) _positionTimer.Stop(); } catch { }
            try { if (_updateTimer != null) _updateTimer.Dispose(); } catch { }
            try { if (_pollTimer != null) _pollTimer.Dispose(); } catch { }
            try { if (_exitWaitReg != null) _exitWaitReg.Unregister(null); } catch { }
            try { if (_exitEvent != null) _exitEvent.Close(); } catch { }
            try { if (_popup != null) _popup.Close(); } catch { }
            try { if (_widget != null) _widget.Close(); } catch { }
            // A stalled native driver must not hold the window open on exit.
            // Best-effort cleanup on a worker; Windows releases process handles at exit.
            if (Interlocked.CompareExchange(ref _pollingFlag, 1, 0) == 0)
            {
                HardwareMonitor monitor = _monitor;
                if (monitor != null) ThreadPool.QueueUserWorkItem(delegate
                { try { monitor.Dispose(); } catch { } });
            }

            Shutdown(0);
        }
    }

    public static class IconGenerator
    {
        public static void Generate(string icoPath)
        {
            int[] sizes = new int[] { 16, 24, 32, 48, 64, 256 };
            byte[][] pngs = new byte[sizes.Length][];

            for (int i = 0; i < sizes.Length; i++)
            {
                pngs[i] = RenderPngBytes(sizes[i]);
            }

            using (FileStream fs = File.Create(icoPath))
            using (BinaryWriter bw = new BinaryWriter(fs))
            {
                bw.Write((ushort)0); // reserved
                bw.Write((ushort)1); // icon type
                bw.Write((ushort)sizes.Length);

                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    int sz = sizes[i];
                    bw.Write((byte)(sz >= 256 ? 0 : sz));
                    bw.Write((byte)(sz >= 256 ? 0 : sz));
                    bw.Write((byte)0);
                    bw.Write((byte)0);
                    bw.Write((ushort)1);
                    bw.Write((ushort)32);
                    bw.Write((uint)pngs[i].Length);
                    bw.Write((uint)offset);
                    offset += pngs[i].Length;
                }

                for (int i = 0; i < sizes.Length; i++)
                    bw.Write(pngs[i]);
            }
        }

        private static byte[] RenderPngBytes(int size)
        {
            using (System.Drawing.Bitmap bmp = new System.Drawing.Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(System.Drawing.Color.Transparent);

                float pad = size * 0.06f;
                float rectSz = size - pad * 2;
                float r = size * 0.22f;

                using (System.Drawing.Drawing2D.GraphicsPath bgPath = RoundedRect(pad, pad, rectSz, rectSz, r))
                using (System.Drawing.Drawing2D.LinearGradientBrush bgBrush = new System.Drawing.Drawing2D.LinearGradientBrush(
                    new System.Drawing.PointF(0, 0),
                    new System.Drawing.PointF(size, size),
                    System.Drawing.Color.FromArgb(255, 28, 32, 42),
                    System.Drawing.Color.FromArgb(255, 16, 18, 24)))
                using (System.Drawing.Pen borderPen = new System.Drawing.Pen(System.Drawing.Color.FromArgb(90, 255, 255, 255), Math.Max(1f, size * 0.03f)))
                {
                    g.FillPath(bgBrush, bgPath);
                    g.DrawPath(borderPen, bgPath);
                }

                // Temperature arc gauge
                float arcPad = size * 0.22f;
                float arcSz = size - arcPad * 2;
                float stroke = Math.Max(2f, size * 0.11f);
                using (System.Drawing.Pen trackPen = new System.Drawing.Pen(System.Drawing.Color.FromArgb(55, 255, 255, 255), stroke))
                {
                    trackPen.StartCap = System.Drawing.Drawing2D.LineCap.Round;
                    trackPen.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                    g.DrawArc(trackPen, arcPad, arcPad, arcSz, arcSz, 135, 270);
                }

                using (System.Drawing.Drawing2D.LinearGradientBrush arcBrush = new System.Drawing.Drawing2D.LinearGradientBrush(
                    new System.Drawing.PointF(0, size),
                    new System.Drawing.PointF(size, 0),
                    System.Drawing.Color.FromArgb(255, 56, 189, 248),
                    System.Drawing.Color.FromArgb(255, 251, 146, 60)))
                using (System.Drawing.Pen arcPen = new System.Drawing.Pen(arcBrush, stroke))
                {
                    arcPen.StartCap = System.Drawing.Drawing2D.LineCap.Round;
                    arcPen.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                    g.DrawArc(arcPen, arcPad, arcPad, arcSz, arcSz, 135, 200);
                }

                // Center degree dot
                float dotSz = size * 0.18f;
                using (System.Drawing.SolidBrush dotBrush = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(255, 243, 244, 246)))
                {
                    g.FillEllipse(dotBrush, (size - dotSz) / 2f, (size - dotSz) / 2f, dotSz, dotSz);
                }

                using (MemoryStream ms = new MemoryStream())
                {
                    bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                    return ms.ToArray();
                }
            }
        }

        private static System.Drawing.Drawing2D.GraphicsPath RoundedRect(float x, float y, float w, float h, float r)
        {
            System.Drawing.Drawing2D.GraphicsPath path = new System.Drawing.Drawing2D.GraphicsPath();
            float d = r * 2f;
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + w - d, y, d, d, 270, 90);
            path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            path.AddArc(x, y + h - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
