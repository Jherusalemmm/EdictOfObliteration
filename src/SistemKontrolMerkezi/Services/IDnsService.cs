using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

/// <summary>
/// Harici Data/dns.json profillerini yükleyen, aktif ağ bağdaştırıcılarını tespit eden
/// ve netsh ile DNS profili atayan servis sözleşmesi.
/// </summary>
public interface IDnsService
{
    Task<IReadOnlyList<DnsPreset>> LoadPresetsAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<NetworkAdapterInfo>> GetActiveAdaptersAsync(CancellationToken cancellationToken = default);
    Task<DnsApplyResult> ApplyDnsPresetAsync(NetworkAdapterInfo adapter, DnsPreset preset, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<DnsBenchmarkResult>> BenchmarkPresetsAsync(
        NetworkAdapterInfo? adapter,
        IReadOnlyList<DnsPreset> presets,
        CancellationToken cancellationToken = default);
}
