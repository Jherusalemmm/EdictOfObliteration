namespace SistemKontrolMerkezi.Models;

public enum WingetInstallState
{
    Idle,
    Queued,
    Installing,
    Installed,
    InstalledRebootRequired,
    AlreadyInstalled,
    Failed,
    Cancelled
}

/// <summary>
/// Harici Data/apps.json dosyasından okunan tek bir winget uygulamasını temsil eder.
/// </summary>
public sealed class WingetAppItem
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Category { get; init; } = "Uygulamalar";
    public string Description { get; init; } = string.Empty;

    /// <summary>
    /// İsteğe bağlı kurulum kapsamı ("machine" veya "user"). Belirtilmezse winget varsayılanını seçer.
    /// </summary>
    public string? Scope { get; init; }

    /// <summary>
    /// Uygulama yükleyicisinin özel kurulum klasörü (--location) kabul edip etmediğini belirtir.
    /// Varsayılan true'dur; Chrome/Discord gibi sabit konumlu istisnalar apps.json'da false işaretlenir.
    /// </summary>
    public bool SupportsCustomLocation { get; init; } = true;

    /// <summary>
    /// Resmi winget deposunda yer almayan fakat harici GitHub Release üzerinden System32\curl.exe ile
    /// İndirilenler klasörüne indirilecek seçmeli araçlar için sabit HTTPS adres.
    /// </summary>
    public string? DirectDownloadUrl { get; init; }

    /// <summary>
    /// Doğrudan indirmede İndirilenler klasörüne kaydedilecek hedef dosya adı.
    /// </summary>
    public string? DirectDownloadFileName { get; init; }

    /// <summary>
    /// Doğrudan indirme başlamadan önce kullanıcıya gösterilecek kısa ve sakin onay metni.
    /// </summary>
    public string? ShortNotice { get; init; }

    public bool IsDirectDownload => !string.IsNullOrWhiteSpace(DirectDownloadUrl);
}

/// <summary>
/// Doğrudan curl.exe indirme işleminin sonucunu, hedef dosya yolunu ve SHA-256 özetini taşır.
/// </summary>
public sealed record DirectDownloadResult(
    bool Succeeded,
    string Summary,
    string? DownloadedFilePath = null,
    string? Sha256 = null);

/// <summary>
/// apps.json kök şeması.
/// </summary>
public sealed class WingetAppCatalog
{
    [System.Text.Json.Serialization.JsonRequired]
    public List<WingetAppItem> Apps { get; init; } = [];
}

/// <summary>
/// Tek bir uygulamanın winget kurulum sonucunu taşır.
/// </summary>
public sealed record WingetInstallResult(
    WingetAppItem App,
    WingetInstallState FinalState,
    int ExitCode,
    string Summary)
{
    public bool RequiresRestartBeforeInstall { get; init; }
    public bool RebootRequired => RequiresRestartBeforeInstall || FinalState == WingetInstallState.InstalledRebootRequired;
}

/// <summary>
/// winget upgrade --source winget taramasından dönen güncellenebilir tek bir uygulamayı taşır.
/// </summary>
public sealed record WingetUpgradeItem(
    string Id,
    string Name,
    string CurrentVersion,
    string AvailableVersion);

/// <summary>
/// winget list --source winget taramasından dönen veya yedek dosyasından okunan tek bir Winget paketini taşır.
/// </summary>
public sealed record WingetInstalledAppItem(
    string Id,
    string Name,
    string InstalledVersion);

/// <summary>
/// Bir Winget yedek (.json) dosyasının okunma sonucunu ve güvenlik nedeniyle atlanan geçersiz kayıt sayısını taşır.
/// </summary>
public sealed record WingetBackupLoadResult(
    IReadOnlyList<WingetInstalledAppItem> Items,
    int SkippedInvalidCount);

/// <summary>
/// Tüm Winget deposunda (winget search --source winget) yapılan aramadan dönen tek bir paketi taşır.
/// </summary>
public sealed record WingetSearchResultItem(
    string Id,
    string Name,
    string Version);
