using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

/// <summary>
/// Harici apps.json kataloğunu okuyan ve winget ile asenkron kurulum, kurulu durum tespiti,
/// seçerek güncelleme ve güvenli kaldırma yapan servis sözleşmesi.
/// </summary>
public interface IWingetService
{
    string CatalogFilePath { get; }

    Task<IReadOnlyList<WingetAppItem>> LoadAppsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlySet<string>> GetInstalledPackageIdsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<WingetInstalledAppItem>> ScanInstalledAppsAsync(CancellationToken cancellationToken = default);

    Task ExportBackupAsync(
        string filePath,
        IReadOnlyList<WingetInstalledAppItem> items,
        CancellationToken cancellationToken = default);

    Task<WingetBackupLoadResult> LoadBackupFileAsync(
        string filePath,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<WingetUpgradeItem>> ScanUpgradesAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<WingetSearchResultItem>> SearchPackagesAsync(
        string query,
        CancellationToken cancellationToken = default);

    /// <remarks>
    /// <paramref name="cancellationToken"/> yalnızca kurulum başlamadan önce kontrol edilir;
    /// çalışmakta olan bir kurulum programı güvenlik nedeniyle yarıda kesilmez.
    /// </remarks>
    Task<WingetInstallResult> InstallAppAsync(
        WingetAppItem app,
        string? customBaseDirectory = null,
        Action<string>? onOutputLine = null,
        Action<string>? onProgressLine = null,
        CancellationToken cancellationToken = default);

    Task<QueueJobOutcome> UpgradeAppAsync(
        WingetUpgradeItem item,
        Action<string>? onOutputLine = null,
        Action<string>? onProgressLine = null,
        CancellationToken cancellationToken = default);

    Task<QueueJobOutcome> UninstallAppAsync(
        WingetAppItem app,
        Action<string>? onOutputLine = null,
        Action<string>? onProgressLine = null,
        CancellationToken cancellationToken = default);
}
