using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

/// <summary>
/// Harici Data/dns.json yapılandırması, NetworkInterface, yerleşik netsh.exe ve ipconfig.exe araçlarıyla
/// hem IPv4 hem IPv6 için ArgumentList tabanlı güvenli ve asenkron DNS yönetimi sağlar.
/// </summary>
public sealed class DnsService : IDnsService
{
    private readonly IProcessRunner _processRunner;

    private string PresetsFilePath { get; }

    public DnsService(IProcessRunner processRunner, string? presetsFilePath = null)
    {
        _processRunner = processRunner;
        PresetsFilePath = string.IsNullOrWhiteSpace(presetsFilePath)
            ? Path.Combine(AppContext.BaseDirectory, "Data", "dns.json")
            : presetsFilePath;
    }

    public async Task<IReadOnlyList<DnsPreset>> LoadPresetsAsync(CancellationToken cancellationToken = default)
    {
        var presets = await CatalogReader.LoadAsync<DnsPresetCatalog, DnsPreset>(
            PresetsFilePath,
            "dns.json",
            static catalog =>
            {
                var items = catalog.Presets?.Where(IsValidPresetDefinition).ToList();
                return items is { Count: > 0 } ? items : null;
            },
            cancellationToken).ConfigureAwait(false);
        return presets ?? DnsPreset.DefaultPresets;
    }

    private static bool IsValidPresetDefinition(DnsPreset? preset)
    {
        if (preset is null || string.IsNullOrWhiteSpace(preset.Id) || string.IsNullOrWhiteSpace(preset.DisplayName))
        {
            return false;
        }

        if (preset.IsDhcp)
        {
            return true;
        }

        if (!IsValidIpAddress(preset.PrimaryIpv4, AddressFamily.InterNetwork))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(preset.SecondaryIpv4)
            && !IsValidIpAddress(preset.SecondaryIpv4, AddressFamily.InterNetwork))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(preset.PrimaryIpv6)
            && !IsValidIpAddress(preset.PrimaryIpv6, AddressFamily.InterNetworkV6))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(preset.SecondaryIpv6)
            && (string.IsNullOrWhiteSpace(preset.PrimaryIpv6)
                || !IsValidIpAddress(preset.SecondaryIpv6, AddressFamily.InterNetworkV6)))
        {
            return false;
        }

        return true;
    }

    public Task<IReadOnlyList<NetworkAdapterInfo>> GetActiveAdaptersAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run<IReadOnlyList<NetworkAdapterInfo>>(() =>
        {
            var adapters = new List<NetworkAdapterInfo>();

            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (nic.OperationalStatus != OperationalStatus.Up)
                {
                    continue;
                }

                if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                {
                    continue;
                }

                try
                {
                    var ipProps = nic.GetIPProperties();
                    string? gatewayIpv4 = ipProps.GatewayAddresses
                        .Select(g => g.Address)
                        .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.Any.Equals(a))
                        ?.ToString();

                    bool hasIpv4Gateway = !string.IsNullOrWhiteSpace(gatewayIpv4);

                    bool supportsIpv6 = nic.Supports(NetworkInterfaceComponent.IPv6);

                    var ipv4Dns = ipProps.DnsAddresses
                        .Where(addr => addr.AddressFamily == AddressFamily.InterNetwork)
                        .Select(addr => addr.ToString())
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    var ipv6Dns = ipProps.DnsAddresses
                        .Where(addr => addr.AddressFamily == AddressFamily.InterNetworkV6
                                       && !addr.IsIPv6LinkLocal
                                       && !addr.IsIPv6SiteLocal)
                        .Select(addr => addr.ToString())
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    adapters.Add(new NetworkAdapterInfo(
                        nic.Name,
                        nic.Description,
                        nic.NetworkInterfaceType,
                        hasIpv4Gateway,
                        supportsIpv6,
                        ipv4Dns,
                        ipv6Dns,
                        gatewayIpv4));
                }
                catch
                {
                    // Özellikleri okunamayan sanal/geçici bağdaştırıcılar atlanır.
                }
            }

            return adapters
                .OrderByDescending(a => a.HasIpv4Gateway)
                .ThenByDescending(a => a.InterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211)
                .ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }, cancellationToken);
    }

    public async Task<DnsApplyResult> ApplyDnsPresetAsync(
        NetworkAdapterInfo adapter,
        DnsPreset preset,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        ArgumentNullException.ThrowIfNull(preset);

        string adapterName = adapter.Name;
        if (string.IsNullOrWhiteSpace(adapterName) || adapterName.Contains('"') || adapterName.Any(char.IsControl))
        {
            return new DnsApplyResult([], ValidationError: L.T("Geçersiz ağ bağdaştırıcısı adı.", "Invalid network adapter name."));
        }

        if (!preset.IsDhcp && !IsValidPresetDefinition(preset))
        {
            return new DnsApplyResult([], ValidationError: L.T("DNS profili geçersiz.", "Invalid DNS profile."));
        }

        var commands = new List<(string Name, string[] Arguments)>();
        string adapterArgument = $"name={adapterName}";

        if (preset.IsDhcp)
        {
            commands.Add(("IPv4 DHCP", ["interface", "ipv4", "set", "dnsservers", adapterArgument, "source=dhcp"]));
            if (adapter.SupportsIpv6)
            {
                commands.Add(("IPv6 DHCP", ["interface", "ipv6", "set", "dnsservers", adapterArgument, "source=dhcp"]));
            }
        }
        else
        {
            AddStaticCommands("IPv4", preset.PrimaryIpv4!, preset.SecondaryIpv4);
            if (adapter.SupportsIpv6 && !string.IsNullOrWhiteSpace(preset.PrimaryIpv6))
            {
                AddStaticCommands("IPv6", preset.PrimaryIpv6, preset.SecondaryIpv6);
            }
        }

        var results = new List<DnsApplyStep>(commands.Count);
        foreach (var (name, arguments) in commands)
        {
            var result = cancellationToken.IsCancellationRequested
                ? new CommandResult(-1, string.Empty, string.Empty, IsCancelled: true)
                : await RunNetshAsync(arguments, cancellationToken).ConfigureAwait(false);
            results.Add(new DnsApplyStep(name, result));
            if (!result.IsSuccess)
            {
                break;
            }
        }

        CommandResult? cacheFlush = results[0].Result.IsSuccess
            ? await FlushDnsCacheAsync(cancellationToken).ConfigureAwait(false)
            : null;
        return new DnsApplyResult(results, cacheFlush);

        void AddStaticCommands(string protocol, string primary, string? secondary)
        {
            string family = protocol == "IPv4" ? "ipv4" : "ipv6";
            commands.Add((
                L.T($"{protocol} birincil DNS", $"{protocol} primary DNS"),
                ["interface", family, "set", "dnsservers", adapterArgument, "source=static",
                    $"address={primary}", "register=primary", "validate=no"]));
            if (!string.IsNullOrWhiteSpace(secondary))
            {
                commands.Add((
                    L.T($"{protocol} ikincil DNS", $"{protocol} secondary DNS"),
                    ["interface", family, "add", "dnsservers", adapterArgument,
                        $"address={secondary}", "index=2", "validate=no"]));
            }
        }
    }

    public async Task<IReadOnlyList<DnsBenchmarkResult>> BenchmarkPresetsAsync(
        NetworkAdapterInfo? adapter,
        IReadOnlyList<DnsPreset> presets,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presets);

        var staticIps = presets
            .Where(p => !p.IsDhcp && !string.IsNullOrWhiteSpace(p.PrimaryIpv4))
            .Select(p => p.PrimaryIpv4!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var tasks = presets.Select(preset => BenchmarkSinglePresetAsync(preset, adapter, staticIps, cancellationToken));
        return await Task.WhenAll(tasks).ConfigureAwait(false);
    }

    private static async Task<DnsBenchmarkResult> BenchmarkSinglePresetAsync(
        DnsPreset preset,
        NetworkAdapterInfo? adapter,
        HashSet<string> knownStaticIps,
        CancellationToken cancellationToken)
    {
        const int totalSamples = 3;
        const int timeoutMs = 1100;

        string? targetIp = preset.IsDhcp
            ? ResolveDhcpBenchmarkTarget(adapter, knownStaticIps)
            : preset.PrimaryIpv4;

        if (string.IsNullOrWhiteSpace(targetIp)
            || !IPAddress.TryParse(targetIp, out var ip)
            || ip.AddressFamily != AddressFamily.InterNetwork)
        {
            return new DnsBenchmarkResult(
                preset.Id,
                preset.DisplayName,
                Reachable: false,
                AverageMs: 0,
                MinMs: 0,
                SuccessfulSamples: 0,
                TotalSamples: totalSamples,
                Method: "-");
        }

        var samples = new List<long>(totalSamples);
        string method = "UDP:53";

        // 1. Önce gerçek UDP:53 DNS yanıt süresini ölç; ilk örnek başarısızsa ICMP Ping yedeğine geç
        long? firstUdp = await TryMeasureUdpDnsAsync(ip, timeoutMs, cancellationToken).ConfigureAwait(false);
        if (firstUdp.HasValue)
        {
            samples.Add(firstUdp.Value);
            for (int i = 1; i < totalSamples; i++)
            {
                long? next = await TryMeasureUdpDnsAsync(ip, timeoutMs, cancellationToken).ConfigureAwait(false);
                if (next.HasValue)
                {
                    samples.Add(next.Value);
                }
            }
        }
        else
        {
            method = "ICMP";
            for (int i = 0; i < totalSamples; i++)
            {
                long? icmp = await TryMeasureIcmpPingAsync(ip, timeoutMs, cancellationToken).ConfigureAwait(false);
                if (icmp.HasValue)
                {
                    samples.Add(icmp.Value);
                }
                else if (i == 0)
                {
                    // İlk ICMP de başarısızsa gereksiz bekleme yapma
                    break;
                }
            }
        }

        if (samples.Count == 0)
        {
            return new DnsBenchmarkResult(
                preset.Id,
                preset.DisplayName,
                Reachable: false,
                AverageMs: 0,
                MinMs: 0,
                SuccessfulSamples: 0,
                TotalSamples: totalSamples,
                Method: "-");
        }

        long avg = (long)Math.Round(samples.Average());
        long min = samples.Min();
        return new DnsBenchmarkResult(
            preset.Id,
            preset.DisplayName,
            Reachable: true,
            AverageMs: avg,
            MinMs: min,
            SuccessfulSamples: samples.Count,
            TotalSamples: totalSamples,
            Method: method);
    }

    private static string? ResolveDhcpBenchmarkTarget(NetworkAdapterInfo? adapter, HashSet<string> knownStaticIps)
    {
        if (adapter is null)
        {
            return null;
        }

        // Aktif DNS statik profillerden biri değilse doğrudan onu (ör. modem veya ISS DNS'i) ölç; aksi halde ağ geçidini ölç
        string? activeDns = adapter.CurrentIpv4Dns.FirstOrDefault(ip => !knownStaticIps.Contains(ip));
        if (!string.IsNullOrWhiteSpace(activeDns))
        {
            return activeDns;
        }

        return adapter.GatewayIpv4;
    }

    private static async Task<long?> TryMeasureUdpDnsAsync(IPAddress serverIp, int timeoutMs, CancellationToken cancellationToken)
    {
        byte[] query = BuildExampleComDnsQuery();
        var endpoint = new IPEndPoint(serverIp, 53);

        using var udp = new UdpClient(AddressFamily.InterNetwork);
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeoutMs);

        try
        {
            var sw = Stopwatch.StartNew();
            await udp.SendAsync(query, endpoint, timeoutCts.Token).ConfigureAwait(false);

            while (true)
            {
                var received = await udp.ReceiveAsync(timeoutCts.Token).ConfigureAwait(false);
                if (received.Buffer.Length >= 12
                    && received.Buffer[0] == query[0]
                    && received.Buffer[1] == query[1])
                {
                    sw.Stop();
                    return Math.Max(1, sw.ElapsedMilliseconds);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return null;
        }
    }

    private static async Task<long?> TryMeasureIcmpPingAsync(IPAddress serverIp, int timeoutMs, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(serverIp, TimeSpan.FromMilliseconds(timeoutMs), null, null, cancellationToken).ConfigureAwait(false);
            if (reply.Status == IPStatus.Success)
            {
                return Math.Max(1, reply.RoundtripTime);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // ICMP engelli veya ağ erişilemiyor olabilir.
        }

        return null;
    }

    /// <summary>
    /// Standart RFC-1035 IPv4 A kaydı DNS sorgusu (example.com, RD=1, rastgele 16-bit işlem kimliği) oluşturur.
    /// </summary>
    private static byte[] BuildExampleComDnsQuery()
    {
        byte[] idBytes = RandomNumberGenerator.GetBytes(2);
        return
        [
            idBytes[0], idBytes[1], // Transaction ID
            0x01, 0x00,             // Standard query, Recursion Desired (RD=1)
            0x00, 0x01,             // QDCOUNT = 1
            0x00, 0x00,             // ANCOUNT = 0
            0x00, 0x00,             // NSCOUNT = 0
            0x00, 0x00,             // ARCOUNT = 0
            0x07, (byte)'e', (byte)'x', (byte)'a', (byte)'m', (byte)'p', (byte)'l', (byte)'e',
            0x03, (byte)'c', (byte)'o', (byte)'m',
            0x00,                   // Root label
            0x00, 0x01,             // QTYPE = A
            0x00, 0x01              // QCLASS = IN
        ];
    }

    private Task<CommandResult> RunNetshAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        return _processRunner.RunAsync(
            SystemTools.Netsh,
            arguments,
            outputEncoding: SystemTools.OemEncoding,
            cancellationToken: cancellationToken);
    }

    private Task<CommandResult> FlushDnsCacheAsync(CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromResult(new CommandResult(-1, string.Empty, string.Empty, IsCancelled: true));
        }

        return _processRunner.RunAsync(
            SystemTools.IpConfig,
            ["/flushdns"],
            outputEncoding: SystemTools.OemEncoding,
            cancellationToken: cancellationToken);
    }

    private static bool IsValidIpAddress(string? value, AddressFamily expectedFamily)
    {
        return !string.IsNullOrWhiteSpace(value)
            && IPAddress.TryParse(value, out var parsed)
            && parsed.AddressFamily == expectedFamily;
    }
}
