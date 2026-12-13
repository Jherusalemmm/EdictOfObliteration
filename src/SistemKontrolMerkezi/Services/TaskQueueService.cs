using System.Threading.Channels;
using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

/// <summary>
/// Tek okuyuculu Channel tabanlı (Max Concurrency = 1)
/// merkezi görev sırası motoru. Aynı anda yalnızca 1 Winget / MS Store / Windows Update işi yürütülür;
/// aktif olarak diske yazan iş asla Process.Kill ile kesilmez, yalnızca bekleyen sıradakiler iptal edilir.
/// </summary>
public sealed class TaskQueueService : ITaskQueueService
{
    private sealed class QueueJobEntry
    {
        public Guid Id { get; } = Guid.NewGuid();
        public required string DedupeKey { get; init; }
        public required string DisplayName { get; init; }
        public required QueueJobType JobType { get; init; }
        public required Func<Action<string>, Action<string>, CancellationToken, Task<QueueJobOutcome>>? ExecuteAsync { get; set; }
        public Action<QueueJobStatus, string, bool>? OnStatusChanged { get; set; }

        public TaskCompletionSource QueuedNotification { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public QueueJobStatus Status { get; set; } = QueueJobStatus.Queued;
        public string StatusDetail { get; set; } = L.T("Sırada", "Queued");
        public bool RebootRequired { get; set; }

        public void ReleaseCallbacks()
        {
            ExecuteAsync = null;
            OnStatusChanged = null;
        }

        public QueueJobSnapshot ToSnapshot() =>
            new(Id, DedupeKey, DisplayName, JobType, Status, StatusDetail, RebootRequired);
    }

    private readonly object _stateLock = new();
    private readonly List<QueueJobEntry> _jobs = [];
    private readonly Channel<QueueJobEntry> _channel;

    private bool _isRebootRequired;
    private bool _isDisposed;

    public event Action? QueueChanged;
    public event Action<string>? LogLineReceived;
    public event Action<string>? ActiveProgressChanged;
    public event Action<bool>? RebootRequiredChanged;

    public bool HasPendingOrRunningWork
    {
        get
        {
            lock (_stateLock)
            {
                return _jobs.Any(j => j.Status is QueueJobStatus.Queued or QueueJobStatus.Running);
            }
        }
    }

    public bool IsRebootRequired
    {
        get
        {
            lock (_stateLock)
            {
                return _isRebootRequired;
            }
        }
    }

    public TaskQueueService()
    {
        _channel = Channel.CreateUnbounded<QueueJobEntry>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false
        });

        _ = Task.Run(ProcessQueueLoopAsync);
    }

    public IReadOnlyList<QueueJobSnapshot> GetSnapshot()
    {
        lock (_stateLock)
        {
            return _jobs.Select(j => j.ToSnapshot()).ToList();
        }
    }

    public QueueEnqueueResult Enqueue(QueueJobRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        QueueJobEntry entry;
        lock (_stateLock)
        {
            if (_isDisposed)
            {
                return new QueueEnqueueResult(QueueEnqueueStatus.QueueDisposed);
            }

            // Tekrar ekleme koruması: aynı DedupeKey zaten sırada veya işleniyorsa reddet
            bool duplicateExists = _jobs.Any(j =>
                j.Status is QueueJobStatus.Queued or QueueJobStatus.Running
                && string.Equals(j.DedupeKey, request.DedupeKey, StringComparison.OrdinalIgnoreCase));

            if (duplicateExists)
            {
                return new QueueEnqueueResult(QueueEnqueueStatus.DuplicateRejected);
            }

            entry = new QueueJobEntry
            {
                DedupeKey = request.DedupeKey,
                DisplayName = request.DisplayName,
                JobType = request.JobType,
                ExecuteAsync = request.ExecuteAsync,
                OnStatusChanged = request.OnStatusChanged,
                Status = QueueJobStatus.Queued,
                StatusDetail = L.T("Sırada", "Queued")
            };

            _jobs.Add(entry);
            if (!_channel.Writer.TryWrite(entry))
            {
                _jobs.Remove(entry);
                return new QueueEnqueueResult(QueueEnqueueStatus.QueueDisposed);
            }
        }

        try
        {
            NotifyJobCallbackSafe(entry, QueueJobStatus.Queued, L.T("Sırada", "Queued"), rebootRequired: false);
            PublishLog(L.T($"[SIRA] Kuyruğa eklendi ({FormatJobType(entry.JobType)}): {entry.DisplayName}", $"[QUEUE] Enqueued ({FormatJobType(entry.JobType)}): {entry.DisplayName}"));
            RaiseQueueChanged();
        }
        finally
        {
            entry.QueuedNotification.SetResult();
        }

        return new QueueEnqueueResult(QueueEnqueueStatus.Enqueued, entry.Id);
    }

    public bool RemoveQueuedJob(Guid jobId)
    {
        QueueJobEntry? target;
        lock (_stateLock)
        {
            target = _jobs.FirstOrDefault(j => j.Id == jobId && j.Status == QueueJobStatus.Queued);
            if (target is null)
            {
                return false;
            }

            target.Status = QueueJobStatus.Cancelled;
            target.StatusDetail = L.T("Sıradan çıkarıldı", "Removed from queue");
        }

        _ = NotifyCancellationAsync(target);
        PublishLog(L.T($"[SIRA] Bekleyen iş kuyruktan çıkarıldı: {target.DisplayName}", $"[QUEUE] Removed pending job: {target.DisplayName}"));
        RaiseQueueChanged();
        return true;
    }

    public int CancelRemainingQueue()
    {
        List<QueueJobEntry> cancelled;
        bool hasRunning;
        lock (_stateLock)
        {
            cancelled = _jobs.Where(j => j.Status == QueueJobStatus.Queued).ToList();
            hasRunning = _jobs.Any(j => j.Status == QueueJobStatus.Running);

            foreach (var job in cancelled)
            {
                job.Status = QueueJobStatus.Cancelled;
                job.StatusDetail = L.T("Kuyruk durduruldu", "Queue stopped");
            }
        }

        foreach (var job in cancelled)
        {
            _ = NotifyCancellationAsync(job);
        }

        if (cancelled.Count > 0 || hasRunning)
        {
            string note = hasRunning
                ? L.T(
                    $"[SIRA] Kalan {cancelled.Count} bekleyen iş iptal edildi. Aktif iş güvenle tamamlanacak (zorla sonlandırılmaz).",
                    $"[QUEUE] Cancelled {cancelled.Count} pending job(s). Active job will complete safely (never force-killed).")
                : L.T(
                    $"[SIRA] Bekleyen {cancelled.Count} iş iptal edildi.",
                    $"[QUEUE] Cancelled {cancelled.Count} pending job(s).");
            PublishLog(note);
            RaiseQueueChanged();
        }

        return cancelled.Count;
    }

    public int ClearFinishedJobs()
    {
        int removed;
        lock (_stateLock)
        {
            removed = _jobs.RemoveAll(j => j.Status is QueueJobStatus.Completed or QueueJobStatus.Failed or QueueJobStatus.Cancelled);
        }

        if (removed > 0)
        {
            RaiseQueueChanged();
        }

        return removed;
    }

    public void PublishLog(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        try
        {
            LogLineReceived?.Invoke(message);
        }
        catch
        {
            // UI dinleyici hataları sıra motorunu durdurmaz.
        }
    }

    private async Task NotifyCancellationAsync(QueueJobEntry job)
    {
        await job.QueuedNotification.Task.ConfigureAwait(false);
        NotifyJobCallbackSafe(job, QueueJobStatus.Cancelled, job.StatusDetail, rebootRequired: false);
        lock (_stateLock)
        {
            job.ReleaseCallbacks();
        }
    }

    private async Task ProcessQueueLoopAsync()
    {
        await foreach (var job in _channel.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            // İş sıraya alınmış olarak bildirilene kadar işleyiciye geçme.
            await job.QueuedNotification.Task.ConfigureAwait(false);
            // Kuyruktan çıkarıldıysa veya durdurulduysa çalıştırmadan atla
            Func<Action<string>, Action<string>, CancellationToken, Task<QueueJobOutcome>>? executor;
            lock (_stateLock)
            {
                if (_isDisposed || job.Status != QueueJobStatus.Queued)
                {
                    continue;
                }

                job.Status = QueueJobStatus.Running;
                job.StatusDetail = L.T("İşleniyor...", "Running...");
                executor = job.ExecuteAsync;
            }

            NotifyJobCallbackSafe(job, QueueJobStatus.Running, L.T("İşleniyor...", "Running..."), rebootRequired: false);
            RaiseQueueChanged();
            RaiseActiveProgress($"{FormatJobType(job.JobType)}: {job.DisplayName}");
            PublishLog(L.T($">>> [İŞLENİYOR] ({FormatJobType(job.JobType)}) {job.DisplayName}", $">>> [RUNNING] ({FormatJobType(job.JobType)}) {job.DisplayName}"));

            QueueJobOutcome outcome;
            try
            {
                if (executor is null)
                {
                    outcome = new QueueJobOutcome(false, L.T("Görev çalıştırıcısı bulunamadı.", "Task executor not found."));
                }
                else
                {
                    // Aktif iş asla Process.Kill ile kesilmez; yalnızca CancellationToken.None ile güvenle tamamlanır
                    outcome = await executor(
                        line => PublishLog(line),
                        progress => RaiseActiveProgress($"{job.DisplayName} — {progress}"),
                        CancellationToken.None).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                outcome = new QueueJobOutcome(false, L.T($"Beklenmeyen hata: {ex.Message}", $"Unexpected error: {ex.Message}"));
                PublishLog(L.T($"[Hata] {job.DisplayName}: {ex.GetType().Name}: {ex.Message}", $"[Error] {job.DisplayName}: {ex.GetType().Name}: {ex.Message}"));
            }

            bool rebootBecameTrue = false;
            QueueJobStatus finalStatus = outcome.Succeeded ? QueueJobStatus.Completed : QueueJobStatus.Failed;
            string summary = string.IsNullOrWhiteSpace(outcome.Summary)
                ? (outcome.Succeeded ? L.T("Tamamlandı", "Completed") : L.T("Hata", "Error"))
                : outcome.Summary;

            lock (_stateLock)
            {
                job.Status = finalStatus;
                job.StatusDetail = summary;
                job.RebootRequired = outcome.RebootRequired;

                if (outcome.RebootRequired && !_isRebootRequired)
                {
                    _isRebootRequired = true;
                    rebootBecameTrue = true;
                }
            }

            NotifyJobCallbackSafe(job, finalStatus, summary, outcome.RebootRequired);
            lock (_stateLock)
            {
                job.ReleaseCallbacks();
            }
            string doneTag = outcome.Succeeded ? L.T("TAMAMLANDI", "DONE") : L.T("HATA", "ERROR");
            PublishLog($"<<< [{doneTag}] {job.DisplayName}: {summary}");

            if (rebootBecameTrue)
            {
                PublishLog(L.T(
                    "[UYARI] Yeniden başlatma gerekli! Sistem otomatik yeniden başlatılmayacak.",
                    "[WARNING] Restart required! The system will NOT restart automatically."));
                RaiseRebootRequiredChanged(true);
            }

            RaiseQueueChanged();
            RaiseActiveProgress(HasPendingOrRunningWork
                ? L.T("Sıradaki işe geçiliyor...", "Moving to next job...")
                : L.T("Kuyruk boş — hazır.", "Queue idle — ready."));
        }
    }

    private void RaiseQueueChanged()
    {
        try
        {
            QueueChanged?.Invoke();
        }
        catch
        {
            // Dinleyici hatası yoksayılır.
        }
    }

    private void RaiseActiveProgress(string text)
    {
        try
        {
            ActiveProgressChanged?.Invoke(text);
        }
        catch
        {
            // Dinleyici hatası yoksayılır.
        }
    }

    private void RaiseRebootRequiredChanged(bool required)
    {
        try
        {
            RebootRequiredChanged?.Invoke(required);
        }
        catch
        {
            // Dinleyici hatası yoksayılır.
        }
    }

    private static void NotifyJobCallbackSafe(QueueJobEntry entry, QueueJobStatus status, string detail, bool rebootRequired)
    {
        try
        {
            var cb = entry.OnStatusChanged;
            cb?.Invoke(status, detail, rebootRequired);
        }
        catch
        {
            // Geri çağırım hatası kuyruk akışını bozmaz.
        }
    }

    public static string FormatJobType(QueueJobType type) => type switch
    {
        QueueJobType.WingetInstall => "Winget",
        QueueJobType.WingetUpgrade => L.T("Winget Güncelleme", "Winget Update"),
        QueueJobType.WingetUninstall => L.T("Winget Kaldırma", "Winget Uninstall"),
        QueueJobType.MsStoreInstall => "MS Store",
        QueueJobType.MsStoreUpdate => L.T("Store Güncelleme", "Store Update"),
        QueueJobType.WindowsUpdate => "Windows Update",
        QueueJobType.SystemRepair => L.T("Sistem Onarımı", "System Repair"),
        QueueJobType.SystemHealthCheck => L.T("Sağlık Denetimi", "Health Check"),
        QueueJobType.FileTransfer => L.T("Dosya işlemi", "File operation"),
        QueueJobType.DiskCleanup => L.T("Alan Temizliği", "Disk Cleanup"),
        _ => L.T("Görev", "Job")
    };

    public void Dispose()
    {
        lock (_stateLock)
        {
            if (_isDisposed)
            {
                return;
            }
            _isDisposed = true;
            _channel.Writer.TryComplete();
        }

        // Başlamış iş, kanal kapanmadan önce kendi sonucunu üretir.
        CancelRemainingQueue();
    }
}
