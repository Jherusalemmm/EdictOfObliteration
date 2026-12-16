using SistemKontrolMerkezi.Models;
using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

/// <summary>
/// Sağ Ana Alan — Bakım &amp; Onarım > Onarım &amp; Sağlık Alt Paneli:
/// DISM, SFC /scannow ve Sıralı Tam Onarım (DISM → SFC) işlemlerini ferah açıklamalı kartlar,
/// canlı durum rozetleri ve anlaşılır onay pencereleriyle merkezi TaskQueueService üzerinden yönetir.
/// </summary>
public sealed partial class MaintenanceRepairPanel : UserControl
{
    private readonly CogitatorTheme _theme;
    private readonly IMaintenanceService _maintenanceService;
    private readonly ITaskQueueService _taskQueue;

    private readonly Label _dismBadgeLabel;
    private readonly Label _sfcBadgeLabel;
    private readonly Label _comboBadgeLabel;
    private readonly Label _statusLabel;
    private readonly HoverToolTip _toolTip;

    public event Action<string>? StatusMessageChanged;

    public MaintenanceRepairPanel(
        CogitatorTheme theme,
        IMaintenanceService maintenanceService,
        WindowsHealthService windowsHealthService,
        ITaskQueueService taskQueue)
    {
        _theme = theme;
        _toolTip = new HoverToolTip(theme);
        _maintenanceService = maintenanceService;
        _taskQueue = taskQueue;

        DoubleBuffered = true;
        BackColor = _theme.CrtScreenBack;
        ForeColor = _theme.PhosphorPrimary;
        Font = _theme.BodyFont;

        int statusHeight = Math.Max(22, _theme.SmallMonoFont.Height + 6);

        var dismCard = BuildRepairCard(
            title: L.T("DISM Sistem İmajı Onarımı", "DISM System Image Repair"),
            commandTag: "dism /Online /Cleanup-Image /RestoreHealth",
            description: L.T(
                "Windows bileşen deposundaki (WinSxS) hasarlı dosyaları tarar ve resmi Windows Update kaynağından onarır. Kişisel dosyalarınıza ve uygulamalarınıza dokunmaz.",
                "Scans the Windows Component Store (WinSxS) for corruption and repairs it from official Windows Update sources. Never touches personal files or apps."),
            buttonText: L.T("DISM Sıraya Ekle", "Queue DISM"),
            tooltip: L.T("System32\\dism.exe ile Windows bileşen deposunu onarır", "Repairs the Windows Component Store via System32\\dism.exe"),
            accentHighlight: false,
            onClick: EnqueueDismRepair);

        _dismBadgeLabel = dismCard.Badge;

        var sfcCard = BuildRepairCard(
            title: L.T("SFC Sistem Dosyası Doğrulaması", "SFC System File Verification"),
            commandTag: "sfc /scannow",
            description: L.T(
                "Korunan tüm Windows sistem dosyalarının bütünlüğünü doğrular ve bozuk ya da eksik sistem dosyalarını resmi önbellekten otomatik onarır.",
                "Verifies the integrity of all protected Windows system files and restores corrupted or missing files from the official cache."),
            buttonText: L.T("SFC Sıraya Ekle", "Queue SFC"),
            tooltip: L.T("System32\\sfc.exe /scannow ile korunan sistem dosyalarını tarar ve onarır", "Scans and repairs protected system files via System32\\sfc.exe /scannow"),
            accentHighlight: false,
            onClick: EnqueueSfcRepair);

        _sfcBadgeLabel = sfcCard.Badge;

        var comboCard = BuildRepairCard(
            title: L.T("Sıralı Tam Sistem Onarımı (Önerilen)", "Full Guided System Repair (Recommended)"),
            commandTag: L.T("1. DISM /RestoreHealth  →  2. SFC /scannow", "1. DISM /RestoreHealth  →  2. SFC /scannow"),
            description: L.T(
                "Resmi Microsoft önerisiyle önce bileşen deposunu (DISM) onarır, hemen ardından sistem dosyalarını (SFC) doğrular. İki işlem merkezi kuyrukta sırayla çalışır.",
                "Follows Microsoft's recommended order: repairs the component store (DISM) first, then verifies system files (SFC). Both tasks run sequentially in the queue."),
            buttonText: L.T("İkisini Sıraya Ekle", "Queue Both"),
            tooltip: L.T("Önce DISM ardından SFC /scannow görevlerini tek seferde sıraya ekler", "Queues DISM followed by SFC /scannow in one step"),
            accentHighlight: true,
            onClick: EnqueueFullGuidedRepair);

        _comboBadgeLabel = comboCard.Badge;

        _statusLabel = new Label
        {
            Text = L.T(
                "Tüm onarım görevleri kuyrukta sırayla yürütülür; canlı çıktı sağ alttaki günlükte görünür.",
                "All repair tasks run serially through the central queue; live output appears in the bottom-right log."),
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = _theme.SmallMonoFont,
            ForeColor = _theme.PhosphorReadableMuted,
            BackColor = Color.Transparent,
            AutoEllipsis = true,
            UseMnemonic = false,
            Margin = Padding.Empty
        };

        var cards = new[] { dismCard, sfcCard }
            .Concat(BuildHealthCards(windowsHealthService))
            .Append(BuildRecommendedHealthCard(windowsHealthService))
            .Append(comboCard)
            .ToArray();
        var list = new TableLayoutPanel
        {
            ColumnCount = 1, RowCount = cards.Length + 1, Margin = Padding.Empty,
            BackColor = _theme.CrtScreenBack
        };
        list.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int index = 0; index < cards.Length; index++)
        {
            var card = cards[index].Root;
            if (index == cards.Length - 1)
            {
                card.Margin = new Padding(card.Margin.Left, card.Margin.Top, card.Margin.Right, 0);
            }
            list.RowStyles.Add(new RowStyle(SizeType.Absolute, card.Height + card.Margin.Vertical));
            list.Controls.Add(card, 0, index);
        }
        list.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        list.MinimumSize = new Size(0, (int)list.RowStyles.Cast<RowStyle>().Take(cards.Length).Sum(row => row.Height));

        var scroll = new CogitatorScrollPanel(_theme) { Dock = DockStyle.Fill, Margin = Padding.Empty };
        scroll.SetContent(list);
        _statusLabel.Dock = DockStyle.Bottom;
        _statusLabel.Height = statusHeight;
        Controls.Add(scroll);
        Controls.Add(_statusLabel);
    }

    private sealed record RepairCard(Control Root, Label Badge, CogitatorButton Action);

    private RepairCard BuildRepairCard(
        string title,
        string commandTag,
        string description,
        string buttonText,
        string tooltip,
        bool accentHighlight,
        Action? onClick = null)
    {
        int btnHeight = Math.Max(30, _theme.BodyFont.Height + 14);
        int headerH = Math.Max(20, _theme.BodyBoldFont.Height + 4);
        int cmdH = Math.Max(16, _theme.SmallMonoFont.Height + 3);
        int badgeH = Math.Max(18, _theme.SmallMonoFont.Height + 4);

        var card = new CogitatorCrtPanel(
            _theme,
            enableVignette: false,
            borderColor: accentHighlight ? _theme.BrassBright : _theme.BrassDark)
        {
            Dock = DockStyle.Fill,
            Height = headerH + cmdH + _theme.SmallMonoFont.Height * 4 + 22,
            BackColor = _theme.CrtPanelBack,
            Padding = new Padding(10, 7, 10, 7),
            Margin = new Padding(0, 0, 3, 6)
        };

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        // Sol metin bloğu (Başlık + Komut + Açıklama)
        var textCol = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 10, 0)
        };
        textCol.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        textCol.RowStyles.Add(new RowStyle(SizeType.Absolute, headerH));
        textCol.RowStyles.Add(new RowStyle(SizeType.Absolute, cmdH));
        textCol.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        textCol.Controls.Add(new Label
        {
            Text = title,
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = _theme.BodyBoldFont,
            ForeColor = accentHighlight ? _theme.PhosphorPrimary : _theme.BrassBright,
            BackColor = Color.Transparent,
            AutoEllipsis = true,
            UseMnemonic = false,
            Margin = Padding.Empty
        }, 0, 0);

        textCol.Controls.Add(new Label
        {
            Text = commandTag,
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = _theme.SmallMonoFont,
            ForeColor = _theme.PhosphorSecondary,
            BackColor = Color.Transparent,
            AutoEllipsis = true,
            UseMnemonic = false,
            Margin = new Padding(0, 0, 0, 2)
        }, 0, 1);

        var descriptionLabel = new Label
        {
            Text = description,
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.TopLeft,
            Font = _theme.SmallMonoFont,
            ForeColor = _theme.PhosphorReadableMuted,
            BackColor = Color.Transparent,
            AutoEllipsis = true,
            UseMnemonic = false,
            Margin = Padding.Empty
        };
        textCol.Controls.Add(descriptionLabel, 0, 2);
        _toolTip.SetToolTip(descriptionLabel, description);

        // Sağ eylem sütunu (Durum rozeti + Buton)
        var rightCol = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        rightCol.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        rightCol.RowStyles.Add(new RowStyle(SizeType.Absolute, badgeH));
        rightCol.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        rightCol.RowStyles.Add(new RowStyle(SizeType.Absolute, btnHeight));

        var badge = new Label
        {
            Text = L.T("Hazır", "Ready"),
            AutoSize = true,
            MinimumSize = new Size(0, badgeH),
            MaximumSize = new Size(180, 0),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleRight,
            AutoEllipsis = true,
            Font = _theme.SmallMonoFont,
            ForeColor = _theme.PhosphorReadableMuted,
            BackColor = Color.Transparent,
            UseMnemonic = false,
            Margin = Padding.Empty
        };

        var actionBtn = new CogitatorButton(_theme, buttonText)
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            Height = btnHeight,
            MinimumSize = new Size(0, btnHeight),
            IsActiveHighlight = accentHighlight,
            IsPrimaryAction = accentHighlight,
            BorderColorOverride = accentHighlight ? null : _theme.BrassBright,
            Margin = Padding.Empty
        };
        if (onClick is not null)
        {
            actionBtn.Click += (_, _) => onClick();
        }
        _toolTip.SetToolTip(actionBtn, tooltip);

        rightCol.Controls.Add(badge, 0, 0);
        rightCol.Controls.Add(actionBtn, 0, 2);

        grid.Controls.Add(textCol, 0, 0);
        grid.Controls.Add(rightCol, 1, 0);
        card.Controls.Add(grid);

        return new RepairCard(card, badge, actionBtn);
    }

    private void EnqueueDismRepair()
    {
        var confirm = MessageBox.Show(
            this,
            L.T(
                "Bu işlem ne yapar?\n" +
                "Windows'un resmi DISM aracı (/Online /Cleanup-Image /RestoreHealth) ile sistem bileşen deposundaki (WinSxS) hasarları tarar ve gerekirse Windows Update üzerinden onarır.\n\n" +
                "Bilmeniz Gerekenler:\n" +
                "• Kişisel dosyalarınıza ve kurulu uygulamalarınıza kesinlikle dokunmaz.\n" +
                "• İşlem kuyruğunda sırayla çalışır ve çıktıyı canlı günlüğe yazar.\n" +
                "• Sistem hızına bağlı olarak birkaç dakika sürebilir.\n\n" +
                "DISM sistem imajı onarımını sıraya eklemek istiyor musunuz?",
                "What does this do?\n" +
                "Uses Windows' official DISM tool (/Online /Cleanup-Image /RestoreHealth) to scan the Windows Component Store (WinSxS) for corruption and repair it via Windows Update if needed.\n\n" +
                "Good to know:\n" +
                "• Never touches your personal files or installed applications.\n" +
                "• Runs serially in the central queue with live log output.\n" +
                "• May take several minutes depending on system speed.\n\n" +
                "Queue DISM system image repair now?"),
            L.T("DISM Sistem İmajı Onarımı — İşlem Bilgisi", "DISM Image Repair — Action Details"),
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Information,
            MessageBoxDefaultButton.Button1);

        if (confirm != DialogResult.Yes)
        {
            return;
        }

        var result = EnqueueDismJob();
        HandleEnqueueFeedback(L.T("DISM sistem imajı onarımı", "DISM system image repair"), result);
    }

    private void EnqueueSfcRepair()
    {
        var confirm = MessageBox.Show(
            this,
            L.T(
                "Bu işlem ne yapar?\n" +
                "Windows'un resmi Sistem Dosyası Denetleyicisi (sfc /scannow) tüm korunan Windows sistem dosyalarının bütünlüğünü tarar ve bozuk dosyaları resmi önbellekten onarır.\n\n" +
                "Bilmeniz Gerekenler:\n" +
                "• Kişisel dosyalarınıza ve ayarlarınıza kesinlikle dokunmaz.\n" +
                "• İşlem kuyruğunda çalışır; canlı ilerleme günlükte görünür.\n" +
                "• Tarama genellikle 2–10 dakika sürer.\n\n" +
                "SFC /scannow taramasını sıraya eklemek istiyor musunuz?",
                "What does this do?\n" +
                "Runs Windows' official System File Checker (sfc /scannow) to verify all protected Windows system files and repair corrupted ones from the official cache.\n\n" +
                "Good to know:\n" +
                "• Never touches your personal files or settings.\n" +
                "• Runs in the central queue with live percentage progress in the log.\n" +
                "• Typically takes 2–10 minutes.\n\n" +
                "Queue SFC /scannow scan now?"),
            L.T("SFC /scannow — İşlem Bilgisi", "SFC /scannow — Action Details"),
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Information,
            MessageBoxDefaultButton.Button1);

        if (confirm != DialogResult.Yes)
        {
            return;
        }

        var result = EnqueueSfcJob();
        HandleEnqueueFeedback(L.T("SFC /scannow taraması", "SFC /scannow scan"), result);
    }

    private void EnqueueFullGuidedRepair()
    {
        var confirm = MessageBox.Show(
            this,
            L.T(
                "Bu işlem ne yapar?\n" +
                "Microsoft'un önerdiği sırayla iki resmi Windows onarım aracını art arda kuyruğa ekler:\n" +
                "1. DISM /Online /Cleanup-Image /RestoreHealth (bileşen deposunu onarır)\n" +
                "2. SFC /scannow (korunan sistem dosyalarını doğrular ve onarır)\n\n" +
                "Bilmeniz Gerekenler:\n" +
                "• Kişisel dosyalarınıza, ayarlarınıza ve uygulamalarınıza dokunmaz.\n" +
                "• İki görev merkezi kuyrukta sırayla yürütülür; toplam 5–15 dakika sürebilir.\n\n" +
                "Sıralı tam sistem onarımını başlatmak istiyor musunuz?",
                "What does this do?\n" +
                "Queues Microsoft's two official Windows repair tools in recommended sequence:\n" +
                "1. DISM /Online /Cleanup-Image /RestoreHealth (repairs component store)\n" +
                "2. SFC /scannow (verifies and repairs protected system files)\n\n" +
                "Good to know:\n" +
                "• Never touches personal files, settings, or installed apps.\n" +
                "• Both jobs execute sequentially in the central queue; total time is usually 5–15 minutes.\n\n" +
                "Queue the full guided system repair now?"),
            L.T("Sıralı Tam Onarım (DISM → SFC) — İşlem Bilgisi", "Full Guided Repair (DISM → SFC) — Action Details"),
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Information,
            MessageBoxDefaultButton.Button1);

        if (confirm != DialogResult.Yes)
        {
            return;
        }

        var dismRes = EnqueueDismJob();
        var sfcRes = EnqueueSfcJob();

        int added = (dismRes.WasEnqueued ? 1 : 0) + (sfcRes.WasEnqueued ? 1 : 0);
        if (added > 0)
        {
            _comboBadgeLabel.ForeColor = _theme.AmberAlert;
            _comboBadgeLabel.Text = L.T("Sırada", "Queued");
            _statusLabel.ForeColor = _theme.AmberAlert;
            _statusLabel.Text = L.T(
                "Sıralı tam onarım (DISM → SFC) merkezi işlem kuyruğuna eklendi.",
                "Full guided repair (DISM → SFC) added to the central queue.");
            StatusMessageChanged?.Invoke(L.T("DISM ve SFC sıraya eklendi.", "Queued DISM and SFC repairs."));
        }
        else
        {
            _statusLabel.ForeColor = _theme.AmberAlert;
            _statusLabel.Text = L.T("DISM ve SFC zaten kuyrukta bekliyor veya çalışıyor.", "DISM and SFC are already queued or running.");
            StatusMessageChanged?.Invoke(_statusLabel.Text);
        }
    }

    private QueueEnqueueResult EnqueueDismJob()
    {
        return _taskQueue.Enqueue(new QueueJobRequest
        {
            DedupeKey = "repair:dism",
            DisplayName = L.T("DISM Sistem İmajı Onarımı", "DISM System Image Repair"),
            JobType = QueueJobType.SystemRepair,
            ExecuteAsync = (onLog, onProgress, ct) => _maintenanceService.RunDismRestoreHealthAsync(onLog, onProgress, ct),
            OnStatusChanged = (status, detail, _) => UpdateRepairStatusSafe("DISM", _dismBadgeLabel, status, detail)
        });
    }

    private QueueEnqueueResult EnqueueSfcJob()
    {
        return _taskQueue.Enqueue(new QueueJobRequest
        {
            DedupeKey = "repair:sfc",
            DisplayName = L.T("SFC /scannow Sistem Dosyası Taraması", "SFC /scannow System File Scan"),
            JobType = QueueJobType.SystemRepair,
            ExecuteAsync = (onLog, onProgress, ct) => _maintenanceService.RunSfcScanNowAsync(onLog, onProgress, ct),
            OnStatusChanged = (status, detail, _) => UpdateRepairStatusSafe("SFC", _sfcBadgeLabel, status, detail)
        });
    }

    private void HandleEnqueueFeedback(string jobTitle, QueueEnqueueResult result)
    {
        if (result.WasEnqueued)
        {
            _statusLabel.ForeColor = _theme.AmberAlert;
            _statusLabel.Text = L.T($"{jobTitle} merkezi işlem kuyruğuna eklendi.", $"{jobTitle} added to central queue.");
            StatusMessageChanged?.Invoke(L.T($"{jobTitle} sıraya eklendi.", $"{jobTitle} queued."));
        }
        else if (result.Status == QueueEnqueueStatus.DuplicateRejected)
        {
            _statusLabel.ForeColor = _theme.AmberAlert;
            _statusLabel.Text = L.T($"{jobTitle} zaten kuyrukta bekliyor veya çalışıyor.", $"{jobTitle} is already queued or running.");
            StatusMessageChanged?.Invoke(L.T($"{jobTitle} zaten kuyrukta.", $"{jobTitle} already queued."));
        }
    }

    private void UpdateRepairStatusSafe(string toolTag, Label cardBadge, QueueJobStatus status, string detail)
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(() => UpdateRepairStatusSafe(toolTag, cardBadge, status, detail));
            }
            catch
            {
                // Form kapanıyorsa sessizce geçilir.
            }
            return;
        }

        switch (status)
        {
            case QueueJobStatus.Queued:
                cardBadge.ForeColor = _theme.AmberAlert;
                cardBadge.Text = L.T("Sırada", "Queued");
                _statusLabel.ForeColor = _theme.AmberAlert;
                _statusLabel.Text = L.T($"{toolTag} sırada bekliyor...", $"{toolTag} waiting in queue...");
                break;
            case QueueJobStatus.Running:
                cardBadge.ForeColor = _theme.PhosphorPrimary;
                cardBadge.Text = L.T("Çalışıyor...", "Running...");
                _statusLabel.ForeColor = _theme.PhosphorPrimary;
                _statusLabel.Text = L.T($"{toolTag} çalışıyor (canlı çıktı sağ alttaki günlükte)...", $"{toolTag} running (live output in bottom-right log)...");
                break;
            case QueueJobStatus.Completed:
                cardBadge.ForeColor = _theme.PhosphorSecondary;
                cardBadge.Text = L.T("Tamamlandı", "Done");
                if (string.Equals(toolTag, "SFC", StringComparison.Ordinal))
                {
                    _comboBadgeLabel.ForeColor = _theme.PhosphorSecondary;
                    _comboBadgeLabel.Text = L.T("Tamamlandı", "Done");
                }
                _statusLabel.ForeColor = _theme.PhosphorPrimary;
                _statusLabel.Text = string.IsNullOrWhiteSpace(detail) ? L.T($"{toolTag} tamamlandı.", $"{toolTag} completed.") : detail;
                StatusMessageChanged?.Invoke(_statusLabel.Text);
                break;
            case QueueJobStatus.Failed:
                cardBadge.ForeColor = _theme.CrimsonBright;
                cardBadge.Text = L.T("Hata", "Error");
                _statusLabel.ForeColor = _theme.CrimsonBright;
                _statusLabel.Text = string.IsNullOrWhiteSpace(detail) ? L.T($"{toolTag} hata ile sonlandı.", $"{toolTag} finished with error.") : detail;
                StatusMessageChanged?.Invoke(_statusLabel.Text);
                break;
            case QueueJobStatus.Cancelled:
                cardBadge.ForeColor = _theme.PhosphorReadableMuted;
                cardBadge.Text = L.T("İptal", "Cancelled");
                _statusLabel.ForeColor = _theme.PhosphorReadableMuted;
                _statusLabel.Text = L.T($"{toolTag} iptal edildi.", $"{toolTag} cancelled.");
                break;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            _healthVolumeMenu?.Dispose();
            _toolTip.Dispose();
        }
        base.Dispose(disposing);
    }
}
