using SistemKontrolMerkezi.Models;
using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

/// <summary>
/// Sağ Ana Alan — Güncelleme > Winget:
/// Resmi winget upgrade --source winget taramasını manuel butonla başlatır ve yalnızca kullanıcının
/// işaretlediği paketleri merkezi TaskQueueService'e ekleyerek seçerek günceller.
/// </summary>
public sealed class WingetUpgradesPanel : UserControl
{
    private readonly CogitatorTheme _theme;
    private readonly IWingetService _wingetService;
    private readonly ITaskQueueService _taskQueue;

    private readonly CogitatorButton _scanButton;
    private readonly TextBox _searchBox;
    private readonly Label _infoLabel;
    private readonly CogitatorWingetUpgradeList _upgradeList;

    private readonly CogitatorButton _selectAllButton;
    private readonly CogitatorButton _clearButton;
    private readonly CogitatorButton _enqueueUpgradesButton;

    private readonly HoverToolTip _toolTip;

    private List<WingetUpgradeItem> _scannedUpgrades = [];
    private readonly HashSet<string> _selectedUpgradeIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (string Text, Color Color, string Detail)> _upgradeStatuses = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _completedUpgradeIds = new(StringComparer.OrdinalIgnoreCase);

    private bool _isScanning;

    public event Action<string>? StatusMessageChanged;
    public event Action<int>? AvailableCountChanged;

    public WingetUpgradesPanel(CogitatorTheme theme, IWingetService wingetService, ITaskQueueService taskQueue)
    {
        _theme = theme;
        _toolTip = new HoverToolTip(theme);
        _wingetService = wingetService;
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
            RowCount = 4,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, barHeight + 5)); // Tara + Arama
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));                // Bilgi şeridi
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));           // Güncelleme tablosu
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, barHeight + 2)); // Alt eylem çubuğu

        // Satır 0: Güncellemeleri Tara + Filtre
        var topBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 4)
        };
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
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
        _toolTip.SetToolTip(_scanButton, L.T("winget upgrade --source winget ile güncellenebilir paketleri listeler", "Lists updatable packages via winget upgrade --source winget"));
        topBar.Controls.Add(_scanButton, 0, 0);

        topBar.Controls.Add(new Label
        {
            Text = L.T("Ara:", "Find:"),
            AutoSize = true,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = _theme.BodyBoldFont,
            ForeColor = _theme.BrassBright,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 5, 0)
        }, 1, 0);

        int searchTopPad = Math.Max(3, (barHeight - _theme.BodyFont.Height) / 2);
        var searchFrame = new CogitatorCrtPanel(_theme, enableVignette: false, borderColor: _theme.PhosphorSecondary)
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            MinimumSize = new Size(84, barHeight),
            BackColor = _theme.InputSurface,
            Padding = new Padding(7, searchTopPad, 7, 2),
            Margin = Padding.Empty
        };

        _searchBox = new TextBox
        {
            Dock = DockStyle.Fill,
            BackColor = _theme.InputSurface,
            ForeColor = _theme.PhosphorPrimary,
            Font = _theme.BodyFont,
            BorderStyle = BorderStyle.None
        };
        searchFrame.SizeChanged += (_, _) =>
        {
            int top = Math.Max(2, (searchFrame.ClientSize.Height - _searchBox.Font.Height) / 2);
            if (searchFrame.Padding.Top != top)
            {
                searchFrame.Padding = new Padding(7, top, 7, 2);
            }
        };
        _searchBox.TextChanged += (_, _) => RefreshUpgradeListView();
        searchFrame.Controls.Add(_searchBox);
        topBar.Controls.Add(searchFrame, 2, 0);

        // Satır 1: Bilgi şeridi
        _infoLabel = new Label
        {
            Text = L.T(
                "'Güncellemeleri Tara' ile kurulu Winget uygulamalarını denetleyin. Yalnızca işaretlediğiniz uygulamalar güncellenir.",
                "Click 'Check Updates' to scan installed Winget apps. Only checked apps will be updated."),
            AutoSize = false,
            Height = _theme.SmallMonoFont.Height + 6,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = _theme.SmallMonoFont,
            ForeColor = _theme.PhosphorReadableMuted,
            BackColor = Color.Transparent,
            AutoEllipsis = true,
            Margin = new Padding(0, 0, 0, 4)
        };

        // Satır 2: Özel çizimli güncelleme listesi
        _upgradeList = new CogitatorWingetUpgradeList(_theme)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 5)
        };
        _upgradeList.RowCheckToggled += OnUpgradeRowCheckToggled;

        // Satır 3: Alt eylem çubuğu
        var actionRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        actionRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        _selectAllButton = new CogitatorButton(_theme, L.T("Tümü", "All"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            Margin = new Padding(0, 0, 4, 0)
        };
        _selectAllButton.Click += (_, _) => SetVisibleUpgradesChecked(true);

        _clearButton = new CogitatorButton(_theme, L.T("Temizle", "Clear"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            Margin = new Padding(0, 0, 6, 0)
        };
        _clearButton.Click += (_, _) => SetVisibleUpgradesChecked(false);

        _enqueueUpgradesButton = new CogitatorButton(_theme, L.T("Seçilenleri Güncelle (0)", "Update Selected (0)"))
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            IsActiveHighlight = true,
            Enabled = false,
            Margin = Padding.Empty
        };
        _enqueueUpgradesButton.Click += (_, _) => EnqueueSelectedUpgrades();

        actionRow.Controls.Add(_selectAllButton, 0, 0);
        actionRow.Controls.Add(_clearButton, 1, 0);
        actionRow.Controls.Add(_enqueueUpgradesButton, 2, 0);

        root.Controls.Add(topBar, 0, 0);
        root.Controls.Add(_infoLabel, 0, 1);
        root.Controls.Add(_upgradeList, 0, 2);
        root.Controls.Add(actionRow, 0, 3);
        Controls.Add(root);
    }

    private async Task ScanUpgradesAsync()
    {
        if (_isScanning || IsDisposed)
        {
            return;
        }

        _isScanning = true;
        _scanButton.Enabled = false;
        _scanButton.ButtonText = L.T("Taranıyor...", "Scanning...");
        _infoLabel.ForeColor = _theme.AmberAlert;
        _infoLabel.Text = L.T("Kurulu Winget paketleri güncellemeler için taranıyor...", "Scanning installed Winget packages for updates...");
        _taskQueue.PublishLog(L.T("[Winget] Güncelleme taraması başlatıldı (winget upgrade --source winget)...", "[Winget] Update scan started (winget upgrade --source winget)..."));

        try
        {
            var upgrades = await _wingetService.ScanUpgradesAsync();
            if (IsDisposed)
            {
                return;
            }

            _scannedUpgrades = upgrades.ToList();
            _selectedUpgradeIds.Clear();
            _completedUpgradeIds.Clear();
            // Yalnızca aktif/bekleyen olmayan satırların eski durumlarını temizle
            var scannedIdSet = _scannedUpgrades.Select(u => u.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var staleKey in _upgradeStatuses.Keys.Where(k =>
                         !scannedIdSet.Contains(k)
                         || (_upgradeStatuses[k].Text != L.T("Sırada", "Queued")
                             && _upgradeStatuses[k].Text != L.T("Güncelleniyor...", "Updating..."))).ToList())
            {
                _upgradeStatuses.Remove(staleKey);
            }
            RefreshUpgradeListView();
            AvailableCountChanged?.Invoke(GetRemainingUpgradeCount());

            _infoLabel.ForeColor = upgrades.Count > 0 ? _theme.PhosphorPrimary : _theme.PhosphorSecondary;
            _infoLabel.Text = upgrades.Count > 0
                ? L.T($"{upgrades.Count} güncellenebilir Winget uygulaması bulundu. Yalnızca işaretledikleriniz güncellenir.", $"Found {upgrades.Count} updatable Winget app(s). Only checked apps will be updated.")
                : L.T("Tüm Winget uygulamaları güncel.", "All Winget apps are up to date.");

            _taskQueue.PublishLog(L.T($"[Winget] Güncelleme taraması tamamlandı: {upgrades.Count} paket güncellenebilir.", $"[Winget] Update scan complete: {upgrades.Count} package(s) updatable."));
            StatusMessageChanged?.Invoke(L.T($"Winget güncelleme taraması: {upgrades.Count} güncelleme mevcut.", $"Winget update scan: {upgrades.Count} update(s) available."));
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _infoLabel.ForeColor = _theme.CrimsonBright;
                _infoLabel.Text = L.T($"Güncelleme taraması başarısız: {ex.Message}", $"Update scan failed: {ex.Message}");
                _taskQueue.PublishLog(L.T($"[Hata] Winget güncelleme taraması: {ex.Message}", $"[Error] Winget update scan: {ex.Message}"));
                StatusMessageChanged?.Invoke(L.T($"Winget güncelleme taraması başarısız: {ex.Message}", $"Winget update scan failed: {ex.Message}"));
            }
        }
        finally
        {
            if (!IsDisposed)
            {
                _isScanning = false;
                _scanButton.Enabled = true;
                _scanButton.ButtonText = L.T("Güncellemeleri Tara", "Check Updates");
            }
        }
    }

    private void EnqueueSelectedUpgrades()
    {
        var chosen = _scannedUpgrades.Where(u => _selectedUpgradeIds.Contains(u.Id)).ToList();
        if (chosen.Count == 0)
        {
            return;
        }

        int added = 0;
        int duplicates = 0;

        foreach (var item in chosen)
        {
            var captured = item;
            var enqueueResult = _taskQueue.Enqueue(new QueueJobRequest
            {
                DedupeKey = $"winget-upgrade:{captured.Id}",
                DisplayName = $"{captured.Name} ({captured.AvailableVersion})",
                JobType = QueueJobType.WingetUpgrade,
                ExecuteAsync = (onLog, onProgress, ct) => _wingetService.UpgradeAppAsync(
                    captured,
                    onOutputLine: onLog,
                    onProgressLine: onProgress,
                    cancellationToken: ct),
                OnStatusChanged = (status, detail, _) => UpdateUpgradeRowStatusSafe(captured.Id, status, detail)
            });

            if (enqueueResult.WasEnqueued)
            {
                added++;
            }
            else if (enqueueResult.Status == QueueEnqueueStatus.DuplicateRejected)
            {
                duplicates++;
            }
        }

        _selectedUpgradeIds.Clear();
        RefreshUpgradeListView();

        StatusMessageChanged?.Invoke(duplicates > 0
            ? L.T($"{added} Winget güncellemesi sıraya eklendi ({duplicates} zaten sıradaydı).", $"Queued {added} Winget update(s) ({duplicates} already queued).")
            : L.T($"{added} seçili Winget güncellemesi merkezi sıraya eklendi.", $"Queued {added} selected Winget update(s)."));
    }

    private void UpdateUpgradeRowStatusSafe(string packageId, QueueJobStatus status, string detail)
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(() => UpdateUpgradeRowStatusSafe(packageId, status, detail));
            }
            catch
            {
                // Form kapanıyorsa sessizce geçilir.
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

        _upgradeStatuses[packageId] = (shortText, col, detail);
        if (status == QueueJobStatus.Completed && _completedUpgradeIds.Add(packageId))
        {
            _selectedUpgradeIds.Remove(packageId);
            AvailableCountChanged?.Invoke(GetRemainingUpgradeCount());
        }
        RefreshUpgradeListView();
    }

    private int GetRemainingUpgradeCount() =>
        _scannedUpgrades.Count(u => !_completedUpgradeIds.Contains(u.Id));

    private void OnUpgradeRowCheckToggled(WingetUpgradeItem item, bool isChecked)
    {
        if (isChecked)
        {
            _selectedUpgradeIds.Add(item.Id);
        }
        else
        {
            _selectedUpgradeIds.Remove(item.Id);
        }

        UpdateUpgradeSelectionButtons();
    }

    private void SetVisibleUpgradesChecked(bool isChecked)
    {
        foreach (var item in GetFilteredUpgrades())
        {
            if (isChecked)
            {
                if (!_completedUpgradeIds.Contains(item.Id))
                {
                    _selectedUpgradeIds.Add(item.Id);
                }
            }
            else
            {
                _selectedUpgradeIds.Remove(item.Id);
            }
        }

        RefreshUpgradeListView();
    }

    private IEnumerable<WingetUpgradeItem> GetFilteredUpgrades()
    {
        string query = _searchBox.Text.Trim();
        if (string.IsNullOrEmpty(query))
        {
            return _scannedUpgrades;
        }

        return _scannedUpgrades.Where(u =>
            u.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)
            || u.Id.Contains(query, StringComparison.CurrentCultureIgnoreCase));
    }

    private void RefreshUpgradeListView()
    {
        var rows = GetFilteredUpgrades().Select(item =>
        {
            var (statusText, statusColor, detail) = _upgradeStatuses.TryGetValue(item.Id, out var st)
                ? st
                : (L.T("Güncelleme Var", "Update Available"), _theme.AmberAlert, string.Empty);

            string versionChange = $"{item.CurrentVersion} -> {item.AvailableVersion}";
            return new UpgradeListRow(item, _selectedUpgradeIds.Contains(item.Id), versionChange, statusText, statusColor, detail);
        }).ToList();

        _upgradeList.SetRows(rows);
        UpdateUpgradeSelectionButtons();
    }

    private void UpdateUpgradeSelectionButtons()
    {
        int count = _selectedUpgradeIds.Count;
        _enqueueUpgradesButton.ButtonText = L.T($"Seçilenleri Güncelle ({count})", $"Update Selected ({count})");
        _enqueueUpgradesButton.Enabled = count > 0;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _toolTip.Dispose();
        }
        base.Dispose(disposing);
    }

    private sealed record UpgradeListRow(
        WingetUpgradeItem Item,
        bool IsChecked,
        string VersionChange,
        string StatusText,
        Color StatusColor,
        string StatusDetail);

    /// <summary>
    /// Özel çizimli kaydırma çubuklu, seçerek Winget güncelleme listesi (g.Save/g.Restore ile sıfır GDI+ sızıntısı).
    /// </summary>
    private sealed class CogitatorWingetUpgradeList : CogitatorRowList<UpgradeListRow>
    {
        public event Action<WingetUpgradeItem, bool>? RowCheckToggled;

        public CogitatorWingetUpgradeList(CogitatorTheme theme) : base(theme)
        {
        }

        protected override void OnRowClick(int index, UpgradeListRow row, int clicks)
        {
            bool nextChecked = !row.IsChecked;
            _rows[index] = row with { IsChecked = nextChecked };
            Invalidate();
            RowCheckToggled?.Invoke(row.Item, nextChecked);
        }

        protected override string GetRowToolTip(UpgradeListRow row) =>
            string.IsNullOrWhiteSpace(row.StatusDetail)
                ? L.T(
                    $"{row.Item.Name} [{row.Item.Id}]\nSürüm: {row.VersionChange}\nDurum: {row.StatusText}",
                    $"{row.Item.Name} [{row.Item.Id}]\nVersion: {row.VersionChange}\nStatus: {row.StatusText}")
                : L.T(
                    $"{row.Item.Name} [{row.Item.Id}]\nSürüm: {row.VersionChange}\nDurum: {row.StatusText}\nAyrıntı: {row.StatusDetail}",
                    $"{row.Item.Name} [{row.Item.Id}]\nVersion: {row.VersionChange}\nStatus: {row.StatusText}\nDetail: {row.StatusDetail}");

        protected override void DrawContent(Graphics g, Rectangle bounds, int contentW)
        {
            // Başlık şeridi
            using (var hdrBg = new SolidBrush(_theme.CrtPanelBack))
            {
                g.FillRectangle(hdrBg, 1, 1, bounds.Width - 2, _headerHeight);
            }

            int checkColW = Math.Max(34, _theme.SmallMonoFont.Height * 2 + 8);
            var cols = Compute5Columns(
                contentW,
                checkColW,
                Math.Max(120, (int)(contentW * 0.27)),
                Math.Max(125, (int)(contentW * 0.24)),
                Math.Max(90, (int)(contentW * 0.14)));

            DrawCellText(g, L.T("Seç", "Sel"), new Rectangle(cols.X0, 1, cols.W0, _headerHeight), _theme.BrassBright, _theme.SmallMonoFont);
            DrawCellText(g, L.T("Uygulama", "Application"), new Rectangle(cols.X1, 1, cols.W1, _headerHeight), _theme.BrassBright, _theme.SmallMonoFont);
            DrawCellText(g, L.T("Paket ID", "Package ID"), new Rectangle(cols.X2, 1, cols.W2, _headerHeight), _theme.BrassBright, _theme.SmallMonoFont);
            DrawCellText(g, L.T("Sürüm (Mevcut → Yeni)", "Version (Current → New)"), new Rectangle(cols.X3, 1, cols.W3, _headerHeight), _theme.BrassBright, _theme.SmallMonoFont);
            DrawCellText(g, L.T("Durum", "Status"), new Rectangle(cols.X4, 1, cols.W4, _headerHeight), _theme.BrassBright, _theme.SmallMonoFont);

            using (var sep = new Pen(_theme.BrassDark, 1f))
            {
                g.DrawLine(sep, 1, 1 + _headerHeight, bounds.Width - 2, 1 + _headerHeight);
            }

            if (_rows.Count == 0)
            {
                TextRenderer.DrawText(
                    g,
                    L.T("Henüz listelenen Winget güncellemesi yok. 'Güncellemeleri Tara' düğmesine tıklayın.", "No Winget updates listed yet. Click 'Check Updates' to scan."),
                    _theme.SmallMonoFont,
                    new Rectangle(10, 1 + _headerHeight, Math.Max(10, bounds.Width - 20), Math.Max(20, bounds.Height - _headerHeight - 4)),
                    _theme.PhosphorReadableMuted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            }
            else
            {
                ClipRows(g, contentW);

                const TextFormatFlags cellFlags = RowTextFlags;

                for (int i = FirstVisibleRow; i <= LastVisibleRow; i++)
                {
                    var row = _rows[i];
                    int y = 1 + _headerHeight + (i * _rowHeight) - _scrollY;
                    var rowRect = new Rectangle(1, y, contentW, _rowHeight);

                    Color bgColor = row.IsChecked
                        ? _theme.ActiveRowFill
                        : (i == _hoveredIndex ? _theme.HoverRowFill : _theme.InputSurface);

                    using (var rowBg = new SolidBrush(bgColor))
                    {
                        g.FillRectangle(rowBg, rowRect);
                    }

                    TextRenderer.DrawText(
                        g,
                        row.IsChecked ? "[✓]" : "[ ]",
                        _theme.SmallMonoFont,
                        new Rectangle(cols.X0, y, cols.W0, _rowHeight),
                        row.IsChecked ? _theme.PhosphorPrimary : _theme.PhosphorDim,
                        cellFlags);

                    TextRenderer.DrawText(
                        g,
                        row.Item.Name,
                        _theme.BodyFont,
                        new Rectangle(cols.X1, y, cols.W1, _rowHeight),
                        row.IsChecked || i == _hoveredIndex ? _theme.PhosphorPrimary : _theme.PhosphorSecondary,
                        cellFlags);

                    TextRenderer.DrawText(
                        g,
                        row.Item.Id,
                        _theme.SmallMonoFont,
                        new Rectangle(cols.X2, y, cols.W2, _rowHeight),
                        _theme.PhosphorReadableMuted,
                        cellFlags);

                    TextRenderer.DrawText(
                        g,
                        row.VersionChange,
                        _theme.SmallMonoFont,
                        new Rectangle(cols.X3, y, cols.W3, _rowHeight),
                        _theme.BrassBright,
                        cellFlags);

                    TextRenderer.DrawText(
                        g,
                        row.StatusText,
                        _theme.SmallMonoFont,
                        new Rectangle(cols.X4, y, cols.W4, _rowHeight),
                        row.StatusColor,
                        cellFlags);

                    using var div = new Pen(Color.FromArgb(65, _theme.PhosphorDim), 1f);
                    g.DrawLine(div, 1, y + _rowHeight - 1, contentW, y + _rowHeight - 1);
                }
            }
        }
    }
}
