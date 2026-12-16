using System.Diagnostics;
using SistemKontrolMerkezi.Models;
using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

/// <summary>
/// Sağ Ana Alan — Güncelleme > MS Store:
/// Resmi winget upgrade --source msstore taramasını manuel butonla başlatır ve seçili veya
/// tüm Store uygulamalarını merkezi TaskQueueService'e ekleyerek günceller.
/// </summary>
public sealed class MsStoreUpgradesPanel : UserControl
{
    private readonly CogitatorTheme _theme;
    private readonly IMsStoreService _storeService;
    private readonly ITaskQueueService _taskQueue;

    private readonly CogitatorButton _scanButton;
    private readonly CogitatorButton _openStoreButton;
    private readonly Label _infoLabel;
    private readonly CogitatorStoreUpgradeList _upgradeList;

    private readonly CogitatorButton _selectAllButton;
    private readonly CogitatorButton _clearButton;
    private readonly CogitatorButton _enqueueSelectedButton;
    private readonly CogitatorButton _upgradeAllButton;

    private List<MsStoreAppItem> _upgrades = [];
    private readonly HashSet<string> _selectedIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (string Text, Color Color, string Detail)> _liveStatuses = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _completedIds = new(StringComparer.OrdinalIgnoreCase);

    private bool _isScanning;

    public event Action<string>? StatusMessageChanged;
    public event Action<int>? AvailableCountChanged;

    public MsStoreUpgradesPanel(CogitatorTheme theme, IMsStoreService storeService, ITaskQueueService taskQueue)
    {
        _theme = theme;
        _storeService = storeService;
        _taskQueue = taskQueue;

        DoubleBuffered = true;
        BackColor = _theme.CrtScreenBack;
        ForeColor = _theme.PhosphorPrimary;
        Font = _theme.BodyFont;

        int barHeight = Math.Max(26, _theme.BodyFont.Height + 11);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, barHeight + 5)); // Tara + Durum özeti
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));           // Store güncelleme listesi
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, barHeight + 2)); // Alt eylem çubuğu

        // Satır 0: Güncellemeleri Tara + Özet + Microsoft Store
        var topBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 5)
        };
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        topBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        _scanButton = new CogitatorButton(_theme, L.T("Güncellemeleri Tara", "Check Updates"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            BorderColorOverride = _theme.BrassBright,
            Margin = new Padding(0, 0, 8, 0)
        };
        _scanButton.Click += async (_, _) => await ScanUpgradesAsync();

        _infoLabel = new Label
        {
            Text = L.T(
                "Kurulu Microsoft Store uygulamalarındaki güncellemeleri görmek için 'Güncellemeleri Tara'ya tıklayın.",
                "Click 'Check Updates' to scan installed Microsoft Store apps for updates."),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = _theme.SmallMonoFont,
            ForeColor = _theme.PhosphorReadableMuted,
            BackColor = Color.Transparent,
            AutoEllipsis = true,
            Margin = new Padding(0, 0, 6, 0)
        };

        _openStoreButton = new CogitatorButton(_theme, "Microsoft Store")
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            Margin = Padding.Empty
        };
        _openStoreButton.Click += (_, _) =>
        {
            try
            {
                using var _ = Process.Start(new ProcessStartInfo("ms-windows-store://downloadsandupdates") { UseShellExecute = true });
                StatusMessageChanged?.Invoke(L.T("Microsoft Store İndirmeler & Güncellemeler sayfası açıldı.", "Opened Microsoft Store Downloads & Updates."));
            }
            catch
            {
                StatusMessageChanged?.Invoke(L.T("Microsoft Store açılamadı.", "Could not open Microsoft Store."));
            }
        };

        topBar.Controls.Add(_scanButton, 0, 0);
        topBar.Controls.Add(_infoLabel, 1, 0);
        topBar.Controls.Add(_openStoreButton, 2, 0);

        // Satır 1: Özel çizimli Store güncelleme listesi
        _upgradeList = new CogitatorStoreUpgradeList(_theme)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 5)
        };
        _upgradeList.RowCheckToggled += OnRowCheckToggled;

        // Satır 2: Eylem çubuğu
        var actionRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            ColumnCount = 4,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actionRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        _selectAllButton = new CogitatorButton(_theme, L.T("Tümü", "All"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            Margin = new Padding(0, 0, 4, 0)
        };
        _selectAllButton.Click += (_, _) => SetAllChecked(true);

        _clearButton = new CogitatorButton(_theme, L.T("Temizle", "Clear"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            Margin = new Padding(0, 0, 6, 0)
        };
        _clearButton.Click += (_, _) => SetAllChecked(false);

        _enqueueSelectedButton = new CogitatorButton(_theme, L.T("Seçilenleri Güncelle (0)", "Update Selected (0)"))
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            IsActiveHighlight = true,
            Enabled = false,
            Margin = new Padding(0, 0, 6, 0)
        };
        _enqueueSelectedButton.Click += (_, _) => EnqueueUpgrades(_upgrades.Where(a => _selectedIds.Contains(a.Id)).ToList());

        _upgradeAllButton = new CogitatorButton(_theme, L.T("Tüm Store Uygulamalarını Güncelle", "Update All Store Apps"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            BorderColorOverride = _theme.BrassBright,
            Enabled = false,
            Margin = Padding.Empty
        };
        _upgradeAllButton.Click += (_, _) => EnqueueUpgrades(_upgrades.Where(a => !_completedIds.Contains(a.Id)).ToList());

        actionRow.Controls.Add(_selectAllButton, 0, 0);
        actionRow.Controls.Add(_clearButton, 1, 0);
        actionRow.Controls.Add(_enqueueSelectedButton, 2, 0);
        actionRow.Controls.Add(_upgradeAllButton, 3, 0);

        root.Controls.Add(topBar, 0, 0);
        root.Controls.Add(_upgradeList, 0, 1);
        root.Controls.Add(actionRow, 0, 2);
        Controls.Add(root);
    }

    private async Task ScanUpgradesAsync()
    {
        if (_isScanning || IsDisposed)
        {
            return;
        }

        SetScanning(true);
        _scanButton.ButtonText = L.T("Taranıyor...", "Scanning...");
        _infoLabel.ForeColor = _theme.AmberAlert;
        _infoLabel.Text = L.T("Kurulu Microsoft Store uygulamaları güncellemeler için taranıyor...", "Scanning installed Microsoft Store apps for updates...");
        _taskQueue.PublishLog(L.T("[MS Store] Güncelleme taraması başlatıldı (winget upgrade --source msstore)...", "[MS Store] Update scan started (winget upgrade --source msstore)..."));

        try
        {
            var upgrades = await _storeService.ScanUpgradesAsync();
            if (IsDisposed)
            {
                return;
            }

            _upgrades = upgrades.ToList();
            _selectedIds.Clear();
            _completedIds.Clear();
            var idSet = _upgrades.Select(u => u.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var staleKey in _liveStatuses.Keys.Where(k =>
                         !idSet.Contains(k)
                         || (_liveStatuses[k].Text != L.T("Sırada", "Queued")
                             && _liveStatuses[k].Text != L.T("Güncelleniyor...", "Updating..."))).ToList())
            {
                _liveStatuses.Remove(staleKey);
            }
            RefreshListView();
            AvailableCountChanged?.Invoke(GetRemainingCount());

            _infoLabel.ForeColor = upgrades.Count > 0 ? _theme.PhosphorPrimary : _theme.PhosphorSecondary;
            _infoLabel.Text = upgrades.Count > 0
                ? L.T($"{upgrades.Count} güncellenebilir Microsoft Store uygulaması bulundu.", $"Found {upgrades.Count} updatable Microsoft Store app(s).")
                : L.T("Winget Store taramasında güncelleme bulunamadı (ayrıca 'Microsoft Store' düğmesinden kontrol edebilirsiniz).", "No Store updates reported via Winget (you can also check via the 'Microsoft Store' button).");
            _taskQueue.PublishLog(L.T($"[MS Store] Tarama tamamlandı: {upgrades.Count} güncelleme mevcut.", $"[MS Store] Scan complete: {upgrades.Count} update(s) available."));
            StatusMessageChanged?.Invoke(L.T($"MS Store güncelleme taraması: {upgrades.Count} güncelleme.", $"MS Store update scan: {upgrades.Count} update(s)."));
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _infoLabel.ForeColor = _theme.CrimsonBright;
                _infoLabel.Text = L.T($"Güncelleme taraması başarısız: {ex.Message}", $"Update scan failed: {ex.Message}");
                _taskQueue.PublishLog(L.T($"[Hata] MS Store taraması: {ex.Message}", $"[Error] MS Store scan: {ex.Message}"));
                StatusMessageChanged?.Invoke(L.T($"MS Store taraması başarısız: {ex.Message}", $"MS Store scan failed: {ex.Message}"));
            }
        }
        finally
        {
            if (!IsDisposed)
            {
                _scanButton.ButtonText = L.T("Güncellemeleri Tara", "Check Updates");
                SetScanning(false);
            }
        }
    }

    private void EnqueueUpgrades(IReadOnlyList<MsStoreAppItem> items)
    {
        if (items.Count == 0)
        {
            return;
        }

        int added = 0;
        int duplicates = 0;

        foreach (var app in items)
        {
            var captured = app;
            var result = _taskQueue.Enqueue(new QueueJobRequest
            {
                DedupeKey = $"msstore-upgrade:{captured.Id}",
                DisplayName = captured.Name,
                JobType = QueueJobType.MsStoreUpdate,
                ExecuteAsync = (onLog, onProgress, ct) => _storeService.UpgradeStoreAppAsync(captured, onLog, onProgress, ct),
                OnStatusChanged = (status, detail, _) => UpdateAppStatusSafe(captured.Id, status, detail)
            });

            if (result.WasEnqueued)
            {
                added++;
            }
            else if (result.Status == QueueEnqueueStatus.DuplicateRejected)
            {
                duplicates++;
            }
        }

        _selectedIds.Clear();
        RefreshListView();
        StatusMessageChanged?.Invoke(duplicates > 0
            ? L.T($"{added} MS Store güncellemesi sıraya eklendi ({duplicates} zaten sıradaydı).", $"Queued {added} MS Store update(s) ({duplicates} already queued).")
            : L.T($"{added} MS Store güncellemesi merkezi sıraya eklendi.", $"Queued {added} MS Store update(s)."));
    }

    private void UpdateAppStatusSafe(string appId, QueueJobStatus status, string detail)
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(() => UpdateAppStatusSafe(appId, status, detail));
            }
            catch
            {
                // Form kapanıyorsa yoksayılır.
            }
            return;
        }

        Color col = status switch
        {
            QueueJobStatus.Queued => _theme.AmberAlert,
            QueueJobStatus.Running => _theme.PhosphorPrimary,
            QueueJobStatus.Completed => _theme.PhosphorSecondary,
            QueueJobStatus.Failed => _theme.CrimsonBright,
            _ => _theme.PhosphorReadableMuted
        };

        string shortText = status switch
        {
            QueueJobStatus.Queued => L.T("Sırada", "Queued"),
            QueueJobStatus.Running => L.T("Güncelleniyor...", "Updating..."),
            QueueJobStatus.Completed => L.T("Güncellendi", "Updated"),
            QueueJobStatus.Failed => L.T("Hata", "Error"),
            QueueJobStatus.Cancelled => L.T("İptal", "Cancelled"),
            _ => detail
        };

        _liveStatuses[appId] = (shortText, col, detail);
        if (status == QueueJobStatus.Completed && _completedIds.Add(appId))
        {
            _selectedIds.Remove(appId);
            AvailableCountChanged?.Invoke(GetRemainingCount());
        }
        RefreshListView();
    }

    private int GetRemainingCount() => _upgrades.Count(a => !_completedIds.Contains(a.Id));

    private void OnRowCheckToggled(MsStoreAppItem app, bool isChecked)
    {
        if (isChecked)
        {
            _selectedIds.Add(app.Id);
        }
        else
        {
            _selectedIds.Remove(app.Id);
        }

        UpdateSelectionButtons();
    }

    private void SetAllChecked(bool isChecked)
    {
        _selectedIds.Clear();
        if (isChecked)
        {
            foreach (var item in _upgrades)
            {
                if (!_completedIds.Contains(item.Id))
                {
                    _selectedIds.Add(item.Id);
                }
            }
        }

        RefreshListView();
    }

    private void RefreshListView()
    {
        var rows = _upgrades.Select(item =>
        {
            var (statusText, statusCol, detail) = _liveStatuses.TryGetValue(item.Id, out var st)
                ? st
                : (L.T("Güncelleme Var", "Update Available"), _theme.AmberAlert, string.Empty);

            string versionInfo = !string.IsNullOrWhiteSpace(item.AvailableVersion)
                ? $"{item.CurrentVersion} -> {item.AvailableVersion}"
                : item.CurrentVersion;

            return new StoreUpgradeRow(item, _selectedIds.Contains(item.Id), versionInfo, statusText, statusCol, detail);
        }).ToList();

        _upgradeList.SetRows(rows);
        UpdateSelectionButtons();
    }

    private void UpdateSelectionButtons()
    {
        int count = _selectedIds.Count;
        _enqueueSelectedButton.ButtonText = L.T($"Seçilenleri Güncelle ({count})", $"Update Selected ({count})");
        _enqueueSelectedButton.Enabled = count > 0;
        _upgradeAllButton.Enabled = !_isScanning && GetRemainingCount() > 0;
    }

    private void SetScanning(bool scanning)
    {
        _isScanning = scanning;
        _scanButton.Enabled = !scanning;
        _upgradeAllButton.Enabled = !scanning && GetRemainingCount() > 0;
    }

    private sealed record StoreUpgradeRow(
        MsStoreAppItem App,
        bool IsChecked,
        string VersionInfo,
        string StatusText,
        Color StatusColor,
        string StatusDetail);

    private sealed class CogitatorStoreUpgradeList : CogitatorRowList<StoreUpgradeRow>
    {
        public event Action<MsStoreAppItem, bool>? RowCheckToggled;

        public CogitatorStoreUpgradeList(CogitatorTheme theme) : base(theme)
        {
        }

        protected override void OnRowClick(int index, StoreUpgradeRow row, int clicks)
        {
            bool nextChecked = !row.IsChecked;
            _rows[index] = row with { IsChecked = nextChecked };
            Invalidate();
            RowCheckToggled?.Invoke(row.App, nextChecked);
        }

        protected override string GetRowToolTip(StoreUpgradeRow row) =>
            string.IsNullOrWhiteSpace(row.StatusDetail)
                ? $"{row.App.Name} [{row.App.Id}]\n{row.VersionInfo} • {row.StatusText}"
                : $"{row.App.Name} [{row.App.Id}]\n{row.VersionInfo} • {row.StatusText}\n{row.StatusDetail}";

        protected override void DrawContent(Graphics g, Rectangle bounds, int contentW)
        {
            // Başlık şeridi
            using (var hdrBg = new SolidBrush(_theme.CrtPanelBack))
            {
                g.FillRectangle(hdrBg, 1, 1, bounds.Width - 2, _headerHeight);
            }

            int checkW = Math.Max(34, _theme.SmallMonoFont.Height * 2 + 8);
            var cols = Compute5Columns(
                contentW,
                checkW,
                Math.Max(118, (int)(contentW * 0.21)),
                Math.Clamp(contentW / 5, 86, 156),
                Math.Max(104, (int)(contentW * 0.17)));

            DrawCellText(g, L.T("Seç", "Sel"), new Rectangle(cols.X0, 1, cols.W0, _headerHeight), _theme.BrassBright, _theme.SmallMonoFont);
            DrawCellText(g, L.T("Uygulama", "Application"), new Rectangle(cols.X1, 1, cols.W1, _headerHeight), _theme.BrassBright, _theme.SmallMonoFont);
            DrawCellText(g, "Store ID", new Rectangle(cols.X2, 1, cols.W2, _headerHeight), _theme.BrassBright, _theme.SmallMonoFont);
            DrawCellText(g, L.T("Sürüm", "Version"), new Rectangle(cols.X3, 1, cols.W3, _headerHeight), _theme.BrassBright, _theme.SmallMonoFont);
            DrawCellText(g, L.T("Durum", "Status"), new Rectangle(cols.X4, 1, cols.W4, _headerHeight), _theme.BrassBright, _theme.SmallMonoFont);

            using (var sep = new Pen(_theme.BrassDark, 1f))
            {
                g.DrawLine(sep, 1, 1 + _headerHeight, bounds.Width - 2, 1 + _headerHeight);
            }

            if (_rows.Count == 0)
            {
                TextRenderer.DrawText(
                    g,
                    L.T("Henüz listelenen Microsoft Store güncellemesi yok. 'Güncellemeleri Tara' düğmesine tıklayın.", "No Microsoft Store updates listed yet. Click 'Check Updates' to scan."),
                    _theme.SmallMonoFont,
                    new Rectangle(10, 1 + _headerHeight, Math.Max(20, contentW - 20), ViewHeight),
                    _theme.PhosphorReadableMuted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            }
            else
            {
                ClipRows(g, contentW);

                for (int i = FirstVisibleRow; i <= LastVisibleRow; i++)
                {
                    int y = 2 + _headerHeight + (i * _rowHeight) - _scrollY;
                    if (y + _rowHeight < _headerHeight || y > bounds.Height)
                    {
                        continue;
                    }

                    var row = _rows[i];
                    var rowRect = new Rectangle(1, y, contentW, _rowHeight);

                    Color fill = row.IsChecked
                        ? _theme.ActiveRowFill
                        : (i == _hoveredIndex ? _theme.HoverRowFill : _theme.InputSurface);
                    using (var rbg = new SolidBrush(fill))
                    {
                        g.FillRectangle(rbg, rowRect);
                    }

                    using (var linePen = new Pen(_theme.PhosphorFaint, 1f))
                    {
                        g.DrawLine(linePen, 1, rowRect.Bottom - 1, contentW, rowRect.Bottom - 1);
                    }

                    DrawCellText(g, row.IsChecked ? "[✓]" : "[ ]", new Rectangle(cols.X0, y, cols.W0, _rowHeight), row.IsChecked ? _theme.PhosphorPrimary : _theme.PhosphorDim, _theme.SmallMonoFont);
                    DrawCellText(g, row.App.Name, new Rectangle(cols.X1, y, cols.W1, _rowHeight), row.IsChecked ? _theme.PhosphorPrimary : _theme.PhosphorSecondary, _theme.BodyBoldFont);
                    DrawCellText(g, row.App.Id, new Rectangle(cols.X2, y, cols.W2, _rowHeight), _theme.PhosphorReadableMuted, _theme.SmallMonoFont);
                    DrawCellText(g, row.VersionInfo, new Rectangle(cols.X3, y, cols.W3, _rowHeight), _theme.BrassBright, _theme.SmallMonoFont);
                    DrawCellText(g, row.StatusText, new Rectangle(cols.X4, y, cols.W4, _rowHeight), row.StatusColor, _theme.SmallMonoFont);
                }
            }
        }
    }
}
