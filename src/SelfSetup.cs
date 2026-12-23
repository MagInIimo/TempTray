using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.ServiceProcess;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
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
            bool needsReboot = false;
            string setupError = null;

            Window win = new Window();
            win.Title = "Установка TempTray";
            win.Width = 360;
            win.Height = 148;
            win.WindowStyle = WindowStyle.None;
            win.AllowsTransparency = true;
            win.Background = Brushes.Transparent;
            win.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            win.ResizeMode = ResizeMode.NoResize;
            win.Topmost = true;
            win.ShowInTaskbar = true;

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

            StackPanel sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };

            TextBlock title = new TextBlock
            {
                Text = "TempTray — быстрая настройка",
                FontFamily = Theme.DisplayFont,
                FontSize = 14.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.FreezeBrush(Color.FromRgb(0xF3, 0xF4, 0xF6)),
                Margin = new Thickness(0, 0, 0, 6)
            };
            sp.Children.Add(title);

            TextBlock status = new TextBlock
            {
                Text = "Подготовка установки…",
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

                        setStatus("Остановка предыдущей версии…");
                        StopOtherInstances(myPid);

                        setStatus("Копирование в Program Files…");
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

                        byte[] copying = LoadEmbeddedResource("TempTray.COPYING");
                        if (copying != null && copying.Length > 0)
                            File.WriteAllBytes(Path.Combine(installDir, "COPYING"), copying);

                        // Install PawnIO kernel driver if not already present (for real Intel CPU temps)
                        setStatus("Проверка драйвера датчиков PawnIO…");
                        EnsurePawnIoInstalled(setStatus, out needsReboot);

                        setStatus("Включение автозапуска…");
                        string taskErr;
                        bool taskOk = TaskbarInterop.RegisterAutostartTaskElevated(destExe, out taskErr);

                        setStatus("Запуск TempTray…");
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
                    "Не удалось завершить установку TempTray:\n\n" + setupError,
                    "TempTray",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return 1;
            }

            if (needsReboot)
            {
                MessageBox.Show(
                    "TempTray установлен и уже показывает температуру видеокарты.\n\n" +
                    "Для активации драйвера PawnIO (точная температура процессора) один раз перезагрузите ПК.",
                    "TempTray",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }

            return launchedInstalled ? 0 : 1;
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

        private static bool IsPawnIoPresent()
        {
            string dll = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"PawnIO\PawnIOLib.dll");
            if (File.Exists(dll)) return true;
            try
            {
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

            // First try downloading official signed PawnIO_setup.exe directly from GitHub
            string tempSetup = Path.Combine(Path.GetTempPath(), "PawnIO_setup_" + Guid.NewGuid().ToString("N") + ".exe");
            bool installed = false;
            try
            {
                setStatus("Скачивание драйвера PawnIO (для CPU)…");
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)12288; // TLS 1.2 / 1.3
                using (WebClient wc = new WebClient())
                {
                    wc.Headers.Add("User-Agent", "TempTray/1.0");
                    wc.DownloadFile("https://github.com/namazso/PawnIO.Setup/releases/latest/download/PawnIO_setup.exe", tempSetup);
                }

                if (File.Exists(tempSetup) && new FileInfo(tempSetup).Length > 100 * 1024)
                {
                    setStatus("Установка драйвера PawnIO…");
                    ProcessStartInfo psi = new ProcessStartInfo(tempSetup, "-install -silent");
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                    using (Process p = Process.Start(psi))
                    {
                        if (p != null)
                        {
                            p.WaitForExit(120000);
                            if (p.ExitCode == 0)
                            {
                                installed = true;
                            }
                            else if (p.ExitCode == 3010)
                            {
                                installed = true;
                                needsReboot = true;
                            }
                        }
                    }
                }
            }
            catch
            {
            }
            finally
            {
                try { if (File.Exists(tempSetup)) File.Delete(tempSetup); } catch { }
            }

            // Fallback: try winget if direct GitHub download didn't succeed
            if (!installed && !IsPawnIoPresent())
            {
                try
                {
                    setStatus("Установка PawnIO через winget…");
                    ProcessStartInfo psi = new ProcessStartInfo(
                        "winget.exe",
                        "install -e --id namazso.PawnIO --silent --accept-package-agreements --accept-source-agreements");
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                    using (Process p = Process.Start(psi))
                    {
                        if (p != null)
                        {
                            p.WaitForExit(120000);
                            if (p.ExitCode == 3010) needsReboot = true;
                        }
                    }
                }
                catch { }
            }

            if (IsPawnIoPresent())
            {
                TryStartPawnIoService();
            }
        }

        public static void UninstallAndExit(Action shutdownCallback)
        {
            MessageBoxResult res = MessageBox.Show(
                "Удалить TempTray из системы и убрать из автозапуска?\n\n" +
                "(Общий драйвер PawnIO останется, так как его могут использовать другие программы.)",
                "Удаление TempTray",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (res != MessageBoxResult.Yes) return;

            string err;
            TaskbarInterop.DeleteAutostartTaskElevated(out err);

            string installDir = GetInstallDir();
            try
            {
                string cmdArgs = "/c ping -n 2 127.0.0.1 >nul & rmdir /s /q \"" + installDir + "\"";
                ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", cmdArgs);
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                Process.Start(psi);
            }
            catch { }

            if (shutdownCallback != null) shutdownCallback();
        }
    }
}
