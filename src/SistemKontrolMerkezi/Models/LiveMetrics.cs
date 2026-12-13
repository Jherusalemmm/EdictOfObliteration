namespace SistemKontrolMerkezi.Models;

/// <summary>
/// Sıfır çekirdek sürücüsüyle okunan 8 canlı sistem telemetri değerini taşır.
/// </summary>
public sealed record LiveMetrics(
    double? CpuPercent,
    double? RamPercent,
    double? CpuClockGhz,
    double? GpuTempC,
    double? GpuPercent,
    double? MainSsdPercent,
    double? NetworkBytesPerSec,
    TimeSpan SystemUptime,
    bool IsAvailable);
