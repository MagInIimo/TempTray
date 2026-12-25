using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace TempTray
{
    public sealed class WidgetWindow : Window
    {
        private readonly AppConfig _config;
        private readonly Border _pill;
        private readonly Grid _contentHost;

        private Palette _palette;
        private SensorSnapshot _snapshot;
        private bool _hovered;
        private bool _popupOpen;
        private bool _isLight;
        private HwndSource _hwndSource;
        private uint _taskbarCreatedMsg;
        private ContextMenu _openMenu;
        private System.Windows.Threading.DispatcherTimer _menuDismissTimer;
        private IntPtr _menuOpenFg;
        private bool _wasLeftDown;
        private bool _wasRightDown;
        private bool _wasMidDown;
        private uint _myPid;

        // Cached layout/visual/chrome/tooltip states to avoid redundant WPF work on idle ticks
        private bool _cachedSizeValid;
        private WidgetLayoutMode _cachedSizeMode;
        private bool _cachedSizeShowLabels;
        private bool _cachedSizeShowDegree;
        private Size _cachedDesiredSize;

        private bool _hasRenderedState;
        private string _lastCpuText;
        private string _lastGpuText;
        private Color _lastCpuAccent;
        private Color _lastGpuAccent;
        private Color _lastCpuValColor;
        private Color _lastGpuValColor;
        private WidgetLayoutMode _lastMode;
        private bool _lastShowLabels;
        private bool _lastShowDegree;
        private bool _lastIsLight;

        private bool _lastChromeValid;
        private bool _lastChromeCritical;
        private bool _lastChromeHovered;
        private bool _lastChromePopupOpen;
        private bool _lastChromeSubtleBg;
        private bool _lastChromeIsLight;

        private bool _lastTipValid;
        private bool _lastTipCpuAvail;
        private int _lastTipCpuTemp;
        private int _lastTipCpuLoad;
        private int _lastTipCpuPowTenths;
        private string _lastTipCpuStatus;
        private bool _lastTipGpuAvail;
        private int _lastTipGpuTemp;
        private uint _lastTipGpuLoad;
        private int _lastTipGpuPow;
        private int _lastTipGpuPowPct;
        private string _lastTipGpuStatus;

        public event Action TogglePopupRequested;
        public event Action OpenPopupRequested;
        public event Action<WidgetLayoutMode> LayoutChanged;
        public event Action<int> IntervalChanged;
        public event Action<int> GapChanged;
        public event Action ToggleLabelsRequested;
        public event Action ToggleBackgroundRequested;
        public event Action ToggleFullscreenHideRequested;
        public event Action ResetMinMaxRequested;
        public event Action ToggleAutostartRequested;
        public event Action<string> LanguageChanged;
        public event Action ElevateRequested;
        public event Action ExitRequested;
        public event Action TaskbarRecreated;
        public event Action DisplayChanged;
        public event Action ThemeChanged;
        public event Action MenuOpening;

        private bool _autostartCached;
        private DateTime _autostartCacheTime = DateTime.MinValue;

        public void InvalidateAutostartCache(bool knownState)
        {
            _autostartCached = knownState;
            _autostartCacheTime = DateTime.UtcNow;
        }

        private bool GetAutostartCached()
        {
            if ((DateTime.UtcNow - _autostartCacheTime).TotalSeconds > 1.0)
            {
                _autostartCached = TaskbarInterop.IsAutostartEnabledFast();
                _autostartCacheTime = DateTime.UtcNow;
            }
            return _autostartCached;
        }

        public IntPtr Handle
        {
            get { return new WindowInteropHelper(this).Handle; }
        }

        public WidgetWindow(AppConfig config)
        {
            _config = config;
            _isLight = TaskbarInterop.IsSystemLightTheme();
            _palette = Palette.Create(_isLight);
            _snapshot = new SensorSnapshot();

            Title = "TempTray";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.Manual;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);

            _contentHost = new Grid();

            _pill = new Border();
            _pill.CornerRadius = new CornerRadius(6);
            _pill.BorderThickness = new Thickness(1);
            _pill.Child = _contentHost;
            _pill.Cursor = Cursors.Arrow;
            _myPid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;

            Content = _pill;

            _menuDismissTimer = new System.Windows.Threading.DispatcherTimer(
                System.Windows.Threading.DispatcherPriority.Input, Dispatcher);
            _menuDismissTimer.Interval = TimeSpan.FromMilliseconds(35);
            _menuDismissTimer.Tick += OnMenuDismissTick;

            Closed += delegate
            {
                _menuDismissTimer.Stop();
                if (_hwndSource != null)
                {
                    _hwndSource.RemoveHook(WndProc);
                    _hwndSource = null;
                }
            };

            MouseEnter += OnHoverEnter;
            MouseLeave += OnHoverLeave;
            MouseLeftButtonUp += OnLeftClick;
            MouseRightButtonUp += OnRightClick;

            UpdateVisualContent(true);
            UpdatePillChrome();
            UpdateSizeForMode();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            IntPtr hwnd = Handle;
            TaskbarInterop.ApplyToolWindowStyles(hwnd);
            _taskbarCreatedMsg = TaskbarInterop.RegisterWindowMessage("TaskbarCreated");
            _hwndSource = HwndSource.FromHwnd(hwnd);
            if (_hwndSource != null)
                _hwndSource.AddHook(WndProc);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == TaskbarInterop.WM_MOUSEACTIVATE)
            {
                handled = true;
                return new IntPtr(TaskbarInterop.MA_NOACTIVATE);
            }
            if (_taskbarCreatedMsg != 0 && (uint)msg == _taskbarCreatedMsg)
            {
                Action handler = TaskbarRecreated;
                if (handler != null) handler();
            }
            if (msg == TaskbarInterop.WM_DISPLAYCHANGE || msg == TaskbarInterop.WM_DPICHANGED)
            {
                Action dh = DisplayChanged;
                if (dh != null) dh();
            }
            if (msg == TaskbarInterop.WM_SETTINGCHANGE)
            {
                bool light = TaskbarInterop.IsSystemLightTheme();
                if (light != _isLight)
                {
                    SetTheme(light);
                    Action th = ThemeChanged;
                    if (th != null) th();
                }
            }
            return IntPtr.Zero;
        }

        public void SetTheme(bool isLight)
        {
            _isLight = isLight;
            _palette = Palette.Create(isLight);
            _lastChromeValid = false;
            UpdateVisualContent(true);
            UpdatePillChrome();
        }

        public void SetPopupOpen(bool open)
        {
            _popupOpen = open;
            UpdatePillChrome();
        }

        public void UpdateSnapshot(SensorSnapshot snap)
        {
            _snapshot = snap ?? new SensorSnapshot();
            UpdateVisualContent(false);
            UpdatePillChrome();
            UpdateTooltip();
        }

        public void ApplyConfigChanges()
        {
            _cachedSizeValid = false;
            _lastChromeValid = false;
            _lastTipValid = false;
            UpdateVisualContent(true);
            UpdatePillChrome();
            UpdateSizeForMode();
            UpdateTooltip();
        }

        public Size GetDesiredDipSize()
        {
            WidgetLayoutMode mode = _config.GetLayoutMode();
            if (_cachedSizeValid &&
                _cachedSizeMode == mode &&
                _cachedSizeShowLabels == _config.ShowLabels &&
                _cachedSizeShowDegree == _config.ShowDegreeSymbol)
            {
                return _cachedDesiredSize;
            }

            double h = mode == WidgetLayoutMode.Horizontal ? 38 : 40;

            // Measure actual pill content dynamically so no combination of mode/labels/3-digit temps ever clips!
            // Build with worst-case width text ("100°") so width stays rock-solid without jumping.
            double measuredW = MeasureStablePillWidth(mode, _config.ShowLabels, _config.ShowDegreeSymbol, h);
            _cachedDesiredSize = new Size(measuredW, h);
            _cachedSizeMode = mode;
            _cachedSizeShowLabels = _config.ShowLabels;
            _cachedSizeShowDegree = _config.ShowDegreeSymbol;
            _cachedSizeValid = true;
            return _cachedDesiredSize;
        }

        private static double MeasureStablePillWidth(WidgetLayoutMode mode, bool showLabels, bool showDegree, double height)
        {
            AppConfig tmpCfg = new AppConfig();
            tmpCfg.SetLayoutMode(mode);
            tmpCfg.ShowLabels = showLabels;
            tmpCfg.ShowDegreeSymbol = showDegree;

            SensorSnapshot wideSnap = new SensorSnapshot();
            wideSnap.CpuTempAvailable = true;
            wideSnap.GpuTempAvailable = true;
            wideSnap.CpuTempC = 100;
            wideSnap.GpuTempC = 100;

            Border tmpBorder = new Border();
            tmpBorder.BorderThickness = new Thickness(1);
            Grid tmpHost = new Grid();
            PopulateContent(tmpHost, wideSnap, tmpCfg, Palette.Create(false));
            tmpBorder.Child = tmpHost;
            tmpBorder.Measure(new Size(double.PositiveInfinity, height));

            double w = Math.Ceiling(tmpBorder.DesiredSize.Width) + 4;
            if (mode == WidgetLayoutMode.Horizontal)
                return Math.Max(showLabels ? 176 : 126, w);
            if (mode == WidgetLayoutMode.Compact)
                return Math.Max(52, w);
            return Math.Max(showLabels ? 86 : 56, w);
        }

        private void UpdateSizeForMode()
        {
            Size sz = GetDesiredDipSize();
            Width = sz.Width;
            Height = sz.Height;
        }

        private void OnHoverEnter(object sender, MouseEventArgs e)
        {
            _hovered = true;
            UpdatePillChrome();
        }

        private void OnHoverLeave(object sender, MouseEventArgs e)
        {
            _hovered = false;
            UpdatePillChrome();
        }

        private void OnLeftClick(object sender, MouseButtonEventArgs e)
        {
            CloseOpenMenu();
            Action handler = TogglePopupRequested;
            if (handler != null) handler();
        }

        private void OnRightClick(object sender, MouseButtonEventArgs e)
        {
            if (_openMenu != null && _openMenu.IsOpen)
            {
                CloseOpenMenu();
                e.Handled = true;
                return;
            }

            Action opening = MenuOpening;
            if (opening != null) opening();

            ContextMenu menu = BuildContextMenu();
            menu.PlacementTarget = _pill;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Top;
            // Align cleanly above the widget pill, accounting for the 6px shadow margin inside the menu template
            menu.VerticalOffset = -4;
            menu.HorizontalOffset = -6;
            menu.StaysOpen = false;

            menu.Opened += delegate
            {
                _openMenu = menu;
                _wasLeftDown = (TaskbarInterop.GetAsyncKeyState(TaskbarInterop.VK_LBUTTON) & 0x8000) != 0;
                _wasRightDown = (TaskbarInterop.GetAsyncKeyState(TaskbarInterop.VK_RBUTTON) & 0x8000) != 0;
                _wasMidDown = (TaskbarInterop.GetAsyncKeyState(TaskbarInterop.VK_MBUTTON) & 0x8000) != 0;

                // Give the menu popup foreground ownership so Esc, keyboard navigation, and OS deactivation work reliably
                PresentationSource src = PresentationSource.FromVisual(menu);
                HwndSource hs = src as HwndSource;
                if (hs != null && hs.Handle != IntPtr.Zero)
                {
                    TaskbarInterop.SetForegroundWindow(hs.Handle);
                }
                _menuOpenFg = TaskbarInterop.GetForegroundWindow();
                _menuDismissTimer.Start();
            };

            menu.Closed += delegate
            {
                _menuDismissTimer.Stop();
                if (_openMenu == menu) _openMenu = null;
            };

            _openMenu = menu;
            menu.IsOpen = true;
            e.Handled = true;
        }

        public void CloseOpenMenu()
        {
            _menuDismissTimer.Stop();
            if (_openMenu != null)
            {
                _openMenu.IsOpen = false;
                _openMenu = null;
            }
        }

        private void OnMenuDismissTick(object sender, EventArgs e)
        {
            if (_openMenu == null || !_openMenu.IsOpen)
            {
                _menuDismissTimer.Stop();
                return;
            }

            // Close immediately on Escape
            if ((TaskbarInterop.GetAsyncKeyState(TaskbarInterop.VK_ESCAPE) & 0x8000) != 0)
            {
                CloseOpenMenu();
                return;
            }

            // Close immediately when user switches focus / clicks another app (Alt+Tab, clicking Antigravity, etc.)
            IntPtr curFg = TaskbarInterop.GetForegroundWindow();
            if (_menuOpenFg != IntPtr.Zero && curFg != _menuOpenFg && !IsWindowOwnedByMe(curFg))
            {
                CloseOpenMenu();
                return;
            }

            // Detect any mouse button press OUTSIDE our menu/submenu popups (works even on WS_EX_NOACTIVATE windows!)
            bool lDown = (TaskbarInterop.GetAsyncKeyState(TaskbarInterop.VK_LBUTTON) & 0x8000) != 0;
            bool rDown = (TaskbarInterop.GetAsyncKeyState(TaskbarInterop.VK_RBUTTON) & 0x8000) != 0;
            bool mDown = (TaskbarInterop.GetAsyncKeyState(TaskbarInterop.VK_MBUTTON) & 0x8000) != 0;

            bool lPressed = lDown && !_wasLeftDown;
            bool rPressed = rDown && !_wasRightDown;
            bool mPressed = mDown && !_wasMidDown;

            _wasLeftDown = lDown;
            _wasRightDown = rDown;
            _wasMidDown = mDown;

            if (lPressed || rPressed || mPressed)
            {
                TaskbarInterop.POINT pt;
                if (TaskbarInterop.GetCursorPos(out pt))
                {
                    IntPtr hitHwnd = TaskbarInterop.WindowFromPoint(pt);
                    if (!IsWindowOwnedByMe(hitHwnd))
                    {
                        CloseOpenMenu();
                    }
                }
            }
        }

        private bool IsWindowOwnedByMe(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            uint pid;
            TaskbarInterop.GetWindowThreadProcessId(hwnd, out pid);
            return pid == _myPid;
        }

        private void UpdatePillChrome()
        {
            bool isCritical =
                (_snapshot.CpuTempAvailable && _snapshot.CpuTempC >= _config.CriticalTemp) ||
                (_snapshot.GpuTempAvailable && _snapshot.GpuTempC >= _config.CriticalTemp);

            if (_lastChromeValid &&
                isCritical == _lastChromeCritical &&
                _hovered == _lastChromeHovered &&
                _popupOpen == _lastChromePopupOpen &&
                _config.UseSubtleBackground == _lastChromeSubtleBg &&
                _isLight == _lastChromeIsLight)
            {
                return;
            }

            _lastChromeValid = true;
            _lastChromeCritical = isCritical;
            _lastChromeHovered = _hovered;
            _lastChromePopupOpen = _popupOpen;
            _lastChromeSubtleBg = _config.UseSubtleBackground;
            _lastChromeIsLight = _isLight;

            if (_popupOpen)
            {
                _pill.Background = Theme.FreezeBrush(_palette.PillActiveBg);
                _pill.BorderBrush = Theme.FreezeBrush(isCritical ? _palette.PillCriticalBorder : _palette.PillHoverBorder);
            }
            else if (_hovered)
            {
                _pill.Background = Theme.FreezeBrush(_palette.PillHoverBg);
                _pill.BorderBrush = Theme.FreezeBrush(isCritical ? _palette.PillCriticalBorder : _palette.PillHoverBorder);
            }
            else if (_config.UseSubtleBackground)
            {
                _pill.Background = Theme.FreezeBrush(_palette.PillBg);
                _pill.BorderBrush = Theme.FreezeBrush(isCritical ? _palette.PillCriticalBorder : _palette.PillBorder);
            }
            else
            {
                _pill.Background = Brushes.Transparent;
                _pill.BorderBrush = isCritical ? Theme.FreezeBrush(_palette.PillCriticalBorder) : Brushes.Transparent;
            }
        }

        private void UpdateTooltip()
        {
            int cpuLoadInt = (int)Math.Round(_snapshot.CpuLoadPercent);
            int cpuPowTenths = _snapshot.CpuPowerW > 0.1 ? (int)Math.Round(_snapshot.CpuPowerW * 10.0) : -1;
            int gpuPowInt = _snapshot.GpuPowerW > 0.1 ? (int)Math.Round(_snapshot.GpuPowerW) : -1;
            int gpuPowPctInt = (_snapshot.GpuPowerW <= 0.1 && _snapshot.GpuPowerPercentAvailable)
                ? (int)Math.Round(_snapshot.GpuPowerPercent)
                : -1;

            if (_lastTipValid &&
                _lastTipCpuAvail == _snapshot.CpuTempAvailable &&
                _lastTipCpuTemp == _snapshot.CpuTempC &&
                _lastTipCpuLoad == cpuLoadInt &&
                _lastTipCpuPowTenths == cpuPowTenths &&
                string.Equals(_lastTipCpuStatus, _snapshot.CpuStatusText, StringComparison.Ordinal) &&
                _lastTipGpuAvail == _snapshot.GpuTempAvailable &&
                _lastTipGpuTemp == _snapshot.GpuTempC &&
                _lastTipGpuLoad == _snapshot.GpuLoadPercent &&
                _lastTipGpuPow == gpuPowInt &&
                _lastTipGpuPowPct == gpuPowPctInt &&
                string.Equals(_lastTipGpuStatus, _snapshot.GpuStatusText, StringComparison.Ordinal))
            {
                return;
            }

            _lastTipValid = true;
            _lastTipCpuAvail = _snapshot.CpuTempAvailable;
            _lastTipCpuTemp = _snapshot.CpuTempC;
            _lastTipCpuLoad = cpuLoadInt;
            _lastTipCpuPowTenths = cpuPowTenths;
            _lastTipCpuStatus = _snapshot.CpuStatusText;
            _lastTipGpuAvail = _snapshot.GpuTempAvailable;
            _lastTipGpuTemp = _snapshot.GpuTempC;
            _lastTipGpuLoad = _snapshot.GpuLoadPercent;
            _lastTipGpuPow = gpuPowInt;
            _lastTipGpuPowPct = gpuPowPctInt;
            _lastTipGpuStatus = _snapshot.GpuStatusText;

            string loadWord = Loc.T("загрузка", "load");
            string wattUnit = Loc.T("Вт", "W");
            string noData = Loc.T("нет данных", "no data");

            string cpuStr = _snapshot.CpuTempAvailable
                ? string.Format("CPU: {0}°C ({1} {2:0}%{3})",
                    _snapshot.CpuTempC,
                    loadWord,
                    _snapshot.CpuLoadPercent,
                    _snapshot.CpuPowerW > 0.1 ? string.Format(", {0:0.0} {1}", _snapshot.CpuPowerW, wattUnit) : "")
                : string.Format("CPU: — ({0})", string.IsNullOrEmpty(_snapshot.CpuStatusText) ? noData : _snapshot.CpuStatusText);

            string gpuPowStr = _snapshot.GpuPowerW > 0.1
                ? string.Format(", {0:0} {1}", _snapshot.GpuPowerW, wattUnit)
                : (_snapshot.GpuPowerPercentAvailable ? string.Format(", {0:0}% TDP", _snapshot.GpuPowerPercent) : "");

            string gpuStr = _snapshot.GpuTempAvailable
                ? string.Format("GPU: {0}°C ({1} {2}%{3})",
                    _snapshot.GpuTempC,
                    loadWord,
                    _snapshot.GpuLoadPercent,
                    gpuPowStr)
                : string.Format("GPU: — ({0})", string.IsNullOrEmpty(_snapshot.GpuStatusText) ? noData : _snapshot.GpuStatusText);

            ToolTip = cpuStr + "\n" + gpuStr + "\n" + Loc.T("ЛКМ — подробнее  •  ПКМ — настройки", "LMB — details  •  RMB — settings");
        }

        public UIElement BuildVisualElementForPreview(SensorSnapshot snap, AppConfig cfg, bool isLight, bool hovered)
        {
            Palette pal = Palette.Create(isLight);
            WidgetLayoutMode mode = cfg.GetLayoutMode();
            double h = mode == WidgetLayoutMode.Horizontal ? 38 : 40;
            double w = MeasureStablePillWidth(mode, cfg.ShowLabels, cfg.ShowDegreeSymbol, h);

            bool isCritical =
                (snap.CpuTempAvailable && snap.CpuTempC >= cfg.CriticalTemp) ||
                (snap.GpuTempAvailable && snap.GpuTempC >= cfg.CriticalTemp);

            Border border = new Border();
            border.Width = w;
            border.Height = h;
            border.CornerRadius = new CornerRadius(6);
            border.BorderThickness = new Thickness(1);
            border.Background = hovered ? Theme.FreezeBrush(pal.PillHoverBg)
                : (cfg.UseSubtleBackground ? Theme.FreezeBrush(pal.PillBg) : Brushes.Transparent);
            border.BorderBrush = isCritical ? Theme.FreezeBrush(pal.PillCriticalBorder)
                : (hovered ? Theme.FreezeBrush(pal.PillHoverBorder)
                : (cfg.UseSubtleBackground ? Theme.FreezeBrush(pal.PillBorder) : Brushes.Transparent));

            Grid host = new Grid();
            PopulateContent(host, snap, cfg, pal);
            border.Child = host;
            return border;
        }

        private void UpdateVisualContent(bool force)
        {
            Color cpuAccent = Theme.GetTempAccentColor(_snapshot.CpuTempC, _snapshot.CpuTempAvailable, _config, _palette.IsLight);
            Color gpuAccent = Theme.GetTempAccentColor(_snapshot.GpuTempC, _snapshot.GpuTempAvailable, _config, _palette.IsLight);
            Color cpuValColor = Theme.GetTempTextColor(_snapshot.CpuTempC, _snapshot.CpuTempAvailable, _config, _palette);
            Color gpuValColor = Theme.GetTempTextColor(_snapshot.GpuTempC, _snapshot.GpuTempAvailable, _config, _palette);
            string cpuText = Theme.FormatTemp(_snapshot.CpuTempC, _snapshot.CpuTempAvailable, _config.ShowDegreeSymbol);
            string gpuText = Theme.FormatTemp(_snapshot.GpuTempC, _snapshot.GpuTempAvailable, _config.ShowDegreeSymbol);
            WidgetLayoutMode mode = _config.GetLayoutMode();

            if (!force && _hasRenderedState &&
                cpuText == _lastCpuText &&
                gpuText == _lastGpuText &&
                cpuAccent == _lastCpuAccent &&
                gpuAccent == _lastGpuAccent &&
                cpuValColor == _lastCpuValColor &&
                gpuValColor == _lastGpuValColor &&
                mode == _lastMode &&
                _config.ShowLabels == _lastShowLabels &&
                _config.ShowDegreeSymbol == _lastShowDegree &&
                _palette.IsLight == _lastIsLight)
            {
                return;
            }

            _hasRenderedState = true;
            _lastCpuText = cpuText;
            _lastGpuText = gpuText;
            _lastCpuAccent = cpuAccent;
            _lastGpuAccent = gpuAccent;
            _lastCpuValColor = cpuValColor;
            _lastGpuValColor = gpuValColor;
            _lastMode = mode;
            _lastShowLabels = _config.ShowLabels;
            _lastShowDegree = _config.ShowDegreeSymbol;
            _lastIsLight = _palette.IsLight;

            PopulateContent(_contentHost, _snapshot, _config, _palette);
        }

        private static void PopulateContent(Grid host, SensorSnapshot snap, AppConfig cfg, Palette pal)
        {
            host.Children.Clear();
            host.RowDefinitions.Clear();
            host.ColumnDefinitions.Clear();

            Color cpuAccent = Theme.GetTempAccentColor(snap.CpuTempC, snap.CpuTempAvailable, cfg, pal.IsLight);
            Color gpuAccent = Theme.GetTempAccentColor(snap.GpuTempC, snap.GpuTempAvailable, cfg, pal.IsLight);
            Color cpuValColor = Theme.GetTempTextColor(snap.CpuTempC, snap.CpuTempAvailable, cfg, pal);
            Color gpuValColor = Theme.GetTempTextColor(snap.GpuTempC, snap.GpuTempAvailable, cfg, pal);

            string cpuText = Theme.FormatTemp(snap.CpuTempC, snap.CpuTempAvailable, cfg.ShowDegreeSymbol);
            string gpuText = Theme.FormatTemp(snap.GpuTempC, snap.GpuTempAvailable, cfg.ShowDegreeSymbol);

            WidgetLayoutMode mode = cfg.GetLayoutMode();

            if (mode == WidgetLayoutMode.Horizontal)
            {
                host.Margin = new Thickness(11, 0, 11, 0);
                host.HorizontalAlignment = HorizontalAlignment.Center;
                host.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                host.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                host.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                UIElement cpuCell = BuildHorizontalItem(true, cfg.ShowLabels ? "CPU" : null, cpuText, cpuAccent, cpuValColor, pal);
                Grid.SetColumn(cpuCell, 0);
                host.Children.Add(cpuCell);

                Rectangle div = new Rectangle();
                div.Width = 1;
                div.Height = 16;
                div.Fill = Theme.FreezeBrush(pal.Divider);
                div.Margin = new Thickness(8, 0, 8, 0);
                div.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(div, 1);
                host.Children.Add(div);

                UIElement gpuCell = BuildHorizontalItem(false, cfg.ShowLabels ? "GPU" : null, gpuText, gpuAccent, gpuValColor, pal);
                Grid.SetColumn(gpuCell, 2);
                host.Children.Add(gpuCell);
                return;
            }

            if (mode == WidgetLayoutMode.Compact)
            {
                host.Margin = new Thickness(7, 2, 7, 2);
                host.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                host.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

                UIElement r1 = BuildCompactRow(cpuText, cpuAccent, cpuValColor);
                Grid.SetRow(r1, 0);
                host.Children.Add(r1);

                UIElement r2 = BuildCompactRow(gpuText, gpuAccent, gpuValColor);
                Grid.SetRow(r2, 1);
                host.Children.Add(r2);
                return;
            }

            // Default: Stacked two-line pill (matches native Windows 11 clock cadence)
            host.Margin = new Thickness(cfg.ShowLabels ? 8 : 7, 2, 9, 2);
            host.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            host.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            UIElement rowCpu = BuildStackedRow(true, cfg.ShowLabels ? "CPU" : null, cpuText, cpuAccent, cpuValColor, pal);
            Grid.SetRow(rowCpu, 0);
            host.Children.Add(rowCpu);

            UIElement rowGpu = BuildStackedRow(false, cfg.ShowLabels ? "GPU" : null, gpuText, gpuAccent, gpuValColor, pal);
            Grid.SetRow(rowGpu, 1);
            host.Children.Add(rowGpu);
        }

        private static UIElement BuildStackedRow(bool isCpu, string label, string tempText, Color accent, Color valColor, Palette pal)
        {
            Grid g = new Grid();
            g.VerticalAlignment = VerticalAlignment.Center;
            if (label != null)
            {
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                // Vertical mini indicator bar
                Border bar = new Border();
                bar.Width = 3;
                bar.Height = 10;
                bar.CornerRadius = new CornerRadius(1.5);
                bar.Background = Theme.FreezeBrush(accent);
                bar.HorizontalAlignment = HorizontalAlignment.Left;
                bar.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(bar, 0);
                g.Children.Add(bar);

                TextBlock lbl = new TextBlock();
                lbl.Text = label;
                lbl.FontFamily = Theme.UiFont;
                lbl.FontSize = 10.0;
                lbl.FontWeight = FontWeights.SemiBold;
                lbl.Foreground = Theme.FreezeBrush(pal.LabelText);
                lbl.VerticalAlignment = VerticalAlignment.Center;
                lbl.HorizontalAlignment = HorizontalAlignment.Left;
                Grid.SetColumn(lbl, 1);
                g.Children.Add(lbl);

                TextBlock valL = new TextBlock();
                valL.Text = tempText;
                valL.FontFamily = Theme.NumFont;
                valL.FontSize = 12.0;
                valL.FontWeight = FontWeights.SemiBold;
                valL.Foreground = Theme.FreezeBrush(valColor);
                valL.VerticalAlignment = VerticalAlignment.Center;
                valL.HorizontalAlignment = HorizontalAlignment.Right;
                valL.Margin = new Thickness(0, -0.5, 0, 0);
                Grid.SetColumn(valL, 2);
                g.Children.Add(valL);
                return g;
            }

            // When labels are hidden in Stacked mode, show crisp CPU/GPU icons so it stays distinct from Compact mode!
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            FrameworkElement icon = isCpu
                ? Theme.CreateCpuIcon(13.0, accent)
                : Theme.CreateGpuIcon(11.8, accent);
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            icon.Margin = new Thickness(0, 0, 3, 0);
            Grid.SetColumn(icon, 0);
            g.Children.Add(icon);

            TextBlock val = new TextBlock();
            val.Text = tempText;
            val.FontFamily = Theme.NumFont;
            val.FontSize = 12.0;
            val.FontWeight = FontWeights.SemiBold;
            val.Foreground = Theme.FreezeBrush(valColor);
            val.VerticalAlignment = VerticalAlignment.Center;
            val.HorizontalAlignment = HorizontalAlignment.Right;
            val.Margin = new Thickness(0, -0.5, 0, 0);
            Grid.SetColumn(val, 1);
            g.Children.Add(val);

            return g;
        }

        private static UIElement BuildCompactRow(string tempText, Color accent, Color valColor)
        {
            Grid g = new Grid();
            g.VerticalAlignment = VerticalAlignment.Center;
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(7) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border bar = new Border();
            bar.Width = 3;
            bar.Height = 10;
            bar.CornerRadius = new CornerRadius(1.5);
            bar.Background = Theme.FreezeBrush(accent);
            bar.HorizontalAlignment = HorizontalAlignment.Left;
            bar.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(bar, 0);
            g.Children.Add(bar);

            TextBlock val = new TextBlock();
            val.Text = tempText;
            val.FontFamily = Theme.NumFont;
            val.FontSize = 12.0;
            val.FontWeight = FontWeights.SemiBold;
            val.Foreground = Theme.FreezeBrush(valColor);
            val.VerticalAlignment = VerticalAlignment.Center;
            val.HorizontalAlignment = HorizontalAlignment.Right;
            val.Margin = new Thickness(0, -0.5, 0, 0);
            Grid.SetColumn(val, 1);
            g.Children.Add(val);

            return g;
        }

        private static UIElement BuildHorizontalItem(bool isCpu, string label, string tempText, Color accent, Color valColor, Palette pal)
        {
            StackPanel sp = new StackPanel();
            sp.Orientation = Orientation.Horizontal;
            sp.VerticalAlignment = VerticalAlignment.Center;
            sp.HorizontalAlignment = HorizontalAlignment.Center;

            FrameworkElement icon = isCpu
                ? Theme.CreateCpuIcon(15.5, accent)
                : Theme.CreateGpuIcon(15.5, accent);
            icon.Margin = new Thickness(0, 0, label != null ? 5 : 4, 0);
            icon.VerticalAlignment = VerticalAlignment.Center;
            sp.Children.Add(icon);

            if (label != null)
            {
                TextBlock lbl = new TextBlock();
                lbl.Text = label;
                lbl.FontFamily = Theme.UiFont;
                lbl.FontSize = 10.5;
                lbl.FontWeight = FontWeights.SemiBold;
                lbl.Foreground = Theme.FreezeBrush(pal.LabelText);
                lbl.VerticalAlignment = VerticalAlignment.Center;
                lbl.Margin = new Thickness(0, 0.5, 4, 0);
                sp.Children.Add(lbl);
            }

            TextBlock val = new TextBlock();
            val.Text = tempText;
            val.FontFamily = Theme.NumFont;
            val.FontSize = 12.5;
            val.FontWeight = FontWeights.SemiBold;
            val.Foreground = Theme.FreezeBrush(valColor);
            val.VerticalAlignment = VerticalAlignment.Center;
            val.MinWidth = 25;
            val.Margin = new Thickness(0, -0.5, 0, 0);
            val.TextAlignment = TextAlignment.Right;
            sp.Children.Add(val);

            return sp;
        }

        private ContextMenu BuildContextMenu()
        {
            ContextMenu menu = new ContextMenu();
            menu.FontFamily = Theme.UiFont;
            menu.FontSize = 12.5;
            ApplyFluentMenuTheme(menu, _palette);

            MenuItem openItem = MakeMenuItem(Loc.T("Открыть панель", "Open panel"), false, false, _palette);
            openItem.FontWeight = FontWeights.SemiBold;
            openItem.Click += delegate { if (OpenPopupRequested != null) OpenPopupRequested(); };
            menu.Items.Add(openItem);

            menu.Items.Add(MakeSeparator(_palette));

            MenuItem viewMenu = MakeMenuItem(Loc.T("Вид виджета", "Layout"), false, false, _palette);
            WidgetLayoutMode curMode = _config.GetLayoutMode();

            MenuItem mStacked = MakeMenuItem(Loc.T("Две строки", "Two rows"), true, curMode == WidgetLayoutMode.Stacked, _palette);
            mStacked.Click += delegate { if (LayoutChanged != null) LayoutChanged(WidgetLayoutMode.Stacked); };
            viewMenu.Items.Add(mStacked);

            MenuItem mHoriz = MakeMenuItem(Loc.T("В одну строку", "Single row"), true, curMode == WidgetLayoutMode.Horizontal, _palette);
            mHoriz.Click += delegate { if (LayoutChanged != null) LayoutChanged(WidgetLayoutMode.Horizontal); };
            viewMenu.Items.Add(mHoriz);

            MenuItem mCompact = MakeMenuItem(Loc.T("Компактный", "Compact"), true, curMode == WidgetLayoutMode.Compact, _palette);
            mCompact.Click += delegate { if (LayoutChanged != null) LayoutChanged(WidgetLayoutMode.Compact); };
            viewMenu.Items.Add(mCompact);

            viewMenu.Items.Add(MakeSeparator(_palette));

            MenuItem mLabels = MakeMenuItem(Loc.T("Показывать подписи (CPU/GPU)", "Show labels (CPU/GPU)"), true, _config.ShowLabels, _palette);
            mLabels.Click += delegate { if (ToggleLabelsRequested != null) ToggleLabelsRequested(); };
            viewMenu.Items.Add(mLabels);

            MenuItem mBg = MakeMenuItem(Loc.T("Подложка (капсула)", "Pill background"), true, _config.UseSubtleBackground, _palette);
            mBg.Click += delegate { if (ToggleBackgroundRequested != null) ToggleBackgroundRequested(); };
            viewMenu.Items.Add(mBg);

            menu.Items.Add(viewMenu);

            MenuItem ivMenu = MakeMenuItem(Loc.T("Интервал обновления", "Refresh interval"), false, false, _palette);
            AddIntervalItem(ivMenu, Loc.T("1 секунда", "1 second"), 1000);
            AddIntervalItem(ivMenu, Loc.T("2 секунды", "2 seconds"), 2000);
            AddIntervalItem(ivMenu, Loc.T("5 секунд", "5 seconds"), 5000);
            menu.Items.Add(ivMenu);

            MenuItem posMenu = MakeMenuItem(Loc.T("Сдвиг от трея (", "Tray offset (") + _config.GapPx + " px)", false, false, _palette);
            MenuItem pLeft = MakeMenuItem(Loc.T("Сдвинуть левее (+6 px)", "Move left (+6 px)"), false, false, _palette);
            pLeft.Click += delegate { if (GapChanged != null) GapChanged(_config.GapPx + 6); };
            posMenu.Items.Add(pLeft);
            MenuItem pRight = MakeMenuItem(Loc.T("Сдвинуть правее (-6 px)", "Move right (-6 px)"), false, false, _palette);
            pRight.Click += delegate { if (GapChanged != null) GapChanged(_config.GapPx - 6); };
            posMenu.Items.Add(pRight);
            MenuItem pReset = MakeMenuItem(Loc.T("По умолчанию (4 px)", "Default (4 px)"), false, false, _palette);
            pReset.Click += delegate { if (GapChanged != null) GapChanged(4); };
            posMenu.Items.Add(pReset);
            menu.Items.Add(posMenu);

            MenuItem langMenu = MakeMenuItem(Loc.T("Язык", "Language"), false, false, _palette);
            string curLang = (_config.Language ?? "auto").ToLowerInvariant();
            MenuItem lAuto = MakeMenuItem(Loc.T("Авто (как в Windows)", "Auto (Windows)"), true, curLang != "ru" && curLang != "en", _palette);
            lAuto.Click += delegate { if (LanguageChanged != null) LanguageChanged("auto"); };
            langMenu.Items.Add(lAuto);
            MenuItem lRu = MakeMenuItem("Русский", true, curLang == "ru", _palette);
            lRu.Click += delegate { if (LanguageChanged != null) LanguageChanged("ru"); };
            langMenu.Items.Add(lRu);
            MenuItem lEn = MakeMenuItem("English", true, curLang == "en", _palette);
            lEn.Click += delegate { if (LanguageChanged != null) LanguageChanged("en"); };
            langMenu.Items.Add(lEn);
            menu.Items.Add(langMenu);

            MenuItem fsItem = MakeMenuItem(Loc.T("Скрывать в полноэкранном режиме", "Hide in fullscreen"), true, _config.HideInFullscreen, _palette);
            fsItem.Click += delegate { if (ToggleFullscreenHideRequested != null) ToggleFullscreenHideRequested(); };
            menu.Items.Add(fsItem);

            menu.Items.Add(MakeSeparator(_palette));

            MenuItem resetItem = MakeMenuItem(Loc.T("Сбросить Мин/Макс", "Reset Min/Max"), false, false, _palette);
            resetItem.Click += delegate { if (ResetMinMaxRequested != null) ResetMinMaxRequested(); };
            menu.Items.Add(resetItem);

            MenuItem autoItem = MakeMenuItem(Loc.T("Автозапуск при входе", "Launch at startup"), true, GetAutostartCached(), _palette);
            autoItem.Click += delegate { if (ToggleAutostartRequested != null) ToggleAutostartRequested(); };
            menu.Items.Add(autoItem);

            if (!_snapshot.IsElevated)
            {
                MenuItem elevItem = MakeMenuItem(Loc.T("Перезапустить с правами администратора", "Restart as Administrator"), false, false, _palette);
                elevItem.Click += delegate { if (ElevateRequested != null) ElevateRequested(); };
                menu.Items.Add(elevItem);
            }

            menu.Items.Add(MakeSeparator(_palette));

            MenuItem exitItem = MakeMenuItem(Loc.T("Выход", "Exit"), false, false, _palette);
            exitItem.Click += delegate { if (ExitRequested != null) ExitRequested(); };
            menu.Items.Add(exitItem);

            return menu;
        }

        private void AddIntervalItem(MenuItem parent, string title, int ms)
        {
            MenuItem item = MakeMenuItem(title, true, _config.IntervalMs == ms, _palette);
            item.Click += delegate { if (IntervalChanged != null) IntervalChanged(ms); };
            parent.Items.Add(item);
        }

        private static Separator MakeSeparator(Palette pal)
        {
            Separator sep = new Separator();
            sep.Margin = new Thickness(6, 4, 6, 4);
            sep.Height = 1;
            sep.Background = Theme.FreezeBrush(pal.Divider);
            ControlTemplate tpl = new ControlTemplate(typeof(Separator));
            FrameworkElementFactory rect = new FrameworkElementFactory(typeof(Border));
            rect.SetValue(Border.HeightProperty, 1.0);
            rect.SetValue(Border.BackgroundProperty, Theme.FreezeBrush(pal.Divider));
            rect.SetValue(Border.SnapsToDevicePixelsProperty, true);
            tpl.VisualTree = rect;
            sep.Template = tpl;
            return sep;
        }

        private static void ApplyFluentMenuTheme(ContextMenu menu, Palette pal)
        {
            Color bg = pal.IsLight ? Color.FromRgb(0xF6, 0xF7, 0xFA) : Color.FromRgb(0x22, 0x25, 0x2C);
            Color bd = pal.IsLight ? Color.FromArgb(0x2E, 0x00, 0x00, 0x00) : Color.FromArgb(0x2A, 0xFF, 0xFF, 0xFF);
            ControlTemplate tpl = new ControlTemplate(typeof(ContextMenu));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            border.SetValue(Border.BackgroundProperty, Theme.FreezeBrush(bg));
            border.SetValue(Border.BorderBrushProperty, Theme.FreezeBrush(bd));
            border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            border.SetValue(Border.PaddingProperty, new Thickness(4));
            border.SetValue(Border.MarginProperty, new Thickness(6));
            System.Windows.Media.Effects.DropShadowEffect sh = new System.Windows.Media.Effects.DropShadowEffect();
            sh.BlurRadius = 14;
            sh.ShadowDepth = 3;
            sh.Opacity = pal.IsLight ? 0.18 : 0.45;
            sh.Color = Colors.Black;
            border.SetValue(Border.EffectProperty, sh);

            FrameworkElementFactory stack = new FrameworkElementFactory(typeof(StackPanel));
            stack.SetValue(StackPanel.IsItemsHostProperty, true);
            stack.SetValue(KeyboardNavigation.DirectionalNavigationProperty, KeyboardNavigationMode.Cycle);
            border.AppendChild(stack);

            tpl.VisualTree = border;
            menu.Background = Brushes.Transparent;
            menu.BorderThickness = new Thickness(0);
            menu.HasDropShadow = false;
            menu.Template = tpl;
        }

        private static MenuItem MakeMenuItem(string header, bool isCheckable, bool isChecked, Palette pal)
        {
            MenuItem mi = new MenuItem();
            mi.Header = header;
            mi.IsCheckable = isCheckable;
            mi.IsChecked = isChecked;
            mi.Foreground = Theme.FreezeBrush(pal.ValueText);
            mi.FontFamily = Theme.UiFont;
            mi.FontSize = 12.2;
            mi.Padding = new Thickness(10, 5, 14, 5);

            Color hoverBg = pal.IsLight ? Color.FromArgb(0x16, 0x00, 0x00, 0x00) : Color.FromArgb(0x1E, 0xFF, 0xFF, 0xFF);
            Color subBg = pal.IsLight ? Color.FromRgb(0xF6, 0xF7, 0xFA) : Color.FromRgb(0x22, 0x25, 0x2C);
            Color subBd = pal.IsLight ? Color.FromArgb(0x2E, 0x00, 0x00, 0x00) : Color.FromArgb(0x2A, 0xFF, 0xFF, 0xFF);

            ControlTemplate tpl = new ControlTemplate(typeof(MenuItem));
            FrameworkElementFactory root = new FrameworkElementFactory(typeof(Border));
            root.Name = "bd";
            root.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            root.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            root.SetValue(Border.PaddingProperty, new Thickness(6, 5, 8, 5));

            FrameworkElementFactory grid = new FrameworkElementFactory(typeof(Grid));
            FrameworkElementFactory c0 = new FrameworkElementFactory(typeof(ColumnDefinition));
            c0.SetValue(ColumnDefinition.WidthProperty, new GridLength(20));
            FrameworkElementFactory c1 = new FrameworkElementFactory(typeof(ColumnDefinition));
            c1.SetValue(ColumnDefinition.WidthProperty, new GridLength(1, GridUnitType.Star));
            FrameworkElementFactory c2 = new FrameworkElementFactory(typeof(ColumnDefinition));
            c2.SetValue(ColumnDefinition.WidthProperty, new GridLength(14));
            grid.AppendChild(c0);
            grid.AppendChild(c1);
            grid.AppendChild(c2);

            FrameworkElementFactory check = new FrameworkElementFactory(typeof(TextBlock));
            check.Name = "chk";
            check.SetValue(TextBlock.TextProperty, "✓");
            check.SetValue(TextBlock.FontSizeProperty, 11.5);
            check.SetValue(TextBlock.FontWeightProperty, FontWeights.Bold);
            check.SetValue(TextBlock.ForegroundProperty, Theme.FreezeBrush(Color.FromRgb(0x38, 0xBD, 0xF8)));
            check.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);
            check.SetValue(TextBlock.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            check.SetValue(TextBlock.VisibilityProperty, Visibility.Collapsed);
            check.SetValue(Grid.ColumnProperty, 0);
            grid.AppendChild(check);

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.ContentSourceProperty, "Header");
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            cp.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
            cp.SetValue(Grid.ColumnProperty, 1);
            grid.AppendChild(cp);

            FrameworkElementFactory arrow = new FrameworkElementFactory(typeof(TextBlock));
            arrow.Name = "arr";
            arrow.SetValue(TextBlock.TextProperty, "›");
            arrow.SetValue(TextBlock.FontSizeProperty, 13.0);
            arrow.SetValue(TextBlock.ForegroundProperty, Theme.FreezeBrush(pal.MutedText));
            arrow.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);
            arrow.SetValue(TextBlock.HorizontalAlignmentProperty, HorizontalAlignment.Right);
            arrow.SetValue(TextBlock.MarginProperty, new Thickness(6, -1, 0, 0));
            arrow.SetValue(TextBlock.VisibilityProperty, Visibility.Collapsed);
            arrow.SetValue(Grid.ColumnProperty, 2);
            grid.AppendChild(arrow);

            // Submenu popup
            FrameworkElementFactory pop = new FrameworkElementFactory(typeof(System.Windows.Controls.Primitives.Popup));
            pop.Name = "PART_Popup";
            pop.SetValue(System.Windows.Controls.Primitives.Popup.AllowsTransparencyProperty, true);
            pop.SetValue(System.Windows.Controls.Primitives.Popup.PlacementProperty, System.Windows.Controls.Primitives.PlacementMode.Right);
            pop.SetValue(System.Windows.Controls.Primitives.Popup.HorizontalOffsetProperty, -4.0);
            pop.SetValue(System.Windows.Controls.Primitives.Popup.VerticalOffsetProperty, -4.0);
            pop.SetValue(System.Windows.Controls.Primitives.Popup.FocusableProperty, false);
            pop.SetBinding(System.Windows.Controls.Primitives.Popup.IsOpenProperty,
                new System.Windows.Data.Binding("IsSubmenuOpen") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });

            FrameworkElementFactory subBorder = new FrameworkElementFactory(typeof(Border));
            subBorder.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            subBorder.SetValue(Border.BackgroundProperty, Theme.FreezeBrush(subBg));
            subBorder.SetValue(Border.BorderBrushProperty, Theme.FreezeBrush(subBd));
            subBorder.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            subBorder.SetValue(Border.PaddingProperty, new Thickness(4));
            subBorder.SetValue(Border.MarginProperty, new Thickness(6));
            System.Windows.Media.Effects.DropShadowEffect subSh = new System.Windows.Media.Effects.DropShadowEffect();
            subSh.BlurRadius = 14;
            subSh.ShadowDepth = 3;
            subSh.Opacity = pal.IsLight ? 0.18 : 0.45;
            subSh.Color = Colors.Black;
            subBorder.SetValue(Border.EffectProperty, subSh);

            FrameworkElementFactory subItems = new FrameworkElementFactory(typeof(StackPanel));
            subItems.SetValue(StackPanel.IsItemsHostProperty, true);
            subItems.SetValue(KeyboardNavigation.DirectionalNavigationProperty, KeyboardNavigationMode.Cycle);
            subBorder.AppendChild(subItems);
            pop.AppendChild(subBorder);
            grid.AppendChild(pop);

            root.AppendChild(grid);
            tpl.VisualTree = root;

            Trigger tChecked = new Trigger { Property = MenuItem.IsCheckedProperty, Value = true };
            tChecked.Setters.Add(new Setter(TextBlock.VisibilityProperty, Visibility.Visible, "chk"));
            tpl.Triggers.Add(tChecked);

            Trigger tRoleSub = new Trigger { Property = MenuItem.RoleProperty, Value = MenuItemRole.SubmenuHeader };
            tRoleSub.Setters.Add(new Setter(TextBlock.VisibilityProperty, Visibility.Visible, "arr"));
            tpl.Triggers.Add(tRoleSub);

            Trigger tHighlight = new Trigger { Property = MenuItem.IsHighlightedProperty, Value = true };
            tHighlight.Setters.Add(new Setter(Border.BackgroundProperty, Theme.FreezeBrush(hoverBg), "bd"));
            tpl.Triggers.Add(tHighlight);

            mi.Template = tpl;
            return mi;
        }
    }
}
