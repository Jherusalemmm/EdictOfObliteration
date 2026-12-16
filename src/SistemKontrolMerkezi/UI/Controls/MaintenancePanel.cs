using SistemKontrolMerkezi.Models;
using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

/// <summary>
/// Sağ Ana Alan — Bakım &amp; Onarım Merkezi:
/// Üstte 4 alt sekme sunar:
/// • Onarım &amp; Sağlık: DISM, SFC, Sıralı Tam Onarım ve Windows sağlık denetimleri.
/// • Alan Açma (Temizlik): 6 güvenli geçici dosya kategorisinin boyut taraması ve seçerek temizliği,
///   WinSxS bileşen deposu temizliği (DISM) ve Hazırda Bekletme (hiberfil.sys) yönetimi.
/// • İndirilenler (DownloadsCleanerPanel): İndirilenler klasöründeki dosyalar ve isteğe bağlı alt klasörler.
/// • Sistem Araçları (WindowsToolsPanel): 8 resmi System32 yönetim aracının 2×4 açıklamalı kart ızgarası.
/// </summary>
public sealed class MaintenancePanel : UserControl
{
    private readonly CogitatorTheme _theme;
    private readonly IDiskCleanupService _diskCleanupService;
    private readonly ITaskQueueService _taskQueue;

    // Alt sekme çubuğu (4 net alan)
    private readonly CogitatorButton _repairTabBtn;
    private readonly CogitatorButton _cleanupTabBtn;
    private readonly CogitatorButton _downloadsTabBtn;
    private readonly CogitatorButton _toolsTabBtn;

    // 4 alt görünüm
    private readonly MaintenanceRepairPanel _repairPanel;
    private readonly TableLayoutPanel _cleanupViewRoot;
    private readonly DownloadsCleanerPanel _downloadsPanel;
    private readonly WindowsToolsPanel _toolsPanel;

    // Görünüm 2: Alan Açma (Temizlik) kontrolleri
    private readonly CogitatorButton _scanCleanupBtn;
    private readonly Label _cleanupTotalLabel;
    private readonly CogitatorCleanupList _cleanupList;
    private readonly CogitatorButton _cleanSelectedBtn;
    private readonly CogitatorButton _hibernationBtn;

    private readonly HoverToolTip _toolTip;

    private List<CleanupCategoryScanItem> _scannedCategories = [];
    private readonly HashSet<CleanupCategoryId> _selectedCategories = [];
    private readonly Dictionary<CleanupCategoryId, (string Text, Color Color)> _categoryStatuses = [];
    private HibernationStatus _hibernationStatus = new(false, 0);

    private int _activeSubTabIndex;
    private bool _isScanningCleanup;
    private bool _hasScannedCleanupOnce;

    public event Action<string>? StatusMessageChanged;

    public MaintenancePanel(
        CogitatorTheme theme,
        IMaintenanceService maintenanceService,
        WindowsHealthService windowsHealthService,
        IDiskCleanupService diskCleanupService,
        IDownloadsCleanerService downloadsCleanerService,
        ITaskQueueService taskQueue)
    {
        _theme = theme;
        _toolTip = new HoverToolTip(theme);
        _diskCleanupService = diskCleanupService;
        _taskQueue = taskQueue;

        DoubleBuffered = true;
        BackColor = _theme.CrtScreenBack;
        ForeColor = _theme.PhosphorPrimary;
        Font = _theme.BodyFont;

        int barHeight = Math.Max(26, _theme.BodyFont.Height + 11);

        var outerRoot = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        outerRoot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        outerRoot.RowStyles.Add(new RowStyle(SizeType.Absolute, barHeight + 6)); // 4 Alt sekme
        outerRoot.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));           // Seçili alt görünüm

        // --- Üst Alt-Sekme Çubuğu ---
        var modeBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            ColumnCount = 5,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 5)
        };
        modeBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        modeBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        modeBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        modeBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        modeBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        modeBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        _repairTabBtn = new CogitatorButton(_theme, L.T("Onarım & Sağlık", "Repair & Health"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            IsActiveHighlight = true,
            Margin = new Padding(0, 0, 5, 0)
        };
        _repairTabBtn.Click += (_, _) => SelectSubTab(0);

        _cleanupTabBtn = new CogitatorButton(_theme, L.T("Alan Açma", "Disk Cleanup"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            Margin = new Padding(0, 0, 5, 0)
        };
        _cleanupTabBtn.Click += async (_, _) =>
        {
            SelectSubTab(1);
            if (!_hasScannedCleanupOnce && !_isScanningCleanup)
            {
                await ScanCleanupSpaceAsync();
            }
        };

        _downloadsTabBtn = new CogitatorButton(_theme, L.T("İndirilenler", "Downloads"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            Margin = new Padding(0, 0, 5, 0)
        };

        _toolsTabBtn = new CogitatorButton(_theme, L.T("Sistem Araçları", "System Tools"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            Margin = new Padding(0, 0, 8, 0)
        };
        _toolsTabBtn.Click += (_, _) => SelectSubTab(3);

        var modeHintLabel = new Label
        {
            Text = L.T(
                "Tüm onarım ve temizlik işlemleri başlamadan önce açıklayıcı onay gösterir.",
                "Every repair and cleanup action shows an explanatory confirmation before running."),
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleRight,
            Font = _theme.SmallMonoFont,
            ForeColor = _theme.PhosphorReadableMuted,
            BackColor = Color.Transparent,
            AutoEllipsis = true,
            UseMnemonic = false,
            Margin = Padding.Empty
        };

        modeBar.Controls.Add(_repairTabBtn, 0, 0);
        modeBar.Controls.Add(_cleanupTabBtn, 1, 0);
        modeBar.Controls.Add(_downloadsTabBtn, 2, 0);
        modeBar.Controls.Add(_toolsTabBtn, 3, 0);
        modeBar.Controls.Add(modeHintLabel, 4, 0);

        // --- İçerik Yuvası ---
        var contentHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = _theme.CrtScreenBack,
            Margin = Padding.Empty
        };

        _repairPanel = new MaintenanceRepairPanel(_theme, maintenanceService, windowsHealthService, _taskQueue)
        {
            Dock = DockStyle.Fill
        };
        _repairPanel.StatusMessageChanged += msg => StatusMessageChanged?.Invoke(msg);

        (_cleanupViewRoot, _scanCleanupBtn, _cleanupTotalLabel, _cleanupList,
         _cleanSelectedBtn, _hibernationBtn) = BuildCleanupView(barHeight);
        _cleanupViewRoot.Visible = false;

        _downloadsPanel = new DownloadsCleanerPanel(_theme, downloadsCleanerService, _taskQueue)
        {
            Dock = DockStyle.Fill,
            Visible = false
        };
        _downloadsPanel.StatusMessageChanged += msg => StatusMessageChanged?.Invoke(msg);
        _downloadsPanel.TotalSizeChanged += UpdateDownloadsBadgeSafe;
        _downloadsTabBtn.Click += async (_, _) =>
        {
            SelectSubTab(2);
            await _downloadsPanel.EnsureInitialScanAsync();
        };

        _toolsPanel = new WindowsToolsPanel(_theme, maintenanceService, _taskQueue)
        {
            Dock = DockStyle.Fill,
            Visible = false
        };
        _toolsPanel.StatusMessageChanged += msg => StatusMessageChanged?.Invoke(msg);


        contentHost.Controls.Add(_repairPanel);
        contentHost.Controls.Add(_cleanupViewRoot);
        contentHost.Controls.Add(_downloadsPanel);
        contentHost.Controls.Add(_toolsPanel);

        outerRoot.Controls.Add(modeBar, 0, 0);
        outerRoot.Controls.Add(contentHost, 0, 1);
        Controls.Add(outerRoot);
    }

    private (
        TableLayoutPanel Root,
        CogitatorButton ScanBtn,
        Label TotalLabel,
        CogitatorCleanupList CleanupList,
        CogitatorButton CleanSelectedBtn,
        CogitatorButton HibernationBtn) BuildCleanupView(int barHeight)
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, barHeight + 4)); // Tarama çubuğu
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));           // Özel koyu 6 kategori listesi
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, barHeight + 4)); // Seçilenleri Temizle çubuğu
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, barHeight + 2)); // WinSxS DISM + Hazırda Bekletme şeridi

        // Satır 0: Alanı Tara + Toplam Boyut
        var topRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 4)
        };
        topRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        topRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        topRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var scanBtn = new CogitatorButton(_theme, L.T("Alanı Tara", "Scan Space"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            BorderColorOverride = _theme.BrassBright,
            Margin = new Padding(0, 0, 8, 0)
        };
        scanBtn.Click += async (_, _) => await ScanCleanupSpaceAsync();
        _toolTip.SetToolTip(scanBtn, L.T("Geçici dosya kategorilerini ve Hazırda Bekletme (hiberfil.sys) boyutunu silmeden tarar", "Read-only scan of temporary file categories and hiberfil.sys size"));

        var totalLabel = new Label
        {
            Text = L.T("Temizlenebilir geçici dosyaları görmek için 'Alanı Tara' düğmesine tıklayın.", "Click 'Scan Space' to inspect reclaimable temporary files."),
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = _theme.SmallMonoFont,
            ForeColor = _theme.PhosphorReadableMuted,
            BackColor = Color.Transparent,
            AutoEllipsis = true,
            Margin = new Padding(0, 0, 8, 0)
        };

        topRow.Controls.Add(scanBtn, 0, 0);
        topRow.Controls.Add(totalLabel, 1, 0);

        // Satır 1: Özel koyu kaydırma çubuklu kategori listesi
        var cleanupList = new CogitatorCleanupList(_theme)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 4)
        };
        cleanupList.RowCheckToggled += OnCleanupCategoryToggled;

        // Satır 2: Seçim & Seçilenleri Temizle çubuğu
        var actionRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 4)
        };
        actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        actionRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var selectAllBtn = new CogitatorButton(_theme, L.T("Tümü", "All"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            Margin = new Padding(0, 0, 4, 0)
        };
        selectAllBtn.Click += (_, _) => SetAllCleanupCategoriesChecked(true);

        var clearSelBtn = new CogitatorButton(_theme, L.T("Temizle", "Clear"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            Margin = new Padding(0, 0, 6, 0)
        };
        clearSelBtn.Click += (_, _) => SetAllCleanupCategoriesChecked(false);

        var cleanSelectedBtn = new CogitatorButton(_theme, L.T("Seçilenleri Temizle (0)", "Clean Selected (0)"))
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            IsActiveHighlight = true,
            IsPrimaryAction = true,
            Enabled = false,
            Margin = Padding.Empty
        };
        cleanSelectedBtn.Click += (_, _) => EnqueueSelectedCleanup();

        actionRow.Controls.Add(selectAllBtn, 0, 0);
        actionRow.Controls.Add(clearSelBtn, 1, 0);
        actionRow.Controls.Add(cleanSelectedBtn, 2, 0);

        // Satır 3: Sistem Düzeyinde Büyük Alan Açma (WinSxS DISM + Hazırda Bekletme)
        var sysRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        sysRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        sysRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        sysRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var winSxsBtn = new CogitatorButton(_theme, L.T("WinSxS Temizle (DISM)", "Clean WinSxS (DISM)"))
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            BorderColorOverride = _theme.BrassBright,
            Margin = new Padding(0, 0, 4, 0)
        };
        winSxsBtn.Click += (_, _) => EnqueueWinSxSCleanup();
        _toolTip.SetToolTip(winSxsBtn, L.T("dism /Online /Cleanup-Image /StartComponentCleanup — eski güncelleme yedeklerini güvenle temizler (2–8 GB açabilir)", "dism /Online /Cleanup-Image /StartComponentCleanup — safely cleans old update backups (can free 2–8 GB)"));

        var hibernationBtn = new CogitatorButton(_theme, L.T("Hazırda Bekletme: Taranıyor...", "Hibernation: Scanning..."))
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            BorderColorOverride = _theme.AmberAlert,
            HoverFillOverride = _theme.AmberAlert,
            HoverTextOverride = _theme.ButtonHoverText,
            ForeColor = _theme.AmberAlert,
            Enabled = false,
            Margin = new Padding(4, 0, 0, 0)
        };
        hibernationBtn.Click += (_, _) => ToggleHibernationWithConfirmation();
        _toolTip.SetToolTip(hibernationBtn, L.T("Resmi powercfg /h off veya /h on ile hiberfil.sys alanını yönetir (tıklandığında detaylı bilgi verir)", "Manages hiberfil.sys space via official powercfg /h off or /h on (explains details on click)"));

        sysRow.Controls.Add(winSxsBtn, 0, 0);
        sysRow.Controls.Add(hibernationBtn, 1, 0);

        root.Controls.Add(topRow, 0, 0);
        root.Controls.Add(cleanupList, 0, 1);
        root.Controls.Add(actionRow, 0, 2);
        root.Controls.Add(sysRow, 0, 3);

        return (root, scanBtn, totalLabel, cleanupList, cleanSelectedBtn, hibernationBtn);
    }

    private void SelectSubTab(int index)
    {
        if (_activeSubTabIndex == index)
        {
            return;
        }

        _activeSubTabIndex = index;
        _repairPanel.Visible = index == 0;
        _cleanupViewRoot.Visible = index == 1;
        _downloadsPanel.Visible = index == 2;
        _toolsPanel.Visible = index == 3;

        _repairTabBtn.IsActiveHighlight = index == 0;
        _cleanupTabBtn.IsActiveHighlight = index == 1;
        _downloadsTabBtn.IsActiveHighlight = index == 2;
        _toolsTabBtn.IsActiveHighlight = index == 3;
    }

    private void UpdateDownloadsBadgeSafe(long totalBytes)
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(() => UpdateDownloadsBadgeSafe(totalBytes));
            }
            catch
            {
                // Form kapanıyorsa geçilir.
            }
            return;
        }

        _downloadsTabBtn.ButtonText = L.T("İndirilenler", "Downloads");
        _toolTip.SetToolTip(_downloadsTabBtn, totalBytes > 0
            ? L.T($"İndirilenler ({DiskCleanupService.FormatSize(totalBytes)})", $"Downloads ({DiskCleanupService.FormatSize(totalBytes)})")
            : L.T("İndirilenler klasörü temizleyici", "Downloads folder cleaner"));
    }

    // --- Görünüm 2: Alan Açma (Temizlik) İşlemleri (Açıklayıcı Onay Pencereli) ---

    private async Task ScanCleanupSpaceAsync()
    {
        if (_isScanningCleanup || IsDisposed)
        {
            return;
        }

        _isScanningCleanup = true;
        _scanCleanupBtn.Enabled = false;
        _scanCleanupBtn.ButtonText = L.T("Taranıyor...", "Scanning...");
        _cleanupTotalLabel.ForeColor = _theme.AmberAlert;
        _cleanupTotalLabel.Text = L.T("Güvenli geçici dosya kategorileri ve hiberfil.sys taranıyor...", "Scanning safe temporary file categories and hiberfil.sys...");
        _taskQueue.PublishLog(L.T("[Temizlik] Disk alanı taraması başlatıldı (salt-okunur)...", "[Cleanup] Disk space scan started (read-only)..."));

        try
        {
            var scanTask = _diskCleanupService.ScanCategoriesAsync();
            var hiberTask = _diskCleanupService.GetHibernationStatusAsync();
            await Task.WhenAll(scanTask, hiberTask);

            if (IsDisposed)
            {
                return;
            }

            _scannedCategories = (await scanTask).ToList();
            _hibernationStatus = await hiberTask;
            _hasScannedCleanupOnce = true;

            _categoryStatuses.Clear();
            _selectedCategories.IntersectWith(_scannedCategories.Select(c => c.Id));

            long totalBytes = _scannedCategories.Sum(c => c.SizeBytes);
            long totalItems = _scannedCategories.Sum(c => c.ItemCount);

            _cleanupTabBtn.ButtonText = L.T("Alan Açma", "Disk Cleanup");
            _toolTip.SetToolTip(_cleanupTabBtn, totalBytes > 0
                ? L.T($"Alan Açma ({DiskCleanupService.FormatSize(totalBytes)})", $"Disk Cleanup ({DiskCleanupService.FormatSize(totalBytes)})")
                : L.T("Geçici dosya ve alan temizleyici", "Temporary file and space cleaner"));

            _cleanupTotalLabel.ForeColor = totalBytes > 0 ? _theme.PhosphorPrimary : _theme.PhosphorSecondary;
            _cleanupTotalLabel.Text = L.T(
                $"Bulunan geçici alan: {DiskCleanupService.FormatSize(totalBytes)} ({totalItems} öğe) — temizlemek istediklerinizi işaretleyin.",
                $"Reclaimable space found: {DiskCleanupService.FormatSize(totalBytes)} ({totalItems} items) — check categories to clean.");

            UpdateHibernationButtonView();
            RefreshCleanupListView();

            _taskQueue.PublishLog(L.T($"[Temizlik] Tarama tamamlandı: {DiskCleanupService.FormatSize(totalBytes)} ({totalItems} öğe).", $"[Cleanup] Scan complete: {DiskCleanupService.FormatSize(totalBytes)} ({totalItems} items)."));
            StatusMessageChanged?.Invoke(L.T($"Alan taraması tamamlandı: {DiskCleanupService.FormatSize(totalBytes)} bulundu.", $"Space scan complete: {DiskCleanupService.FormatSize(totalBytes)} found."));
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _cleanupTotalLabel.ForeColor = _theme.CrimsonBright;
                _cleanupTotalLabel.Text = L.T($"Alan taraması başarısız: {ex.Message}", $"Space scan failed: {ex.Message}");
                _taskQueue.PublishLog(L.T($"[Hata] Disk alanı taraması: {ex.Message}", $"[Error] Disk space scan: {ex.Message}"));
            }
        }
        finally
        {
            if (!IsDisposed)
            {
                _isScanningCleanup = false;
                _scanCleanupBtn.Enabled = true;
                _scanCleanupBtn.ButtonText = L.T("Alanı Tara", "Scan Space");
            }
        }
    }

    private void EnqueueSelectedCleanup()
    {
        var chosen = _scannedCategories.Where(c => _selectedCategories.Contains(c.Id)).ToList();
        if (chosen.Count == 0)
        {
            return;
        }

        long estBytes = chosen.Sum(c => c.SizeBytes);
        string listPreview = string.Join('\n', chosen.Select(c => $"• {c.DisplayName} ({DiskCleanupService.FormatSize(c.SizeBytes)})"));

        var confirm = MessageBox.Show(
            this,
            L.T(
                "Bu işlem ne yapar?\n" +
                $"Seçtiğiniz {chosen.Count} kategorideki geçici/artık dosyaları temizleyerek yaklaşık {DiskCleanupService.FormatSize(estBytes)} alan açar:\n\n" +
                listPreview + "\n\n" +
                "Güvenlik Notu:\n" +
                "• Kişisel belgelerinize, oyunlarınıza ve kurulu uygulamalarınıza dokunulmaz.\n" +
                "• Kullanımdaki kilitli dosyalar zorlanmaz, güvenle atlanır.\n" +
                "• Geri Dönüşüm Kutusu seçiliyse içindeki silinmiş öğeler kalıcı olarak boşaltılır.\n\n" +
                "Temizliği başlatmak istiyor musunuz?",
                "What does this do?\n" +
                $"Cleans temporary files in your {chosen.Count} selected category(ies), freeing approximately {DiskCleanupService.FormatSize(estBytes)}:\n\n" +
                listPreview + "\n\n" +
                "Safety Note:\n" +
                "• Your personal documents, games, and installed apps are never touched.\n" +
                "• In-use locked files are safely skipped without forcing.\n" +
                "• If Recycle Bin is checked, its deleted items will be permanently emptied.\n\n" +
                "Start cleanup now?"),
            L.T("Seçili Geçici Dosyaları Temizle — İşlem Bilgisi", "Clean Selected Temporary Files — Action Details"),
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2);

        if (confirm != DialogResult.Yes)
        {
            return;
        }

        var idsToClean = chosen.Select(c => c.Id).ToList();
        var enqueueResult = _taskQueue.Enqueue(new QueueJobRequest
        {
            DedupeKey = "cleanup:temp-categories",
            DisplayName = L.T($"Geçici Dosya Temizliği ({chosen.Count} kategori)", $"Temp File Cleanup ({chosen.Count} categories)"),
            JobType = QueueJobType.DiskCleanup,
            ExecuteAsync = async (onLog, onProgress, ct) =>
            {
                var outcome = await _diskCleanupService.CleanCategoriesAsync(idsToClean, onLog, onProgress, ct).ConfigureAwait(false);
                RefreshAfterCleanupSafe(idsToClean, outcome.Succeeded);
                return outcome;
            },
            OnStatusChanged = (status, _, _) => UpdateCategoriesStatusSafe(idsToClean, status)
        });

        if (enqueueResult.WasEnqueued)
        {
            _selectedCategories.Clear();
            RefreshCleanupListView();
            StatusMessageChanged?.Invoke(L.T($"Seçilen {chosen.Count} temizlik kategorisi merkezi sıraya eklendi.", $"Queued {chosen.Count} cleanup category(ies)."));
        }
        else if (enqueueResult.Status == QueueEnqueueStatus.DuplicateRejected)
        {
            StatusMessageChanged?.Invoke(L.T("Geçici dosya temizliği zaten işlem kuyruğunda.", "Temporary file cleanup is already queued."));
        }
    }

    private void EnqueueWinSxSCleanup()
    {
        var confirm = MessageBox.Show(
            this,
            L.T(
                "Bu işlem ne yapar?\n" +
                "Windows'un resmi DISM aracı (/Online /Cleanup-Image /StartComponentCleanup) ile eski Windows güncellemelerinden geriye kalan yedek bileşen dosyalarını temizler (çoğu sistemde 2–8 GB arası alan açabilir).\n\n" +
                "Güvenlik Notu:\n" +
                "• Kişisel dosyalarınıza, kurulu uygulamalarınıza ve ayarlarınıza dokunmaz.\n" +
                "• /ResetBase kullanılmaz; son Windows güncellemelerini geri alma seçeneği korunur.\n" +
                "• Disk hızına bağlı olarak birkaç dakika sürebilir ve merkezi kuyrukta sırayla çalışır.\n\n" +
                "WinSxS temizliğini sıraya eklemek istiyor musunuz?",
                "What does this do?\n" +
                "Uses Windows' official DISM tool (/Online /Cleanup-Image /StartComponentCleanup) to clean superseded Windows Update backup components (typically frees 2–8 GB).\n\n" +
                "Safety Note:\n" +
                "• Never touches your personal files, installed apps, or settings.\n" +
                "• /ResetBase is NOT used; recent Windows update rollback ability is preserved.\n" +
                "• May take several minutes depending on drive speed and runs serially in the queue.\n\n" +
                "Queue WinSxS cleanup now?"),
            L.T("WinSxS Eski Güncelleme Temizliği (DISM) — İşlem Bilgisi", "WinSxS Component Store Cleanup (DISM) — Action Details"),
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Information,
            MessageBoxDefaultButton.Button1);

        if (confirm != DialogResult.Yes)
        {
            return;
        }

        var enqueueResult = _taskQueue.Enqueue(new QueueJobRequest
        {
            DedupeKey = "cleanup:winsxs",
            DisplayName = L.T("WinSxS Bileşen Deposu Temizliği (DISM)", "WinSxS Component Store Cleanup (DISM)"),
            JobType = QueueJobType.DiskCleanup,
            ExecuteAsync = (onLog, onProgress, ct) => _diskCleanupService.RunWinSxSCleanupAsync(onLog, onProgress, ct)
        });

        if (enqueueResult.WasEnqueued)
        {
            StatusMessageChanged?.Invoke(L.T("WinSxS DISM temizliği merkezi sıraya eklendi.", "WinSxS DISM cleanup queued."));
        }
        else if (enqueueResult.Status == QueueEnqueueStatus.DuplicateRejected)
        {
            StatusMessageChanged?.Invoke(L.T("WinSxS temizliği zaten kuyrukta.", "WinSxS cleanup is already queued."));
        }
    }

    private void ToggleHibernationWithConfirmation()
    {
        if (!_hasScannedCleanupOnce)
        {
            return;
        }

        bool targetEnable = !_hibernationStatus.IsEnabled;

        string message = targetEnable
            ? L.T(
                "Bu işlem ne yapar?\n" +
                "Resmi Windows powercfg /h on komutuyla Hazırda Bekletme (Hibernate) ve Hızlı Başlatma özelliklerini yeniden açar.\n\n" +
                "Bilmeniz Gerekenler:\n" +
                "• Sistem diskinde RAM miktarına bağlı olarak C:\\hiberfil.sys dosyası yeniden oluşturulur.\n" +
                "• İstediğiniz zaman tekrar tek tıkla kapatabilirsiniz.\n\n" +
                "Hazırda Bekletme özelliğini açmak istiyor musunuz?",
                "What does this do?\n" +
                "Re-enables Windows Hibernation and Fast Startup via the official powercfg /h on command.\n\n" +
                "Good to know:\n" +
                "• C:\\hiberfil.sys will be recreated on your system drive based on your RAM size.\n" +
                "• You can disable it again with one click at any time.\n\n" +
                "Enable Hibernation now?")
            : L.T(
                "Bu işlem ne yapar?\n" +
                $"Resmi Windows powercfg /h off komutuyla Hazırda Bekletme özelliğini kapatır ve C:\\hiberfil.sys dosyasını kaldırarak yaklaşık {DiskCleanupService.FormatSize(_hibernationStatus.HiberFileSizeBytes)} disk alanı açar.\n\n" +
                "Bilmeniz Gerekenler:\n" +
                "• Masaüstü bilgisayarlarda güvenle kapatılabilir; istediğiniz zaman tek tıkla geri açabilirsiniz.\n" +
                "• Windows'un 'Hızlı Başlatma' ve 'Hazırda Beklet' seçenekleri devre dışı kalır (normal 'Uyku' modu çalışmaya devam eder).\n\n" +
                "Hazırda Bekletme'yi kapatıp bu alanı açmak istiyor musunuz?",
                "What does this do?\n" +
                $"Disables Hibernation via official powercfg /h off and removes C:\\hiberfil.sys, immediately freeing approximately {DiskCleanupService.FormatSize(_hibernationStatus.HiberFileSizeBytes)}.\n\n" +
                "Good to know:\n" +
                "• Completely safe on desktop PCs and reversible with one click at any time.\n" +
                "• Disables Windows 'Fast Startup' and 'Hibernate' (normal 'Sleep' mode continues working).\n\n" +
                "Disable Hibernation and free this space now?");

        var confirm = MessageBox.Show(
            this,
            message,
            targetEnable
                ? L.T("Hazırda Bekletme'yi Aç — İşlem Bilgisi", "Enable Hibernation — Action Details")
                : L.T("Hazırda Bekletme'yi Kapat — İşlem Bilgisi", "Disable Hibernation — Action Details"),
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2);

        if (confirm != DialogResult.Yes)
        {
            return;
        }

        var enqueueResult = _taskQueue.Enqueue(new QueueJobRequest
        {
            DedupeKey = "cleanup:hibernation",
            DisplayName = targetEnable
                ? L.T("Hazırda Bekletme'yi Aç (powercfg /h on)", "Enable Hibernation (powercfg /h on)")
                : L.T("Hazırda Bekletme'yi Kapat (hiberfil.sys)", "Disable Hibernation (hiberfil.sys)"),
            JobType = QueueJobType.DiskCleanup,
            ExecuteAsync = async (onLog, _, ct) =>
            {
                var outcome = await _diskCleanupService.SetHibernationEnabledAsync(targetEnable, onLog, ct).ConfigureAwait(false);
                var updated = await _diskCleanupService.GetHibernationStatusAsync(CancellationToken.None).ConfigureAwait(false);
                UpdateHibernationStatusSafe(updated);
                return outcome;
            }
        });

        if (enqueueResult.WasEnqueued)
        {
            StatusMessageChanged?.Invoke(targetEnable
                ? L.T("Hazırda Bekletme açma görevi sıraya eklendi.", "Enable Hibernation job queued.")
                : L.T("Hazırda Bekletme kapatma görevi sıraya eklendi.", "Disable Hibernation job queued."));
        }
        else if (enqueueResult.Status == QueueEnqueueStatus.DuplicateRejected)
        {
            StatusMessageChanged?.Invoke(L.T("Hazırda Bekletme görevi zaten kuyrukta.", "Hibernation task is already queued."));
        }
    }

    private void UpdateHibernationStatusSafe(HibernationStatus status)
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(() => UpdateHibernationStatusSafe(status));
            }
            catch
            {
                // Form kapanıyorsa geçilir.
            }
            return;
        }

        _hibernationStatus = status;
        UpdateHibernationButtonView();
    }

    private void UpdateHibernationButtonView()
    {
        _hibernationBtn.Enabled = _hasScannedCleanupOnce;
        if (_hibernationStatus.IsEnabled)
        {
            string sz = DiskCleanupService.FormatSize(_hibernationStatus.HiberFileSizeBytes);
            _hibernationBtn.ButtonText = L.T($"Hazırda Bekletme: {sz} — Kapat", $"Hibernation: {sz} — Disable");
            _hibernationBtn.BorderColorOverride = _theme.AmberAlert;
            _hibernationBtn.HoverFillOverride = _theme.AmberAlert;
            _hibernationBtn.HoverTextOverride = _theme.ButtonHoverText;
            _hibernationBtn.ForeColor = _theme.AmberAlert;
        }
        else
        {
            _hibernationBtn.ButtonText = L.T("Hazırda Bekletme: Kapalı — Aç", "Hibernation: Off — Enable");
            _hibernationBtn.BorderColorOverride = _theme.PhosphorSecondary;
            _hibernationBtn.HoverFillOverride = null;
            _hibernationBtn.HoverTextOverride = null;
            _hibernationBtn.ForeColor = _theme.PhosphorSecondary;
        }
    }

    private void UpdateCategoriesStatusSafe(IReadOnlyList<CleanupCategoryId> ids, QueueJobStatus status)
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(() => UpdateCategoriesStatusSafe(ids, status));
            }
            catch
            {
                // Form kapanıyorsa geçilir.
            }
            return;
        }

        (string text, Color col) = status switch
        {
            QueueJobStatus.Queued => (L.T("Sırada", "Queued"), _theme.AmberAlert),
            QueueJobStatus.Running => (L.T("Temizleniyor...", "Cleaning..."), _theme.PhosphorPrimary),
            QueueJobStatus.Completed => (L.T("Temizlendi", "Cleaned"), _theme.PhosphorSecondary),
            QueueJobStatus.Failed => (L.T("Hata", "Error"), _theme.CrimsonBright),
            QueueJobStatus.Cancelled => (L.T("İptal", "Cancelled"), _theme.PhosphorReadableMuted),
            _ => (L.T("Hazır", "Ready"), _theme.PhosphorReadableMuted)
        };

        foreach (var id in ids)
        {
            _categoryStatuses[id] = (text, col);
        }

        RefreshCleanupListView();
    }

    private void RefreshAfterCleanupSafe(IReadOnlyList<CleanupCategoryId> cleanedIds, bool succeeded)
    {
        if (IsDisposed || !succeeded)
        {
            return;
        }

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(async () => await ExecutePostCleanupRefreshAsync(cleanedIds));
            }
            catch
            {
                // Form kapanıyorsa geçilir.
            }
            return;
        }

        _ = ExecutePostCleanupRefreshAsync(cleanedIds);
    }

    private async Task ExecutePostCleanupRefreshAsync(IReadOnlyList<CleanupCategoryId> cleanedIds)
    {
        if (IsDisposed)
        {
            return;
        }

        await ScanCleanupSpaceAsync();
        if (IsDisposed)
        {
            return;
        }

        foreach (var id in cleanedIds)
        {
            _categoryStatuses[id] = (L.T("Temizlendi", "Cleaned"), _theme.PhosphorSecondary);
        }
        RefreshCleanupListView();
    }

    private void OnCleanupCategoryToggled(CleanupCategoryId id, bool isChecked)
    {
        if (isChecked)
        {
            _selectedCategories.Add(id);
        }
        else
        {
            _selectedCategories.Remove(id);
        }

        UpdateCleanupSelectionButton();
    }

    private void SetAllCleanupCategoriesChecked(bool isChecked)
    {
        _selectedCategories.Clear();
        if (isChecked)
        {
            foreach (var cat in _scannedCategories)
            {
                if (cat.IsAvailable)
                {
                    _selectedCategories.Add(cat.Id);
                }
            }
        }

        RefreshCleanupListView();
    }

    private void RefreshCleanupListView()
    {
        var rows = _scannedCategories.Select(cat =>
        {
            var (statusText, statusCol) = _categoryStatuses.TryGetValue(cat.Id, out var st)
                ? st
                : (cat.SizeBytes > 0 ? L.T("Temizlenebilir", "Cleanable") : L.T("Temiz", "Clean"),
                   cat.SizeBytes > 0 ? _theme.AmberAlert : _theme.PhosphorReadableMuted);

            return new CleanupListRow(
                cat,
                _selectedCategories.Contains(cat.Id),
                DiskCleanupService.FormatSize(cat.SizeBytes),
                cat.ItemCount.ToString("N0"),
                statusText,
                statusCol);
        }).ToList();

        _cleanupList.SetRows(rows);
        UpdateCleanupSelectionButton();
    }

    private void UpdateCleanupSelectionButton()
    {
        int count = _selectedCategories.Count;
        long selectedBytes = _scannedCategories
            .Where(c => _selectedCategories.Contains(c.Id))
            .Sum(c => c.SizeBytes);

        _cleanSelectedBtn.ButtonText = count > 0
            ? L.T($"Seçilenleri Temizle ({count} • {DiskCleanupService.FormatSize(selectedBytes)})", $"Clean Selected ({count} • {DiskCleanupService.FormatSize(selectedBytes)})")
            : L.T("Seçilenleri Temizle (0)", "Clean Selected (0)");
        _cleanSelectedBtn.Enabled = count > 0;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _toolTip.Dispose();
        }
        base.Dispose(disposing);
    }

    private sealed record CleanupListRow(
        CleanupCategoryScanItem Category,
        bool IsChecked,
        string SizeText,
        string CountText,
        string StatusText,
        Color StatusColor);

    /// <summary>
    /// Özel koyu kaydırma çubuklu, seçilebilir temizlik kategorileri listesi (g.Save/g.Restore ile sıfır GDI+ sızıntısı).
    /// </summary>
    private sealed class CogitatorCleanupList : CogitatorRowList<CleanupListRow>
    {
        public event Action<CleanupCategoryId, bool>? RowCheckToggled;

        public CogitatorCleanupList(CogitatorTheme theme) : base(theme)
        {
        }

        protected override void OnRowClick(int index, CleanupListRow row, int clicks)
        {
            if (!row.Category.IsAvailable)
            {
                return;
            }

            bool nextChecked = !row.IsChecked;
            _rows[index] = row with { IsChecked = nextChecked };
            Invalidate();
            RowCheckToggled?.Invoke(row.Category.Id, nextChecked);
        }

        protected override string GetRowToolTip(CleanupListRow row) =>
            L.T(
                $"{row.Category.DisplayName}\n{row.Category.Description}\nBoyut: {row.SizeText} ({row.CountText} öğe)",
                $"{row.Category.DisplayName}\n{row.Category.Description}\nSize: {row.SizeText} ({row.CountText} items)");

        protected override void DrawContent(Graphics g, Rectangle bounds, int contentW)
        {
            using (var hdrBg = new SolidBrush(_theme.CrtPanelBack))
            {
                g.FillRectangle(hdrBg, 1, 1, bounds.Width - 2, _headerHeight);
            }

            int checkColW = Math.Max(34, _theme.SmallMonoFont.Height * 2 + 10);
            int prefStatusW = Math.Max(96, (int)(contentW * 0.17));
            int prefSizeW = Math.Max(82, (int)(contentW * 0.14));
            int prefCountW = Math.Max(64, (int)(contentW * 0.10));
            var cols = Compute5Columns(contentW, checkColW, prefCountW, prefSizeW, prefStatusW);
            int xCheck = cols.X0, xName = cols.X1, nameColW = cols.W1;
            int xCount = cols.X2, countColW = cols.W2;
            int xSize = cols.X3, sizeColW = cols.W3;
            int xStatus = cols.X4, statusColW = cols.W4;

            var hdrFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(g, L.T("Seç", "Sel"), _theme.SmallMonoFont, new Rectangle(xCheck, 1, checkColW, _headerHeight), _theme.BrassBright, hdrFlags);
            TextRenderer.DrawText(g, L.T("Temizlik Kategorisi", "Cleanup Category"), _theme.SmallMonoFont, new Rectangle(xName, 1, nameColW, _headerHeight), _theme.BrassBright, hdrFlags);
            TextRenderer.DrawText(g, L.T("Öğe", "Items"), _theme.SmallMonoFont, new Rectangle(xCount, 1, countColW, _headerHeight), _theme.BrassBright, hdrFlags);
            TextRenderer.DrawText(g, L.T("Boyut", "Size"), _theme.SmallMonoFont, new Rectangle(xSize, 1, sizeColW, _headerHeight), _theme.BrassBright, hdrFlags);
            TextRenderer.DrawText(g, L.T("Durum", "Status"), _theme.SmallMonoFont, new Rectangle(xStatus, 1, statusColW, _headerHeight), _theme.BrassBright, hdrFlags);

            using (var sep = new Pen(_theme.BrassDark, 1f))
            {
                g.DrawLine(sep, 1, 1 + _headerHeight, bounds.Width - 2, 1 + _headerHeight);
            }

            if (_rows.Count == 0)
            {
                TextRenderer.DrawText(
                    g,
                    L.T("Kategorileri görmek için 'Alanı Tara' düğmesine tıklayın (hiçbir dosya onayınız olmadan silinmez).", "Click 'Scan Space' to inspect categories (no file is deleted without your confirmation)."),
                    _theme.SmallMonoFont,
                    new Rectangle(10, 1 + _headerHeight, Math.Max(10, bounds.Width - 20), Math.Max(20, ViewHeight - 2)),
                    _theme.PhosphorReadableMuted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            }
            else
            {
                ClipRows(g, contentW);

                const TextFormatFlags cellFlags = RowTextFlags;

                for (int i = FirstVisibleRow; i <= LastVisibleRow; i++)
                {
                    int y = 1 + _headerHeight + (i * _rowHeight) - _scrollY;
                    if (y + _rowHeight < _headerHeight || y > bounds.Height)
                    {
                        continue;
                    }

                    var row = _rows[i];
                    var rowRect = new Rectangle(1, y, contentW, _rowHeight);

                    Color bgColor = row.IsChecked
                        ? _theme.ActiveRowFill
                        : (i == _hoveredIndex ? _theme.HoverRowFill : _theme.InputSurface);

                    using (var rowBg = new SolidBrush(bgColor))
                    {
                        g.FillRectangle(rowBg, rowRect);
                    }

                    TextRenderer.DrawText(g, row.IsChecked ? "[✓]" : "[ ]", _theme.SmallMonoFont, new Rectangle(xCheck, y, checkColW, _rowHeight), row.IsChecked ? _theme.PhosphorPrimary : _theme.PhosphorDim, cellFlags);
                    TextRenderer.DrawText(g, row.Category.DisplayName, _theme.BodyFont, new Rectangle(xName, y, nameColW, _rowHeight), row.IsChecked || i == _hoveredIndex ? _theme.PhosphorPrimary : _theme.PhosphorSecondary, cellFlags);
                    TextRenderer.DrawText(g, row.CountText, _theme.SmallMonoFont, new Rectangle(xCount, y, countColW, _rowHeight), _theme.PhosphorReadableMuted, cellFlags);
                    TextRenderer.DrawText(g, row.SizeText, _theme.SmallMonoFont, new Rectangle(xSize, y, sizeColW, _rowHeight), _theme.BrassBright, cellFlags);
                    TextRenderer.DrawText(g, row.StatusText, _theme.SmallMonoFont, new Rectangle(xStatus, y, statusColW, _rowHeight), row.StatusColor, cellFlags);

                    using var div = new Pen(Color.FromArgb(65, _theme.PhosphorDim), 1f);
                    g.DrawLine(div, 1, y + _rowHeight - 1, contentW, y + _rowHeight - 1);
                }
            }
        }
    }
}
