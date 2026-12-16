using SistemKontrolMerkezi.Models;
using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

/// <summary>
/// Sağ Ana Alan — Kurulum > Winget Kataloğu:
/// Harici Data/apps.json kataloğunu 4 sütunlu temalı logo kartlarında sunar;
/// kurulu durum taraması (winget list), özel kurulum klasörü (--location), kurulum,
/// resmi GitHub doğrudan indirimi (System32\curl.exe) ve onaylı kaldırma (winget uninstall)
/// işlemlerini merkezi TaskQueueService'e ekler.
/// </summary>
public sealed class WingetAppsPanel : UserControl
{
    private readonly CogitatorTheme _theme;
    private readonly IWingetService _wingetService;
    private readonly ITaskQueueService _taskQueue;
    private readonly IMaintenanceService? _maintenanceService;
    private readonly CancellationTokenSource _installerVerificationLifetime = new();

    // Üst çubuk
    private readonly TextBox _searchBox;
    private readonly CogitatorButton _fullWingetButton;
    private readonly CogitatorButton _scanInstalledButton;
    private readonly CogitatorButton _locationButton;
    private readonly CogitatorButton _resetLocationButton;
    private readonly CogitatorButton _reloadButton;

    // Görünüm kapları (Küratörlü Katalog / Tüm Winget Deposu)
    private readonly TableLayoutPanel _catalogRoot;
    private readonly WingetFullAccessView _fullAccessView;
    private static bool _fullWingetUnlocked;

    // Orta içerik (Katalog)
    private readonly CogitatorAppCardGrid _cardGrid;

    // Alt eylem çubuğu
    private readonly CogitatorButton _selectAllButton;
    private readonly CogitatorButton _clearSelectionButton;
    private readonly CogitatorButton _enqueueButton;
    private readonly CogitatorButton _uninstallSelectedButton;

    private readonly HoverToolTip _toolTip;

    // Katalog durumu
    private List<WingetAppItem> _allApps = [];
    private readonly HashSet<string> _selectedIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _installedIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (WingetInstallState State, string Detail)> _appStates = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (string Text, Color Color)> _customCardOverrides = new(StringComparer.OrdinalIgnoreCase);

    private string? _customInstallDirectory;
    private bool _isScanningInstalled;
    private bool _initialLoaded;

    public event Action<string>? StatusMessageChanged;

    public WingetAppsPanel(
        CogitatorTheme theme,
        IWingetService wingetService,
        ITaskQueueService taskQueue,
        IMaintenanceService? maintenanceService = null)
    {
        _theme = theme;
        _toolTip = new HoverToolTip(theme);
        _wingetService = wingetService;
        _taskQueue = taskQueue;
        _maintenanceService = maintenanceService;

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
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, barHeight + 5)); // Arama + Katalog Araçları
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));           // 4 sütunlu ikon kart panosu
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, barHeight + 2)); // Seçim ve Sıraya Ekle / Kaldır çubuğu

        // --- Satır 0: Arama + Tüm Winget + Kurulu + Konum + Yenile ---
        var topBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            ColumnCount = 7,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 5)
        };
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));      // Ara:
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f)); // Arama kutusu
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));      // Tüm Winget
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));      // Kurulu
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));      // Konum
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));      // ×
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));      // Yenile
        topBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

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
        }, 0, 0);

        int searchTopPad = Math.Max(3, (barHeight - _theme.BodyFont.Height) / 2);
        var searchFrame = new CogitatorCrtPanel(_theme, enableVignette: false, borderColor: _theme.PhosphorSecondary)
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            MinimumSize = new Size(84, barHeight),
            BackColor = _theme.InputSurface,
            Padding = new Padding(7, searchTopPad, 7, 2),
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
        _searchBox.TextChanged += (_, _) =>
        {
            PopulateCardGrid();
            UpdateSelectionControls();
        };
        searchFrame.Controls.Add(_searchBox);
        topBar.Controls.Add(searchFrame, 1, 0);

        _fullWingetButton = new CogitatorButton(_theme, L.T("Tüm Winget", "All Winget"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            BorderColorOverride = _theme.AmberAlert,
            Margin = new Padding(0, 0, 4, 0)
        };
        _fullWingetButton.Click += (_, _) => OpenFullWingetAccess();
        _toolTip.SetToolTip(_fullWingetButton, L.T("Onay sonrası seçili katalog dışındaki tüm Winget deposunda arama ve kurulum açar", "Opens search & install across the full Winget repository after a warning confirmation"));
        topBar.Controls.Add(_fullWingetButton, 2, 0);

        _scanInstalledButton = new CogitatorButton(_theme, L.T("Kurulu", "Installed"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            BorderColorOverride = _theme.BrassBright,
            Margin = new Padding(0, 0, 4, 0)
        };
        _scanInstalledButton.Click += async (_, _) => await ScanInstalledAppsAsync();
        _toolTip.SetToolTip(_scanInstalledButton, L.T("Sistemde kurulu Winget uygulamalarını tarayıp kartlarda 'Kurulu' olarak işaretler", "Scans installed Winget apps and marks them on cards"));
        topBar.Controls.Add(_scanInstalledButton, 3, 0);

        _locationButton = new CogitatorButton(_theme, L.T("Konum", "Folder"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            Margin = new Padding(0, 0, 4, 0)
        };
        _locationButton.Click += (_, _) => BrowseInstallDirectory();
        _toolTip.SetToolTip(_locationButton, L.T("Kurulum yeri: Windows standart konumu (değiştirmek için tıklayın)", "Install folder: Windows default (click to change)"));
        topBar.Controls.Add(_locationButton, 4, 0);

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
        topBar.Controls.Add(_resetLocationButton, 5, 0);

        _reloadButton = new CogitatorButton(_theme, L.T("Yenile", "Reload"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            Margin = Padding.Empty
        };
        _toolTip.SetToolTip(_reloadButton, L.T("apps.json kataloğunu ve özel simgeleri yeniden yükle", "Reload apps.json catalog and custom icons"));
        topBar.Controls.Add(_reloadButton, 6, 0);

        // --- Satır 1: Katalog İkon Kart Panosu ---
        _cardGrid = new CogitatorAppCardGrid(_theme)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 5)
        };
        _cardGrid.CardCheckToggled += OnCardCheckToggled;
        _reloadButton.Click += async (_, _) =>
        {
            _cardGrid.ReloadIcons();
            await LoadCatalogAsync();
        };

        // --- Satır 2: Alt Eylem Çubuğu ---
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

        _selectAllButton = new CogitatorButton(_theme, L.T("Tümünü Seç", "Select All"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            Margin = new Padding(0, 0, 4, 0)
        };
        _selectAllButton.Click += (_, _) => SetVisibleItemsChecked(true);

        _clearSelectionButton = new CogitatorButton(_theme, L.T("Temizle", "Clear"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            Margin = new Padding(0, 0, 6, 0)
        };
        _clearSelectionButton.Click += (_, _) => ClearAllSelections();

        _enqueueButton = new CogitatorButton(_theme, L.T("Seçilenleri Sıraya Ekle / Kur (0)", "Queue / Install Selected (0)"))
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            IsActiveHighlight = true,
            IsPrimaryAction = true,
            Enabled = false,
            Margin = new Padding(0, 0, 6, 0)
        };
        _enqueueButton.Click += (_, _) => EnqueueSelectedApps();

        _uninstallSelectedButton = new CogitatorButton(_theme, L.T("Seçilenleri Kaldır (0)", "Uninstall Selected (0)"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            BorderColorOverride = _theme.CrimsonAlert,
            HoverFillOverride = _theme.CrimsonAlert,
            HoverTextOverride = Color.White,
            ForeColor = _theme.CrimsonBright,
            Enabled = false,
            Margin = Padding.Empty
        };
        _uninstallSelectedButton.Click += (_, _) => EnqueueSelectedUninstalls();
        _toolTip.SetToolTip(_uninstallSelectedButton, L.T("İşaretli uygulamaları onay aldıktan sonra winget uninstall ile sessizce kaldırır", "Silently uninstalls selected apps via winget after confirmation"));

        actionRow.Controls.Add(_selectAllButton, 0, 0);
        actionRow.Controls.Add(_clearSelectionButton, 1, 0);
        actionRow.Controls.Add(_enqueueButton, 2, 0);
        actionRow.Controls.Add(_uninstallSelectedButton, 3, 0);

        root.Controls.Add(topBar, 0, 0);
        root.Controls.Add(_cardGrid, 0, 1);
        root.Controls.Add(actionRow, 0, 2);

        _catalogRoot = root;
        _fullAccessView = new WingetFullAccessView(
            _theme,
            _wingetService,
            _taskQueue,
            id => _allApps.FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase))?.SupportsCustomLocation)
        {
            Dock = DockStyle.Fill,
            Visible = false
        };
        _fullAccessView.BackToCatalogRequested += () =>
        {
            _fullAccessView.Visible = false;
            _catalogRoot.Visible = true;
        };
        _fullAccessView.CustomInstallDirectoryChanged += SyncCustomInstallDirectoryFromFullAccess;
        _fullAccessView.StatusMessageChanged += msg => StatusMessageChanged?.Invoke(msg);

        Controls.Add(_catalogRoot);
        Controls.Add(_fullAccessView);

        HandleCreated += async (_, _) =>
        {
            if (_initialLoaded)
            {
                return;
            }
            _initialLoaded = true;
            await LoadCatalogAsync();
        };
    }

    private void OpenFullWingetAccess()
    {
        if (!_fullWingetUnlocked)
        {
            if (!WingetFullAccessWarningDialog.Confirm(this, _theme))
            {
                return;
            }

            _fullWingetUnlocked = true;
            _taskQueue.PublishLog(L.T(
                "[Winget] Tüm Winget deposuna erişim kullanıcı onayı ile açıldı (--exact --source winget).",
                "[Winget] Full Winget repository access unlocked by user confirmation (--exact --source winget)."));
        }

        _catalogRoot.Visible = false;
        _fullAccessView.SetCustomInstallDirectory(_customInstallDirectory);
        _fullAccessView.Visible = true;
        _fullAccessView.BringToFront();
        _fullAccessView.FocusQueryBox();
    }

    private void BrowseInstallDirectory()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = L.T(
                "Uygulamaların kurulacağı ana klasörü seçin (her uygulama için içine ayrı klasör açılır):",
                "Choose the base folder for installations (each app gets its own subfolder):"),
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

        ApplyCustomInstallDirectory(validDir, syncFullAccess: true, publishLog: true);
    }

    private void ResetInstallDirectory()
    {
        if (_customInstallDirectory is null)
        {
            return;
        }

        ApplyCustomInstallDirectory(null, syncFullAccess: true, publishLog: true);
    }

    private void SyncCustomInstallDirectoryFromFullAccess(string? validatedDir)
    {
        if (string.Equals(_customInstallDirectory, validatedDir, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        ApplyCustomInstallDirectory(validatedDir, syncFullAccess: false, publishLog: false);
    }

    private void ApplyCustomInstallDirectory(string? validDir, bool syncFullAccess, bool publishLog)
    {
        _customInstallDirectory = validDir;
        if (string.IsNullOrWhiteSpace(validDir))
        {
            _locationButton.ButtonText = L.T("Konum", "Folder");
            _locationButton.BorderColorOverride = null;
            _toolTip.SetToolTip(_locationButton, L.T("Kurulum yeri: Windows standart konumu (değiştirmek için tıklayın)", "Install folder: Windows default (click to change)"));
            _resetLocationButton.Visible = false;

            RefreshIdleLocationSubtitles();
            if (publishLog)
            {
                _taskQueue.PublishLog(L.T("[Winget] Kurulum yeri Windows varsayılan konumuna sıfırlandı.", "[Winget] Install folder reset to Windows default."));
                StatusMessageChanged?.Invoke(L.T("Kurulum yeri varsayılan konuma döndürüldü.", "Install folder reset to default."));
            }
        }
        else
        {
            string displayTarget = $@"{validDir}\{L.T("<UygulamaAdı>", "<AppName>")}";
            _locationButton.ButtonText = L.T($"Konum: {CompactFolderLabel(validDir)}", $"Dir: {CompactFolderLabel(validDir)}");
            _locationButton.BorderColorOverride = _theme.BrassBright;
            _toolTip.SetToolTip(_locationButton, L.T(
                $"Kurulum yeri: {displayTarget} (sabit konumlu istisnalar standart yerine kurulur)",
                $"Install folder: {displayTarget} (fixed-path installers still use default)"));
            _resetLocationButton.Visible = true;

            RefreshIdleLocationSubtitles();
            if (publishLog)
            {
                _taskQueue.PublishLog(L.T(
                    $"[Winget] Kurulum yeri seçildi: {displayTarget} (sabit konumlu istisnalar standart yerine kurulur).",
                    $"[Winget] Install folder set: {displayTarget} (fixed-path installers use default)."));
                StatusMessageChanged?.Invoke(L.T($"Kurulum yeri ayarlandı: {validDir}", $"Install folder set: {validDir}"));
            }
        }

        if (syncFullAccess)
        {
            _fullAccessView.SetCustomInstallDirectory(_customInstallDirectory);
        }
    }

    internal static string CompactFolderLabel(string path)
    {
        if (path.Length <= 11)
        {
            return path;
        }

        string root = Path.GetPathRoot(path) ?? string.Empty;
        string leaf = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (string.IsNullOrEmpty(leaf))
        {
            return path.Length <= 14 ? path : path[..11] + "...";
        }

        string compact = $@"{root}..\{leaf}";
        return compact.Length <= 14 ? compact : compact[..11] + "...";
    }

    private void RefreshIdleLocationSubtitles()
    {
        foreach (var card in _cardGrid.Items)
        {
            if (_customCardOverrides.ContainsKey(card.App.Id))
            {
                continue;
            }

            var (state, detail) = _appStates.TryGetValue(card.App.Id, out var existing)
                ? existing
                : (WingetInstallState.Idle, string.Empty);

            if (state == WingetInstallState.Idle)
            {
                _cardGrid.UpdateCardSubtitle(
                    card.App.Id,
                    FormatCardSubtitle(card.App, card.IsValid, state, detail),
                    GetCardSubtitleColor(card.App, card.IsValid, state));
            }
        }
    }

    private async Task LoadCatalogAsync()
    {
        if (IsDisposed)
        {
            return;
        }

        _reloadButton.Enabled = false;
        StatusMessageChanged?.Invoke(L.T("apps.json okunuyor...", "Reading apps.json..."));

        try
        {
            var loaded = await _wingetService.LoadAppsAsync();
            if (IsDisposed)
            {
                return;
            }

            _allApps = loaded.ToList();
            _selectedIds.IntersectWith(_allApps.Where(a => WingetService.IsValidPackageId(a.Id)).Select(a => a.Id));

            int invalidCount = 0;
            foreach (var app in _allApps)
            {
                if (!WingetService.IsValidPackageId(app.Id))
                {
                    invalidCount++;
                    _appStates[app.Id] = (WingetInstallState.Failed, L.T("Güvenlik reddi", "Blocked"));
                    _taskQueue.PublishLog(L.T($"[GÜVENLİK UYARISI] apps.json içinde geçersiz paket kimliği engellendi: '{app.Id}'", $"[SECURITY WARNING] Blocked invalid package ID in apps.json: '{app.Id}'"));
                }
            }

            PopulateCardGrid();
            UpdateSelectionControls();

            _taskQueue.PublishLog(L.T(
                $"[Winget] Katalog yüklendi ({_allApps.Count} uygulama, SHA-256 ve resmi winget kaynağı kilitli): {_wingetService.CatalogFilePath}",
                $"[Winget] Catalog loaded ({_allApps.Count} apps, SHA-256 and official winget source locked): {_wingetService.CatalogFilePath}"));
            StatusMessageChanged?.Invoke(invalidCount == 0
                ? L.T($"{_allApps.Count} uygulama yüklendi (SHA-256 ve resmi winget kaynağı kilitli).", $"Loaded {_allApps.Count} apps (SHA-256 & official winget source locked).")
                : L.T($"{_allApps.Count} uygulama yüklendi ({invalidCount} geçersiz ID engellendi).", $"Loaded {_allApps.Count} apps ({invalidCount} invalid ID(s) blocked)."));
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _allApps.Clear();
                PopulateCardGrid();
                UpdateSelectionControls();
                _taskQueue.PublishLog(L.T($"[Hata] apps.json okunamadı: {ex.Message}", $"[Error] Could not read apps.json: {ex.Message}"));
                StatusMessageChanged?.Invoke(L.T($"apps.json okunamadı: {ex.Message}", $"Could not read apps.json: {ex.Message}"));
            }
        }
        finally
        {
            if (!IsDisposed)
            {
                _reloadButton.Enabled = true;
            }
        }
    }

    private async Task ScanInstalledAppsAsync()
    {
        if (_isScanningInstalled || IsDisposed)
        {
            return;
        }

        _isScanningInstalled = true;
        _scanInstalledButton.Enabled = false;
        _scanInstalledButton.ButtonText = L.T("Taranıyor...", "Scanning...");
        _taskQueue.PublishLog(L.T("[Winget] Sistemde kurulu paketler taranıyor (winget list --source winget)...", "[Winget] Scanning installed packages (winget list --source winget)..."));
        StatusMessageChanged?.Invoke(L.T("Kurulu Winget uygulamaları taranıyor...", "Scanning installed Winget apps..."));

        try
        {
            var installed = await _wingetService.GetInstalledPackageIdsAsync();
            if (IsDisposed)
            {
                return;
            }

            _installedIds.Clear();
            foreach (string id in installed)
            {
                _installedIds.Add(id);
            }

            // Eski kaldırma geçici etiketlerini temizle ve kartları yenile
            foreach (string id in _installedIds)
            {
                _customCardOverrides.Remove(id);
            }

            int catalogMatches = _allApps.Count(a => _installedIds.Contains(a.Id));
            PopulateCardGrid();

            _taskQueue.PublishLog(L.T(
                $"[Winget] Kurulu tarama tamamlandı: katalogdaki {catalogMatches}/{_allApps.Count} uygulama sistemde kurulu.",
                $"[Winget] Installed scan complete: {catalogMatches}/{_allApps.Count} catalog app(s) installed."));
            StatusMessageChanged?.Invoke(L.T(
                $"Kurulu tarama tamamlandı: katalogdaki {catalogMatches}/{_allApps.Count} uygulama kurulu.",
                $"Installed scan complete: {catalogMatches}/{_allApps.Count} catalog app(s) installed."));
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _taskQueue.PublishLog(L.T($"[Hata] Kurulu uygulama taraması başarısız: {ex.Message}", $"[Error] Installed app scan failed: {ex.Message}"));
                StatusMessageChanged?.Invoke(L.T($"Kurulu tarama hatası: {ex.Message}", $"Installed scan error: {ex.Message}"));
            }
        }
        finally
        {
            if (!IsDisposed)
            {
                _isScanningInstalled = false;
                _scanInstalledButton.Enabled = true;
                _scanInstalledButton.ButtonText = L.T("Kurulu", "Installed");
            }
        }
    }

    private void PopulateCardGrid()
    {
        string query = _searchBox.Text.Trim();

        var filtered = _allApps.Where(app =>
            string.IsNullOrEmpty(query)
            || app.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)
            || app.Id.Contains(query, StringComparison.CurrentCultureIgnoreCase)
            || app.Category.Contains(query, StringComparison.CurrentCultureIgnoreCase)
            || app.Description.Contains(query, StringComparison.CurrentCultureIgnoreCase));

        var cards = new List<CogitatorAppCardItem>();
        foreach (var app in filtered)
        {
            bool isValid = WingetService.IsValidPackageId(app.Id);
            var (state, detail) = _appStates.TryGetValue(app.Id, out var existing)
                ? existing
                : (WingetInstallState.Idle, string.Empty);

            bool isInstalled = _installedIds.Contains(app.Id);
            string installedNote = isInstalled ? L.T("\nDurum: Sistemde kurulu", "\nStatus: Installed on this PC") : string.Empty;
            string tooltip = !isValid
                ? L.T($"[Güvenlik Engeli] Geçersiz paket kimliği: {app.Id}", $"[Security Block] Invalid package ID: {app.Id}")
                : app.IsDirectDownload
                    ? L.T($"{app.Name}\n{app.Description}\nKaynak: Resmi GitHub sürümü (System32\\curl.exe → İndirilenler)", $"{app.Name}\n{app.Description}\nSource: Official GitHub release (System32\\curl.exe → Downloads)")
                    : (app.SupportsCustomLocation
                        ? $"{app.Name} [{app.Id}]\n{app.Description}{installedNote}"
                        : L.T($"{app.Name} [{app.Id}]\n{app.Description}{installedNote}\nNot: Yükleyicisi sabit kurulum konumu kullanır.", $"{app.Name} [{app.Id}]\n{app.Description}{installedNote}\nNote: Installer uses a fixed install path."));

            string subtitle;
            Color subtitleColor;
            if (_customCardOverrides.TryGetValue(app.Id, out var customOverride))
            {
                subtitle = customOverride.Text;
                subtitleColor = customOverride.Color;
            }
            else
            {
                subtitle = FormatCardSubtitle(app, isValid, state, detail);
                subtitleColor = GetCardSubtitleColor(app, isValid, state);
            }

            cards.Add(new CogitatorAppCardItem(
                app,
                isValid,
                isChecked: isValid && _selectedIds.Contains(app.Id),
                subtitleText: subtitle,
                subtitleColor: subtitleColor,
                tooltipText: tooltip));
        }

        _cardGrid.SetItems(cards);
    }

    private void OnCardCheckToggled(WingetAppItem app, bool isChecked)
    {
        if (!WingetService.IsValidPackageId(app.Id))
        {
            StatusMessageChanged?.Invoke(L.T($"Güvenlik: '{app.Id}' geçersiz kimlik olduğu için seçilemez.", $"Security: '{app.Id}' cannot be selected due to invalid ID."));
            return;
        }

        if (isChecked)
        {
            _selectedIds.Add(app.Id);
        }
        else
        {
            _selectedIds.Remove(app.Id);
        }

        UpdateSelectionControls();
    }

    private void SetVisibleItemsChecked(bool isChecked)
    {
        _cardGrid.SetAllVisibleChecked(isChecked);
        foreach (var card in _cardGrid.Items)
        {
            if (isChecked && card.IsValid)
            {
                _selectedIds.Add(card.App.Id);
            }
            else
            {
                _selectedIds.Remove(card.App.Id);
            }
        }

        UpdateSelectionControls();
    }

    private void ClearAllSelections()
    {
        _selectedIds.Clear();
        _cardGrid.SetAllVisibleChecked(false);
        UpdateSelectionControls();
    }

    private void EnqueueSelectedApps()
    {
        if (_selectedIds.Count == 0)
        {
            return;
        }

        var selectedApps = _allApps.Where(a => _selectedIds.Contains(a.Id)).ToList();
        if (selectedApps.Count == 0)
        {
            return;
        }

        string? activeCustomBaseDir = _customInstallDirectory;
        if (!string.IsNullOrWhiteSpace(activeCustomBaseDir)
            && !WingetService.TryValidateBaseInstallDirectory(activeCustomBaseDir, out activeCustomBaseDir, out string dirError))
        {
            MessageBox.Show(
                this,
                dirError,
                L.T("Geçersiz Kurulum Klasörü", "Invalid Install Folder"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        int added = 0;
        int duplicates = 0;

        foreach (var app in selectedApps)
        {
            var capturedApp = app;

            if (capturedApp.IsDirectDownload)
            {
                if (_maintenanceService is null)
                {
                    _taskQueue.PublishLog(L.T($"[Hata] {capturedApp.Name} için doğrudan indirme servisi hazır değil.", $"[Error] Direct download service unavailable for {capturedApp.Name}."));
                    continue;
                }

                string notice = !L.IsEnglish && !string.IsNullOrWhiteSpace(capturedApp.ShortNotice)
                    ? capturedApp.ShortNotice
                    : L.T(
                        $"{capturedApp.Name} resmi GitHub sayfasından curl ile İndirilenler klasörüne indirilecek. Devam edilsin mi?",
                        $"{capturedApp.Name} will be downloaded from its official GitHub release into your Downloads folder via curl.exe (no silent auto-install). Continue?");

                var confirm = MessageBox.Show(
                    this,
                    notice,
                    capturedApp.Name,
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information,
                    MessageBoxDefaultButton.Button1);

                if (confirm != DialogResult.Yes)
                {
                    continue;
                }

                var directEnqueue = _taskQueue.Enqueue(new QueueJobRequest
                {
                    DedupeKey = $"direct-download:{capturedApp.Id}",
                    DisplayName = $"{capturedApp.Name} (curl)",
                    JobType = QueueJobType.WingetInstall,
                    ExecuteAsync = async (onLog, onProgress, ct) =>
                    {
                        var dl = await _maintenanceService.DownloadDirectReleaseAsync(
                            capturedApp,
                            onOutputLine: onLog,
                            onProgressLine: onProgress,
                            cancellationToken: ct).ConfigureAwait(false);

                        if (dl.Succeeded && !string.IsNullOrWhiteSpace(dl.DownloadedFilePath))
                        {
                            SetCustomCardStatusSafe(capturedApp.Id, L.T("İndirildi", "Downloaded"), _theme.PhosphorPrimary);
                            PromptAfterDirectDownloadSafe(capturedApp, dl);
                            return new QueueJobOutcome(true, dl.Summary);
                        }

                        SetCustomCardStatusSafe(capturedApp.Id, L.T("İndirme Hatası", "Download Error"), _theme.CrimsonBright);
                        return new QueueJobOutcome(false, dl.Summary);
                    },
                    OnStatusChanged = (status, _, _) =>
                    {
                        switch (status)
                        {
                            case QueueJobStatus.Queued:
                                SetCustomCardStatusSafe(capturedApp.Id, L.T("Sırada", "Queued"), _theme.AmberAlert);
                                break;
                            case QueueJobStatus.Running:
                                SetCustomCardStatusSafe(capturedApp.Id, L.T("İndiriliyor...", "Downloading..."), _theme.PhosphorPrimary);
                                break;
                            case QueueJobStatus.Cancelled:
                                SetCustomCardStatusSafe(capturedApp.Id, L.T("İptal Edildi", "Cancelled"), _theme.PhosphorReadableMuted);
                                break;
                            case QueueJobStatus.Failed:
                                SetCustomCardStatusSafe(capturedApp.Id, L.T("İndirme Hatası", "Download Error"), _theme.CrimsonBright);
                                break;
                        }
                    }
                });

                if (directEnqueue.WasEnqueued)
                {
                    added++;
                }
                else if (directEnqueue.Status == QueueEnqueueStatus.DuplicateRejected)
                {
                    duplicates++;
                }

                continue;
            }

            string? capturedBaseDir = activeCustomBaseDir;

            var enqueueResult = _taskQueue.Enqueue(new QueueJobRequest
            {
                DedupeKey = $"winget:{capturedApp.Id}",
                DisplayName = capturedApp.Name,
                JobType = QueueJobType.WingetInstall,
                ExecuteAsync = async (onLog, onProgress, ct) =>
                {
                    string scopeFlag = string.IsNullOrWhiteSpace(capturedApp.Scope) ? string.Empty : $" --scope {capturedApp.Scope}";
                    string locationFlag = !string.IsNullOrWhiteSpace(capturedBaseDir) && capturedApp.SupportsCustomLocation
                        ? $" --location \"{WingetService.BuildAppSubdirectoryPath(capturedBaseDir, capturedApp)}\""
                        : string.Empty;

                    onLog($"    winget install --id {capturedApp.Id} --exact --source winget --silent --disable-interactivity --accept-package-agreements --accept-source-agreements{scopeFlag}{locationFlag}");

                    var result = await _wingetService.InstallAppAsync(
                        capturedApp,
                        customBaseDirectory: capturedBaseDir,
                        onOutputLine: line => onLog($"    {line}"),
                        onProgressLine: onProgress,
                        cancellationToken: ct).ConfigureAwait(false);

                    bool ok = result.FinalState is WingetInstallState.Installed
                        or WingetInstallState.InstalledRebootRequired
                        or WingetInstallState.AlreadyInstalled;

                    UpdateAppStateSafe(capturedApp.Id, result.FinalState, result.Summary, markInstalled: ok);

                    return new QueueJobOutcome(
                        ok,
                        FormatStateText(result.FinalState, result.Summary),
                        RebootRequired: result.RebootRequired);
                },
                OnStatusChanged = (status, detail, reboot) =>
                {
                    if (status == QueueJobStatus.Queued)
                    {
                        UpdateAppStateSafe(capturedApp.Id, WingetInstallState.Queued, "Sırada");
                    }
                    else if (status == QueueJobStatus.Running)
                    {
                        UpdateAppStateSafe(capturedApp.Id, WingetInstallState.Installing, L.T("Kuruluyor...", "Installing..."));
                    }
                    else if (status == QueueJobStatus.Cancelled)
                    {
                        UpdateAppStateSafe(capturedApp.Id, WingetInstallState.Cancelled, detail);
                    }
                    else if (status == QueueJobStatus.Failed)
                    {
                        UpdateAppStateSafe(capturedApp.Id, WingetInstallState.Failed, detail);
                    }
                    else if (status == QueueJobStatus.Completed && reboot)
                    {
                        UpdateAppStateSafe(capturedApp.Id, WingetInstallState.InstalledRebootRequired, detail, markInstalled: true);
                    }
                }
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

        ClearAllSelections();
        if (added == 0 && duplicates == 0)
        {
            StatusMessageChanged?.Invoke(L.T("Sıraya yeni işlem eklenmedi.", "No new jobs queued."));
        }
        else
        {
            StatusMessageChanged?.Invoke(duplicates > 0
                ? L.T($"{added} işlem sıraya eklendi ({duplicates} zaten sıradaydı).", $"Queued {added} job(s) ({duplicates} already queued).")
                : L.T($"{added} işlem merkezi sıraya eklendi.", $"Queued {added} job(s)."));
        }
    }

    private void EnqueueSelectedUninstalls()
    {
        if (_selectedIds.Count == 0)
        {
            return;
        }

        var selectedApps = _allApps.Where(a => _selectedIds.Contains(a.Id) && !a.IsDirectDownload).ToList();
        if (selectedApps.Count == 0)
        {
            StatusMessageChanged?.Invoke(L.T(
                "Doğrudan indirilen araçlar Winget ile kaldırılamaz; Bakım > Program Kaldır'ı kullanabilirsiniz.",
                "Direct-download tools cannot be uninstalled via Winget; use Maintenance > Programs & Features."));
            return;
        }

        var previewLines = selectedApps.Take(8).Select(a => $"• {a.Name} ({a.Id})").ToList();
        if (selectedApps.Count > 8)
        {
            previewLines.Add(L.T($"• ... ve {selectedApps.Count - 8} uygulama daha", $"• ... and {selectedApps.Count - 8} more app(s)"));
        }

        var confirm = MessageBox.Show(
            this,
            L.T(
                $"Seçili {selectedApps.Count} uygulama sistemden winget uninstall ile sessizce kaldırılacak:\n\n" +
                string.Join('\n', previewLines) +
                "\n\nDevam etmek istiyor musunuz?",
                $"{selectedApps.Count} selected app(s) will be silently uninstalled via winget:\n\n" +
                string.Join('\n', previewLines) +
                "\n\nDo you want to continue?"),
            L.T("Uygulama Kaldırma Onayı", "Confirm Uninstall"),
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2);

        if (confirm != DialogResult.Yes)
        {
            return;
        }

        int added = 0;
        int duplicates = 0;

        foreach (var app in selectedApps)
        {
            var capturedApp = app;
            var enqueueResult = _taskQueue.Enqueue(new QueueJobRequest
            {
                DedupeKey = $"winget-uninstall:{capturedApp.Id}",
                DisplayName = L.T($"{capturedApp.Name} (Kaldır)", $"{capturedApp.Name} (Uninstall)"),
                JobType = QueueJobType.WingetUninstall,
                ExecuteAsync = async (onLog, onProgress, ct) =>
                {
                    var outcome = await _wingetService.UninstallAppAsync(
                        capturedApp,
                        onOutputLine: onLog,
                        onProgressLine: onProgress,
                        cancellationToken: ct).ConfigureAwait(false);

                    if (outcome.Succeeded)
                    {
                        MarkUninstalledSafe(capturedApp.Id);
                    }
                    else
                    {
                        SetCustomCardStatusSafe(capturedApp.Id, L.T("Kaldırma Hatası", "Uninstall Error"), _theme.CrimsonBright);
                    }

                    return outcome;
                },
                OnStatusChanged = (status, detail, _) =>
                {
                    switch (status)
                    {
                        case QueueJobStatus.Queued:
                            SetCustomCardStatusSafe(capturedApp.Id, L.T("Kaldırma Sırada", "Uninstall Queued"), _theme.AmberAlert);
                            break;
                        case QueueJobStatus.Running:
                            SetCustomCardStatusSafe(capturedApp.Id, L.T("Kaldırılıyor...", "Uninstalling..."), _theme.AmberAlert);
                            break;
                        case QueueJobStatus.Cancelled:
                            SetCustomCardStatusSafe(capturedApp.Id, L.T("İptal Edildi", "Cancelled"), _theme.PhosphorReadableMuted);
                            break;
                        case QueueJobStatus.Failed:
                            SetCustomCardStatusSafe(capturedApp.Id, L.T("Kaldırma Hatası", "Uninstall Error"), _theme.CrimsonBright);
                            break;
                    }
                }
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

        ClearAllSelections();
        StatusMessageChanged?.Invoke(duplicates > 0
            ? L.T($"{added} kaldırma görevi sıraya eklendi ({duplicates} zaten sıradaydı).", $"Queued {added} uninstall job(s) ({duplicates} already queued).")
            : L.T($"{added} uygulama kaldırma görevi merkezi sıraya eklendi.", $"Queued {added} uninstall job(s)."));
    }

    private void UpdateAppStateSafe(string appId, WingetInstallState state, string detail, bool markInstalled = false)
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(() => UpdateAppStateSafe(appId, state, detail, markInstalled));
            }
            catch
            {
                // Form kapanıyorsa sessizce geçilir.
            }
            return;
        }

        _customCardOverrides.Remove(appId);
        if (markInstalled)
        {
            _installedIds.Add(appId);
        }

        _appStates[appId] = (state, detail);
        var app = _allApps.FirstOrDefault(a => string.Equals(a.Id, appId, StringComparison.OrdinalIgnoreCase));
        if (app is not null)
        {
            bool isValid = WingetService.IsValidPackageId(app.Id);
            _cardGrid.UpdateCardSubtitle(
                appId,
                FormatCardSubtitle(app, isValid, state, detail),
                GetCardSubtitleColor(app, isValid, state));
        }
    }

    private void MarkUninstalledSafe(string appId)
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(() => MarkUninstalledSafe(appId));
            }
            catch
            {
                // Form kapanıyorsa sessizce geçilir.
            }
            return;
        }

        _installedIds.Remove(appId);
        _appStates[appId] = (WingetInstallState.Idle, string.Empty);
        string uninstalledText = L.T("Kaldırıldı", "Uninstalled");
        _customCardOverrides[appId] = (uninstalledText, _theme.AmberAlert);
        _cardGrid.UpdateCardSubtitle(appId, uninstalledText, _theme.AmberAlert);
    }

    private void SetCustomCardStatusSafe(string appId, string text, Color color)
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(() => SetCustomCardStatusSafe(appId, text, color));
            }
            catch
            {
                // Form kapanıyorsa sessizce geçilir.
            }
            return;
        }

        _customCardOverrides[appId] = (text, color);
        _cardGrid.UpdateCardSubtitle(appId, text, color);
    }

    private async void PromptAfterDirectDownloadSafe(WingetAppItem app, DirectDownloadResult download)
    {
        if (IsDisposed || Disposing || _maintenanceService is null || download.DownloadedFilePath is not { } downloadedFilePath)
        {
            return;
        }

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(() => PromptAfterDirectDownloadSafe(app, download));
            }
            catch
            {
                // Form kapanıyorsa sessizce geçilir.
            }
            return;
        }

        string fileName = Path.GetFileName(downloadedFilePath);
        var answer = MessageBox.Show(
            this,
            L.T(
                $"{app.Name} İndirilenler klasörüne indirildi:\n{fileName}\n\nKurulum sihirbazı şimdi açılsın mı?\n(Hayır seçilirse İndirilenler klasörü açılır.)",
                $"{app.Name} has been downloaded to Downloads:\n{fileName}\n\nOpen the setup wizard now?\n(Selecting No opens the Downloads folder.)"),
            L.T("İndirme Tamamlandı", "Download Complete"),
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Information,
            MessageBoxDefaultButton.Button1);

        if (IsDisposed || Disposing)
        {
            return;
        }

        if (answer == DialogResult.Yes)
        {
            var result = await _maintenanceService.LaunchInteractiveInstallerAsync(
                downloadedFilePath, download.Sha256 ?? string.Empty, _installerVerificationLifetime.Token);
            if (IsDisposed || Disposing)
            {
                return;
            }

            string prefix = result.Succeeded ? L.T("[İndirme]", "[Download]") : L.T("[Hata]", "[Error]");
            _taskQueue.PublishLog($"{prefix} {app.Name}: {result.Summary}");
            StatusMessageChanged?.Invoke($"{app.Name}: {result.Summary}");
        }
        else if (answer == DialogResult.No)
        {
            string message = _maintenanceService.OpenFileInExplorer(downloadedFilePath)
                ? L.T($"{app.Name} İndirilenler klasöründe gösterildi.", $"Revealed {app.Name} in Downloads.")
                : L.T($"{app.Name} İndirilenler klasöründe gösterilemedi.", $"Could not reveal {app.Name} in Downloads.");
            _taskQueue.PublishLog(message);
            StatusMessageChanged?.Invoke(message);
        }
    }

    private void UpdateSelectionControls()
    {
        int totalSelected = _selectedIds.Count;
        int visibleSelected = _cardGrid.VisibleCheckedCount;
        int uninstallableCount = _allApps.Count(a => _selectedIds.Contains(a.Id) && !a.IsDirectDownload);

        _enqueueButton.ButtonText = totalSelected > 0 && visibleSelected != totalSelected
            ? L.T($"Seçilenleri Sıraya Ekle / Kur ({totalSelected} / {visibleSelected} ekranda)", $"Queue / Install Selected ({totalSelected} / {visibleSelected} shown)")
            : L.T($"Seçilenleri Sıraya Ekle / Kur ({totalSelected})", $"Queue / Install Selected ({totalSelected})");
        _enqueueButton.Enabled = totalSelected > 0;

        _uninstallSelectedButton.ButtonText = L.T($"Seçilenleri Kaldır ({uninstallableCount})", $"Uninstall Selected ({uninstallableCount})");
        _uninstallSelectedButton.Enabled = uninstallableCount > 0;
    }

    private string FormatCardSubtitle(WingetAppItem app, bool isValid, WingetInstallState state, string detail)
    {
        if (!isValid)
        {
            return L.T("Güvenlik reddi", "Blocked");
        }

        if (state == WingetInstallState.Idle)
        {
            if (app.IsDirectDownload)
            {
                return "GitHub (curl)";
            }

            bool isInstalled = _installedIds.Contains(app.Id);
            bool hasCustomDir = !string.IsNullOrWhiteSpace(_customInstallDirectory);

            if (isInstalled && hasCustomDir)
            {
                return app.SupportsCustomLocation
                    ? L.T("Kurulu • Özel Klasör", "Installed • Custom Dir")
                    : L.T("Kurulu • Sabit Konum", "Installed • Fixed Path");
            }

            if (isInstalled)
            {
                return L.T("Kurulu", "Installed");
            }

            if (hasCustomDir)
            {
                return app.SupportsCustomLocation
                    ? L.T("Özel Klasör", "Custom Dir")
                    : L.T("Sabit Konum", "Fixed Path");
            }

            return string.Empty;
        }

        return FormatStateText(state, detail);
    }

    private Color GetCardSubtitleColor(WingetAppItem app, bool isValid, WingetInstallState state)
    {
        if (!isValid)
        {
            return _theme.CrimsonBright;
        }

        if (state == WingetInstallState.Idle)
        {
            if (app.IsDirectDownload)
            {
                return _theme.BrassBright;
            }

            if (_installedIds.Contains(app.Id))
            {
                return _theme.PhosphorSecondary;
            }

            if (!string.IsNullOrWhiteSpace(_customInstallDirectory))
            {
                return app.SupportsCustomLocation ? _theme.PhosphorPrimary : _theme.AmberAlert;
            }

            return _theme.PhosphorReadableMuted;
        }

        return state switch
        {
            WingetInstallState.Installing => _theme.PhosphorPrimary,
            WingetInstallState.Installed or WingetInstallState.AlreadyInstalled => _theme.PhosphorSecondary,
            WingetInstallState.InstalledRebootRequired => _theme.AmberAlert,
            WingetInstallState.Failed => _theme.CrimsonBright,
            WingetInstallState.Cancelled or WingetInstallState.Queued => _theme.AmberAlert,
            _ => _theme.PhosphorReadableMuted
        };
    }

    private static string FormatStateText(WingetInstallState state, string detail) => state switch
    {
        WingetInstallState.Idle => L.T("Hazır", "Ready"),
        WingetInstallState.Queued => L.T("Sırada...", "Queued..."),
        WingetInstallState.Installing => L.T("Kuruluyor...", "Installing..."),
        WingetInstallState.Installed => L.T("Kuruldu", "Installed"),
        WingetInstallState.InstalledRebootRequired => L.T("Kuruldu (Yen. Başlat)", "Installed (Restart)"),
        WingetInstallState.AlreadyInstalled => L.T("Zaten Kurulu", "Already Installed"),
        WingetInstallState.Cancelled => L.T("İptal Edildi", "Cancelled"),
        WingetInstallState.Failed => string.IsNullOrWhiteSpace(detail) ? L.T("Hata", "Error") : L.T($"Hata: {detail}", $"Error: {detail}"),
        _ => detail
    };

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            _installerVerificationLifetime.Cancel();
            _installerVerificationLifetime.Dispose();
            _toolTip.Dispose();
        }
        base.Dispose(disposing);
    }
}
