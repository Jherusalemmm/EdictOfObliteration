using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

/// <summary>
/// Winget, Microsoft Store ve Windows Update işlemlerini tekil kilit (Max Concurrency = 1)
/// altında çakışmasız sırayla yürüten merkezi sıra servisi sözleşmesi.
/// </summary>
public interface ITaskQueueService : IDisposable
{
    event Action? QueueChanged;
    event Action<string>? LogLineReceived;
    event Action<string>? ActiveProgressChanged;
    event Action<bool>? RebootRequiredChanged;

    bool HasPendingOrRunningWork { get; }
    bool IsRebootRequired { get; }

    IReadOnlyList<QueueJobSnapshot> GetSnapshot();
    QueueEnqueueResult Enqueue(QueueJobRequest request);
    bool RemoveQueuedJob(Guid jobId);
    int CancelRemainingQueue();
    int ClearFinishedJobs();
    void PublishLog(string message);
}
