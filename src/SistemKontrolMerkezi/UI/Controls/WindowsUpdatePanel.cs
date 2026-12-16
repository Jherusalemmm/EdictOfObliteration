using SistemKontrolMerkezi.Models;
using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

/// <summary>
/// Sağ Ana Alan — Windows Update Sekmesi:
/// Resmi yerleşik Windows Update Agent (WUA) COM API ile eksik yazılım güncellemelerini tarar,
/// seçilenleri merkezi TaskQueueService'e ekler, yeniden başlatma gerekirse kehribar uyarı gösterir
/// ve isteğe bağlı olarak Windows'un resmi Ayarlar ekranını (ms-settings:windowsupdate) açar.
/// </summary>
public sealed class WindowsUpdatePanel : UserControl
{
    private readonly CogitatorTheme _theme;
    private readonly IWindowsUpdateService _updateService;
    private readonly ITaskQueueService _taskQueue;

    private readonly CogitatorButton _scanButton;
    private readonly Label _summaryLabel;
    private readonly CogitatorButton _openSettingsButton;

    private readonly CogitatorUpdateList _updateList;

    private readonly CogitatorButton _selectAllButton;
    private readonly CogitatorButton _clearButton;
    private readonly CogitatorButton _enqueueSelectedButton;
    private readonly CogitatorButton _enqueueAllButton;

    private List<WindowsUpdateItem> _updates = [];
    private readonly HashSet<string> _selectedIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (string Text, Color Color, string Detail)> _liveStatuses = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _completedIds = new(StringComparer.OrdinalIgnoreCase);

    private bool _isScanning;

    public event Action<string>? StatusMessageChanged;
    public event Action<int>? AvailableCountChanged;

    public WindowsUpdatePanel(CogitatorTheme theme, IWindowsUpdateService updateService, ITaskQueueService taskQueue)
    {
        _theme = theme;
        _updateService = updateService;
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
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, barHeight + 5)); // Tara + Özet + Yeniden Başlatma Uyarısı + Ayarlar
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));           // Özel koyu kaydırma çubuklu güncelleme listesi
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, barHeight + 2)); // Alt eylem çubuğu

        // Satır 0: Üst araç çubuğu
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
        _scanButton.Click += async (_, _) => await ScanUpdatesAsync();

        _summaryLabel = new Label
        {
            Text = L.T("Eksik yazılım güncellemelerini görmek için 'Güncellemeleri Tara'ya tıklayın.", "Click 'Check Updates' to scan for missing Windows software updates."),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = _theme.SmallMonoFont,
            ForeColor = _theme.PhosphorReadableMuted,
            BackColor = Color.Transparent,
            AutoEllipsis = true,
            Margin = new Padding(0, 0, 6, 0)
        };

        _openSettingsButton = new CogitatorButton(_theme, L.T("Windows Ayarları", "Windows Settings"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            Margin = Padding.Empty
        };
        _openSettingsButton.Click += (_, _) =>
        {
            bool opened = _updateService.OpenWindowsUpdateSettings();
            StatusMessageChanged?.Invoke(opened
                ? L.T("Windows Update Ayarlar ekranı açıldı.", "Opened Windows Update Settings.")
                : L.T("Windows Update Ayarlar ekranı açılamadı.", "Could not open Windows Update Settings."));
        };

        topBar.Controls.Add(_scanButton, 0, 0);
        topBar.Controls.Add(_summaryLabel, 1, 0);
        topBar.Controls.Add(_openSettingsButton, 2, 0);

        // Satır 1: Özel koyu kaydırma çubuklu güncelleme tablosu
        _updateList = new CogitatorUpdateList(_theme)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 5)
        };
        _updateList.RowCheckToggled += OnRowCheckToggled;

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

        _enqueueSelectedButton = new CogitatorButton(_theme, L.T("Seçilenleri Sıraya Ekle (0)", "Queue Selected (0)"))
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            IsActiveHighlight = true,
            Enabled = false,
            Margin = new Padding(0, 0, 6, 0)
        };
        _enqueueSelectedButton.Click += (_, _) => EnqueueUpdates(_updates.Where(u => _selectedIds.Contains(u.UpdateId)).ToList());

        _enqueueAllButton = new CogitatorButton(_theme, L.T("Tümünü Sıraya Ekle", "Queue All"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            BorderColorOverride = _theme.BrassBright,
            Enabled = false,
            Margin = Padding.Empty
        };
        _enqueueAllButton.Click += (_, _) => EnqueueUpdates(_updates.Where(u => !_completedIds.Contains(u.UpdateId)).ToList());

        actionRow.Controls.Add(_selectAllButton, 0, 0);
        actionRow.Controls.Add(_clearButton, 1, 0);
        actionRow.Controls.Add(_enqueueSelectedButton, 2, 0);
        actionRow.Controls.Add(_enqueueAllButton, 3, 0);

        root.Controls.Add(topBar, 0, 0);
        root.Controls.Add(_updateList, 0, 1);
        root.Controls.Add(actionRow, 0, 2);
        Controls.Add(root);
    }

    private async Task ScanUpdatesAsync()
    {
        if (_isScanning || IsDisposed)
        {
            return;
        }

        _isScanning = true;
        _scanButton.Enabled = false;
        _scanButton.ButtonText = L.T("Taranıyor...", "Scanning...");
        UpdateButtons();
        _summaryLabel.ForeColor = _theme.AmberAlert;
        _summaryLabel.Text = L.T("Windows Update Agent (WUA) ile eksik güncellemeler taranıyor...", "Scanning for missing updates via Windows Update Agent (WUA)...");

        try
        {
            var found = await _updateService.ScanMissingUpdatesAsync(line => _taskQueue.PublishLog(line));
            if (IsDisposed)
            {
                return;
            }

            _updates = found.ToList();
            _selectedIds.Clear();
            _completedIds.Clear();
            var idSet = _updates.Select(u => u.UpdateId).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var staleKey in _liveStatuses.Keys.Where(k =>
                         !idSet.Contains(k)
                         || (_liveStatuses[k].Text != L.T("Sırada", "Queued")
                             && _liveStatuses[k].Text != L.T("İşleniyor...", "Running..."))).ToList())
            {
                _liveStatuses.Remove(staleKey);
            }
            RefreshListView();
            AvailableCountChanged?.Invoke(GetRemainingCount());

            _summaryLabel.ForeColor = found.Count > 0 ? _theme.PhosphorPrimary : _theme.PhosphorSecondary;
            _summaryLabel.Text = found.Count > 0
                ? L.T($"{found.Count} eksik yazılım güncellemesi bulundu.", $"Found {found.Count} missing software update(s).")
                : L.T("Windows güncel — eksik yazılım güncellemesi bulunamadı.", "Windows is up to date — no missing software updates.");
            StatusMessageChanged?.Invoke(L.T($"Windows Update taraması tamamlandı ({found.Count} güncelleme).", $"Windows Update scan complete ({found.Count} update(s))."));
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _summaryLabel.ForeColor = _theme.CrimsonBright;
                _summaryLabel.Text = L.T($"Tarama başarısız: {ex.Message}", $"Scan failed: {ex.Message}");
                _taskQueue.PublishLog(L.T($"[Hata] Windows Update taraması: {ex.Message}", $"[Error] Windows Update scan: {ex.Message}"));
                StatusMessageChanged?.Invoke(L.T($"Windows Update taraması başarısız: {ex.Message}", $"Windows Update scan failed: {ex.Message}"));
            }
        }
        finally
        {
            if (!IsDisposed)
            {
                _isScanning = false;
                _scanButton.ButtonText = L.T("Güncellemeleri Tara", "Check Updates");
                _scanButton.Enabled = true;
                UpdateButtons();
            }
        }
    }

    private void EnqueueUpdates(IReadOnlyList<WindowsUpdateItem> items)
    {
        if (items.Count == 0)
        {
            return;
        }

        int added = 0;
        int duplicates = 0;

        foreach (var update in items)
        {
            var captured = update;
            var result = _taskQueue.Enqueue(new QueueJobRequest
            {
                DedupeKey = $"winupdate:{captured.UpdateId}",
                DisplayName = captured.KbArticle != "-" ? $"{captured.KbArticle} — {captured.Title}" : captured.Title,
                JobType = QueueJobType.WindowsUpdate,
                ExecuteAsync = (onLog, onProgress, ct) => _updateService.DownloadAndInstallUpdateAsync(captured, onLog, onProgress, ct),
                OnStatusChanged = (status, detail, reboot) => UpdateRowStatusSafe(captured.UpdateId, status, detail, reboot)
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
            ? L.T($"{added} Windows güncellemesi sıraya eklendi ({duplicates} zaten sıradaydı).", $"Queued {added} Windows update(s) ({duplicates} already queued).")
            : L.T($"{added} Windows güncellemesi merkezi sıraya eklendi.", $"Queued {added} Windows update(s)."));
    }

    private void UpdateRowStatusSafe(string updateId, QueueJobStatus status, string detail, bool rebootRequired)
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(() => UpdateRowStatusSafe(updateId, status, detail, rebootRequired));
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
            QueueJobStatus.Completed => rebootRequired ? _theme.AmberAlert : _theme.PhosphorSecondary,
            QueueJobStatus.Failed => _theme.CrimsonBright,
            _ => _theme.PhosphorReadableMuted
        };

        string shortText = status switch
        {
            QueueJobStatus.Queued => L.T("Sırada", "Queued"),
            QueueJobStatus.Running => L.T("İşleniyor...", "Running..."),
            QueueJobStatus.Completed => rebootRequired ? L.T("Yeniden Başlat", "Restart") : L.T("Tamamlandı", "Completed"),
            QueueJobStatus.Failed => L.T("Hata", "Error"),
            QueueJobStatus.Cancelled => L.T("İptal", "Cancelled"),
            _ => detail
        };

        _liveStatuses[updateId] = (shortText, col, detail);
        if (status == QueueJobStatus.Completed && _completedIds.Add(updateId))
        {
            _selectedIds.Remove(updateId);
            AvailableCountChanged?.Invoke(GetRemainingCount());
        }
        RefreshListView();
    }

    private int GetRemainingCount() => _updates.Count(u => !_completedIds.Contains(u.UpdateId));

    private void OnRowCheckToggled(WindowsUpdateItem item, bool isChecked)
    {
        if (isChecked)
        {
            _selectedIds.Add(item.UpdateId);
        }
        else
        {
            _selectedIds.Remove(item.UpdateId);
        }
        UpdateButtons();
    }

    private void SetAllChecked(bool isChecked)
    {
        _selectedIds.Clear();
        if (isChecked)
        {
            foreach (var u in _updates)
            {
                if (!_completedIds.Contains(u.UpdateId))
                {
                    _selectedIds.Add(u.UpdateId);
                }
            }
        }
        RefreshListView();
    }

    private void RefreshListView()
    {
        var rows = _updates.Select(u =>
        {
            var (statusText, statusCol, detail) = _liveStatuses.TryGetValue(u.UpdateId, out var st)
                ? st
                : (u.IsDownloaded ? L.T("İndirildi", "Downloaded") : L.T("Hazır", "Ready"), _theme.PhosphorReadableMuted, string.Empty);

            return new UpdateListRow(u, _selectedIds.Contains(u.UpdateId), statusText, statusCol, detail);
        }).ToList();

        _updateList.SetRows(rows);
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        int selectedCount = _selectedIds.Count;
        _enqueueSelectedButton.ButtonText = L.T($"Seçilenleri Sıraya Ekle ({selectedCount})", $"Queue Selected ({selectedCount})");
        _enqueueSelectedButton.Enabled = !_isScanning && selectedCount > 0;
        _enqueueAllButton.Enabled = !_isScanning && GetRemainingCount() > 0;
    }

    private sealed record UpdateListRow(
        WindowsUpdateItem Update,
        bool IsChecked,
        string StatusText,
        Color StatusColor,
        string StatusDetail);

    private sealed class CogitatorUpdateList : CogitatorRowList<UpdateListRow>
    {
        public event Action<WindowsUpdateItem, bool>? RowCheckToggled;

        public CogitatorUpdateList(CogitatorTheme theme) : base(theme)
        {
        }

        protected override void OnRowClick(int index, UpdateListRow row, int clicks)
        {
            bool nextChecked = !row.IsChecked;
            _rows[index] = row with { IsChecked = nextChecked };
            Invalidate();
            RowCheckToggled?.Invoke(row.Update, nextChecked);
        }

        protected override string GetRowToolTip(UpdateListRow row) =>
            string.IsNullOrWhiteSpace(row.StatusDetail)
                ? L.T(
                    $"{row.Update.Title}\nKB: {row.Update.KbArticle} • Boyut: {row.Update.FormattedSize}\nDurum: {row.StatusText}",
                    $"{row.Update.Title}\nKB: {row.Update.KbArticle} • Size: {row.Update.FormattedSize}\nStatus: {row.StatusText}")
                : L.T(
                    $"{row.Update.Title}\nKB: {row.Update.KbArticle} • Boyut: {row.Update.FormattedSize}\nDurum: {row.StatusText}\nAyrıntı: {row.StatusDetail}",
                    $"{row.Update.Title}\nKB: {row.Update.KbArticle} • Size: {row.Update.FormattedSize}\nStatus: {row.StatusText}\nDetail: {row.StatusDetail}");

        protected override void DrawContent(Graphics g, Rectangle bounds, int contentW)
        {
            using (var hdrBg = new SolidBrush(_theme.CrtPanelBack))
            {
                g.FillRectangle(hdrBg, 1, 1, bounds.Width - 2, _headerHeight);
            }

            int checkW = Math.Max(34, _theme.SmallMonoFont.Height * 2 + 8);
            var cols = Compute5Columns(
                contentW,
                checkW,
                Math.Max(92, (int)(contentW * 0.16)),
                Math.Max(76, (int)(contentW * 0.13)),
                Math.Max(90, (int)(contentW * 0.16)));

            DrawCellText(g, L.T("Seç", "Sel"), new Rectangle(cols.X0, 1, cols.W0, _headerHeight), _theme.BrassBright, _theme.SmallMonoFont);
            DrawCellText(g, L.T("Güncelleme Başlığı", "Update Title"), new Rectangle(cols.X1, 1, cols.W1, _headerHeight), _theme.BrassBright, _theme.SmallMonoFont);
            DrawCellText(g, L.T("KB No", "KB ID"), new Rectangle(cols.X2, 1, cols.W2, _headerHeight), _theme.BrassBright, _theme.SmallMonoFont);
            DrawCellText(g, L.T("Boyut", "Size"), new Rectangle(cols.X3, 1, cols.W3, _headerHeight), _theme.BrassBright, _theme.SmallMonoFont);
            DrawCellText(g, L.T("Durum", "Status"), new Rectangle(cols.X4, 1, cols.W4, _headerHeight), _theme.BrassBright, _theme.SmallMonoFont);

            using (var sep = new Pen(_theme.BrassDark, 1f))
            {
                g.DrawLine(sep, 1, 1 + _headerHeight, bounds.Width - 2, 1 + _headerHeight);
            }

            if (_rows.Count == 0)
            {
                TextRenderer.DrawText(
                    g,
                    L.T("Listelenecek eksik Windows güncellemesi yok.", "No missing Windows updates to display."),
                    _theme.SmallMonoFont,
                    new Rectangle(8, 1 + _headerHeight, Math.Max(20, contentW - 16), ViewHeight),
                    _theme.PhosphorReadableMuted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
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
                    DrawCellText(g, row.Update.Title, new Rectangle(cols.X1, y, cols.W1, _rowHeight), row.IsChecked ? _theme.PhosphorPrimary : _theme.PhosphorSecondary, _theme.SmallMonoFont);
                    DrawCellText(g, row.Update.KbArticle, new Rectangle(cols.X2, y, cols.W2, _rowHeight), _theme.BrassBright, _theme.SmallMonoFont);
                    DrawCellText(g, row.Update.FormattedSize, new Rectangle(cols.X3, y, cols.W3, _rowHeight), _theme.PhosphorReadableMuted, _theme.SmallMonoFont);
                    DrawCellText(g, row.StatusText, new Rectangle(cols.X4, y, cols.W4, _rowHeight), row.StatusColor, _theme.SmallMonoFont);
                }
            }
        }
    }
}
