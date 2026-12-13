namespace SistemKontrolMerkezi.Models;

/// <summary>
/// Tek tıkla atanabilen hazır IPv4 + IPv6 DNS profilini tanımlar.
/// </summary>
public sealed record DnsPreset(
    string Id,
    string DisplayName,
    string ShortLabel,
    string? PrimaryIpv4,
    string? SecondaryIpv4,
    string? PrimaryIpv6 = null,
    string? SecondaryIpv6 = null,
    bool IsDhcp = false)
{
    public static IReadOnlyList<DnsPreset> DefaultPresets { get; } =
    [
        new(
            "cloudflare",
            "Cloudflare",
            "Cloudflare\n1.1.1.1",
            "1.1.1.1",
            "1.0.0.1",
            "2606:4700:4700::1111",
            "2606:4700:4700::1001"),
        new(
            "google",
            "Google",
            "Google\n8.8.8.8",
            "8.8.8.8",
            "8.8.4.4",
            "2001:4860:4860::8888",
            "2001:4860:4860::8844"),
        new(
            "quad9",
            "Quad9",
            "Quad9\n9.9.9.9",
            "9.9.9.9",
            "149.112.112.112",
            "2620:fe::fe",
            "2620:fe::9"),
        new(
            "dhcp",
            "Otomatik (DHCP)",
            "Otomatik\nDHCP",
            null,
            null,
            null,
            null,
            IsDhcp: true)
    ];
}

/// <summary>
/// Harici Data/dns.json dosyasının kök şeması.
/// </summary>
public sealed class DnsPresetCatalog
{
    [System.Text.Json.Serialization.JsonRequired]
    public List<DnsPreset> Presets { get; init; } = [];
}
