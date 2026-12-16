using SistemKontrolMerkezi.Models;
using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

/// <summary>
/// Uyarı onayı sonrası açılan Tüm Winget Deposu canlı arama ve kuyruktan kurulum görünümü.
/// </summary>
internal sealed class WingetFullAccessView : UserControl
{
    private readonly CogitatorTheme _theme;
    private readonly IWingetService _wingetService;
    private readonly ITaskQueueService _taskQueue;
    private readonly Func<string, bool?>? _knownCustomLocationLookup;
    private readonly HoverToolTip _toolTip;

    private readonly TextBox _queryBox;
    private readonly CogitatorButton _searchButton;
    private readonly CogitatorButton _locationButton;
    private readonly CogitatorButton _resetLocationButton;
    private readonly CogitatorButton _backButton;
    private readonly CogitatorButton _clearSelectionButton;
    private readonly CogitatorButton _enqueueButton;
    private readonly Label _statusLabel;
    private readonly WingetSearchListView _resultList;

    private List<WingetSearchResultItem> _results = [];
    private readonly HashSet<string> _selectedIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (string Text, Color Color, string Detail)> _statuses = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _searchCts;
    private string? _customInstallDirectory;

    public event Action? BackToCatalogRequested;
    public event Action<string>? StatusMessageChanged;
    public event Action<string?>? CustomInstallDirectoryChanged;

    public WingetFullAccessView(
        CogitatorTheme theme,
        IWingetService wingetService,
        ITaskQueueService taskQueue,
        Func<string, bool?>? knownCustomLocationLookup = null)
    {
        _theme = theme;
        _toolTip = new HoverToolTip(theme);
        _wingetService = wingetService;
        _taskQueue = taskQueue;
        _knownCustomLocationLookup = knownCustomLocationLookup;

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
        int bannerHeight = Math.Max(26, _theme.SmallMonoFont.Height + 10);
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, bannerHeight + 5)); // Uyarı şeridi
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, barHeight + 5));   // Arama çubuğu
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));             // Sonuç listesi
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, barHeight + 2));   // Alt eylem çubuğu

        // --- Satır 0: İnce uyarı şeridi ---
        var bannerFrame = new CogitatorCrtPanel(_theme, enableVignette: false, borderColor: _theme.AmberAlert)
        {
            Dock = DockStyle.Fill,
            Height = bannerHeight,
            BackColor = _theme.CrtPanelBack,
            Padding = new Padding(8, 2, 8, 2),
            Margin = new Padding(0, 0, 0, 5)
        };
        _statusLabel = new Label
        {
            Text = L.T(
                "[!] Tüm Winget Deposu açık — kurulumdan önce Paket ID'sini doğrulayın (--exact --source winget).",
                "[!] Full Winget Repository unlocked — verify Package ID before installing (--exact --source winget)."),
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Font = _theme.SmallMonoFont,
            ForeColor = _theme.AmberAlert,
            BackColor = Color.Transparent
        };
        bannerFrame.Controls.Add(_statusLabel);

        // --- Satır 1: Arama + Ara + Konum + Kataloğa Dön ---
        var topBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            ColumnCount = 6,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 5)
        };
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));      // Ara:
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f)); // Arama kutusu
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));      // Ara
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));      // Konum
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));      // ×
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));      // Katalog
        topBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        topBar.Controls.Add(new Label
        {
            Text = L.T("Ara:", "Find:"),
            AutoSize = true,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = _theme.BodyBoldFont,
            ForeColor = _theme.AmberAlert,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 5, 0)
        }, 0, 0);

        int searchTopPad = Math.Max(2, (barHeight - _theme.BodyFont.Height) / 2);
        var queryFrame = new CogitatorCrtPanel(_theme, enableVignette: false, borderColor: _theme.AmberAlert)
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            MinimumSize = new Size(84, barHeight),
            BackColor = _theme.InputSurface,
            Padding = new Padding(7, searchTopPad, 7, 2),
            Margin = new Padding(0, 0, 6, 0)
        };

        _queryBox = new TextBox
        {
            Dock = DockStyle.Fill,
            BackColor = _theme.InputSurface,
            ForeColor = _theme.PhosphorPrimary,
            Font = _theme.BodyFont,
            BorderStyle = BorderStyle.None
        };
        queryFrame.SizeChanged += (_, _) =>
        {
            int top = Math.Max(2, (queryFrame.ClientSize.Height - _queryBox.Font.Height) / 2);
            if (queryFrame.Padding.Top != top)
            {
                queryFrame.Padding = new Padding(7, top, 7, 2);
            }
        };
        _queryBox.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await SearchAsync();
            }
        };
        queryFrame.Controls.Add(_queryBox);
        topBar.Controls.Add(queryFrame, 1, 0);

        _searchButton = new CogitatorButton(_theme, L.T("Depoda Ara", "Search"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            IsActiveHighlight = true,
            BorderColorOverride = _theme.AmberAlert,
            Margin = new Padding(0, 0, 4, 0)
        };
        _searchButton.Click += async (_, _) => await SearchAsync();
        topBar.Controls.Add(_searchButton, 2, 0);

        _locationButton = new CogitatorButton(_theme, L.T("Konum", "Folder"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            Margin = new Padding(0, 0, 4, 0)
        };
        _locationButton.Click += (_, _) => BrowseInstallDirectory();
        _toolTip.SetToolTip(_locationButton, L.T(
            "Kurulum yeri: Windows standart konumu (değiştirmek için tıklayın; sabit konumlu paketler otomatik varsayılana kurulur)",
            "Install folder: Windows default (click to change; fixed-path installers automatically fall back to default)"));
        topBar.Controls.Add(_locationButton, 3, 0);

        _resetLocationButton = new CogitatorButton(_theme, "×")
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(26, barHeight),
            BorderColorOverride = _theme.AmberAlert,
            HoverFillOverride = _theme.AmberAlert,
            HoverTextOverride = _theme.ButtonHoverText,
            ForeColor = _theme.AmberAlert,
            Visible = false,
            Margin = new Padding(0, 0, 4, 0)
        };
        _resetLocationButton.Click += (_, _) => ResetInstallDirectory();
        _toolTip.SetToolTip(_resetLocationButton, L.T("Kurulum yerini Windows varsayılanına sıfırla", "Reset install folder to Windows default"));
        topBar.Controls.Add(_resetLocationButton, 4, 0);

        _backButton = new CogitatorButton(_theme, L.T("Katalog", "Catalog"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            Margin = Padding.Empty
        };
        _backButton.Click += (_, _) => BackToCatalogRequested?.Invoke();
        _toolTip.SetToolTip(_backButton, L.T("Küratörlü uygulama kataloğuna geri dön", "Back to curated application catalog"));
        topBar.Controls.Add(_backButton, 5, 0);

        // --- Satır 2: Sonuç listesi ---
        _resultList = new WingetSearchListView(_theme)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 5)
        };
        _resultList.RowCheckToggled += OnRowCheckToggled;

        // --- Satır 3: Alt eylem çubuğu ---
        var actionRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        actionRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        _clearSelectionButton = new CogitatorButton(_theme, L.T("Temizle", "Clear"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            Margin = new Padding(0, 0, 6, 0)
        };
        _clearSelectionButton.Click += (_, _) =>
        {
            _selectedIds.Clear();
            RefreshList();
        };

        _enqueueButton = new CogitatorButton(_theme, L.T("Seçilenleri Sıraya Ekle / Kur (0)", "Queue / Install Selected (0)"))
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            IsActiveHighlight = true,
            IsPrimaryAction = true,
            Enabled = false,
            Margin = Padding.Empty
        };
        _enqueueButton.Click += (_, _) => EnqueueSelected();

        actionRow.Controls.Add(_clearSelectionButton, 0, 0);
        actionRow.Controls.Add(_enqueueButton, 1, 0);

        root.Controls.Add(bannerFrame, 0, 0);
        root.Controls.Add(topBar, 0, 1);
        root.Controls.Add(_resultList, 0, 2);
        root.Controls.Add(actionRow, 0, 3);
        Controls.Add(root);
    }

    public void FocusQueryBox()
    {
        if (!IsDisposed)
        {
            _queryBox.Focus();
            _queryBox.SelectAll();
        }
    }

    public void SetCustomInstallDirectory(string? validatedDir)
    {
        if (string.Equals(_customInstallDirectory, validatedDir, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        ApplyCustomInstallDirectory(validatedDir, notifyOwner: false, logChange: false);
    }

    private void BrowseInstallDirectory()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = L.T(
                "Uygulamaların kurulacağı ana klasörü seçin (sabit konumlu yükleyiciler otomatik varsayılan konuma kurulur):",
                "Choose the base folder for installations (fixed-path installers automatically fall back to default):"),
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true
        };

        if (!string.IsNullOrWhiteSpace(_customInstallDirectory) && Directory.Exists(_customInstallDirectory))
        {
            dialog.InitialDirectory = _customInstallDirectory;
        }

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        if (!WingetService.TryValidateBaseInstallDirectory(dialog.SelectedPath, out string validDir, out string error))
        {
            MessageBox.Show(
                this,
                error,
                L.T("Geçersiz Kurulum Klasörü", "Invalid Install Folder"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        ApplyCustomInstallDirectory(validDir, notifyOwner: true, logChange: true);
    }

    private void ResetInstallDirectory()
    {
        if (_customInstallDirectory is null)
        {
            return;
        }

        ApplyCustomInstallDirectory(null, notifyOwner: true, logChange: true);
    }

    private void ApplyCustomInstallDirectory(string? validatedDir, bool notifyOwner, bool logChange)
    {
        _customInstallDirectory = validatedDir;
        if (string.IsNullOrWhiteSpace(validatedDir))
        {
            _locationButton.ButtonText = L.T("Konum", "Folder");
            _locationButton.BorderColorOverride = null;
            _toolTip.SetToolTip(_locationButton, L.T(
                "Kurulum yeri: Windows standart konumu (değiştirmek için tıklayın; sabit konumlu paketler otomatik varsayılana kurulur)",
                "Install folder: Windows default (click to change; fixed-path installers automatically fall back to default)"));
            _resetLocationButton.Visible = false;

            if (logChange)
            {
                _taskQueue.PublishLog(L.T("[Winget] Kurulum yeri Windows varsayılan konumuna sıfırlandı.", "[Winget] Install folder reset to Windows default."));
                _statusLabel.Text = L.T("Kurulum yeri Windows varsayılan konumuna döndürüldü.", "Install folder reset to Windows default.");
                StatusMessageChanged?.Invoke(_statusLabel.Text);
            }
        }
        else
        {
            string displayTarget = $@"{validatedDir}\{L.T("<UygulamaAdı>", "<AppName>")}";
            _locationButton.ButtonText = L.T($"Konum: {WingetAppsPanel.CompactFolderLabel(validatedDir)}", $"Dir: {WingetAppsPanel.CompactFolderLabel(validatedDir)}");
            _locationButton.BorderColorOverride = _theme.BrassBright;
            _toolTip.SetToolTip(_locationButton, L.T(
                $"Kurulum yeri: {displayTarget} (desteklemeyen sabit konumlu paketler otomatik varsayılana kurulur)",
                $"Install folder: {displayTarget} (unsupported fixed-path installers automatically fall back to default)"));
            _resetLocationButton.Visible = true;

            if (logChange)
            {
                _taskQueue.PublishLog(L.T(
                    $"[Winget] Kurulum yeri seçildi: {displayTarget} (sabit konumlu paketler otomatik varsayılana kurulur).",
                    $"[Winget] Install folder set: {displayTarget} (fixed-path installers use default)."));
                _statusLabel.Text = L.T($"Özel kurulum konumu etkin: {displayTarget}", $"Custom install folder active: {displayTarget}");
                StatusMessageChanged?.Invoke(_statusLabel.Text);
            }
        }

        if (notifyOwner)
        {
            CustomInstallDirectoryChanged?.Invoke(_customInstallDirectory);
        }
    }

    private async Task SearchAsync()
    {
        string query = _queryBox.Text.Trim();
        if (query.Length < 2)
        {
            _statusLabel.Text = L.T("En az 2 karakterlik arama sorgusu girin.", "Enter at least 2 characters to search.");
            return;
        }

        CancelActiveSearch();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        _searchCts = cts;

        _searchButton.Enabled = false;
        _searchButton.ButtonText = L.T("Aranıyor…", "Searching…");
        _statusLabel.Text = L.T($"Winget deposunda '{query}' aranıyor…", $"Searching Winget repository for '{query}'…");
        StatusMessageChanged?.Invoke(_statusLabel.Text);

        try
        {
            var found = await _wingetService.SearchPackagesAsync(query, cts.Token);
            if (IsDisposed || cts.IsCancellationRequested)
            {
                return;
            }

            _results = found.ToList();
            _selectedIds.Clear();
            RefreshList();

            string msg = _results.Count > 0
                ? L.T($"'{query}' için {_results.Count} Winget paketi bulundu.", $"Found {_results.Count} Winget package(s) for '{query}'.")
                : L.T($"'{query}' için Winget deposunda eşleşen paket bulunamadı.", $"No Winget packages found for '{query}'.");
            _statusLabel.Text = msg;
            StatusMessageChanged?.Invoke(msg);
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed && ReferenceEquals(_searchCts, cts))
            {
                _statusLabel.Text = L.T("Arama iptal edildi veya zaman aşımına uğradı.", "Search cancelled or timed out.");
            }
        }
        catch (Exception ex)
        {
            if (!IsDisposed && ReferenceEquals(_searchCts, cts))
            {
                _statusLabel.Text = L.T($"Arama hatası: {ex.Message}", $"Search error: {ex.Message}");
                StatusMessageChanged?.Invoke(_statusLabel.Text);
            }
        }
        finally
        {
            if (ReferenceEquals(_searchCts, cts))
            {
                _searchCts = null;
                if (!IsDisposed)
                {
                    _searchButton.Enabled = true;
                    _searchButton.ButtonText = L.T("Depoda Ara", "Search");
                }
            }
        }
    }

    private void EnqueueSelected()
    {
        var selected = _results.Where(r => _selectedIds.Contains(r.Id)).ToList();
        if (selected.Count == 0)
        {
            return;
        }

        string? capturedBaseDir = _customInstallDirectory;
        if (!string.IsNullOrWhiteSpace(capturedBaseDir)
            && !WingetService.TryValidateBaseInstallDirectory(capturedBaseDir, out capturedBaseDir, out string dirError))
        {
            MessageBox.Show(
                this,
                dirError,
                L.T("Kurulum Klasörü Artık Kullanılamıyor", "Install Folder No Longer Available"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        int enqueued = 0;
        int skippedDuplicate = 0;
        foreach (var item in selected)
        {
            bool supportsCustom = _knownCustomLocationLookup?.Invoke(item.Id) ?? true;
            var appItem = new WingetAppItem
            {
                Id = item.Id,
                Name = item.Name,
                Category = "Winget",
                Description = L.T("Tüm Winget deposundan seçilen paket", "Package selected from full Winget repository"),
                SupportsCustomLocation = supportsCustom
            };

            var req = new QueueJobRequest
            {
                DedupeKey = $"winget:{item.Id}",
                DisplayName = L.T($"Winget Kur: {item.Name}", $"Winget Install: {item.Name}"),
                JobType = QueueJobType.WingetInstall,
                ExecuteAsync = async (log, progress, ct) =>
                {
                    var res = await _wingetService.InstallAppAsync(appItem, capturedBaseDir, log, progress, ct);
                    bool ok = res.FinalState is WingetInstallState.Installed
                        or WingetInstallState.InstalledRebootRequired
                        or WingetInstallState.AlreadyInstalled;
                    return new QueueJobOutcome(ok, res.Summary, res.RebootRequired);
                },
                OnStatusChanged = (status, detail, _) => UpdateRowStatusSafe(item.Id, status, detail)
            };

            var resEnqueue = _taskQueue.Enqueue(req);
            if (resEnqueue.Status == QueueEnqueueStatus.Enqueued)
            {
                enqueued++;
                _statuses[item.Id] = (L.T("Sırada", "Queued"), _theme.AmberAlert, L.T("Kurulum sırada bekliyor.", "Queued for installation."));
            }
            else if (resEnqueue.Status == QueueEnqueueStatus.DuplicateRejected)
            {
                skippedDuplicate++;
            }
        }

        _selectedIds.Clear();
        RefreshList();

        if (enqueued > 0 || skippedDuplicate > 0)
        {
            string msg = skippedDuplicate > 0
                ? L.T(
                    $"{enqueued} paket kuyruğa eklendi, {skippedDuplicate} zaten kuyrukta olduğu için atlandı.",
                    $"Queued {enqueued} package(s), skipped {skippedDuplicate} already in queue.")
                : L.T($"{enqueued} Winget paketi kurulum kuyruğuna eklendi.", $"Queued {enqueued} Winget package(s) for installation.");
            _statusLabel.Text = msg;
            StatusMessageChanged?.Invoke(msg);
        }
    }

    private void UpdateRowStatusSafe(string packageId, QueueJobStatus status, string detail)
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            try { BeginInvoke(() => UpdateRowStatusSafe(packageId, status, detail)); } catch { }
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
            QueueJobStatus.Running => L.T("Kuruluyor…", "Installing…"),
            QueueJobStatus.Completed => L.T("Kuruldu", "Installed"),
            QueueJobStatus.Failed => L.T("Hata", "Error"),
            QueueJobStatus.Cancelled => L.T("İptal", "Cancelled"),
            _ => detail
        };

        _statuses[packageId] = (shortText, col, detail);
        RefreshList();
    }

    private void OnRowCheckToggled(WingetSearchResultItem item, bool isChecked)
    {
        if (isChecked) _selectedIds.Add(item.Id);
        else _selectedIds.Remove(item.Id);
        UpdateActionButtons();
    }

    private void RefreshList()
    {
        var rows = _results.Select(item =>
        {
            var (text, color, detail) = _statuses.TryGetValue(item.Id, out var st)
                ? st
                : (L.T("Hazır", "Ready"), _theme.PhosphorReadableMuted, string.Empty);
            return new SearchResultRow(item, _selectedIds.Contains(item.Id), text, color, detail);
        }).ToList();

        _resultList.SetRows(rows);
        UpdateActionButtons();
    }

    private void UpdateActionButtons()
    {
        int count = _selectedIds.Count;
        _enqueueButton.ButtonText = L.T($"Seçilenleri Sıraya Ekle / Kur ({count})", $"Queue / Install Selected ({count})");
        _enqueueButton.Enabled = count > 0;
        _clearSelectionButton.Enabled = count > 0;
    }

    private void CancelActiveSearch()
    {
        var cts = _searchCts;
        _searchCts = null;
        try { cts?.Cancel(); } catch (ObjectDisposedException) { }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CancelActiveSearch();
            _toolTip.Dispose();
        }
        base.Dispose(disposing);
    }

    private sealed record SearchResultRow(
        WingetSearchResultItem Item,
        bool IsChecked,
        string StatusText,
        Color StatusColor,
        string StatusDetail);

    private sealed class WingetSearchListView(CogitatorTheme theme) : CogitatorRowList<SearchResultRow>(theme)
    {
        public event Action<WingetSearchResultItem, bool>? RowCheckToggled;

        protected override void OnRowClick(int index, SearchResultRow row, int clicks)
        {
            bool next = !row.IsChecked;
            _rows[index] = row with { IsChecked = next };
            Invalidate();
            RowCheckToggled?.Invoke(row.Item, next);
        }

        protected override string GetRowToolTip(SearchResultRow row) =>
            string.IsNullOrWhiteSpace(row.StatusDetail)
                ? L.T(
                    $"{row.Item.Name} [{row.Item.Id}]\nSürüm: {row.Item.Version}\nDurum: {row.StatusText}",
                    $"{row.Item.Name} [{row.Item.Id}]\nVersion: {row.Item.Version}\nStatus: {row.StatusText}")
                : L.T(
                    $"{row.Item.Name} [{row.Item.Id}]\nSürüm: {row.Item.Version}\nDurum: {row.StatusText}\nAyrıntı: {row.StatusDetail}",
                    $"{row.Item.Name} [{row.Item.Id}]\nVersion: {row.Item.Version}\nStatus: {row.StatusText}\nDetail: {row.StatusDetail}");

        protected override void DrawContent(Graphics g, Rectangle bounds, int contentW)
        {
            using (var hdrBg = new SolidBrush(_theme.CrtPanelBack))
            {
                g.FillRectangle(hdrBg, 1, 1, bounds.Width - 2, _headerHeight);
            }

            int checkColW = Math.Max(34, _theme.SmallMonoFont.Height * 2 + 8);
            var cols = Compute5Columns(
                contentW,
                checkColW,
                Math.Max(130, (int)(contentW * 0.32)),
                Math.Max(84, (int)(contentW * 0.16)),
                Math.Max(86, (int)(contentW * 0.15)));

            DrawCellText(g, L.T("Seç", "Sel"), new Rectangle(cols.X0, 1, cols.W0, _headerHeight), _theme.BrassBright, _theme.SmallMonoFont);
            DrawCellText(g, L.T("Uygulama", "Application"), new Rectangle(cols.X1, 1, cols.W1, _headerHeight), _theme.BrassBright, _theme.SmallMonoFont);
            DrawCellText(g, L.T("Paket ID", "Package ID"), new Rectangle(cols.X2, 1, cols.W2, _headerHeight), _theme.BrassBright, _theme.SmallMonoFont);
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
                    L.T("Yukarıdaki arama kutusuna uygulama adı veya paket kimliği yazıp Enter'a basın.", "Type an app name or package ID above and press Enter."),
                    _theme.SmallMonoFont,
                    new Rectangle(10, 1 + _headerHeight, Math.Max(10, bounds.Width - 20), Math.Max(20, bounds.Height - _headerHeight - 4)),
                    _theme.PhosphorReadableMuted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                return;
            }

            ClipRows(g, contentW);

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

                TextRenderer.DrawText(g, row.IsChecked ? "[✓]" : "[ ]", _theme.SmallMonoFont, new Rectangle(cols.X0, y, cols.W0, _rowHeight),
                    row.IsChecked ? _theme.PhosphorPrimary : _theme.PhosphorDim, RowTextFlags);
                TextRenderer.DrawText(g, row.Item.Name, _theme.BodyFont, new Rectangle(cols.X1, y, cols.W1, _rowHeight),
                    row.IsChecked || i == _hoveredIndex ? _theme.PhosphorPrimary : _theme.PhosphorSecondary, RowTextFlags);
                TextRenderer.DrawText(g, row.Item.Id, _theme.SmallMonoFont, new Rectangle(cols.X2, y, cols.W2, _rowHeight),
                    _theme.PhosphorReadableMuted, RowTextFlags);
                TextRenderer.DrawText(g, row.Item.Version, _theme.SmallMonoFont, new Rectangle(cols.X3, y, cols.W3, _rowHeight),
                    _theme.BrassBright, RowTextFlags);
                TextRenderer.DrawText(g, row.StatusText, _theme.SmallMonoFont, new Rectangle(cols.X4, y, cols.W4, _rowHeight),
                    row.StatusColor, RowTextFlags);

                using var div = new Pen(Color.FromArgb(65, _theme.PhosphorDim), 1f);
                g.DrawLine(div, 1, y + _rowHeight - 1, contentW, y + _rowHeight - 1);
            }
        }
    }
}
