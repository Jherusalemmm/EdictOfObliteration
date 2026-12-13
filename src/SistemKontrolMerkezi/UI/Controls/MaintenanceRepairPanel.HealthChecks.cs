using SistemKontrolMerkezi.Models;
using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

public sealed partial class MaintenanceRepairPanel
{
    private ContextMenuStrip? _healthVolumeMenu;
    private readonly Dictionary<WindowsHealthCheck, (string Title, RepairCard Card)> _healthCards = [];
    private readonly HashSet<Guid> _recommendedJobs = [];
    private RepairCard? _recommendedCard;
    private static readonly WindowsHealthCheck[] RecommendedChecks =
    [
        WindowsHealthCheck.DismScanHealth,
        WindowsHealthCheck.SfcVerifyOnly,
        WindowsHealthCheck.WmiVerifyRepository,
        WindowsHealthCheck.WindowsRecoveryInfo
    ];

    private IEnumerable<RepairCard> BuildHealthCards(WindowsHealthService service)
    {
        yield return BuildHealthCard(service, WindowsHealthCheck.DismCheckHealth,
            L.T("Bileşen deposu durumu (DISM)", "Component store status (DISM)"),
            L.T("Windows’un bileşen deposunda daha önce bozulma kaydedip kaydetmediğini sorgular.",
                "Reports whether Windows has already flagged the component store as corrupted."));
        yield return BuildHealthCard(service, WindowsHealthCheck.DismScanHealth,
            L.T("Bileşen deposu taraması (DISM)", "Component store scan (DISM)"),
            L.T("Windows bileşen deposunu ayrıntılı tarar. Birkaç dakika sürebilir.",
                "Scans the Windows component store for corruption. This can take several minutes."));
        yield return BuildHealthCard(service, WindowsHealthCheck.SfcVerifyOnly,
            L.T("Sistem dosyalarını doğrula (SFC)", "Verify system files (SFC)"),
            L.T("Korunan Windows dosyalarının bütünlüğünü onarım yapmadan denetler.",
                "Verifies protected Windows system files without repairing them."));
        yield return BuildHealthCard(service, WindowsHealthCheck.ChkdskScan,
            L.T("Dosya sistemi taraması (CHKDSK)", "File system scan (CHKDSK)"),
            L.T("Seçilen yerel NTFS sürücüsünü Windows çalışırken tarar. Windows bazı hataları tarama sırasında düzeltebilir.",
                "Scans the selected local NTFS volume while Windows is running. Windows may fix some errors during the scan."));
        yield return BuildHealthCard(service, WindowsHealthCheck.WmiVerifyRepository,
            L.T("WMI deposunu doğrula", "Verify the WMI repository"),
            L.T("Windows Yönetim Araçları deposunun tutarlılığını denetler.",
                "Checks the consistency of the Windows Management Instrumentation repository."));
        yield return BuildHealthCard(service, WindowsHealthCheck.WindowsRecoveryInfo,
            L.T("Kurtarma ortamı durumu (WinRE)", "Recovery environment status (WinRE)"),
            L.T("Windows Kurtarma Ortamı’nın durumunu ve kayıtlı kurtarma imajını gösterir.",
                "Displays the status of the Windows Recovery Environment and its registered recovery image."));
    }

    private RepairCard BuildHealthCard(WindowsHealthService service, WindowsHealthCheck check, string title, string description)
    {
        bool needsVolume = check == WindowsHealthCheck.ChkdskScan;
        string command = WindowsHealthService.GetCommandText(check, null);
        var card = BuildRepairCard(title, command, description,
            needsVolume ? L.T("Sürücü Seç", "Select Volume") : L.T("Sıraya Ekle", "Queue Check"),
            command, accentHighlight: false);
        card.Action.AccessibleName = title;
        ApplyHealthPermission(service, card);
        _healthCards.Add(check, (title, card));

        if (needsVolume)
        {
            card.Action.Click += async (_, _) => await ChooseHealthVolumeAsync(service, check, title, description, card);
        }
        else
        {
            card.Action.Click += (_, _) => ConfirmAndQueueHealthCheck(service, check, title, description, card);
        }

        return card;
    }

    private RepairCard BuildRecommendedHealthCard(WindowsHealthService service)
    {
        string title = L.T("Önerilen Sağlık Denetimleri", "Recommended Health Checks");
        string description = L.T(
            "Windows bileşen deposunu ve sistem dosyalarını tarar, WMI deposu ile kurtarma ortamını denetler. Sonuçlar canlı günlükte görünür.",
            "Scans the Windows component store and system files, verifies the WMI repository, and checks the recovery environment. Results appear in the live log.");
        string commands = string.Join(Environment.NewLine,
            RecommendedChecks.Select(check => WindowsHealthService.GetCommandText(check, null)));
        var card = BuildRepairCard(title, "DISM → SFC → WMI → WinRE", description,
            L.T("Denetimleri Sıraya Ekle", "Queue Checks"), commands, accentHighlight: true);
        _recommendedCard = card;
        card.Action.AccessibleName = title;
        ApplyHealthPermission(service, card);
        card.Action.Click += (_, _) =>
        {
            if (!service.HasAdministratorAccess || !card.Action.Enabled
                || MessageBox.Show(this, $"{description}\n\n{commands}", title, MessageBoxButtons.OKCancel,
                    MessageBoxIcon.Information, MessageBoxDefaultButton.Button2) != DialogResult.OK
                || IsDisposed)
            {
                return;
            }

            _recommendedJobs.Clear();
            foreach (var check in RecommendedChecks)
            {
                var (checkTitle, checkCard) = _healthCards[check];
                var result = EnqueueHealthCheck(service, check, checkTitle, checkCard, null);
                if (result.JobId is { } id)
                {
                    _recommendedJobs.Add(id);
                }
                else if (result.Status == QueueEnqueueStatus.DuplicateRejected)
                {
                    var pending = _taskQueue.GetSnapshot().LastOrDefault(job => job.DedupeKey == $"health:{check}");
                    if (pending is not null)
                    {
                        _recommendedJobs.Add(pending.Id);
                    }
                }
            }

            RefreshRecommendedHealthStatus();
            if (_recommendedJobs.Count == 0)
            {
                _statusLabel.Text = L.T("Denetimler kuyruğa eklenemedi.", "Could not queue the health checks.");
            }
        };
        return card;
    }

    private void ApplyHealthPermission(WindowsHealthService service, RepairCard card)
    {
        card.Action.Enabled = service.HasAdministratorAccess;
        if (!card.Action.Enabled)
        {
            card.Badge.Text = L.T("Yönetici gerekli", "Admin required");
            card.Badge.ForeColor = _theme.AmberAlert;
            _toolTip.SetToolTip(card.Badge, L.T("Bu denetim için uygulamayı yönetici olarak açın.",
                "Run the app as administrator to start this check."));
        }
    }

    private void RefreshRecommendedHealthStatus()
    {
        if (_recommendedCard is not { } card || _recommendedJobs.Count == 0)
        {
            return;
        }

        var jobs = _taskQueue.GetSnapshot().Where(job => _recommendedJobs.Contains(job.Id)).ToArray();
        if (jobs.Length == 0)
        {
            return;
        }

        var summary = jobs.Any(job => job.Status == QueueJobStatus.Running) ? QueueJobStatus.Running
            : jobs.Any(job => job.Status == QueueJobStatus.Queued) ? QueueJobStatus.Queued
            : jobs.Any(job => job.Status == QueueJobStatus.Failed) ? QueueJobStatus.Failed
            : jobs.Any(job => job.Status == QueueJobStatus.Cancelled) ? QueueJobStatus.Cancelled : QueueJobStatus.Completed;
        card.Badge.Text = summary switch
        {
            QueueJobStatus.Running => L.T("Çalışıyor…", "Running…"),
            QueueJobStatus.Queued => L.T("Sırada", "Queued"),
            QueueJobStatus.Failed => L.T("Günlüğe bakın", "See log"),
            QueueJobStatus.Cancelled => L.T("İptal", "Cancelled"),
            _ => L.T("Tamamlandı", "Done")
        };
        card.Badge.ForeColor = summary switch
        {
            QueueJobStatus.Queued or QueueJobStatus.Running => _theme.AmberAlert,
            QueueJobStatus.Failed => _theme.CrimsonBright,
            _ => _theme.PhosphorSecondary
        };
        card.Action.Enabled = summary is not (QueueJobStatus.Queued or QueueJobStatus.Running);
    }

    private async Task ChooseHealthVolumeAsync(
        WindowsHealthService service, WindowsHealthCheck check, string title, string description, RepairCard card)
    {
        card.Action.Enabled = false;
        card.Badge.Text = L.T("Okunuyor…", "Reading…");
        IReadOnlyList<string> volumes;
        try
        {
            volumes = await service.GetNtfsVolumesAsync();
        }
        catch (Exception)
        {
            if (!IsDisposed && !Disposing)
            {
                SetHealthCardReady(card);
                _statusLabel.Text = L.T("NTFS sürücüleri okunamadı. Tekrar deneyin.", "Could not read NTFS volumes. Try again.");
            }
            return;
        }

        if (IsDisposed || Disposing)
        {
            return;
        }

        SetHealthCardReady(card);
        if (volumes.Count == 0)
        {
            _statusLabel.Text = L.T("Kullanılabilir yerel NTFS sürücüsü bulunamadı.", "No local NTFS volume is available.");
            return;
        }

        var menu = _healthVolumeMenu ??= new ContextMenuStrip
        {
            ShowImageMargin = false,
            BackColor = _theme.InputSurface,
            ForeColor = _theme.PhosphorPrimary,
            Font = card.Action.Font,
            Renderer = new CogitatorMenuRenderer(_theme)
        };
        while (menu.Items.Count > 0)
        {
            menu.Items[0].Dispose();
        }
        foreach (string volume in volumes)
        {
            var item = new ToolStripMenuItem(volume);
            item.Click += (_, _) => ConfirmAndQueueHealthCheck(service, check, title, description, card, volume);
            menu.Items.Add(item);
        }
        menu.Show(card.Action, new Point(0, card.Action.Height));
    }

    private void ConfirmAndQueueHealthCheck(WindowsHealthService service, WindowsHealthCheck check,
        string title, string description, RepairCard card, string? volume = null)
    {
        if (IsDisposed || !service.HasAdministratorAccess)
        {
            return;
        }

        string command = WindowsHealthService.GetCommandText(check, volume);
        var confirm = MessageBox.Show(this, $"{description}\n\n{command}",
            L.T("Denetimi Sıraya Ekle", "Queue Health Check"),
            MessageBoxButtons.OKCancel, MessageBoxIcon.Information, MessageBoxDefaultButton.Button2);
        if (confirm != DialogResult.OK || IsDisposed)
        {
            return;
        }

        var result = EnqueueHealthCheck(service, check, title, card, volume);
        if (!result.WasEnqueued)
        {
            HandleEnqueueFeedback(title, result);
        }
    }

    private QueueEnqueueResult EnqueueHealthCheck(
        WindowsHealthService service, WindowsHealthCheck check, string title, RepairCard card, string? volume)
    {
        card.Action.Enabled = false;
        string name = volume is null ? title : $"{title} ({volume})";
        var result = _taskQueue.Enqueue(new QueueJobRequest
        {
            DedupeKey = $"health:{check}",
            DisplayName = name,
            JobType = QueueJobType.SystemHealthCheck,
            ExecuteAsync = (onLog, _, ct) => service.RunAsync(check, volume, onLog, ct),
            OnStatusChanged = (status, detail, _) => UpdateHealthCardSafe(title, card, status, detail)
        });
        if (result.Status == QueueEnqueueStatus.QueueDisposed)
        {
            SetHealthCardReady(card);
        }
        return result;
    }

    private void UpdateHealthCardSafe(string title, RepairCard card, QueueJobStatus status, string detail)
    {
        if (!IsHandleCreated || IsDisposed || Disposing)
        {
            return;
        }

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(() => UpdateHealthCardSafe(title, card, status, detail));
            }
            catch (InvalidOperationException)
            {
                // Pencere kapanıyor.
            }
            return;
        }

        card.Action.Enabled = status is not (QueueJobStatus.Queued or QueueJobStatus.Running);
        UpdateRepairStatusSafe(title, card.Badge, status, detail);
        _toolTip.SetToolTip(card.Badge, detail);
        RefreshRecommendedHealthStatus();
    }

    private void SetHealthCardReady(RepairCard card)
    {
        card.Action.Enabled = true;
        card.Badge.ForeColor = _theme.PhosphorReadableMuted;
        card.Badge.Text = L.T("Hazır", "Ready");
    }
}
