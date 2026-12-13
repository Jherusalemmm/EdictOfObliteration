using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

/// <summary>
/// PerformanceCounter tabanlı hafif CPU ve RAM izleme servisi sözleşmesi.
/// </summary>
public interface IPerformanceMonitorService : IDisposable
{
    Task<bool> InitializeAsync(CancellationToken cancellationToken = default);
    LiveMetrics ReadSample();
}
