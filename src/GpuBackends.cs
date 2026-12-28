using System;
using System.Runtime.InteropServices;

namespace TempTray
{
    internal interface IGpuReader : IDisposable
    {
        bool IsAvailable { get; }
        string StatusLabel { get; }
        bool Read(SensorSnapshot snap);
    }

    internal static class GpuNameHelper
    {
        public static string Shorten(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "GPU";
            string s = raw.Trim()
                .Replace("(R)", "")
                .Replace("(TM)", "")
                .Replace("NVIDIA GeForce ", "")
                .Replace("AMD ", "")
                .Replace("Intel ", "");
            while (s.Contains("  ")) s = s.Replace("  ", " ");
            return string.IsNullOrWhiteSpace(s) ? "GPU" : s.Trim();
        }
    }

    // =========================================================================
    // AMD Radeon GPUs via atiadlxx.dll (ADL2: RX 400/500, Vega, RX 5000-9000,
    // R9/HD 7000, and Ryzen APUs). Loaded dynamically so non-AMD PCs pay zero cost.
    // =========================================================================
    internal sealed class AmdAdlGpuReader : IGpuReader
    {
        private const int ADL_OK = 0;
        private const int ADL_MAX_PATH = 256;
        private const int ADL_PMLOG_MAX_SENSORS = 256;
        private const int ADL_DL_FANCTRL_SPEED_TYPE_PERCENT = 1;
        private const int AMD_VENDOR_ID = 0x1002;

        // ADLPMLogSensors indices (official adl_defines.h)
        private const int ADL_PMLOG_CLK_GFXCLK = 1;
        private const int ADL_PMLOG_CLK_MEMCLK = 2;
        private const int ADL_PMLOG_TEMPERATURE_EDGE = 8;
        private const int ADL_PMLOG_FAN_PERCENTAGE = 15;
        private const int ADL_PMLOG_INFO_ACTIVITY_GFX = 19;
        private const int ADL_PMLOG_INFO_ACTIVITY_MEM = 20;
        private const int ADL_PMLOG_ASIC_POWER = 23;
        private const int ADL_PMLOG_TEMPERATURE_HOTSPOT = 27;
        private const int ADL_PMLOG_TEMPERATURE_GFX = 28;
        private const int ADL_PMLOG_GFX_POWER = 30;
        private const int ADL_PMLOG_BOARD_POWER = 73;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        private struct AdapterInfo
        {
            public int iSize;
            public int iAdapterIndex;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = ADL_MAX_PATH)]
            public string strUDID;
            public int iBusNumber;
            public int iDeviceNumber;
            public int iFunctionNumber;
            public int iVendorID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = ADL_MAX_PATH)]
            public string strAdapterName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = ADL_MAX_PATH)]
            public string strDisplayName;
            public int iPresent;
            public int iExist;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = ADL_MAX_PATH)]
            public string strDriverPath;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = ADL_MAX_PATH)]
            public string strDriverPathExt;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = ADL_MAX_PATH)]
            public string strPNPString;
            public int iOSDisplayIndex;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ADLSingleSensorData
        {
            public int supported;
            public int value;
        }

        // Official adl_structures.h layout: size FIRST, then sensors[256]
        [StructLayout(LayoutKind.Sequential)]
        private struct ADLPMLogDataOutput
        {
            public int size;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = ADL_PMLOG_MAX_SENSORS)]
            public ADLSingleSensorData[] sensors;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ADLTemperature
        {
            public int iSize;
            public int iTemperature; // millidegrees Celsius
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ADLPMActivity
        {
            public int iSize;
            public int iEngineClock; // 10 kHz
            public int iMemoryClock; // 10 kHz
            public int iVddc;
            public int iActivityPercent;
            public int iCurrentPerformanceLevel;
            public int iCurrentBusSpeed;
            public int iCurrentBusLanes;
            public int iMaximumBusLanes;
            public int iReserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ADLFanSpeedValue
        {
            public int iSize;
            public int iSpeedType;
            public int iFanSpeed;
            public int iFlags;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        private struct ADLMemoryInfo
        {
            public long iMemorySize;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = ADL_MAX_PATH)]
            public string strMemoryType;
            public long iMemoryBandwidth;
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate IntPtr AdlMallocDelegate(int size);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Adl2CreateDelegate(AdlMallocDelegate callback, int iEnumConnectedAdapters, out IntPtr context);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Adl2DestroyDelegate(IntPtr context);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Adl2NumAdaptersDelegate(IntPtr context, out int numAdapters);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Adl2AdapterInfoDelegate(IntPtr context, IntPtr infoBuffer, int inputSize);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Adl2PmLogGetDelegate(IntPtr context, int iAdapterIndex, ref ADLPMLogDataOutput lpDataOutput);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Adl2Od5TempGetDelegate(IntPtr context, int iAdapterIndex, int iThermalControllerIndex, ref ADLTemperature lpTemperature);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Adl2Od5ActivityGetDelegate(IntPtr context, int iAdapterIndex, ref ADLPMActivity lpActivity);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Adl2Od5FanGetDelegate(IntPtr context, int iAdapterIndex, int iThermalControllerIndex, ref ADLFanSpeedValue lpFanSpeedValue);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Adl2MemInfoGetDelegate(IntPtr context, int iAdapterIndex, ref ADLMemoryInfo lpMemoryInfo);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Adl2VramUsageGetDelegate(IntPtr context, int iAdapterIndex, out int usageMb);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadLibrary(string lpFileName);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FreeLibrary(IntPtr hModule);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Ansi)]
        private static extern IntPtr GetProcAddress(IntPtr hModule, string procName);

        private IntPtr _module = IntPtr.Zero;
        private IntPtr _context = IntPtr.Zero;
        private readonly AdlMallocDelegate _mallocDelegate; // keep alive against GC
        private Adl2CreateDelegate _create;
        private Adl2DestroyDelegate _destroy;
        private Adl2NumAdaptersDelegate _numAdapters;
        private Adl2AdapterInfoDelegate _adapterInfo;
        private Adl2PmLogGetDelegate _pmLogGet;
        private Adl2Od5TempGetDelegate _od5Temp;
        private Adl2Od5ActivityGetDelegate _od5Activity;
        private Adl2Od5FanGetDelegate _od5Fan;
        private Adl2MemInfoGetDelegate _memInfo;
        private Adl2VramUsageGetDelegate _vramUsage;

        private int _adapterIndex = -1;
        private string _gpuName = "AMD Radeon";
        private string _gpuIdentity;
        private ulong _vramTotalBytes;
        private bool _available;

        public bool IsAvailable { get { return _available; } }
        public string StatusLabel { get { return Loc.T("ADL2 • Активно", "ADL2 • Live"); } }

        public AmdAdlGpuReader()
        {
            _mallocDelegate = new AdlMallocDelegate(Marshal.AllocHGlobal);
            TryInit();
        }

        private void TryInit()
        {
            try
            {
                _module = LoadLibrary("atiadlxx.dll");
                if (_module == IntPtr.Zero) return;

                _create = GetFn<Adl2CreateDelegate>("ADL2_Main_Control_Create");
                _destroy = GetFn<Adl2DestroyDelegate>("ADL2_Main_Control_Destroy");
                _numAdapters = GetFn<Adl2NumAdaptersDelegate>("ADL2_Adapter_NumberOfAdapters_Get");
                _adapterInfo = GetFn<Adl2AdapterInfoDelegate>("ADL2_Adapter_AdapterInfo_Get");
                _pmLogGet = GetFn<Adl2PmLogGetDelegate>("ADL2_New_QueryPMLogData_Get");
                _od5Temp = GetFn<Adl2Od5TempGetDelegate>("ADL2_Overdrive5_Temperature_Get");
                _od5Activity = GetFn<Adl2Od5ActivityGetDelegate>("ADL2_Overdrive5_CurrentActivity_Get");
                _od5Fan = GetFn<Adl2Od5FanGetDelegate>("ADL2_Overdrive5_FanSpeed_Get");
                _memInfo = GetFn<Adl2MemInfoGetDelegate>("ADL2_Adapter_MemoryInfo_Get");
                _vramUsage = GetFn<Adl2VramUsageGetDelegate>("ADL2_Adapter_VRAMUsage_Get");

                if (_create == null || _destroy == null || _numAdapters == null || _adapterInfo == null) return;
                if (_create(_mallocDelegate, 1, out _context) != ADL_OK || _context == IntPtr.Zero) return;

                int count;
                if (_numAdapters(_context, out count) != ADL_OK || count <= 0 || count > 128) return;

                int structSize = Marshal.SizeOf(typeof(AdapterInfo));
                int totalBytes = structSize * count;
                IntPtr buf = Marshal.AllocHGlobal(totalBytes);
                try
                {
                    // This buffer belongs to our process. Initialize size fields before the SDK fills it.
                    Marshal.Copy(new byte[totalBytes],0,buf,totalBytes);
                    for (int i=0;i<count;i++) Marshal.WriteInt32(buf,i*structSize,structSize);
                    if (_adapterInfo(_context, buf, totalBytes) != ADL_OK) return;

                    int bestIdx = -1;
                    int bestScore = -1;
                    string bestName = "AMD Radeon";
                    string bestIdentity = null;
                    ulong bestVram = 0;

                    for (int i = 0; i < count; i++)
                    {
                        AdapterInfo info = (AdapterInfo)Marshal.PtrToStructure(
                            new IntPtr(buf.ToInt64() + i * structSize),
                            typeof(AdapterInfo));

                        if (info.iVendorID != AMD_VENDOR_ID &&
                            (info.strPNPString ?? "").IndexOf("VEN_1002",StringComparison.OrdinalIgnoreCase)<0 &&
                            (info.strUDID ?? "").IndexOf("VEN_1002",StringComparison.OrdinalIgnoreCase)<0) continue;
                        if (info.iExist == 0 && info.iPresent == 0) continue;

                        int tempTest;
                        if (!TryReadTemp(info.iAdapterIndex, out tempTest)) continue;

                        ulong vram = 0;
                        if (_memInfo != null)
                        {
                            try
                            {
                                ADLMemoryInfo mi = new ADLMemoryInfo();
                                if (_memInfo(_context, info.iAdapterIndex, ref mi) == ADL_OK && mi.iMemorySize > 0 && mi.iMemorySize!=long.MaxValue)
                                    vram = (ulong)mi.iMemorySize;
                            }
                            catch { }
                        }

                        // Prefer discrete GPUs (larger dedicated VRAM) over integrated APUs
                        int score = 10 + (vram >= (1536UL * 1024 * 1024) ? 50 : 0) + (info.iPresent != 0 ? 5 : 0);
                        if (score > bestScore)
                        {
                            bestScore = score;
                            bestIdx = info.iAdapterIndex;
                            bestName = GpuNameHelper.Shorten(info.strAdapterName);
                            bestIdentity = "ADL2:"+info.iBusNumber+":"+info.iDeviceNumber+":"+info.iFunctionNumber+":"+info.iAdapterIndex+":"+(info.strUDID ?? "");
                            bestVram = vram;
                        }
                    }

                    if (bestIdx >= 0)
                    {
                        _adapterIndex = bestIdx;
                        _gpuName = bestName;
                        _gpuIdentity = bestIdentity;
                        _vramTotalBytes = bestVram;
                        _available = true;
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(buf);
                }
            }
            catch
            {
                _available = false;
            }
        }

        private T GetFn<T>(string name) where T : class
        {
            IntPtr p = GetProcAddress(_module, name);
            if (p == IntPtr.Zero) return null;
            return Marshal.GetDelegateForFunctionPointer(p, typeof(T)) as T;
        }

        private bool TryReadTemp(int idx, out int tempC)
        {
            tempC = 0;
            if (_pmLogGet != null)
            {
                try
                {
                    ADLPMLogDataOutput log = new ADLPMLogDataOutput();
                    log.size = Marshal.SizeOf(typeof(ADLPMLogDataOutput));
                    log.sensors = new ADLSingleSensorData[ADL_PMLOG_MAX_SENSORS];
                    if (_pmLogGet(_context, idx, ref log) == ADL_OK && log.sensors != null)
                    {
                        int[] order = new int[] { ADL_PMLOG_TEMPERATURE_EDGE, ADL_PMLOG_TEMPERATURE_GFX, ADL_PMLOG_TEMPERATURE_HOTSPOT };
                        for (int i = 0; i < order.Length; i++)
                        {
                            ADLSingleSensorData s = log.sensors[order[i]];
                            if (s.supported != 0 && s.value > 0 && s.value < 130)
                            {
                                tempC = s.value;
                                return true;
                            }
                        }
                    }
                }
                catch { }
            }

            if (_od5Temp != null)
            {
                try
                {
                    ADLTemperature t = new ADLTemperature();
                    t.iSize = Marshal.SizeOf(typeof(ADLTemperature));
                    if (_od5Temp(_context, idx, 0, ref t) == ADL_OK)
                    {
                        int c = t.iTemperature / 1000;
                        if (c > 0 && c < 130)
                        {
                            tempC = c;
                            return true;
                        }
                    }
                }
                catch { }
            }

            return false;
        }

        public bool Read(SensorSnapshot snap)
        {
            if (!_available || _adapterIndex < 0) return false;
            snap.GpuName = _gpuName;
            snap.GpuIdentity = _gpuIdentity;
            snap.GpuVramTotalBytes = _vramTotalBytes;
            snap.GpuVramTotalAvailable = _vramTotalBytes>0;
            if (_vramUsage!=null && _vramTotalBytes>0)
            {
                try
                {
                    int mb;
                    if (_vramUsage(_context,_adapterIndex,out mb)==ADL_OK && mb>=0)
                    {
                        ulong used=(ulong)mb*1024UL*1024UL;
                        if (used<=_vramTotalBytes) { snap.GpuVramUsedBytes=used; snap.GpuVramAvailable=true; }
                    }
                }
                catch { }
            }

            bool gotTemp = false;
            if (_pmLogGet != null)
            {
                try
                {
                    ADLPMLogDataOutput log = new ADLPMLogDataOutput();
                    log.size = Marshal.SizeOf(typeof(ADLPMLogDataOutput));
                    log.sensors = new ADLSingleSensorData[ADL_PMLOG_MAX_SENSORS];
                    if (_pmLogGet(_context, _adapterIndex, ref log) == ADL_OK && log.sensors != null)
                    {
                        int[] tempIdx = new int[] { ADL_PMLOG_TEMPERATURE_EDGE, ADL_PMLOG_TEMPERATURE_GFX, ADL_PMLOG_TEMPERATURE_HOTSPOT };
                        for (int i = 0; i < tempIdx.Length; i++)
                        {
                            ADLSingleSensorData s = log.sensors[tempIdx[i]];
                            if (s.supported != 0 && s.value > 0 && s.value < 130)
                            {
                                snap.GpuTempC = s.value;
                                snap.GpuTempAvailable = true;
                                gotTemp = true;
                                break;
                            }
                        }
                        if (log.sensors[ADL_PMLOG_INFO_ACTIVITY_GFX].supported != 0 && SensorValue.IsPercent(log.sensors[ADL_PMLOG_INFO_ACTIVITY_GFX].value))
                        { snap.GpuLoadPercent=(uint)log.sensors[ADL_PMLOG_INFO_ACTIVITY_GFX].value; snap.GpuLoadAvailable=true; }
                        if (log.sensors[ADL_PMLOG_INFO_ACTIVITY_MEM].supported != 0 && SensorValue.IsPercent(log.sensors[ADL_PMLOG_INFO_ACTIVITY_MEM].value))
                        { snap.GpuMemLoadPercent=(uint)log.sensors[ADL_PMLOG_INFO_ACTIVITY_MEM].value; snap.GpuMemLoadAvailable=true; }
                        if (log.sensors[ADL_PMLOG_FAN_PERCENTAGE].supported != 0 && SensorValue.IsPercent(log.sensors[ADL_PMLOG_FAN_PERCENTAGE].value))
                        {
                            snap.GpuFanAvailable = true;
                            snap.GpuFanPercent = (uint)log.sensors[ADL_PMLOG_FAN_PERCENTAGE].value;
                        }
                        if (log.sensors[ADL_PMLOG_CLK_GFXCLK].supported != 0 && SensorValue.IsClockMhz(log.sensors[ADL_PMLOG_CLK_GFXCLK].value))
                        { snap.GpuClockMhz=(uint)log.sensors[ADL_PMLOG_CLK_GFXCLK].value; snap.GpuClockAvailable=true; }
                        if (log.sensors[ADL_PMLOG_CLK_MEMCLK].supported != 0 && SensorValue.IsClockMhz(log.sensors[ADL_PMLOG_CLK_MEMCLK].value))
                        { snap.GpuMemClockMhz=(uint)log.sensors[ADL_PMLOG_CLK_MEMCLK].value; snap.GpuMemClockAvailable=true; }

                        // Prefer the actual board sensor when available. Do not equate missing/invalid data with zero.
                        foreach (int idx in new int[]{ADL_PMLOG_BOARD_POWER,ADL_PMLOG_ASIC_POWER,ADL_PMLOG_GFX_POWER})
                        {
                            ADLSingleSensorData power=log.sensors[idx];
                            if (power.supported!=0 && power.value>=0 && power.value<=1500)
                            { snap.GpuPowerAvailable=true; snap.GpuPowerW=power.value; break; }
                        }
                    }
                }
                catch { }
            }

            // Legacy Overdrive5 fallback (RX 400/500, R9, HD 7000)
            if (!gotTemp && _od5Temp != null)
            {
                try
                {
                    ADLTemperature t = new ADLTemperature();
                    t.iSize = Marshal.SizeOf(typeof(ADLTemperature));
                    if (_od5Temp(_context, _adapterIndex, 0, ref t) == ADL_OK)
                    {
                        int c = t.iTemperature / 1000;
                        if (c > 0 && c < 130)
                        {
                            snap.GpuTempC = c;
                            snap.GpuTempAvailable = true;
                            gotTemp = true;
                        }
                    }
                }
                catch { }
            }
            if ((!snap.GpuLoadAvailable || !snap.GpuClockAvailable || !snap.GpuMemClockAvailable) && _od5Activity != null)
            {
                try
                {
                    ADLPMActivity act = new ADLPMActivity();
                    act.iSize = Marshal.SizeOf(typeof(ADLPMActivity));
                    if (_od5Activity(_context, _adapterIndex, ref act) == ADL_OK)
                    {
                        if (!snap.GpuLoadAvailable && SensorValue.IsPercent(act.iActivityPercent))
                        { snap.GpuLoadPercent=(uint)act.iActivityPercent; snap.GpuLoadAvailable=true; }
                        if (!snap.GpuClockAvailable && SensorValue.IsClockMhz(act.iEngineClock / 100.0))
                        { snap.GpuClockMhz=(uint)(act.iEngineClock/100); snap.GpuClockAvailable=true; }
                        if (!snap.GpuMemClockAvailable && SensorValue.IsClockMhz(act.iMemoryClock / 100.0))
                        { snap.GpuMemClockMhz=(uint)(act.iMemoryClock/100); snap.GpuMemClockAvailable=true; }
                    }
                }
                catch { }
            }
            if (!snap.GpuFanAvailable && _od5Fan != null)
            {
                try
                {
                    ADLFanSpeedValue fv = new ADLFanSpeedValue();
                    fv.iSize = Marshal.SizeOf(typeof(ADLFanSpeedValue));
                    fv.iSpeedType = ADL_DL_FANCTRL_SPEED_TYPE_PERCENT;
                    if (_od5Fan(_context, _adapterIndex, 0, ref fv) == ADL_OK && fv.iFanSpeed >= 0 && fv.iFanSpeed <= 100)
                    {
                        snap.GpuFanAvailable = true;
                        snap.GpuFanPercent = (uint)fv.iFanSpeed;
                    }
                }
                catch { }
            }

            if (gotTemp || snap.GpuLoadAvailable || snap.GpuMemLoadAvailable || snap.GpuVramAvailable ||
                snap.GpuPowerAvailable || snap.GpuFanAvailable || snap.GpuClockAvailable || snap.GpuMemClockAvailable)
            {
                snap.GpuStatusText = StatusLabel;
                return true;
            }
            return false;
        }

        public void Dispose()
        {
            if (_context != IntPtr.Zero && _destroy != null)
            {
                try { _destroy(_context); } catch { }
                _context = IntPtr.Zero;
            }
            _available = false;
            if (_module!=IntPtr.Zero) { try { FreeLibrary(_module); } catch { } _module=IntPtr.Zero; }
        }
    }

    // =========================================================================
    // Intel Arc / Iris Xe / UHD GPUs via ControlLib.dll (Intel IGCL).
    // Loaded dynamically so non-Intel-GPU PCs pay zero cost.
    // =========================================================================
    internal sealed class IntelIgclGpuReader : IGpuReader
    {
        private const int CTL_RESULT_SUCCESS = 0;
        private const uint CTL_INIT_FLAG_USE_LEVEL_ZERO = 1;
        private const int CTL_DEVICE_TYPE_GRAPHICS = 1;
        private const uint CTL_ADAPTER_PROPERTIES_FLAG_INTEGRATED = 1;
        private const int CTL_TEMP_SENSORS_GLOBAL = 0;
        private const int CTL_TEMP_SENSORS_GPU = 1;
        private const int CTL_FAN_SPEED_UNITS_PERCENT = 1;
        private const int CTL_MAX_DEVICE_NAME_LEN = 100;
        private const int CTL_MAX_RESERVED_SIZE = 108;

        [StructLayout(LayoutKind.Sequential)]
        private struct ctl_application_id_t
        {
            public uint Data1;
            public ushort Data2;
            public ushort Data3;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
            public byte[] Data4;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ctl_init_args_t
        {
            public uint Size;
            public byte Version;
            public uint AppVersion;
            public uint flags;
            public uint SupportedVersion;
            public ctl_application_id_t ApplicationUID;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ctl_firmware_version_t
        {
            public ulong major_version;
            public ulong minor_version;
            public ulong build_number;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ctl_adapter_bdf_t
        {
            public byte bus;
            public byte device;
            public byte function;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        private struct ctl_device_adapter_properties_t
        {
            public uint Size;
            public byte Version;
            public IntPtr pDeviceID;
            public uint device_id_size;
            public int device_type;
            public uint supported_subfunction_flags;
            public ulong driver_version;
            public ctl_firmware_version_t firmware_version;
            public uint pci_vendor_id;
            public uint pci_device_id;
            public uint rev_id;
            public uint num_eus_per_sub_slice;
            public uint num_sub_slices_per_slice;
            public uint num_slices;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = CTL_MAX_DEVICE_NAME_LEN)]
            public string name;
            public uint graphics_adapter_properties;
            public uint Frequency;
            public ushort pci_subsys_id;
            public ushort pci_subsys_vendor_id;
            public ctl_adapter_bdf_t adapter_bdf;
            public uint num_xe_cores;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = CTL_MAX_RESERVED_SIZE)]
            public byte[] reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ctl_temp_properties_t
        {
            public uint Size;
            public byte Version;
            public int type;
            public double maxTemperature;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ctl_power_energy_counter_t
        {
            public uint Size;
            public byte Version;
            public ulong energy;    // microjoules
            public ulong timestamp; // microseconds
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ctl_freq_state_t
        {
            public uint Size;
            public byte Version;
            public double currentVoltage;
            public double request;
            public double tdp;
            public double efficient;
            public double actual;
            public uint throttleReasons;
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int CtlInitDelegate(ref ctl_init_args_t pInitArgs, ref IntPtr phAPIHandle);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int CtlCloseDelegate(IntPtr hAPIHandle);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int CtlEnumDevicesDelegate(IntPtr hAPIHandle, ref uint pCount, [Out] IntPtr[] phDevices);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int CtlGetDevPropsDelegate(IntPtr hDAhandle, ref ctl_device_adapter_properties_t pProperties);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int CtlEnumTempDelegate(IntPtr hDAhandle, ref uint pCount, [Out] IntPtr[] phTemperature);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int CtlTempPropsDelegate(IntPtr hTemperature, ref ctl_temp_properties_t pProperties);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int CtlTempStateDelegate(IntPtr hTemperature, out double pTemperature);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int CtlEnumFanDelegate(IntPtr hDAhandle, ref uint pCount, [Out] IntPtr[] phFan);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int CtlFanStateDelegate(IntPtr hFan, int units, out int pSpeed);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int CtlEnumPwrDelegate(IntPtr hDAhandle, ref uint pCount, [Out] IntPtr[] phPower);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int CtlPwrEnergyDelegate(IntPtr hPower, ref ctl_power_energy_counter_t pEnergy);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int CtlEnumFreqDelegate(IntPtr hDAhandle, ref uint pCount, [Out] IntPtr[] phFrequency);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int CtlFreqStateDelegate(IntPtr hFrequency, ref ctl_freq_state_t pState);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadLibrary(string lpFileName);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FreeLibrary(IntPtr hModule);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Ansi)]
        private static extern IntPtr GetProcAddress(IntPtr hModule, string procName);

        private IntPtr _module = IntPtr.Zero;
        private IntPtr _apiHandle = IntPtr.Zero;
        private IntPtr _tempHandle = IntPtr.Zero;
        private IntPtr _fanHandle = IntPtr.Zero;
        private IntPtr _pwrHandle = IntPtr.Zero;
        private IntPtr _freqHandle = IntPtr.Zero;

        private CtlCloseDelegate _close;
        private CtlTempStateDelegate _tempState;
        private CtlFanStateDelegate _fanState;
        private CtlPwrEnergyDelegate _pwrEnergy;
        private CtlFreqStateDelegate _freqState;

        private string _gpuName = "Intel GPU";
        private string _gpuIdentity;
        private bool _available;
        private ulong _lastEnergy;
        private ulong _lastEnergyTs;

        public bool IsAvailable { get { return _available; } }
        public string StatusLabel { get { return Loc.T("IGCL • Активно", "IGCL • Live"); } }

        public IntelIgclGpuReader()
        {
            TryInit();
        }

        private T GetFn<T>(string name) where T : class
        {
            IntPtr p = GetProcAddress(_module, name);
            if (p == IntPtr.Zero) return null;
            return Marshal.GetDelegateForFunctionPointer(p, typeof(T)) as T;
        }

        private void TryInit()
        {
            try
            {
                _module = LoadLibrary("ControlLib.dll");
                if (_module == IntPtr.Zero) return;

                CtlInitDelegate init = GetFn<CtlInitDelegate>("ctlInit");
                _close = GetFn<CtlCloseDelegate>("ctlClose");
                CtlEnumDevicesDelegate enumDevs = GetFn<CtlEnumDevicesDelegate>("ctlEnumerateDevices");
                CtlGetDevPropsDelegate devProps = GetFn<CtlGetDevPropsDelegate>("ctlGetDeviceProperties");
                CtlEnumTempDelegate enumTemp = GetFn<CtlEnumTempDelegate>("ctlEnumTemperatureSensors");
                CtlTempPropsDelegate tempProps = GetFn<CtlTempPropsDelegate>("ctlTemperatureGetProperties");
                _tempState = GetFn<CtlTempStateDelegate>("ctlTemperatureGetState");
                CtlEnumFanDelegate enumFan = GetFn<CtlEnumFanDelegate>("ctlEnumFans");
                _fanState = GetFn<CtlFanStateDelegate>("ctlFanGetState");
                CtlEnumPwrDelegate enumPwr = GetFn<CtlEnumPwrDelegate>("ctlEnumPowerDomains");
                _pwrEnergy = GetFn<CtlPwrEnergyDelegate>("ctlPowerGetEnergyCounter");
                CtlEnumFreqDelegate enumFreq = GetFn<CtlEnumFreqDelegate>("ctlEnumFrequencyDomains");
                _freqState = GetFn<CtlFreqStateDelegate>("ctlFrequencyGetState");

                if (init == null || _close == null || enumDevs == null || enumTemp == null || _tempState == null) return;

                ctl_init_args_t args = new ctl_init_args_t();
                args.Size = (uint)Marshal.SizeOf(typeof(ctl_init_args_t));
                args.Version = 0;
                args.AppVersion = (1u << 16) | 0u;
                args.flags = CTL_INIT_FLAG_USE_LEVEL_ZERO;
                args.ApplicationUID.Data4 = new byte[8];

                int rc = init(ref args, ref _apiHandle);
                if (rc != CTL_RESULT_SUCCESS && rc != 1)
                {
                    args.flags = 0;
                    _apiHandle = IntPtr.Zero;
                    rc = init(ref args, ref _apiHandle);
                    if (rc != CTL_RESULT_SUCCESS && rc != 1) return;
                }

                uint devCount = 0;
                if (enumDevs(_apiHandle, ref devCount, null) != CTL_RESULT_SUCCESS || devCount == 0 || devCount > 128) return;
                IntPtr[] devs = new IntPtr[devCount];
                if (enumDevs(_apiHandle, ref devCount, devs) != CTL_RESULT_SUCCESS) return;

                IntPtr bestDev = IntPtr.Zero;
                IntPtr bestTemp = IntPtr.Zero;
                int bestScore = -1;
                string bestName = "Intel GPU";
                string bestIdentity = null;

                for (int i = 0; i < devCount && i<devs.Length; i++)
                {
                    IntPtr d = devs[i];
                    if (d == IntPtr.Zero) continue;

                    bool isDiscrete = false;
                    string dName = "Intel GPU";
                    string identity="IGCL:"+d.ToInt64().ToString("X");
                    if (devProps != null)
                    {
                        ctl_device_adapter_properties_t props = new ctl_device_adapter_properties_t();
                        props.Size = (uint)Marshal.SizeOf(typeof(ctl_device_adapter_properties_t));
                        props.Version = 0;
                        props.reserved = new byte[CTL_MAX_RESERVED_SIZE];
                        if (devProps(d, ref props) == CTL_RESULT_SUCCESS)
                        {
                            if (props.device_type != CTL_DEVICE_TYPE_GRAPHICS) continue;
                            identity="IGCL:"+props.pci_vendor_id+":"+props.pci_device_id+":"+props.adapter_bdf.bus+":"+props.adapter_bdf.device+":"+props.adapter_bdf.function+":"+d.ToInt64().ToString("X");
                            isDiscrete = (props.graphics_adapter_properties & CTL_ADAPTER_PROPERTIES_FLAG_INTEGRATED) == 0;
                            if (!string.IsNullOrWhiteSpace(props.name))
                                dName = GpuNameHelper.Shorten(props.name);
                        }
                    }

                    uint tCount = 0;
                    if (enumTemp(d, ref tCount, null) != CTL_RESULT_SUCCESS || tCount == 0 || tCount > 128) continue;
                    IntPtr[] tHandles = new IntPtr[tCount];
                    if (enumTemp(d, ref tCount, tHandles) != CTL_RESULT_SUCCESS) continue;

                    IntPtr chosenTemp = IntPtr.Zero;
                    for (int t = 0; t < tCount && t<tHandles.Length; t++)
                    {
                        double testC;
                        if (_tempState(tHandles[t], out testC) != CTL_RESULT_SUCCESS || !SensorValue.IsTemperature(testC))
                            continue;
                        if (chosenTemp == IntPtr.Zero) chosenTemp = tHandles[t];
                        if (tempProps != null)
                        {
                            ctl_temp_properties_t tp = new ctl_temp_properties_t();
                            tp.Size = (uint)Marshal.SizeOf(typeof(ctl_temp_properties_t));
                            tp.Version = 0;
                            if (tempProps(tHandles[t], ref tp) == CTL_RESULT_SUCCESS)
                            {
                                if (tp.type == CTL_TEMP_SENSORS_GPU)
                                {
                                    chosenTemp = tHandles[t];
                                    break;
                                }
                                if (tp.type == CTL_TEMP_SENSORS_GLOBAL)
                                    chosenTemp = tHandles[t];
                            }
                        }
                    }

                    if (chosenTemp == IntPtr.Zero) continue;
                    int score = isDiscrete ? 50 : 10;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestDev = d;
                        bestTemp = chosenTemp;
                        bestName = dName;
                        bestIdentity = identity;
                    }
                }

                if (bestDev == IntPtr.Zero || bestTemp == IntPtr.Zero) return;

                _tempHandle = bestTemp;
                _gpuName = bestName;
                _gpuIdentity = bestIdentity;

                if (enumFan != null && _fanState != null)
                {
                    uint c = 0;
                    if (enumFan(bestDev, ref c, null) == CTL_RESULT_SUCCESS && c > 0 && c<=128)
                    {
                        IntPtr[] f = new IntPtr[c];
                        if (enumFan(bestDev, ref c, f) == CTL_RESULT_SUCCESS) _fanHandle = f[0];
                    }
                }
                if (enumPwr != null && _pwrEnergy != null)
                {
                    uint c = 0;
                    if (enumPwr(bestDev, ref c, null) == CTL_RESULT_SUCCESS && c > 0 && c<=128)
                    {
                        IntPtr[] p = new IntPtr[c];
                        if (enumPwr(bestDev, ref c, p) == CTL_RESULT_SUCCESS) _pwrHandle = p[0];
                    }
                }
                if (enumFreq != null && _freqState != null)
                {
                    uint c = 0;
                    if (enumFreq(bestDev, ref c, null) == CTL_RESULT_SUCCESS && c > 0 && c<=128)
                    {
                        IntPtr[] fq = new IntPtr[c];
                        if (enumFreq(bestDev, ref c, fq) == CTL_RESULT_SUCCESS) _freqHandle = fq[0];
                    }
                }

                _available = true;
            }
            catch
            {
                _available = false;
            }
        }

        public bool Read(SensorSnapshot snap)
        {
            if (!_available || _tempHandle == IntPtr.Zero) return false;
            snap.GpuName = _gpuName;
            snap.GpuIdentity = _gpuIdentity;

            try
            {
                double tempC;
                if (_tempState(_tempHandle,out tempC)==CTL_RESULT_SUCCESS && SensorValue.IsTemperature(tempC))
                { snap.GpuTempAvailable=true; snap.GpuTempC=(int)Math.Round(tempC); }
            }
            catch { }

            if (_fanHandle != IntPtr.Zero && _fanState != null)
            {
                try
                {
                    int pct;
                    if (_fanState(_fanHandle, CTL_FAN_SPEED_UNITS_PERCENT, out pct) == CTL_RESULT_SUCCESS && pct >= 0 && pct <= 100)
                    {
                        snap.GpuFanAvailable = true;
                        snap.GpuFanPercent = (uint)pct;
                    }
                }
                catch { }
            }

            if (_pwrHandle != IntPtr.Zero && _pwrEnergy != null)
            {
                try
                {
                    ctl_power_energy_counter_t ec = new ctl_power_energy_counter_t();
                    ec.Size = (uint)Marshal.SizeOf(typeof(ctl_power_energy_counter_t));
                    ec.Version = 0;
                    if (_pwrEnergy(_pwrHandle, ref ec) == CTL_RESULT_SUCCESS)
                    {
                        if (_lastEnergyTs > 0 && ec.timestamp > _lastEnergyTs && ec.energy >= _lastEnergy)
                        {
                            double dtSec = (ec.timestamp - _lastEnergyTs) / 1000000.0;
                            if (dtSec >= 0.2 && dtSec <= 30.0)
                            {
                                double w = (ec.energy - _lastEnergy) / 1000000.0 / dtSec;
                                if (SensorValue.IsFinite(w) && w >= 0 && w <= 700)
                                { snap.GpuPowerW=w; snap.GpuPowerAvailable=true; }
                            }
                        }
                        _lastEnergy = ec.energy;
                        _lastEnergyTs = ec.timestamp;
                    }
                    else _lastEnergyTs=0;
                }
                catch { _lastEnergyTs=0; }
            }

            if (_freqHandle != IntPtr.Zero && _freqState != null)
            {
                try
                {
                    ctl_freq_state_t fs = new ctl_freq_state_t();
                    fs.Size = (uint)Marshal.SizeOf(typeof(ctl_freq_state_t));
                    fs.Version = 0;
                    if (_freqState(_freqHandle, ref fs) == CTL_RESULT_SUCCESS && SensorValue.IsClockMhz(fs.actual))
                    { snap.GpuClockMhz = (uint)Math.Round(fs.actual); snap.GpuClockAvailable=true; }
                }
                catch { }
            }

            bool gotMetric=snap.GpuTempAvailable || snap.GpuFanAvailable || snap.GpuPowerAvailable || snap.GpuClockAvailable;
            if (gotMetric) snap.GpuStatusText=StatusLabel;
            return gotMetric;
        }

        public void Dispose()
        {
            if (_apiHandle != IntPtr.Zero && _close != null)
            {
                try { _close(_apiHandle); } catch { }
                _apiHandle = IntPtr.Zero;
            }
            _available = false;
            if (_module!=IntPtr.Zero) { try { FreeLibrary(_module); } catch { } _module=IntPtr.Zero; }
        }
    }
}
