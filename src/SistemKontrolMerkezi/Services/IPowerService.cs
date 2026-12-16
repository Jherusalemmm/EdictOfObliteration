using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

/// <summary>
/// Zamanlı kapatma (shutdown) ve güç planı (powercfg) işlemleri için servis sözleşmesi.
/// </summary>
public interface IPowerService
{
    event Action? PowerPlansChanged;

    DateTimeOffset? ScheduledShutdownAt { get; }

    Task<CommandResult> ScheduleShutdownAsync(int delaySeconds, CancellationToken cancellationToken = default);
    Task<CommandResult> CancelShutdownAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PowerPlanInfo>> GetPowerPlansAsync(CancellationToken cancellationToken = default);
    Task<CommandResult> SetActivePowerPlanAsync(Guid planGuid, CancellationToken cancellationToken = default);
    void NotifyPowerPlansChanged();
}
