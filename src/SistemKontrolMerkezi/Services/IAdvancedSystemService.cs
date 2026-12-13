using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

/// <summary>
/// Uyarı onaylı Gelişmiş Menü (WinUtil düzeni) için geri alınabilir Kayıt Defteri/hizmet ince ayarları,
/// Windows isteğe bağlı özellikleri, gelişmiş onarımlar ve klasik denetim panellerini yönetir.
/// </summary>
public interface IAdvancedSystemService
{
    IReadOnlyList<AdvancedTweakItem> GetTweaks();

    IReadOnlySet<string> GetPresetTweakIds(string presetName);

    bool IsTweakApplied(AdvancedTweakItem tweak);

    Task<QueueJobOutcome> ApplyTweakAsync(
        AdvancedTweakItem tweak,
        Action<string>? onOutputLine = null,
        CancellationToken cancellationToken = default);

    Task<QueueJobOutcome> RevertTweakAsync(
        AdvancedTweakItem tweak,
        Action<string>? onOutputLine = null,
        CancellationToken cancellationToken = default);

    IReadOnlyList<WindowsFeatureItem> GetOptionalFeatures();

    Task<QueueJobOutcome> EnableOptionalFeatureAsync(
        WindowsFeatureItem feature,
        Action<string>? onOutputLine = null,
        CancellationToken cancellationToken = default);

    Task<QueueJobOutcome> CreateRestorePointAsync(
        Action<string>? onOutputLine = null,
        CancellationToken cancellationToken = default);

    Task<QueueJobOutcome> AddUltimatePerformancePlanAsync(
        Action<string>? onOutputLine = null,
        CancellationToken cancellationToken = default);

    Task<QueueJobOutcome> RemoveUltimatePerformancePlanAsync(
        Action<string>? onOutputLine = null,
        CancellationToken cancellationToken = default);

    Task<QueueJobOutcome> ResyncTimeAsync(
        Action<string>? onOutputLine = null,
        CancellationToken cancellationToken = default);

    Task<QueueJobOutcome> ResetWindowsUpdateComponentsAsync(
        Action<string>? onOutputLine = null,
        CancellationToken cancellationToken = default);

    Task<QueueJobOutcome> ResetNetworkStackAsync(
        Action<string>? onOutputLine = null,
        CancellationToken cancellationToken = default);

    Task<QueueJobOutcome> RunSystemCorruptionScanAsync(
        Action<string>? onOutputLine = null,
        CancellationToken cancellationToken = default);

    Task<QueueJobOutcome> RefreshWingetSourcesAsync(
        Action<string>? onOutputLine = null,
        CancellationToken cancellationToken = default);

    Task<QueueJobOutcome> SetLegacyF8BootMenuAsync(
        bool enable,
        Action<string>? onOutputLine = null,
        CancellationToken cancellationToken = default);

    IReadOnlyList<LegacyPanelItem> GetLegacyPanels();

    bool LaunchLegacyPanel(LegacyPanelItem panel, out string errorMessage);
}
