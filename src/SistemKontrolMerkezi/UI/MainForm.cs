using System.Runtime.InteropServices;
using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Controls;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI;

/// <summary>
/// 3 ana bölgeli (sol birleşik kontrol paneli, sağ üst ince telemetri barı, sağ alt büyük uygulama alanı)
/// çerçevesiz Adeptus Mechanicus Cogitator Terminal ana penceresi. İş mantığı içermez.
/// </summary>
public sealed class MainForm : Form
{
    private readonly CogitatorTheme _theme;
    private readonly CogitatorTitleBar _titleBar;

    // 3 ana bölge (kullanıcının şemasına birebir uyumlu)
    private readonly CogitatorWindowBox _leftUnifiedBox;
    private readonly CogitatorWindowBox _topMetricsBox;
    private readonly CogitatorWindowBox _mainHubBox;

    // Sol tek birleşik panel içindeki 5 sade bölüm yuvası (şema sırası)
    private readonly Panel _shutdownSlot;
    private readonly Panel _powerPlansSlot;
    private readonly Panel _disksSlot;
    private readonly Panel _specsSlot;
    private readonly Panel _dnsSlot;

    private readonly Label _statusMessageLabel;
    private readonly List<Control> _mountedModules = [];

    private const int WsThickFrame = 0x00040000;
    private const int WsMaximizeBox = 0x00010000;
    private const int WmNcCalcSize = 0x0083;
    private const int WmNcHitTest = 0x0084;
    private const int WmNcPaint = 0x0085;
    private const int WmNcActivate = 0x0086;
    private const int WmSysCommand = 0x0112;
    private const int ScMaximize = 0xF030;
    private const int ScRestore = 0xF120;
    private const int WmNcLeftButtonDown = 0x00A1;
    private const int HtClient = 1;
    private const int HtLeft = 10;
    private const int HtRight = 11;
    private const int HtTop = 12;
    private const int HtTopLeft = 13;
    private const int HtTopRight = 14;
    private const int HtBottom = 15;
    private const int HtBottomLeft = 16;
    private const int HtBottomRight = 17;
    private const int HtMaxButton = 9;

    public ThemePreset? PendingThemeSwitch { get; private set; }
    public AppLanguage? PendingLanguageSwitch { get; private set; }
    public Rectangle? RestoredWindowBounds { get; private set; }
    public bool RestoredMaximizedState { get; private set; }

    public MainForm(CogitatorTheme theme, Rectangle? initialBounds = null, bool startMaximized = false)
    {
        _theme = theme;

        Text = "Edict of Obliteration";
        if (_theme.AppIcon is not null)
        {
            Icon = _theme.AppIcon;
        }
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = initialBounds.HasValue ? FormStartPosition.Manual : FormStartPosition.CenterScreen;
        BackColor = _theme.IronOuter;
        ForeColor = _theme.PhosphorPrimary;
        Font = _theme.BodyFont;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = CurrentAutoScaleDimensions;
        DoubleBuffered = true;
        ResizeRedraw = true;
        Padding = new Padding(7);

        ApplyDpiAwareWindowBounds(initialBounds);

        _titleBar = new CogitatorTitleBar(_theme, SystemTools.IsRunningAsAdministrator());
        _titleBar.ThemeSwitchRequested += HandleThemeSwitchRequested;
        _titleBar.LanguageSwitchRequested += HandleLanguageSwitchRequested;
        var (statusBar, statusLabel) = BuildStatusBar();
        _statusMessageLabel = statusLabel;

        // Bölge 1: Sol sütun — tek birleşik kontrol paneli (5 bölüm)
        _leftUnifiedBox = new CogitatorWindowBox(
            _theme,
            _theme.EnableCrtEffects ? L.T("[ SİSTEM KONTROLÜ ]", "[ SYSTEM CONTROL ]") : L.T("Sistem Kontrolü", "System Control"),
            L.T("5 Modül", "5 Modules"),
            showHeader: true);
        (_shutdownSlot, _powerPlansSlot, _disksSlot, _specsSlot, _dnsSlot) = BuildUnifiedLeftDeck(_leftUnifiedBox);

        // Bölge 2: Sağ üst — 2×4 canlı telemetri barı
        _topMetricsBox = new CogitatorWindowBox(_theme, showHeader: false);

        // Bölge 3: Sağ alt — 3 ana sekmeli kurulum, güncelleme & bakım merkezi + ortak işlem kuyruğu ve log ekranı
        _mainHubBox = new CogitatorWindowBox(
            _theme,
            _theme.EnableCrtEffects ? L.T("[ YAZILIM & GÜNCELLEME MERKEZİ ]", "[ SOFTWARE & UPDATE HUB ]") : L.T("Yazılım & Güncelleme Merkezi", "Software & Update Hub"),
            L.T("Kurulum • Güncelleme • Bakım", "Install • Updates • Maintenance"),
            showHeader: true);

        var mainGrid = BuildThreeZoneLayout();

        Controls.Add(mainGrid);
        Controls.Add(_titleBar);
        Controls.Add(statusBar);

        if (startMaximized)
        {
            Load += (_, _) => _titleBar.ToggleMaximize();
        }
    }

    private void HandleThemeSwitchRequested(ThemePreset nextPreset)
    {
        if (nextPreset == _theme.Preset)
        {
            return;
        }

        if (HasActiveBusyModule())
        {
            MessageBox.Show(
                this,
                L.T(
                    "Aktif bir kurulum, güncelleme veya bakım işlemi sürerken tema değiştirilemez.\n\nİşlem tamamlandıktan sonra tekrar deneyin.",
                    "Theme cannot be switched while an installation, update, or maintenance task is running.\n\nPlease try again once the active task finishes."),
                "Edict of Obliteration",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        ThemePreferenceStore.Save(nextPreset);
        PendingThemeSwitch = nextPreset;
        CaptureWindowStateAndClose();
    }

    private void HandleLanguageSwitchRequested()
    {
        if (HasActiveBusyModule())
        {
            MessageBox.Show(
                this,
                L.T(
                    "Aktif bir kurulum, güncelleme veya bakım işlemi sürerken dil değiştirilemez.\n\nİşlem tamamlandıktan sonra tekrar deneyin.",
                    "Language cannot be switched while an installation, update, or maintenance task is running.\n\nPlease try again once the active task finishes."),
                "Edict of Obliteration",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        AppLanguage nextLanguage = L.Current == AppLanguage.Turkish
            ? AppLanguage.English
            : AppLanguage.Turkish;

        LanguagePreferenceStore.Save(nextLanguage);
        PendingLanguageSwitch = nextLanguage;
        CaptureWindowStateAndClose();
    }

    private bool HasActiveBusyModule() => _mountedModules.OfType<IBusyModule>().Any(m => m.IsBusy);

    private void CaptureWindowStateAndClose()
    {
        RestoredMaximizedState = _titleBar.IsCustomMaximized;
        RestoredWindowBounds = _titleBar.IsCustomMaximized ? _titleBar.NormalRestoreBounds : Bounds;
        Close();
    }

    public void MountShutdownTimerModule(Control control) => MountToSlot(_shutdownSlot, control);
    public void MountPowerPlansModule(Control control) => MountToSlot(_powerPlansSlot, control);
    public void MountDisksModule(Control control) => MountToSlot(_disksSlot, control);
    public void MountSystemSpecsModule(Control control) => MountToSlot(_specsSlot, control);
    public void MountDnsModule(Control control) => MountToSlot(_dnsSlot, control);
    public void MountLiveMetricsModule(Control control) => MountToBox(_topMetricsBox, control);
    public void MountOperationsHubModule(Control control) => MountToBox(_mainHubBox, control);

    private void MountToSlot(Panel slot, Control control)
    {
        slot.SuspendLayout();
        UiTextHelpers.DisposeChildren(slot);
        control.Dock = DockStyle.Fill;
        slot.Controls.Add(control);
        slot.ResumeLayout();
        _mountedModules.Add(control);
    }

    private void MountToBox(CogitatorWindowBox box, Control control)
    {
        box.SetContent(control);
        _mountedModules.Add(control);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        CogitatorPainter.DrawHeavyChassisFrame(e.Graphics, ClientRectangle, _theme, drawCornerRivets: true, rivetInset: 5);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.Style |= WsThickFrame | WsMaximizeBox;
            return parameters;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg is WmNcCalcSize or WmNcPaint)
        {
            // WS_THICKFRAME boyutlandırma için kalır. Kenarları yalnızca OnPaint çizer.
            m.Result = IntPtr.Zero;
            return;
        }

        if (m.Msg == WmNcActivate && WindowState != FormWindowState.Minimized)
        {
            // Odağı Windows yönetsin, etkinlik değişince yerel çerçeveyi yeniden çizmesin.
            m.LParam = new IntPtr(-1);
        }

        if (m.Msg == WmNcHitTest)
        {
            // Ekran koordinatları ikinci monitörde negatif olabilir.
            int coordinates = unchecked((int)m.LParam);
            var point = PointToClient(new Point(unchecked((short)coordinates), unchecked((short)(coordinates >> 16))));
            if (_titleBar is not null && _titleBar.MaximizeButtonBounds.Contains(point))
            {
                // Windows 11 Snap Layouts, özel başlık çubuğundaki büyüt düğmesinden
                // HTMAXBUTTON yanıtı bekler.
                m.Result = HtMaxButton;
                return;
            }

            m.Result = WindowState == FormWindowState.Normal && _titleBar?.IsCustomMaximized != true
                ? GetFrameHit(point) : HtClient;
            return;
        }

        if (m.Msg == WmSysCommand)
        {
            int command = unchecked((int)m.WParam) & 0xFFF0;
            if (WindowState != FormWindowState.Minimized && _titleBar is not null)
            {
                if ((command == ScMaximize && !_titleBar.IsCustomMaximized)
                    || (command == ScRestore && _titleBar.IsCustomMaximized))
                {
                    _titleBar.ToggleMaximize();
                    m.Result = IntPtr.Zero;
                    return;
                }
            }
        }

        base.WndProc(ref m);
    }

    private int GetFrameHit(Point point)
    {
        if (!ClientRectangle.Contains(point))
        {
            return HtClient;
        }

        int width = ClientSize.Width;
        int height = ClientSize.Height;
        int corner = Math.Max(Padding.Horizontal, Padding.Vertical) * 2;
        if (point.Y < Padding.Top)
        {
            return point.X < corner ? HtTopLeft : point.X >= width - corner ? HtTopRight : HtTop;
        }
        if (point.Y >= height - Padding.Bottom)
        {
            return point.X < corner ? HtBottomLeft : point.X >= width - corner ? HtBottomRight : HtBottom;
        }
        if (point.X < Padding.Left)
        {
            return point.Y < corner ? HtTopLeft : point.Y >= height - corner ? HtBottomLeft : HtLeft;
        }
        if (point.X >= width - Padding.Right)
        {
            return point.Y < corner ? HtTopRight : point.Y >= height - corner ? HtBottomRight : HtRight;
        }

        return HtClient;
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        if (e.Cancel || !IsHandleCreated)
        {
            return;
        }

        BeginInvoke(() =>
        {
            if (IsDisposed || Disposing)
            {
                return;
            }

            Rectangle workArea = Screen.FromRectangle(Bounds).WorkingArea;
            SetWorkspaceBounds(_titleBar.IsCustomMaximized ? workArea : Bounds, workArea);
        });
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Windows kapanışını (zamanlı kapatma dahil) asla engelleme; tema/dil değişiminde değil yalnızca kullanıcı kapatışında kontrol et
        if (e.CloseReason == CloseReason.UserClosing && PendingThemeSwitch is null && PendingLanguageSwitch is null)
        {
            var busyModules = _mountedModules
                .OfType<IBusyModule>()
                .Where(m => m.IsBusy)
                .ToList();

            if (busyModules.Count > 0)
            {
                string separator = Environment.NewLine + Environment.NewLine;
                string message = string.Join(separator, busyModules.Select(m => m.BusyWarningMessage))
                    + separator
                    + L.T("İşlemler tamamlandıktan sonra kapatabilirsiniz. Bekleyen işleri işlem kuyruğundan iptal edebilirsiniz.",
                        "You can close the application after tasks finish. Pending tasks can be cancelled from the task queue.");

                e.Cancel = true;
                MessageBox.Show(
                    this,
                    message,
                    "Edict of Obliteration",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
        }

        base.OnFormClosing(e);
    }

    public void SetStatusMessage(string message)
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(() =>
                {
                    if (!IsDisposed)
                    {
                        _statusMessageLabel.Text = message;
                    }
                });
            }
            catch
            {
                // Pencere kapanıyorsa geçilir.
            }
            return;
        }

        _statusMessageLabel.Text = message;
    }

    private (Panel Shutdown, Panel PowerPlans, Panel Disks, Panel Specs, Panel Dns) BuildUnifiedLeftDeck(CogitatorWindowBox leftBox)
    {
        int detailsH = _theme.SmallMonoFont.Height * 6 + 24;

        Action? syncDeck = null;
        var deck = new DeckTableLayoutPanel(() => syncDeck?.Invoke())
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 9,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            MinimumSize = new Size(0, 140 + 115 + 170 + detailsH * 2 + 32)
        };
        deck.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        deck.RowStyles.Add(new RowStyle(SizeType.Absolute, 120f)); // 1. Kapanma Zamanlayıcı
        deck.RowStyles.Add(new RowStyle(SizeType.Absolute, 8f));   // Ayırıcı
        deck.RowStyles.Add(new RowStyle(SizeType.Absolute, 104f)); // 2. Güç Planı Değiştirme Aracı
        deck.RowStyles.Add(new RowStyle(SizeType.Absolute, 8f));   // Ayırıcı
        deck.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));   // 3. Diskler
        deck.RowStyles.Add(new RowStyle(SizeType.Absolute, 8f));   // Ayırıcı
        deck.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));   // 4. Sistem Bileşenleri (5 satır)
        deck.RowStyles.Add(new RowStyle(SizeType.Absolute, 8f));   // Ayırıcı
        deck.RowStyles.Add(new RowStyle(SizeType.Absolute, 156f)); // 5. DNS Seçenekleri (2x2 butonlara tam alan)

        var shutdownSlot = CreateSectionSlot(autoSize: true);
        var powerPlansSlot = CreateSectionSlot(autoSize: true);
        var disksSlot = CreateSectionSlot(autoSize: false);
        var specsSlot = CreateSectionSlot(autoSize: false);
        var dnsSlot = CreateSectionSlot(autoSize: true);

        int SlotMinHeight(Panel slot, int floor, int deckW)
        {
            int h = floor;
            foreach (Control c in slot.Controls)
            {
                if (c is Controls.PowerPlansPanel pp && deckW > 0)
                {
                    pp.UpdateMinimumHeightForWidth(deckW);
                }
                h = Math.Max(h, c.MinimumSize.Height);
            }
            if (slot.MinimumSize.Height != h)
            {
                slot.MinimumSize = new Size(0, h);
            }
            return h;
        }

        void UpdateDeckMinimumSize()
        {
            int deckW = deck.ClientSize.Width > 0 ? deck.ClientSize.Width : deck.Width;
            int sH = SlotMinHeight(shutdownSlot, 120, deckW);
            int pH = SlotMinHeight(powerPlansSlot, 104, deckW);
            int dH = SlotMinHeight(dnsSlot, 156, deckW);
            if (deck.RowStyles[0].Height != sH) deck.RowStyles[0].Height = sH;
            if (deck.RowStyles[2].Height != pH) deck.RowStyles[2].Height = pH;
            if (deck.RowStyles[8].Height != dH) deck.RowStyles[8].Height = dH;
            int totalMin = sH + pH + dH + (detailsH * 2) + 32;
            if (deck.MinimumSize.Height != totalMin)
            {
                deck.MinimumSize = new Size(0, totalMin);
            }
        }
        syncDeck = UpdateDeckMinimumSize;

        shutdownSlot.Layout += (_, _) => UpdateDeckMinimumSize();
        powerPlansSlot.Layout += (_, _) => UpdateDeckMinimumSize();
        dnsSlot.Layout += (_, _) => UpdateDeckMinimumSize();
        shutdownSlot.SizeChanged += (_, _) => UpdateDeckMinimumSize();
        powerPlansSlot.SizeChanged += (_, _) => UpdateDeckMinimumSize();
        dnsSlot.SizeChanged += (_, _) => UpdateDeckMinimumSize();

        deck.Controls.Add(shutdownSlot, 0, 0);
        deck.Controls.Add(CreateHorizontalDivider(), 0, 1);
        deck.Controls.Add(powerPlansSlot, 0, 2);
        deck.Controls.Add(CreateHorizontalDivider(), 0, 3);
        deck.Controls.Add(disksSlot, 0, 4);
        deck.Controls.Add(CreateHorizontalDivider(), 0, 5);
        deck.Controls.Add(specsSlot, 0, 6);
        deck.Controls.Add(CreateHorizontalDivider(), 0, 7);
        deck.Controls.Add(dnsSlot, 0, 8);

        var leftScroll = new CogitatorScrollPanel(_theme);
        leftScroll.SetContent(deck);
        leftBox.SetContent(leftScroll);
        return (shutdownSlot, powerPlansSlot, disksSlot, specsSlot, dnsSlot);
    }

    private Panel CreateSectionSlot(bool autoSize)
    {
        var panel = new Panel
        {
            AutoSize = autoSize,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            BackColor = _theme.CrtScreenBack,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        if (autoSize)
        {
            void SyncSlotMinSize()
            {
                int childMinH = 0;
                foreach (Control c in panel.Controls)
                {
                    childMinH = Math.Max(childMinH, c.MinimumSize.Height);
                }
                if (panel.MinimumSize.Height != childMinH)
                {
                    panel.MinimumSize = new Size(0, childMinH);
                }
            }
            panel.ControlAdded += (_, e) =>
            {
                if (e.Control is not null)
                {
                    e.Control.SizeChanged += (_, _) => SyncSlotMinSize();
                    e.Control.Layout += (_, _) => SyncSlotMinSize();
                    SyncSlotMinSize();
                }
            };
        }
        return panel;
    }

    private Control CreateHorizontalDivider()
    {
        var divider = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        divider.Paint += (_, e) =>
        {
            int y = divider.Height / 2;
            using var pen = new Pen(_theme.BrassDark, 1f);
            e.Graphics.DrawLine(pen, 0, y, divider.Width, y);
        };
        return divider;
    }

    private TableLayoutPanel BuildThreeZoneLayout()
    {
        var rootGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(4, 6, 4, 4),
            BackColor = _theme.IronOuter
        };
        rootGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32f));
        rootGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 68f));
        rootGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        // Sağ sütun: üstte 2×4 telemetri barı (100%/125%/150% DPI'da kırpılmayan yükseklik), altta uygulama alanı + sabit log
        int minTelemetryHeight = Math.Max(126, ((_theme.SmallMonoFont.Height + _theme.TitleFont.Height) * 2) + 54);
        int maxTelemetryHeight = Math.Max(minTelemetryHeight + 16, (_theme.BodyFont.Height * 8) + 20);

        var rightColumn = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(5, 0, 0, 0),
            BackColor = _theme.IronOuter
        };
        rightColumn.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        rightColumn.RowStyles.Add(new RowStyle(SizeType.Absolute, minTelemetryHeight));
        rightColumn.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        AddBoxToCell(rightColumn, _topMetricsBox, 0, 0, new Padding(0, 0, 0, 5));
        AddBoxToCell(rightColumn, _mainHubBox, 0, 1, new Padding(0, 2, 0, 0));

        rightColumn.Layout += (_, _) =>
        {
            int height = Math.Clamp(rightColumn.ClientSize.Height / 6, minTelemetryHeight, maxTelemetryHeight);
            // Live resize sırasında her küçük yükseklik değişiminde tabloyu yeniden
            // düzenlememek için telemetri satırını 8 px adımlarla güncelle.
            height = Math.Clamp((int)Math.Round(height / 8d) * 8, minTelemetryHeight, maxTelemetryHeight);
            if (rightColumn.RowStyles[0].Height != height)
            {
                rightColumn.RowStyles[0].Height = height;
            }
        };

        AddBoxToCell(rootGrid, _leftUnifiedBox, 0, 0, new Padding(0, 0, 3, 0));
        rootGrid.Controls.Add(rightColumn, 1, 0);

        return rootGrid;
    }

    private CogitatorButton? _advancedMenuButton;
    private IAdvancedSystemService? _advancedSystemService;
    private ITaskQueueService? _advancedTaskQueue;
    private static bool _advancedMenuUnlocked;

    public void ConfigureAdvancedMenu(IAdvancedSystemService service, ITaskQueueService taskQueue)
    {
        _advancedSystemService = service;
        _advancedTaskQueue = taskQueue;
        if (_advancedMenuButton is not null)
        {
            _advancedMenuButton.Visible = true;
        }
    }

    private void OpenAdvancedMenuWindow()
    {
        if (_advancedSystemService is null || _advancedTaskQueue is null)
        {
            return;
        }

        if (!_advancedMenuUnlocked)
        {
            if (!AdvancedMenuWarningDialog.Confirm(this, _theme))
            {
                return;
            }

            _advancedMenuUnlocked = true;
            _advancedTaskQueue.PublishLog(L.T(
                "[Gelişmiş] Gelişmiş Menü kullanıcı onayı ile açıldı.",
                "[Advanced] Advanced Menu unlocked by user confirmation."));
        }

        using var form = new AdvancedMenuForm(this, _theme, _advancedSystemService, _advancedTaskQueue);
        form.ShowDialog(this);
    }

    private (Control Bar, Label StatusLabel) BuildStatusBar()
    {
        var bar = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = Math.Max(30, _theme.BodyFont.Height + 16),
            BackColor = _theme.IronOuter,
            Padding = new Padding(4, 3, 2, 2)
        };

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 5,
            RowCount = 1,
            BackColor = _theme.IronOuter
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 20f));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var statusPane = new CogitatorCrtPanel(_theme, enableVignette: false, borderColor: _theme.BrassDark)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 4, 0),
            Padding = new Padding(8, 2, 8, 2)
        };
        var statusLabel = new Label
        {
            Text = L.T("Hazır.", "Ready."),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = _theme.SmallMonoFont,
            ForeColor = _theme.PhosphorSecondary,
            BackColor = Color.Transparent,
            AutoEllipsis = true,
            Margin = Padding.Empty
        };
        statusPane.Controls.Add(statusLabel);

        var themePane = new CogitatorCrtPanel(_theme, enableVignette: false, borderColor: _theme.BrassDark)
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 4, 0),
            Padding = new Padding(10, 2, 10, 2)
        };
        themePane.Controls.Add(new Label
        {
            Text = _theme.ThemeName,
            AutoSize = true,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            Font = _theme.SmallMonoFont,
            ForeColor = _theme.BrassBright,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        });

        var resizeGrip = new CogitatorResizeGrip(_theme, this, _titleBar)
        {
            Dock = DockStyle.Fill,
            Margin = Padding.Empty
        };

        _advancedMenuButton = new CogitatorButton(_theme, L.T("Gelişmiş Menü", "Advanced Menu"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            BorderColorOverride = _theme.AmberAlert,
            Visible = _advancedSystemService is not null,
            Margin = new Padding(0, 0, 4, 0)
        };
        _advancedMenuButton.Click += (_, _) => OpenAdvancedMenuWindow();

        var updateButton = new ApplicationUpdateButton(_theme) { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 4, 0) };
        _mountedModules.Add(updateButton);

        grid.Controls.Add(statusPane, 0, 0);
        grid.Controls.Add(themePane, 1, 0);
        grid.Controls.Add(_advancedMenuButton, 2, 0);
        grid.Controls.Add(updateButton, 3, 0);
        grid.Controls.Add(resizeGrip, 4, 0);

        bar.Controls.Add(grid);
        return (bar, statusLabel);
    }

    private void ApplyDpiAwareWindowBounds(Rectangle? initialBounds)
    {
        // Font yüksekliği mevcut sistem DPI'sını zaten yansıtır; çift DPI çarpması yapmadan güvenli oran hesaplanır
        float fontScale = Math.Max(1f, Font.Height / 15f);
        if (initialBounds is { Width: > 400, Height: > 300 } requested)
        {
            SetWorkspaceBounds(requested, Screen.FromRectangle(requested).WorkingArea);
            return;
        }

        Rectangle workArea = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1366, 768);
        int maxW = Math.Max(1, workArea.Width - 28);
        int maxH = Math.Max(1, workArea.Height - 28);
        Size minimum = GetWindowMinimum(fontScale, new Size(maxW, maxH));
        int targetW = Math.Clamp((int)Math.Round(1340 * fontScale), minimum.Width, maxW);
        int targetH = Math.Clamp((int)Math.Round(820 * fontScale), minimum.Height, maxH);

        MinimumSize = minimum;
        Size = new Size(targetW, targetH);
    }

    internal void SetWorkspaceBounds(Rectangle requested, Rectangle workArea)
    {
        float fontScale = Math.Max(1f, Font.Height / 15f);
        MinimumSize = GetWindowMinimum(fontScale, workArea.Size);
        Bounds = FitWindowBounds(requested, workArea, MinimumSize);
    }

    private static Size GetWindowMinimum(float fontScale, Size available) =>
        new(Math.Min((int)Math.Round(1060 * fontScale), available.Width),
            Math.Min((int)Math.Round(680 * fontScale), available.Height));

    private static Rectangle FitWindowBounds(Rectangle requested, Rectangle workArea, Size minimum)
    {
        int width = Math.Clamp(requested.Width, minimum.Width, workArea.Width);
        int height = Math.Clamp(requested.Height, minimum.Height, workArea.Height);
        int x = Math.Clamp(requested.X, workArea.Left, workArea.Right - width);
        int y = Math.Clamp(requested.Y, workArea.Top, workArea.Bottom - height);
        return new Rectangle(x, y, width, height);
    }

    private static void AddBoxToCell(TableLayoutPanel panel, Control control, int column, int row, Padding margin)
    {
        control.Dock = DockStyle.Fill;
        control.Margin = margin;
        panel.Controls.Add(control, column, row);
    }

    /// <summary>
    /// Çerçevesiz pencere için sağ alt köşede metalik yeniden boyutlandırma tutamacı.
    /// </summary>
    private sealed class DeckTableLayoutPanel(Action beforeLayout) : TableLayoutPanel
    {
        protected override void OnLayout(LayoutEventArgs levent)
        {
            beforeLayout();
            base.OnLayout(levent);
        }
    }

    private sealed class CogitatorResizeGrip : Control
    {
        private readonly CogitatorTheme _theme;
        private readonly Form _targetForm;
        private readonly CogitatorTitleBar _titleBar;
        public CogitatorResizeGrip(CogitatorTheme theme, Form targetForm, CogitatorTitleBar titleBar)
        {
            _theme = theme;
            _targetForm = targetForm;
            _titleBar = titleBar;

            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = theme.IronOuter;
            Cursor = Cursors.SizeNWSE;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && !_titleBar.IsCustomMaximized && _targetForm.WindowState == FormWindowState.Normal)
            {
                Point screen = PointToScreen(e.Location);
                int position = (screen.Y << 16) | (screen.X & 0xFFFF);
                Capture = false;
                SendMessage(_targetForm.Handle, WmNcLeftButtonDown, HtBottomRight, position);
            }
        }

        [DllImport("user32.dll", EntryPoint = "SendMessageW", ExactSpelling = true)]
        private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            int r = Width - 3;
            int b = Height - 3;

            using var brightPen = new Pen(_theme.BrassBright, 1f);
            using var darkPen = new Pen(_theme.BrassDark, 1f);

            for (int offset = 3; offset <= 11; offset += 4)
            {
                g.DrawLine(brightPen, r - offset, b, r, b - offset);
                g.DrawLine(darkPen, r - offset + 1, b, r, b - offset + 1);
            }
        }
    }
}
