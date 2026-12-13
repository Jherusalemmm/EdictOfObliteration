using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace SistemKontrolMerkezi.Services;

/// <summary>
/// Çekirdek sürücüsü eklemeden, sistemde kurulu resmi ekran kartı sürücüsünün kullanıcı modu
/// kütüphaneleri üzerinden (AMD atiadlxx.dll ADL2, NVIDIA nvml.dll veya nvidia-smi.exe)
/// GPU sıcaklığı (°C) ve GPU kullanımını (%) güvenli biçimde okur.
/// </summary>
internal sealed class GpuSensorProvider : IDisposable
{
    private readonly object _lock = new();
    private readonly IProcessRunner _processRunner;
    private readonly CancellationTokenSource _disposeCts = new();
    private AmdAdlReader? _amdReader;
    private NvidiaNvmlReader? _nvmlReader;
    private string? _nvidiaSmiPath;
    private bool _initialized;
    private bool _disposed;

    internal GpuSensorProvider(IProcessRunner? processRunner = null)
    {
        _processRunner = processRunner ?? new ProcessRunner();
    }

    public async Task<(double? Temperature, double? Utilization)> ReadAsync()
    {
        string? smiPath;
        CancellationToken shutdownToken;

        lock (_lock)
        {
            if (_disposed)
            {
                return default;
            }

            EnsureInitializedLocked();

            // 1) NVIDIA resmi kullanıcı modu kütüphanesi (nvml.dll)
            if (_nvmlReader is not null && _nvmlReader.TryRead(out double? temperatureC, out double? utilizationPercent))
            {
                return (temperatureC, utilizationPercent);
            }

            // 2) AMD resmi kullanıcı modu Display Library (atiadlxx.dll — PMLog / OverdriveN / Overdrive5)
            if (_amdReader is not null && _amdReader.TryRead(out temperatureC, out utilizationPercent))
            {
                return (temperatureC, utilizationPercent);
            }

            smiPath = _nvidiaSmiPath;
            shutdownToken = _disposeCts.Token;
        }

        // 3) NVIDIA CLI yedeği (kilit dışında çalıştırılır)
        return string.IsNullOrWhiteSpace(smiPath)
            ? default
            : await ReadNvidiaSmiAsync(smiPath, shutdownToken).ConfigureAwait(false);
    }

    private void EnsureInitializedLocked()
    {
        if (_initialized)
        {
            return;
        }
        _initialized = true;

        _nvmlReader = NvidiaNvmlReader.TryCreate();
        if (_nvmlReader is null)
        {
            _nvidiaSmiPath = SystemTools.ResolveNvidiaSmiPath();
        }

        _amdReader = AmdAdlReader.TryCreate();
    }

    private async Task<(double? Temperature, double? Utilization)> ReadNvidiaSmiAsync(
        string path, CancellationToken shutdownToken)
    {
        if (shutdownToken.IsCancellationRequested)
        {
            return default;
        }

        CancellationTokenSource timeout;
        try
        {
            timeout = CancellationTokenSource.CreateLinkedTokenSource(shutdownToken);
        }
        catch (ObjectDisposedException)
        {
            return default;
        }

        using (timeout)
        {
            timeout.CancelAfter(1500);
            var result = await _processRunner.RunAsync(
                path,
                ["--query-gpu=temperature.gpu,utilization.gpu", "--format=csv,noheader,nounits"],
                outputEncoding: Encoding.UTF8,
                cancellationToken: timeout.Token).ConfigureAwait(false);
            if (!result.IsSuccess || timeout.IsCancellationRequested)
            {
                return default;
            }

            string? firstLine = result.StandardOutput
                .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault();
            if (string.IsNullOrWhiteSpace(firstLine))
            {
                return default;
            }

            string[] parts = firstLine.Split(',');
            double? temperature = double.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double parsedTemp)
                && parsedTemp is >= 10d and <= 120d ? parsedTemp : null;
            double? utilization = parts.Length >= 2
                && double.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double parsedUtil)
                && double.IsFinite(parsedUtil) ? Math.Clamp(parsedUtil, 0d, 100d) : null;
            return (temperature, utilization);
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            try
            {
                _disposeCts.Cancel();
            }
            catch
            {
                // İptal hatası yoksayılır.
            }
            _amdReader?.Dispose();
            _nvmlReader?.Dispose();
            _amdReader = null;
            _nvmlReader = null;
            _disposeCts.Dispose();
        }
    }

    /// <summary>
    /// Resmi NVIDIA kullanıcı modu kütüphanesi (nvml.dll) okuyucusu.
    /// </summary>
    private sealed class NvidiaNvmlReader : IDisposable
    {
        private const uint NvmlTemperatureGpu = 0;

        [StructLayout(LayoutKind.Sequential)]
        private struct NvmlUtilization
        {
            public uint Gpu;
            public uint Memory;
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvmlInitV2Delegate();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvmlShutdownDelegate();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvmlDeviceGetCountV2Delegate(out uint deviceCount);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvmlDeviceGetHandleByIndexV2Delegate(uint index, out IntPtr device);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvmlDeviceGetTemperatureDelegate(IntPtr device, uint sensorType, out uint temp);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NvmlDeviceGetUtilizationRatesDelegate(IntPtr device, out NvmlUtilization utilization);

        private readonly IntPtr _libraryHandle;
        private readonly NvmlShutdownDelegate _shutdown;
        private readonly NvmlDeviceGetCountV2Delegate _getCount;
        private readonly NvmlDeviceGetHandleByIndexV2Delegate _getHandle;
        private readonly NvmlDeviceGetTemperatureDelegate _getTemp;
        private readonly NvmlDeviceGetUtilizationRatesDelegate? _getUtil;
        private bool _disposed;

        private NvidiaNvmlReader(
            IntPtr libraryHandle,
            NvmlShutdownDelegate shutdown,
            NvmlDeviceGetCountV2Delegate getCount,
            NvmlDeviceGetHandleByIndexV2Delegate getHandle,
            NvmlDeviceGetTemperatureDelegate getTemp,
            NvmlDeviceGetUtilizationRatesDelegate? getUtil)
        {
            _libraryHandle = libraryHandle;
            _shutdown = shutdown;
            _getCount = getCount;
            _getHandle = getHandle;
            _getTemp = getTemp;
            _getUtil = getUtil;
        }

        public static NvidiaNvmlReader? TryCreate()
        {
            string[] candidates =
            [
                Path.Combine(Environment.SystemDirectory, "nvml.dll"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NVIDIA Corporation", "NVSMI", "nvml.dll")
            ];

            string? path = candidates.FirstOrDefault(File.Exists);
            if (path is null || !NativeLibrary.TryLoad(path, out IntPtr handle))
            {
                return null;
            }

            try
            {
                if (!TryBind<NvmlInitV2Delegate>(handle, "nvmlInit_v2", out var init)
                    || !TryBind<NvmlShutdownDelegate>(handle, "nvmlShutdown", out var shutdown)
                    || !TryBind<NvmlDeviceGetCountV2Delegate>(handle, "nvmlDeviceGetCount_v2", out var getCount)
                    || !TryBind<NvmlDeviceGetHandleByIndexV2Delegate>(handle, "nvmlDeviceGetHandleByIndex_v2", out var getHandle)
                    || !TryBind<NvmlDeviceGetTemperatureDelegate>(handle, "nvmlDeviceGetTemperature", out var getTemp))
                {
                    NativeLibrary.Free(handle);
                    return null;
                }

                TryBind<NvmlDeviceGetUtilizationRatesDelegate>(handle, "nvmlDeviceGetUtilizationRates", out var getUtil);

                if (init() != 0)
                {
                    NativeLibrary.Free(handle);
                    return null;
                }

                return new NvidiaNvmlReader(handle, shutdown, getCount, getHandle, getTemp, getUtil);
            }
            catch
            {
                NativeLibrary.Free(handle);
                return null;
            }
        }

        public bool TryRead(out double? tempC, out double? utilizationPercent)
        {
            tempC = null;
            utilizationPercent = null;
            if (_disposed)
            {
                return false;
            }

            try
            {
                if (_getCount(out uint count) != 0 || count == 0)
                {
                    return false;
                }

                for (uint i = 0; i < count; i++)
                {
                    if (_getHandle(i, out IntPtr device) != 0)
                    {
                        continue;
                    }

                    if (_getTemp(device, NvmlTemperatureGpu, out uint rawTemp) == 0 && rawTemp is >= 10 and <= 125)
                    {
                        tempC = rawTemp;
                    }

                    if (_getUtil is not null && _getUtil(device, out var util) == 0)
                    {
                        utilizationPercent = Math.Clamp(util.Gpu, 0u, 100u);
                    }

                    if (tempC is not null || utilizationPercent is not null)
                    {
                        return true;
                    }
                }
            }
            catch
            {
                // Güvenli düşüş
            }

            return false;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            try
            {
                _shutdown();
            }
            catch
            {
                // Yoksayılır
            }
            NativeLibrary.Free(_libraryHandle);
        }
    }

    /// <summary>
    /// Resmi AMD Radeon kullanıcı modu Display Library (atiadlxx.dll — ADL2) okuyucusu.
    /// Modern RDNA (PMLog) ile klasik GCN/Polaris/Vega (OverdriveN / Overdrive5) kartlarını destekler.
    /// </summary>
    private sealed class AmdAdlReader : IDisposable
    {
        private const int AdlOk = 0;
        private const int AdlPmlogMaxSensors = 256;
        private const int AdlPmlogTemperatureEdge = 8;
        private const int AdlPmlogInfoActivityGfx = 19;
        private const int AdlPmlogTemperatureHotspot = 27;
        private const int AdlOdNTempTypeEdge = 1;

        [StructLayout(LayoutKind.Sequential)]
        private struct AdlSingleSensorData
        {
            public int Supported;
            public int Value;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct AdlPmLogDataOutput
        {
            public int Size;

            [MarshalAs(UnmanagedType.ByValArray, SizeConst = AdlPmlogMaxSensors)]
            public AdlSingleSensorData[] Sensors;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct AdlTemperature
        {
            public int Size;
            public int Temperature;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct AdlPmActivity
        {
            public int Size;
            public int EngineClock;
            public int MemoryClock;
            public int Vddc;
            public int ActivityPercent;
            public int CurrentPerformanceLevel;
            public int CurrentBusSpeed;
            public int CurrentBusLanes;
            public int MaximumBusLanes;
            public int Reserved;
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate IntPtr AdlMainMallocCallback(int size);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Adl2MainControlCreateDelegate(AdlMainMallocCallback callback, int enumConnectedAdapters, out IntPtr context);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Adl2MainControlDestroyDelegate(IntPtr context);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Adl2AdapterNumberOfAdaptersGetDelegate(IntPtr context, out int numAdapters);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Adl2AdapterActiveGetDelegate(IntPtr context, int adapterIndex, out int status);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Adl2NewQueryPmLogDataGetDelegate(IntPtr context, int adapterIndex, ref AdlPmLogDataOutput dataOutput);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Adl2OverdriveNTemperatureGetDelegate(IntPtr context, int adapterIndex, int tempType, out int temperatureMilliC);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Adl2Overdrive5TemperatureGetDelegate(IntPtr context, int adapterIndex, int thermalControllerIndex, ref AdlTemperature temperature);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int Adl2Overdrive5CurrentActivityGetDelegate(IntPtr context, int adapterIndex, ref AdlPmActivity activity);

        private readonly IntPtr _libraryHandle;
        private readonly IntPtr _context;
        private readonly AdlMainMallocCallback _mallocDelegate; // GC toplanmasını önlemek için elde tutulur
        private readonly Adl2MainControlDestroyDelegate _destroy;
        private readonly Adl2AdapterNumberOfAdaptersGetDelegate _getAdapterCount;
        private readonly Adl2AdapterActiveGetDelegate? _getAdapterActive;
        private readonly Adl2NewQueryPmLogDataGetDelegate? _queryPmLog;
        private readonly Adl2OverdriveNTemperatureGetDelegate? _odNTemp;
        private readonly Adl2Overdrive5TemperatureGetDelegate? _od5Temp;
        private readonly Adl2Overdrive5CurrentActivityGetDelegate? _od5Activity;
        private bool _disposed;

        private AmdAdlReader(
            IntPtr libraryHandle,
            IntPtr context,
            AdlMainMallocCallback mallocDelegate,
            Adl2MainControlDestroyDelegate destroy,
            Adl2AdapterNumberOfAdaptersGetDelegate getAdapterCount,
            Adl2AdapterActiveGetDelegate? getAdapterActive,
            Adl2NewQueryPmLogDataGetDelegate? queryPmLog,
            Adl2OverdriveNTemperatureGetDelegate? odNTemp,
            Adl2Overdrive5TemperatureGetDelegate? od5Temp,
            Adl2Overdrive5CurrentActivityGetDelegate? od5Activity)
        {
            _libraryHandle = libraryHandle;
            _context = context;
            _mallocDelegate = mallocDelegate;
            _destroy = destroy;
            _getAdapterCount = getAdapterCount;
            _getAdapterActive = getAdapterActive;
            _queryPmLog = queryPmLog;
            _odNTemp = odNTemp;
            _od5Temp = od5Temp;
            _od5Activity = od5Activity;
        }

        public static AmdAdlReader? TryCreate()
        {
            string dllPath = Path.Combine(Environment.SystemDirectory, "atiadlxx.dll");
            if (!File.Exists(dllPath) || !NativeLibrary.TryLoad(dllPath, out IntPtr handle))
            {
                return null;
            }

            try
            {
                if (!TryBind<Adl2MainControlCreateDelegate>(handle, "ADL2_Main_Control_Create", out var create)
                    || !TryBind<Adl2MainControlDestroyDelegate>(handle, "ADL2_Main_Control_Destroy", out var destroy)
                    || !TryBind<Adl2AdapterNumberOfAdaptersGetDelegate>(handle, "ADL2_Adapter_NumberOfAdapters_Get", out var getCount))
                {
                    NativeLibrary.Free(handle);
                    return null;
                }

                TryBind<Adl2AdapterActiveGetDelegate>(handle, "ADL2_Adapter_Active_Get", out var getActive);
                TryBind<Adl2NewQueryPmLogDataGetDelegate>(handle, "ADL2_New_QueryPMLogData_Get", out var queryPmLog);
                TryBind<Adl2OverdriveNTemperatureGetDelegate>(handle, "ADL2_OverdriveN_Temperature_Get", out var odNTemp);
                TryBind<Adl2Overdrive5TemperatureGetDelegate>(handle, "ADL2_Overdrive5_Temperature_Get", out var od5Temp);
                TryBind<Adl2Overdrive5CurrentActivityGetDelegate>(handle, "ADL2_Overdrive5_CurrentActivity_Get", out var od5Activity);

                AdlMainMallocCallback mallocCb = size => Marshal.AllocHGlobal(Math.Max(1, size));
                if (create(mallocCb, 0, out IntPtr context) != AdlOk || context == IntPtr.Zero)
                {
                    NativeLibrary.Free(handle);
                    return null;
                }

                return new AmdAdlReader(
                    handle,
                    context,
                    mallocCb,
                    destroy,
                    getCount,
                    getActive,
                    queryPmLog,
                    odNTemp,
                    od5Temp,
                    od5Activity);
            }
            catch
            {
                NativeLibrary.Free(handle);
                return null;
            }
        }

        public bool TryRead(out double? tempC, out double? utilizationPercent)
        {
            tempC = null;
            utilizationPercent = null;
            if (_disposed)
            {
                return false;
            }

            try
            {
                if (_getAdapterCount(_context, out int count) != AdlOk || count <= 0)
                {
                    return false;
                }

                // Önce aktif ekran bağdaştırıcılarını, gerekirse diğerlerini dene
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int i = 0; i < Math.Min(count, 16); i++)
                    {
                        if (pass == 0 && _getAdapterActive is not null)
                        {
                            if (_getAdapterActive(_context, i, out int activeStatus) != AdlOk || activeStatus == 0)
                            {
                                continue;
                            }
                        }

                        if (TryReadAdapter(i, out double? candidateTemp, out double? candidateUtil))
                        {
                            tempC ??= candidateTemp;
                            utilizationPercent ??= candidateUtil;
                            if (tempC is not null && utilizationPercent is not null)
                            {
                                return true;
                            }
                        }
                    }

                    if (tempC is not null || utilizationPercent is not null)
                    {
                        return true;
                    }
                }
            }
            catch
            {
                // Güvenli düşüş
            }

            return tempC is not null || utilizationPercent is not null;
        }

        private bool TryReadAdapter(int adapterIndex, out double? tempC, out double? utilizationPercent)
        {
            tempC = null;
            utilizationPercent = null;

            // 1) RDNA 1/2/3/4 (Overdrive 8+): PMLog sensör paketi
            if (_queryPmLog is not null)
            {
                var pmLog = new AdlPmLogDataOutput
                {
                    Size = Marshal.SizeOf<AdlPmLogDataOutput>(),
                    Sensors = new AdlSingleSensorData[AdlPmlogMaxSensors]
                };

                if (_queryPmLog(_context, adapterIndex, ref pmLog) == AdlOk && pmLog.Sensors is { Length: > AdlPmlogTemperatureHotspot })
                {
                    var edge = pmLog.Sensors[AdlPmlogTemperatureEdge];
                    if (edge.Supported != 0 && edge.Value is >= 10 and <= 125)
                    {
                        tempC = edge.Value;
                    }
                    else
                    {
                        var hotspot = pmLog.Sensors[AdlPmlogTemperatureHotspot];
                        if (hotspot.Supported != 0 && hotspot.Value is >= 10 and <= 125)
                        {
                            tempC = hotspot.Value;
                        }
                    }

                    var gfxAct = pmLog.Sensors[AdlPmlogInfoActivityGfx];
                    if (gfxAct.Supported != 0 && gfxAct.Value is >= 0 and <= 100)
                    {
                        utilizationPercent = gfxAct.Value;
                    }
                }
            }

            // 2) OverdriveN (Polaris / Vega / RX 400-500)
            if (tempC is null && _odNTemp is not null)
            {
                if (_odNTemp(_context, adapterIndex, AdlOdNTempTypeEdge, out int milliC) == AdlOk)
                {
                    double c = milliC > 200 ? milliC / 1000d : milliC;
                    if (c is >= 10d and <= 125d)
                    {
                        tempC = c;
                    }
                }
            }

            // 3) Overdrive5 yedeği
            if (tempC is null && _od5Temp is not null)
            {
                var od5 = new AdlTemperature { Size = Marshal.SizeOf<AdlTemperature>() };
                if (_od5Temp(_context, adapterIndex, 0, ref od5) == AdlOk)
                {
                    double c = od5.Temperature / 1000d;
                    if (c is >= 10d and <= 125d)
                    {
                        tempC = c;
                    }
                }
            }

            if (utilizationPercent is null && _od5Activity is not null)
            {
                var act = new AdlPmActivity { Size = Marshal.SizeOf<AdlPmActivity>() };
                if (_od5Activity(_context, adapterIndex, ref act) == AdlOk && act.ActivityPercent is >= 0 and <= 100)
                {
                    utilizationPercent = act.ActivityPercent;
                }
            }

            return tempC is not null || utilizationPercent is not null;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            try
            {
                _destroy(_context);
            }
            catch
            {
                // Yoksayılır
            }
            GC.KeepAlive(_mallocDelegate);
            NativeLibrary.Free(_libraryHandle);
        }
    }

    private static bool TryBind<TDelegate>(IntPtr libraryHandle, string exportName, [NotNullWhen(true)] out TDelegate? bound)
        where TDelegate : Delegate
    {
        if (NativeLibrary.TryGetExport(libraryHandle, exportName, out IntPtr procAddr))
        {
            bound = Marshal.GetDelegateForFunctionPointer<TDelegate>(procAddr);
            return true;
        }

        bound = null;
        return false;
    }
}
