using SistemKontrolMerkezi.Models;
using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

/// <summary>
/// WinUtil ekran düzenini (İnce Ayarlar 3 sütun + Yapılandırma &amp; Onarım 3 sütun + canlı etki rehberi)
/// 4 temaya uyumlu şekilde sunan Gelişmiş Menü paneli.
/// </summary>
public sealed class AdvancedPanel : UserControl
{
    private readonly CogitatorTheme _theme;
    private readonly IAdvancedSystemService _service;
    private readonly ITaskQueueService _taskQueue;

    private readonly CogitatorButton _tweaksTabBtn;
    private readonly CogitatorButton _configTabBtn;
    private readonly Control _tweaksPage;
    private readonly Control _configPage;

    private readonly Label _detailTitleLabel;
    private readonly Label _detailBodyLabel;

    private readonly Dictionary<string, CheckBox> _tweakChecks = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, AdvancedTweakItem> _tweakById = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, CheckBox> _featureChecks = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, WindowsFeatureItem> _featureById = new(StringComparer.OrdinalIgnoreCase);

    private readonly CogitatorButton _applyTweaksBtn;
    private readonly CogitatorButton _revertTweaksBtn;
    private readonly CogitatorButton _installFeaturesBtn;
    private bool _suppressCheckEvents;

    public event Action<string>? StatusMessageChanged;

    public AdvancedPanel(
        CogitatorTheme theme,
        IAdvancedSystemService service,
        ITaskQueueService taskQueue)
    {
        _theme = theme;
        _service = service;
        _taskQueue = taskQueue;

        DoubleBuffered = true;
        BackColor = _theme.CrtScreenBack;
        ForeColor = _theme.PhosphorPrimary;
        Font = _theme.BodyFont;

        int barHeight = Math.Max(26, _theme.BodyFont.Height + 11);
        int detailHeight = Math.Max(136, _theme.BodyFont.Height * 7 + 34);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, barHeight + 6));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, detailHeight));

        // --- Üst Sekme Çubuğu (WinUtil: Tweaks | Config) ---
        var tabBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 5)
        };
        tabBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        tabBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        tabBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        tabBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        int tweakCount = _service.GetTweaks().Count;
        int fixCount = GetSystemFixes().Length;
        int configCount = _service.GetOptionalFeatures().Count + fixCount + _service.GetLegacyPanels().Count;

        _tweaksTabBtn = CreateActionButton(L.T($"İnce Ayarlar ({tweakCount})", $"Tweaks ({tweakCount})"), barHeight);
        _tweaksTabBtn.Click += (_, _) => SelectPage(0);

        _configTabBtn = CreateActionButton(L.T($"Yapılandırma & Onarım ({configCount})", $"Config & Fixes ({configCount})"), barHeight);
        _configTabBtn.Click += (_, _) => SelectPage(1);

        var legendLabel = new Label
        {
            Text = L.T("[●] = Şu an sistemde uygulanmış  |  Fareyle üzerine gelin: 'Ne yapar / kapatırsam ne olur?'",
                "[●] = Currently applied on this PC  |  Hover any item to read what it does"),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleRight,
            Font = _theme.SmallMonoFont,
            ForeColor = _theme.AmberAlert,
            BackColor = Color.Transparent,
            AutoEllipsis = true,
            Margin = Padding.Empty
        };

        tabBar.Controls.Add(_tweaksTabBtn, 0, 0);
        tabBar.Controls.Add(_configTabBtn, 1, 0);
        tabBar.Controls.Add(legendLabel, 2, 0);

        // --- Alt Canlı Açıklama & Etki Paneli ---
        var detailFrame = new CogitatorCrtPanel(_theme, enableVignette: false, borderColor: _theme.BrassBright)
        {
            Dock = DockStyle.Fill,
            BackColor = _theme.CrtPanelBack,
            Padding = new Padding(10, 7, 10, 7),
            Margin = new Padding(0, 6, 0, 0)
        };
        var detailLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent
        };
        detailLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        detailLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        detailLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        _detailTitleLabel = new Label
        {
            Text = L.T("Bir ayarın veya aracın üzerine gelin — ayrıntılı etkisi burada görünür.",
                "Hover or click any tweak or tool — its detailed effect appears here."),
            AutoSize = false,
            Dock = DockStyle.Fill,
            Height = _theme.BodyBoldFont.Height + 4,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = _theme.BodyBoldFont,
            ForeColor = _theme.BrassBright,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 4)
        };
        var detailBodyScroll = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = _theme.CrtPanelBack
        };
        detailBodyScroll.HorizontalScroll.Enabled = false;
        detailBodyScroll.HorizontalScroll.Visible = false;
        _detailBodyLabel = new Label
        {
            Text = L.T("Her öğenin ne işe yaradığı, uygularsanız veya kapatırsanız bilgisayarınızda nelerin değişeceği ve nasıl varsayılana döndürülebileceği burada sade Türkçeyle açıklanır.",
                "Every item explains what it does, what changes on your PC if applied or disabled, and how to restore Windows defaults."),
            AutoSize = true,
            Dock = DockStyle.Top,
            Font = _theme.SmallMonoFont,
            ForeColor = _theme.PhosphorPrimary,
            BackColor = _theme.CrtPanelBack
        };
        void SyncDetailBodyWidth()
        {
            int maxW = Math.Max(120, detailBodyScroll.ClientSize.Width - 6);
            if (_detailBodyLabel.MaximumSize.Width != maxW)
                _detailBodyLabel.MaximumSize = new Size(maxW, 0);
        }
        detailBodyScroll.ClientSizeChanged += (_, _) => SyncDetailBodyWidth();
        detailBodyScroll.Layout += (_, _) => SyncDetailBodyWidth();
        detailBodyScroll.HandleCreated += (_, _) => SyncDetailBodyWidth();
        detailBodyScroll.Controls.Add(_detailBodyLabel);
        detailLayout.RowStyles[0] = new RowStyle(SizeType.Absolute, _theme.BodyBoldFont.Height + 8);
        detailLayout.Controls.Add(_detailTitleLabel, 0, 0);
        detailLayout.Controls.Add(detailBodyScroll, 0, 1);
        detailFrame.Controls.Add(detailLayout);

        // --- 2 Ana Sayfa (WinUtil düzeni) ---
        (_tweaksPage, _applyTweaksBtn, _revertTweaksBtn) = BuildTweaksPage(barHeight);
        (_configPage, _installFeaturesBtn) = BuildConfigPage(barHeight);

        var host = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = _theme.CrtScreenBack,
            Margin = Padding.Empty
        };
        _tweaksPage.Dock = DockStyle.Fill;
        _configPage.Dock = DockStyle.Fill;
        host.Controls.Add(_tweaksPage);
        host.Controls.Add(_configPage);

        root.Controls.Add(tabBar, 0, 0);
        root.Controls.Add(host, 0, 1);
        root.Controls.Add(detailFrame, 0, 2);
        Controls.Add(root);

        RefreshAppliedMarkers();
        SelectPage(0);
    }

    private void SelectPage(int index)
    {
        _tweaksPage.Visible = index == 0;
        _configPage.Visible = index == 1;
        _tweaksTabBtn.IsActiveHighlight = index == 0;
        _configTabBtn.IsActiveHighlight = index == 1;
    }

    private (Control Page, CogitatorButton ApplyBtn, CogitatorButton RevertBtn) BuildTweaksPage(int barHeight)
    {
        var page = new TableLayoutPanel
        {
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, (barHeight * 2) + 12));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        // --- Ön Ayarlar (Presets) + Uygula / Geri Al Çubuğu (2 satır: dar pencerede taşmayı önler) ---
        var toolBarHost = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 5)
        };
        toolBarHost.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        toolBarHost.RowStyles.Add(new RowStyle(SizeType.Absolute, barHeight + 3));
        toolBarHost.RowStyles.Add(new RowStyle(SizeType.Absolute, barHeight + 3));

        var presetBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            ColumnCount = 7,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 3)
        };
        for (int i = 0; i < 5; i++) presetBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        presetBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        presetBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        presetBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        presetBar.Controls.Add(new Label
        {
            Text = L.T("Ön Ayarlar:", "Presets:"),
            AutoSize = true,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = _theme.BodyBoldFont,
            ForeColor = _theme.BrassBright,
            BackColor = Color.Transparent,
            UseMnemonic = false,
            Margin = new Padding(0, 0, 5, 0)
        }, 0, 0);

        var stdBtn = CreateActionButton(L.T("Standart", "Standard"), barHeight);
        stdBtn.Click += (_, _) => ApplyPreset("Standard");
        AttachHoverDetail(stdBtn, L.T("Standart Ön Ayar (Önerilen)", "Standard Preset (Recommended)"),
            L.T("WinUtil'in çoğu masaüstü ve dizüstü bilgisayar için önerdiği güvenli 9 temel ince ayarı işaretler (hemen uygulamaz, önce inceleyebilirsiniz).",
                "Checks WinUtil's 9 recommended safe essential tweaks without applying them immediately."));

        var minBtn = CreateActionButton(L.T("Minimal", "Minimal"), barHeight);
        minBtn.Click += (_, _) => ApplyPreset("Minimal");
        AttachHoverDetail(minBtn, L.T("Minimal Ön Ayar", "Minimal Preset"),
            L.T("Yalnızca en hafif 4 gizlilik ve hizmet ayarını (Telemetri, Tüketici Özellikleri, WPBT, Hizmetler) seçer.",
                "Selects only the 4 lightest privacy & service tweaks."));

        var advBtn = CreateActionButton(L.T("Gelişmiş", "Advanced"), barHeight);
        advBtn.BorderColorOverride = _theme.AmberAlert;
        advBtn.Click += (_, _) => ApplyPreset("Advanced");
        AttachHoverDetail(advBtn, L.T("Gelişmiş Ön Ayar", "Advanced Preset"),
            L.T("Standart ayarlara ek olarak Widget, Copilot/AI, Klasik Sağ Tık Menüsü ve Store arama önerilerini de seçer.",
                "Selects Standard tweaks plus Widgets, Copilot/AI, Classic Context Menu, and Store Search."));

        var clearBtn = CreateActionButton(L.T("Temizle", "Clear"), barHeight);
        clearBtn.Click += (_, _) => ClearTweakSelection();

        var refreshBtn = CreateActionButton(L.T("Yenile", "Refresh"), barHeight);
        refreshBtn.Margin = Padding.Empty;
        refreshBtn.Click += (_, _) => RefreshAppliedMarkers();

        presetBar.Controls.Add(stdBtn, 1, 0);
        presetBar.Controls.Add(minBtn, 2, 0);
        presetBar.Controls.Add(advBtn, 3, 0);
        presetBar.Controls.Add(clearBtn, 4, 0);
        presetBar.Controls.Add(refreshBtn, 6, 0);

        var actionBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        actionBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        actionBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actionBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actionBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var applyBtn = CreateActionButton(L.T("Seçilenleri Uygula (0)", "Run Tweaks (0)"), barHeight, isPrimary: true);
        applyBtn.IsActiveHighlight = true;
        applyBtn.Enabled = false;
        applyBtn.Click += (_, _) => EnqueueSelectedTweaks(revert: false);

        var revertBtn = CreateActionButton(L.T("Varsayılana Döndür (0)", "Undo Tweaks (0)"), barHeight);
        revertBtn.BorderColorOverride = _theme.AmberAlert;
        revertBtn.Enabled = false;
        revertBtn.Margin = Padding.Empty;
        revertBtn.Click += (_, _) => EnqueueSelectedTweaks(revert: true);

        actionBar.Controls.Add(applyBtn, 1, 0);
        actionBar.Controls.Add(revertBtn, 2, 0);

        toolBarHost.Controls.Add(presetBar, 0, 0);
        toolBarHost.Controls.Add(actionBar, 0, 1);
        var toolBar = toolBarHost;

        // --- WinUtil 3 Sütunlu İnce Ayar Izgarası ---
        var cols = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        cols.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        cols.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34f));
        cols.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        cols.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var tweaks = _service.GetTweaks();
        var col1 = BuildTweakColumn(
            L.T("TEMEL İNCE AYARLAR (Güvenli)", "ESSENTIAL TWEAKS (Safe)"),
            _theme.PhosphorPrimary,
            tweaks.Where(t => t.Group == AdvancedTweakGroup.Essential),
            new Padding(0, 0, 5, 0));

        var col2 = BuildTweakColumn(
            L.T("GELİŞMİŞ İNCE AYARLAR — DİKKAT", "ADVANCED TWEAKS — CAUTION"),
            _theme.AmberAlert,
            tweaks.Where(t => t.Group == AdvancedTweakGroup.Advanced),
            new Padding(3, 0, 3, 0),
            includePerfPlans: true,
            barHeight: barHeight);

        var col3 = BuildTweakColumn(
            L.T("TERCİHLERİ ÖZELLEŞTİR", "CUSTOMIZE PREFERENCES"),
            _theme.BrassBright,
            tweaks.Where(t => t.Group == AdvancedTweakGroup.Customize),
            new Padding(5, 0, 0, 0));

        cols.Controls.Add(col1, 0, 0);
        cols.Controls.Add(col2, 1, 0);
        cols.Controls.Add(col3, 2, 0);

        page.Controls.Add(toolBar, 0, 0);
        page.Controls.Add(cols, 0, 1);
        return (page, applyBtn, revertBtn);
    }

    private Control BuildTweakColumn(
        string title,
        Color headerColor,
        IEnumerable<AdvancedTweakItem> items,
        Padding margin,
        bool includePerfPlans = false,
        int barHeight = 28)
    {
        var frame = new CogitatorCrtPanel(_theme, enableVignette: false, borderColor: _theme.BrassDark)
        {
            Dock = DockStyle.Fill,
            BackColor = _theme.InputSurface,
            Padding = new Padding(8, 6, 6, 6),
            Margin = margin
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        layout.Controls.Add(new Label
        {
            Text = title,
            AutoSize = false,
            Dock = DockStyle.Fill,
            Height = _theme.BodyBoldFont.Height + 6,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            UseMnemonic = false,
            Font = _theme.BodyBoldFont,
            ForeColor = headerColor,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 6)
        }, 0, 0);

        var scroll = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = _theme.InputSurface
        };
        scroll.HorizontalScroll.Enabled = false;
        scroll.HorizontalScroll.Visible = false;

        var stack = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Dock = DockStyle.Top,
            BackColor = _theme.InputSurface
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        var colChecks = new List<CheckBox>();
        int rowIdx = 0;
        foreach (var item in items)
        {
            _tweakById[item.Id] = item;
            var cb = new CheckBox
            {
                Text = L.T(item.NameTr, item.NameEn),
                AutoSize = true,
                Dock = DockStyle.Top,
                Font = _theme.SmallMonoFont,
                ForeColor = _theme.PhosphorSecondary,
                BackColor = _theme.InputSurface,
                Cursor = Cursors.Hand,
                Padding = new Padding(2, 2, 2, 2),
                Margin = new Padding(0, 1, 0, 2)
            };
            cb.MouseEnter += (_, _) => ShowTweakDetail(item);
            cb.CheckedChanged += (_, _) =>
            {
                if (_suppressCheckEvents) return;
                if (cb.Checked)
                {
                    EnforceMutualExclusion(item.Id);
                }
                ShowTweakDetail(item);
                UpdateTweakSelectionButtons();
            };

            _tweakChecks[item.Id] = cb;
            colChecks.Add(cb);
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            stack.Controls.Add(cb, 0, rowIdx++);
        }

        if (includePerfPlans)
        {
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            stack.Controls.Add(new Label
            {
                Text = L.T("PERFORMANS PLANLARI (Masaüstü)", "PERFORMANCE PLANS (Desktop)"),
                AutoSize = true,
                Font = _theme.BodyBoldFont,
                ForeColor = _theme.BrassBright,
                BackColor = _theme.InputSurface,
                Margin = new Padding(0, 10, 0, 4)
            }, 0, rowIdx++);

            var addUlt = CreateColumnButton(L.T("Nihai Performans Planını Ekle", "Add Ultimate Performance Plan"), barHeight);
            addUlt.Margin = new Padding(0, 2, 4, 4);
            addUlt.Click += (_, _) => EnqueueSingleAction("advanced-fix:ult-add", L.T("Nihai Performans Ekle", "Add Ultimate Performance"),
                (log, ct) => _service.AddUltimatePerformancePlanAsync(log, ct));
            AttachHoverDetail(addUlt, L.T("Nihai Performans Güç Planı Ekle", "Add Ultimate Performance Plan"),
                L.T("Windows'un gizli 'Nihai Performans' güç şemasını sisteme ekler (masaüstü bilgisayarlar içindir; dizüstü pillerinde önerilmez).",
                    "Unlocks the hidden Windows Ultimate Performance power scheme (recommended for desktops, not laptops)."));

            var remUlt = CreateColumnButton(L.T("Nihai Performans Planını Kaldır", "Remove Ultimate Performance Plan"), barHeight);
            remUlt.Margin = new Padding(0, 0, 4, 4);
            remUlt.Click += (_, _) => EnqueueSingleAction("advanced-fix:ult-remove", L.T("Nihai Performans Kaldır", "Remove Ultimate Performance"),
                (log, ct) => _service.RemoveUltimatePerformancePlanAsync(log, ct));
            AttachHoverDetail(remUlt, L.T("Nihai Performans Güç Planını Kaldır", "Remove Ultimate Performance Plan"),
                L.T("Dengeli güç planına geçiş yapıp eklenmiş Nihai Performans şemalarını kaldırır.",
                    "Switches back to Balanced and removes Ultimate Performance schemes."));

            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            stack.Controls.Add(addUlt, 0, rowIdx++);
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            stack.Controls.Add(remUlt, 0, rowIdx++);
        }

        scroll.ClientSizeChanged += (_, _) => ConstrainColumnWidth(scroll, stack, colChecks);
        scroll.Layout += (_, _) => ConstrainColumnWidth(scroll, stack, colChecks);
        scroll.HandleCreated += (_, _) => ConstrainColumnWidth(scroll, stack, colChecks);
        scroll.Controls.Add(stack);
        layout.Controls.Add(scroll, 0, 1);
        frame.Controls.Add(layout);
        return frame;
    }

    private (Control Page, CogitatorButton InstallFeaturesBtn) BuildConfigPage(int barHeight)
    {
        var cols = new TableLayoutPanel
        {
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        cols.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        cols.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34f));
        cols.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        cols.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        // --- Sütun 1: Windows Özellikleri (Features) ---
        var featFrame = CreateColumnFrame(L.T("WİNDOWS ÖZELLİKLERİ (DISM)", "WINDOWS FEATURES (DISM)").Replace("WİNDOWS", "WINDOWS"), _theme.PhosphorPrimary, new Padding(0, 0, 5, 0), out var featStack);
        int fRow = 0;
        foreach (var feat in _service.GetOptionalFeatures())
        {
            _featureById[feat.Id] = feat;
            var cb = new CheckBox
            {
                Text = L.T(feat.NameTr, feat.NameEn),
                AutoSize = true,
                Dock = DockStyle.Top,
                Font = _theme.SmallMonoFont,
                ForeColor = _theme.PhosphorSecondary,
                BackColor = Color.Transparent,
                Cursor = Cursors.Hand,
                Padding = new Padding(2),
                Margin = new Padding(0, 2, 0, 4)
            };
            cb.MouseEnter += (_, _) => ShowGenericDetail(L.T($"Windows Özelliği: {feat.NameTr}", $"Windows Feature: {feat.NameEn}"),
                L.T($"{feat.DescriptionTr}\n\nEtkinleştirirseniz ne olur? Windows DISM üzerinden resmi bileşeni kurar; bazı özellikler (WSL, Hyper-V, Sandbox) kurulum sonrası yeniden başlatma gerektirir.",
                    $"{feat.DescriptionEn}\n\nWhat happens? Enables the official Windows component via DISM; some features require a restart."));
            cb.CheckedChanged += (_, _) => UpdateFeatureButton();
            _featureChecks[feat.Id] = cb;
            featStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            featStack.Controls.Add(cb, 0, fRow++);
        }

        var installFeatBtn = CreateColumnButton(L.T("Seçilen Özellikleri Kur (0)", "Install Features (0)"), barHeight, isPrimary: true);
        installFeatBtn.IsActiveHighlight = true;
        installFeatBtn.Enabled = false;
        installFeatBtn.Margin = new Padding(0, 10, 4, 4);
        installFeatBtn.Click += (_, _) => EnqueueSelectedFeatures();
        featStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        featStack.Controls.Add(installFeatBtn, 0, fRow);

        // --- Sütun 2: Sistem Onarımları (Fixes) ---
        var fixFrame = CreateColumnFrame(L.T("SİSTEM DÜZELTMELERİ (Fixes)", "SYSTEM FIXES"), _theme.AmberAlert, new Padding(3, 0, 3, 0), out var fixStack);
        var fixes = GetSystemFixes();

        int fixRow = 0;
        foreach (var fix in fixes)
        {
            var btn = CreateColumnButton(L.T(fix.NameTr, fix.NameEn), barHeight);
            btn.Margin = new Padding(0, 2, 4, 4);
            btn.Click += (_, _) => EnqueueSingleAction($"advanced-fix:{fix.Id}", L.T(fix.NameTr, fix.NameEn), fix.Run);
            AttachHoverDetail(btn, L.T($"Sistem Onarımı: {fix.NameTr}", $"System Fix: {fix.NameEn}"), L.T(fix.DescTr, fix.DescEn));
            fixStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            fixStack.Controls.Add(btn, 0, fixRow++);
        }

        // --- Sütun 3: Klasik Windows Panelleri (Legacy Windows Panels) ---
        var panelFrame = CreateColumnFrame(L.T("KLASİK WINDOWS PANELLERİ", "LEGACY WINDOWS PANELS"), _theme.BrassBright, new Padding(5, 0, 0, 0), out var panelStack);
        int pRow = 0;
        foreach (var lp in _service.GetLegacyPanels())
        {
            var btn = CreateColumnButton(L.T(lp.NameTr, lp.NameEn), barHeight);
            btn.Margin = new Padding(0, 2, 4, 3);
            btn.Click += (_, _) =>
            {
                if (_service.LaunchLegacyPanel(lp, out string err))
                    StatusMessageChanged?.Invoke(L.T($"Açıldı: {lp.NameTr}", $"Opened: {lp.NameEn}"));
                else
                    StatusMessageChanged?.Invoke(L.T($"Açılamadı: {err}", $"Could not open: {err}"));
            };
            AttachHoverDetail(btn, L.T($"Klasik Panel: {lp.NameTr}", $"Legacy Panel: {lp.NameEn}"), L.T(lp.DescriptionTr, lp.DescriptionEn));
            panelStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            panelStack.Controls.Add(btn, 0, pRow++);
        }

        cols.Controls.Add(featFrame, 0, 0);
        cols.Controls.Add(fixFrame, 1, 0);
        cols.Controls.Add(panelFrame, 2, 0);
        return (cols, installFeatBtn);
    }

    private Control CreateColumnFrame(string title, Color headerColor, Padding margin, out TableLayoutPanel stack)
    {
        var frame = new CogitatorCrtPanel(_theme, enableVignette: false, borderColor: _theme.BrassDark)
        {
            Dock = DockStyle.Fill,
            BackColor = _theme.InputSurface,
            Padding = new Padding(8, 6, 6, 6),
            Margin = margin
        };
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        layout.Controls.Add(new Label
        {
            Text = title,
            AutoSize = false,
            Dock = DockStyle.Fill,
            Height = _theme.BodyBoldFont.Height + 6,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            UseMnemonic = false,
            Font = _theme.BodyBoldFont,
            ForeColor = headerColor,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 6)
        }, 0, 0);

        var scroll = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = _theme.InputSurface
        };
        scroll.HorizontalScroll.Enabled = false;
        scroll.HorizontalScroll.Visible = false;
        var localStack = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Dock = DockStyle.Top,
            BackColor = _theme.InputSurface
        };
        localStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        scroll.ClientSizeChanged += (_, _) => ConstrainColumnWidth(scroll, localStack, localStack.Controls.OfType<CheckBox>());
        scroll.Layout += (_, _) => ConstrainColumnWidth(scroll, localStack, localStack.Controls.OfType<CheckBox>());
        scroll.HandleCreated += (_, _) => ConstrainColumnWidth(scroll, localStack, localStack.Controls.OfType<CheckBox>());
        stack = localStack;

        scroll.Controls.Add(localStack);
        layout.Controls.Add(scroll, 0, 1);
        frame.Controls.Add(layout);
        return frame;
    }

    private (string Id, string NameTr, string NameEn, string DescTr, string DescEn, Func<Action<string>?, CancellationToken, Task<QueueJobOutcome>> Run)[] GetSystemFixes() =>
    [
        ("restore-point", "Sistem Geri Yükleme Noktası Oluştur", "Create System Restore Point",
            "İnce ayar veya onarım öncesi sistemin o anki yedeğini alır. Sorun çıkarsa Windows'u bu noktaya döndürebilirsiniz.",
            "Creates a Windows System Restore checkpoint before making changes.",
            (log, ct) => _service.CreateRestorePointAsync(log, ct)),
        ("wu-reset", "Windows Update Hizmetlerini Sıfırla", "Reset Windows Update Services",
            "Takılan Windows güncelleme indirmelerini çözmek için wuauserv, bits ve cryptsvc hizmetlerini güvenli şekilde yeniden başlatır.",
            "Safely stops and restarts wuauserv, bits, and cryptsvc services to unblock stalled updates.",
            (log, ct) => _service.ResetWindowsUpdateComponentsAsync(log, ct)),
        ("winget-refresh", "Winget Kaynaklarını Yenile", "Refresh Winget Sources",
            "Winget arama veya kurulum hatalarında yerel paket kaynağı önbelleğini günceller.",
            "Refreshes local Winget package source indexes when searches or installs fail.",
            (log, ct) => _service.RefreshWingetSourcesAsync(log, ct)),
        ("ntp-sync", "Saat ve NTP Eşitle (w32tm)", "Synchronize Clock (NTP)",
            "Windows Saat hizmetini başlatıp bilgisayar saatini internet saat sunucusuyla anında eşitler.",
            "Starts Windows Time and resynchronizes the system clock with NTP.",
            (log, ct) => _service.ResyncTimeAsync(log, ct)),
        ("f8-on", "Klasik F8 Önyükleme Kurtarmayı Aç", "Enable Legacy F8 Boot Recovery",
            "Açılışta F8 tuşuyla klasik Güvenli Mod kurtarma menüsüne erişimi açar.",
            "Enables the classic F8 Safe Mode boot menu via bcdedit.",
            (log, ct) => _service.SetLegacyF8BootMenuAsync(true, log, ct)),
        ("f8-off", "Standart Önyükleme Menüsüne Dön", "Restore Standard Boot Menu",
            "Önyükleme menüsü ilkesini Windows varsayılanına (standard) geri döndürür.",
            "Restores the default Windows standard boot menu policy.",
            (log, ct) => _service.SetLegacyF8BootMenuAsync(false, log, ct))
    ];

    private void EnforceMutualExclusion(string selectedId)
    {
        string? conflictingId = selectedId switch
        {
            "WPFTweaksIPv46" => "WPFTweaksDisableIPv6",
            "WPFTweaksDisableIPv6" => "WPFTweaksIPv46",
            "WPFToggleStandbyFix" => "WPFToggleS3Sleep",
            "WPFToggleS3Sleep" => "WPFToggleStandbyFix",
            _ => null
        };

        if (conflictingId is null || !_tweakChecks.TryGetValue(conflictingId, out var other) || !other.Checked)
        {
            return;
        }

        _suppressCheckEvents = true;
        try
        {
            other.Checked = false;
        }
        finally
        {
            _suppressCheckEvents = false;
        }
    }

    private static void ConstrainColumnWidth(Panel scroll, TableLayoutPanel stack, IEnumerable<CheckBox> checks)
    {
        int avail = Math.Max(120, scroll.ClientSize.Width - 6);
        if (stack.MaximumSize.Width != avail)
        {
            stack.MaximumSize = new Size(avail, 0);
        }

        int cbMax = Math.Max(100, avail - 4);
        foreach (var cb in checks)
        {
            if (cb.MaximumSize.Width != cbMax)
            {
                cb.MaximumSize = new Size(cbMax, 0);
            }
        }
    }

    private CogitatorButton CreateColumnButton(string text, int height, bool isPrimary = false) => new(_theme, text)
    {
        AutoSize = false,
        Dock = DockStyle.Top,
        Height = height,
        MinimumSize = new Size(0, height),
        IsPrimaryAction = isPrimary
    };

    private CogitatorButton CreateActionButton(string text, int height, bool isPrimary = false) => new(_theme, text)
    {
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Height = height,
        MinimumSize = new Size(0, height),
        IsPrimaryAction = isPrimary,
        Margin = new Padding(0, 0, 5, 0)
    };

    private void AttachHoverDetail(Control control, string title, string body)
    {
        control.MouseEnter += (_, _) => ShowGenericDetail(title, body);
    }

    private void ShowGenericDetail(string title, string body)
    {
        _detailTitleLabel.Text = title;
        _detailBodyLabel.Text = body;
    }

    private void ShowTweakDetail(AdvancedTweakItem item)
    {
        bool applied = _service.IsTweakApplied(item);
        string state = applied ? L.T("Uygulandı", "Applied") : L.T("Varsayılan", "Default");
        string group = item.Group switch
        {
            AdvancedTweakGroup.Essential => L.T("Temel İnce Ayar", "Essential Tweak"),
            AdvancedTweakGroup.Advanced => L.T("Gelişmiş — DİKKAT", "Advanced — CAUTION"),
            _ => L.T("Tercih Özelleştirme", "Customize Preference")
        };
        _detailTitleLabel.Text = $"[{group}] {L.T(item.NameTr, item.NameEn)}  —  {L.T("Durum", "Status")}: {state}";
        _detailBodyLabel.Text =
            $"{L.T("Ne yapar:", "What it does:")} {L.T(item.DescriptionTr, item.DescriptionEn)}\n" +
            $"{L.T(item.ImpactTr, item.ImpactEn)}\n" +
            $"{L.T("Geri alma:", "Undo:")} {L.T(item.RevertNoteTr, item.RevertNoteEn)}";
    }

    private void ApplyPreset(string presetName)
    {
        var ids = _service.GetPresetTweakIds(presetName);
        _suppressCheckEvents = true;
        try
        {
            foreach (var (id, cb) in _tweakChecks)
            {
                cb.Checked = ids.Contains(id);
            }
        }
        finally
        {
            _suppressCheckEvents = false;
        }

        UpdateTweakSelectionButtons();
        StatusMessageChanged?.Invoke(L.T($"'{presetName}' ön ayarı seçildi ({ids.Count} öğe). Önce inceleyip sonra 'Seçilenleri Uygula' düğmesine basın.",
            $"Selected '{presetName}' preset ({ids.Count} items). Review and click 'Run Tweaks' when ready."));
    }

    private void ClearTweakSelection()
    {
        _suppressCheckEvents = true;
        try
        {
            foreach (var cb in _tweakChecks.Values) cb.Checked = false;
        }
        finally
        {
            _suppressCheckEvents = false;
        }
        UpdateTweakSelectionButtons();
    }

    private void RefreshAppliedMarkers()
    {
        if (IsDisposed || Disposing)
        {
            return;
        }

        foreach (var (id, cb) in _tweakChecks)
        {
            if (cb.IsDisposed || !_tweakById.TryGetValue(id, out var item)) continue;
            bool applied = _service.IsTweakApplied(item);
            string name = L.T(item.NameTr, item.NameEn);
            cb.Text = applied ? $"[●] {name}" : name;
            cb.ForeColor = applied ? _theme.PhosphorPrimary : _theme.PhosphorSecondary;
        }
    }

    private void UpdateTweakSelectionButtons()
    {
        int count = _tweakChecks.Values.Count(c => c.Checked);
        _applyTweaksBtn.ButtonText = L.T($"Seçilenleri Uygula ({count})", $"Run Tweaks ({count})");
        _revertTweaksBtn.ButtonText = L.T($"Varsayılana Döndür ({count})", $"Undo Tweaks ({count})");
        _applyTweaksBtn.Enabled = count > 0;
        _revertTweaksBtn.Enabled = count > 0;
    }

    private void UpdateFeatureButton()
    {
        int count = _featureChecks.Values.Count(c => c.Checked);
        _installFeaturesBtn.ButtonText = L.T($"Seçilen Özellikleri Kur ({count})", $"Install Features ({count})");
        _installFeaturesBtn.Enabled = count > 0;
    }

    private void EnqueueSelectedTweaks(bool revert)
    {
        var selected = _tweakChecks
            .Where(kv => kv.Value.Checked && _tweakById.ContainsKey(kv.Key))
            .Select(kv => _tweakById[kv.Key])
            .ToList();
        if (selected.Count == 0) return;

        int queued = 0;
        foreach (var item in selected)
        {
            string key = $"{(revert ? "advanced-revert" : "advanced-apply")}:{item.Id}";
            var req = new QueueJobRequest
            {
                DedupeKey = key,
                DisplayName = revert
                    ? L.T($"Geri Al: {item.NameTr}", $"Undo: {item.NameEn}")
                    : L.T($"Uygula: {item.NameTr}", $"Apply: {item.NameEn}"),
                JobType = QueueJobType.SystemRepair,
                ExecuteAsync = (log, _, ct) => revert
                    ? _service.RevertTweakAsync(item, log, ct)
                    : _service.ApplyTweakAsync(item, log, ct),
                OnStatusChanged = (status, _, _) =>
                {
                    if (status is QueueJobStatus.Completed or QueueJobStatus.Failed && !IsDisposed && IsHandleCreated)
                    {
                        try { BeginInvoke(RefreshAppliedMarkers); } catch { }
                    }
                }
            };
            if (_taskQueue.Enqueue(req).Status == QueueEnqueueStatus.Enqueued) queued++;
        }

        ClearTweakSelection();
        StatusMessageChanged?.Invoke(revert
            ? L.T($"{queued} ince ayar geri alma işlemi kuyruğa eklendi.", $"Queued {queued} tweak undo operation(s).")
            : L.T($"{queued} ince ayar uygulama işlemi kuyruğa eklendi.", $"Queued {queued} tweak operation(s)."));
    }

    private void EnqueueSelectedFeatures()
    {
        var selected = _featureChecks
            .Where(kv => kv.Value.Checked && _featureById.ContainsKey(kv.Key))
            .Select(kv => _featureById[kv.Key])
            .ToList();
        if (selected.Count == 0) return;

        int queued = 0;
        foreach (var feat in selected)
        {
            var req = new QueueJobRequest
            {
                DedupeKey = $"advanced-feature:{feat.Id}",
                DisplayName = L.T($"Özellik: {feat.NameTr}", $"Feature: {feat.NameEn}"),
                JobType = QueueJobType.SystemRepair,
                ExecuteAsync = (log, _, ct) => _service.EnableOptionalFeatureAsync(feat, log, ct)
            };
            if (_taskQueue.Enqueue(req).Status == QueueEnqueueStatus.Enqueued) queued++;
        }

        foreach (var cb in _featureChecks.Values) cb.Checked = false;
        UpdateFeatureButton();
        StatusMessageChanged?.Invoke(L.T($"{queued} Windows özelliği kurulum kuyruğuna eklendi.", $"Queued {queued} Windows feature(s) for installation."));
    }

    private void EnqueueSingleAction(string dedupeKey, string displayName, Func<Action<string>?, CancellationToken, Task<QueueJobOutcome>> run)
    {
        var req = new QueueJobRequest
        {
            DedupeKey = dedupeKey,
            DisplayName = displayName,
            JobType = QueueJobType.SystemRepair,
            ExecuteAsync = (log, _, ct) => run(log, ct)
        };
        if (_taskQueue.Enqueue(req).Status == QueueEnqueueStatus.Enqueued)
        {
            StatusMessageChanged?.Invoke(L.T($"Kuyruğa eklendi: {displayName}", $"Queued: {displayName}"));
        }
    }
}
