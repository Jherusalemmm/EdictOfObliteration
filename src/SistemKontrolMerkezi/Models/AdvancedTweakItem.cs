using Microsoft.Win32;

namespace SistemKontrolMerkezi.Models;

/// <summary>
/// WinUtil ekran düzenindeki 3 ince ayar sütununu tanımlar.
/// </summary>
public enum AdvancedTweakGroup
{
    Essential,
    Advanced,
    Customize
}

/// <summary>
/// Gelişmiş Menü'deki tek bir geri alınabilir Kayıt Defteri girdisini tanımlar.
/// </summary>
public sealed record RegistryTweakEntry(
    RegistryHive Hive,
    string SubKeyPath,
    string ValueName,
    RegistryValueKind ValueKind,
    object ApplyValue,
    object? DefaultValue,
    bool DeleteOnRevert = false,
    bool DeleteSubKeyOnRevert = false);

/// <summary>
/// Geri alınabilir Windows hizmet başlangıç türü değişikliğini tanımlar.
/// </summary>
public sealed record ServiceStartupEntry(
    string ServiceName,
    string ApplyStartMode,
    string DefaultStartMode);

/// <summary>
/// Gelişmiş Menü'de uygulanabilir ve varsayılana geri döndürülebilir sistem ince ayarını tanımlar.
/// </summary>
public sealed record AdvancedTweakItem(
    string Id,
    AdvancedTweakGroup Group,
    string NameTr,
    string NameEn,
    string DescriptionTr,
    string DescriptionEn,
    string ImpactTr,
    string ImpactEn,
    string RevertNoteTr,
    string RevertNoteEn,
    IReadOnlyList<RegistryTweakEntry> Entries,
    IReadOnlyList<ServiceStartupEntry>? Services = null,
    string? CommandActionId = null,
    bool RequiresExplorerRestart = false);

/// <summary>
/// DISM üzerinden etkinleştirilebilen Windows isteğe bağlı özelliğini tanımlar.
/// </summary>
public sealed record WindowsFeatureItem(
    string Id,
    string NameTr,
    string NameEn,
    string DescriptionTr,
    string DescriptionEn,
    IReadOnlyList<string> DismFeatureNames,
    bool IsCapability = false,
    bool IsRegBackupTask = false);

/// <summary>
/// Klasik Windows Denetim Masası kısayolunu tanımlar.
/// </summary>
public sealed record LegacyPanelItem(
    string Id,
    string NameTr,
    string NameEn,
    string DescriptionTr,
    string DescriptionEn,
    string ToolPath,
    IReadOnlyList<string> Arguments);
