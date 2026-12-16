using SistemKontrolMerkezi.Models;
using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

/// <summary>
/// Sağ Büyük Ana Alan Merkezi:
/// Üstte 3 ana sekme (Kurulum | Güncelleme | Bakım &amp; Onarım),
/// altta ise her sekmede sabit görünen yan yana Sol %45 İşlem Kuyruğu + Sağ %55 Canlı Log Ekranı.
/// </summary>
public sealed class OperationsHubPanel : UserControl, IBusyModule
{
    private readonly CogitatorTheme _theme;
    private readonly ITaskQueueService _taskQueue;
    private readonly HoverToolTip _toolTip;

    private readonly CogitatorButton _installTabBtn;
    private readonly CogitatorButton _updatesTabBtn;
    private readonly CogitatorButton _maintenanceTabBtn;
    private readonly Label _activeProgressLabel;
    private readonly Label _globalRebootBadge;

    private readonly Control _installTabControl;
    private readonly Control _updatesTabControl;
    private readonly Control _maintenanceTabControl;

    private readonly Label _queueHeaderLabel;
    private readonly CogitatorButton _stopRemainingBtn;
    private readonly CogitatorButton _clearFinishedBtn;
    private readonly CogitatorQueueView _queueView;
    private readonly CogitatorLogView _logView;

    private long _lastProgressTickMs;

    public event Action<string>? StatusMessageChanged;

    public bool IsBusy => _taskQueue.HasPendingOrRunningWork;

    public string BusyWarningMessage => L.T(
        "Merkezi işlem kuyruğunda çalışan veya bekleyen görev var. "
        + "Aktif iş diske yazarken yarıda kesilmemelidir.",
        "There is a running or pending task in the central queue. "
        + "An active task should not be interrupted while writing to disk.");

    public OperationsHubPanel(
        CogitatorTheme theme,
        ITaskQueueService taskQueue,
        InstallHubPanel installHubPanel,
        UpdatesHubPanel updatesHubPanel,
        MaintenancePanel maintenancePanel)
    {
        _theme = theme;
        _toolTip = new HoverToolTip(theme);
        _taskQueue = taskQueue;
        _installTabControl = installHubPanel;
        _updatesTabControl = updatesHubPanel;
        _maintenanceTabControl = maintenancePanel;

        DoubleBuffered = true;
        BackColor = _theme.CrtScreenBack;
        ForeColor = _theme.PhosphorPrimary;
        Font = _theme.BodyFont;

        installHubPanel.StatusMessageChanged += msg => StatusMessageChanged?.Invoke(msg);
        updatesHubPanel.StatusMessageChanged += msg => StatusMessageChanged?.Invoke(msg);
        maintenancePanel.StatusMessageChanged += msg => StatusMessageChanged?.Invoke(msg);

        int tabHeight = Math.Max(28, _theme.BodyFont.Height + 12);
        int bottomBandHeight = Math.Max(142, (_theme.SmallMonoFont.Height * 7) + 42);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, tabHeight + 6));    // 3 Ana Sekme + Canlı İlerleme/Reboot
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));              // Aktif sekme içeriği
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, bottomBandHeight)); // Kuyruk ve log
        root.Layout += (_, _) =>
        {
            int line = Font.Height;
            int available = root.ClientSize.Height - (int)root.RowStyles[0].Height;
            int height = Math.Clamp(available - (line * 10 + 40), line * 3 + 32, line * 7 + 40);
            if (root.RowStyles[2].Height != height)
            {
                root.RowStyles[2].Height = height;
            }
        };

        // --- Satır 0: Sekme Çubuğu ---
        var tabBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = tabHeight,
            ColumnCount = 5,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 6)
        };
        tabBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));     // Kurulum
        tabBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));     // Güncelleme
        tabBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));     // Bakım & Onarım
        tabBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));// Canlı aktif görev özeti
        tabBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));     // Reboot uyarısı
        tabBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        _installTabBtn = CreateTabButton(L.T("Kurulum", "Install"), tabHeight, 0);
        _updatesTabBtn = CreateTabButton(L.T("Güncelleme", "Updates"), tabHeight, 1);
        _maintenanceTabBtn = CreateTabButton(L.T("Bakım & Onarım", "Maintenance"), tabHeight, 2);

        _activeProgressLabel = new Label
        {
            Text = L.T("Kuyruk boş — hazır.", "Queue idle — ready."),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleRight,
            Font = _theme.SmallMonoFont,
            ForeColor = _theme.PhosphorReadableMuted,
            BackColor = _theme.CrtScreenBack,
            AutoEllipsis = true,
            Margin = new Padding(8, 0, 6, 0)
        };

        _globalRebootBadge = new Label
        {
            Text = L.T("[ Yeniden Başlatma Gerekli ]", "[ Restart Required ]"),
            AutoSize = true,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            Font = _theme.SmallMonoFont,
            ForeColor = _theme.AmberAlert,
            BackColor = _theme.AmberBannerBack,
            Padding = new Padding(6, 0, 6, 0),
            Visible = _taskQueue.IsRebootRequired,
            Margin = new Padding(0, 2, 0, 2)
        };

        tabBar.Controls.Add(_installTabBtn, 0, 0);
        tabBar.Controls.Add(_updatesTabBtn, 1, 0);
        tabBar.Controls.Add(_maintenanceTabBtn, 2, 0);
        tabBar.Controls.Add(_activeProgressLabel, 3, 0);
        tabBar.Controls.Add(_globalRebootBadge, 4, 0);

        // --- Satır 1: Sekme İçerik Yuvası ---
        var tabHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = _theme.CrtScreenBack,
            Margin = new Padding(0, 0, 0, 6)
        };

        installHubPanel.Dock = DockStyle.Fill;
        updatesHubPanel.Dock = DockStyle.Fill;
        maintenancePanel.Dock = DockStyle.Fill;

        tabHost.Controls.Add(installHubPanel);
        tabHost.Controls.Add(updatesHubPanel);
        tabHost.Controls.Add(maintenancePanel);

        // --- Satır 2: Sabit Alt Bant (Sol %45 İşlem Kuyruğu + Sağ %55 Canlı Log Ekranı) ---
        var bottomSplit = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        bottomSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45f));
        bottomSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55f));
        bottomSplit.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        int subHeaderH = Math.Max(28, _theme.BodyBoldFont.Height + 13);

        // Sol %45: İşlem Kuyruğu
        var queuePane = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 6, 0)
        };
        queuePane.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        queuePane.RowStyles.Add(new RowStyle(SizeType.Absolute, subHeaderH));
        queuePane.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var queueHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = subHeaderH,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 2)
        };
        queueHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        queueHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        queueHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        queueHeader.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        _queueHeaderLabel = new Label
        {
            Text = L.T("İşlem Kuyruğu (0)", "Task Queue (0)"),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = _theme.BodyBoldFont,
            ForeColor = _theme.BrassBright,
            BackColor = Color.Transparent,
            AutoEllipsis = true,
            Margin = Padding.Empty
        };

        _stopRemainingBtn = new CogitatorButton(_theme, L.T("Durdur", "Stop"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = subHeaderH - 2,
            MinimumSize = new Size(0, subHeaderH - 2),
            BorderColorOverride = _theme.CrimsonAlert,
            HoverFillOverride = _theme.CrimsonAlert,
            HoverTextOverride = Color.White,
            ForeColor = _theme.CrimsonBright,
            Enabled = false,
            Margin = new Padding(4, 0, 4, 0)
        };
        _toolTip.SetToolTip(_stopRemainingBtn, L.T(
            "Kuyrukta bekleyen kalan tüm görevleri iptal et (aktif iş güvenle tamamlanır)",
            "Cancel all remaining queued tasks (active task finishes safely)"));
        _stopRemainingBtn.Click += (_, _) =>
        {
            int count = _taskQueue.CancelRemainingQueue();
            StatusMessageChanged?.Invoke(L.T(
                $"Kalan {count} bekleyen iş iptal edildi (aktif iş güvenle tamamlanacak).",
                $"Cancelled {count} pending job(s) (active job will finish safely)."));
        };

        _clearFinishedBtn = new CogitatorButton(_theme, L.T("Temizle", "Clear"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = subHeaderH - 2,
            MinimumSize = new Size(0, subHeaderH - 2),
            Enabled = false,
            Margin = Padding.Empty
        };
        _clearFinishedBtn.Click += (_, _) => _taskQueue.ClearFinishedJobs();

        queueHeader.Controls.Add(_queueHeaderLabel, 0, 0);
        queueHeader.Controls.Add(_stopRemainingBtn, 1, 0);
        queueHeader.Controls.Add(_clearFinishedBtn, 2, 0);

        _queueView = new CogitatorQueueView(_theme)
        {
            Dock = DockStyle.Fill,
            Margin = Padding.Empty
        };
        _queueView.RemoveQueuedJobRequested += jobId => _taskQueue.RemoveQueuedJob(jobId);

        queuePane.Controls.Add(queueHeader, 0, 0);
        queuePane.Controls.Add(_queueView, 0, 1);

        // Sağ %55: Canlı Log Ekranı
        var logPane = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        logPane.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        logPane.RowStyles.Add(new RowStyle(SizeType.Absolute, subHeaderH));
        logPane.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var logHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = subHeaderH,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 2)
        };
        logHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        logHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        logHeader.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        logHeader.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        logHeader.Controls.Add(new Label
        {
            Text = L.T("Canlı Günlük", "Live Output Log"),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = _theme.BodyBoldFont,
            ForeColor = _theme.BrassBright,
            BackColor = Color.Transparent,
            AutoEllipsis = true,
            Margin = Padding.Empty
        }, 0, 0);

        var copyLogBtn = new CogitatorButton(_theme, L.T("Kopyala", "Copy"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = subHeaderH - 2,
            MinimumSize = new Size(0, subHeaderH - 2),
            Margin = new Padding(4, 0, 4, 0)
        };
        copyLogBtn.Click += (_, _) => CopyLogToClipboard();

        var clearLogBtn = new CogitatorButton(_theme, L.T("Temizle", "Clear"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = subHeaderH - 2,
            MinimumSize = new Size(0, subHeaderH - 2),
            Margin = Padding.Empty
        };

        logHeader.Controls.Add(copyLogBtn, 1, 0);
        logHeader.Controls.Add(clearLogBtn, 2, 0);

        _logView = new CogitatorLogView(_theme)
        {
            Dock = DockStyle.Fill,
            Margin = Padding.Empty
        };
        clearLogBtn.Click += (_, _) => _logView.Clear();

        logPane.Controls.Add(logHeader, 0, 0);
        logPane.Controls.Add(_logView, 0, 1);

        bottomSplit.Controls.Add(queuePane, 0, 0);
        bottomSplit.Controls.Add(logPane, 1, 0);

        root.Controls.Add(tabBar, 0, 0);
        root.Controls.Add(tabHost, 0, 1);
        root.Controls.Add(bottomSplit, 0, 2);
        Controls.Add(root);

        SelectTab(0);

        _taskQueue.QueueChanged += OnQueueChanged;
        _taskQueue.LogLineReceived += _logView.AppendLine;
        _taskQueue.ActiveProgressChanged += OnActiveProgressChanged;
        _taskQueue.RebootRequiredChanged += OnRebootRequiredChanged;

        // Tema/dil değişiminde yeniden kurulan panel mevcut kuyruk geçmişini hemen senkronize eder
        OnQueueChanged();
    }

    private CogitatorButton CreateTabButton(string title, int height, int tabIndex)
    {
        var btn = new CogitatorButton(_theme, title)
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = height,
            MinimumSize = new Size(0, height),
            BorderColorOverride = _theme.BrassBright,
            Margin = new Padding(0, 0, 5, 0)
        };
        btn.Click += (_, _) => SelectTab(tabIndex);
        return btn;
    }

    private void SelectTab(int index)
    {
        _installTabControl.Visible = index == 0;
        _updatesTabControl.Visible = index == 1;
        _maintenanceTabControl.Visible = index == 2;

        _installTabBtn.IsActiveHighlight = index == 0;
        _updatesTabBtn.IsActiveHighlight = index == 1;
        _maintenanceTabBtn.IsActiveHighlight = index == 2;
    }

    private void OnQueueChanged()
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(OnQueueChanged);
            }
            catch
            {
                // Form kapanıyorsa yoksayılır.
            }
            return;
        }

        var snapshot = _taskQueue.GetSnapshot();
        _queueView.SetItems(snapshot);

        int queuedCount = snapshot.Count(j => j.Status == QueueJobStatus.Queued);
        int runningCount = snapshot.Count(j => j.Status == QueueJobStatus.Running);
        int finishedCount = snapshot.Count(j => j.Status is QueueJobStatus.Completed or QueueJobStatus.Failed or QueueJobStatus.Cancelled);

        _queueHeaderLabel.Text = runningCount > 0
            ? L.T($"İşlem Kuyruğu (1 aktif, {queuedCount} sırada)", $"Task Queue (1 active, {queuedCount} queued)")
            : L.T($"İşlem Kuyruğu ({queuedCount})", $"Task Queue ({queuedCount})");

        _stopRemainingBtn.Enabled = queuedCount > 0;
        _clearFinishedBtn.Enabled = finishedCount > 0;
    }

    private void OnActiveProgressChanged(string text)
    {
        if (IsDisposed)
        {
            return;
        }

        long now = Environment.TickCount64;
        if (text.Contains('—', StringComparison.Ordinal) && (now - Interlocked.Read(ref _lastProgressTickMs)) < 180)
        {
            return;
        }
        Interlocked.Exchange(ref _lastProgressTickMs, now);

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(() =>
                {
                    if (!IsDisposed)
                    {
                        _activeProgressLabel.Text = text;
                        _activeProgressLabel.ForeColor = _taskQueue.HasPendingOrRunningWork
                            ? _theme.PhosphorPrimary
                            : _theme.PhosphorReadableMuted;
                    }
                });
            }
            catch
            {
                // Form kapanıyorsa yoksayılır.
            }
            return;
        }

        _activeProgressLabel.Text = text;
        _activeProgressLabel.ForeColor = _taskQueue.HasPendingOrRunningWork
            ? _theme.PhosphorPrimary
            : _theme.PhosphorReadableMuted;
    }

    private void OnRebootRequiredChanged(bool required)
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(() => OnRebootRequiredChanged(required));
            }
            catch
            {
                // Form kapanıyorsa yoksayılır.
            }
            return;
        }

        _globalRebootBadge.Visible = required;
    }

    private void CopyLogToClipboard()
    {
        string text = _logView.GetAllText();
        if (string.IsNullOrWhiteSpace(text))
        {
            StatusMessageChanged?.Invoke(L.T("Günlük boş, kopyalanacak satır yok.", "Log is empty, nothing to copy."));
            return;
        }

        try
        {
            Clipboard.SetText(text);
            StatusMessageChanged?.Invoke(L.T("Günlük içeriği panoya kopyalandı.", "Log contents copied to clipboard."));
        }
        catch
        {
            StatusMessageChanged?.Invoke(L.T("Günlük içeriği panoya kopyalanamadı.", "Could not copy log to clipboard."));
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _toolTip.Dispose();
            _taskQueue.QueueChanged -= OnQueueChanged;
            _taskQueue.LogLineReceived -= _logView.AppendLine;
            _taskQueue.ActiveProgressChanged -= OnActiveProgressChanged;
            _taskQueue.RebootRequiredChanged -= OnRebootRequiredChanged;
        }
        base.Dispose(disposing);
    }
}
