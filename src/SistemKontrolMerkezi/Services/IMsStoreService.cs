using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

/// <summary>
/// Resmi winget --source msstore kaynağı üzerinden Microsoft Store kataloğu, canlı arama,
/// güncelleme taraması ve güvenli kurulum/güncelleme sözleşmesi.
/// </summary>
public interface IMsStoreService
{
    Task<IReadOnlyList<MsStoreAppItem>> LoadCatalogAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MsStoreAppItem>> SearchStoreAsync(string query, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MsStoreAppItem>> ScanUpgradesAsync(CancellationToken cancellationToken = default);

    Task<QueueJobOutcome> InstallStoreAppAsync(
        MsStoreAppItem app,
        Action<string>? onOutputLine = null,
        Action<string>? onProgressLine = null,
        CancellationToken cancellationToken = default);

    Task<QueueJobOutcome> UpgradeStoreAppAsync(
        MsStoreAppItem app,
        Action<string>? onOutputLine = null,
        Action<string>? onProgressLine = null,
        CancellationToken cancellationToken = default);
}
