using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

/// <summary>
/// Takılı disklerin kapasite ve doluluk bilgisini okuyan servis sözleşmesi.
/// </summary>
public interface IDiskService
{
    Task<IReadOnlyList<DiskStatusInfo>> GetDisksAsync(CancellationToken cancellationToken = default);
}
