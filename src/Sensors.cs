using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace TempTray
{
    public sealed class SensorSnapshot
    {
        public DateTime Timestamp { get; set; }

        // CPU
        public string CpuName { get; set; }
        public bool CpuTempAvailable { get; set; }
        public int CpuTempC { get; set; }
        public int CpuMinTempC { get; set; }
        public int CpuMaxTempC { get; set; }
        public int CpuTjMaxC { get; set; }
        public int CpuTccOffsetC { get; set; }
        public int[] CpuCoreTempsC { get; set; }
        public double CpuLoadPercent { get; set; }
        public double CpuPowerW { get; set; }
        public double CpuClockGhz { get; set; }
        public string CpuStatusText { get; set; }
        public bool CpuNeedsAdmin { get; set; }
        public bool PawnIoReady { get; set; }
        public string CpuDiagnostic { get; set; }

        // GPU
        public string GpuName { get; set; }
        public bool GpuTempAvailable { get; set; }
        public int GpuTempC { get; set; }
        public int GpuMinTempC { get; set; }
        public int GpuMaxTempC { get; set; }
        public uint GpuLoadPercent { get; set; }
        public uint GpuMemLoadPercent { get; set; }
        public ulong GpuVramUsedBytes { get; set; }
        public ulong GpuVramTotalBytes { get; set; }
        public double GpuPowerW { get; set; }
        public uint GpuFanPercent { get; set; }
        public bool GpuFanAvailable { get; set; }
        public uint GpuClockMhz { get; set; }
        public uint GpuMemClockMhz { get; set; }
        public string GpuStatusText { get; set; }

        // History
        public float[] CpuTempHistory { get; set; }
        public float[] GpuTempHistory { get; set; }

        public bool IsElevated { get; set; }

        public SensorSnapshot()
        {
            CpuName = "CPU";
            GpuName = "GPU";
            CpuMinTempC = -1;
            CpuMaxTempC = -1;
            GpuMinTempC = -1;
            GpuMaxTempC = -1;
            CpuCoreTempsC = new int[0];
            CpuTempHistory = new float[0];
            GpuTempHistory = new float[0];
            CpuStatusText = "";
            GpuStatusText = "";
            CpuDiagnostic = "";
        }
    }

    public sealed class HardwareMonitor : IDisposable
    {
        private const uint MSR_IA32_PERF_STATUS = 0x00000198;
        private const uint MSR_IA32_THERM_STATUS = 0x0000019C;
        private const uint MSR_IA32_TEMPERATURE_TARGET = 0x000001A2;
        private const uint MSR_IA32_PACKAGE_THERM_STATUS = 0x000001B1;
        private const uint MSR_RAPL_POWER_UNIT = 0x00000606;
        private const uint MSR_PKG_ENERGY_STATUS = 0x00000611;

        private const int NVML_SUCCESS = 0;
        private const int NVML_TEMPERATURE_GPU = 0;
        private const int NVML_CLOCK_GRAPHICS = 0;
        private const int NVML_CLOCK_MEM = 2;

        private readonly object _sync = new object();
        private readonly bool _isElevated;
        private readonly string _cpuName;
        private readonly int _physicalCoreCount;
        private readonly int[] _coreAffinityLogicalIndices;
        private int _historyCapacity;

        // PawnIO state
        private IntPtr _pawnIoHandle = IntPtr.Zero;
        private bool _pawnIoLoaded;
        private string _pawnIoError = "";
        private DateTime _lastPawnIoAttempt = DateTime.MinValue;
        private int _pawnIoRetryCount;
        private int _tjMax = 100;
        private int _tccOffset;
        private bool _tjMaxRead;
        private double _energyUnit;
        private bool _energyUnitRead;
        private uint _lastPkgEnergy;
        private DateTime _lastEnergyTime = DateTime.MinValue;
        private double _lastCpuPowerW;

        // CPU Load state
        private ulong _prevIdle;
        private ulong _prevKernel;
        private ulong _prevUser;
        private bool _hasPrevTimes;
        private double _lastCpuLoad;

        // NVML state
        private bool _nvmlInitialized;
        private IntPtr _nvmlDevice = IntPtr.Zero;
        private string _gpuName = "GPU";
        private string _nvmlError = "";
        private DateTime _lastNvmlAttempt = DateTime.MinValue;

        // Min / Max & history
        private int _cpuMin = -1;
        private int _cpuMax = -1;
        private int _gpuMin = -1;
        private int _gpuMax = -1;
        private readonly List<float> _cpuHistory = new List<float>();
        private readonly List<float> _gpuHistory = new List<float>();

        private bool _disposed;

        // Kernel32
        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentThread();

        [DllImport("kernel32.dll")]
        private static extern UIntPtr SetThreadAffinityMask(IntPtr hThread, UIntPtr dwThreadAffinityMask);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetSystemTimes(out FILETIME lpIdleTime, out FILETIME lpKernelTime, out FILETIME lpUserTime);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetLogicalProcessorInformation(IntPtr buffer, ref uint returnLength);

        [StructLayout(LayoutKind.Sequential)]
        private struct FILETIME
        {
            public uint dwLowDateTime;
            public uint dwHighDateTime;

            public ulong ToUInt64()
            {
                return ((ulong)dwHighDateTime << 32) | dwLowDateTime;
            }
        }

        // PawnIO dynamic loader (so app still runs cleanly even if PawnIO is missing/moved)
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadLibrary(string lpFileName);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Ansi)]
        private static extern IntPtr GetProcAddress(IntPtr hModule, string procName);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int PawnIoVersionDelegate(out uint version);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int PawnIoOpenDelegate(out IntPtr handle);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int PawnIoLoadDelegate(IntPtr handle, byte[] blob, UIntPtr size);

        [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        private delegate int PawnIoExecuteDelegate(
            IntPtr handle,
            string name,
            ulong[] input,
            UIntPtr inSize,
            ulong[] output,
            UIntPtr outSize,
            out UIntPtr returnSize);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int PawnIoCloseDelegate(IntPtr handle);

        private PawnIoVersionDelegate _pawnVersion;
        private PawnIoOpenDelegate _pawnOpen;
        private PawnIoLoadDelegate _pawnLoad;
        private PawnIoExecuteDelegate _pawnExecute;
        private PawnIoCloseDelegate _pawnClose;
        private bool _pawnDllLoaded;

        // NVML
        [StructLayout(LayoutKind.Sequential)]
        private struct NvmlMemory
        {
            public ulong total;
            public ulong free;
            public ulong used;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NvmlUtilization
        {
            public uint gpu;
            public uint memory;
        }

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlInit_v2();

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlShutdown();

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        private static extern int nvmlDeviceGetName(IntPtr device, StringBuilder name, uint length);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetTemperature(IntPtr device, int sensorType, out uint temp);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out NvmlUtilization utilization);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetMemoryInfo(IntPtr device, out NvmlMemory memory);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetPowerUsage(IntPtr device, out uint powerMw);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetFanSpeed(IntPtr device, out uint speedPercent);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetClockInfo(IntPtr device, int clockType, out uint clockMhz);

        public bool IsElevated { get { return _isElevated; } }

        public HardwareMonitor(int historyCapacity)
        {
            _historyCapacity = Math.Max(20, historyCapacity);
            _isElevated = CheckIsElevated();
            _cpuName = ReadCpuName();
            _coreAffinityLogicalIndices = DetectPhysicalCoreLogicalIndices();
            _physicalCoreCount = _coreAffinityLogicalIndices.Length;

            // Prime CPU load counter
            SampleCpuLoad();

            // Initialize backends
            TryInitPawnIo(true);
            TryInitNvml(true);
        }

        public void SetHistoryCapacity(int capacity)
        {
            lock (_sync)
            {
                _historyCapacity = Math.Max(20, capacity);
                while (_cpuHistory.Count > _historyCapacity) _cpuHistory.RemoveAt(0);
                while (_gpuHistory.Count > _historyCapacity) _gpuHistory.RemoveAt(0);
            }
        }

        public void ResetMinMax()
        {
            lock (_sync)
            {
                _cpuMin = -1;
                _cpuMax = -1;
                _gpuMin = -1;
                _gpuMax = -1;
            }
        }

        public static bool CheckIsElevated()
        {
            try
            {
                WindowsIdentity id = WindowsIdentity.GetCurrent();
                WindowsPrincipal principal = new WindowsPrincipal(id);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }

        private static string ReadCpuName()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(
                    @"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("ProcessorNameString");
                        if (val != null)
                        {
                            string raw = val.ToString().Trim();
                            return ShortenCpuName(raw);
                        }
                    }
                }
            }
            catch
            {
            }
            return "Intel CPU";
        }

        private static string ShortenCpuName(string raw)
        {
            string s = raw
                .Replace("(R)", "")
                .Replace("(TM)", "")
                .Replace(" CPU", "");
            int atIdx = s.IndexOf(" @", StringComparison.Ordinal);
            if (atIdx > 0) s = s.Substring(0, atIdx);
            while (s.Contains("  ")) s = s.Replace("  ", " ");
            return s.Trim();
        }

        private static int[] DetectPhysicalCoreLogicalIndices()
        {
            List<int> indices = new List<int>();
            try
            {
                uint len = 0;
                GetLogicalProcessorInformation(IntPtr.Zero, ref len);
                if (len > 0)
                {
                    IntPtr buf = Marshal.AllocHGlobal((int)len);
                    try
                    {
                        if (GetLogicalProcessorInformation(buf, ref len))
                        {
                            // SYSTEM_LOGICAL_PROCESSOR_INFORMATION size on x64 is 32 bytes
                            int structSize = IntPtr.Size == 8 ? 32 : 24;
                            int count = (int)(len / structSize);
                            for (int i = 0; i < count; i++)
                            {
                                IntPtr entry = new IntPtr(buf.ToInt64() + i * structSize);
                                ulong mask = (ulong)Marshal.ReadInt64(entry, 0);
                                int relationship = Marshal.ReadInt32(entry, IntPtr.Size);
                                // RelationProcessorCore == 0
                                if (relationship == 0 && mask != 0)
                                {
                                    for (int bit = 0; bit < 64; bit++)
                                    {
                                        if (((mask >> bit) & 1UL) != 0)
                                        {
                                            indices.Add(bit);
                                            break;
                                        }
                                    }
                                }
                            }
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(buf);
                    }
                }
            }
            catch
            {
            }

            if (indices.Count == 0)
            {
                int count = Math.Min(Environment.ProcessorCount, 64);
                for (int i = 0; i < count; i++) indices.Add(i);
            }
            return indices.ToArray();
        }

        private bool LoadPawnIoLibrary()
        {
            if (_pawnDllLoaded) return true;

            string[] candidates = new string[]
            {
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "PawnIOLib.dll"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"PawnIO\PawnIOLib.dll"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"PawnIO\PawnIOLib.dll")
            };

            string dllPath = null;
            for (int i = 0; i < candidates.Length; i++)
            {
                if (File.Exists(candidates[i]))
                {
                    dllPath = candidates[i];
                    break;
                }
            }

            if (dllPath == null)
            {
                _pawnIoError = "PawnIOLib.dll не найден";
                return false;
            }

            IntPtr mod = LoadLibrary(dllPath);
            if (mod == IntPtr.Zero)
            {
                _pawnIoError = "Не удалось загрузить PawnIOLib.dll (код " + Marshal.GetLastWin32Error() + ")";
                return false;
            }

            IntPtr pVer = GetProcAddress(mod, "pawnio_version");
            IntPtr pOpen = GetProcAddress(mod, "pawnio_open");
            IntPtr pLoad = GetProcAddress(mod, "pawnio_load");
            IntPtr pExec = GetProcAddress(mod, "pawnio_execute");
            IntPtr pClose = GetProcAddress(mod, "pawnio_close");

            if (pOpen == IntPtr.Zero || pLoad == IntPtr.Zero || pExec == IntPtr.Zero || pClose == IntPtr.Zero)
            {
                _pawnIoError = "Несовместимая версия PawnIOLib.dll";
                return false;
            }

            if (pVer != IntPtr.Zero)
                _pawnVersion = (PawnIoVersionDelegate)Marshal.GetDelegateForFunctionPointer(pVer, typeof(PawnIoVersionDelegate));
            _pawnOpen = (PawnIoOpenDelegate)Marshal.GetDelegateForFunctionPointer(pOpen, typeof(PawnIoOpenDelegate));
            _pawnLoad = (PawnIoLoadDelegate)Marshal.GetDelegateForFunctionPointer(pLoad, typeof(PawnIoLoadDelegate));
            _pawnExecute = (PawnIoExecuteDelegate)Marshal.GetDelegateForFunctionPointer(pExec, typeof(PawnIoExecuteDelegate));
            _pawnClose = (PawnIoCloseDelegate)Marshal.GetDelegateForFunctionPointer(pClose, typeof(PawnIoCloseDelegate));

            _pawnDllLoaded = true;
            return true;
        }

        private string FindIntelMsrBlobPath()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string[] candidates = new string[]
            {
                Path.Combine(baseDir, "IntelMSR.bin"),
                Path.Combine(baseDir, @"assets\IntelMSR.bin"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"TempTray\IntelMSR.bin"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"TempTray\IntelMSR.bin")
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                if (File.Exists(candidates[i])) return candidates[i];
            }
            return null;
        }

        private void TryEnsurePawnIoServiceRunning()
        {
            if (!_isElevated) return;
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
            catch
            {
            }
        }

        private void TryInitPawnIo(bool force)
        {
            if (_pawnIoLoaded && _pawnIoHandle != IntPtr.Zero) return;
            double minWaitSec = _pawnIoRetryCount < 15 ? 2.0 : 6.0;
            if (!force && (DateTime.UtcNow - _lastPawnIoAttempt).TotalSeconds < minWaitSec) return;
            _lastPawnIoAttempt = DateTime.UtcNow;
            _pawnIoRetryCount++;

            if (!LoadPawnIoLibrary()) return;

            IntPtr handle = IntPtr.Zero;
            int hr = _pawnOpen(out handle);
            if (hr != 0 || handle == IntPtr.Zero)
            {
                // On cold reboot PawnIO service may be Manual/Stopped; start it when elevated and retry once.
                if (_isElevated && unchecked((uint)hr) != 0x80070005u)
                {
                    TryEnsurePawnIoServiceRunning();
                    hr = _pawnOpen(out handle);
                }
            }

            if (hr != 0 || handle == IntPtr.Zero)
            {
                if (unchecked((uint)hr) == 0x80070005u)
                    _pawnIoError = "Нужны права администратора";
                else
                    _pawnIoError = string.Format("PawnIO open: 0x{0:X8}", hr);
                return;
            }

            byte[] blob = null;
            string blobPath = FindIntelMsrBlobPath();
            if (blobPath != null)
            {
                blob = File.ReadAllBytes(blobPath);
            }
            else
            {
                // Single-file standalone mode: load embedded IntelMSR.bin straight from assembly resources!
                blob = SelfSetup.LoadEmbeddedResource("TempTray.IntelMSR.bin");
            }
            if (blob == null || blob.Length == 0)
            {
                _pawnClose(handle);
                _pawnIoError = "Не найден IntelMSR.bin";
                return;
            }

            int loadHr = _pawnLoad(handle, blob, (UIntPtr)blob.Length);
            if (loadHr != 0)
            {
                _pawnClose(handle);
                _pawnIoError = string.Format("PawnIO load IntelMSR.bin: 0x{0:X8}", loadHr);
                return;
            }

            _pawnIoHandle = handle;
            _pawnIoLoaded = true;
            _pawnIoError = "";
            _pawnIoRetryCount = 0;
            _tjMaxRead = false;
            _energyUnitRead = false;
            _lastEnergyTime = DateTime.MinValue;
        }

        private bool ReadMsr(uint msr, out ulong value)
        {
            value = 0;
            if (!_pawnIoLoaded || _pawnIoHandle == IntPtr.Zero) return false;
            ulong[] input = new ulong[] { msr };
            ulong[] output = new ulong[1];
            UIntPtr retSize;
            int hr = _pawnExecute(_pawnIoHandle, "ioctl_read_msr", input, (UIntPtr)1, output, (UIntPtr)1, out retSize);
            if (hr == 0 && retSize.ToUInt64() >= 1)
            {
                value = output[0];
                return true;
            }
            return false;
        }

        private bool ReadMsrOnLogicalCore(int logicalCoreIndex, uint msr, out ulong value)
        {
            value = 0;
            if (logicalCoreIndex < 0 || logicalCoreIndex >= 64) return false;
            IntPtr hThread = GetCurrentThread();
            UIntPtr mask = new UIntPtr(1UL << logicalCoreIndex);
            UIntPtr prev = SetThreadAffinityMask(hThread, mask);
            if (prev == UIntPtr.Zero) return false;
            try
            {
                return ReadMsr(msr, out value);
            }
            finally
            {
                SetThreadAffinityMask(hThread, prev);
            }
        }

        private void TryInitNvml(bool force)
        {
            if (_nvmlInitialized && _nvmlDevice != IntPtr.Zero) return;
            if (!force && (DateTime.UtcNow - _lastNvmlAttempt).TotalSeconds < 6.0) return;
            _lastNvmlAttempt = DateTime.UtcNow;

            try
            {
                int rc = nvmlInit_v2();
                if (rc != NVML_SUCCESS)
                {
                    _nvmlError = "NVML init: " + rc;
                    return;
                }
                _nvmlInitialized = true;

                IntPtr dev;
                rc = nvmlDeviceGetHandleByIndex_v2(0, out dev);
                if (rc != NVML_SUCCESS || dev == IntPtr.Zero)
                {
                    _nvmlError = "NVML handle: " + rc;
                    return;
                }
                _nvmlDevice = dev;

                StringBuilder sb = new StringBuilder(96);
                if (nvmlDeviceGetName(dev, sb, (uint)sb.Capacity) == NVML_SUCCESS)
                {
                    _gpuName = sb.ToString().Replace("NVIDIA GeForce ", "RTX/GTX ").Replace("RTX/GTX RTX", "RTX").Replace("RTX/GTX GTX", "GTX").Trim();
                }
                _nvmlError = "";
            }
            catch (DllNotFoundException)
            {
                _nvmlError = "nvml.dll не найден";
            }
            catch (Exception ex)
            {
                _nvmlError = ex.Message;
            }
        }

        private double SampleCpuLoad()
        {
            FILETIME idleFt, kernelFt, userFt;
            if (!GetSystemTimes(out idleFt, out kernelFt, out userFt))
                return _lastCpuLoad;

            ulong idle = idleFt.ToUInt64();
            ulong kernel = kernelFt.ToUInt64();
            ulong user = userFt.ToUInt64();

            if (_hasPrevTimes)
            {
                ulong idleDiff = idle - _prevIdle;
                ulong kernelDiff = kernel - _prevKernel;
                ulong userDiff = user - _prevUser;
                ulong total = kernelDiff + userDiff;
                if (total > 0)
                {
                    double busy = (double)(total - Math.Min(idleDiff, total));
                    double pct = busy * 100.0 / (double)total;
                    if (pct < 0) pct = 0;
                    if (pct > 100) pct = 100;
                    _lastCpuLoad = pct;
                }
            }

            _prevIdle = idle;
            _prevKernel = kernel;
            _prevUser = user;
            _hasPrevTimes = true;
            return _lastCpuLoad;
        }

        public SensorSnapshot Poll()
        {
            lock (_sync)
            {
                SensorSnapshot snap = new SensorSnapshot();
                snap.Timestamp = DateTime.Now;
                snap.CpuName = _cpuName;
                snap.GpuName = _gpuName;
                snap.IsElevated = _isElevated;
                snap.CpuLoadPercent = SampleCpuLoad();

                // --- CPU via PawnIO + IntelMSR.bin ---
                if (!_pawnIoLoaded) TryInitPawnIo(false);

                snap.PawnIoReady = _pawnIoLoaded;
                if (_pawnIoLoaded)
                {
                    ReadCpuMsrMetrics(snap);
                }
                else
                {
                    snap.CpuTempAvailable = false;
                    snap.CpuStatusText = _pawnIoError;
                    snap.CpuNeedsAdmin = (!_isElevated && _pawnIoError.Contains("прав"));
                    snap.CpuDiagnostic = _pawnIoError;
                }

                // --- GPU via NVML ---
                if (!_nvmlInitialized || _nvmlDevice == IntPtr.Zero) TryInitNvml(false);
                if (_nvmlInitialized && _nvmlDevice != IntPtr.Zero)
                {
                    ReadGpuNvmlMetrics(snap);
                }
                else
                {
                    snap.GpuTempAvailable = false;
                    snap.GpuStatusText = _nvmlError;
                }

                // Track Min/Max & history
                if (snap.CpuTempAvailable)
                {
                    if (_cpuMin < 0 || snap.CpuTempC < _cpuMin) _cpuMin = snap.CpuTempC;
                    if (_cpuMax < 0 || snap.CpuTempC > _cpuMax) _cpuMax = snap.CpuTempC;
                    _cpuHistory.Add(snap.CpuTempC);
                    while (_cpuHistory.Count > _historyCapacity) _cpuHistory.RemoveAt(0);
                }
                if (snap.GpuTempAvailable)
                {
                    if (_gpuMin < 0 || snap.GpuTempC < _gpuMin) _gpuMin = snap.GpuTempC;
                    if (_gpuMax < 0 || snap.GpuTempC > _gpuMax) _gpuMax = snap.GpuTempC;
                    _gpuHistory.Add(snap.GpuTempC);
                    while (_gpuHistory.Count > _historyCapacity) _gpuHistory.RemoveAt(0);
                }

                snap.CpuMinTempC = _cpuMin;
                snap.CpuMaxTempC = _cpuMax;
                snap.GpuMinTempC = _gpuMin;
                snap.GpuMaxTempC = _gpuMax;
                snap.CpuTempHistory = _cpuHistory.ToArray();
                snap.GpuTempHistory = _gpuHistory.ToArray();

                return snap;
            }
        }

        private void ReadCpuMsrMetrics(SensorSnapshot snap)
        {
            StringBuilder diag = new StringBuilder();
            try
            {
                if (!_tjMaxRead)
                {
                    ulong tgt;
                    if (ReadMsr(MSR_IA32_TEMPERATURE_TARGET, out tgt))
                    {
                        int rawTj = (int)((tgt >> 16) & 0xFF);
                        int tccOff = (int)((tgt >> 24) & 0x3F);
                        if (rawTj >= 60 && rawTj <= 120)
                        {
                            _tjMax = rawTj;
                            _tccOffset = tccOff;
                            _tjMaxRead = true;
                        }
                        diag.AppendFormat("0x1A2=0x{0:X16} rawTj={1} tccOff={2}; ", tgt, rawTj, tccOff);
                    }
                }

                snap.CpuTjMaxC = _tjMax;
                snap.CpuTccOffsetC = _tccOffset;

                int pkgTemp = -1;
                ulong pkgTherm;
                if (ReadMsr(MSR_IA32_PACKAGE_THERM_STATUS, out pkgTherm))
                {
                    int delta = (int)((pkgTherm >> 16) & 0x7F);
                    bool validBit = ((pkgTherm >> 31) & 1UL) != 0;
                    diag.AppendFormat("0x1B1=0x{0:X16} delta={1} valid={2}; ", pkgTherm, delta, validBit);
                    if (delta >= 0 && delta < 127)
                    {
                        int t = _tjMax - delta;
                        if (t > 0 && t <= 125)
                            pkgTemp = t;
                    }
                }

                // Per-core temperatures
                int[] coreTemps = new int[_physicalCoreCount];
                int maxCore = -1;
                for (int i = 0; i < _physicalCoreCount; i++)
                {
                    coreTemps[i] = -1;
                    ulong coreTherm;
                    if (ReadMsrOnLogicalCore(_coreAffinityLogicalIndices[i], MSR_IA32_THERM_STATUS, out coreTherm))
                    {
                        bool valid = ((coreTherm >> 31) & 1UL) != 0;
                        int delta = (int)((coreTherm >> 16) & 0x7F);
                        if (valid && delta >= 0 && delta < 127)
                        {
                            int t = _tjMax - delta;
                            if (t > 0 && t <= 125)
                            {
                                coreTemps[i] = t;
                                if (t > maxCore) maxCore = t;
                            }
                        }
                    }
                }
                snap.CpuCoreTempsC = coreTemps;

                if (pkgTemp < 0 && maxCore > 0) pkgTemp = maxCore;

                if (pkgTemp > 0)
                {
                    snap.CpuTempAvailable = true;
                    snap.CpuTempC = pkgTemp;
                    snap.CpuStatusText = "PawnIO • Intel DTS";
                }
                else
                {
                    snap.CpuTempAvailable = false;
                    snap.CpuStatusText = "Не удалось прочитать датчик DTS";
                }

                // Package Power via RAPL
                if (!_energyUnitRead)
                {
                    ulong unitVal;
                    if (ReadMsr(MSR_RAPL_POWER_UNIT, out unitVal))
                    {
                        int esu = (int)((unitVal >> 8) & 0x1F);
                        _energyUnit = 1.0 / (double)(1 << esu);
                        _energyUnitRead = true;
                    }
                }
                if (_energyUnitRead)
                {
                    ulong energyVal;
                    if (ReadMsr(MSR_PKG_ENERGY_STATUS, out energyVal))
                    {
                        uint energy = (uint)(energyVal & 0xFFFFFFFFUL);
                        DateTime now = DateTime.UtcNow;
                        if (_lastEnergyTime != DateTime.MinValue)
                        {
                            double dt = (now - _lastEnergyTime).TotalSeconds;
                            if (dt >= 0.25 && dt <= 30.0)
                            {
                                uint deltaE = energy - _lastPkgEnergy;
                                double watts = deltaE * _energyUnit / dt;
                                if (watts >= 0.0 && watts <= 500.0)
                                    _lastCpuPowerW = watts;
                                _lastPkgEnergy = energy;
                                _lastEnergyTime = now;
                            }
                            else if (dt > 30.0)
                            {
                                // Reset baseline after sleep/resume
                                _lastPkgEnergy = energy;
                                _lastEnergyTime = now;
                            }
                        }
                        else
                        {
                            _lastPkgEnergy = energy;
                            _lastEnergyTime = now;
                        }
                    }
                }
                snap.CpuPowerW = _lastCpuPowerW;

                // Clock speed (ratio * 100 MHz nominal BCLK)
                ulong perfVal;
                if (ReadMsr(MSR_IA32_PERF_STATUS, out perfVal))
                {
                    int ratio = (int)((perfVal >> 8) & 0xFF);
                    if (ratio >= 8 && ratio <= 70)
                        snap.CpuClockGhz = ratio * 0.1;
                }

                snap.CpuDiagnostic = diag.ToString().Trim();
            }
            catch (Exception ex)
            {
                snap.CpuTempAvailable = false;
                snap.CpuStatusText = ex.Message;
            }
        }

        private void ReadGpuNvmlMetrics(SensorSnapshot snap)
        {
            try
            {
                uint temp;
                int rc = nvmlDeviceGetTemperature(_nvmlDevice, NVML_TEMPERATURE_GPU, out temp);
                if (rc == NVML_SUCCESS && temp <= 130)
                {
                    snap.GpuTempAvailable = true;
                    snap.GpuTempC = (int)temp;
                    snap.GpuStatusText = "NVML • Live";
                }
                else
                {
                    snap.GpuTempAvailable = false;
                    snap.GpuStatusText = "NVML temp err: " + rc;
                    // Driver reset recovery
                    _nvmlDevice = IntPtr.Zero;
                    _nvmlInitialized = false;
                    try { nvmlShutdown(); } catch { }
                    return;
                }

                NvmlUtilization util;
                if (nvmlDeviceGetUtilizationRates(_nvmlDevice, out util) == NVML_SUCCESS)
                {
                    snap.GpuLoadPercent = util.gpu;
                    snap.GpuMemLoadPercent = util.memory;
                }

                NvmlMemory mem;
                if (nvmlDeviceGetMemoryInfo(_nvmlDevice, out mem) == NVML_SUCCESS)
                {
                    snap.GpuVramUsedBytes = mem.used;
                    snap.GpuVramTotalBytes = mem.total;
                }

                uint powerMw;
                if (nvmlDeviceGetPowerUsage(_nvmlDevice, out powerMw) == NVML_SUCCESS)
                    snap.GpuPowerW = powerMw / 1000.0;

                uint fan;
                if (nvmlDeviceGetFanSpeed(_nvmlDevice, out fan) == NVML_SUCCESS)
                {
                    snap.GpuFanAvailable = true;
                    snap.GpuFanPercent = fan;
                }

                uint gfxClock;
                if (nvmlDeviceGetClockInfo(_nvmlDevice, NVML_CLOCK_GRAPHICS, out gfxClock) == NVML_SUCCESS)
                    snap.GpuClockMhz = gfxClock;

                uint memClock;
                if (nvmlDeviceGetClockInfo(_nvmlDevice, NVML_CLOCK_MEM, out memClock) == NVML_SUCCESS)
                    snap.GpuMemClockMhz = memClock;
            }
            catch (Exception ex)
            {
                snap.GpuTempAvailable = false;
                snap.GpuStatusText = ex.Message;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            lock (_sync)
            {
                if (_pawnIoHandle != IntPtr.Zero && _pawnClose != null)
                {
                    try { _pawnClose(_pawnIoHandle); } catch { }
                    _pawnIoHandle = IntPtr.Zero;
                    _pawnIoLoaded = false;
                }
                if (_nvmlInitialized)
                {
                    try { nvmlShutdown(); } catch { }
                    _nvmlInitialized = false;
                    _nvmlDevice = IntPtr.Zero;
                }
            }
        }
    }
}
