using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace TempTray
{
    public sealed class PopupWindow : Window
    {
        private readonly AppConfig _config;
        private Palette _palette;
        private SensorSnapshot _snapshot;
        private bool _isLight;

        private Border _rootBorder;
        private TextBlock _statusBadgeText;
        private Ellipse _statusDot;

        // CPU elements
        private TextBlock _cpuNameText;
        private TextBlock _cpuTempText;
        private TextBlock _cpuMinMaxText;
        private TextBlock _cpuLoadText;
        private TextBlock _cpuPowerText;
        private TextBlock _cpuClockText;
        private ProgressBar _cpuLoadBar;
        private SparklineGraph _cpuChart;
        private SparklineGraph _cpuLoadChart;
        private TextBlock _cpuTempRangeText;
        private Border _cpuAdminBanner;
        private TextBlock _cpuBannerText;
        private Button _cpuBannerBtn;
        private bool _bannerIsPawnIo;
        private Button _updateBtn;
        private string _availableUpdateTag;
        private string _availableUpdateUrl;
        private UniformGrid _cpuCoresGrid;
        private TextBlock _cpuCoresHeader;

        // GPU elements
        private TextBlock _gpuNameText;
        private TextBlock _gpuTempText;
        private TextBlock _gpuMinMaxText;
        private TextBlock _gpuLoadText;
        private TextBlock _gpuVramText;
        private TextBlock _gpuPowerText;
        private TextBlock _gpuFanText;
        private TextBlock _gpuClockText;
        private ProgressBar _gpuLoadBar;
        private SparklineGraph _gpuChart;
        private SparklineGraph _gpuLoadChart;
        private TextBlock _gpuTempRangeText;

        // Footer quick toggles
        private Button _btnStacked;
        private Button _btnHoriz;
        private Button _btnCompact;
        private Button _btnIv1;
        private Button _btnIv2;
        private Button _btnIv5;
        private Button _btnStyle;
        private Button _btnAutostart;
        private Button _btnExit;
        private Ellipse _autostartDot;
        private TextBlock _autostartLabel;
        private Border _statusPill;

        public DateTime LastClosedUtc { get; private set; }
        private Rect _lastAnchorWidgetDip;
        private Rect _lastWorkAreaDip;
        private bool _hasAnchor;
        private bool _autostartEnabled;
        private System.Windows.Threading.DispatcherTimer _dismissTimer;
        private IntPtr _openedFg;
        private DateTime _openedUtc = DateTime.MinValue;
        private bool _suppressSizeReposition;
        private TextBlock[] _coreNameLabels = new TextBlock[0];
        private TextBlock[] _coreValLabels = new TextBlock[0];
        private bool _coreGridIsAmd;

        private bool _wasLeftDown;
        private bool _wasRightDown;
        private bool _wasMidDown;
        private uint _myPid;

        public event Action<WidgetLayoutMode> LayoutChanged;
        public event Action<int> IntervalChanged;
        public event Action ResetMinMaxRequested;
        public event Action StyleDialogRequested;
        public event Action ToggleAutostartRequested;
        public event Action ElevateRequested;
        public event Action InstallPawnIoRequested;
        public event Action ExitRequested;

        public PopupWindow(AppConfig config)
        {
            _config = config;
            _isLight = TaskbarInterop.IsSystemLightTheme();
            _palette = Palette.Create(_isLight);
            _snapshot = new SensorSnapshot();
            LastClosedUtc = DateTime.MinValue;

            Title = "TempTray — Монитор температур";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.Height;
            Width = 368;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);

            _myPid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            _dismissTimer = new System.Windows.Threading.DispatcherTimer(
                System.Windows.Threading.DispatcherPriority.Input, Dispatcher);
            _dismissTimer.Interval = TimeSpan.FromMilliseconds(35);
            _dismissTimer.Tick += OnDismissTick;

            BuildUi();

            Activated += delegate
            {
                IntPtr h = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                if (h != IntPtr.Zero) _openedFg = h;
            };

            Deactivated += delegate
            {
                // Short grace period prevents Windows async foreground races from instantly closing the popup
                if (IsVisible && (DateTime.UtcNow - _openedUtc).TotalMilliseconds >= 180)
                {
                    ClosePopup();
                }
            };

            KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    ClosePopup();
                }
            };

            IsVisibleChanged += delegate
            {
                if (!IsVisible) _dismissTimer.Stop();
            };

            Closed += delegate
            {
                _dismissTimer.Stop();
            };

            SizeChanged += delegate
            {
                if (!_suppressSizeReposition && IsVisible && _hasAnchor)
                {
                    RepositionToAnchor();
                }
            };
        }

        public void ClosePopup()
        {
            _dismissTimer.Stop();
            if (IsVisible)
            {
                Hide();
                LastClosedUtc = DateTime.UtcNow;
            }
        }

        private void OnDismissTick(object sender, EventArgs e)
        {
            if (!IsVisible)
            {
                _dismissTimer.Stop();
                return;
            }

            if ((TaskbarInterop.GetAsyncKeyState(TaskbarInterop.VK_ESCAPE) & 0x8000) != 0)
            {
                ClosePopup();
                return;
            }

            IntPtr curFg = TaskbarInterop.GetForegroundWindow();
            if (_openedFg != IntPtr.Zero &&
                curFg != IntPtr.Zero &&
                curFg != _openedFg &&
                !IsWindowOwnedByMe(curFg) &&
                (DateTime.UtcNow - _openedUtc).TotalMilliseconds >= 260)
            {
                ClosePopup();
                return;
            }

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
                    IntPtr hit = TaskbarInterop.WindowFromPoint(pt);
                    if (!IsWindowOwnedByMe(hit))
                    {
                        ClosePopup();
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

        public void UpdateAnchorIfVisible(Rect widgetDipRect, Rect workAreaDip)
        {
            if (!IsVisible) return;
            _lastAnchorWidgetDip = widgetDipRect;
            _lastWorkAreaDip = workAreaDip;
            _hasAnchor = true;
            RepositionToAnchor();
        }

        public void SetAutostartState(bool enabled)
        {
            _autostartEnabled = enabled;
            UpdateToggleHighlights();
        }

        public void SetAvailableUpdate(string latestTag, string releaseUrl)
        {
            _availableUpdateTag = latestTag;
            _availableUpdateUrl = string.IsNullOrEmpty(releaseUrl) ? UpdateChecker.LatestReleasePageUrl : releaseUrl;
            ApplyUpdateBannerState();
        }

        private void ApplyUpdateBannerState()
        {
            if (_updateBtn == null) return;
            if (!string.IsNullOrEmpty(_availableUpdateTag))
            {
                _updateBtn.Content = "↑ Update";
                _updateBtn.ToolTip = Loc.T(
                    "Доступна новая версия " + _availableUpdateTag + " — нажмите, чтобы скачать",
                    "Update available: " + _availableUpdateTag + " — click to download");
                _updateBtn.Visibility = Visibility.Visible;
            }
            else
            {
                _updateBtn.Visibility = Visibility.Collapsed;
            }
        }

        public void RefreshLanguage()
        {
            Title = Loc.T("TempTray — Монитор температур", "TempTray — Temperature Monitor");
            BuildUi();
            UpdateSnapshot(_snapshot);
        }

        public void SetTheme(bool isLight)
        {
            if (_isLight == isLight) return;
            _isLight = isLight;
            _palette = Palette.Create(isLight);
            BuildUi();
            UpdateSnapshot(_snapshot);
        }

        public void ShowAboveAnchor(Rect widgetDipRect, Rect workAreaDip)
        {
            _lastAnchorWidgetDip = widgetDipRect;
            _lastWorkAreaDip = workAreaDip;
            _hasAnchor = true;

            // Instant crisp show WITHOUT software Opacity-fade on DropShadowEffect (eliminates stutter & jumping!).
            _suppressSizeReposition = true;
            try
            {
                UpdateLayout();
                RepositionToAnchor();
                Opacity = 1;
                Show();
                RepositionToAnchor();
            }
            finally
            {
                _suppressSizeReposition = false;
            }

            IntPtr myHwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            if (myHwnd != IntPtr.Zero)
                TaskbarInterop.SetForegroundWindow(myHwnd);
            Activate();

            _openedUtc = DateTime.UtcNow;
            _wasLeftDown = true;
            _wasRightDown = (TaskbarInterop.GetAsyncKeyState(TaskbarInterop.VK_RBUTTON) & 0x8000) != 0;
            _wasMidDown = (TaskbarInterop.GetAsyncKeyState(TaskbarInterop.VK_MBUTTON) & 0x8000) != 0;
            _openedFg = TaskbarInterop.GetForegroundWindow();
            _dismissTimer.Start();
        }

        private void RepositionToAnchor()
        {
            if (!_hasAnchor) return;

            UIElement contentEl = Content as UIElement;
            double measuredH = 0;
            if (IsLoaded && ActualHeight > 100)
            {
                measuredH = ActualHeight;
            }
            else if (contentEl != null)
            {
                contentEl.Measure(new Size(Width, double.PositiveInfinity));
                measuredH = contentEl.DesiredSize.Height;
            }
            if (measuredH < 100) measuredH = 520;

            // 12px outer Grid margin holds the drop shadow; align the VISIBLE card edge cleanly.
            const double shadowMargin = 12.0;

            double targetLeft = _lastAnchorWidgetDip.Right - Width + shadowMargin;
            if (targetLeft + Width - shadowMargin > _lastWorkAreaDip.Right - 8)
                targetLeft = _lastWorkAreaDip.Right - Width + shadowMargin - 8;
            if (targetLeft + shadowMargin < _lastWorkAreaDip.Left + 8)
                targetLeft = _lastWorkAreaDip.Left + 8 - shadowMargin;

            double anchorBottom = Math.Min(_lastAnchorWidgetDip.Top, _lastWorkAreaDip.Bottom) - 8;
            double visibleH = measuredH - shadowMargin * 2;
            double targetTop = anchorBottom - visibleH - shadowMargin;

            if (targetTop + shadowMargin < _lastWorkAreaDip.Top + 8)
                targetTop = _lastWorkAreaDip.Top + 8 - shadowMargin;

            Left = Math.Round(targetLeft);
            Top = Math.Round(targetTop);
        }

        public UIElement BuildPreviewElement(SensorSnapshot snap, AppConfig cfg, bool isLight)
        {
            return BuildPreviewElement(snap, cfg, isLight, null);
        }

        public UIElement BuildPreviewElement(SensorSnapshot snap, AppConfig cfg, bool isLight, string previewUpdateTag)
        {
            PopupWindow tmp = new PopupWindow(cfg);
            tmp._isLight = isLight;
            tmp._palette = Palette.Create(isLight);
            tmp._autostartEnabled = true;
            tmp._availableUpdateTag = previewUpdateTag;
            tmp.BuildUi();
            tmp.UpdateSnapshot(snap);
            UIElement root = (UIElement)tmp.Content;
            tmp.Content = null;
            return root;
        }

        private void BuildUi()
        {
            // Outer margin for soft drop shadow
            Grid outer = new Grid();
            outer.Margin = new Thickness(12);

            _rootBorder = new Border();
            _rootBorder.Width = 344;
            _rootBorder.CornerRadius = new CornerRadius(12);
            _rootBorder.Background = Theme.FreezeBrush(_palette.PopupBg);
            _rootBorder.BorderBrush = Theme.FreezeBrush(_palette.PopupBorder);
            _rootBorder.BorderThickness = new Thickness(1);
            _rootBorder.Padding = new Thickness(14, 12, 14, 12);

            DropShadowEffect shadow = new DropShadowEffect();
            shadow.BlurRadius = 18;
            shadow.ShadowDepth = 4;
            shadow.Opacity = _isLight ? 0.22 : 0.55;
            shadow.Color = Colors.Black;
            _rootBorder.Effect = shadow;

            StackPanel main = new StackPanel();

            // Header
            Grid header = new Grid();
            header.Margin = new Thickness(0, 0, 0, 10);
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock title = new TextBlock();
            title.Text = Loc.T("Температура ПК", "PC Temperatures");
            title.FontFamily = Theme.DisplayFont;
            title.FontSize = 14.5;
            title.FontWeight = FontWeights.SemiBold;
            title.Foreground = Theme.FreezeBrush(_palette.ValueText);
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            title.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(title, 0);
            header.Children.Add(title);

            // Compact header update pill (visible only when a newer GitHub release is available)
            _updateBtn = new Button();
            _updateBtn.Content = "↑ Update";
            _updateBtn.FontFamily = Theme.UiFont;
            _updateBtn.FontSize = 10.0;
            _updateBtn.FontWeight = FontWeights.SemiBold;
            _updateBtn.Foreground = Theme.FreezeBrush(_isLight ? Color.FromRgb(0x03, 0x69, 0xA1) : Color.FromRgb(0xE0, 0xF2, 0xFE));
            _updateBtn.Background = Theme.FreezeBrush(_isLight ? Color.FromArgb(0x22, 0x02, 0x84, 0xC7) : Color.FromArgb(0x28, 0x38, 0xBD, 0xF8));
            _updateBtn.BorderBrush = Theme.FreezeBrush(_isLight ? Color.FromArgb(0x55, 0x02, 0x84, 0xC7) : Color.FromArgb(0x58, 0x38, 0xBD, 0xF8));
            _updateBtn.BorderThickness = new Thickness(1);
            _updateBtn.Padding = new Thickness(6, 2, 6, 2);
            _updateBtn.Margin = new Thickness(4, 0, 4, 0);
            _updateBtn.VerticalAlignment = VerticalAlignment.Center;
            _updateBtn.Cursor = Cursors.Hand;
            _updateBtn.Visibility = Visibility.Collapsed;
            ControlTemplate uTpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory uBd = new FrameworkElementFactory(typeof(Border));
            uBd.Name = "ubd";
            uBd.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
            uBd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            uBd.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            uBd.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            uBd.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            FrameworkElementFactory uCp = new FrameworkElementFactory(typeof(ContentPresenter));
            uCp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            uCp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            uBd.AppendChild(uCp);
            uTpl.VisualTree = uBd;
            Trigger uHov = new Trigger { Property = Button.IsMouseOverProperty, Value = true };
            uHov.Setters.Add(new Setter(Border.BackgroundProperty, Theme.FreezeBrush(_isLight ? Color.FromArgb(0x36, 0x02, 0x84, 0xC7) : Color.FromArgb(0x42, 0x38, 0xBD, 0xF8)), "ubd"));
            uTpl.Triggers.Add(uHov);
            _updateBtn.Template = uTpl;
            _updateBtn.Click += delegate
            {
                ClosePopup();
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(UpdateChecker.LatestReleasePageUrl) { UseShellExecute = true }); } catch { }
            };
            Grid.SetColumn(_updateBtn, 1);
            header.Children.Add(_updateBtn);

            Button resetBtn = MakeSmallButton("↻");
            resetBtn.ToolTip = Loc.T("Сброс мин/макс", "Reset min/max");
            resetBtn.Padding = new Thickness(6, 2, 6, 2);
            resetBtn.Margin = new Thickness(0, 0, 4, 0);
            resetBtn.FontSize = 11.0;
            resetBtn.VerticalAlignment = VerticalAlignment.Center;
            resetBtn.Click += delegate { if (ResetMinMaxRequested != null) ResetMinMaxRequested(); };
            Grid.SetColumn(resetBtn, 2);
            header.Children.Add(resetBtn);

            Button supportBtn = MakeSmallButton("♥");
            supportBtn.ToolTip = Loc.T("Поддержать проект", "Support project");
            supportBtn.Foreground = Theme.FreezeBrush(Color.FromRgb(0xF4, 0x72, 0xB6));
            supportBtn.Padding = new Thickness(6, 2, 6, 2);
            supportBtn.Margin = new Thickness(0, 0, 4, 0);
            supportBtn.FontSize = 11.5;
            supportBtn.VerticalAlignment = VerticalAlignment.Center;
            supportBtn.Click += delegate
            {
                ClosePopup();
                ShowSupportDialog(_isLight);
            };
            Grid.SetColumn(supportBtn, 3);
            header.Children.Add(supportBtn);

            _statusPill = new Border();
            _statusPill.CornerRadius = new CornerRadius(9);
            _statusPill.Background = Theme.FreezeBrush(_palette.ButtonBg);
            _statusPill.Padding = new Thickness(7, 3, 7, 3);
            _statusPill.VerticalAlignment = VerticalAlignment.Center;
            StackPanel statusSp = new StackPanel { Orientation = Orientation.Horizontal };
            _statusDot = new Ellipse { Width = 6, Height = 6, Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center };
            _statusBadgeText = new TextBlock
            {
                FontFamily = Theme.UiFont,
                FontSize = 10.5,
                Foreground = Theme.FreezeBrush(_palette.MutedText),
                VerticalAlignment = VerticalAlignment.Center
            };
            statusSp.Children.Add(_statusDot);
            statusSp.Children.Add(_statusBadgeText);
            _statusPill.Child = statusSp;
            Grid.SetColumn(_statusPill, 4);
            header.Children.Add(_statusPill);
            main.Children.Add(header);
            ApplyUpdateBannerState();

            // CPU Card
            Border cpuCard = BuildCpuCard();
            cpuCard.Margin = new Thickness(0, 0, 0, 9);
            main.Children.Add(cpuCard);

            // GPU Card
            Border gpuCard = BuildGpuCard();
            gpuCard.Margin = new Thickness(0, 0, 0, 10);
            main.Children.Add(gpuCard);

            // Footer toolbar
            main.Children.Add(BuildFooter());

            _rootBorder.Child = main;
            outer.Children.Add(_rootBorder);
            Content = outer;
        }

        private Border BuildCardContainer()
        {
            Border b = new Border();
            b.CornerRadius = new CornerRadius(9);
            b.Background = Theme.FreezeBrush(_palette.CardBg);
            b.BorderBrush = Theme.FreezeBrush(_palette.CardBorder);
            b.BorderThickness = new Thickness(1);
            b.Padding = new Thickness(12, 10, 12, 10);
            return b;
        }

        private Border BuildCpuCard()
        {
            Border card = BuildCardContainer();
            StackPanel sp = new StackPanel();

            // Top row: icon + name + big temp
            Grid top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            FrameworkElement icon = Theme.CreateCpuIcon(22, Color.FromRgb(0x38, 0xBD, 0xF8));
            icon.Margin = new Thickness(0, 0, 10, 0);
            icon.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(icon, 0);
            top.Children.Add(icon);

            StackPanel nameStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            TextBlock cpuTag = new TextBlock
            {
                Text = Loc.T("ПРОЦЕССОР", "PROCESSOR"),
                FontFamily = Theme.UiFont,
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(_palette.LabelText)
            };
            _cpuNameText = new TextBlock
            {
                Text = "Intel Core i7-9700F",
                FontFamily = Theme.UiFont,
                FontSize = 12.0,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(_palette.ValueText),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            nameStack.Children.Add(cpuTag);
            nameStack.Children.Add(_cpuNameText);
            Grid.SetColumn(nameStack, 1);
            top.Children.Add(nameStack);

            StackPanel tempStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
            _cpuTempText = new TextBlock
            {
                Text = "—°",
                FontFamily = Theme.DisplayFont,
                FontSize = 26,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, -4, 0, -2)
            };
            _cpuMinMaxText = new TextBlock
            {
                Text = "мин —°  макс —°",
                FontFamily = Theme.UiFont,
                FontSize = 9.5,
                Foreground = Theme.FreezeBrush(_palette.MutedText),
                HorizontalAlignment = HorizontalAlignment.Right
            };
            tempStack.Children.Add(_cpuTempText);
            tempStack.Children.Add(_cpuMinMaxText);
            Grid.SetColumn(tempStack, 2);
            top.Children.Add(tempStack);
            sp.Children.Add(top);

            // Admin banner (hidden when elevated/PawnIO ready)
            _cpuAdminBanner = new Border();
            _cpuAdminBanner.Visibility = Visibility.Collapsed;
            _cpuAdminBanner.Margin = new Thickness(0, 8, 0, 2);
            _cpuAdminBanner.CornerRadius = new CornerRadius(6);
            _cpuAdminBanner.Background = Theme.FreezeBrush(Color.FromArgb(0x28, 0xFB, 0xBF, 0x24));
            _cpuAdminBanner.BorderBrush = Theme.FreezeBrush(Color.FromArgb(0x66, 0xFB, 0xBF, 0x24));
            _cpuAdminBanner.BorderThickness = new Thickness(1);
            _cpuAdminBanner.Padding = new Thickness(9, 6, 9, 6);
            Grid bannerGrid = new Grid();
            bannerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bannerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _cpuBannerText = new TextBlock
            {
                Text = Loc.T("Для точной температуры CPU нужны права администратора (PawnIO).", "Administrator rights are required for CPU temperature (PawnIO)."),
                FontFamily = Theme.UiFont,
                FontSize = 10.5,
                TextWrapping = TextWrapping.Wrap,
                Foreground = Theme.FreezeBrush(_isLight ? Color.FromRgb(0x92, 0x40, 0x0E) : Color.FromRgb(0xFD, 0xE6, 0x8A)),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_cpuBannerText, 0);
            bannerGrid.Children.Add(_cpuBannerText);
            _cpuBannerBtn = MakeSmallButton(Loc.T("Включить", "Enable"));
            _cpuBannerBtn.Margin = new Thickness(8, 0, 0, 0);
            _cpuBannerBtn.VerticalAlignment = VerticalAlignment.Center;
            _cpuBannerBtn.Click += delegate
            {
                if (_bannerIsPawnIo)
                {
                    if (InstallPawnIoRequested != null) InstallPawnIoRequested();
                }
                else
                {
                    if (ElevateRequested != null) ElevateRequested();
                }
            };
            Grid.SetColumn(_cpuBannerBtn, 1);
            bannerGrid.Children.Add(_cpuBannerBtn);
            _cpuAdminBanner.Child = bannerGrid;
            sp.Children.Add(_cpuAdminBanner);

            // Load bar
            _cpuLoadBar = BuildThinProgressBar();
            _cpuLoadBar.Margin = new Thickness(0, 8, 0, 5);
            sp.Children.Add(_cpuLoadBar);

            // Metrics row
            Grid metrics = new Grid();
            metrics.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            metrics.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            metrics.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _cpuLoadText = MakeMetricText("Загрузка —%");
            _cpuPowerText = MakeMetricText("— Вт");
            _cpuPowerText.HorizontalAlignment = HorizontalAlignment.Center;
            _cpuClockText = MakeMetricText("— ГГц");
            _cpuClockText.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(_cpuLoadText, 0);
            Grid.SetColumn(_cpuPowerText, 1);
            Grid.SetColumn(_cpuClockText, 2);
            metrics.Children.Add(_cpuLoadText);
            metrics.Children.Add(_cpuPowerText);
            metrics.Children.Add(_cpuClockText);
            sp.Children.Add(metrics);

            // Side-by-side labeled charts: Temperature (°C) + Load (%)
            Grid cpuCharts = BuildDualCharts(out _cpuChart, out _cpuTempRangeText, out _cpuLoadChart);
            cpuCharts.Margin = new Thickness(0, 7, 0, 0);
            sp.Children.Add(cpuCharts);

            // Per-core mini grid
            _cpuCoresHeader = new TextBlock
            {
                Text = "ПО ЯДРАМ",
                FontFamily = Theme.UiFont,
                FontSize = 9.0,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(_palette.MutedText),
                Margin = new Thickness(0, 8, 0, 3),
                Visibility = Visibility.Collapsed
            };
            sp.Children.Add(_cpuCoresHeader);

            _cpuCoresGrid = new UniformGrid();
            _cpuCoresGrid.Columns = 4;
            _cpuCoresGrid.Visibility = Visibility.Collapsed;
            sp.Children.Add(_cpuCoresGrid);

            card.Child = sp;
            return card;
        }

        private Border BuildGpuCard()
        {
            Border card = BuildCardContainer();
            StackPanel sp = new StackPanel();

            Grid top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            FrameworkElement icon = Theme.CreateGpuIcon(19, Color.FromRgb(0x34, 0xD3, 0x99));
            icon.Margin = new Thickness(0, 0, 10, 0);
            icon.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(icon, 0);
            top.Children.Add(icon);

            StackPanel nameStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            TextBlock gpuTag = new TextBlock
            {
                Text = Loc.T("ВИДЕОКАРТА", "GRAPHICS"),
                FontFamily = Theme.UiFont,
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(_palette.LabelText)
            };
            _gpuNameText = new TextBlock
            {
                Text = "RTX 2080",
                FontFamily = Theme.UiFont,
                FontSize = 12.0,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(_palette.ValueText),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            nameStack.Children.Add(gpuTag);
            nameStack.Children.Add(_gpuNameText);
            Grid.SetColumn(nameStack, 1);
            top.Children.Add(nameStack);

            StackPanel tempStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
            _gpuTempText = new TextBlock
            {
                Text = "—°",
                FontFamily = Theme.DisplayFont,
                FontSize = 26,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, -4, 0, -2)
            };
            _gpuMinMaxText = new TextBlock
            {
                Text = "мин —°  макс —°",
                FontFamily = Theme.UiFont,
                FontSize = 9.5,
                Foreground = Theme.FreezeBrush(_palette.MutedText),
                HorizontalAlignment = HorizontalAlignment.Right
            };
            tempStack.Children.Add(_gpuTempText);
            tempStack.Children.Add(_gpuMinMaxText);
            Grid.SetColumn(tempStack, 2);
            top.Children.Add(tempStack);
            sp.Children.Add(top);

            _gpuLoadBar = BuildThinProgressBar();
            _gpuLoadBar.Margin = new Thickness(0, 8, 0, 5);
            sp.Children.Add(_gpuLoadBar);

            Grid metrics1 = new Grid();
            metrics1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            metrics1.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            metrics1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _gpuLoadText = MakeMetricText("Загрузка —%");
            _gpuPowerText = MakeMetricText("");
            _gpuPowerText.HorizontalAlignment = HorizontalAlignment.Center;
            _gpuPowerText.Visibility = Visibility.Collapsed;
            _gpuFanText = MakeMetricText("Кулер —%");
            _gpuFanText.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(_gpuLoadText, 0);
            Grid.SetColumn(_gpuPowerText, 1);
            Grid.SetColumn(_gpuFanText, 2);
            metrics1.Children.Add(_gpuLoadText);
            metrics1.Children.Add(_gpuPowerText);
            metrics1.Children.Add(_gpuFanText);
            sp.Children.Add(metrics1);

            Grid metrics2 = new Grid();
            metrics2.Margin = new Thickness(0, 2, 0, 0);
            metrics2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            metrics2.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _gpuVramText = MakeMetricText("VRAM — / — ГБ");
            _gpuClockText = MakeMetricText("— МГц");
            _gpuClockText.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(_gpuVramText, 0);
            Grid.SetColumn(_gpuClockText, 1);
            metrics2.Children.Add(_gpuVramText);
            metrics2.Children.Add(_gpuClockText);
            sp.Children.Add(metrics2);

            Grid gpuCharts = BuildDualCharts(out _gpuChart, out _gpuTempRangeText, out _gpuLoadChart);
            gpuCharts.Margin = new Thickness(0, 7, 0, 0);
            sp.Children.Add(gpuCharts);

            card.Child = sp;
            return card;
        }

        private UIElement BuildFooter()
        {
            StackPanel sp = new StackPanel();

            // Row 1: full-width edge-to-edge segmented controls (zero dead gap in the middle!)
            Grid r1 = new Grid();
            r1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.55, GridUnitType.Star) });
            r1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            r1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });

            Border layoutTrack = MakeSegmentTrack();
            UniformGrid layoutGroup = new UniformGrid { Columns = 3, Rows = 1 };
            _btnStacked = MakeSegmentButton(Loc.T("2 стр.", "2 rows"), 11.0, new Thickness(4, 0, 4, 0));
            _btnStacked.Click += delegate { if (LayoutChanged != null) LayoutChanged(WidgetLayoutMode.Stacked); };
            _btnHoriz = MakeSegmentButton(Loc.T("1 стр.", "1 row"), 11.0, new Thickness(4, 0, 4, 0));
            _btnHoriz.Margin = new Thickness(2, 0, 2, 0);
            _btnHoriz.Click += delegate { if (LayoutChanged != null) LayoutChanged(WidgetLayoutMode.Horizontal); };
            _btnCompact = MakeSegmentButton(Loc.T("Комп.", "Mini"), 11.0, new Thickness(4, 0, 4, 0));
            _btnCompact.Click += delegate { if (LayoutChanged != null) LayoutChanged(WidgetLayoutMode.Compact); };
            layoutGroup.Children.Add(_btnStacked);
            layoutGroup.Children.Add(_btnHoriz);
            layoutGroup.Children.Add(_btnCompact);
            layoutTrack.Child = layoutGroup;
            Grid.SetColumn(layoutTrack, 0);
            r1.Children.Add(layoutTrack);

            string sUnit = Loc.T("с", "s");
            Border ivTrack = MakeSegmentTrack();
            UniformGrid ivGroup = new UniformGrid { Columns = 3, Rows = 1 };
            _btnIv1 = MakeSegmentButton("1" + sUnit, 11.0, new Thickness(2, 0, 2, 0));
            _btnIv1.Click += delegate { if (IntervalChanged != null) IntervalChanged(1000); };
            _btnIv2 = MakeSegmentButton("2" + sUnit, 11.0, new Thickness(2, 0, 2, 0));
            _btnIv2.Margin = new Thickness(2, 0, 2, 0);
            _btnIv2.Click += delegate { if (IntervalChanged != null) IntervalChanged(2000); };
            _btnIv5 = MakeSegmentButton("5" + sUnit, 11.0, new Thickness(2, 0, 2, 0));
            _btnIv5.Click += delegate { if (IntervalChanged != null) IntervalChanged(5000); };
            ivGroup.Children.Add(_btnIv1);
            ivGroup.Children.Add(_btnIv2);
            ivGroup.Children.Add(_btnIv5);
            ivTrack.Child = ivGroup;
            Grid.SetColumn(ivTrack, 2);
            r1.Children.Add(ivTrack);

            sp.Children.Add(r1);

            // Row 2: exact CodexTray 3-button row (Style | Autostart | Exit)
            Grid r2 = new Grid();
            r2.Margin = new Thickness(0, 7, 0, 0);
            r2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.12, GridUnitType.Star) });
            r2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(7) });
            r2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.22, GridUnitType.Star) });
            r2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(7) });
            r2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.76, GridUnitType.Star) });

            _btnStyle = MakeActionButton("", false);
            _btnStyle.HorizontalAlignment = HorizontalAlignment.Stretch;
            _btnStyle.ToolTip = Loc.T("Настроить фон, цвет, прозрачность и тонкую рамку плашки", "Customize pill background, color, opacity and border");
            Color styleFg = _isLight ? Color.FromRgb(0x37, 0x41, 0x51) : Color.FromRgb(0xD8, 0xDC, 0xE4);
            StackPanel styleSp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            styleSp.Children.Add(MakePaletteIcon(styleFg));
            styleSp.Children.Add(new TextBlock
            {
                Text = Loc.T("Фон", "Style"),
                FontFamily = Theme.UiFont,
                FontSize = 11.0,
                FontWeight = FontWeights.Medium,
                Foreground = Theme.FreezeBrush(styleFg),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0)
            });
            _btnStyle.Content = styleSp;
            _btnStyle.Click += delegate { if (StyleDialogRequested != null) StyleDialogRequested(); };
            Grid.SetColumn(_btnStyle, 0);
            r2.Children.Add(_btnStyle);

            _btnAutostart = MakeActionButton("", false);
            _btnAutostart.HorizontalAlignment = HorizontalAlignment.Stretch;
            StackPanel autoSp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            _autostartDot = new Ellipse
            {
                Width = 6,
                Height = 6,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _autostartLabel = new TextBlock
            {
                Text = Loc.T("Автозапуск", "Autostart"),
                FontFamily = Theme.UiFont,
                FontSize = 11.0,
                VerticalAlignment = VerticalAlignment.Center
            };
            // Match CodexTray's softer Ideal text formatting specifically on the Autostart label
            TextOptions.SetTextFormattingMode(_autostartLabel, TextFormattingMode.Ideal);
            autoSp.Children.Add(_autostartDot);
            autoSp.Children.Add(_autostartLabel);
            _btnAutostart.Content = autoSp;
            _btnAutostart.Click += delegate { if (ToggleAutostartRequested != null) ToggleAutostartRequested(); };
            Grid.SetColumn(_btnAutostart, 2);
            r2.Children.Add(_btnAutostart);

            _btnExit = MakeActionButton(Loc.T("Выход", "Exit"), true);
            _btnExit.HorizontalAlignment = HorizontalAlignment.Stretch;
            _btnExit.Click += delegate { if (ExitRequested != null) ExitRequested(); };
            Grid.SetColumn(_btnExit, 4);
            r2.Children.Add(_btnExit);

            sp.Children.Add(r2);
            return sp;
        }

        private static UIElement MakePaletteIcon(Color fg)
        {
            Brush br = Theme.FreezeBrush(fg);
            Canvas c = new Canvas { Width = 14, Height = 14, VerticalAlignment = VerticalAlignment.Center };
            System.Windows.Shapes.Path outline = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 7,1.2 C 3.6,1.2 1.2,3.8 1.2,7 C 1.2,10.2 3.8,12.8 7,12.8 C 8.0,12.8 8.7,12.2 8.7,11.3 C 8.7,10.9 8.5,10.6 8.3,10.3 C 8.1,10.0 7.9,9.7 7.9,9.4 C 7.9,8.7 8.4,8.2 9.1,8.2 L 10.6,8.2 C 12.0,8.2 12.8,7.2 12.8,5.9 C 12.8,3.2 10.3,1.2 7,1.2 Z"),
                Stroke = br,
                StrokeThickness = 1.25,
                StrokeLineJoin = PenLineJoin.Round,
                Fill = Brushes.Transparent
            };
            c.Children.Add(outline);
            double[,] dots = new double[,] { { 3.5, 6.2 }, { 4.9, 3.6 }, { 7.6, 3.2 }, { 9.8, 4.9 } };
            for (int i = 0; i < 4; i++)
            {
                Ellipse dot = new Ellipse { Width = 1.65, Height = 1.65, Fill = br };
                Canvas.SetLeft(dot, dots[i, 0]);
                Canvas.SetTop(dot, dots[i, 1]);
                c.Children.Add(dot);
            }
            return c;
        }

        private Border MakeSegmentTrack()
        {
            Border track = new Border();
            track.CornerRadius = new CornerRadius(8);
            track.Padding = new Thickness(3);
            track.BorderThickness = new Thickness(1);
            track.Background = Theme.FreezeBrush(_isLight ? Color.FromArgb(0x0D, 0x00, 0x00, 0x00) : Color.FromRgb(0x13, 0x15, 0x1B));
            track.BorderBrush = Theme.FreezeBrush(_isLight ? Color.FromArgb(0x14, 0x00, 0x00, 0x00) : Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
            return track;
        }

        private Button MakeSegmentButton(string text, double fontSize, Thickness padding)
        {
            Button btn = new Button();
            btn.Content = text;
            btn.FontFamily = Theme.UiFont;
            btn.FontSize = fontSize;
            btn.Padding = padding;
            btn.BorderThickness = new Thickness(1);
            btn.Background = Brushes.Transparent;
            btn.BorderBrush = Brushes.Transparent;
            btn.Foreground = Theme.FreezeBrush(_palette.MutedText);
            btn.Cursor = Cursors.Hand;
            btn.Height = 26;
            btn.HorizontalAlignment = HorizontalAlignment.Stretch;
            btn.Tag = "off";

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(5.5));
            bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;

            MultiTrigger hoverOff = new MultiTrigger();
            hoverOff.Conditions.Add(new Condition { Property = Button.IsMouseOverProperty, Value = true });
            hoverOff.Conditions.Add(new Condition { Property = Button.TagProperty, Value = "off" });
            hoverOff.Setters.Add(new Setter(Border.BackgroundProperty, Theme.FreezeBrush(_isLight ? Color.FromArgb(0x0E, 0x00, 0x00, 0x00) : Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF)), "bd"));
            tpl.Triggers.Add(hoverOff);

            btn.Template = tpl;
            return btn;
        }

        private Button MakeActionButton(string text, bool isDangerHover)
        {
            Button btn = new Button();
            btn.Content = text;
            btn.FontFamily = Theme.UiFont;
            btn.FontSize = 11.0;
            btn.FontWeight = FontWeights.Medium;
            btn.Foreground = Theme.FreezeBrush(_isLight ? Color.FromRgb(0x37, 0x41, 0x51) : Color.FromRgb(0xD8, 0xDC, 0xE4));
            btn.Background = Theme.FreezeBrush(_isLight ? Color.FromArgb(0xE0, 0xFF, 0xFF, 0xFF) : Color.FromRgb(0x23, 0x26, 0x2E));
            btn.BorderBrush = Theme.FreezeBrush(_isLight ? Color.FromArgb(0x1A, 0x00, 0x00, 0x00) : Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF));
            btn.BorderThickness = new Thickness(1);
            btn.Padding = new Thickness(6, 0, 6, 0);
            btn.Height = 32;
            btn.Cursor = Cursors.Hand;

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;

            Trigger hover = new Trigger { Property = Button.IsMouseOverProperty, Value = true };
            if (isDangerHover)
            {
                hover.Setters.Add(new Setter(Border.BackgroundProperty, Theme.FreezeBrush(_isLight ? Color.FromArgb(0x22, 0xDC, 0x26, 0x26) : Color.FromArgb(0x2E, 0xF8, 0x71, 0x71)), "bd"));
                hover.Setters.Add(new Setter(Border.BorderBrushProperty, Theme.FreezeBrush(_isLight ? Color.FromArgb(0x55, 0xDC, 0x26, 0x26) : Color.FromArgb(0x66, 0xF8, 0x71, 0x71)), "bd"));
                hover.Setters.Add(new Setter(Button.ForegroundProperty, Theme.FreezeBrush(_isLight ? Color.FromRgb(0xB9, 0x1C, 0x1C) : Color.FromRgb(0xFC, 0xA5, 0xA5))));
            }
            else
            {
                hover.Setters.Add(new Setter(Border.BackgroundProperty, Theme.FreezeBrush(_isLight ? Color.FromRgb(0xFF, 0xFF, 0xFF) : Color.FromRgb(0x2C, 0x31, 0x3D)), "bd"));
                hover.Setters.Add(new Setter(Border.BorderBrushProperty, Theme.FreezeBrush(_isLight ? Color.FromArgb(0x36, 0x00, 0x00, 0x00) : Color.FromArgb(0x34, 0xFF, 0xFF, 0xFF)), "bd"));
            }
            tpl.Triggers.Add(hover);

            btn.Template = tpl;
            return btn;
        }

        private void ApplySegmentState(Button btn, bool active)
        {
            if (btn == null) return;
            btn.Tag = active ? "on" : "off";
            if (active)
            {
                btn.Background = Theme.FreezeBrush(_isLight ? Color.FromRgb(0xFF, 0xFF, 0xFF) : Color.FromRgb(0x27, 0x2C, 0x36));
                btn.BorderBrush = Theme.FreezeBrush(_isLight ? Color.FromArgb(0x1E, 0x00, 0x00, 0x00) : Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
                btn.Foreground = Theme.FreezeBrush(_isLight ? Color.FromRgb(0x0F, 0x17, 0x2A) : Color.FromRgb(0xF8, 0xFA, 0xFC));
                btn.FontWeight = FontWeights.SemiBold;
            }
            else
            {
                btn.Background = Brushes.Transparent;
                btn.BorderBrush = Brushes.Transparent;
                btn.Foreground = Theme.FreezeBrush(_isLight ? Color.FromRgb(0x6B, 0x72, 0x80) : Color.FromRgb(0x94, 0x9C, 0xAA));
                btn.FontWeight = FontWeights.Normal;
            }
        }

        private Grid BuildDualCharts(out SparklineGraph tempChart, out TextBlock tempRangeText, out SparklineGraph loadChart)
        {
            Grid row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Left: Temperature (°C) sparkline
            StackPanel left = new StackPanel();
            Grid lHead = new Grid();
            lHead.Margin = new Thickness(1, 0, 1, 2);
            lHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            lHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            lHead.Children.Add(new TextBlock
            {
                Text = Loc.T("ТЕМПЕРАТУРА", "TEMP (°C)"),
                FontFamily = Theme.UiFont,
                FontSize = 8.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(_palette.MutedText)
            });
            tempRangeText = new TextBlock
            {
                Text = "—",
                FontFamily = Theme.NumFont,
                FontSize = 8.5,
                Foreground = Theme.FreezeBrush(_palette.MutedText)
            };
            Grid.SetColumn(tempRangeText, 1);
            lHead.Children.Add(tempRangeText);
            left.Children.Add(lHead);

            Border tempBox = new Border();
            tempBox.CornerRadius = new CornerRadius(5);
            tempBox.Background = Theme.FreezeBrush(_palette.BarTrack);
            tempBox.Padding = new Thickness(0, 2, 0, 2);
            tempChart = new SparklineGraph { Height = 38 };
            tempBox.Child = tempChart;
            left.Children.Add(tempBox);
            Grid.SetColumn(left, 0);
            row.Children.Add(left);

            // Right: Load (%) sparkline (fixed 0-100% scale)
            StackPanel right = new StackPanel();
            Grid rHead = new Grid();
            rHead.Margin = new Thickness(1, 0, 1, 2);
            rHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            rHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            rHead.Children.Add(new TextBlock
            {
                Text = Loc.T("ЗАГРУЗКА", "LOAD (%)"),
                FontFamily = Theme.UiFont,
                FontSize = 8.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(_palette.MutedText)
            });
            TextBlock loadRange = new TextBlock
            {
                Text = "0–100%",
                FontFamily = Theme.NumFont,
                FontSize = 8.5,
                Foreground = Theme.FreezeBrush(_palette.MutedText)
            };
            Grid.SetColumn(loadRange, 1);
            rHead.Children.Add(loadRange);
            right.Children.Add(rHead);

            Border loadBox = new Border();
            loadBox.CornerRadius = new CornerRadius(5);
            loadBox.Background = Theme.FreezeBrush(_palette.BarTrack);
            loadBox.Padding = new Thickness(0, 2, 0, 2);
            loadChart = new SparklineGraph { Height = 38 };
            loadBox.Child = loadChart;
            right.Children.Add(loadBox);
            Grid.SetColumn(right, 2);
            row.Children.Add(right);

            return row;
        }

        private static string FormatTempRange(float[] values)
        {
            if (values == null || values.Length == 0) return "—";
            float mn = values[0];
            float mx = values[0];
            for (int i = 1; i < values.Length; i++)
            {
                if (values[i] < mn) mn = values[i];
                if (values[i] > mx) mx = values[i];
            }
            return string.Format("{0:0}°–{1:0}°", mn, mx);
        }

        private ProgressBar BuildThinProgressBar()
        {
            ProgressBar pb = new ProgressBar();
            pb.Minimum = 0;
            pb.Maximum = 100;
            pb.Height = 4;
            pb.BorderThickness = new Thickness(0);
            pb.Background = Theme.FreezeBrush(_palette.BarTrack);
            pb.Foreground = Theme.FreezeBrush(Color.FromRgb(0x38, 0xBD, 0xF8));

            // Sleek rounded bar template
            ControlTemplate tpl = new ControlTemplate(typeof(ProgressBar));
            FrameworkElementFactory track = new FrameworkElementFactory(typeof(Grid));
            track.Name = "PART_Track";

            FrameworkElementFactory bg = new FrameworkElementFactory(typeof(Border));
            bg.SetValue(Border.CornerRadiusProperty, new CornerRadius(2));
            bg.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            track.AppendChild(bg);

            FrameworkElementFactory ind = new FrameworkElementFactory(typeof(Border));
            ind.Name = "PART_Indicator";
            ind.SetValue(Border.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            ind.SetValue(Border.CornerRadiusProperty, new CornerRadius(2));
            ind.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Foreground") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            track.AppendChild(ind);

            tpl.VisualTree = track;
            pb.Template = tpl;
            return pb;
        }

        private TextBlock MakeMetricText(string text)
        {
            TextBlock tb = new TextBlock();
            tb.Text = text;
            tb.FontFamily = Theme.UiFont;
            tb.FontSize = 10.5;
            tb.Foreground = Theme.FreezeBrush(_palette.MutedText);
            return tb;
        }

        private Button MakeSmallButton(string text)
        {
            Button btn = new Button();
            btn.Content = text;
            btn.FontFamily = Theme.UiFont;
            btn.FontSize = 10.5;
            btn.Foreground = Theme.FreezeBrush(_palette.ValueText);
            btn.Background = Theme.FreezeBrush(_palette.ButtonBg);
            btn.BorderThickness = new Thickness(0);
            btn.Padding = new Thickness(8, 4, 8, 4);
            btn.Cursor = Cursors.Hand;

            // Minimal clean rounded button template
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;

            Trigger hover = new Trigger { Property = Button.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, Theme.FreezeBrush(_palette.ButtonHoverBg), "bd"));
            tpl.Triggers.Add(hover);

            btn.Template = tpl;
            return btn;
        }

        public void UpdateToggleHighlights()
        {
            WidgetLayoutMode mode = _config.GetLayoutMode();
            ApplySegmentState(_btnStacked, mode == WidgetLayoutMode.Stacked);
            ApplySegmentState(_btnHoriz, mode == WidgetLayoutMode.Horizontal);
            ApplySegmentState(_btnCompact, mode == WidgetLayoutMode.Compact);

            ApplySegmentState(_btnIv1, _config.IntervalMs == 1000);
            ApplySegmentState(_btnIv2, _config.IntervalMs == 2000);
            ApplySegmentState(_btnIv5, _config.IntervalMs == 5000);

            if (_btnAutostart != null)
            {
                if (_autostartEnabled)
                {
                    _btnAutostart.Background = Theme.FreezeBrush(_isLight ? Color.FromArgb(0x18, 0x05, 0x96, 0x69) : Color.FromArgb(0x18, 0x34, 0xD3, 0x99));
                    _btnAutostart.BorderBrush = Theme.FreezeBrush(_isLight ? Color.FromArgb(0x40, 0x05, 0x96, 0x69) : Color.FromArgb(0x3D, 0x34, 0xD3, 0x99));
                    if (_autostartDot != null) _autostartDot.Fill = Theme.FreezeBrush(_isLight ? Color.FromRgb(0x05, 0x96, 0x69) : Color.FromRgb(0x34, 0xD3, 0x99));
                    if (_autostartLabel != null)
                    {
                        _autostartLabel.Foreground = Theme.FreezeBrush(_isLight ? Color.FromRgb(0x06, 0x5F, 0x46) : Color.FromRgb(0xD1, 0xFA, 0xE5));
                        _autostartLabel.FontWeight = FontWeights.Medium;
                    }
                }
                else
                {
                    _btnAutostart.Background = Theme.FreezeBrush(_isLight ? Color.FromArgb(0xE0, 0xFF, 0xFF, 0xFF) : Color.FromRgb(0x23, 0x26, 0x2E));
                    _btnAutostart.BorderBrush = Theme.FreezeBrush(_isLight ? Color.FromArgb(0x1A, 0x00, 0x00, 0x00) : Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF));
                    if (_autostartDot != null) _autostartDot.Fill = Theme.FreezeBrush(Color.FromRgb(0x6B, 0x72, 0x80));
                    if (_autostartLabel != null)
                    {
                        _autostartLabel.Foreground = Theme.FreezeBrush(_isLight ? Color.FromRgb(0x4B, 0x55, 0x63) : Color.FromRgb(0x9C, 0xA3, 0xAF));
                        _autostartLabel.FontWeight = FontWeights.Medium;
                    }
                }
            }
        }

        public void UpdateSnapshot(SensorSnapshot snap)
        {
            _snapshot = snap ?? new SensorSnapshot();

            // Header badge
            if (_snapshot.PawnIoReady && _snapshot.CpuTempAvailable)
            {
                _statusDot.Fill = Theme.FreezeBrush(Color.FromRgb(0x34, 0xD3, 0x99));
                _statusBadgeText.Text = "PawnIO • Live";
            }
            else if (_snapshot.GpuTempAvailable)
            {
                _statusDot.Fill = Theme.FreezeBrush(Color.FromRgb(0xFB, 0xBF, 0x24));
                _statusBadgeText.Text = Loc.T("Только GPU", "GPU only");
            }
            else
            {
                _statusDot.Fill = Theme.FreezeBrush(Color.FromRgb(0xF8, 0x71, 0x71));
                _statusBadgeText.Text = Loc.T("Нет датчиков", "No sensors");
            }
            if (_statusPill != null)
            {
                _statusPill.ToolTip = string.Format(
                    "CPU: {0}{1}\nGPU: {2}\n{3}: {4}",
                    string.IsNullOrEmpty(_snapshot.CpuStatusText) ? Loc.T("нет данных", "no data") : _snapshot.CpuStatusText,
                    _snapshot.CpuTjMaxC > 0 ? (" (TjMax " + _snapshot.CpuTjMaxC + "°C)") : "",
                    string.IsNullOrEmpty(_snapshot.GpuStatusText) ? Loc.T("нет данных", "no data") : _snapshot.GpuStatusText,
                    Loc.T("Права администратора", "Administrator"),
                    _snapshot.IsElevated ? Loc.T("Да", "Yes") : Loc.T("Нет", "No"));
            }

            // CPU
            string minLbl = Loc.T("мин", "min");
            string maxLbl = Loc.T("макс", "max");
            string loadLbl = Loc.T("Загрузка", "Load");
            string wattLbl = Loc.T("Вт", "W");
            string ghzLbl = Loc.T("ГГц", "GHz");
            string mhzLbl = Loc.T("МГц", "MHz");
            string gbLbl = Loc.T("ГБ", "GB");
            string fanLbl = Loc.T("Кулер", "Fan");

            Color cpuAccent = Theme.GetTempAccentColor(_snapshot.CpuTempC, _snapshot.CpuTempAvailable, _config, _isLight);
            _cpuNameText.Text = string.IsNullOrEmpty(_snapshot.CpuName) ? "CPU" : _snapshot.CpuName;
            _cpuTempText.Text = Theme.FormatTemp(_snapshot.CpuTempC, _snapshot.CpuTempAvailable, true);
            _cpuTempText.Foreground = Theme.FreezeBrush(Theme.GetTempTextColor(_snapshot.CpuTempC, _snapshot.CpuTempAvailable, _config, _palette));
            _cpuMinMaxText.Text = string.Format("{0} {1}  {2} {3}",
                minLbl,
                _snapshot.CpuMinTempC >= 0 ? (_snapshot.CpuMinTempC + "°") : "—°",
                maxLbl,
                _snapshot.CpuMaxTempC >= 0 ? (_snapshot.CpuMaxTempC + "°") : "—°");

            _cpuLoadBar.Value = Math.Max(0, Math.Min(100, _snapshot.CpuLoadPercent));
            _cpuLoadBar.Foreground = Theme.FreezeBrush(cpuAccent);
            _cpuLoadText.Text = string.Format("{0} {1:0}%", loadLbl, _snapshot.CpuLoadPercent);
            _cpuPowerText.Text = _snapshot.CpuPowerW > 0.1
                ? string.Format(CultureInfo.InvariantCulture, "{0:0.0} {1}", _snapshot.CpuPowerW, wattLbl)
                : ("— " + wattLbl);
            _cpuClockText.Text = _snapshot.CpuClockGhz > 0.1
                ? string.Format(CultureInfo.InvariantCulture, "{0:0.00} {1}", _snapshot.CpuClockGhz, ghzLbl)
                : ("— " + ghzLbl);

            Color loadChartColor = _isLight ? Color.FromRgb(0x4F, 0x46, 0xE5) : Color.FromRgb(0x81, 0x8C, 0xF8);
            _cpuChart.Update(_snapshot.CpuTempHistory, cpuAccent, _palette.ChartGrid, _config.HistorySize);
            if (_cpuTempRangeText != null) _cpuTempRangeText.Text = FormatTempRange(_snapshot.CpuTempHistory);
            if (_cpuLoadChart != null) _cpuLoadChart.Update(_snapshot.CpuLoadHistory, loadChartColor, _palette.ChartGrid, _config.HistorySize, true, 0f, 100f);

            if (!_snapshot.CpuTempAvailable && (_snapshot.CpuNeedsAdmin || _snapshot.CpuNeedsPawnIo))
            {
                _bannerIsPawnIo = !_snapshot.CpuNeedsAdmin && _snapshot.CpuNeedsPawnIo;
                if (_cpuBannerText != null)
                {
                    _cpuBannerText.Text = _bannerIsPawnIo
                        ? Loc.T("Драйвер датчиков PawnIO не найден — без него температура CPU недоступна.", "PawnIO sensor driver is missing — CPU temperature is unavailable without it.")
                        : Loc.T("Для точной температуры CPU нужны права администратора (PawnIO).", "Administrator rights are required for CPU temperature (PawnIO).");
                }
                if (_cpuBannerBtn != null)
                {
                    _cpuBannerBtn.Content = _bannerIsPawnIo
                        ? Loc.T("Установить", "Install")
                        : Loc.T("Включить", "Enable");
                }
                _cpuAdminBanner.Visibility = Visibility.Visible;
            }
            else
            {
                _cpuAdminBanner.Visibility = Visibility.Collapsed;
            }

            // Core / CCD grid (reuse existing elements instead of clearing/recreating every poll!)
            if (_snapshot.CpuCoreTempsC != null && _snapshot.CpuCoreTempsC.Length > 0 && _snapshot.CpuTempAvailable)
            {
                int count = _snapshot.CpuCoreTempsC.Length;
                int cols = Math.Min(4, count);
                if (_cpuCoresGrid.Children.Count != count || _coreNameLabels.Length != count || _coreGridIsAmd != _snapshot.IsAmdCpu)
                {
                    _coreGridIsAmd = _snapshot.IsAmdCpu;
                    _cpuCoresHeader.Text = _snapshot.IsAmdCpu ? Loc.T("ПО ЧИПЛЕТАМ (CCD)", "CHIPLETS (CCD)") : Loc.T("ПО ЯДРАМ", "CORES");
                    _cpuCoresGrid.Columns = cols;
                    _cpuCoresGrid.Children.Clear();
                    _coreNameLabels = new TextBlock[count];
                    _coreValLabels = new TextBlock[count];
                    for (int i = 0; i < count; i++)
                    {
                        Border cell = new Border();
                        cell.Margin = new Thickness(i % cols == 0 ? 0 : 2, 2, i % cols == cols - 1 ? 0 : 2, 2);
                        cell.CornerRadius = new CornerRadius(4);
                        cell.Background = Theme.FreezeBrush(_palette.BarTrack);
                        cell.Padding = new Thickness(5, 3, 5, 3);
                        Grid cg = new Grid();
                        cg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        cg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        TextBlock cn = new TextBlock
                        {
                            Text = _snapshot.IsAmdCpu ? ("CCD" + (i + 1)) : ("C" + i),
                            FontFamily = Theme.UiFont,
                            FontSize = 9.5,
                            Foreground = Theme.FreezeBrush(_palette.MutedText),
                            VerticalAlignment = VerticalAlignment.Center
                        };
                        TextBlock cv = new TextBlock
                        {
                            Text = "—",
                            FontFamily = Theme.NumFont,
                            FontSize = 10.5,
                            FontWeight = FontWeights.SemiBold,
                            VerticalAlignment = VerticalAlignment.Center
                        };
                        Grid.SetColumn(cn, 0);
                        Grid.SetColumn(cv, 1);
                        cg.Children.Add(cn);
                        cg.Children.Add(cv);
                        cell.Child = cg;
                        _cpuCoresGrid.Children.Add(cell);
                        _coreNameLabels[i] = cn;
                        _coreValLabels[i] = cv;
                    }
                }
                _cpuCoresHeader.Visibility = Visibility.Visible;
                _cpuCoresGrid.Visibility = Visibility.Visible;
                for (int i = 0; i < count; i++)
                {
                    int ct = _snapshot.CpuCoreTempsC[i];
                    bool ok = ct > 0;
                    _coreValLabels[i].Text = ok ? (ct + "°") : "—";
                    _coreValLabels[i].Foreground = Theme.FreezeBrush(Theme.GetTempAccentColor(ct, ok, _config, _isLight));
                }
            }
            else
            {
                _cpuCoresHeader.Visibility = Visibility.Collapsed;
                _cpuCoresGrid.Visibility = Visibility.Collapsed;
            }

            // GPU
            Color gpuAccent = Theme.GetTempAccentColor(_snapshot.GpuTempC, _snapshot.GpuTempAvailable, _config, _isLight);
            _gpuNameText.Text = string.IsNullOrEmpty(_snapshot.GpuName) ? "GPU" : _snapshot.GpuName;
            _gpuTempText.Text = Theme.FormatTemp(_snapshot.GpuTempC, _snapshot.GpuTempAvailable, true);
            _gpuTempText.Foreground = Theme.FreezeBrush(Theme.GetTempTextColor(_snapshot.GpuTempC, _snapshot.GpuTempAvailable, _config, _palette));
            _gpuMinMaxText.Text = string.Format("{0} {1}  {2} {3}",
                minLbl,
                _snapshot.GpuMinTempC >= 0 ? (_snapshot.GpuMinTempC + "°") : "—°",
                maxLbl,
                _snapshot.GpuMaxTempC >= 0 ? (_snapshot.GpuMaxTempC + "°") : "—°");

            _gpuLoadBar.Value = Math.Max(0, Math.Min(100, _snapshot.GpuLoadPercent));
            _gpuLoadBar.Foreground = Theme.FreezeBrush(gpuAccent);
            _gpuLoadText.Text = string.Format("{0} {1}%", loadLbl, _snapshot.GpuLoadPercent);
            if (_snapshot.GpuPowerW > 0.1)
            {
                _gpuPowerText.Text = string.Format(CultureInfo.InvariantCulture, "{0:0} {1}", _snapshot.GpuPowerW, wattLbl);
                _gpuPowerText.Visibility = Visibility.Visible;
            }
            else if (_snapshot.GpuPowerPercentAvailable)
            {
                _gpuPowerText.Text = string.Format(CultureInfo.InvariantCulture, "{0:0}% TDP", _snapshot.GpuPowerPercent);
                _gpuPowerText.Visibility = Visibility.Visible;
            }
            else
            {
                _gpuPowerText.Text = "";
                _gpuPowerText.Visibility = Visibility.Collapsed;
            }
            _gpuFanText.Text = _snapshot.GpuFanAvailable
                ? string.Format("{0} {1}%", fanLbl, _snapshot.GpuFanPercent)
                : (fanLbl + " —");
            _gpuVramText.Text = _snapshot.GpuVramTotalBytes > 0
                ? string.Format("VRAM {0} / {1} {2}",
                    Theme.FormatVramGb(_snapshot.GpuVramUsedBytes),
                    Theme.FormatVramGb(_snapshot.GpuVramTotalBytes),
                    gbLbl)
                : "VRAM —";
            _gpuClockText.Text = _snapshot.GpuClockMhz > 0
                ? string.Format("{0} {1}", _snapshot.GpuClockMhz, mhzLbl)
                : ("— " + mhzLbl);

            _gpuChart.Update(_snapshot.GpuTempHistory, gpuAccent, _palette.ChartGrid, _config.HistorySize);
            if (_gpuTempRangeText != null) _gpuTempRangeText.Text = FormatTempRange(_snapshot.GpuTempHistory);
            if (_gpuLoadChart != null) _gpuLoadChart.Update(_snapshot.GpuLoadHistory, loadChartColor, _palette.ChartGrid, _config.HistorySize, true, 0f, 100f);

            UpdateToggleHighlights();
        }

        public static void ShowSupportDialog(bool isLight)
        {
            Palette pal = Palette.Create(isLight);

            Window dlg = new Window();
            dlg.Title = Loc.T("Поддержать TempTray", "Support TempTray");
            dlg.Width = 486;
            dlg.SizeToContent = SizeToContent.Height;
            dlg.WindowStyle = WindowStyle.None;
            dlg.AllowsTransparency = true;
            dlg.Background = Brushes.Transparent;
            dlg.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            dlg.ResizeMode = ResizeMode.NoResize;
            dlg.Topmost = true;

            dlg.Content = BuildSupportDialogContent(isLight, delegate { dlg.Close(); });

            dlg.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) dlg.Close();
            };
            dlg.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ButtonState == MouseButtonState.Pressed && !(e.OriginalSource is Button))
                {
                    try { dlg.DragMove(); } catch { }
                }
            };

            dlg.ShowDialog();
        }

        public static UIElement BuildSupportDialogContent(bool isLight, Action onClose)
        {
            Palette pal = Palette.Create(isLight);

            Border outer = new Border();
            outer.Margin = new Thickness(12);
            outer.CornerRadius = new CornerRadius(12);
            outer.Background = Theme.FreezeBrush(pal.PopupBg);
            outer.BorderBrush = Theme.FreezeBrush(pal.PopupBorder);
            outer.BorderThickness = new Thickness(1);
            outer.Padding = new Thickness(18, 15, 14, 15);
            DropShadowEffect sh = new DropShadowEffect();
            sh.BlurRadius = 18;
            sh.ShadowDepth = 4;
            sh.Opacity = isLight ? 0.22 : 0.55;
            sh.Color = Colors.Black;
            outer.Effect = sh;

            StackPanel root = new StackPanel();

            Grid hdr = new Grid();
            hdr.Margin = new Thickness(0, 0, 4, 3);
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock title = new TextBlock
            {
                FontFamily = Theme.DisplayFont,
                FontSize = 15.0,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(pal.ValueText),
                VerticalAlignment = VerticalAlignment.Center
            };
            title.Inlines.Add(new System.Windows.Documents.Run("♥  ") { Foreground = Theme.FreezeBrush(Color.FromRgb(0xF4, 0x72, 0xB6)) });
            title.Inlines.Add(new System.Windows.Documents.Run(Loc.T("Поддержать проект", "Support project")));
            Grid.SetColumn(title, 0);
            hdr.Children.Add(title);

            Button closeBtn = MakeWalletCopyButton("✕", pal, false);
            closeBtn.Padding = new Thickness(8, 3, 8, 3);
            closeBtn.Click += delegate { if (onClose != null) onClose(); };
            Grid.SetColumn(closeBtn, 1);
            hdr.Children.Add(closeBtn);
            root.Children.Add(hdr);

            TextBlock sub = new TextBlock
            {
                Text = Loc.T("Если TempTray оказался полезен — спасибо за поддержку разработки!", "If you find TempTray useful, thanks for supporting development!"),
                FontFamily = Theme.UiFont,
                FontSize = 11.3,
                TextWrapping = TextWrapping.Wrap,
                Foreground = Theme.FreezeBrush(pal.MutedText),
                Margin = new Thickness(0, 0, 4, 10)
            };
            root.Children.Add(sub);

            ScrollViewer sv = new ScrollViewer();
            sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            sv.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            sv.MaxHeight = 620;
            sv.Padding = new Thickness(0, 0, 4, 0);

            StackPanel list = new StackPanel();

            list.Children.Add(BuildWalletGroup("Bitcoin (BTC)", Color.FromRgb(0xF7, 0x93, 0x1A), new string[]
            {
                "bc1qmgm8kumzesyp3uvzs00x2l7dkx37gxncxg6aeq",
                "bc1quz3akscxttvq22u3kg60hqcq4d6up99j3r2s2j"
            }, pal));

            list.Children.Add(BuildWalletGroup("Ethereum (ETH)", Color.FromRgb(0x62, 0x7E, 0xEA), new string[]
            {
                "0xD944B27A340786b107B3190E6A5C6232fE4fdF1D",
                "0xfE0A8163Eb49a7d173b3C9C5bC46e28B3A95aF58"
            }, pal));

            list.Children.Add(BuildWalletGroup("GRAM (TON)", Color.FromRgb(0x38, 0xBD, 0xF8), new string[]
            {
                "UQDz4pObm1jmI5KPgOYDckno1jt5KH4X50wHNiEKCtPIB8iW",
                "UQDTC2KAZc65Nm2P_50RQ7AYHvhWAYZ6tjaFlkzUyJ0YIFW-",
                "UQCGVX9IpbBsunHZoy0jlcliB4MZd9_8XCiLGa70vJIsxxRk"
            }, pal));

            list.Children.Add(BuildWalletGroup("Solana (SOL)", Color.FromRgb(0x99, 0x45, 0xFF), new string[]
            {
                "7ng6DzVquxZdhx4zDfDAM17EwQbH6FEYV8YopbLHUuEz",
                "CZvKBoecfKfULZP3Bi7s8B7hdTtxUyQ77qWkBhhJJhHh"
            }, pal));

            list.Children.Add(BuildWalletGroup("Tron (TRC-20)", Color.FromRgb(0x26, 0xA1, 0x7B), new string[]
            {
                "TDuMsoWon25xuW3RCWiJfFkGNfSap4nHaZ",
                "TTcnfCQeyjVe27YAEVwDWAVAtaYjSAssbw"
            }, pal));

            sv.Content = list;
            root.Children.Add(sv);
            outer.Child = root;
            return outer;
        }

        private static Border BuildWalletGroup(string network, Color accent, string[] addresses, Palette pal)
        {
            Border card = new Border();
            card.CornerRadius = new CornerRadius(8);
            card.Background = Theme.FreezeBrush(pal.CardBg);
            card.BorderBrush = Theme.FreezeBrush(pal.CardBorder);
            card.BorderThickness = new Thickness(1);
            card.Padding = new Thickness(10, 7, 10, 7);
            card.Margin = new Thickness(0, 0, 0, 7);

            StackPanel sp = new StackPanel();

            StackPanel netRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 5) };
            netRow.Children.Add(new Ellipse
            {
                Width = 6.5,
                Height = 6.5,
                Fill = Theme.FreezeBrush(accent),
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            netRow.Children.Add(new TextBlock
            {
                Text = network,
                FontFamily = Theme.UiFont,
                FontSize = 11.2,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(pal.ValueText)
            });
            sp.Children.Add(netRow);

            for (int i = 0; i < addresses.Length; i++)
            {
                string addr = addresses[i];
                Grid g = new Grid();
                g.Margin = new Thickness(0, i == 0 ? 0 : 4, 0, 0);
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                TextBlock idx = new TextBlock
                {
                    Text = (i + 1) + ".",
                    FontFamily = Theme.UiFont,
                    FontSize = 10.0,
                    Foreground = Theme.FreezeBrush(pal.MutedText),
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(idx, 0);
                g.Children.Add(idx);

                TextBlock addrText = new TextBlock
                {
                    Text = addr,
                    FontFamily = new FontFamily("Cascadia Mono, Consolas, Segoe UI"),
                    FontSize = 9.8,
                    Foreground = Theme.FreezeBrush(pal.IsLight ? Color.FromRgb(0x37, 0x41, 0x51) : Color.FromRgb(0xD1, 0xD5, 0xDB)),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 8, 0),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    ToolTip = addr
                };
                Grid.SetColumn(addrText, 1);
                g.Children.Add(addrText);

                Button copyBtn = MakeWalletCopyButton(Loc.T("Копировать", "Copy"), pal, true);
                copyBtn.FontSize = 10.0;
                copyBtn.Padding = new Thickness(8, 3.5, 8, 3.5);
                copyBtn.VerticalAlignment = VerticalAlignment.Center;
                copyBtn.Click += delegate
                {
                    try
                    {
                        Clipboard.SetText(addr);
                        copyBtn.Content = Loc.T("Готово ✓", "Copied ✓");
                        System.Windows.Threading.DispatcherTimer t = new System.Windows.Threading.DispatcherTimer();
                        t.Interval = TimeSpan.FromSeconds(1.5);
                        t.Tick += delegate
                        {
                            t.Stop();
                            copyBtn.Content = Loc.T("Копировать", "Copy");
                        };
                        t.Start();
                    }
                    catch { }
                };
                Grid.SetColumn(copyBtn, 2);
                g.Children.Add(copyBtn);

                sp.Children.Add(g);
            }

            card.Child = sp;
            return card;
        }

        private static Button MakeWalletCopyButton(string text, Palette pal, bool pill)
        {
            Button btn = new Button();
            btn.Content = text;
            btn.FontFamily = Theme.UiFont;
            btn.FontSize = 10.8;
            btn.Foreground = Theme.FreezeBrush(pal.ValueText);
            btn.Background = Theme.FreezeBrush(pal.ButtonBg);
            btn.BorderThickness = new Thickness(0);
            btn.Padding = pill ? new Thickness(10, 5, 10, 5) : new Thickness(8, 3, 8, 3);
            btn.Cursor = Cursors.Hand;

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;

            Trigger tr = new Trigger { Property = Button.IsMouseOverProperty, Value = true };
            tr.Setters.Add(new Setter(Border.BackgroundProperty, Theme.FreezeBrush(pal.ButtonHoverBg), "bd"));
            tpl.Triggers.Add(tr);

            btn.Template = tpl;
            return btn;
        }
    }
}
