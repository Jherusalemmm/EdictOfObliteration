using System.Diagnostics;
using System.Globalization;
using System.Management;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

/// <summary>
/// Çekirdek sürücüsü eklemeden yalnızca resmi Windows API'leri (GlobalMemoryStatusEx,
/// PerformanceCounter, NetworkInterface) ve kurulu sürücünün kullanıcı modu kütüphaneleri
/// (AMD atiadlxx.dll ADL2, NVIDIA nvml.dll / nvidia-smi.exe) üzerinden
/// 8 canlı sistem metriğini Görev Yöneticisi ile uyumlu doğrulukta okur.
/// </summary>
public sealed class PerformanceMonitorService : IPerformanceMonitorService
{
    private const long SlowSensorIntervalMs = 3000;
    private const long SensorBackoffDurationMs = 60_000;
    private const long NicCacheRefreshIntervalMs = 15_000;
    private const long GpuEngineDiscoveryIntervalMs = 10_000;
    private const int SensorMaxConsecutiveFailures = 3;

    private static readonly string[] VirtualNicKeywords =
    [
        "vethernet", "hyper-v", "vmware", "virtualbox", "virtual", "loopback",
        "bluetooth", "npcap", "wintun", "wireguard", "tailscale", "zerotier",
        "tap-windows", "teredo", "isatap", "6to4", "km-test", "pseudo", "wan miniport"
    ];

    private readonly object _syncLock = new();
    private readonly object _gpuEngineLock = new();

    private PerformanceCounter? _cpuCounter;
    private PerformanceCounter? _cpuPerfPercentCounter;
    private PerformanceCounter? _mainDiskIdleCounter;
    private double _cpuBaseFrequencyMhz;

    private readonly GpuSensorProvider _gpuSensorProvider = new();
    private readonly Dictionary<string, PerformanceCounter> _gpuEngineCounters = new(StringComparer.OrdinalIgnoreCase);
    private bool? _gpuEngineCategoryExists;
    private long _lastGpuEngineDiscoveryTickMs;

    private List<NetworkInterface>? _cachedPhysicalNics;
    private long _lastNicDiscoveryTickMs;
    private long _prevNetworkBytes;
    private long _prevNetworkTickMs;
    private bool _hasNetworkBaseline;

    private readonly SensorBackoffState _gpuDriverBackoff = new(SensorBackoffDurationMs);
    private readonly SensorBackoffState _gpuEngineBackoff = new(SensorBackoffDurationMs);

    private double? _cachedGpuTempC;
    private double? _cachedGpuPercent;
    private long _lastSlowSensorTickMs;
    private int _slowSensorRunning;

    private volatile bool _isInitialized;
    private volatile bool _isDisposed;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx lpBuffer);

    public Task<bool> InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (_isDisposed)
        {
            return Task.FromResult(false);
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<bool>(cancellationToken);
        }

        // Tema ve dil değişiminde hazır sayaçlar için yeniden iş planlama.
        return _isInitialized ? Task.FromResult(true) : InitializeCountersAsync(cancellationToken);
    }

    private Task<bool> InitializeCountersAsync(CancellationToken cancellationToken)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            lock (_syncLock)
            {
                if (_isDisposed)
                {
                    return false;
                }

                if (_isInitialized)
                {
                    return true;
                }

                try
                {
                    _cpuCounter = TryCreateCpuCounter();
                    _cpuPerfPercentCounter = TryCreateCounter("Processor Information", "% Processor Performance", "_Total");
                    _cpuBaseFrequencyMhz = ReadCpuBaseFrequencyMhz();
                    _mainDiskIdleCounter = TryCreateMainDiskIdleCounter();

                    InitializeNetworkBaselineLocked();

                    _isInitialized = true;
                }
                catch
                {
                    return false;
                }
            }

            // İlk yavaş sensör okumasını (CPU/GPU sıcaklık, GPU kullanım) arka planda başlat
            TriggerSlowSensorsRefreshIfDue(force: true);
            return true;
        }, cancellationToken);
    }

    public LiveMetrics ReadSample()
    {
        TimeSpan uptime = TimeSpan.FromMilliseconds(Math.Max(0L, Environment.TickCount64));

        lock (_syncLock)
        {
            if (_isDisposed || !_isInitialized)
            {
                return new LiveMetrics(
                    CpuPercent: null,
                    RamPercent: null,
                    CpuClockGhz: null,
                    GpuTempC: null,
                    GpuPercent: null,
                    MainSsdPercent: null,
                    NetworkBytesPerSec: null,
                    SystemUptime: uptime,
                    IsAvailable: false);
            }

            try
            {
                double? cpuPercent = ReadPercentage(_cpuCounter);
                double? cpuClockGhz = ReadCpuClockGhzLocked();
                double? ramPercent = ReadRamPercentLocked();
                double? mainSsdPercent = ReadMainSsdPercentLocked();
                double? networkBytesPerSec = ReadNetworkBytesPerSecLocked();

                double? gpuTempC = _cachedGpuTempC;
                double? gpuPercent = _cachedGpuPercent;

                TriggerSlowSensorsRefreshIfDue(force: false);

                return new LiveMetrics(
                    CpuPercent: cpuPercent,
                    RamPercent: ramPercent,
                    CpuClockGhz: cpuClockGhz,
                    GpuTempC: gpuTempC,
                    GpuPercent: gpuPercent,
                    MainSsdPercent: mainSsdPercent,
                    NetworkBytesPerSec: networkBytesPerSec,
                    SystemUptime: uptime,
                    IsAvailable: true);
            }
            catch
            {
                return new LiveMetrics(
                    CpuPercent: null,
                    RamPercent: null,
                    CpuClockGhz: null,
                    GpuTempC: null,
                    GpuPercent: null,
                    MainSsdPercent: null,
                    NetworkBytesPerSec: null,
                    SystemUptime: uptime,
                    IsAvailable: false);
            }
        }
    }

    private void TriggerSlowSensorsRefreshIfDue(bool force)
    {
        if (_isDisposed)
        {
            return;
        }

        long now = Environment.TickCount64;
        if (!force && (now - Interlocked.Read(ref _lastSlowSensorTickMs)) < SlowSensorIntervalMs)
        {
            return;
        }

        if (Interlocked.CompareExchange(ref _slowSensorRunning, 1, 0) != 0)
        {
            return;
        }

        Interlocked.Exchange(ref _lastSlowSensorTickMs, now);
        _ = Task.Run(RefreshSlowSensorsAsync);
    }

    private async Task RefreshSlowSensorsAsync()
    {
        try
        {
            if (_isDisposed)
            {
                return;
            }

            long nowTick = Environment.TickCount64;
            double? gpuTemp = null;
            double? gpuUtil = null;

            if (_gpuDriverBackoff.CanAttempt(nowTick))
            {
                var (driverTemperature, driverUtilization) = await _gpuSensorProvider.ReadAsync().ConfigureAwait(false);
                if (driverTemperature.HasValue || driverUtilization.HasValue)
                {
                    _gpuDriverBackoff.RecordSuccess();
                    gpuTemp = driverTemperature;
                    gpuUtil = driverUtilization;
                }
                else
                {
                    _gpuDriverBackoff.RecordFailure(nowTick);
                }
            }

            if (gpuUtil is null && _gpuEngineBackoff.CanAttempt(nowTick))
            {
                if (TryReadWindowsGpuEnginePercent(out double? winGpuUtil))
                {
                    _gpuEngineBackoff.RecordSuccess();
                    gpuUtil = winGpuUtil;
                }
                else
                {
                    _gpuEngineBackoff.RecordFailure(nowTick);
                }
            }

            lock (_syncLock)
            {
                if (!_isDisposed)
                {
                    _cachedGpuTempC = gpuTemp;
                    _cachedGpuPercent = gpuUtil;
                }
            }
        }
        catch
        {
            // Arka plan sensör hatası uygulamayı kesintiye uğratmaz.
        }
        finally
        {
            Interlocked.Exchange(ref _slowSensorRunning, 0);
        }
    }

    /// <summary>
    /// Windows Görev Yöneticisi ile birebir uyumlu canlı işlemci çalışma frekansını (GHz) hesaplar:
    /// Temel saat hızı (MHz) × (% Processor Performance / 100).
    /// </summary>
    private double? ReadCpuClockGhzLocked()
    {
        if (_cpuBaseFrequencyMhz <= 0d)
        {
            return null;
        }

        double ratio = 1.0d;
        if (_cpuPerfPercentCounter is not null)
        {
            try
            {
                double perfPct = _cpuPerfPercentCounter.NextValue();
                if (perfPct is > 5d and <= 400d)
                {
                    ratio = perfPct / 100d;
                }
            }
            catch
            {
                // Sayaç okunamazsa temel saat hızı kullanılır.
            }
        }

        double ghz = (_cpuBaseFrequencyMhz * ratio) / 1000d;
        return Math.Clamp(ghz, 0.2d, 10.0d);
    }

    private static double ReadCpuBaseFrequencyMhz()
    {
        try
        {
            using var freqCounter = TryCreateCounter("Processor Information", "Processor Frequency", "_Total");
            if (freqCounter is not null)
            {
                double mhz = freqCounter.NextValue();
                if (mhz is >= 400d and <= 10000d)
                {
                    return mhz;
                }
            }
        }
        catch
        {
            // Yedek olarak tek seferlik WMI MaxClockSpeed denenir.
        }

        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\CIMV2", "SELECT MaxClockSpeed FROM Win32_Processor");
            using var results = searcher.Get();
            foreach (ManagementBaseObject obj in results)
            {
                using (obj)
                {
                    if (obj["MaxClockSpeed"] is not null
                        && double.TryParse(obj["MaxClockSpeed"].ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out double maxMhz)
                        && maxMhz is >= 400d and <= 10000d)
                    {
                        return maxMhz;
                    }
                }
            }
        }
        catch
        {
            // Temel saat hızı okunamazsa 0 döner.
        }

        return 0d;
    }

    /// <summary>
    /// Windows Görev Yöneticisi ile uyumlu GPU Engine okuyucusu:
    /// Tüm motor tiplerini (3D, Copy, VideoDecode, VideoEncode, Compute vb.) ayrı ayrı toplar ve en yüksek
    /// motor yüzdesini döner. Sayaçları önbellekte yeniden kullanır, Thread.Sleep kullanmaz.
    /// </summary>
    private bool TryReadWindowsGpuEnginePercent(out double? utilizationPercent)
    {
        utilizationPercent = null;

        try
        {
            if (_isDisposed)
            {
                return false;
            }

            _gpuEngineCategoryExists ??= PerformanceCounterCategory.Exists("GPU Engine");
            if (_gpuEngineCategoryExists == false)
            {
                return false;
            }

            long nowTick = Environment.TickCount64;
            bool isCounterMapEmpty;
            lock (_gpuEngineLock)
            {
                if (_isDisposed)
                {
                    return false;
                }
                isCounterMapEmpty = _gpuEngineCounters.Count == 0;
            }

            bool shouldDiscover = isCounterMapEmpty
                || (nowTick - _lastGpuEngineDiscoveryTickMs) >= GpuEngineDiscoveryIntervalMs;

            HashSet<string>? activeInstances = null;
            if (shouldDiscover)
            {
                var category = new PerformanceCounterCategory("GPU Engine");
                string[] instances = category.GetInstanceNames();
                activeInstances = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string inst in instances)
                {
                    if (inst.Contains("engtype_", StringComparison.OrdinalIgnoreCase))
                    {
                        activeInstances.Add(inst);
                    }
                }
                _lastGpuEngineDiscoveryTickMs = nowTick;
            }

            lock (_gpuEngineLock)
            {
                if (_isDisposed)
                {
                    return false;
                }

                // Kapanan süreç örneklerini yalnızca tarama turlarında temizle
                if (activeInstances is not null)
                {
                    List<string>? toRemove = null;
                    foreach (string existingKey in _gpuEngineCounters.Keys)
                    {
                        if (!activeInstances.Contains(existingKey))
                        {
                            toRemove ??= [];
                            toRemove.Add(existingKey);
                        }
                    }

                    if (toRemove is not null)
                    {
                        foreach (string staleKey in toRemove)
                        {
                            if (_gpuEngineCounters.Remove(staleKey, out var staleCounter))
                            {
                                staleCounter.Dispose();
                            }
                        }
                    }
                }

                // Mevcut ısınmış sayaçları motor tipine göre gruplayıp topla
                var engineTotals = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                List<string>? brokenKeys = null;
                foreach (var (key, counter) in _gpuEngineCounters)
                {
                    try
                    {
                        double val = counter.NextValue();
                        string engineType = ExtractEngineType(key);
                        engineTotals[engineType] = engineTotals.TryGetValue(engineType, out double sum) ? sum + val : val;
                    }
                    catch
                    {
                        brokenKeys ??= [];
                        brokenKeys.Add(key);
                    }
                }

                if (brokenKeys is not null)
                {
                    foreach (string brokenKey in brokenKeys)
                    {
                        if (_gpuEngineCounters.Remove(brokenKey, out var brokenCounter))
                        {
                            brokenCounter.Dispose();
                        }
                    }
                }

                // Yeni açılan GPU Engine örneklerini önbelleğe ekleyip ısındır (Thread.Sleep yok)
                if (activeInstances is not null)
                {
                    foreach (string inst in activeInstances)
                    {
                        if (_gpuEngineCounters.ContainsKey(inst))
                        {
                            continue;
                        }

                        PerformanceCounter? counter = null;
                        try
                        {
                            counter = new PerformanceCounter("GPU Engine", "Utilization Percentage", inst, readOnly: true);
                            _ = counter.NextValue();
                            _gpuEngineCounters[inst] = counter;
                            counter = null;
                        }
                        catch
                        {
                            // Kısa ömürlü işlem örneği kapanmış olabilir; sızıntıyı önlemek için sayaç serbest bırakılır.
                            counter?.Dispose();
                        }
                    }
                }

                double peakEngine = engineTotals.Count > 0 ? engineTotals.Values.Max() : 0d;
                utilizationPercent = Math.Clamp(peakEngine, 0d, 100d);
                return true;
            }
        }
        catch
        {
            return false;
        }
    }

    private static string ExtractEngineType(string instanceName)
    {
        int idx = instanceName.IndexOf("engtype_", StringComparison.OrdinalIgnoreCase);
        return idx >= 0 ? instanceName[idx..] : "engtype_other";
    }

    private double? ReadMainSsdPercentLocked()
    {
        double? idle = ReadPercentage(_mainDiskIdleCounter);
        return idle.HasValue ? 100d - idle.Value : null;
    }

    private static double? ReadPercentage(PerformanceCounter? counter)
    {
        if (counter is null)
        {
            return null;
        }

        try
        {
            float value = counter.NextValue();
            return float.IsFinite(value) ? Math.Clamp(value, 0d, 100d) : null;
        }
        catch
        {
            return null;
        }
    }

    private void InitializeNetworkBaselineLocked()
    {
        long? currentBytes = ReadTotalActiveNetworkBytesLocked();
        _prevNetworkBytes = currentBytes.GetValueOrDefault();
        _prevNetworkTickMs = Environment.TickCount64;
        _hasNetworkBaseline = currentBytes.HasValue;
    }

    private double? ReadNetworkBytesPerSecLocked()
    {
        long nowTick = Environment.TickCount64;
        if (ReadTotalActiveNetworkBytesLocked() is not long currentBytes)
        {
            return null;
        }

        if (!_hasNetworkBaseline)
        {
            _prevNetworkBytes = currentBytes;
            _prevNetworkTickMs = nowTick;
            _hasNetworkBaseline = true;
            return 0d;
        }

        long deltaMs = nowTick - _prevNetworkTickMs;
        long deltaBytes = currentBytes - _prevNetworkBytes;

        _prevNetworkBytes = currentBytes;
        _prevNetworkTickMs = nowTick;

        if (deltaMs <= 0 || deltaBytes <= 0)
        {
            return 0d;
        }

        return deltaBytes / (deltaMs / 1000d);
    }

    /// <summary>
    /// Sanal köprü/Hyper-V/VPN çift sayımını önlemek için yalnızca aktif fiziksel bağdaştırıcıların
    /// (varsa varsayılan ağ geçidine sahip olanların) toplam trafiğini okur; bağdaştırıcı listesini
    /// 15 saniye önbellekte tutarak her saniye tüm sistem adaptörlerini yeniden tarama maliyetini önler.
    /// </summary>
    private long? ReadTotalActiveNetworkBytesLocked()
    {
        try
        {
            long nowTick = Environment.TickCount64;
            if (_cachedPhysicalNics is null || (nowTick - _lastNicDiscoveryTickMs) >= NicCacheRefreshIntervalMs)
            {
                var nextNics = DiscoverActivePhysicalNics();
                if (_cachedPhysicalNics is not null && !AreSameNicSet(_cachedPhysicalNics, nextNics))
                {
                    // Bağdaştırıcı kümesi değiştiyse tek seferlik yapay hız sıçramasını önlemek için taban sıfırlanır
                    _hasNetworkBaseline = false;
                }
                _cachedPhysicalNics = nextNics;
                _lastNicDiscoveryTickMs = nowTick;
            }

            if (_cachedPhysicalNics.Count == 0)
            {
                return 0;
            }

            long total = 0;
            foreach (var nic in _cachedPhysicalNics)
            {
                var stats = nic.GetIPStatistics();
                total += stats.BytesReceived + stats.BytesSent;
            }

            return total;
        }
        catch
        {
            // Bağdaştırıcı koptuysa bir sonraki ölçümde liste yenilenir
            _cachedPhysicalNics = null;
            _hasNetworkBaseline = false;
            return null;
        }
    }

    private static bool AreSameNicSet(List<NetworkInterface> a, List<NetworkInterface> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        for (int i = 0; i < a.Count; i++)
        {
            if (!string.Equals(a[i].Id, b[i].Id, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    private static List<NetworkInterface> DiscoverActivePhysicalNics()
    {
        var candidates = new List<(NetworkInterface Nic, bool HasGateway)>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up)
            {
                continue;
            }

            if (nic.NetworkInterfaceType is not (NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.GigabitEthernet or NetworkInterfaceType.FastEthernetT))
            {
                continue;
            }

            if (IsVirtualAdapter(nic.Name, nic.Description))
            {
                continue;
            }

            bool hasGateway = false;
            try
            {
                hasGateway = nic.GetIPProperties().GatewayAddresses
                    .Any(g => g.Address.AddressFamily is AddressFamily.InterNetwork or AddressFamily.InterNetworkV6);
            }
            catch
            {
                // Ağ geçidi okunamazsa false kabul edilir.
            }

            candidates.Add((nic, hasGateway));
        }

        if (candidates.Count == 0)
        {
            return [];
        }

        bool anyGateway = candidates.Any(c => c.HasGateway);
        return candidates
            .Where(c => !anyGateway || c.HasGateway)
            .Select(c => c.Nic)
            .ToList();
    }

    private static bool IsVirtualAdapter(string name, string description)
    {
        foreach (string kw in VirtualNicKeywords)
        {
            if (name.Contains(kw, StringComparison.OrdinalIgnoreCase)
                || description.Contains(kw, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    private double? ReadRamPercentLocked()
    {
        // 1) Resmi Win32 GlobalMemoryStatusEx API'si — Görev Yöneticisi ile birebir aynı fiziksel RAM yüzdesi
        try
        {
            var memStatus = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
            if (GlobalMemoryStatusEx(ref memStatus) && memStatus.TotalPhys > 0)
            {
                ulong usedPhys = memStatus.TotalPhys >= memStatus.AvailPhys
                    ? memStatus.TotalPhys - memStatus.AvailPhys
                    : 0;
                return Math.Clamp((double)usedPhys / memStatus.TotalPhys * 100d, 0d, 100d);
            }
        }
        catch
        {
            // Yedek sayaçlara geçilir.
        }

        var memInfo = GC.GetGCMemoryInfo();
        if (memInfo.TotalAvailableMemoryBytes > 0 && memInfo.MemoryLoadBytes > 0)
        {
            return Math.Clamp((double)memInfo.MemoryLoadBytes / memInfo.TotalAvailableMemoryBytes * 100d, 0d, 100d);
        }

        return null;
    }

    private static PerformanceCounter? TryCreateCpuCounter()
    {
        return TryCreateCounter("Processor Information", "% Processor Utility", "_Total")
            ?? TryCreateCounter("Processor", "% Processor Time", "_Total");
    }

    private static PerformanceCounter? TryCreateMainDiskIdleCounter()
    {
        string systemDrive = Path.GetPathRoot(Environment.SystemDirectory)?.TrimEnd('\\', '/') ?? "C:";
        return TryCreateCounter("LogicalDisk", "% Idle Time", systemDrive)
            ?? TryCreateCounter("PhysicalDisk", "% Idle Time", "_Total");
    }

    private static PerformanceCounter? TryCreateCounter(string category, string counterName, string? instanceName = null)
    {
        PerformanceCounter? counter = null;
        try
        {
            counter = instanceName is null
                ? new PerformanceCounter(category, counterName, readOnly: true)
                : new PerformanceCounter(category, counterName, instanceName, readOnly: true);
            _ = counter.NextValue();
            return counter;
        }
        catch
        {
            counter?.Dispose();
            return null;
        }
    }

    public void Dispose()
    {
        lock (_syncLock)
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;
            _cpuCounter?.Dispose();
            _cpuPerfPercentCounter?.Dispose();
            _mainDiskIdleCounter?.Dispose();
            _cpuCounter = null;
            _cpuPerfPercentCounter = null;
            _mainDiskIdleCounter = null;
        }

        lock (_gpuEngineLock)
        {
            foreach (var counter in _gpuEngineCounters.Values)
            {
                counter.Dispose();
            }
            _gpuEngineCounters.Clear();
        }

        _gpuSensorProvider.Dispose();
    }

    /// <summary>
    /// İş parçacığı güvenli geri çekilme (backoff) durumu: ardışık hatalarda sensörü kalıcı
    /// kapatmak yerine belirli bir süre bekleyip yeniden dener.
    /// </summary>
    private sealed class SensorBackoffState(long backoffDurationMs)
    {
        private readonly object _lock = new();
        private readonly long _backoffDurationMs = backoffDurationMs;
        private int _consecutiveFailures;
        private long _nextRetryTickMs;

        public bool CanAttempt(long nowTick)
        {
            lock (_lock)
            {
                return nowTick >= _nextRetryTickMs;
            }
        }

        public void RecordSuccess()
        {
            lock (_lock)
            {
                _consecutiveFailures = 0;
                _nextRetryTickMs = 0;
            }
        }

        public void RecordFailure(long nowTick)
        {
            lock (_lock)
            {
                _consecutiveFailures++;
                if (_consecutiveFailures >= SensorMaxConsecutiveFailures)
                {
                    _consecutiveFailures = 0;
                    _nextRetryTickMs = nowTick + _backoffDurationMs;
                }
            }
        }
    }
}
