using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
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
            bool doInstallPawnIo = false;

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
            doInstallPawnIo = false;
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
                Text = string.Format(Loc.T("Установка TempTray v{0}", "TempTray v{0} Setup"), UpdateChecker.GetCurrentVersionString()),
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
                    IsChecked = false,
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
            var installed = new List<Process>();
            string expected = Path.GetFullPath(GetInstalledExePath());
            int mySession = Process.GetCurrentProcess().SessionId;
            try
            {
                foreach (Process proc in Process.GetProcessesByName("TempTray"))
                {
                    bool keep = false;
                    try
                    {
                        keep = proc.Id != myPid && proc.SessionId == mySession &&
                            string.Equals(Path.GetFullPath(proc.MainModule.FileName), expected, StringComparison.OrdinalIgnoreCase);
                        if (keep) installed.Add(proc);
                    }
                    catch { }
                    finally { if (!keep) proc.Dispose(); }
                }
                if (installed.Count == 0) return;
                foreach (string name in new[] { "Global\\TempTray_ExitSignal_v1", "Local\\TempTray_ExitSignal_v1" })
                {
                    EventWaitHandle exit;
                    if (EventWaitHandle.TryOpenExisting(name, out exit)) using (exit) exit.Set();
                }
                foreach (Process proc in installed)
                    if (!proc.WaitForExit(6000)) throw new IOException("TempTray is still running. Close it and retry.");
            }
            finally { foreach (Process proc in installed) proc.Dispose(); }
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
            try
            {
                setStatus(Loc.T("Установка PawnIO через winget…", "Installing PawnIO via winget…"));
                ProcessStartInfo psi = new ProcessStartInfo(
                    "winget.exe",
                    "install -e --id namazso.PawnIO --source winget --accept-package-agreements --accept-source-agreements");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                using (Process p = Process.Start(psi))
                {
                    if (p != null)
                    {
                        if (p.WaitForExit(120000) && !IsPawnIoPresent() && p.ExitCode == 3010)
                        {
                            needsReboot = true;
                        }
                    }
                }
            }
            catch { }

            // Do not execute an unverified setup from the user's temporary directory as administrator.
            // Explicit opt-in still uses the fixed winget package; the setup dialog offers the vendor page on failure.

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
                    key.SetValue("DisplayVersion", UpdateChecker.GetCurrentVersionString());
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

        public static int RunSilentUpdate(string[] args)
        {
            // Only a handoff from the installed, already elevated app is accepted. No task/driver
            // changes, no process termination, and no new elevation request in the updater.
            if (!HardwareMonitor.CheckIsElevated() || args == null || args.Length != 6) return 1;
            string token = args[1], expectedHash = args[4], tag = args[5];
            Guid updateId;
            int parentId;
            long parentStarted;
            Version expectedVersion;
            if (!Guid.TryParseExact(token, "N", out updateId) || !int.TryParse(args[2], out parentId) ||
                !long.TryParse(args[3], NumberStyles.None, CultureInfo.InvariantCulture, out parentStarted) ||
                !UpdateChecker.IsSha256(expectedHash) || !UpdateChecker.TryReleaseTag(tag, out expectedVersion)) return 1;
            string installDir = GetInstallDir(), dest = GetInstalledExePath();
            string current = Process.GetCurrentProcess().MainModule.FileName;
            string stage = UpdateChecker.StagePath(token), ready = UpdateChecker.ReadyPath(token);
            string replacement = Path.Combine(installDir, "TempTray-replacement-" + token + ".new");
            string backup = Path.Combine(installDir, "TempTray-backup-" + token + ".exe");
            string failed = Path.Combine(installDir, "TempTray-failed-" + token + ".exe");
            bool replaced = false, started = false, parentExited = false, createdReady = false, createdReplacement = false;
            string previousHash = null;
            try
            {
                if (!UpdateChecker.ProtectedInstall() || !UpdateChecker.SamePath(current, stage) ||
                    !UpdateChecker.ProtectedFile(stage) || !UpdateChecker.HasHash(stage, expectedHash) ||
                    !UpdateChecker.HasVersionMetadata(stage, expectedVersion) || !UpdateChecker.IsNewerFile(stage, dest)) return 1;
                using (Process parent = Process.GetProcessById(parentId))
                {
                    if (parentId == Process.GetCurrentProcess().Id || parent.SessionId != Process.GetCurrentProcess().SessionId ||
                        parent.StartTime.ToUniversalTime().Ticks != parentStarted || !UpdateChecker.SamePath(parent.MainModule.FileName, dest) || parent.HasExited) return 1;
                    // The running parent only exits after this protected acknowledgement has been written.
                    using (var marker = new FileStream(ready, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
                    {
                        createdReady = true;
                        byte[] bytes = Encoding.ASCII.GetBytes(token); marker.Write(bytes, 0, bytes.Length); marker.Flush(true);
                    }
                    if (!parent.WaitForExit(20000)) return 1; // leave the installed executable intact
                    parentExited = true;
                }
                if (!UpdateChecker.ProtectedInstall() || !UpdateChecker.HasHash(stage, expectedHash) ||
                    !UpdateChecker.IsNewerFile(stage, dest) || File.Exists(replacement) || File.Exists(backup)) throw new IOException("Update files changed before replacement.");
                previousHash = UpdateChecker.ReadHash(dest);
                if (!UpdateChecker.IsSha256(previousHash)) throw new IOException("Could not verify the previous installation.");
                using (var source = new FileStream(stage, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var output = new FileStream(replacement, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                { createdReplacement = true; source.CopyTo(output); output.Flush(true); }
                if (!UpdateChecker.ProtectedFile(replacement) || !UpdateChecker.HasHash(replacement, expectedHash)) throw new IOException("Staged update failed verification.");
                // Replace in one filesystem operation on the installation volume, retaining old known-good EXE.
                File.Replace(replacement, dest, backup, false);
                replaced = true;
                if (!UpdateChecker.HasHash(dest, expectedHash)) throw new IOException("Installed update verification failed.");
                using (Process child = Process.Start(new ProcessStartInfo(dest) { WorkingDirectory = installDir, UseShellExecute = false }))
                {
                    if (child == null || child.WaitForExit(3000)) throw new IOException("Updated TempTray did not stay running.");
                    started = true;
                }
                // Do not recreate tasks, shortcuts, driver modules or startup settings during an update.
                try
                {
                    using (Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(UninstallRegPath, true))
                        if (key != null) key.SetValue("DisplayVersion", expectedVersion.ToString(3));
                }
                catch { }
                return 0;
            }
            catch
            {
                // Restore only the exact old installation from this transaction, never kill a process
                // and never touch other files. If rollback cannot be done, keep the backup available.
                bool rolledBack = !replaced && (previousHash == null || UpdateChecker.HasHash(dest, previousHash));
                if (!started && previousHash != null)
                {
                    try
                    {
                        // ReplaceFile can report an error after moving its backup. Check actual hashes
                        // and recover only the exact old file owned by this transaction.
                        if (UpdateChecker.ProtectedFile(backup) && UpdateChecker.HasHash(backup, previousHash))
                        {
                            if (!File.Exists(dest)) File.Move(backup, dest);
                            else if (UpdateChecker.ProtectedFile(dest) && UpdateChecker.HasHash(dest, expectedHash))
                                File.Replace(backup, dest, failed, false);
                        }
                        rolledBack = UpdateChecker.ProtectedFile(dest) && UpdateChecker.HasHash(dest, previousHash);
                    }
                    catch { }
                }
                if (parentExited && rolledBack)
                {
                    try { using (Process previous = Process.Start(new ProcessStartInfo(dest) { WorkingDirectory = installDir, UseShellExecute = false })) { } }
                    catch { }
                }
                try
                {
                    MessageBox.Show(rolledBack
                        ? Loc.T("Обновление не установлено. Предыдущая версия сохранена.", "Update was not installed. The previous version was preserved.")
                        : Loc.T("Обновление не завершилось. Резервная копия сохранена в Program Files\\TempTray.", "Update did not complete. A backup remains in Program Files\\TempTray."),
                        "TempTray", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                catch { }
                return 1;
            }
            finally
            {
                if (createdReady) UpdateChecker.DeleteOwnFile(ready);
                if (createdReplacement) UpdateChecker.DeleteOwnFile(replacement);
                // This updater is itself the staged EXE. Windows can lock it until exit; retain it
                // rather than schedule elevated cmd.exe deletion or execute any downloaded script.
            }
        }
    }

    public sealed class VerifiedRelease
    {
        public string Tag, Sha256, DownloadUrl;
        public Version Version;
        public long Size;
    }

    public sealed class VerifiedUpdate
    {
        public VerifiedRelease Release;
        public string Token, StagedPath;
        public bool TrustedPublisher;
    }

    public static class UpdateChecker
    {
        public const string LatestReleasePageUrl = "https://github.com/MagInIimo/TempTray/releases/latest";
        private const string RepoReleaseRoot = "https://github.com/MagInIimo/TempTray/releases/";
        private const string ReleaseApiRoot = "https://api.github.com/repos/MagInIimo/TempTray/releases/tags/";
        private const long MinExeBytes = 100L * 1024, MaxExeBytes = 64L * 1024 * 1024;
        private static readonly string[] TrustedWriters = { "S-1-5-18", "S-1-5-32-544", "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464" };

        public static string GetCurrentVersionString()
        {
            Version v = Assembly.GetExecutingAssembly().GetName().Version;
            return v != null ? v.Major + "." + v.Minor + "." + Math.Max(0, v.Build) : "0.0.0";
        }

        internal static bool TryReleaseTag(string tag, out Version version)
        {
            version = null;
            if (string.IsNullOrEmpty(tag) || tag.Length > 20 || !System.Text.RegularExpressions.Regex.IsMatch(tag, @"\Av?[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)) return false;
            string text = tag.StartsWith("v", StringComparison.Ordinal) ? tag.Substring(1) : tag;
            Version parsed;
            if (!Version.TryParse(text, out parsed) || parsed.ToString(3) != text) return false;
            version = new Version(parsed.Major, parsed.Minor, parsed.Build, 0);
            return true;
        }

        internal static string ReleasePage(string tag)
        {
            Version unused;
            return TryReleaseTag(tag, out unused) ? RepoReleaseRoot + "tag/" + tag : LatestReleasePageUrl;
        }

        internal static bool TryReleaseRedirect(string location, out string tag)
        {
            tag = null;
            if (string.IsNullOrEmpty(location) || !location.StartsWith(RepoReleaseRoot + "tag/", StringComparison.Ordinal)) return false;
            string candidate = location.Substring((RepoReleaseRoot + "tag/").Length);
            Version unused;
            if (!TryReleaseTag(candidate, out unused) || !string.Equals(location, ReleasePage(candidate), StringComparison.Ordinal)) return false;
            tag = candidate;
            return true;
        }

        internal static bool IsSha256(string hash)
        {
            if (hash == null || hash.Length != 64) return false;
            foreach (char c in hash) if (!Uri.IsHexDigit(c)) return false;
            return true;
        }

        private static object Val(Dictionary<string, object> obj, string name)
        { object value; return obj != null && obj.TryGetValue(name, out value) ? value : null; }

        internal static bool TryParseReleaseMetadata(string json, string expectedTag, out VerifiedRelease release)
        {
            release = null;
            Version version;
            if (string.IsNullOrEmpty(json) || json.Length > 2 * 1024 * 1024 || !TryReleaseTag(expectedTag, out version)) return false;
            try
            {
                var obj = new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024 }.DeserializeObject(json) as Dictionary<string, object>;
                if (!Equals(Val(obj, "tag_name"), expectedTag) || !Equals(Val(obj, "draft"), false) || !Equals(Val(obj, "prerelease"), false)) return false;
                string expectedUrl = RepoReleaseRoot + "download/" + expectedTag + "/TempTray.exe";
                var assets = Val(obj, "assets") as System.Collections.IList;
                if (assets == null) return false;
                foreach (object item in assets)
                {
                    var asset = item as Dictionary<string, object>;
                    if (!Equals(Val(asset, "name"), "TempTray.exe")) continue;
                    if (release != null || !Equals(Val(asset, "state"), "uploaded") || !Equals(Val(asset, "browser_download_url"), expectedUrl)) { release = null; return false; }
                    string digest = Val(asset, "digest") as string;
                    long size;
                    if (digest == null || !digest.StartsWith("sha256:", StringComparison.Ordinal) || !IsSha256(digest.Substring(7)) ||
                        !long.TryParse(Convert.ToString(Val(asset, "size"), CultureInfo.InvariantCulture), NumberStyles.None, CultureInfo.InvariantCulture, out size) || size < MinExeBytes || size > MaxExeBytes)
                    { release = null; return false; }
                    release = new VerifiedRelease { Tag = expectedTag, Version = version, Sha256 = digest.Substring(7).ToLowerInvariant(), DownloadUrl = expectedUrl, Size = size };
                }
                return release != null;
            }
            catch { release = null; return false; }
        }

        private static HttpWebRequest Request(string url, string method)
        {
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)12288;
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = method;
            req.AllowAutoRedirect = false;
            req.Timeout = 12000;
            req.ReadWriteTimeout = 12000;
            req.UserAgent = "TempTray/" + GetCurrentVersionString();
            return req;
        }

        public static bool TryCheckLatest(out string latestTag, out string releaseUrl)
        {
            latestTag = null; releaseUrl = LatestReleasePageUrl;
            try
            {
                using (var response = (HttpWebResponse)Request(LatestReleasePageUrl, "HEAD").GetResponse())
                {
                    string tag;
                    Version version;
                    if ((int)response.StatusCode < 300 || (int)response.StatusCode >= 400 ||
                        !TryReleaseRedirect(response.Headers["Location"], out tag) || !TryReleaseTag(tag, out version) ||
                        version <= Assembly.GetExecutingAssembly().GetName().Version) return false;
                    latestTag = tag; releaseUrl = ReleasePage(tag); return true;
                }
            }
            catch { return false; }
        }

        private static string FetchMetadata(string tag)
        {
            var req = Request(ReleaseApiRoot + tag, "GET");
            req.Accept = "application/vnd.github+json";
            req.Headers["X-GitHub-Api-Version"] = "2022-11-28";
            using (var res = (HttpWebResponse)req.GetResponse())
            using (Stream stream = res.GetResponseStream())
            using (var buffer = new MemoryStream())
            {
                if (res.StatusCode != HttpStatusCode.OK || res.ContentLength > 2 * 1024 * 1024) return null;
                byte[] chunk = new byte[8192]; int n;
                while ((n = stream.Read(chunk, 0, chunk.Length)) > 0)
                {
                    if (buffer.Length + n > 2 * 1024 * 1024) return null;
                    buffer.Write(chunk, 0, n);
                }
                return new UTF8Encoding(false, true).GetString(buffer.ToArray());
            }
        }

        internal static bool IsAssetRedirect(Uri uri, string original)
        {
            if (uri == null || !uri.IsAbsoluteUri || uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Fragment)) return false;
            if (uri.AbsoluteUri == original) return true;
            string host = uri.Host.ToLowerInvariant();
            return host == "release-assets.githubusercontent.com" || host == "objects.githubusercontent.com" || host == "github-releases.githubusercontent.com";
        }

        private static void DownloadAsset(VerifiedRelease release, string destination)
        {
            string url = release.DownloadUrl;
            for (int i = 0; i < 5; i++)
            {
                if (!IsAssetRedirect(new Uri(url), release.DownloadUrl)) throw new IOException("Unexpected release download redirect.");
                using (var response = (HttpWebResponse)Request(url, "GET").GetResponse())
                {
                    int status = (int)response.StatusCode;
                    if (status >= 300 && status < 400)
                    {
                        string location = response.Headers["Location"];
                        Uri next;
                        if (!Uri.TryCreate(new Uri(url), location, out next) || !IsAssetRedirect(next, release.DownloadUrl)) throw new IOException("Unexpected release download redirect.");
                        url = next.AbsoluteUri; continue;
                    }
                    if (response.StatusCode != HttpStatusCode.OK || (response.ContentLength >= 0 && response.ContentLength != release.Size)) throw new IOException("Unexpected release asset size.");
                    using (Stream source = response.GetResponseStream())
                    using (FileStream output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        byte[] buf = new byte[32768]; int n; long total = 0;
                        while ((n = source.Read(buf, 0, buf.Length)) > 0)
                        {
                            total += n;
                            if (total > release.Size) throw new IOException("Release asset exceeds expected size.");
                            output.Write(buf, 0, n);
                        }
                        if (total != release.Size) throw new IOException("Release asset is incomplete.");
                        output.Flush(true);
                    }
                    return;
                }
            }
            throw new IOException("Too many release redirects.");
        }

        internal static bool SamePath(string a, string b)
        {
            try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        private static bool TrustedSid(string sid)
        {
            foreach (string known in TrustedWriters) if (sid == known) return true;
            return false;
        }

        private static bool ProtectedAcl(FileSystemSecurity acl)
        {
            if (!TrustedSid(acl.GetOwner(typeof(SecurityIdentifier)).Value)) return false;
            // Include generic write/all, modification, deletion, ACL and ownership rights. A
            // user-writable installation directory cannot safely stage elevated executable code.
            const uint write = 0x500D0156U;
            foreach (FileSystemAccessRule rule in acl.GetAccessRules(true, true, typeof(SecurityIdentifier)))
            {
                if (rule.AccessControlType != AccessControlType.Allow || (unchecked((uint)(int)rule.FileSystemRights) & write) == 0) continue;
                string sid = rule.IdentityReference.Value;
                if (TrustedSid(sid)) continue;
                if (sid == "S-1-3-0" && (rule.PropagationFlags & PropagationFlags.InheritOnly) != 0) continue;
                return false;
            }
            return true;
        }

        internal static bool ProtectedFile(string path)
        {
            try
            {
                return File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0 &&
                    ProtectedAcl(File.GetAccessControl(path, AccessControlSections.Owner | AccessControlSections.Access));
            }
            catch { return false; }
        }

        internal static bool ProtectedInstall()
        {
            try
            {
                string dir = SelfSetup.GetInstallDir(), root = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                return SamePath(Path.GetDirectoryName(dir), root) && Directory.Exists(dir) &&
                    (File.GetAttributes(root) & FileAttributes.ReparsePoint) == 0 && (File.GetAttributes(dir) & FileAttributes.ReparsePoint) == 0 &&
                    ProtectedAcl(Directory.GetAccessControl(root, AccessControlSections.Owner | AccessControlSections.Access)) &&
                    ProtectedAcl(Directory.GetAccessControl(dir, AccessControlSections.Owner | AccessControlSections.Access)) && ProtectedFile(SelfSetup.GetInstalledExePath());
            }
            catch { return false; }
        }

        internal static string StagePath(string token) { return Path.Combine(SelfSetup.GetInstallDir(), "TempTray-update-" + token + ".exe"); }
        internal static string ReadyPath(string token) { return Path.Combine(SelfSetup.GetInstallDir(), "TempTray-ready-" + token + ".txt"); }

        internal static bool HasHash(string path, string expected)
        {
            return IsSha256(expected) && string.Equals(ReadHash(path), expected, StringComparison.OrdinalIgnoreCase);
        }

        internal static string ReadHash(string path)
        {
            try
            {
                using (var sha = SHA256.Create())
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                    return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
            }
            catch { return null; }
        }

        internal static bool HasVersionMetadata(string path, Version version)
        {
            try
            {
                using (var f = File.OpenRead(path)) if (f.ReadByte() != 0x4d || f.ReadByte() != 0x5a) return false;
                FileVersionInfo info = FileVersionInfo.GetVersionInfo(path);
                Version actual;
                return info.ProductName == "TempTray" && info.CompanyName == "MagInIimo" && Version.TryParse(info.FileVersion, out actual) &&
                    actual.Major == version.Major && actual.Minor == version.Minor && actual.Build == version.Build && Math.Max(0, actual.Revision) == 0;
            }
            catch { return false; }
        }

        internal static bool IsNewerFile(string candidate, string current)
        {
            try
            {
                Version a, b;
                return Version.TryParse(FileVersionInfo.GetVersionInfo(candidate).FileVersion, out a) &&
                    Version.TryParse(FileVersionInfo.GetVersionInfo(current).FileVersion, out b) && a > b;
            }
            catch { return false; }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct TrustFile { public uint Size; public string FilePath; public IntPtr File, Subject; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct TrustData
        {
            public uint Size; public IntPtr PolicyCallback, SipClient; public uint Ui, Revocation, Union; public IntPtr File;
            public uint StateAction; public IntPtr StateData, UrlReference; public uint ProviderFlags, UiContext; public IntPtr SignatureSettings;
        }
        [DllImport("wintrust.dll", ExactSpelling = true, PreserveSig = true, SetLastError = false)]
        private static extern int WinVerifyTrust(IntPtr hwnd, ref Guid action, ref TrustData data);

        private static bool TrustedSignature(string path)
        {
            IntPtr mem = IntPtr.Zero;
            bool marshaled = false;
            TrustData data = new TrustData();
            Guid action = new Guid("00aac56b-cd44-11d0-8cc2-00c04fc295ee");
            try
            {
                var file = new TrustFile { Size = (uint)Marshal.SizeOf(typeof(TrustFile)), FilePath = path };
                mem = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(TrustFile)));
                Marshal.StructureToPtr(file, mem, false);
                marshaled = true;
                data = new TrustData { Size = (uint)Marshal.SizeOf(typeof(TrustData)), Ui = 2, Revocation = 1, Union = 1, File = mem, StateAction = 1, ProviderFlags = 0x80 };
                return WinVerifyTrust(new IntPtr(-1), ref action, ref data) == 0;
            }
            catch { return false; }
            finally
            {
                if (data.StateData != IntPtr.Zero) { try { data.StateAction = 2; WinVerifyTrust(new IntPtr(-1), ref action, ref data); } catch { } }
                if (mem != IntPtr.Zero) { if (marshaled) Marshal.DestroyStructure(mem, typeof(TrustFile)); Marshal.FreeHGlobal(mem); }
            }
        }

        private static bool SameTrustedPublisher(string current, string candidate)
        {
            try
            {
                if (!TrustedSignature(current) || !TrustedSignature(candidate)) return false;
                using (var a = new X509Certificate2(X509Certificate.CreateFromSignedFile(current)))
                using (var b = new X509Certificate2(X509Certificate.CreateFromSignedFile(candidate)))
                    return string.Equals(a.Thumbprint, b.Thumbprint, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        public static bool DownloadVerifiedUpdate(string expectedTag, out VerifiedUpdate update, out string error)
        {
            update = null; error = null;
            string token = Guid.NewGuid().ToString("N"), path = StagePath(token);
            try
            {
                Version version;
                if (!HardwareMonitor.CheckIsElevated() || !SelfSetup.IsRunningFromInstallDir() || !ProtectedInstall() ||
                    !TryReleaseTag(expectedTag, out version) || version <= Assembly.GetExecutingAssembly().GetName().Version) { error = "Update requires a protected installed copy."; return false; }
                VerifiedRelease release;
                if (!TryParseReleaseMetadata(FetchMetadata(expectedTag), expectedTag, out release)) { error = "Official release digest or exact asset is unavailable."; return false; }
                DownloadAsset(release, path);
                if (!ProtectedFile(path) || !HasHash(path, release.Sha256) || !HasVersionMetadata(path, release.Version)) { error = "Release asset verification failed."; DeleteOwnFile(path); return false; }
                update = new VerifiedUpdate { Release = release, Token = token, StagedPath = path, TrustedPublisher = SameTrustedPublisher(SelfSetup.GetInstalledExePath(), path) };
                return true;
            }
            catch { error = "Download or verification failed."; DeleteOwnFile(path); return false; }
        }

        public static bool LaunchSilentUpdateInstaller(VerifiedUpdate update, bool approvedUnsigned, out string error)
        {
            error = null;
            if (update == null || update.Release == null || (!update.TrustedPublisher && !approvedUnsigned)) { error = "Publisher consent required."; return false; }
            try
            {
                Guid token;
                string ready = ReadyPath(update.Token);
                if (!HardwareMonitor.CheckIsElevated() || !SelfSetup.IsRunningFromInstallDir() || !ProtectedInstall() ||
                    !Guid.TryParseExact(update.Token, "N", out token) || !SamePath(update.StagedPath, StagePath(update.Token)) ||
                    !ProtectedFile(update.StagedPath) || !HasHash(update.StagedPath, update.Release.Sha256) ||
                    !HasVersionMetadata(update.StagedPath, update.Release.Version) || File.Exists(ready)) { error = "Staged update changed."; return false; }
                using (var parent = Process.GetCurrentProcess())
                {
                    string args = "--update-silent " + update.Token + " " + parent.Id.ToString(CultureInfo.InvariantCulture) + " " + parent.StartTime.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture) + " " + update.Release.Sha256 + " " + update.Release.Tag;
                    using (Process child = Process.Start(new ProcessStartInfo(update.StagedPath, args) { WorkingDirectory = SelfSetup.GetInstallDir(), UseShellExecute = false, CreateNoWindow = true }))
                    {
                        if (child == null) return false;
                        for (int i = 0; i < 100; i++)
                        {
                            if (child.HasExited) break;
                            if (ProtectedFile(ready) && File.ReadAllText(ready) == update.Token) return true;
                            Thread.Sleep(100);
                        }
                    }
                }
                error = "Updater did not acknowledge a safe handoff. Current version remains running.";
                return false;
            }
            catch { error = "Updater could not be started. Current version remains running."; return false; }
        }

        public static void Discard(VerifiedUpdate update)
        { if (update != null && SamePath(update.StagedPath, StagePath(update.Token))) DeleteOwnFile(update.StagedPath); }

        internal static void DeleteOwnFile(string path)
        {
            // Limited to individual known update transaction files, not install folders or arbitrary paths.
            try
            {
                if (string.IsNullOrEmpty(path) || !SamePath(Path.GetDirectoryName(path), SelfSetup.GetInstallDir())) return;
                string name = Path.GetFileName(path);
                if (!System.Text.RegularExpressions.Regex.IsMatch(name, @"\ATempTray-(?:update-[0-9a-f]{32}\.exe|ready-[0-9a-f]{32}\.txt|replacement-[0-9a-f]{32}\.new)\z")) return;
                if (ProtectedInstall() && ProtectedFile(path)) File.Delete(path);
            }
            catch { }
        }
    }
}
