using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

/// <summary>
/// Kayıt Defteri'ne ve kullanıcı verilerine dokunmadan, yalnızca resmi Windows API'leri
/// (shell32 SHQueryRecycleBin/SHEmptyRecycleBin, System32\dism.exe, System32\powercfg.exe)
/// ve ReparsePoint-güvenli dizin işlemleriyle disk alanı tarama ve temizleme servisi.
/// </summary>
public interface IDiskCleanupService
{
    Task<IReadOnlyList<CleanupCategoryScanItem>> ScanCategoriesAsync(CancellationToken cancellationToken = default);

    Task<QueueJobOutcome> CleanCategoriesAsync(
        IReadOnlyList<CleanupCategoryId> selectedIds,
        Action<string>? onOutputLine = null,
        Action<string>? onProgressLine = null,
        CancellationToken cancellationToken = default);

    Task<QueueJobOutcome> RunWinSxSCleanupAsync(
        Action<string>? onOutputLine = null,
        Action<string>? onProgressLine = null,
        CancellationToken cancellationToken = default);

    Task<HibernationStatus> GetHibernationStatusAsync(CancellationToken cancellationToken = default);

    Task<QueueJobOutcome> SetHibernationEnabledAsync(
        bool enable,
        Action<string>? onOutputLine = null,
        CancellationToken cancellationToken = default);
}
