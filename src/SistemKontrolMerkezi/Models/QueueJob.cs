namespace SistemKontrolMerkezi.Models;

public enum QueueJobType
{
    WingetInstall,
    WingetUpgrade,
    WingetUninstall,
    MsStoreInstall,
    MsStoreUpdate,
    WindowsUpdate,
    SystemRepair,
    DiskCleanup,
    SystemHealthCheck,
    FileTransfer
}

public enum QueueJobStatus
{
    Queued,
    Running,
    Completed,
    Failed,
    Cancelled
}

/// <summary>
/// Kuyruktaki tek bir işin çalışma sonucunu taşır.
/// </summary>
public sealed record QueueJobOutcome(
    bool Succeeded,
    string Summary,
    bool RebootRequired = false);

/// <summary>
/// Arayüzde güvenle okunabilen değişmez (immutable) görev anlık görüntüsü.
/// </summary>
public sealed record QueueJobSnapshot(
    Guid Id,
    string DedupeKey,
    string DisplayName,
    QueueJobType JobType,
    QueueJobStatus Status,
    string StatusDetail,
    bool RebootRequired);

/// <summary>
/// Merkezi TaskQueueService içine eklenen tekil kurulum/güncelleme görevi.
/// </summary>
public sealed class QueueJobRequest
{
    public required string DedupeKey { get; init; }
    public required string DisplayName { get; init; }
    public required QueueJobType JobType { get; init; }

    /// <summary>
    /// Aktif iş yürütücüsü: (onLogLine, onProgressText, cancellationToken) -> QueueJobOutcome.
    /// Çalışan iş asla zorla öldürülmez; cancellationToken yalnızca iş başlamadan önceki kontrol içindir.
    /// </summary>
    public required Func<Action<string>, Action<string>, CancellationToken, Task<QueueJobOutcome>> ExecuteAsync { get; init; }

    /// <summary>
    /// Opsiyonel: İşin durumu değiştikçe (Sırada / İşleniyor / Tamamlandı / Hata / İptal) çağrılır.
    /// </summary>
    public Action<QueueJobStatus, string, bool>? OnStatusChanged { get; init; }
}

public enum QueueEnqueueStatus
{
    Enqueued,
    DuplicateRejected,
    QueueDisposed
}

public sealed record QueueEnqueueResult(QueueEnqueueStatus Status, Guid? JobId = null)
{
    public bool WasEnqueued => Status == QueueEnqueueStatus.Enqueued;
}
