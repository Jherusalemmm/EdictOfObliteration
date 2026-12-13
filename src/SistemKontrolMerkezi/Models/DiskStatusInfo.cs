namespace SistemKontrolMerkezi.Models;

/// <summary>
/// DriveInfo üzerinden okunan tek bir diskin kapasite ve doluluk bilgisini taşır.
/// </summary>
public sealed record DiskStatusInfo(
    string Name,
    string VolumeLabel,
    string DriveFormat,
    DriveType DriveType,
    long TotalBytes,
    long FreeBytes)
{
    public long UsedBytes => Math.Max(0, TotalBytes - FreeBytes);
    public double TotalGb => TotalBytes / (1024d * 1024d * 1024d);
    public double FreeGb => FreeBytes / (1024d * 1024d * 1024d);
    public int UsedPercent => TotalBytes <= 0
        ? 0
        : (int)Math.Clamp(Math.Round((double)UsedBytes / TotalBytes * 100d), 0, 100);
}
