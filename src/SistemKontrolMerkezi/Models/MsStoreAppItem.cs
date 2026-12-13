namespace SistemKontrolMerkezi.Models;

/// <summary>
/// Microsoft Store (winget --source msstore) üzerinden katalog, arama veya güncelleme taramasıyla
/// dönen tek bir uygulamayı temsil eder.
/// </summary>
public sealed class MsStoreAppItem
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string CurrentVersion { get; init; } = string.Empty;
    public string AvailableVersion { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public bool IsUpgradeCandidate { get; init; }
}

/// <summary>
/// Harici Data/store_apps.json dosyasının kök şeması.
/// </summary>
public sealed class MsStoreAppCatalog
{
    [System.Text.Json.Serialization.JsonRequired]
    public List<MsStoreAppItem> Apps { get; init; } = [];
}
