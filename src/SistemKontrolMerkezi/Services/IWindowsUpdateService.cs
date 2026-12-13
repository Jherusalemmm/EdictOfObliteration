using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

/// <summary>
/// Harici modül veya PowerShell script'i kullanmadan doğrudan Windows'un yerleşik
/// Windows Update Agent (WUA) COM API'si üzerinden tarama, indirme ve kurulum sözleşmesi.
/// </summary>
public interface IWindowsUpdateService
{
    Task<IReadOnlyList<WindowsUpdateItem>> ScanMissingUpdatesAsync(
        Action<string>? onLogLine = null,
        CancellationToken cancellationToken = default);

    Task<QueueJobOutcome> DownloadAndInstallUpdateAsync(
        WindowsUpdateItem update,
        Action<string>? onLogLine = null,
        Action<string>? onProgressText = null,
        CancellationToken cancellationToken = default);

    bool OpenWindowsUpdateSettings();
}
