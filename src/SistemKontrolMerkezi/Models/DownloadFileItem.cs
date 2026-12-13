namespace SistemKontrolMerkezi.Models;

/// <summary>
/// İndirilenler klasöründe taranan ve filtrelenebilen dosya kategorileri.
/// </summary>
public enum DownloadFileCategory
{
    Installer,
    Image,
    Video,
    Archive,
    Document,
    Audio,
    DiskImage,
    Code,
    Partial,
    Other
}

/// <summary>
/// İndirilenler klasöründen tespit edilen tek bir dosyayı temsil eder.
/// </summary>
public sealed record DownloadFileItem(
    string FileName,
    string FullPath,
    string Extension,
    DownloadFileCategory Category,
    long SizeBytes,
    DateTime LastModifiedLocal);

/// <summary>
/// İndirilenler klasörü taramasının sonucunu ve çözümlenen klasör yolunu taşır.
/// </summary>
public sealed record DownloadsScanResult(
    string DownloadsDirectory,
    IReadOnlyList<DownloadFileItem> Files,
    int SkippedEntries = 0);
