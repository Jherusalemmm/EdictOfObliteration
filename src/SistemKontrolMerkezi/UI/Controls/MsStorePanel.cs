using System.Drawing.Drawing2D;
using SistemKontrolMerkezi.Models;
using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

/// <summary>
/// Sağ Ana Alan — Kurulum > Microsoft Store:
/// Resmi winget --source msstore kaynağı üzerinden hazır Store kataloğu, canlı arama ve
/// merkezi TaskQueueService'e tek tıkla kurulum ekleme sağlar.
/// </summary>
public sealed class MsStorePanel : UserControl
{
    private readonly CogitatorTheme _theme;
    private readonly IMsStoreService _storeService;
    private readonly ITaskQueueService _taskQueue;
    private readonly CogitatorAppIconRenderer _iconRenderer;

    private readonly TextBox _searchBox;
    private readonly CogitatorButton _searchButton;
    private readonly CogitatorButton _catalogButton;
    private readonly Label _infoLabel;

    private readonly CogitatorStoreCardGrid _cardGrid;
    private readonly CogitatorStoreList _storeList;

    private readonly CogitatorButton _selectAllButton;
    private readonly CogitatorButton _clearButton;
    private readonly CogitatorButton _enqueueSelectedButton;

    private List<MsStoreAppItem> _currentItems = [];
    private readonly HashSet<string> _selectedIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (string Text, Color Color)> _liveStatuses = new(StringComparer.OrdinalIgnoreCase);

    private bool _isCatalogMode = true;
    private bool _isScanning;
    private bool _initialLoaded;

    public event Action<string>? StatusMessageChanged;

    public MsStorePanel(CogitatorTheme theme, IMsStoreService storeService, ITaskQueueService taskQueue)
    {
        _theme = theme;
        _storeService = storeService;
        _taskQueue = taskQueue;
        _iconRenderer = new CogitatorAppIconRenderer(theme);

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
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, barHeight + 5)); // Arama + Katalog
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));                // Bilgi şeridi
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));           // Kart panosu / arama listesi
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, barHeight + 2)); // Alt eylem çubuğu

        // Satır 0: Canlı Store Arama + Katalog
        var topBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            ColumnCount = 4,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 4)
        };
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        topBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        topBar.Controls.Add(new Label
        {
            Text = L.T("Store Ara:", "Search Store:"),
            AutoSize = true,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = _theme.BodyBoldFont,
            ForeColor = _theme.BrassBright,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 6, 0)
        }, 0, 0);

        int topPad = Math.Max(3, (barHeight - _theme.BodyFont.Height) / 2);
        var searchFrame = new CogitatorCrtPanel(_theme, enableVignette: false, borderColor: _theme.PhosphorSecondary)
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            BackColor = _theme.InputSurface,
            Padding = new Padding(7, topPad, 7, 2),
            Margin = new Padding(0, 0, 6, 0)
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
        _searchBox.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await SearchStoreAsync();
            }
        };
        searchFrame.Controls.Add(_searchBox);
        topBar.Controls.Add(searchFrame, 1, 0);

        _searchButton = new CogitatorButton(_theme, L.T("Ara", "Search"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            Margin = new Padding(0, 0, 4, 0)
        };
        _searchButton.Click += async (_, _) => await SearchStoreAsync();
        topBar.Controls.Add(_searchButton, 2, 0);

        _catalogButton = new CogitatorButton(_theme, L.T("Katalog", "Catalog"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            IsActiveHighlight = true,
            Margin = Padding.Empty
        };
        _catalogButton.Click += async (_, _) => await LoadCatalogAsync();
        topBar.Controls.Add(_catalogButton, 3, 0);

        // Satır 1: Durum bilgi satırı
        _infoLabel = new Label
        {
            Text = L.T(
                "Hazır Microsoft Store uygulamalarını seçip kurabilir veya yukarıdan canlı Store araması yapabilirsiniz.",
                "Select ready Microsoft Store apps to install or run a live Store search above."),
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

        // Satır 2: Katalogda İkonlu Kart Panosu / Aramada Koyu Liste
        var contentHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = _theme.CrtScreenBack,
            Margin = new Padding(0, 0, 0, 5)
        };

        _cardGrid = new CogitatorStoreCardGrid(_theme, _iconRenderer)
        {
            Dock = DockStyle.Fill
        };
        _cardGrid.CardCheckToggled += OnRowCheckToggled;

        _storeList = new CogitatorStoreList(_theme)
        {
            Dock = DockStyle.Fill,
            Visible = false
        };
        _storeList.RowCheckToggled += OnRowCheckToggled;

        contentHost.Controls.Add(_cardGrid);
        contentHost.Controls.Add(_storeList);

        // Satır 3: Eylem çubuğu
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
            IsPrimaryAction = true,
            Enabled = false,
            Margin = Padding.Empty
        };
        _enqueueSelectedButton.Click += (_, _) => EnqueueSelectedItems();

        actionRow.Controls.Add(_selectAllButton, 0, 0);
        actionRow.Controls.Add(_clearButton, 1, 0);
        actionRow.Controls.Add(_enqueueSelectedButton, 2, 0);

        root.Controls.Add(topBar, 0, 0);
        root.Controls.Add(_infoLabel, 0, 1);
        root.Controls.Add(contentHost, 0, 2);
        root.Controls.Add(actionRow, 0, 3);
        Controls.Add(root);

        HandleCreated += async (_, _) =>
        {
            if (_initialLoaded)
            {
                return;
            }
            _initialLoaded = true;
            await LoadCatalogAsync(silentIfEmpty: true);
        };
    }

    private async Task LoadCatalogAsync(bool silentIfEmpty = false)
    {
        if (_isScanning || IsDisposed)
        {
            return;
        }

        SetScanning(true);
        try
        {
            var items = await _storeService.LoadCatalogAsync();
            if (IsDisposed)
            {
                return;
            }

            _currentItems = items.ToList();
            _selectedIds.Clear();
            SetViewMode(catalogMode: true);
            RefreshListView();

            if (items.Count > 0)
            {
                _infoLabel.ForeColor = _theme.PhosphorSecondary;
                _infoLabel.Text = L.T(
                    $"{items.Count} resmi Microsoft Store uygulaması hazır — seçip 'Seçilenleri Sıraya Ekle' ile kurabilirsiniz.",
                    $"{items.Count} official Microsoft Store apps ready — select and click 'Queue Selected' to install.");
            }
            else if (!silentIfEmpty)
            {
                _infoLabel.ForeColor = _theme.PhosphorReadableMuted;
                _infoLabel.Text = L.T(
                    "store_apps.json boş. Yukarıdaki kutudan Microsoft Store'da canlı arama yapabilirsiniz.",
                    "store_apps.json is empty. Run a live Microsoft Store search above.");
            }
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _infoLabel.ForeColor = _theme.CrimsonBright;
                _infoLabel.Text = L.T($"Store kataloğu okunamadı: {ex.Message}", $"Could not load Store catalog: {ex.Message}");
            }
        }
        finally
        {
            if (!IsDisposed)
            {
                SetScanning(false);
            }
        }
    }

    private async Task SearchStoreAsync()
    {
        string query = _searchBox.Text.Trim();
        if (_isScanning || string.IsNullOrWhiteSpace(query))
        {
            return;
        }

        SetScanning(true);
        _infoLabel.ForeColor = _theme.AmberAlert;
        _infoLabel.Text = L.T($"Microsoft Store'da '{query}' aranıyor...", $"Searching Microsoft Store for '{query}'...");
        _taskQueue.PublishLog(L.T($"[MS Store] Arama başlatıldı: '{query}' (--source msstore)", $"[MS Store] Search started: '{query}' (--source msstore)"));

        try
        {
            var results = await _storeService.SearchStoreAsync(query);
            if (IsDisposed)
            {
                return;
            }

            _currentItems = results.ToList();
            _selectedIds.Clear();
            SetViewMode(catalogMode: false);
            RefreshListView();

            _infoLabel.ForeColor = results.Count > 0 ? _theme.PhosphorPrimary : _theme.AmberAlert;
            _infoLabel.Text = results.Count > 0
                ? L.T($"'{query}' için {results.Count} Microsoft Store sonucu bulundu. Seçip sıraya ekleyebilirsiniz.", $"Found {results.Count} Microsoft Store result(s) for '{query}'. Select to queue.")
                : L.T($"'{query}' için Microsoft Store sonucu bulunamadı.", $"No Microsoft Store results found for '{query}'.");
            StatusMessageChanged?.Invoke(L.T($"MS Store araması tamamlandı ({results.Count} sonuç).", $"MS Store search finished ({results.Count} result(s))."));
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _infoLabel.ForeColor = _theme.CrimsonBright;
                _infoLabel.Text = L.T($"Store araması başarısız: {ex.Message}", $"Store search failed: {ex.Message}");
                _taskQueue.PublishLog(L.T($"[Hata] MS Store araması: {ex.Message}", $"[Error] MS Store search: {ex.Message}"));
            }
        }
        finally
        {
            if (!IsDisposed)
            {
                SetScanning(false);
            }
        }
    }

    private void EnqueueSelectedItems()
    {
        var chosen = _currentItems.Where(a => _selectedIds.Contains(a.Id)).ToList();
        if (chosen.Count == 0)
        {
            return;
        }

        int added = 0;
        int duplicates = 0;
        foreach (var app in chosen)
        {
            var result = EnqueueSingleStoreInstall(app);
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
            ? L.T($"{added} MS Store kurulumu sıraya eklendi ({duplicates} zaten sıradaydı).", $"Queued {added} MS Store install(s) ({duplicates} already queued).")
            : L.T($"{added} MS Store kurulumu merkezi sıraya eklendi.", $"Queued {added} MS Store install(s)."));
    }

    private QueueEnqueueResult EnqueueSingleStoreInstall(MsStoreAppItem app)
    {
        var request = new QueueJobRequest
        {
            DedupeKey = $"msstore-install:{app.Id}",
            DisplayName = app.Name,
            JobType = QueueJobType.MsStoreInstall,
            ExecuteAsync = (onLog, onProgress, ct) => _storeService.InstallStoreAppAsync(app, onLog, onProgress, ct),
            OnStatusChanged = (status, detail, _) => UpdateAppStatusSafe(app.Id, status, detail)
        };

        return _taskQueue.Enqueue(request);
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
            QueueJobStatus.Running => L.T("İşleniyor...", "Running..."),
            QueueJobStatus.Completed => L.T("Tamamlandı", "Done"),
            QueueJobStatus.Failed => L.T("Hata", "Error"),
            QueueJobStatus.Cancelled => L.T("İptal", "Cancelled"),
            _ => detail
        };

        _liveStatuses[appId] = (shortText, col);
        RefreshListView();
    }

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
            foreach (var item in _currentItems)
            {
                _selectedIds.Add(item.Id);
            }
        }
        RefreshListView();
    }

    private void SetViewMode(bool catalogMode)
    {
        _isCatalogMode = catalogMode;
        _catalogButton.IsActiveHighlight = catalogMode;
        _cardGrid.Visible = catalogMode;
        _storeList.Visible = !catalogMode;
    }

    private void RefreshListView()
    {
        var rows = _currentItems.Select(item =>
        {
            var (statusText, statusCol) = _liveStatuses.TryGetValue(item.Id, out var st)
                ? st
                : (item.IsUpgradeCandidate ? L.T("Güncelleme Var", "Update Available") : "Microsoft Store",
                   item.IsUpgradeCandidate ? _theme.AmberAlert : _theme.PhosphorReadableMuted);

            string versionInfo = item.IsUpgradeCandidate && !string.IsNullOrWhiteSpace(item.AvailableVersion)
                ? $"{item.CurrentVersion} -> {item.AvailableVersion}"
                : item.AvailableVersion;

            return new StoreListRow(item, _selectedIds.Contains(item.Id), versionInfo, statusText, statusCol);
        }).ToList();

        if (_isCatalogMode)
        {
            _cardGrid.SetRows(rows);
        }
        else
        {
            _storeList.SetRows(rows);
        }
        UpdateSelectionButtons();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _iconRenderer.Dispose();
        }
        base.Dispose(disposing);
    }

    private void UpdateSelectionButtons()
    {
        int count = _selectedIds.Count;
        _enqueueSelectedButton.ButtonText = L.T($"Seçilenleri Sıraya Ekle ({count})", $"Queue Selected ({count})");
        _enqueueSelectedButton.Enabled = count > 0;
    }

    private void SetScanning(bool scanning)
    {
        _isScanning = scanning;
        _searchButton.Enabled = !scanning;
        _catalogButton.Enabled = !scanning;
    }

    private sealed record StoreListRow(
        MsStoreAppItem App,
        bool IsChecked,
        string VersionInfo,
        string StatusText,
        Color StatusColor);

    private sealed class CogitatorStoreList : CogitatorRowList<StoreListRow>
    {
        public event Action<MsStoreAppItem, bool>? RowCheckToggled;

        public CogitatorStoreList(CogitatorTheme theme) : base(theme)
        {
        }

        protected override void OnRowClick(int index, StoreListRow row, int clicks)
        {
            bool nextChecked = !row.IsChecked;
            _rows[index] = row with { IsChecked = nextChecked };
            Invalidate();
            RowCheckToggled?.Invoke(row.App, nextChecked);
        }

        protected override string GetRowToolTip(StoreListRow row) =>
            $"{row.App.Name} [{row.App.Id}]\n{row.VersionInfo} • {row.StatusText}";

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
                    L.T("Listelenecek Microsoft Store öğesi yok.", "No Microsoft Store items to display."),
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
                    DrawCellText(g, row.App.Name, new Rectangle(cols.X1, y, cols.W1, _rowHeight), row.IsChecked ? _theme.PhosphorPrimary : _theme.PhosphorSecondary, _theme.BodyBoldFont);
                    DrawCellText(g, row.App.Id, new Rectangle(cols.X2, y, cols.W2, _rowHeight), _theme.PhosphorReadableMuted, _theme.SmallMonoFont);
                    DrawCellText(g, row.VersionInfo, new Rectangle(cols.X3, y, cols.W3, _rowHeight), _theme.BrassBright, _theme.SmallMonoFont);
                    DrawCellText(g, row.StatusText, new Rectangle(cols.X4, y, cols.W4, _rowHeight), row.StatusColor, _theme.SmallMonoFont);
                }
            }
        }
    }

    /// <summary>
    /// Microsoft Store kataloğu için 2× süper-örneklemeli Cogitator ikonlu kart panosu
    /// (özel koyu kaydırma çubuğu, g.Save/g.Restore kırpma, Format32bppPArgb vignette).
    /// </summary>
    private sealed class CogitatorStoreCardGrid : Control
    {
        private const int ScrollBarWidth = 12;
        private const int Pad = 10;
        private const int Gap = 8;

        private readonly CogitatorTheme _theme;
        private readonly CogitatorAppIconRenderer _iconRenderer;
        private readonly HoverToolTip _toolTip;
        private readonly List<StoreListRow> _rows = [];
        private readonly int _headerHeight;
        private readonly int _iconSize;
        private readonly int _cardHeight;

        private int _scrollY;
        private int _hoveredIndex = -1;
        private int _lastTooltipIndex = -1;
        private bool _isDraggingThumb;
        private int _dragStartY;
        private int _dragStartScrollY;
        private bool _isScrollHovered;

        public event Action<MsStoreAppItem, bool>? CardCheckToggled;

        public CogitatorStoreCardGrid(CogitatorTheme theme, CogitatorAppIconRenderer iconRenderer)
        {
            _theme = theme;
            _toolTip = new HoverToolTip(theme);
            _iconRenderer = iconRenderer;

            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
                true);

            DoubleBuffered = true;
            BackColor = theme.CrtScreenBack;
            ForeColor = theme.PhosphorPrimary;
            Font = theme.BodyFont;

            _headerHeight = Math.Max(26, theme.BodyBoldFont.Height + 10);
            _iconSize = Math.Clamp(theme.BodyFont.Height + 21, 34, 42);
            _cardHeight = Math.Max(60, Math.Max(_iconSize + 22, theme.BodyBoldFont.Height + theme.SmallMonoFont.Height + 22));
        }

        public void SetRows(IReadOnlyList<StoreListRow> rows)
        {
            _toolTip.ClearHover();
            _rows.Clear();
            _rows.AddRange(rows);
            _hoveredIndex = -1;
            _lastTooltipIndex = -1;
            ClampScroll();
            Invalidate();
        }

        private int ColumnCount => Width >= 620 ? 3 : (Width >= 380 ? 2 : 1);

        private int RowCount => _rows.Count == 0 ? 0 : (int)Math.Ceiling(_rows.Count / (double)ColumnCount);

        private int TotalContentHeight => RowCount == 0
            ? 0
            : (Pad * 2) + (RowCount * _cardHeight) + (Math.Max(0, RowCount - 1) * Gap);

        private int ViewHeight => Math.Max(1, Height - _headerHeight - 2);
        private bool NeedsScroll => TotalContentHeight > ViewHeight;
        private int MaxScrollY => Math.Max(0, TotalContentHeight - ViewHeight);
        private void ClampScroll() => _scrollY = Math.Clamp(_scrollY, 0, MaxScrollY);

        private Rectangle GetCardRect(int index)
        {
            int cols = ColumnCount;
            int contentW = NeedsScroll ? (Width - ScrollBarWidth - 2) : (Width - 2);
            int availW = Math.Max(120, contentW - (Pad * 2) - ((cols - 1) * Gap));
            int cardW = availW / cols;

            int col = index % cols;
            int row = index / cols;

            int x = 1 + Pad + (col * (cardW + Gap));
            int y = 1 + _headerHeight + Pad + (row * (_cardHeight + Gap)) - _scrollY;
            return new Rectangle(x, y, cardW, _cardHeight);
        }

        private Rectangle GetScrollTrackRect() =>
            new(Width - ScrollBarWidth - 1, 1 + _headerHeight, ScrollBarWidth, ViewHeight);

        private Rectangle GetScrollThumbRect()
        {
            if (!NeedsScroll || TotalContentHeight <= 0)
            {
                return Rectangle.Empty;
            }

            var track = GetScrollTrackRect();
            int thumbH = Math.Clamp((int)Math.Round(track.Height * ((double)ViewHeight / TotalContentHeight)), Math.Min(24, track.Height), track.Height);
            int travel = track.Height - thumbH;
            int thumbY = track.Top + (int)Math.Round(travel * ((double)_scrollY / Math.Max(1, MaxScrollY)));
            return new Rectangle(track.Left + 2, thumbY, track.Width - 4, thumbH);
        }

        private int HitTestCard(Point p)
        {
            if (p.Y <= 1 + _headerHeight || (NeedsScroll && p.X >= Width - ScrollBarWidth - 2))
            {
                return -1;
            }

            for (int i = 0; i < _rows.Count; i++)
            {
                var rect = GetCardRect(i);
                if (rect.Bottom < _headerHeight || rect.Top > Height)
                {
                    continue;
                }
                if (rect.Contains(p))
                {
                    return i;
                }
            }
            return -1;
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            ClampScroll();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            _toolTip.ClearHover();
            if (NeedsScroll)
            {
                int step = _cardHeight + Gap;
                int next = Math.Clamp(_scrollY + (e.Delta > 0 ? -step : step), 0, MaxScrollY);
                if (next != _scrollY)
                {
                    _scrollY = next;
                    Invalidate();
                }
            }
            base.OnMouseWheel(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            _toolTip.ClearHover();
            if (e.Button != MouseButtons.Left)
            {
                base.OnMouseDown(e);
                return;
            }

            if (NeedsScroll && GetScrollTrackRect().Contains(e.Location))
            {
                var thumb = GetScrollThumbRect();
                if (thumb.Contains(e.Location))
                {
                    _isDraggingThumb = true;
                    _dragStartY = e.Y;
                    _dragStartScrollY = _scrollY;
                }
                else
                {
                    _scrollY = Math.Clamp(_scrollY + (e.Y < thumb.Top ? -ViewHeight : ViewHeight), 0, MaxScrollY);
                    Invalidate();
                }
                base.OnMouseDown(e);
                return;
            }

            int hit = HitTestCard(e.Location);
            if (hit >= 0)
            {
                var row = _rows[hit];
                bool nextChecked = !row.IsChecked;
                _rows[hit] = row with { IsChecked = nextChecked };
                Invalidate();
                CardCheckToggled?.Invoke(row.App, nextChecked);
            }

            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_isDraggingThumb)
            {
                if (e.Button != MouseButtons.Left)
                {
                    _isDraggingThumb = false;
                    base.OnMouseMove(e);
                    return;
                }

                var track = GetScrollTrackRect();
                var thumb = GetScrollThumbRect();
                int travel = Math.Max(1, track.Height - thumb.Height);
                int deltaY = e.Y - _dragStartY;
                _scrollY = Math.Clamp(_dragStartScrollY + (int)Math.Round(deltaY * ((double)MaxScrollY / travel)), 0, MaxScrollY);
                Invalidate();
                base.OnMouseMove(e);
                return;
            }

            bool overScroll = NeedsScroll && GetScrollTrackRect().Contains(e.Location);
            if (overScroll != _isScrollHovered)
            {
                _isScrollHovered = overScroll;
                Invalidate();
            }

            int hit = HitTestCard(e.Location);
            if (hit != _hoveredIndex)
            {
                _hoveredIndex = hit;
                Cursor = hit >= 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }

            if (hit != _lastTooltipIndex || (hit >= 0 && !_toolTip.HasHover))
            {
                _lastTooltipIndex = hit;
                if (hit >= 0 && hit < _rows.Count)
                {
                    var row = _rows[hit];
                    _toolTip.SetHoveredText(this, L.T(
                        $"{row.App.Name} [{row.App.Id}]\n{row.App.Description}\nKaynak: Resmi Microsoft Store (--source msstore)",
                        $"{row.App.Name} [{row.App.Id}]\n{row.App.Description}\nSource: Official Microsoft Store (--source msstore)"));
                }
                else
                {
                    _toolTip.ClearHover();
                }
            }

            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _isDraggingThumb = false;
            base.OnMouseUp(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hoveredIndex = -1;
            _lastTooltipIndex = -1;
            _isScrollHovered = false;
            Cursor = Cursors.Default;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var bounds = ClientRectangle;
            if (bounds.Width < 60 || bounds.Height < 40)
            {
                return;
            }

            using (var bg = new SolidBrush(_theme.InputSurface))
            {
                g.FillRectangle(bg, bounds);
            }

            // Üst sabit katalog başlığı
            using (var hdrBg = new SolidBrush(_theme.CrtPanelBack))
            {
                g.FillRectangle(hdrBg, 1, 1, bounds.Width - 2, _headerHeight);
            }

            TextRenderer.DrawText(
                g,
                L.T(
                    $"Resmi Microsoft Store Kataloğu ({_rows.Count} Uygulama) — Tıkla Seç, Resmi Store'dan İndir",
                    $"Official Microsoft Store Catalog ({_rows.Count} Apps) — Click to Select & Install from Store"),
                _theme.BodyBoldFont,
                new Rectangle(10, 1, Math.Max(20, bounds.Width - 20), _headerHeight),
                _theme.BrassBright,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            using (var hdrSep = new Pen(_theme.BrassDark, 1f))
            {
                g.DrawLine(hdrSep, 1, 1 + _headerHeight, bounds.Width - 2, 1 + _headerHeight);
            }

            bool hasScroll = NeedsScroll;
            int contentW = hasScroll ? (bounds.Width - ScrollBarWidth - 2) : (bounds.Width - 2);

            if (_rows.Count == 0)
            {
                TextRenderer.DrawText(
                    g,
                    L.T("store_apps.json boş. Yukarıdan Microsoft Store'da arama yapabilirsiniz.", "store_apps.json is empty. You can search Microsoft Store above."),
                    _theme.SmallMonoFont,
                    new Rectangle(10, 1 + _headerHeight, Math.Max(20, contentW - 20), ViewHeight),
                    _theme.PhosphorReadableMuted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            }
            else
            {
                GraphicsState clipState = g.Save();
                g.SetClip(new Rectangle(1, 2 + _headerHeight, Math.Max(0, contentW), Math.Max(0, ViewHeight - 1)), CombineMode.Intersect);

                for (int i = 0; i < _rows.Count; i++)
                {
                    var cardRect = GetCardRect(i);
                    if (cardRect.Bottom < _headerHeight || cardRect.Top > bounds.Height)
                    {
                        continue;
                    }

                    DrawStoreCard(g, _rows[i], cardRect, isHovered: i == _hoveredIndex);
                }

                g.Restore(clipState);
            }

            if (hasScroll)
            {
                var track = GetScrollTrackRect();
                using (var tbg = new SolidBrush(_theme.ScrollbarTrack))
                {
                    g.FillRectangle(tbg, track);
                }
                using (var sep = new Pen(_theme.PhosphorDim, 1f))
                {
                    g.DrawLine(sep, track.Left, track.Top, track.Left, track.Bottom);
                }

                var thumb = GetScrollThumbRect();
                if (thumb.Height > 0)
                {
                    using var tb = new SolidBrush(_isDraggingThumb || _isScrollHovered ? _theme.ScrollbarThumbActive : _theme.ScrollbarThumb);
                    g.FillRectangle(tb, thumb);
                }
            }

            _theme.DrawVignette(g, bounds, edgeAlpha: 68);

            CogitatorPainter.DrawScanlines(g, bounds, _theme);
            if (_theme.IsClassicRetro)
            {
                CogitatorPainter.DrawClassic3DBevel(g, bounds, sunken: true);
            }
            else
            {
                CogitatorPainter.DrawPhosphorFrame(g, bounds, _theme.BrassDark, _theme.BrassBright);
            }
        }

        private void DrawStoreCard(Graphics g, StoreListRow row, Rectangle rect, bool isHovered)
        {
            bool activeGlow = row.IsChecked || isHovered;
            Color fill = row.IsChecked
                ? _theme.ActiveRowFill
                : (isHovered ? _theme.HoverRowFill : _theme.CrtPanelBack);
            Color border = activeGlow ? _theme.PhosphorSecondary : _theme.PhosphorDim;

            using (var bgBrush = new SolidBrush(fill))
            {
                g.FillRectangle(bgBrush, rect);
            }

            if (row.IsChecked)
            {
                using var accentBar = new SolidBrush(_theme.IsClassicRetro ? _theme.PhosphorSecondary : _theme.PhosphorPrimary);
                g.FillRectangle(accentBar, rect.Left + 1, rect.Top + 1, 3, rect.Height - 2);
            }

            if (_theme.IsClassicRetro)
            {
                CogitatorPainter.DrawClassic3DBevel(g, rect, sunken: row.IsChecked);
            }
            else
            {
                CogitatorPainter.DrawPhosphorFrame(g, rect, border, activeGlow ? _theme.PhosphorPrimary : (Color?)null);
            }

            int iconX = rect.Left + 9;
            int iconY = rect.Top + ((rect.Height - _iconSize) / 2);
            Bitmap iconBmp = _iconRenderer.GetIcon(row.App.Id, row.App.Name, _iconSize, activeGlow);
            g.DrawImage(iconBmp, iconX, iconY, _iconSize, _iconSize);

            int badgeW = Math.Max(24, TextRenderer.MeasureText("[✓]", _theme.SmallMonoFont).Width + 4);
            int textLeft = iconX + _iconSize + 9;
            int textRight = rect.Right - 6;
            int titleW = Math.Max(20, textRight - textLeft - badgeW - 2);

            int titleH = Math.Max(_theme.BodyBoldFont.Height, (rect.Height - 14) / 2);
            var titleRect = new Rectangle(textLeft, rect.Top + 6, titleW, titleH);
            int subTop = titleRect.Bottom + 2;
            var subRect = new Rectangle(textLeft, subTop, titleW, Math.Max(10, rect.Bottom - subTop - 6));
            var badgeRect = new Rectangle(textRight - badgeW, rect.Top + 2, badgeW, rect.Height - 4);

            TextRenderer.DrawText(
                g,
                row.App.Name,
                _theme.BodyBoldFont,
                titleRect,
                activeGlow ? _theme.PhosphorPrimary : _theme.PhosphorSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping);

            string subText = string.Equals(row.StatusText, "Microsoft Store", StringComparison.Ordinal)
                ? $"Store • {row.App.Id}"
                : row.StatusText;

            TextRenderer.DrawText(
                g,
                subText,
                _theme.SmallMonoFont,
                subRect,
                row.StatusColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping);

            TextRenderer.DrawText(
                g,
                row.IsChecked ? "[✓]" : "[ ]",
                _theme.SmallMonoFont,
                badgeRect,
                row.IsChecked ? _theme.PhosphorPrimary : _theme.PhosphorDim,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _toolTip.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
