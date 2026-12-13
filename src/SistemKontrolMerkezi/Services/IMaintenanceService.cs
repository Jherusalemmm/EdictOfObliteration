using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

public enum OfficialWindowsTool
{
    DiskCleanup,
    SystemRestore,
    ProgramsAndFeatures,
    NetworkConnections,
    WindowsFirewall,
    ComputerManagement,
    SystemProperties,
    Services
}

/// <summary>
/// Yalnızca Windows'un resmi System32 yerleşik araçlarıyla (dism, sfc, netsh, ipconfig, cleanmgr,
/// rstrui, control, mmc) sistem onarımı, ağ sıfırlama ve resmi yönetim kısayolları sağlar.
/// </summary>
public interface IMaintenanceService
{
    Task<QueueJobOutcome> RunDismRestoreHealthAsync(
        Action<string>? onOutputLine = null,
        Action<string>? onProgressLine = null,
        CancellationToken cancellationToken = default);

    Task<QueueJobOutcome> RunSfcScanNowAsync(
        Action<string>? onOutputLine = null,
        Action<string>? onProgressLine = null,
        CancellationToken cancellationToken = default);

    Task<QueueJobOutcome> ResetNetworkStackAsync(
        Action<string>? onOutputLine = null,
        CancellationToken cancellationToken = default);

    bool LaunchOfficialTool(OfficialWindowsTool tool, out string description);

    Task<DirectDownloadResult> DownloadDirectReleaseAsync(
        WingetAppItem app,
        Action<string>? onOutputLine = null,
        Action<string>? onProgressLine = null,
        CancellationToken cancellationToken = default);

    bool OpenFileInExplorer(string filePath);

    Task<(bool Succeeded, string Summary)> LaunchInteractiveInstallerAsync(
        string filePath, string expectedSha256, CancellationToken cancellationToken = default);
}
