using System.Drawing.Drawing2D;
using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

/// <summary>
/// Sağ Ana Alan — Bakım &amp; Onarım > Sistem Araçları Alt Paneli:
/// Sekiz resmi System32 yönetim aracını ve salt okunur güvenlik özetini,
/// çift tema uyumlu ve pencere genişliğine göre uyarlanan bir düzende sunar.
/// </summary>
public sealed class WindowsToolsPanel : UserControl
{
    private readonly CogitatorTheme _theme;
    private readonly IMaintenanceService _maintenanceService;
    private readonly ITaskQueueService _taskQueue;

    public event Action<string>? StatusMessageChanged;

    public WindowsToolsPanel(
        CogitatorTheme theme,
        IMaintenanceService maintenanceService,
        ITaskQueueService taskQueue)
    {
        _theme = theme;
        _maintenanceService = maintenanceService;
        _taskQueue = taskQueue;

        DoubleBuffered = true;
        BackColor = _theme.CrtScreenBack;
        ForeColor = _theme.PhosphorPrimary;
        Font = _theme.BodyFont;

        int headerHeight = Math.Max(38, _theme.BodyFont.Height + 16);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, headerHeight));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var headerLabel = new Label
        {
            Text = L.T(
                "Windows yönetim araçları ve salt okunur güvenlik özeti",
                "Windows management tools and read-only security summary"),
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = _theme.SmallMonoFont,
            ForeColor = _theme.PhosphorReadableMuted,
            BackColor = Color.Transparent,
            AutoEllipsis = true,
            UseMnemonic = false,
            Margin = new Padding(0, 0, 0, 4)
        };

        ToolCardDescriptor[] cards =
        [
            new(
                OfficialWindowsTool.DiskCleanup,
                "CLN",
                L.T("Disk Temizleme", "Disk Cleanup"),
                L.T("Geçici sistem ve Windows güncelleme dosyalarını resmi araçla temizler.", "Cleans temporary Windows and update files with the official tool."),
                "cleanmgr.exe"),
            new(
                OfficialWindowsTool.SystemRestore,
                "RST",
                L.T("Sistem Geri Yükleme", "System Restore"),
                L.T("Önceki güvenli sistem noktasına geri dönmek için sihirbazı açar.", "Opens the wizard to restore Windows to an earlier restore point."),
                "rstrui.exe"),
            new(
                OfficialWindowsTool.ProgramsAndFeatures,
                "APP",
                L.T("Program Kaldır", "Programs & Features"),
                L.T("Klasik Denetim Masası program ekle/kaldır listesini açar.", "Opens classic Control Panel Programs and Features."),
                "appwiz.cpl"),
            new(
                OfficialWindowsTool.NetworkConnections,
                "NET",
                L.T("Ağ Bağlantıları", "Network Connections"),
                L.T("Ethernet ve Wi-Fi bağdaştırıcı ayarları penceresini açar.", "Opens Ethernet and Wi-Fi network adapter settings."),
                "ncpa.cpl"),
            new(
                OfficialWindowsTool.WindowsFirewall,
                "FW",
                L.T("Güvenlik Duvarı", "Windows Firewall"),
                L.T("Windows Defender Güvenlik Duvarı kurallarını ve durumunu açar.", "Opens Windows Defender Firewall status and settings."),
                "firewall.cpl"),
            new(
                OfficialWindowsTool.ComputerManagement,
                "CMP",
                L.T("Bilgisayar Yönetimi", "Computer Management"),
                L.T("Disk Yönetimi, Olay Görüntüleyici ve Aygıt Yöneticisi konsolu.", "Event Viewer, Disk Management, and Device Manager console."),
                "compmgmt.msc"),
            new(
                OfficialWindowsTool.SystemProperties,
                "SYS",
                L.T("Sistem Özellikleri", "System Properties"),
                L.T("Gelişmiş performans, sistem koruması ve ortam değişkenleri.", "Advanced performance, system protection, and environment settings."),
                "sysdm.cpl"),
            new(
                OfficialWindowsTool.Services,
                "SVC",
                L.T("Hizmetler", "Services"),
                L.T("Windows arka plan hizmetleri yönetim konsolunu açar.", "Opens the Windows background Services management console."),
                "services.msc")
        ];

        var grid = new CogitatorToolCardGrid(_theme, cards)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 6, 0)
        };
        grid.CardClicked += LaunchShortcut;

        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 66f));
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34f));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var securityFrame = new CogitatorCrtPanel(_theme, enableVignette: false, borderColor: _theme.BrassDark)
        {
            Dock = DockStyle.Fill, BackColor = _theme.CrtPanelBack,
            Padding = new Padding(6), Margin = Padding.Empty
        };
        var inspectionPanel = new SystemInspectionPanel(_theme, inline: true, SystemInspectionPanel.Feature.Security)
        {
            Dock = DockStyle.Fill
        };
        securityFrame.Controls.Add(inspectionPanel);
        content.Controls.Add(grid, 0, 0);
        content.Controls.Add(securityFrame, 1, 0);

        root.Controls.Add(headerLabel, 0, 0);
        root.Controls.Add(content, 0, 1);
        Controls.Add(root);
    }

    private void LaunchShortcut(OfficialWindowsTool tool)
    {
        if (_maintenanceService.LaunchOfficialTool(tool, out string description))
        {
            _taskQueue.PublishLog(L.T($"[Araç] Resmi Windows aracı açıldı: {description}", $"[Tool] Launched official Windows tool: {description}"));
            StatusMessageChanged?.Invoke(L.T($"Açıldı: {description}", $"Opened: {description}"));
        }
        else
        {
            _taskQueue.PublishLog(L.T($"[Hata] Resmi Windows aracı açılamadı: {description}", $"[Error] Could not launch official Windows tool: {description}"));
            StatusMessageChanged?.Invoke(L.T($"Açılamadı: {description}", $"Could not open: {description}"));
        }
    }

    private sealed record ToolCardDescriptor(
        OfficialWindowsTool Tool,
        string Badge,
        string Title,
        string Description,
        string CommandName);

    /// <summary>
    /// Genişliğe göre 2–4 sütuna uyarlanan resmi Windows araç kartı ızgarası
    /// (Cogitator &amp; Retro Classic 98 uyumlu, g.Save/g.Restore).
    /// </summary>
    private sealed class CogitatorToolCardGrid : Control
    {
        private const int Gap = 8;

        private const int ScrollBarWidth = 10;

        private readonly CogitatorTheme _theme;
        private readonly ToolCardDescriptor[] _cards;
        private readonly HoverToolTip _toolTip;

        private int _hoveredIndex = -1;
        private int _pressedIndex = -1;
        private int _lastTooltipIndex = -1;
        private int _scrollY;
        private int _maxScrollY;
        private int _totalContentH;
        private int Columns => ContentWidth >= 820 ? 4 : ContentWidth >= 560 ? 3 : 2;
        private int Rows => (int)Math.Ceiling(_cards.Length / (double)Columns);
        private int ContentWidth => Math.Max(120, ClientSize.Width - (_maxScrollY > 0 ? ScrollBarWidth + 4 : 0));

        public event Action<OfficialWindowsTool>? CardClicked;

        public CogitatorToolCardGrid(CogitatorTheme theme, ToolCardDescriptor[] cards)
        {
            _theme = theme;
            _toolTip = new HoverToolTip(theme);
            _cards = cards;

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
        }

        private int GetMinimumCardHeight()
        {
            int badgeH = Math.Max(20, _theme.SmallMonoFont.Height + 5);
            int footerH = Math.Max(16, _theme.SmallMonoFont.Height + 2);
            int minDescH = (_theme.SmallMonoFont.Height * 2) + 8;
            return (9 * 2) + badgeH + 6 + minDescH + 4 + footerH;
        }

        private int GetCardHeight()
        {
            int rows = Rows;
            int availH = Math.Max(80, ClientRectangle.Height - (Gap * (rows - 1)));
            return Math.Max(GetMinimumCardHeight(), availH / rows);
        }

        private void UpdateScrollRange()
        {
            _totalContentH = (Rows * GetCardHeight()) + (Math.Max(0, Rows - 1) * Gap);
            int viewH = Math.Max(1, ClientSize.Height);
            _maxScrollY = Math.Max(0, _totalContentH - viewH);
            _scrollY = Math.Clamp(_scrollY, 0, _maxScrollY);
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            UpdateScrollRange();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (_maxScrollY > 0)
            {
                _scrollY = Math.Clamp(_scrollY - Math.Sign(e.Delta) * 32, 0, _maxScrollY);
                Invalidate();
            }
            base.OnMouseWheel(e);
        }

        private Rectangle GetCardRect(int index)
        {
            int columns = Columns;
            int col = index % columns;
            int row = index / columns;

            int contentW = ContentWidth;
            int availW = Math.Max(120, contentW - (Gap * (columns - 1)));
            int cardW = availW / columns;
            int cardH = GetCardHeight();

            int x = col * (cardW + Gap);
            int y = (row * (cardH + Gap)) - _scrollY;

            // Son sütunda kalan pikselleri hizalı dağıt
            int w = col == columns - 1 ? Math.Max(cardW, contentW - x) : cardW;
            return new Rectangle(x, y, Math.Max(1, w), Math.Max(1, cardH));
        }

        private int HitTest(Point p)
        {
            for (int i = 0; i < _cards.Length; i++)
            {
                if (GetCardRect(i).Contains(p))
                {
                    return i;
                }
            }
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int hit = HitTest(e.Location);
            if (hit != _hoveredIndex)
            {
                _hoveredIndex = hit;
                Cursor = hit >= 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }

            if (hit != _lastTooltipIndex || (hit >= 0 && !_toolTip.HasHover))
            {
                _lastTooltipIndex = hit;
                if (hit >= 0 && hit < _cards.Length)
                {
                    var card = _cards[hit];
                    _toolTip.SetHoveredText(this, $"{card.Title} ({card.CommandName})\n{card.Description}");
                }
                else
                {
                    _toolTip.ClearHover();
                }
            }

            base.OnMouseMove(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            _toolTip.ClearHover();
            if (e.Button == MouseButtons.Left)
            {
                int hit = HitTest(e.Location);
                if (hit >= 0)
                {
                    _pressedIndex = hit;
                    Invalidate();
                }
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && _pressedIndex >= 0)
            {
                int pressed = _pressedIndex;
                _pressedIndex = -1;
                Invalidate();

                if (HitTest(e.Location) == pressed && pressed < _cards.Length)
                {
                    CardClicked?.Invoke(_cards[pressed].Tool);
                }
            }
            base.OnMouseUp(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hoveredIndex = -1;
            _pressedIndex = -1;
            _lastTooltipIndex = -1;
            Cursor = Cursors.Default;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var bounds = ClientRectangle;
            if (bounds.Width < 80 || bounds.Height < 50)
            {
                return;
            }

            using (var bg = new SolidBrush(_theme.CrtScreenBack))
            {
                g.FillRectangle(bg, bounds);
            }

            int pad = 9;
            int badgeH = Math.Max(20, _theme.SmallMonoFont.Height + 5);
            int badgeW = Math.Max(34, _theme.SmallMonoFont.Height * 2 + 12);
            int footerH = Math.Max(16, _theme.SmallMonoFont.Height + 2);
            string openLabel = L.T("Aç ↗", "Open ↗");
            int openW = Math.Max(44, TextRenderer.MeasureText(g, openLabel, _theme.SmallMonoFont, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width + 6);

            for (int i = 0; i < _cards.Length; i++)
            {
                var card = _cards[i];
                var rect = GetCardRect(i);
                if (rect.Bottom < 0 || rect.Top > bounds.Height)
                {
                    continue;
                }
                bool isHovered = i == _hoveredIndex;
                bool isPressed = i == _pressedIndex;

                Color fillColor = _theme.IsClassicRetro
                    ? (isHovered ? _theme.HoverRowFill : _theme.CrtPanelBack)
                    : (isPressed ? _theme.ActiveRowFill : (isHovered ? _theme.HoverRowFill : _theme.CrtPanelBack));

                using (var cardBg = new SolidBrush(fillColor))
                {
                    g.FillRectangle(cardBg, rect);
                }

                GraphicsState clipState = g.Save();
                g.SetClip(new Rectangle(rect.X + 2, rect.Y + 2, Math.Max(1, rect.Width - 4), Math.Max(1, rect.Height - 4)));

                int offset = (_theme.IsClassicRetro && isPressed) ? 1 : 0;

                // Üst satır: Teknik rozet + Başlık
                var badgeRect = new Rectangle(rect.X + pad + offset, rect.Y + pad + offset, badgeW, badgeH);
                Color badgeFill = isHovered ? _theme.BrassBright : _theme.ButtonSurface;
                Color badgeText = isHovered ? _theme.ButtonHoverText : _theme.BrassBright;

                using (var bBrush = new SolidBrush(badgeFill))
                {
                    g.FillRectangle(bBrush, badgeRect);
                }
                using (var bPen = new Pen(_theme.BrassDark, 1f))
                {
                    g.DrawRectangle(bPen, badgeRect.X, badgeRect.Y, badgeRect.Width - 1, badgeRect.Height - 1);
                }

                TextRenderer.DrawText(
                    g,
                    card.Badge,
                    _theme.SmallMonoFont,
                    badgeRect,
                    badgeText,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping);

                int titleX = badgeRect.Right + 7;
                int titleW = Math.Max(20, rect.Right - pad - titleX);
                var titleRect = new Rectangle(titleX, badgeRect.Y, titleW, badgeH);
                TextRenderer.DrawText(
                    g,
                    card.Title,
                    _theme.BodyBoldFont,
                    titleRect,
                    isHovered ? _theme.PhosphorPrimary : _theme.PhosphorSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping);

                // Alt şerit: Komut adı + sağda Aç ↗ ipucu (badge ile asla çakışmaz)
                int footerY = Math.Max(badgeRect.Bottom + 6, rect.Bottom - pad - footerH + offset);
                int sepY = footerY - 4;
                if (sepY > badgeRect.Bottom + 4)
                {
                    using var sepPen = new Pen(Color.FromArgb(_theme.IsClassicRetro ? 110 : 75, _theme.BrassDark), 1f);
                    g.DrawLine(sepPen, rect.X + pad, sepY, rect.Right - pad, sepY);
                }

                int descTop = badgeRect.Bottom + 6;
                int descH = Math.Max(0, sepY - descTop - 3);
                if (descH >= _theme.SmallMonoFont.Height)
                {
                    var descRect = new Rectangle(rect.X + pad + offset, descTop, Math.Max(20, rect.Width - (pad * 2)), descH);
                    TextRenderer.DrawText(
                        g,
                        card.Description,
                        _theme.SmallMonoFont,
                        descRect,
                        _theme.PhosphorReadableMuted,
                        TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping);
                }

                int cmdW = Math.Max(16, rect.Width - (pad * 2) - openW - 4);
                var cmdRect = new Rectangle(rect.X + pad + offset, footerY, cmdW, footerH);
                TextRenderer.DrawText(
                    g,
                    card.CommandName,
                    _theme.SmallMonoFont,
                    cmdRect,
                    _theme.BrassBright,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping);

                var openRect = new Rectangle(rect.Right - pad - openW + offset, footerY, openW, footerH);
                TextRenderer.DrawText(
                    g,
                    openLabel,
                    _theme.SmallMonoFont,
                    openRect,
                    isHovered ? _theme.PhosphorPrimary : _theme.PhosphorDim,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping);

                g.Restore(clipState);

                CogitatorPainter.DrawScanlines(g, rect, _theme);
                if (_theme.IsClassicRetro)
                {
                    CogitatorPainter.DrawClassic3DBevel(g, rect, sunken: isPressed);
                }
                else
                {
                    CogitatorPainter.DrawPhosphorFrame(
                        g,
                        rect,
                        isHovered ? _theme.PhosphorPrimary : _theme.BrassDark,
                        isHovered ? _theme.PhosphorPrimary : _theme.BrassBright);
                }
            }

            if (_maxScrollY > 0 && _totalContentH > 0)
            {
                var track = new Rectangle(bounds.Right - ScrollBarWidth - 2, bounds.Top + 2, ScrollBarWidth, Math.Max(16, bounds.Height - 4));
                int thumbH = Math.Max(24, (int)(track.Height * (bounds.Height / (double)_totalContentH)));
                int thumbY = track.Y + (int)((track.Height - thumbH) * (_scrollY / (double)_maxScrollY));
                using (var trackBrush = new SolidBrush(_theme.CrtPanelBack))
                using (var thumbBrush = new SolidBrush(_theme.BrassDark))
                {
                    g.FillRectangle(trackBrush, track);
                    g.FillRectangle(thumbBrush, new Rectangle(track.X + 1, thumbY, Math.Max(2, track.Width - 2), thumbH));
                }
            }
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
