using SistemKontrolMerkezi.Models;
using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

/// <summary>
/// Sağ Ana Alan — Kurulum > Kurulu &amp; Yedekleme:
/// • Kurulu Modu: winget list --source winget ile bilgisayardaki tüm Winget uygulamalarını
///   tespit eder; arama, seçerek onaylı kaldırma ve resmi Winget 2.0 JSON yedekleme (Dışa Aktar) sunar.
/// • Yedekten Yükleme Modu: Daha önce dışa aktarılan (veya resmi winget export ile oluşturulan)
///   .json dosyasını güvenlik doğrulamasıyla okuyup seçilen uygulamaları merkezi kuyruktan kurar.
/// </summary>
public sealed class InstalledAppsPanel : UserControl
{
    private readonly CogitatorTheme _theme;
    private readonly IWingetService _wingetService;
    private readonly ITaskQueueService _taskQueue;

    private readonly CogitatorButton _scanButton;
    private readonly CogitatorButton _exportButton;
    private readonly CogitatorButton _importButton;
    private readonly TextBox _searchBox;
    private readonly Label _infoLabel;
    private readonly CogitatorInstalledAppList _appList;

    private readonly CogitatorButton _selectAllButton;
    private readonly CogitatorButton _clearButton;
    private readonly CogitatorButton _backToInstalledButton;
    private readonly CogitatorButton _installSelectedButton;
    private readonly CogitatorButton _uninstallSelectedButton;

    private readonly HoverToolTip _toolTip;

    private List<WingetInstalledAppItem> _installedItems = [];
    private List<WingetInstalledAppItem> _backupItems = [];
    private readonly HashSet<string> _installedIdSet = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _selectedIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (string Text, Color Color)> _liveStatuses = new(StringComparer.OrdinalIgnoreCase);

    private bool _isBackupMode;
    private string _loadedBackupFileName = string.Empty;
    private bool _isBusyScanning;

    public event Action<string>? StatusMessageChanged;
    public event Action<int>? InstalledCountChanged;

    public InstalledAppsPanel(CogitatorTheme theme, IWingetService wingetService, ITaskQueueService taskQueue)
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
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, barHeight + 5)); // Tara + Dışa Aktar + İçe Aktar + Ara
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));                // Bilgi şeridi
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));           // Özel çizimli uygulama listesi
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, barHeight + 2)); // Alt eylem çubuğu

        // Satır 0: Üst araç çubuğu
        var topBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            ColumnCount = 5,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 4)
        };
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));      // Kurulu Tara
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));      // Dışa Aktar
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));      // İçe Aktar
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));      // Ara:
        topBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f)); // Arama kutusu
        topBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        _scanButton = new CogitatorButton(_theme, L.T("Kuruluları Tara", "Scan Installed"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            BorderColorOverride = _theme.BrassBright,
            Margin = new Padding(0, 0, 4, 0)
        };
        _scanButton.Click += async (_, _) => await ScanInstalledAppsAsync();
        _toolTip.SetToolTip(_scanButton, L.T("winget list --source winget ile bilgisayarda kurulu tüm Winget uygulamalarını listeler", "Lists all Winget-managed apps installed on this PC"));
        topBar.Controls.Add(_scanButton, 0, 0);

        _exportButton = new CogitatorButton(_theme, L.T("Dışa Aktar", "Export"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            Enabled = false,
            Margin = new Padding(0, 0, 4, 0)
        };
        _exportButton.Click += async (_, _) => await ExportBackupAsync();
        _toolTip.SetToolTip(_exportButton, L.T("İşaretli uygulamaları (seçim yoksa tüm listeyi) format sonrası kurulum için resmi Winget JSON yedeğine kaydeder", "Exports checked apps (or all listed apps) to an official Winget JSON backup"));
        topBar.Controls.Add(_exportButton, 1, 0);

        _importButton = new CogitatorButton(_theme, L.T("İçe Aktar", "Import"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            Margin = new Padding(0, 0, 8, 0)
        };
        _importButton.Click += async (_, _) => await ImportBackupAsync();
        _toolTip.SetToolTip(_importButton, L.T("Yedek (.json) dosyasını açıp seçerek tek tıkla kurulum yapın", "Load a backup (.json) file and selectively install apps"));
        topBar.Controls.Add(_importButton, 2, 0);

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
        }, 3, 0);

        int searchTopPad = Math.Max(3, (barHeight - _theme.BodyFont.Height) / 2);
        var searchFrame = new CogitatorCrtPanel(_theme, enableVignette: false, borderColor: _theme.PhosphorSecondary)
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            MinimumSize = new Size(76, barHeight),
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
        _searchBox.TextChanged += (_, _) => RefreshListView();
        searchFrame.Controls.Add(_searchBox);
        topBar.Controls.Add(searchFrame, 4, 0);

        // Satır 1: Bilgi şeridi
        _infoLabel = new Label
        {
            Text = L.T(
                "Kurulu tüm Winget uygulamalarını tespit etmek için 'Kurulu Tara'ya tıklayın veya mevcut yedeği 'İçe Aktar' ile açın.",
                "Click 'Scan Installed' to detect all Winget apps on this PC, or click 'Import' to load a backup file."),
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

        // Satır 2: Özel çizimli liste
        _appList = new CogitatorInstalledAppList(_theme)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 5)
        };
        _appList.RowCheckToggled += OnRowCheckToggled;

        // Satır 3: Alt eylem çubuğu
        var actionRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            ColumnCount = 4,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));      // Tümü
        actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));      // Temizle
        actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));      // Kurulu Listeye Dön (yedek modunda)
        actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f)); // Ana aksiyon yuvası
        actionRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        _selectAllButton = new CogitatorButton(_theme, L.T("Tümü", "All"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            Margin = new Padding(0, 0, 4, 0)
        };
        _selectAllButton.Click += (_, _) => SetVisibleChecked(true);

        _clearButton = new CogitatorButton(_theme, L.T("Temizle", "Clear"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            Margin = new Padding(0, 0, 6, 0)
        };
        _clearButton.Click += (_, _) => SetVisibleChecked(false);

        _backToInstalledButton = new CogitatorButton(_theme, L.T("Kurulu Liste", "Installed List"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            Visible = false,
            Margin = new Padding(0, 0, 6, 0)
        };
        _backToInstalledButton.Click += (_, _) => SwitchToInstalledMode();

        var primaryActionHost = new Panel
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };

        _uninstallSelectedButton = new CogitatorButton(_theme, L.T("Seçilenleri Kaldır (0)", "Uninstall Selected (0)"))
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            BorderColorOverride = _theme.CrimsonAlert,
            HoverFillOverride = _theme.CrimsonAlert,
            HoverTextOverride = Color.White,
            ForeColor = _theme.CrimsonBright,
            Enabled = false,
            Margin = Padding.Empty
        };
        _uninstallSelectedButton.Click += (_, _) => EnqueueSelectedUninstalls();
        _toolTip.SetToolTip(_uninstallSelectedButton, L.T("İşaretli uygulamaları onay aldıktan sonra winget uninstall ile sessizce kaldırır", "Silently uninstalls selected apps via winget after confirmation"));

        _installSelectedButton = new CogitatorButton(_theme, L.T("Seçilenleri Sıraya Ekle / Kur (0)", "Queue / Install Selected (0)"))
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            IsActiveHighlight = true,
            Enabled = false,
            Visible = false,
            Margin = Padding.Empty
        };
        _installSelectedButton.Click += (_, _) => EnqueueSelectedBackupInstalls();

        primaryActionHost.Controls.Add(_uninstallSelectedButton);
        primaryActionHost.Controls.Add(_installSelectedButton);

        actionRow.Controls.Add(_selectAllButton, 0, 0);
        actionRow.Controls.Add(_clearButton, 1, 0);
        actionRow.Controls.Add(_backToInstalledButton, 2, 0);
        actionRow.Controls.Add(primaryActionHost, 3, 0);

        root.Controls.Add(topBar, 0, 0);
        root.Controls.Add(_infoLabel, 0, 1);
        root.Controls.Add(_appList, 0, 2);
        root.Controls.Add(actionRow, 0, 3);
        Controls.Add(root);
    }

    private async Task ScanInstalledAppsAsync()
    {
        if (_isBusyScanning || IsDisposed)
        {
            return;
        }

        SetBusy(true);
        _scanButton.ButtonText = L.T("Taranıyor...", "Scanning...");
        _infoLabel.ForeColor = _theme.AmberAlert;
        _infoLabel.Text = L.T("Sistemde kurulu tüm Winget uygulamaları taranıyor...", "Scanning all installed Winget apps on this PC...");
        _taskQueue.PublishLog(L.T("[Winget] Kurulu tüm uygulamalar taranıyor (winget list --source winget)...", "[Winget] Scanning all installed apps (winget list --source winget)..."));

        try
        {
            var found = await _wingetService.ScanInstalledAppsAsync();
            if (IsDisposed)
            {
                return;
            }

            _installedItems = found.ToList();
            _installedIdSet.Clear();
            foreach (var item in _installedItems)
            {
                _installedIdSet.Add(item.Id);
            }

            _isBackupMode = false;
            _selectedIds.Clear();
            _liveStatuses.Clear();
            ApplyModeUi();
            RefreshListView();
            InstalledCountChanged?.Invoke(_installedItems.Count);

            _infoLabel.ForeColor = found.Count > 0 ? _theme.PhosphorPrimary : _theme.PhosphorSecondary;
            _infoLabel.Text = found.Count > 0
                ? L.T(
                    $"{found.Count} kurulu Winget uygulaması bulundu. Seçip kaldırabilir veya 'Dışa Aktar' ile format öncesi yedekleyebilirsiniz.",
                    $"Found {found.Count} installed Winget app(s). Select to uninstall or click 'Export' to back up before a reinstall.")
                : L.T("Resmi winget kaynağından kurulu uygulama bulunamadı.", "No installed packages found from the official winget source.");

            _taskQueue.PublishLog(L.T($"[Winget] Kurulu tarama tamamlandı: {found.Count} Winget uygulaması tespit edildi.", $"[Winget] Installed scan complete: {found.Count} Winget app(s) detected."));
            StatusMessageChanged?.Invoke(L.T($"Kurulu tarama: {found.Count} Winget uygulaması tespit edildi.", $"Installed scan: {found.Count} Winget app(s) detected."));
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _infoLabel.ForeColor = _theme.CrimsonBright;
                _infoLabel.Text = L.T($"Kurulu tarama başarısız: {ex.Message}", $"Installed scan failed: {ex.Message}");
                _taskQueue.PublishLog(L.T($"[Hata] Kurulu uygulama taraması: {ex.Message}", $"[Error] Installed app scan: {ex.Message}"));
                StatusMessageChanged?.Invoke(L.T($"Kurulu tarama başarısız: {ex.Message}", $"Installed scan failed: {ex.Message}"));
            }
        }
        finally
        {
            if (!IsDisposed)
            {
                _scanButton.ButtonText = L.T("Kuruluları Tara", "Scan Installed");
                SetBusy(false);
            }
        }
    }

    private async Task ExportBackupAsync()
    {
        if (_isBusyScanning || IsDisposed)
        {
            return;
        }

        var sourceList = ActiveItems;
        if (sourceList.Count == 0)
        {
            return;
        }

        var itemsToExport = _selectedIds.Count > 0
            ? sourceList.Where(a => _selectedIds.Contains(a.Id)).ToList()
            : sourceList.ToList();

        if (itemsToExport.Count == 0)
        {
            return;
        }

        using var dialog = new SaveFileDialog
        {
            Title = L.T("Winget Uygulama Yedeğini Kaydet", "Save Winget App Backup"),
            Filter = L.T("Winget Yedek Dosyası (*.json)|*.json", "Winget Backup File (*.json)|*.json"),
            DefaultExt = "json",
            AddExtension = true,
            OverwritePrompt = true,
            FileName = $"EdictOfObliteration-apps-{DateTime.Now:yyyy-MM-dd}.json"
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        SetBusy(true);
        try
        {
            await _wingetService.ExportBackupAsync(dialog.FileName, itemsToExport);
            if (IsDisposed)
            {
                return;
            }

            string fileName = Path.GetFileName(dialog.FileName);
            _infoLabel.ForeColor = _theme.PhosphorPrimary;
            _infoLabel.Text = L.T(
                $"{itemsToExport.Count} uygulama yedeklendi: {fileName} (format sonrası 'İçe Aktar' ile yükleyebilirsiniz).",
                $"Backed up {itemsToExport.Count} app(s) to {fileName} (use 'Import' after reinstalling Windows).");
            _taskQueue.PublishLog(L.T(
                $"[Winget] Yedek oluşturuldu ({itemsToExport.Count} uygulama): {dialog.FileName}",
                $"[Winget] Backup exported ({itemsToExport.Count} app(s)): {dialog.FileName}"));
            StatusMessageChanged?.Invoke(L.T($"{itemsToExport.Count} uygulama '{fileName}' dosyasına yedeklendi.", $"Exported {itemsToExport.Count} app(s) to '{fileName}'."));
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _infoLabel.ForeColor = _theme.CrimsonBright;
                _infoLabel.Text = L.T($"Yedek kaydedilemedi: {ex.Message}", $"Could not save backup: {ex.Message}");
                _taskQueue.PublishLog(L.T($"[Hata] Winget yedekleme: {ex.Message}", $"[Error] Winget backup export: {ex.Message}"));
            }
        }
        finally
        {
            if (!IsDisposed)
            {
                SetBusy(false);
            }
        }
    }

    private async Task ImportBackupAsync()
    {
        if (_isBusyScanning || IsDisposed)
        {
            return;
        }

        using var dialog = new OpenFileDialog
        {
            Title = L.T("Winget Yedek Dosyası Seç", "Select Winget Backup File"),
            Filter = L.T("Winget Yedek Dosyası (*.json)|*.json", "Winget Backup File (*.json)|*.json"),
            CheckFileExists = true,
            Multiselect = false
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        SetBusy(true);
        try
        {
            var result = await _wingetService.LoadBackupFileAsync(dialog.FileName);
            if (IsDisposed)
            {
                return;
            }

            if (result.SkippedInvalidCount > 0)
            {
                _taskQueue.PublishLog(L.T(
                    $"[GÜVENLİK UYARISI] Yedek dosyasındaki {result.SkippedInvalidCount} geçersiz paket kimliği engellendi.",
                    $"[SECURITY WARNING] Blocked {result.SkippedInvalidCount} invalid package ID(s) in backup file."));
            }

            _backupItems = result.Items.ToList();
            _loadedBackupFileName = Path.GetFileName(dialog.FileName);
            _isBackupMode = true;
            _selectedIds.Clear();
            _liveStatuses.Clear();

            // Kurulu olmayanları otomatik seç (format sonrası tek tık kolaylığı)
            foreach (var item in _backupItems)
            {
                if (!_installedIdSet.Contains(item.Id))
                {
                    _selectedIds.Add(item.Id);
                }
            }

            ApplyModeUi();
            RefreshListView();

            int alreadyInstalled = _backupItems.Count(a => _installedIdSet.Contains(a.Id));
            if (_backupItems.Count == 0)
            {
                _infoLabel.ForeColor = _theme.AmberAlert;
                _infoLabel.Text = L.T(
                    $"'{_loadedBackupFileName}' içinde geçerli Winget paketi bulunamadı.",
                    $"No valid Winget packages found in '{_loadedBackupFileName}'.");
            }
            else if (alreadyInstalled > 0)
            {
                _infoLabel.ForeColor = _theme.PhosphorPrimary;
                _infoLabel.Text = L.T(
                    $"Yedek: {_loadedBackupFileName} ({_backupItems.Count} uygulama, {alreadyInstalled} zaten kurulu) — eksikler seçildi.",
                    $"Backup: {_loadedBackupFileName} ({_backupItems.Count} app(s), {alreadyInstalled} already installed) — missing apps pre-selected.");
            }
            else
            {
                _infoLabel.ForeColor = _theme.PhosphorPrimary;
                _infoLabel.Text = L.T(
                    $"Yedek yüklendi: {_loadedBackupFileName} ({_backupItems.Count} uygulama) — seçip 'Seçilenleri Sıraya Ekle / Kur'a tıklayın.",
                    $"Backup loaded: {_loadedBackupFileName} ({_backupItems.Count} app(s)) — click 'Queue / Install Selected' to restore.");
            }

            _taskQueue.PublishLog(L.T(
                $"[Winget] Yedek yüklendi ({_backupItems.Count} uygulama): {dialog.FileName}",
                $"[Winget] Backup loaded ({_backupItems.Count} app(s)): {dialog.FileName}"));
            StatusMessageChanged?.Invoke(L.T($"Yedek yüklendi: {_backupItems.Count} uygulama hazır.", $"Backup loaded: {_backupItems.Count} app(s) ready."));
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _infoLabel.ForeColor = _theme.CrimsonBright;
                _infoLabel.Text = L.T($"Yedek okunamadı: {ex.Message}", $"Could not read backup: {ex.Message}");
                _taskQueue.PublishLog(L.T($"[Hata] Winget yedek okuma: {ex.Message}", $"[Error] Winget backup import: {ex.Message}"));
            }
        }
        finally
        {
            if (!IsDisposed)
            {
                SetBusy(false);
            }
        }
    }

    private void SwitchToInstalledMode()
    {
        if (!_isBackupMode)
        {
            return;
        }

        _isBackupMode = false;
        _selectedIds.Clear();
        _liveStatuses.Clear();
        ApplyModeUi();
        RefreshListView();

        _infoLabel.ForeColor = _installedItems.Count > 0 ? _theme.PhosphorSecondary : _theme.PhosphorReadableMuted;
        _infoLabel.Text = L.T(
            $"{_installedItems.Count} kurulu Winget uygulaması listeleniyor. Seçip kaldırabilir veya 'Dışa Aktar' ile yedekleyebilirsiniz.",
            $"Showing {_installedItems.Count} installed Winget app(s). Select to uninstall or click 'Export' to back up.");
    }

    private void EnqueueSelectedBackupInstalls()
    {
        var chosen = _backupItems.Where(a => _selectedIds.Contains(a.Id)).ToList();
        if (chosen.Count == 0)
        {
            return;
        }

        int added = 0;
        int duplicates = 0;

        foreach (var item in chosen)
        {
            var captured = item;
            var appModel = new WingetAppItem
            {
                Id = captured.Id,
                Name = captured.Name,
                Category = "Yedek"
            };

            var enqueueResult = _taskQueue.Enqueue(new QueueJobRequest
            {
                DedupeKey = $"winget:{captured.Id}",
                DisplayName = captured.Name,
                JobType = QueueJobType.WingetInstall,
                ExecuteAsync = async (onLog, onProgress, ct) =>
                {
                    onLog($"    winget install --id {captured.Id} --exact --source winget --silent --disable-interactivity --accept-package-agreements --accept-source-agreements");

                    var result = await _wingetService.InstallAppAsync(
                        appModel,
                        customBaseDirectory: null,
                        onOutputLine: line => onLog($"    {line}"),
                        onProgressLine: onProgress,
                        cancellationToken: ct).ConfigureAwait(false);

                    bool ok = result.FinalState is WingetInstallState.Installed
                        or WingetInstallState.InstalledRebootRequired
                        or WingetInstallState.AlreadyInstalled;

                    if (ok)
                    {
                        MarkInstalledFromRestoreSafe(captured.Id, result.FinalState == WingetInstallState.AlreadyInstalled);
                    }

                    return new QueueJobOutcome(
                        ok,
                        result.Summary,
                        RebootRequired: result.RebootRequired);
                },
                OnStatusChanged = (status, detail, reboot) => UpdateRowStatusSafe(captured.Id, status, detail, isInstall: true, reboot)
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

        _selectedIds.Clear();
        RefreshListView();
        StatusMessageChanged?.Invoke(duplicates > 0
            ? L.T($"Yedekten {added} uygulama sıraya eklendi ({duplicates} zaten sıradaydı).", $"Queued {added} app(s) from backup ({duplicates} already queued).")
            : L.T($"Yedekten {added} uygulama merkezi sıraya eklendi.", $"Queued {added} app(s) from backup."));
    }

    private void EnqueueSelectedUninstalls()
    {
        var chosen = _installedItems.Where(a => _selectedIds.Contains(a.Id)).ToList();
        if (chosen.Count == 0)
        {
            return;
        }

        var previewLines = chosen.Take(8).Select(a => $"• {a.Name} ({a.Id})").ToList();
        if (chosen.Count > 8)
        {
            previewLines.Add(L.T($"• ... ve {chosen.Count - 8} uygulama daha", $"• ... and {chosen.Count - 8} more app(s)"));
        }

        var confirm = MessageBox.Show(
            this,
            L.T(
                $"Seçili {chosen.Count} kurulu uygulama sistemden winget uninstall ile sessizce kaldırılacak:\n\n" +
                string.Join('\n', previewLines) +
                "\n\nDevam etmek istiyor musunuz?",
                $"{chosen.Count} selected installed app(s) will be silently uninstalled via winget:\n\n" +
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

        foreach (var item in chosen)
        {
            var captured = item;
            var appModel = new WingetAppItem
            {
                Id = captured.Id,
                Name = captured.Name
            };

            var enqueueResult = _taskQueue.Enqueue(new QueueJobRequest
            {
                DedupeKey = $"winget-uninstall:{captured.Id}",
                DisplayName = L.T($"{captured.Name} (Kaldır)", $"{captured.Name} (Uninstall)"),
                JobType = QueueJobType.WingetUninstall,
                ExecuteAsync = async (onLog, onProgress, ct) =>
                {
                    var outcome = await _wingetService.UninstallAppAsync(
                        appModel,
                        onOutputLine: onLog,
                        onProgressLine: onProgress,
                        cancellationToken: ct).ConfigureAwait(false);

                    if (outcome.Succeeded)
                    {
                        MarkUninstalledSafe(captured.Id);
                    }

                    return outcome;
                },
                OnStatusChanged = (status, detail, reboot) => UpdateRowStatusSafe(captured.Id, status, detail, isInstall: false, reboot)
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

        _selectedIds.Clear();
        RefreshListView();
        StatusMessageChanged?.Invoke(duplicates > 0
            ? L.T($"{added} kaldırma görevi sıraya eklendi ({duplicates} zaten sıradaydı).", $"Queued {added} uninstall job(s) ({duplicates} already queued).")
            : L.T($"{added} uygulama kaldırma görevi merkezi sıraya eklendi.", $"Queued {added} uninstall job(s)."));
    }

    private void MarkInstalledFromRestoreSafe(string packageId, bool alreadyInstalled)
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(() => MarkInstalledFromRestoreSafe(packageId, alreadyInstalled));
            }
            catch
            {
                // Form kapanıyorsa geçilir.
            }
            return;
        }

        _installedIdSet.Add(packageId);
        if (alreadyInstalled)
        {
            _liveStatuses[packageId] = (L.T("Zaten Kurulu", "Already Installed"), _theme.PhosphorSecondary);
            RefreshListView();
        }
    }

    private void MarkUninstalledSafe(string packageId)
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(() => MarkUninstalledSafe(packageId));
            }
            catch
            {
                // Form kapanıyorsa geçilir.
            }
            return;
        }

        _installedIdSet.Remove(packageId);
        _liveStatuses[packageId] = (L.T("Kaldırıldı", "Uninstalled"), _theme.AmberAlert);
        RefreshListView();
    }

    private void UpdateRowStatusSafe(string packageId, QueueJobStatus status, string detail, bool isInstall, bool rebootRequired)
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(() => UpdateRowStatusSafe(packageId, status, detail, isInstall, rebootRequired));
            }
            catch
            {
                // Form kapanıyorsa geçilir.
            }
            return;
        }

        Color col = status switch
        {
            QueueJobStatus.Queued => _theme.AmberAlert,
            QueueJobStatus.Running => _theme.PhosphorPrimary,
            QueueJobStatus.Completed => rebootRequired ? _theme.AmberAlert : (isInstall ? _theme.PhosphorSecondary : _theme.AmberAlert),
            QueueJobStatus.Failed => _theme.CrimsonBright,
            _ => _theme.PhosphorReadableMuted
        };

        string shortText = status switch
        {
            QueueJobStatus.Queued => L.T("Sırada", "Queued"),
            QueueJobStatus.Running => isInstall ? L.T("Kuruluyor...", "Installing...") : L.T("Kaldırılıyor...", "Uninstalling..."),
            QueueJobStatus.Completed => isInstall
                ? (rebootRequired ? L.T("Kuruldu (Yeniden Başlat)", "Installed (Restart)") : L.T("Kuruldu", "Installed"))
                : L.T("Kaldırıldı", "Uninstalled"),
            QueueJobStatus.Failed => L.T("Hata", "Error"),
            QueueJobStatus.Cancelled => L.T("İptal", "Cancelled"),
            _ => detail
        };

        _liveStatuses[packageId] = (shortText, col);
        RefreshListView();
    }

    private List<WingetInstalledAppItem> ActiveItems => _isBackupMode ? _backupItems : _installedItems;

    private IEnumerable<WingetInstalledAppItem> GetFilteredItems()
    {
        string query = _searchBox.Text.Trim();
        if (string.IsNullOrEmpty(query))
        {
            return ActiveItems;
        }

        return ActiveItems.Where(a =>
            a.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)
            || a.Id.Contains(query, StringComparison.CurrentCultureIgnoreCase));
    }

    private void OnRowCheckToggled(WingetInstalledAppItem item, bool isChecked)
    {
        if (isChecked)
        {
            _selectedIds.Add(item.Id);
        }
        else
        {
            _selectedIds.Remove(item.Id);
        }

        UpdateActionButtons();
    }

    private void SetVisibleChecked(bool isChecked)
    {
        foreach (var item in GetFilteredItems())
        {
            if (isChecked)
            {
                _selectedIds.Add(item.Id);
            }
            else
            {
                _selectedIds.Remove(item.Id);
            }
        }

        RefreshListView();
    }

    private void ApplyModeUi()
    {
        _installSelectedButton.Visible = _isBackupMode;
        _uninstallSelectedButton.Visible = !_isBackupMode;
        _backToInstalledButton.Visible = _isBackupMode && _installedItems.Count > 0;
        _appList.SetEmptyHint(_isBackupMode
            ? L.T("Yedek dosyasında listelenecek geçerli Winget paketi yok.", "No valid Winget packages to display in this backup.")
            : L.T("Henüz tarama yapılmadı. 'Kurulu Tara' ile tüm kurulu Winget uygulamalarını listeleyin veya 'İçe Aktar' ile bir yedek açın.", "No scan run yet. Click 'Scan Installed' to list all installed Winget apps or click 'Import' to load a backup."));
    }

    private void RefreshListView()
    {
        var rows = GetFilteredItems().Select(item =>
        {
            (string statusText, Color statusColor) = _liveStatuses.TryGetValue(item.Id, out var st)
                ? st
                : _isBackupMode
                    ? (_installedIdSet.Contains(item.Id)
                        ? (L.T("Zaten Kurulu", "Already Installed"), _theme.PhosphorSecondary)
                        : (L.T("Yedekten Kur", "From Backup"), _theme.AmberAlert))
                    : (L.T("Kurulu", "Installed"), _theme.PhosphorSecondary);

            return new InstalledListRow(item, _selectedIds.Contains(item.Id), statusText, statusColor);
        }).ToList();

        _appList.SetRows(rows);
        UpdateActionButtons();
    }

    private void UpdateActionButtons()
    {
        int count = _selectedIds.Count;
        _exportButton.Enabled = !_isBusyScanning && ActiveItems.Count > 0;
        _exportButton.ButtonText = count > 0
            ? L.T($"Dışa Aktar ({count})", $"Export ({count})")
            : L.T("Dışa Aktar", "Export");

        _installSelectedButton.ButtonText = L.T($"Seçilenleri Sıraya Ekle / Kur ({count})", $"Queue / Install Selected ({count})");
        _installSelectedButton.Enabled = _isBackupMode && count > 0;

        _uninstallSelectedButton.ButtonText = L.T($"Seçilenleri Kaldır ({count})", $"Uninstall Selected ({count})");
        _uninstallSelectedButton.Enabled = !_isBackupMode && count > 0;
    }

    private void SetBusy(bool busy)
    {
        _isBusyScanning = busy;
        _scanButton.Enabled = !busy;
        _importButton.Enabled = !busy;
        _exportButton.Enabled = !busy && ActiveItems.Count > 0;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _toolTip.Dispose();
        }
        base.Dispose(disposing);
    }

    private sealed record InstalledListRow(
        WingetInstalledAppItem Item,
        bool IsChecked,
        string StatusText,
        Color StatusColor);

    /// <summary>
    /// Özel çizimli kaydırma çubuklu kurulu/yedek Winget uygulama listesi (g.Save/g.Restore ile sıfır GDI+ sızıntısı).
    /// </summary>
    private sealed class CogitatorInstalledAppList : CogitatorRowList<InstalledListRow>
    {
        private string _emptyHint;

        public event Action<WingetInstalledAppItem, bool>? RowCheckToggled;

        public CogitatorInstalledAppList(CogitatorTheme theme) : base(theme)
        {
            _emptyHint = L.T(
                "Henüz tarama yapılmadı. 'Kurulu Tara' ile tüm kurulu Winget uygulamalarını listeleyin veya 'İçe Aktar' ile bir yedek açın.",
                "No scan run yet. Click 'Scan Installed' to list all installed Winget apps or click 'Import' to load a backup.");
        }

        public void SetEmptyHint(string hint)
        {
            _emptyHint = hint;
            if (_rows.Count == 0)
            {
                Invalidate();
            }
        }

        protected override void OnRowClick(int index, InstalledListRow row, int clicks)
        {
            bool nextChecked = !row.IsChecked;
            _rows[index] = row with { IsChecked = nextChecked };
            Invalidate();
            RowCheckToggled?.Invoke(row.Item, nextChecked);
        }

        protected override string GetRowToolTip(InstalledListRow row) =>
            L.T(
                $"{row.Item.Name} [{row.Item.Id}]\nSürüm: {row.Item.InstalledVersion}\nDurum: {row.StatusText}",
                $"{row.Item.Name} [{row.Item.Id}]\nVersion: {row.Item.InstalledVersion}\nStatus: {row.StatusText}");

        protected override void DrawContent(Graphics g, Rectangle bounds, int contentW)
        {
            // Başlık şeridi
            using (var hdrBg = new SolidBrush(_theme.CrtPanelBack))
            {
                g.FillRectangle(hdrBg, 1, 1, bounds.Width - 2, _headerHeight);
            }

            int checkColW = Math.Max(34, _theme.SmallMonoFont.Height * 2 + 8);
            int statusColW = Math.Max(98, (int)(contentW * 0.16));
            int verColW = Math.Max(92, (int)(contentW * 0.16));
            int idColW = Math.Max(130, (int)(contentW * 0.30));
            int xCheck = 6;
            int nameColW = Math.Max(80, contentW - checkColW - idColW - verColW - statusColW - 22);

            int xName = xCheck + checkColW;
            int xId = xName + nameColW + 4;
            int xVer = xId + idColW + 4;
            int xStatus = xVer + verColW + 4;
            statusColW = Math.Max(40, contentW - xStatus - 2);

            var hdrFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(g, L.T("Seç", "Sel"), _theme.SmallMonoFont, new Rectangle(xCheck, 1, checkColW, _headerHeight), _theme.BrassBright, hdrFlags);
            TextRenderer.DrawText(g, L.T("Uygulama", "Application"), _theme.SmallMonoFont, new Rectangle(xName, 1, nameColW, _headerHeight), _theme.BrassBright, hdrFlags);
            TextRenderer.DrawText(g, L.T("Paket ID", "Package ID"), _theme.SmallMonoFont, new Rectangle(xId, 1, idColW, _headerHeight), _theme.BrassBright, hdrFlags);
            TextRenderer.DrawText(g, L.T("Sürüm", "Version"), _theme.SmallMonoFont, new Rectangle(xVer, 1, verColW, _headerHeight), _theme.BrassBright, hdrFlags);
            TextRenderer.DrawText(g, L.T("Durum", "Status"), _theme.SmallMonoFont, new Rectangle(xStatus, 1, statusColW, _headerHeight), _theme.BrassBright, hdrFlags);

            using (var sep = new Pen(_theme.BrassDark, 1f))
            {
                g.DrawLine(sep, 1, 1 + _headerHeight, bounds.Width - 2, 1 + _headerHeight);
            }

            if (_rows.Count == 0)
            {
                TextRenderer.DrawText(
                    g,
                    _emptyHint,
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
                        new Rectangle(xCheck, y, checkColW, _rowHeight),
                        row.IsChecked ? _theme.PhosphorPrimary : _theme.PhosphorDim,
                        cellFlags);

                    TextRenderer.DrawText(
                        g,
                        row.Item.Name,
                        _theme.BodyFont,
                        new Rectangle(xName, y, nameColW, _rowHeight),
                        row.IsChecked || i == _hoveredIndex ? _theme.PhosphorPrimary : _theme.PhosphorSecondary,
                        cellFlags);

                    TextRenderer.DrawText(
                        g,
                        row.Item.Id,
                        _theme.SmallMonoFont,
                        new Rectangle(xId, y, idColW, _rowHeight),
                        _theme.PhosphorReadableMuted,
                        cellFlags);

                    TextRenderer.DrawText(
                        g,
                        row.Item.InstalledVersion,
                        _theme.SmallMonoFont,
                        new Rectangle(xVer, y, verColW, _rowHeight),
                        _theme.BrassBright,
                        cellFlags);

                    TextRenderer.DrawText(
                        g,
                        row.StatusText,
                        _theme.SmallMonoFont,
                        new Rectangle(xStatus, y, statusColW, _rowHeight),
                        row.StatusColor,
                        cellFlags);

                    using var div = new Pen(Color.FromArgb(65, _theme.PhosphorDim), 1f);
                    g.DrawLine(div, 1, y + _rowHeight - 1, contentW, y + _rowHeight - 1);
                }
            }
        }
    }
}
