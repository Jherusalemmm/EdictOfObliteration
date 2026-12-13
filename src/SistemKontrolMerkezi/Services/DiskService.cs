using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

/// <summary>
/// Standart .NET DriveInfo API'si ile hazır diskleri asenkron olarak okur.
/// </summary>
public sealed class DiskService : IDiskService
{
    public Task<IReadOnlyList<DiskStatusInfo>> GetDisksAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run<IReadOnlyList<DiskStatusInfo>>(() =>
        {
            var disks = new List<DiskStatusInfo>();

            foreach (var drive in DriveInfo.GetDrives())
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    if (!drive.IsReady)
                    {
                        continue;
                    }

                    if (drive.DriveType is not (DriveType.Fixed or DriveType.Removable))
                    {
                        continue;
                    }

                    disks.Add(new DiskStatusInfo(
                        drive.Name,
                        drive.VolumeLabel,
                        drive.DriveFormat,
                        drive.DriveType,
                        drive.TotalSize,
                        drive.AvailableFreeSpace));
                }
                catch
                {
                    // Erişilemeyen veya çıkarılan sürücü uygulamanın çökmesine yol açmaz.
                }
            }

            return disks;
        }, cancellationToken);
    }
}
