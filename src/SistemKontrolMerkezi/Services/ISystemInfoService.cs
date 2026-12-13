using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

/// <summary>
/// Sistem donanım özelliklerini açılışta yalnızca bir kez WMI üzerinden okuyan servis sözleşmesi.
/// </summary>
public interface ISystemInfoService
{
    Task<SystemSpecs> GetSystemSpecsAsync();
}
