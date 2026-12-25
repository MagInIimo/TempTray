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
        public bool IsAmdCpu { get; set; }
        public int[] CpuCoreTempsC { get; set; }
        public double CpuLoadPercent { get; set; }
        public double CpuPowerW { get; set; }
        public double CpuClockGhz { get; set; }
        public string CpuStatusText { get; set; }
        public bool CpuNeedsAdmin { get; set; }
        public bool CpuNeedsPawnIo { get; set; }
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
        public bool GpuPowerPercentAvailable { get; set; }
        public double GpuPowerPercent { get; set; }
        public uint GpuFanPercent { get; set; }
        public bool GpuFanAvailable { get; set; }
        public uint GpuClockMhz { get; set; }
        public uint GpuMemClockMhz { get; set; }
        public string GpuStatusText { get; set; }

        // History
        public float[] CpuTempHistory { get; set; }
        public float[] CpuLoadHistory { get; set; }
        public float[] GpuTempHistory { get; set; }
        public float[] GpuLoadHistory { get; set; }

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
            CpuLoadHistory = new float[0];
            GpuTempHistory = new float[0];
            GpuLoadHistory = new float[0];
            CpuStatusText = "";
            GpuStatusText = "";
            CpuDiagnostic = "";
        }
    }

    public sealed class HardwareMonitor : IDisposable
    {
        // Intel MSRs
        private const uint MSR_IA32_PERF_STATUS = 0x00000198;
        private const uint MSR_IA32_THERM_STATUS = 0x0000019C;
        private const uint MSR_IA32_TEMPERATURE_TARGET = 0x000001A2;
        private const uint MSR_IA32_PACKAGE_THERM_STATUS = 0x000001B1;
        private const uint MSR_RAPL_POWER_UNIT = 0x00000606;
        private const uint MSR_PKG_ENERGY_STATUS = 0x00000611;

        // AMD Family 17h-1Ah (Ryzen Zen 1..5) SMN & MSRs
        private const uint AMD_SMN_THM_TCON_CUR_TMP = 0x00059800;
        private const uint AMD_SMN_CCD1_TEMP_ZEN2_3 = 0x00059954;
        private const uint AMD_SMN_CCD1_TEMP_ZEN4_5 = 0x00059B08;
        private const uint AMD_MSR_HARDWARE_PSTATE_STATUS = 0xC0010293;
        private const uint AMD_MSR_PWR_UNIT = 0xC0010299;
        private const uint AMD_MSR_PKG_ENERGY_STAT = 0xC001029B;

        // AMD Family 10h-16h (FX/Phenom/Athlon/A-series)
        private const uint AMD_MISCCTL_REPORTED_TEMP = 0xA4;
        private const uint AMD_SMU_REPORTED_TEMP_EXCAVATOR = 0xD8200CA4;

        // GPU fallback backends (AMD Radeon ADL2 + Intel Arc/Iris/UHD IGCL)
        private IGpuReader _fallbackGpu;
        private bool _fallbackGpuChecked;
        private bool _useAmd10Module;
        private const int NVML_SUCCESS = 0;
        private const int NVML_TEMPERATURE_GPU = 0;
        private const int NVML_CLOCK_GRAPHICS = 0;
        private const int NVML_CLOCK_MEM = 2;

        private readonly object _sync = new object();
        private readonly bool _isElevated;
        private readonly string _cpuName;
        private readonly bool _isAmdCpu;
        private readonly int _cpuFamily;
        private readonly int _cpuModel;
        private readonly int _physicalCoreCount;
        private readonly int[] _coreAffinityLogicalIndices;
        private int _historyCapacity;
        private Mutex _pciMutex;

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

        // Lazy NVAPI fallback (TDP %) for NVIDIA cards where NVML lacks wattage (e.g. GTX 1050 / 1050 Ti)
        private bool _nvapiTried;
        private bool _nvapiReady;
        private DateTime _lastNvapiAttempt = DateTime.MinValue;
        private IntPtr _nvapiGpuHandle = IntPtr.Zero;
        private NvApiPowerTopologyDelegate _nvapiGetPowerTopology;

        // Min / Max & history
        private int _cpuMin = -1;
        private int _cpuMax = -1;
        private int _gpuMin = -1;
        private int _gpuMax = -1;
        private readonly List<float> _cpuHistory = new List<float>();
        private readonly List<float> _cpuLoadHistory = new List<float>();
        private readonly List<float> _gpuHistory = new List<float>();
        private readonly List<float> _gpuLoadHistory = new List<float>();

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

        // NVAPI x64 (lazy % TDP fallback for Pascal/entry GPUs without nvmlDeviceGetPowerUsage)
        [DllImport("nvapi64.dll", EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr nvapi_QueryInterface(uint interfaceId);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvApiInitializeDelegate();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvApiEnumPhysicalGpusDelegate([Out] IntPtr[] handles, out int count);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvApiPowerTopologyDelegate(IntPtr gpuHandle, ref NvPowerTopology powerTopology);

        [StructLayout(LayoutKind.Sequential, Pack = 8)]
        private struct NvPowerTopologyEntry
        {
            public uint Domain;
            public uint Reserved;
            public uint PowerUsage;
            public uint Reserved1;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 8)]
        private struct NvPowerTopology
        {
            public int Version;
            public uint Count;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4, ArraySubType = UnmanagedType.Struct)]
            public NvPowerTopologyEntry[] Entries;
        }

        private bool TryReadNvapiPowerPercent(out double percent)
        {
            percent = 0;
            try
            {
                if (!_nvapiReady)
                {
                    if (_nvapiTried && (DateTime.UtcNow - _lastNvapiAttempt).TotalSeconds < 30.0)
                        return false;
                    _nvapiTried = true;
                    _lastNvapiAttempt = DateTime.UtcNow;

                    IntPtr pInit = nvapi_QueryInterface(0x0150E828u);
                    IntPtr pEnum = nvapi_QueryInterface(0xE5AC921Fu);
                    IntPtr pTopo = nvapi_QueryInterface(0x0EDCF624Eu);
                    if (pInit == IntPtr.Zero || pEnum == IntPtr.Zero || pTopo == IntPtr.Zero)
                        return false;

                    NvApiInitializeDelegate fnInit = (NvApiInitializeDelegate)Marshal.GetDelegateForFunctionPointer(pInit, typeof(NvApiInitializeDelegate));
                    if (fnInit() != 0)
                        return false;

                    NvApiEnumPhysicalGpusDelegate fnEnum = (NvApiEnumPhysicalGpusDelegate)Marshal.GetDelegateForFunctionPointer(pEnum, typeof(NvApiEnumPhysicalGpusDelegate));
                    IntPtr[] handles = new IntPtr[64];
                    int count;
                    if (fnEnum(handles, out count) != 0 || count <= 0 || handles[0] == IntPtr.Zero)
                        return false;

                    _nvapiGpuHandle = handles[0];
                    _nvapiGetPowerTopology = (NvApiPowerTopologyDelegate)Marshal.GetDelegateForFunctionPointer(pTopo, typeof(NvApiPowerTopologyDelegate));
                    _nvapiReady = true;
                }

                NvPowerTopology topo = new NvPowerTopology();
                topo.Version = Marshal.SizeOf(typeof(NvPowerTopology)) | (1 << 16);
                topo.Entries = new NvPowerTopologyEntry[4];
                if (_nvapiGetPowerTopology(_nvapiGpuHandle, ref topo) != 0 || topo.Count == 0 || topo.Entries == null)
                    return false;

                double gpuDomainPct = 0;
                double boardDomainPct = 0;
                int n = (int)Math.Min(topo.Count, (uint)topo.Entries.Length);
                for (int i = 0; i < n; i++)
                {
                    double val = topo.Entries[i].PowerUsage / 1000.0;
                    if (val <= 0.05 || val > 250.0) continue;
                    if (topo.Entries[i].Domain == 0 && gpuDomainPct <= 0) gpuDomainPct = val;
                    else if (topo.Entries[i].Domain == 1 && boardDomainPct <= 0) boardDomainPct = val;
                }

                double chosen = gpuDomainPct > 0 ? gpuDomainPct : boardDomainPct;
                if (chosen > 0)
                {
                    percent = chosen;
                    return true;
                }
            }
            catch
            {
                _nvapiReady = false;
                _nvapiTried = true;
                _lastNvapiAttempt = DateTime.UtcNow;
            }
            return false;
        }

        public bool IsElevated { get { return _isElevated; } }

        public HardwareMonitor(int historyCapacity)
        {
            _historyCapacity = Math.Max(20, historyCapacity);
            _isElevated = CheckIsElevated();
            _cpuName = ReadCpuName();
            string vendor;
            ReadCpuIdentity(out vendor, out _cpuFamily, out _cpuModel);
            _isAmdCpu = vendor != null && vendor.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0;
            _useAmd10Module = _isAmdCpu && _cpuFamily >= 0x10 && _cpuFamily <= 0x16;
            _coreAffinityLogicalIndices = DetectPhysicalCoreLogicalIndices();
            _physicalCoreCount = _coreAffinityLogicalIndices.Length;

            if (_isAmdCpu)
            {
                try
                {
                    bool created;
                    _pciMutex = new Mutex(false, "Global\\Access_PCI", out created);
                }
                catch
                {
                }
            }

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

        private static void ReadCpuIdentity(out string vendor, out int family, out int model)
        {
            vendor = "";
            family = 0;
            model = 0;
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(
                    @"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                {
                    if (key != null)
                    {
                        object v = key.GetValue("VendorIdentifier");
                        if (v != null) vendor = v.ToString().Trim();
                        object idObj = key.GetValue("Identifier");
                        if (idObj != null)
                        {
                            string idStr = idObj.ToString();
                            System.Text.RegularExpressions.Match mf = System.Text.RegularExpressions.Regex.Match(idStr, @"Family\s+(\d+)");
                            if (mf.Success) int.TryParse(mf.Groups[1].Value, out family);
                            System.Text.RegularExpressions.Match mm = System.Text.RegularExpressions.Regex.Match(idStr, @"Model\s+(\d+)");
                            if (mm.Success) int.TryParse(mm.Groups[1].Value, out model);
                        }
                    }
                }
            }
            catch
            {
            }
        }

        private static string ShortenCpuName(string raw)
        {
            string s = raw
                .Replace("(R)", "")
                .Replace("(TM)", "")
                .Replace(" CPU", "");
            int atIdx = s.IndexOf(" @", StringComparison.Ordinal);
            if (atIdx > 0) s = s.Substring(0, atIdx);
            s = System.Text.RegularExpressions.Regex.Replace(
                s,
                @"\s+\d+-Core\s+Processor\b|\s+with\s+Radeon.*$|\s+w/\s+Radeon.*$|\s+Processor\b",
                "",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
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

        private string FindModuleBlobPath(string filename)
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string[] candidates = new string[]
            {
                Path.Combine(baseDir, filename),
                Path.Combine(baseDir, @"assets\" + filename),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"TempTray\" + filename),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"TempTray\" + filename)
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

            string moduleFile = _isAmdCpu ? (_useAmd10Module ? "AMDFamily10.bin" : "AMDFamily17.bin") : "IntelMSR.bin";
            string resourceName = _isAmdCpu ? (_useAmd10Module ? "TempTray.AMDFamily10.bin" : "TempTray.AMDFamily17.bin") : "TempTray.IntelMSR.bin";

            byte[] blob = null;
            string blobPath = FindModuleBlobPath(moduleFile);
            if (blobPath != null)
            {
                blob = File.ReadAllBytes(blobPath);
            }
            else
            {
                blob = SelfSetup.LoadEmbeddedResource(resourceName);
            }
            if (blob == null || blob.Length == 0)
            {
                _pawnClose(handle);
                _pawnIoError = "Не найден " + moduleFile;
                return;
            }

            int loadHr = _pawnLoad(handle, blob, (UIntPtr)blob.Length);
            if (loadHr != 0)
            {
                _pawnClose(handle);
                if (_isAmdCpu && _cpuFamily < 0x10)
                    _pawnIoError = "AMD Family " + _cpuFamily + " не поддерживается";
                else if (_isAmdCpu && _cpuFamily > 0x1A)
                    _pawnIoError = "AMD Family " + _cpuFamily + " пока не поддерживается";
                else
                    _pawnIoError = string.Format("PawnIO load {0}: 0x{1:X8}", moduleFile, loadHr);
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

        private bool ReadSmn(uint offset, out uint value)
        {
            value = 0;
            if (!_pawnIoLoaded || _pawnIoHandle == IntPtr.Zero) return false;
            bool locked = false;
            try
            {
                if (_pciMutex != null)
                {
                    try { locked = _pciMutex.WaitOne(25); }
                    catch (AbandonedMutexException) { locked = true; }
                }
                ulong[] input = new ulong[] { offset };
                ulong[] output = new ulong[1];
                UIntPtr retSize;
                int hr = _pawnExecute(_pawnIoHandle, "ioctl_read_smn", input, (UIntPtr)1, output, (UIntPtr)1, out retSize);
                if (hr == 0 && retSize.ToUInt64() >= 1)
                {
                    value = (uint)(output[0] & 0xFFFFFFFFUL);
                    return true;
                }
                return false;
            }
            finally
            {
                if (locked && _pciMutex != null)
                {
                    try { _pciMutex.ReleaseMutex(); } catch { }
                }
            }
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
                snap.IsAmdCpu = _isAmdCpu;
                snap.GpuName = _gpuName;
                snap.IsElevated = _isElevated;
                snap.CpuLoadPercent = SampleCpuLoad();

                // --- CPU via PawnIO (IntelMSR.bin or AMDFamily17.bin) ---
                if (!_pawnIoLoaded) TryInitPawnIo(false);

                snap.PawnIoReady = _pawnIoLoaded;
                if (_pawnIoLoaded)
                {
                    if (_isAmdCpu)
                    {
                        if (_useAmd10Module)
                            ReadAmdFamily10Metrics(snap);
                        else
                            ReadAmdZenMetrics(snap);
                    }
                    else
                    {
                        ReadCpuMsrMetrics(snap);
                    }
                }
                else
                {
                    snap.CpuTempAvailable = false;
                    snap.CpuStatusText = _pawnIoError;
                    snap.CpuNeedsAdmin = (!_isElevated && _pawnIoError.Contains("прав"));
                    snap.CpuNeedsPawnIo = (!snap.CpuNeedsAdmin && !SelfSetup.IsPawnIoPresent());
                    snap.CpuDiagnostic = _pawnIoError;
                }

                // --- GPU: NVIDIA (NVML) -> AMD Radeon (ADL2) -> Intel Arc/Iris/UHD (IGCL) ---
                if (!_nvmlInitialized || _nvmlDevice == IntPtr.Zero) TryInitNvml(false);
                if (_nvmlInitialized && _nvmlDevice != IntPtr.Zero)
                {
                    ReadGpuNvmlMetrics(snap);
                }
                else
                {
                    EnsureFallbackGpuReader();
                    if (_fallbackGpu != null && _fallbackGpu.IsAvailable)
                    {
                        if (!_fallbackGpu.Read(snap))
                        {
                            snap.GpuTempAvailable = false;
                            snap.GpuStatusText = _fallbackGpu.StatusLabel + " (err)";
                        }
                    }
                    else
                    {
                        snap.GpuTempAvailable = false;
                        snap.GpuStatusText = "GPU датчик не найден (" + _nvmlError + ")";
                    }
                }

                // Track Min/Max & history (temperatures + loads)
                if (snap.CpuTempAvailable)
                {
                    if (_cpuMin < 0 || snap.CpuTempC < _cpuMin) _cpuMin = snap.CpuTempC;
                    if (_cpuMax < 0 || snap.CpuTempC > _cpuMax) _cpuMax = snap.CpuTempC;
                    _cpuHistory.Add(snap.CpuTempC);
                    while (_cpuHistory.Count > _historyCapacity) _cpuHistory.RemoveAt(0);
                }
                _cpuLoadHistory.Add((float)Math.Max(0.0, Math.Min(100.0, snap.CpuLoadPercent)));
                while (_cpuLoadHistory.Count > _historyCapacity) _cpuLoadHistory.RemoveAt(0);

                if (snap.GpuTempAvailable)
                {
                    if (_gpuMin < 0 || snap.GpuTempC < _gpuMin) _gpuMin = snap.GpuTempC;
                    if (_gpuMax < 0 || snap.GpuTempC > _gpuMax) _gpuMax = snap.GpuTempC;
                    _gpuHistory.Add(snap.GpuTempC);
                    while (_gpuHistory.Count > _historyCapacity) _gpuHistory.RemoveAt(0);
                    _gpuLoadHistory.Add((float)Math.Max(0.0, Math.Min(100.0, (double)snap.GpuLoadPercent)));
                    while (_gpuLoadHistory.Count > _historyCapacity) _gpuLoadHistory.RemoveAt(0);
                }

                snap.CpuMinTempC = _cpuMin;
                snap.CpuMaxTempC = _cpuMax;
                snap.GpuMinTempC = _gpuMin;
                snap.GpuMaxTempC = _gpuMax;
                snap.CpuTempHistory = _cpuHistory.ToArray();
                snap.CpuLoadHistory = _cpuLoadHistory.ToArray();
                snap.GpuTempHistory = _gpuHistory.ToArray();
                snap.GpuLoadHistory = _gpuLoadHistory.ToArray();

                return snap;
            }
        }

        private void EnsureFallbackGpuReader()
        {
            if (_fallbackGpuChecked) return;
            _fallbackGpuChecked = true;

            try
            {
                AmdAdlGpuReader amd = new AmdAdlGpuReader();
                if (amd.IsAvailable)
                {
                    _fallbackGpu = amd;
                    _gpuName = "";
                    return;
                }
                amd.Dispose();
            }
            catch { }

            try
            {
                IntelIgclGpuReader intel = new IntelIgclGpuReader();
                if (intel.IsAvailable)
                {
                    _fallbackGpu = intel;
                    _gpuName = "";
                    return;
                }
                intel.Dispose();
            }
            catch { }
        }

        private void ReadAmdFamily10Metrics(SensorSnapshot snap)
        {
            try
            {
                ulong[] output = new ulong[1];
                UIntPtr retSize;
                int hr;
                if (_cpuFamily == 0x15 && (_cpuModel & 0xF0) >= 0x60)
                {
                    bool locked = false;
                    try
                    {
                        if (_pciMutex != null)
                        {
                            try { locked = _pciMutex.WaitOne(25); }
                            catch (AbandonedMutexException) { locked = true; }
                        }
                        ulong[] smuIn = new ulong[] { AMD_SMU_REPORTED_TEMP_EXCAVATOR };
                        hr = _pawnExecute(_pawnIoHandle, "ioctl_read_smu", smuIn, (UIntPtr)1, output, (UIntPtr)1, out retSize);
                    }
                    finally
                    {
                        if (locked && _pciMutex != null) { try { _pciMutex.ReleaseMutex(); } catch { } }
                    }
                }
                else
                {
                    ulong[] pciIn = new ulong[] { 0UL, AMD_MISCCTL_REPORTED_TEMP };
                    hr = _pawnExecute(_pawnIoHandle, "ioctl_read_miscctl", pciIn, (UIntPtr)2, output, (UIntPtr)1, out retSize);
                }

                if (hr == 0 && retSize.ToUInt64() >= 1)
                {
                    uint raw = (uint)(output[0] & 0xFFFFFFFFUL);
                    double t = ((raw >> 21) & 0x7FFu) * 0.125;
                    snap.CpuDiagnostic = string.Format("F10 raw=0x{0:X8} t={1:0.0}", raw, t);
                    if (t > 0 && t < 120)
                    {
                        snap.CpuTempAvailable = true;
                        snap.CpuTempC = (int)Math.Round(t);
                        snap.CpuStatusText = "PawnIO • AMD Tctl";
                        snap.CpuTjMaxC = 90;
                    }
                }
                else
                {
                    snap.CpuStatusText = string.Format("AMD F10 read err: 0x{0:X8}", hr);
                }
            }
            catch (Exception ex)
            {
                snap.CpuTempAvailable = false;
                snap.CpuStatusText = ex.Message;
            }
        }

        private double GetAmdTctlOffset()
        {
            if (string.IsNullOrEmpty(_cpuName)) return 0.0;
            string n = _cpuName.ToUpperInvariant();
            if (n.Contains("1900X") || n.Contains("1920X") || n.Contains("1950X") ||
                n.Contains("2920X") || n.Contains("2950X") || n.Contains("2970WX") || n.Contains("2990WX"))
                return 27.0;
            if (n.Contains("1600X") || n.Contains("1700X") || n.Contains("1800X"))
                return 20.0;
            if (n.Contains("2600X") || n.Contains("2700X"))
                return 10.0;
            return 0.0;
        }

        private void ReadAmdZenMetrics(SensorSnapshot snap)
        {
            StringBuilder diag = new StringBuilder();
            try
            {
                snap.CpuTjMaxC = 95;
                uint rawTmp;
                if (ReadSmn(AMD_SMN_THM_TCON_CUR_TMP, out rawTmp))
                {
                    bool rangeSel = (rawTmp & (1u << 19)) != 0;
                    double tctl = ((rawTmp >> 21) & 0x7FFu) * 0.125;
                    if (rangeSel) tctl -= 49.0;
                    double tdie = tctl - GetAmdTctlOffset();
                    diag.AppendFormat("SMN 0x59800=0x{0:X8} rangeSel={1} tctl={2:0.0} tdie={3:0.0}; ", rawTmp, rangeSel, tctl, tdie);
                    if (tdie > 0.0 && tdie < 125.0)
                    {
                        snap.CpuTempAvailable = true;
                        snap.CpuTempC = (int)Math.Round(tdie);
                        snap.CpuStatusText = "PawnIO • AMD Tdie";
                    }
                }

                // Read per-CCD temperatures on Zen 2/3/4/5 (Matisse/Vermeer/Raphael/Granite Ridge)
                uint ccdBase = 0;
                if ((_cpuFamily == 0x17 && _cpuModel == 0x71) || (_cpuFamily == 0x19 && (_cpuModel == 0x01 || _cpuModel == 0x21 || _cpuModel == 0x50)))
                    ccdBase = AMD_SMN_CCD1_TEMP_ZEN2_3;
                else if ((_cpuFamily == 0x19 && _cpuModel == 0x61) || _cpuFamily == 0x1A)
                    ccdBase = AMD_SMN_CCD1_TEMP_ZEN4_5;

                if (ccdBase != 0)
                {
                    List<int> ccdTemps = new List<int>();
                    for (int i = 0; i < 8; i++)
                    {
                        uint ccdRaw;
                        if (ReadSmn(ccdBase + (uint)(i * 4), out ccdRaw))
                        {
                            if ((ccdRaw & 0x800u) != 0)
                            {
                                double ct = (ccdRaw & 0x7FFu) * 0.125 - 49.0;
                                if (ct > 0.0 && ct < 125.0)
                                    ccdTemps.Add((int)Math.Round(ct));
                            }
                        }
                    }
                    if (ccdTemps.Count > 0)
                        snap.CpuCoreTempsC = ccdTemps.ToArray();
                }

                if (!snap.CpuTempAvailable)
                {
                    snap.CpuStatusText = "Не удалось прочитать датчик AMD SMN";
                }

                // Package Power via AMD RAPL MSRs
                if (!_energyUnitRead)
                {
                    ulong unitVal;
                    if (ReadMsr(AMD_MSR_PWR_UNIT, out unitVal))
                    {
                        int esu = (int)((unitVal >> 8) & 0x1F);
                        _energyUnit = 1.0 / (double)(1 << esu);
                        _energyUnitRead = true;
                    }
                }
                if (_energyUnitRead)
                {
                    ulong energyVal;
                    if (ReadMsr(AMD_MSR_PKG_ENERGY_STAT, out energyVal))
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

                // Clock speed via AMD P-state status MSR
                ulong pstat;
                if (ReadMsr(AMD_MSR_HARDWARE_PSTATE_STATUS, out pstat))
                {
                    double ghz = 0.0;
                    if (_cpuFamily >= 0x1A)
                    {
                        uint fid = (uint)(pstat & 0xFFFUL);
                        ghz = fid * 5.0 / 1000.0;
                    }
                    else
                    {
                        uint fid = (uint)(pstat & 0xFFUL);
                        uint dfs = (uint)((pstat >> 8) & 0x3FUL);
                        if (dfs > 0)
                            ghz = (fid * 200.0 / dfs) / 1000.0;
                    }
                    if (ghz >= 0.4 && ghz <= 7.5)
                        snap.CpuClockGhz = ghz;
                }

                snap.CpuDiagnostic = diag.ToString().Trim();
            }
            catch (Exception ex)
            {
                snap.CpuTempAvailable = false;
                snap.CpuStatusText = ex.Message;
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
                if (nvmlDeviceGetPowerUsage(_nvmlDevice, out powerMw) == NVML_SUCCESS && powerMw > 100)
                {
                    snap.GpuPowerW = powerMw / 1000.0;
                }
                else
                {
                    double tdpPct;
                    if (TryReadNvapiPowerPercent(out tdpPct))
                    {
                        snap.GpuPowerPercentAvailable = true;
                        snap.GpuPowerPercent = tdpPct;
                    }
                }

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
                if (_fallbackGpu != null)
                {
                    try { _fallbackGpu.Dispose(); } catch { }
                    _fallbackGpu = null;
                }
                if (_pciMutex != null)
                {
                    try { _pciMutex.Dispose(); } catch { }
                    _pciMutex = null;
                }
            }
        }
    }
}
