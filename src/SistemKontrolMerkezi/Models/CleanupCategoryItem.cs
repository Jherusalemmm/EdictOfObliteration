namespace SistemKontrolMerkezi.Models;

public enum CleanupCategoryId
{
    UserTemp,
    WindowsTemp,
    RecycleBin,
    ErrorReports,
    DeliveryOptimization,
    WindowsUpdateCache
}

/// <summary>
/// Tek bir güvenli temizlik kategorisinin tarama sonucunu (boyut ve öğe sayısı) taşır.
/// </summary>
public sealed record CleanupCategoryScanItem(
    CleanupCategoryId Id,
    string DisplayName,
    string Description,
    long SizeBytes,
    long ItemCount,
    bool IsAvailable = true);

/// <summary>
/// Hazırda Bekletme (hiberfil.sys) durumunu ve diskte kapladığı boyutu taşır.
/// </summary>
public sealed record HibernationStatus(
    bool IsEnabled,
    long HiberFileSizeBytes);
