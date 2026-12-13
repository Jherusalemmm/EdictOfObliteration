using System.Net.NetworkInformation;

namespace SistemKontrolMerkezi.Models;

/// <summary>
/// Aktif ağ bağdaştırıcısı, ağ geçidi ve mevcut IPv4/IPv6 DNS bilgilerini taşır.
/// </summary>
public sealed record NetworkAdapterInfo(
    string Name,
    string Description,
    NetworkInterfaceType InterfaceType,
    bool HasIpv4Gateway,
    bool SupportsIpv6,
    IReadOnlyList<string> CurrentIpv4Dns,
    IReadOnlyList<string> CurrentIpv6Dns,
    string? GatewayIpv4 = null)
{
    public override string ToString() => $"{Name} ({Description})";
}

/// <summary>
/// Tek bir DNS profilinin hibrit (UDP:53 + ICMP Ping yedeği) gecikme ölçüm sonucunu taşır.
/// </summary>
public sealed record DnsBenchmarkResult(
    string PresetId,
    string DisplayName,
    bool Reachable,
    long AverageMs,
    long MinMs,
    int SuccessfulSamples,
    int TotalSamples,
    string Method);
