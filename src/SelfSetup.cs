using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.ServiceProcess;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace TempTray
{
    public static class SelfSetup
    {
        public static string GetInstallDir()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "TempTray");
        }

        public static string GetInstalledExePath()
        {
            return Path.Combine(GetInstallDir(), "TempTray.exe");
        }

        public static bool IsRunningFromInstallDir()
        {
            try
            {
                string curExe = Path.GetFullPath(Process.GetCurrentProcess().MainModule.FileName).TrimEnd('\\');
                string instExe = Path.GetFullPath(GetInstalledExePath()).TrimEnd('\\');
                return string.Equals(curExe, instExe, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        public static byte[] LoadEmbeddedResource(string resourceName)
        {
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream(resourceName))
                {
                    if (s == null) return null;
                    using (MemoryStream ms = new MemoryStream())
                    {
                        s.CopyTo(ms);
                        return ms.ToArray();
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        public static bool NeedsSelfInstall()
        {
            return !IsRunningFromInstallDir();
        }

        public static bool TryRelaunchForSetup()
        {
            try
            {
                string exe = Process.GetCurrentProcess().MainModule.FileName;
                ProcessStartInfo psi = new ProcessStartInfo(exe, "--setup");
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

        public static int RunElevatedSetupGui()
        {
            return RunElevatedSetupGui(false);
        }

        public static int RunElevatedSetupGui(bool autoConfirm)
        {
            bool pawnMissing = !IsPawnIoPresent();
            bool doAutostart = true;
            bool doInstallPawnIo = pawnMissing;

            if (!autoConfirm)
            {
                // Transparent confirmation dialog so users clearly see every setup step before anything happens
                bool accepted = ShowSetupConsentDialog(pawnMissing, out doAutostart, out doInstallPawnIo);
                if (!accepted)
                    return 0;
            }

            bool needsReboot = false;
            bool pawnInstallFailed = false;
            string setupError = null;

            Window win = new Window();
            win.Title = Loc.T("Установка TempTray", "TempTray Setup");
            win.Width = 368;
            win.Height = 148;
            win.WindowStyle = WindowStyle.None;
            win.AllowsTransparency = true;
            win.Background = Brushes.Transparent;
            win.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            win.ResizeMode = ResizeMode.NoResize;
            win.Topmost = true;
            win.ShowInTaskbar = true;

            Border outer = MakeDialogOuter();
            StackPanel sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };

            TextBlock title = new TextBlock
            {
                Text = Loc.T("TempTray — установка", "TempTray — Setup"),
                FontFamily = Theme.DisplayFont,
                FontSize = 14.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(Color.FromRgb(0xF3, 0xF4, 0xF6)),
                Margin = new Thickness(0, 0, 0, 6)
            };
            sp.Children.Add(title);

            TextBlock status = new TextBlock
            {
                Text = Loc.T("Подготовка…", "Preparing…"),
                FontFamily = Theme.UiFont,
                FontSize = 12.0,
                Foreground = Theme.FreezeBrush(Color.FromRgb(0xA6, 0xAD, 0xBA)),
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 0, 12)
            };
            sp.Children.Add(status);

            ProgressBar bar = new ProgressBar
            {
                Height = 4,
                IsIndeterminate = true,
                BorderThickness = new Thickness(0),
                Background = Theme.FreezeBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)),
                Foreground = Theme.FreezeBrush(Color.FromRgb(0x38, 0xBD, 0xF8))
            };
            sp.Children.Add(bar);

            outer.Child = sp;
            win.Content = outer;

            Action<string> setStatus = delegate(string msg)
            {
                win.Dispatcher.BeginInvoke(new Action(delegate
                {
                    status.Text = msg;
                }));
            };

            bool launchedInstalled = false;

            win.Loaded += delegate
            {
                Thread worker = new Thread(delegate()
                {
                    try
                    {
                        string installDir = GetInstallDir();
                        string destExe = GetInstalledExePath();
                        string srcExe = Process.GetCurrentProcess().MainModule.FileName;
                        int myPid = Process.GetCurrentProcess().Id;

                        setStatus(Loc.T("Остановка предыдущей версии…", "Stopping previous version…"));
                        StopOtherInstances(myPid);

                        setStatus(Loc.T("Копирование в Program Files…", "Copying to Program Files…"));
                        if (!Directory.Exists(installDir))
                            Directory.CreateDirectory(installDir);

                        if (!string.Equals(
                            Path.GetFullPath(srcExe).TrimEnd('\\'),
                            Path.GetFullPath(destExe).TrimEnd('\\'),
                            StringComparison.OrdinalIgnoreCase))
                        {
                            File.Copy(srcExe, destExe, true);
                        }

                        byte[] msrBlob = LoadEmbeddedResource("TempTray.IntelMSR.bin");
                        if (msrBlob != null && msrBlob.Length > 0)
                            File.WriteAllBytes(Path.Combine(installDir, "IntelMSR.bin"), msrBlob);

                        byte[] amdBlob = LoadEmbeddedResource("TempTray.AMDFamily17.bin");
                        if (amdBlob != null && amdBlob.Length > 0)
                            File.WriteAllBytes(Path.Combine(installDir, "AMDFamily17.bin"), amdBlob);

                        byte[] amd10Blob = LoadEmbeddedResource("TempTray.AMDFamily10.bin");
                        if (amd10Blob != null && amd10Blob.Length > 0)
                            File.WriteAllBytes(Path.Combine(installDir, "AMDFamily10.bin"), amd10Blob);

                        byte[] copying = LoadEmbeddedResource("TempTray.COPYING");
                        if (copying != null && copying.Length > 0)
                            File.WriteAllBytes(Path.Combine(installDir, "COPYING"), copying);

                        if (doInstallPawnIo)
                        {
                            setStatus(Loc.T("Проверка драйвера датчиков PawnIO…", "Checking PawnIO sensor driver…"));
                            EnsurePawnIoInstalled(setStatus, out needsReboot);
                            if (!IsPawnIoPresent() && !needsReboot)
                                pawnInstallFailed = true;
                        }
                        else if (IsPawnIoPresent())
                        {
                            TryStartPawnIoService();
                        }

                        setStatus(Loc.T("Настройка автозапуска…", "Configuring autostart…"));
                        string taskErr;
                        bool taskOk = TaskbarInterop.RegisterAutostartTaskElevated(destExe, out taskErr);
                        string runErr;
                        TaskbarInterop.SetRunEntryEnabled(destExe, doAutostart, out runErr);

                        setStatus(Loc.T("Создание ярлыка и записи в «Приложения»…", "Creating Start Menu shortcut & uninstall entry…"));
                        CreateStartMenuShortcut(destExe, installDir);
                        RegisterUninstallEntry(destExe, installDir);

                        setStatus(Loc.T("Запуск TempTray…", "Starting TempTray…"));
                        if (taskOk && TaskbarInterop.RunAutostartTask())
                        {
                            launchedInstalled = true;
                        }
                        else
                        {
                            ProcessStartInfo startInstalled = new ProcessStartInfo(destExe);
                            startInstalled.WorkingDirectory = installDir;
                            startInstalled.UseShellExecute = true;
                            Process.Start(startInstalled);
                            launchedInstalled = true;
                        }

                        Thread.Sleep(350);
                    }
                    catch (Exception ex)
                    {
                        setupError = ex.Message;
                    }
                    finally
                    {
                        win.Dispatcher.BeginInvoke(new Action(delegate
                        {
                            win.Close();
                        }));
                    }
                });
                worker.IsBackground = true;
                worker.Start();
            };

            win.ShowDialog();

            if (!string.IsNullOrEmpty(setupError))
            {
                MessageBox.Show(
                    Loc.T("Не удалось завершить установку TempTray:\n\n", "Failed to complete TempTray setup:\n\n") + setupError,
                    "TempTray",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return 1;
            }

            if (needsReboot)
            {
                MessageBox.Show(
                    Loc.T(
                        "TempTray установлен и уже показывает температуру видеокарты.\n\nДля активации драйвера PawnIO (точная температура процессора) один раз перезагрузите ПК.",
                        "TempTray is installed and already shows GPU temperature.\n\nPlease reboot once to activate the PawnIO driver for CPU temperatures."),
                    "TempTray",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            else if (pawnInstallFailed)
            {
                MessageBoxResult r = MessageBox.Show(
                    Loc.T(
                        "TempTray установлен, но автоматически установить драйвер PawnIO не удалось.\n\nБез PawnIO будет показываться только видеокарта. Открыть официальный сайт pawnio.eu для ручной установки?",
                        "TempTray is installed, but the PawnIO driver could not be installed automatically.\n\nWithout PawnIO only GPU temperature is shown. Open pawnio.eu to install it manually?"),
                    "TempTray",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);
                if (r == MessageBoxResult.Yes)
                {
                    try { Process.Start(new ProcessStartInfo("https://pawnio.eu/") { UseShellExecute = true }); } catch { }
                }
            }

            return launchedInstalled ? 0 : 1;
        }

        private static bool ShowSetupConsentDialog(bool pawnMissing, out bool doAutostart, out bool doInstallPawnIo)
        {
            doAutostart = true;
            doInstallPawnIo = pawnMissing;
            bool accepted = false;

            Window dlg = new Window();
            dlg.Title = Loc.T("Установка TempTray", "TempTray Setup");
            dlg.Width = 420;
            dlg.SizeToContent = SizeToContent.Height;
            dlg.WindowStyle = WindowStyle.None;
            dlg.AllowsTransparency = true;
            dlg.Background = Brushes.Transparent;
            dlg.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            dlg.ResizeMode = ResizeMode.NoResize;
            dlg.Topmost = true;

            Border outer = MakeDialogOuter();
            StackPanel sp = new StackPanel();

            TextBlock title = new TextBlock
            {
                Text = Loc.T("Установка TempTray v1.0.1", "TempTray v1.0.1 Setup"),
                FontFamily = Theme.DisplayFont,
                FontSize = 15.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(Color.FromRgb(0xF3, 0xF4, 0xF6)),
                Margin = new Thickness(0, 0, 0, 6)
            };
            sp.Children.Add(title);

            TextBlock desc = new TextBlock
            {
                Text = Loc.T(
                    "Программа установится в C:\\Program Files\\TempTray\\, появится в меню «Пуск» и в «Установленных приложениях» Windows. После этого файл из «Загрузок» можно смело удалить.",
                    "Installs to C:\\Program Files\\TempTray\\, adds a Start Menu shortcut and Apps & Features entry. You can safely delete the downloaded file afterwards."),
                FontFamily = Theme.UiFont,
                FontSize = 12.0,
                TextWrapping = TextWrapping.Wrap,
                Foreground = Theme.FreezeBrush(Color.FromRgb(0xB4, 0xBA, 0xC6)),
                Margin = new Thickness(0, 0, 0, 12)
            };
            sp.Children.Add(desc);

            CheckBox cbAuto = new CheckBox
            {
                Content = Loc.T("Запускать при входе в Windows (Планировщик заданий)", "Launch at Windows login (Task Scheduler)"),
                IsChecked = true,
                FontFamily = Theme.UiFont,
                FontSize = 12.0,
                Foreground = Theme.FreezeBrush(Color.FromRgb(0xE5, 0xE7, 0xEB)),
                Margin = new Thickness(0, 0, 0, 8)
            };
            sp.Children.Add(cbAuto);

            CheckBox cbPawn = null;
            if (pawnMissing)
            {
                cbPawn = new CheckBox
                {
                    Content = Loc.T("Установить официальный драйвер PawnIO (pawnio.eu) для CPU", "Install official PawnIO driver (pawnio.eu) for CPU temps"),
                    IsChecked = true,
                    FontFamily = Theme.UiFont,
                    FontSize = 12.0,
                    Foreground = Theme.FreezeBrush(Color.FromRgb(0xE5, 0xE7, 0xEB)),
                    Margin = new Thickness(0, 0, 0, 8)
                };
                sp.Children.Add(cbPawn);
            }

            TextBlock note = new TextBlock
            {
                Text = Loc.T("Исходный код открыт: github.com/MagInIimo/TempTray", "Open source: github.com/MagInIimo/TempTray"),
                FontFamily = Theme.UiFont,
                FontSize = 10.5,
                Foreground = Theme.FreezeBrush(Color.FromRgb(0x8B, 0x92, 0xA0)),
                Margin = new Thickness(0, 2, 0, 14)
            };
            sp.Children.Add(note);

            Grid btns = new Grid();
            btns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            btns.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            btns.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Button cancelBtn = MakeDialogButton(Loc.T("Отмена", "Cancel"), false);
            cancelBtn.Margin = new Thickness(0, 0, 8, 0);
            cancelBtn.Click += delegate { dlg.Close(); };
            Grid.SetColumn(cancelBtn, 1);
            btns.Children.Add(cancelBtn);

            Button okBtn = MakeDialogButton(Loc.T("Установить", "Install"), true);
            okBtn.Click += delegate
            {
                accepted = true;
                dlg.Close();
            };
            Grid.SetColumn(okBtn, 2);
            btns.Children.Add(okBtn);

            sp.Children.Add(btns);
            outer.Child = sp;
            dlg.Content = outer;

            dlg.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    try { dlg.DragMove(); } catch { }
                }
            };

            dlg.ShowDialog();

            doAutostart = (cbAuto.IsChecked == true);
            doInstallPawnIo = (cbPawn != null && cbPawn.IsChecked == true);
            return accepted;
        }

        private static Border MakeDialogOuter()
        {
            Border outer = new Border();
            outer.Margin = new Thickness(12);
            outer.CornerRadius = new CornerRadius(12);
            outer.Background = Theme.FreezeBrush(Color.FromRgb(0x1C, 0x1F, 0x26));
            outer.BorderBrush = Theme.FreezeBrush(Color.FromArgb(0x36, 0xFF, 0xFF, 0xFF));
            outer.BorderThickness = new Thickness(1);
            outer.Padding = new Thickness(18, 16, 18, 16);
            DropShadowEffect sh = new DropShadowEffect();
            sh.BlurRadius = 18;
            sh.ShadowDepth = 4;
            sh.Opacity = 0.55;
            sh.Color = Colors.Black;
            outer.Effect = sh;
            return outer;
        }

        private static Button MakeDialogButton(string text, bool accent)
        {
            Color bg = accent ? Color.FromRgb(0x02, 0x84, 0xC7) : Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF);
            Color hover = accent ? Color.FromRgb(0x03, 0x98, 0xE2) : Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF);

            Button btn = new Button();
            btn.Content = text;
            btn.FontFamily = Theme.UiFont;
            btn.FontSize = 12.0;
            btn.FontWeight = accent ? FontWeights.SemiBold : FontWeights.Normal;
            btn.Foreground = Theme.FreezeBrush(Color.FromRgb(0xF3, 0xF4, 0xF6));
            btn.Background = Theme.FreezeBrush(bg);
            btn.BorderThickness = new Thickness(0);
            btn.Padding = new Thickness(16, 7, 16, 7);
            btn.Cursor = Cursors.Hand;

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "bd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;

            Trigger tr = new Trigger { Property = Button.IsMouseOverProperty, Value = true };
            tr.Setters.Add(new Setter(Border.BackgroundProperty, Theme.FreezeBrush(hover), "bd"));
            tpl.Triggers.Add(tr);

            btn.Template = tpl;
            return btn;
        }

        private static void StopOtherInstances(int myPid)
        {
            try
            {
                EventWaitHandle ev;
                if (EventWaitHandle.TryOpenExisting("Global\\TempTray_ExitSignal_v1", out ev))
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

            Thread.Sleep(450);

            try
            {
                Process[] procs = Process.GetProcessesByName("TempTray");
                for (int i = 0; i < procs.Length; i++)
                {
                    try
                    {
                        if (procs[i].Id != myPid)
                        {
                            procs[i].Kill();
                            procs[i].WaitForExit(2000);
                        }
                    }
                    catch { }
                    finally
                    {
                        procs[i].Dispose();
                    }
                }
            }
            catch { }
            Thread.Sleep(250);
        }

        public static bool IsPawnIoPresent()
        {
            // Require BOTH PawnIOLib.dll AND a healthy (non-deleted, non-disabled, existing .sys) PawnIO kernel service.
            // Checking with OR previously tricked setup into skipping PawnIO reinstall if a stale file/service remained!
            string dll = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"PawnIO\PawnIOLib.dll");
            if (!File.Exists(dll))
                return false;

            try
            {
                using (Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                    @"SYSTEM\CurrentControlSet\Services\PawnIO"))
                {
                    if (key == null)
                        return false;

                    object delFlag = key.GetValue("DeleteFlag");
                    if (delFlag != null && Convert.ToInt32(delFlag) != 0)
                        return false;

                    object startVal = key.GetValue("Start");
                    if (startVal != null && Convert.ToInt32(startVal) == 4) // SERVICE_DISABLED
                        return false;

                    string imgPath = key.GetValue("ImagePath") as string;
                    if (string.IsNullOrWhiteSpace(imgPath))
                        return false;

                    string resolved = imgPath.Trim().Trim('"');
                    if (resolved.StartsWith(@"\??\", StringComparison.Ordinal))
                        resolved = resolved.Substring(4);
                    else if (resolved.StartsWith(@"\SystemRoot\", StringComparison.OrdinalIgnoreCase))
                        resolved = Path.Combine(
                            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                            resolved.Substring(12));
                    else if (!Path.IsPathRooted(resolved))
                        resolved = Path.Combine(
                            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                            resolved);

                    if (!File.Exists(resolved))
                        return false;
                }

                using (ServiceController sc = new ServiceController("PawnIO"))
                {
                    ServiceControllerStatus st = sc.Status;
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        private static void TryStartPawnIoService()
        {
            try
            {
                using (ServiceController sc = new ServiceController("PawnIO"))
                {
                    if (sc.Status == ServiceControllerStatus.Stopped ||
                        sc.Status == ServiceControllerStatus.StopPending)
                    {
                        sc.Start();
                        sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(5));
                    }
                }
            }
            catch { }
        }

        private static void EnsurePawnIoInstalled(Action<string> setStatus, out bool needsReboot)
        {
            needsReboot = false;
            if (IsPawnIoPresent())
            {
                TryStartPawnIoService();
                return;
            }

            // Try winget first (official trusted Windows Package Manager source)
            bool installed = false;
            try
            {
                setStatus(Loc.T("Установка PawnIO через winget…", "Installing PawnIO via winget…"));
                ProcessStartInfo psi = new ProcessStartInfo(
                    "winget.exe",
                    "install -e --id namazso.PawnIO --accept-package-agreements --accept-source-agreements");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                using (Process p = Process.Start(psi))
                {
                    if (p != null)
                    {
                        p.WaitForExit(120000);
                        // Verify PawnIO actually exists afterwards — winget can return 0 when cache is stale!
                        if (IsPawnIoPresent())
                            installed = true;
                        else if (p.ExitCode == 3010)
                        {
                            installed = true;
                            needsReboot = true;
                        }
                    }
                }
            }
            catch { }

            // Fallback: official PawnIO installer directly from GitHub release
            if (!installed && !IsPawnIoPresent())
            {
                string tempSetup = Path.Combine(Path.GetTempPath(), "PawnIO_setup_" + Guid.NewGuid().ToString("N") + ".exe");
                try
                {
                    setStatus(Loc.T("Скачивание PawnIO с github.com/namazso/PawnIO.Setup…", "Downloading PawnIO from GitHub…"));
                    ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)12288;
                    using (WebClient wc = new WebClient())
                    {
                        wc.Headers.Add("User-Agent", "TempTray/1.0.1");
                        wc.DownloadFile("https://github.com/namazso/PawnIO.Setup/releases/latest/download/PawnIO_setup.exe", tempSetup);
                    }

                    if (File.Exists(tempSetup) && new FileInfo(tempSetup).Length > 100 * 1024)
                    {
                        setStatus(Loc.T("Установка драйвера PawnIO…", "Installing PawnIO driver…"));
                        ProcessStartInfo psi = new ProcessStartInfo(tempSetup, "-install -silent");
                        psi.UseShellExecute = false;
                        psi.CreateNoWindow = true;
                        using (Process p = Process.Start(psi))
                        {
                            if (p != null)
                            {
                                p.WaitForExit(120000);
                                if (IsPawnIoPresent()) installed = true;
                                else if (p.ExitCode == 3010) { installed = true; needsReboot = true; }
                            }
                        }
                    }
                }
                catch { }
                finally
                {
                    try { if (File.Exists(tempSetup)) File.Delete(tempSetup); } catch { }
                }
            }

            if (IsPawnIoPresent())
                TryStartPawnIoService();
        }

        private static string GetStartMenuShortcutPath()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
                "TempTray.lnk");
        }

        private const string UninstallRegPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\TempTray";

        private static void CreateStartMenuShortcut(string exePath, string workDir)
        {
            try
            {
                string lnkPath = GetStartMenuShortcutPath();
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return;
                object shell = Activator.CreateInstance(shellType);
                object shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                Type scType = shortcut.GetType();
                scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { exePath });
                scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { workDir });
                scType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { "Виджет температуры CPU и GPU в панели задач" });
                scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { exePath + ",0" });
                scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
            }
            catch
            {
            }
        }

        private static void RegisterUninstallEntry(string exePath, string installDir)
        {
            try
            {
                using (Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.LocalMachine.CreateSubKey(UninstallRegPath))
                {
                    if (key == null) return;
                    key.SetValue("DisplayName", "TempTray");
                    key.SetValue("DisplayVersion", "1.0.1");
                    key.SetValue("Publisher", "MagInIimo");
                    key.SetValue("DisplayIcon", exePath + ",0");
                    key.SetValue("InstallLocation", installDir);
                    key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
                    key.SetValue("UninstallString", "\"" + exePath + "\" --uninstall");
                    key.SetValue("URLInfoAbout", "https://github.com/MagInIimo/TempTray");
                    key.SetValue("HelpLink", "https://github.com/MagInIimo/TempTray");
                    key.SetValue("NoModify", 1, Microsoft.Win32.RegistryValueKind.DWord);
                    key.SetValue("NoRepair", 1, Microsoft.Win32.RegistryValueKind.DWord);
                    try
                    {
                        long kb = Math.Max(200, new FileInfo(exePath).Length / 1024 + 20);
                        key.SetValue("EstimatedSize", (int)kb, Microsoft.Win32.RegistryValueKind.DWord);
                    }
                    catch { }
                }
            }
            catch
            {
            }
        }

        private static void RemoveShortcutAndUninstallEntry()
        {
            try
            {
                string lnk = GetStartMenuShortcutPath();
                if (File.Exists(lnk)) File.Delete(lnk);
            }
            catch { }
            try
            {
                Microsoft.Win32.Registry.LocalMachine.DeleteSubKeyTree(UninstallRegPath, false);
            }
            catch { }
        }

        private static bool ShowUninstallConfirmDialog()
        {
            bool confirmed = false;

            Window dlg = new Window();
            dlg.Title = Loc.T("Удаление TempTray", "Uninstall TempTray");
            dlg.Width = 400;
            dlg.SizeToContent = SizeToContent.Height;
            dlg.WindowStyle = WindowStyle.None;
            dlg.AllowsTransparency = true;
            dlg.Background = Brushes.Transparent;
            dlg.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            dlg.ResizeMode = ResizeMode.NoResize;
            dlg.Topmost = true;
            dlg.ShowInTaskbar = true;

            Border outer = MakeDialogOuter();
            StackPanel sp = new StackPanel();

            sp.Children.Add(new TextBlock
            {
                Text = Loc.T("Удалить TempTray?", "Uninstall TempTray?"),
                FontFamily = Theme.DisplayFont,
                FontSize = 15.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(Color.FromRgb(0xF3, 0xF4, 0xF6)),
                Margin = new Thickness(0, 0, 0, 6)
            });

            sp.Children.Add(new TextBlock
            {
                Text = Loc.T(
                    "TempTray будет удалён из Program Files, меню «Пуск», «Установленных приложений» и автозапуска.\n\nОбщий драйвер PawnIO останется, так как его могут использовать другие программы.",
                    "TempTray will be removed from Program Files, Start Menu, Installed apps, and startup.\n\nThe shared PawnIO driver will remain installed for other apps."),
                FontFamily = Theme.UiFont,
                FontSize = 12.0,
                TextWrapping = TextWrapping.Wrap,
                Foreground = Theme.FreezeBrush(Color.FromRgb(0xB4, 0xBA, 0xC6)),
                Margin = new Thickness(0, 0, 0, 14)
            });

            Grid btns = new Grid();
            btns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            btns.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            btns.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Button cancelBtn = MakeDialogButton(Loc.T("Отмена", "Cancel"), false);
            cancelBtn.Margin = new Thickness(0, 0, 8, 0);
            cancelBtn.Click += delegate { dlg.Close(); };
            Grid.SetColumn(cancelBtn, 1);
            btns.Children.Add(cancelBtn);

            Button okBtn = MakeDialogButton(Loc.T("Удалить", "Uninstall"), true);
            okBtn.Background = Theme.FreezeBrush(Color.FromRgb(0xDC, 0x26, 0x26));
            okBtn.Click += delegate
            {
                confirmed = true;
                dlg.Close();
            };
            Grid.SetColumn(okBtn, 2);
            btns.Children.Add(okBtn);

            sp.Children.Add(btns);
            outer.Child = sp;
            dlg.Content = outer;
            dlg.Loaded += delegate { dlg.Activate(); };
            dlg.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) dlg.Close();
            };
            dlg.ShowDialog();
            return confirmed;
        }

        public static void UninstallAndExit(Action shutdownCallback)
        {
            if (!ShowUninstallConfirmDialog()) return;

            StopOtherInstances(Process.GetCurrentProcess().Id);

            string err;
            TaskbarInterop.DeleteAutostartTaskElevated(out err);
            TaskbarInterop.RemoveStartupRegistryEntries();
            RemoveShortcutAndUninstallEntry();

            string installDir = GetInstallDir();
            try
            {
                // Run from System32 so cmd.exe doesn't lock C:\Program Files\TempTray while deleting it
                string cmdArgs = "/c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"" + installDir + "\"";
                ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", cmdArgs);
                psi.WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                Process.Start(psi);
            }
            catch { }

            if (shutdownCallback != null) shutdownCallback();
        }
    }

    public static class UpdateChecker
    {
        public const string LatestReleasePageUrl = "https://github.com/MagInIimo/TempTray/releases/latest";

        public static string GetCurrentVersionString()
        {
            try
            {
                Version v = Assembly.GetExecutingAssembly().GetName().Version;
                if (v != null)
                    return v.Major + "." + v.Minor + "." + Math.Max(0, v.Build);
            }
            catch { }
            return "1.0.1";
        }

        public static bool TryCheckLatest(out string latestTag, out string releaseUrl)
        {
            latestTag = null;
            releaseUrl = LatestReleasePageUrl;
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)12288;
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(LatestReleasePageUrl);
                req.Method = "HEAD";
                req.AllowAutoRedirect = false;
                req.Timeout = 8000;
                req.ReadWriteTimeout = 8000;
                req.UserAgent = "TempTray/" + GetCurrentVersionString();

                string location = null;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    if ((int)resp.StatusCode >= 300 && (int)resp.StatusCode < 400)
                        location = resp.Headers["Location"];
                }

                if (string.IsNullOrEmpty(location))
                    return false;

                int idx = location.LastIndexOf("/tag/", StringComparison.OrdinalIgnoreCase);
                if (idx < 0)
                    return false;

                string tag = location.Substring(idx + 5).Trim().TrimEnd('/');
                if (string.IsNullOrEmpty(tag))
                    return false;

                string cleaned = (tag.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? tag.Substring(1) : tag).Trim();
                int dash = cleaned.IndexOf('-');
                if (dash >= 0) return false; // ignore pre-releases

                Version remoteVer;
                if (!Version.TryParse(cleaned, out remoteVer))
                    return false;

                Version curVer = Assembly.GetExecutingAssembly().GetName().Version;
                if (curVer == null)
                    return false;

                Version normRemote = new Version(remoteVer.Major, remoteVer.Minor, Math.Max(0, remoteVer.Build), Math.Max(0, remoteVer.Revision));
                Version normCur = new Version(curVer.Major, curVer.Minor, Math.Max(0, curVer.Build), Math.Max(0, curVer.Revision));
                if (normRemote > normCur)
                {
                    latestTag = tag.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? tag : ("v" + cleaned);
                    // Always open the permanent /releases/latest URL so deleting an old tag never causes a 404.
                    releaseUrl = LatestReleasePageUrl;
                    return true;
                }
            }
            catch
            {
            }
            return false;
        }
    }
}
