namespace SistemKontrolMerkezi.Models;

/// <summary>
/// Açılışta yalnızca 1 kez WMI üzerinden okunan işletim sistemi ve temel donanım bilgilerini taşır.
/// </summary>
public sealed record SystemSpecs(
    string OsVersion,
    string Cpu,
    string Gpu,
    string Ram,
    string Motherboard,
    ulong TotalRamBytes);
