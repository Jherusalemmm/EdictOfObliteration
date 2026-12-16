using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using SistemKontrolMerkezi.Services;

namespace SistemKontrolMerkezi.UI.Themes;

/// <summary>
/// CRT tarama çizgileri (scanlines), isteğe bağlı kurum/vignette katmanı ve ince fosfor/bronz çerçeve çizen panel.
/// </summary>
public class CogitatorCrtPanel : Panel
{
    private readonly CogitatorTheme _theme;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool EnableVignette { get; set; }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool EnableScanlines { get; set; } = true;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color? BorderColor { get; set; }

    public CogitatorCrtPanel(CogitatorTheme theme, bool enableVignette = false, Color? borderColor = null)
    {
        _theme = theme;
        EnableVignette = enableVignette;
        BorderColor = borderColor ?? theme.PhosphorDim;

        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = theme.CrtScreenBack;
        ForeColor = theme.PhosphorPrimary;
        Font = theme.BodyFont;
    }


    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        var rect = ClientRectangle;
        if (rect.Width <= 0 || rect.Height <= 0)
        {
            return;
        }

        if (EnableVignette)
        {
            _theme.DrawVignette(e.Graphics, rect);
        }

        if (EnableScanlines && _theme.EnableCrtEffects)
        {
            CogitatorPainter.DrawScanlines(e.Graphics, rect, _theme);
        }

        if (BorderColor is { } bc)
        {
            if (_theme.IsClassicRetro)
            {
                CogitatorPainter.DrawClassic3DBevel(e.Graphics, rect, sunken: true);
            }
            else
            {
                CogitatorPainter.DrawPhosphorFrame(e.Graphics, rect, bc);
            }
        }
    }

}

/// <summary>
/// Adeptus Mechanicus ağır demir & pirinç çerçeveli, köşe perçinli ve bombeli CRT iç ekranlı modül kutusu.
/// </summary>
public sealed class CogitatorWindowBox : UserControl
{
    private readonly CogitatorTheme _theme;
    private readonly Panel? _headerPlate;

    public CogitatorCrtPanel ContentPanel { get; }

    public CogitatorWindowBox(
        CogitatorTheme theme,
        string title = "",
        string subBadge = "",
        bool showHeader = true)
    {
        _theme = theme;

        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = theme.IronOuter;
        ForeColor = theme.PhosphorPrimary;
        Font = theme.BodyFont;
        Padding = new Padding(5);

        ContentPanel = new CogitatorCrtPanel(theme, enableVignette: true, borderColor: theme.BrassDark)
        {
            Dock = DockStyle.Fill,
            BackColor = theme.CrtScreenBack,
            Padding = showHeader ? new Padding(8, 7, 8, 7) : new Padding(8, 5, 8, 5)
        };
        Controls.Add(ContentPanel);

        if (showHeader)
        {
            int headerHeight = Math.Max(28, theme.TitleFont.Height + 12);

            _headerPlate = new DoubleBufferedHeaderPanel
            {
                Dock = DockStyle.Top,
                Height = headerHeight,
                Padding = new Padding(12, 0, 12, 0),
                BackColor = theme.BrassHeaderFill
            };
            _headerPlate.Paint += OnHeaderPlatePaint;

            var headerGrid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = Color.Transparent,
                Margin = Padding.Empty
            };
            headerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            headerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            headerGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            var titleLabel = new Label
            {
                Text = title,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = theme.BoxHeaderTitleFore,
                BackColor = Color.Transparent,
                Font = theme.TitleFont,
                AutoEllipsis = true,
                UseMnemonic = false,
                Margin = Padding.Empty
            };

            var codeLabel = new Label
            {
                Text = subBadge,
                AutoSize = true,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleRight,
                ForeColor = theme.BoxHeaderBadgeFore,
                BackColor = Color.Transparent,
                Font = theme.SmallMonoFont,
                UseMnemonic = false,
                Margin = new Padding(8, 0, 0, 0)
            };

            headerGrid.Controls.Add(titleLabel, 0, 0);
            headerGrid.Controls.Add(codeLabel, 1, 0);
            _headerPlate.Controls.Add(headerGrid);
            Controls.Add(_headerPlate);
        }
    }

    public void SetContent(Control control)
    {
        ContentPanel.SuspendLayout();
        UiTextHelpers.DisposeChildren(ContentPanel);
        control.Dock = DockStyle.Fill;
        ContentPanel.Controls.Add(control);
        ContentPanel.ResumeLayout();
    }

    private void OnHeaderPlatePaint(object? sender, PaintEventArgs e)
    {
        if (_headerPlate is null)
        {
            return;
        }

        var rect = _headerPlate.ClientRectangle;
        if (rect.Width <= 4 || rect.Height <= 4)
        {
            return;
        }

        using (var grad = new LinearGradientBrush(
            rect,
            _theme.BoxHeaderGradientStart,
            _theme.BoxHeaderGradientEnd,
            _theme.IsClassicRetro ? LinearGradientMode.Horizontal : LinearGradientMode.Vertical))
        {
            e.Graphics.FillRectangle(grad, rect);
        }

        if (!_theme.IsClassicRetro)
        {
            using var sepPen = new Pen(_theme.BrassBright, 1f);
            e.Graphics.DrawLine(sepPen, 0, rect.Bottom - 1, rect.Right, rect.Bottom - 1);
        }

        int cy = rect.Height / 2;
        CogitatorPainter.DrawRivet(e.Graphics, 5, cy, _theme);
        CogitatorPainter.DrawRivet(e.Graphics, rect.Right - 6, cy, _theme);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        CogitatorPainter.DrawHeavyChassisFrame(e.Graphics, ClientRectangle, _theme, drawCornerRivets: true, rivetInset: 4);
    }

    private sealed class DoubleBufferedHeaderPanel : Panel
    {
        public DoubleBufferedHeaderPanel()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
        }
    }
}

/// <summary>
/// Çerçevesiz (FormBorderStyle.None) ana pencere için sürüklenebilir, perçinli pirinç/demir Cogitator başlık barı.
/// </summary>
public sealed class CogitatorTitleBar : UserControl
{
    private readonly CogitatorTheme _theme;
    private readonly Label _titleLabel;
    private readonly Label _authorityLabel;
    private readonly CogitatorButton _langToggleBtn;
    private readonly CogitatorButton _themeToggleBtn;
    private readonly CogitatorButton? _kickChannelBtn;
    private readonly ContextMenuStrip _themeMenu;
    private readonly CogitatorButton _minimizeBtn;
    private readonly CogitatorButton _maximizeBtn;
    private readonly CogitatorButton _closeBtn;
    private readonly HoverToolTip _toolTip;

    private Rectangle _normalRestoreBounds;
    private bool _isCustomMaximized;

    private const int WmSysCommand = 0x0112;
    private const int ScMove = 0xF010;
    private const int HtCaption = 2;

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll", EntryPoint = "SendMessageW", ExactSpelling = true)]
    private static extern nint SendWindowMessage(nint window, int message, nint wParam, nint lParam);

    public event Action<ThemePreset>? ThemeSwitchRequested;
    public event Action? LanguageSwitchRequested;

    public Rectangle NormalRestoreBounds => _normalRestoreBounds;

    public Rectangle MaximizeButtonBounds => IsHandleCreated && _maximizeBtn.IsHandleCreated && !_maximizeBtn.IsDisposed
        && FindForm() is { } form
            ? form.RectangleToClient(_maximizeBtn.RectangleToScreen(_maximizeBtn.ClientRectangle))
            : Rectangle.Empty;

    public CogitatorTitleBar(CogitatorTheme theme, bool isAdmin)
    {
        _theme = theme;
        _toolTip = new HoverToolTip(theme) { InitialDelay = 250, ReshowDelay = 120 };

        DoubleBuffered = true;
        ResizeRedraw = true;
        Dock = DockStyle.Top;
        Height = Math.Max(38, theme.TitleFont.Height + 22);
        BackColor = theme.BrassHeaderFill;
        Padding = new Padding(14, 5, 10, 5);

        int columnCount = theme.IsYuki ? 8 : 7;
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = columnCount,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        for (int column = 0; column < columnCount; column++)
            grid.ColumnStyles.Add(column == 0
                ? new ColumnStyle(SizeType.Percent, 100f)
                : new ColumnStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        _titleLabel = new Label
        {
            Text = theme.TitleBarBanner,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = theme.TitleFont,
            ForeColor = theme.TitleBarFore,
            BackColor = Color.Transparent,
            AutoEllipsis = true,
            UseMnemonic = false,
            Margin = Padding.Empty,
            Cursor = Cursors.SizeAll
        };

        _authorityLabel = new Label
        {
            Text = isAdmin ? L.T("Yetki: Yönetici", "Admin: Active") : L.T("Yetki: Standart", "Admin: Standard"),
            AutoSize = true,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            Font = theme.BodyBoldFont,
            ForeColor = isAdmin ? theme.TitleBarAdminFore : theme.TitleBarStandardFore,
            BackColor = Color.Transparent,
            Margin = new Padding(8, 0, 10, 0)
        };

        int langBtnWidth = Math.Max(84, TextRenderer.MeasureText(theme.LanguageToggleButtonText, theme.BodyBoldFont).Width + 16);
        _langToggleBtn = new CogitatorButton(theme, theme.LanguageToggleButtonText)
        {
            Width = langBtnWidth,
            MinimumSize = new Size(langBtnWidth, 0),
            Dock = DockStyle.Fill,
            BorderColorOverride = theme.IsClassicRetro ? null : theme.BrassBright,
            HoverFillOverride = theme.IsClassicRetro ? theme.ButtonHoverFill : theme.BrassBright,
            HoverTextOverride = theme.ButtonHoverText,
            Margin = new Padding(0, 1, 6, 1)
        };
        _langToggleBtn.Click += (_, _) => LanguageSwitchRequested?.Invoke();
        _toolTip.SetToolTip(_langToggleBtn, L.T("Uygulama dilini değiştir (Türkçe / English)", "Switch language (Türkçe / English)"));

        int themeBtnWidth = Math.Max(128, TextRenderer.MeasureText(theme.ThemeMenuButtonText, theme.BodyBoldFont).Width + 22);
        _themeToggleBtn = new CogitatorButton(theme, theme.ThemeMenuButtonText)
        {
            AccessibleName = theme.ThemeMenuButtonText,
            AccessibleRole = AccessibleRole.ButtonDropDown,
            Width = themeBtnWidth,
            MinimumSize = new Size(themeBtnWidth, 0),
            Dock = DockStyle.Fill,
            BorderColorOverride = theme.IsClassicRetro ? null : theme.BrassBright,
            HoverFillOverride = theme.IsClassicRetro ? theme.ButtonHoverFill : theme.BrassBright,
            HoverTextOverride = theme.ButtonHoverText,
            Margin = new Padding(0, 1, 8, 1)
        };
        _themeMenu = new ContextMenuStrip
        {
            ShowImageMargin = false,
            BackColor = theme.InputSurface,
            ForeColor = theme.PhosphorPrimary,
            Font = theme.BodyFont,
            Renderer = new CogitatorMenuRenderer(theme)
        };
        foreach (ThemePreset preset in Enum.GetValues<ThemePreset>())
        {
            bool current = preset == theme.Preset;
            string label = CogitatorTheme.GetMenuLabel(preset);
            var item = new ToolStripMenuItem($"{(current ? "✓ " : "   ")}{label}")
            {
                AccessibleName = label,
                Checked = current,
                Font = current ? theme.BodyBoldFont : theme.BodyFont
            };
            item.Click += (_, _) =>
            {
                if (preset != _theme.Preset)
                {
                    ThemeSwitchRequested?.Invoke(preset);
                }
            };
            _themeMenu.Items.Add(item);
        }
        _themeToggleBtn.Click += (_, _) => _themeMenu.Show(
            _themeToggleBtn, new Point(_themeToggleBtn.Width, _themeToggleBtn.Height), ToolStripDropDownDirection.BelowLeft);
        _themeToggleBtn.GotFocus += (_, _) => _themeToggleBtn.Invalidate();
        _themeToggleBtn.LostFocus += (_, _) => _themeToggleBtn.Invalidate();
        _toolTip.SetToolTip(_themeToggleBtn, L.T("Arayüz teması seç", "Choose an interface theme"));

        if (theme.IsYuki)
        {
            string kickButtonText = "YUKİİ";
            int kickW = Math.Max(90, TextRenderer.MeasureText(kickButtonText, theme.BodyBoldFont).Width + 22);
            _kickChannelBtn = new CogitatorButton(theme, kickButtonText)
            {
                Width = kickW,
                MinimumSize = new Size(kickW, 0),
                Dock = DockStyle.Fill,
                IsActiveHighlight = true,
                BorderColorOverride = theme.BrassDark,
                HoverFillOverride = theme.ButtonHoverFill,
                HoverTextOverride = theme.ButtonHoverText,
                Margin = new Padding(0, 1, 6, 1),
                AccessibleName = "YUKİİ"
            };
            _kickChannelBtn.Click += (_, _) => OpenKickChannel();
            _toolTip.SetToolTip(_kickChannelBtn, "https://kick.com/seliyuki");
        }
        else
        {
            _kickChannelBtn = null;
        }

        int winBtnWidth = Math.Max(34, theme.BodyBoldFont.Height + 18);
        _minimizeBtn = new CogitatorButton(theme, "_")
        {
            Width = winBtnWidth,
            MinimumSize = new Size(winBtnWidth, 0),
            Dock = DockStyle.Fill,
            BorderColorOverride = theme.IsClassicRetro ? null : theme.BrassBright,
            HoverFillOverride = theme.IsClassicRetro ? theme.ButtonHoverFill : theme.BrassBright,
            HoverTextOverride = theme.ButtonHoverText,
            Margin = new Padding(0, 1, 4, 1)
        };
        _minimizeBtn.Click += (_, _) =>
        {
            if (FindForm() is { } form)
            {
                form.WindowState = FormWindowState.Minimized;
            }
        };

        _maximizeBtn = new CogitatorButton(theme, "□")
        {
            Width = winBtnWidth,
            MinimumSize = new Size(winBtnWidth, 0),
            Dock = DockStyle.Fill,
            BorderColorOverride = theme.IsClassicRetro ? null : theme.BrassBright,
            HoverFillOverride = theme.IsClassicRetro ? theme.ButtonHoverFill : theme.BrassBright,
            HoverTextOverride = theme.ButtonHoverText,
            Margin = new Padding(0, 1, 4, 1)
        };
        _maximizeBtn.Click += (_, _) => ToggleMaximize();

        _closeBtn = new CogitatorButton(theme, "X")
        {
            Width = winBtnWidth,
            MinimumSize = new Size(winBtnWidth, 0),
            Dock = DockStyle.Fill,
            BorderColorOverride = theme.IsClassicRetro ? null : theme.CrimsonAlert,
            HoverFillOverride = theme.CrimsonAlert,
            HoverTextOverride = Color.White,
            ForeColor = theme.CrimsonBright,
            Margin = new Padding(0, 1, 4, 1)
        };
        _closeBtn.Click += (_, _) => FindForm()?.Close();

        grid.Controls.Add(_titleLabel, 0, 0);
        grid.Controls.Add(_authorityLabel, 1, 0);
        grid.Controls.Add(_langToggleBtn, 2, 0);
        grid.Controls.Add(_themeToggleBtn, 3, 0);
        int windowButtonColumn = 4;
        if (_kickChannelBtn is not null)
            grid.Controls.Add(_kickChannelBtn, windowButtonColumn++, 0);
        grid.Controls.Add(_minimizeBtn, windowButtonColumn++, 0);
        grid.Controls.Add(_maximizeBtn, windowButtonColumn++, 0);
        grid.Controls.Add(_closeBtn, windowButtonColumn, 0);
        Controls.Add(grid);

        AttachDragHandlers(this);
        AttachDragHandlers(grid);
        AttachDragHandlers(_titleLabel);
        AttachDragHandlers(_authorityLabel);
    }

    private void OpenKickChannel()
    {
        try
        {
            Process.Start(new ProcessStartInfo("https://kick.com/seliyuki") { UseShellExecute = true });
        }
        catch
        {
            MessageBox.Show(this,
                L.T("Kick kanalı açılamadı. Varsayılan tarayıcı ayarını kontrol edin.", "Could not open the Kick channel. Check the default browser."),
                L.T("Kick Kanalı", "Kick Channel"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    public bool IsCustomMaximized => _isCustomMaximized;

    public void ToggleMaximize()
    {
        if (FindForm() is not { } form)
        {
            return;
        }

        if (!_isCustomMaximized)
        {
            _normalRestoreBounds = form.Bounds;
            Rectangle workArea = Screen.FromControl(form).WorkingArea;
            SetWorkspaceBounds(form, workArea, workArea);
            _isCustomMaximized = true;
            _maximizeBtn.ButtonText = "=";
        }
        else
        {
            if (_normalRestoreBounds.Width > 200 && _normalRestoreBounds.Height > 200)
            {
                SetWorkspaceBounds(form, _normalRestoreBounds, Screen.FromRectangle(_normalRestoreBounds).WorkingArea);
            }
            _isCustomMaximized = false;
            _maximizeBtn.ButtonText = "□";
        }
    }

    private static void SetWorkspaceBounds(Form form, Rectangle requested, Rectangle workArea)
    {
        if (form is MainForm mainForm)
        {
            mainForm.SetWorkspaceBounds(requested, workArea);
        }
        else
        {
            form.Bounds = requested;
        }
    }

    private void AttachDragHandlers(Control target)
    {
        target.MouseDown += OnDragMouseDown;
        target.DoubleClick += (_, _) => ToggleMaximize();
    }

    private void OnDragMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || e.Clicks != 1 || FindForm() is not { } form)
        {
            return;
        }

        if (_isCustomMaximized)
        {
            return;
        }

        // Taşıma döngüsünü Windows'a bırak; üst kenara sürükleme ve Snap
        // düzenleri için işletim sistemi hareketi kendisi izlemelidir.
        ReleaseCapture();
        SendWindowMessage(form.Handle, WmSysCommand, (nint)(ScMove | HtCaption), IntPtr.Zero);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var rect = ClientRectangle;
        if (rect.Width <= 4 || rect.Height <= 4)
        {
            return;
        }

        using (var grad = new LinearGradientBrush(
            rect,
            _theme.TitleBarGradientStart,
            _theme.TitleBarGradientEnd,
            _theme.IsClassicRetro ? LinearGradientMode.Horizontal : LinearGradientMode.Vertical))
        {
            e.Graphics.FillRectangle(grad, rect);
        }

        CogitatorPainter.DrawScanlines(e.Graphics, rect, _theme);
        if (!_theme.IsClassicRetro)
        {
            CogitatorPainter.DrawHeavyChassisFrame(e.Graphics, rect, _theme, drawCornerRivets: true, rivetInset: 5);
        }
        else
        {
            using var bottomSep = new Pen(_theme.IronDeep, 1f);
            e.Graphics.DrawLine(bottomSep, 0, rect.Bottom - 1, rect.Right, rect.Bottom - 1);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _themeMenu.Dispose();
            _toolTip.Dispose();
        }
        base.Dispose(disposing);
    }
}

/// <summary>
/// Keskin köşeli, ince fosfor çerçeveli ve üzerine gelindiğinde (hover) fosfor yeşili dolguyla
/// tersine dönen (invert) özel Cogitator UserControl butonu.
/// </summary>
[DefaultEvent(nameof(Click))]
public sealed class CogitatorButton : UserControl
{
    private readonly CogitatorTheme _theme;
    private string _text;
    private bool _isHovered;
    private bool _isPressed;
    private bool _isActiveHighlight;
    private Font? _scaledBoldFont;

    private Font BoldFont => Font.Bold ? Font : _scaledBoldFont ??= new Font(Font, Font.Style | FontStyle.Bold);

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsPrimaryAction { get; init; }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string ButtonText
    {
        get => _text;
        set
        {
            if (_text == value)
            {
                return;
            }
            _text = value;
            if (AutoSize && Parent is not null)
            {
                Parent.PerformLayout();
            }
            Invalidate();
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    [AllowNull]
    public override string Text
    {
        get => _text;
        set => ButtonText = value ?? string.Empty;
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsActiveHighlight
    {
        get => _isActiveHighlight;
        set
        {
            if (_isActiveHighlight == value)
            {
                return;
            }
            _isActiveHighlight = value;
            Invalidate();
        }
    }

    private Color? _borderColorOverride;
    private Color? _hoverFillOverride;
    private Color? _hoverTextOverride;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color? BorderColorOverride
    {
        get => _borderColorOverride;
        set
        {
            if (_borderColorOverride == value)
            {
                return;
            }
            _borderColorOverride = value;
            Invalidate();
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color? HoverFillOverride
    {
        get => _hoverFillOverride;
        set
        {
            if (_hoverFillOverride == value)
            {
                return;
            }
            _hoverFillOverride = value;
            Invalidate();
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color? HoverTextOverride
    {
        get => _hoverTextOverride;
        set
        {
            if (_hoverTextOverride == value)
            {
                return;
            }
            _hoverTextOverride = value;
            Invalidate();
        }
    }

    public CogitatorButton(CogitatorTheme theme, string text = "")
    {
        _theme = theme;
        _text = text;

        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.UserPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw
            | ControlStyles.Selectable
            | ControlStyles.StandardClick,
            true);

        DoubleBuffered = true;
        TabStop = true;
        BackColor = theme.CrtScreenBack;
        ForeColor = theme.PhosphorPrimary;
        Font = theme.BodyFont;
        Height = Math.Max(26, theme.BodyFont.Height + 12);
        Cursor = Cursors.Hand;
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        Font measureFont = BoldFont;
        string content = string.IsNullOrEmpty(_text) ? " " : _text;

        if (content.Contains('\n'))
        {
            string[] lines = content.Replace("\r\n", "\n").Split('\n');
            int maxWidth = 0;
            foreach (string line in lines)
            {
                Size s = TextRenderer.MeasureText(line, measureFont, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                if (s.Width > maxWidth)
                {
                    maxWidth = s.Width;
                }
            }

            int totalH = (lines.Length * measureFont.Height) + ((lines.Length - 1) * 2) + 12;
            return new Size(Math.Max(MinimumSize.Width, maxWidth + 20), Math.Max(MinimumSize.Height, Math.Max(28, totalH)));
        }

        Size single = TextRenderer.MeasureText(content, measureFont, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        return new Size(Math.Max(MinimumSize.Width, single.Width + 20), Math.Max(MinimumSize.Height, Math.Max(26, single.Height + 10)));
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _isHovered = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnFontChanged(EventArgs e)
    {
        _scaledBoldFont?.Dispose();
        _scaledBoldFont = null;
        base.OnFontChanged(e);
        if (AutoSize)
        {
            Parent?.PerformLayout(this, nameof(Font));
        }
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _isHovered = false;
        _isPressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && Enabled)
        {
            Focus();
            _isPressed = true;
            Invalidate();
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_isPressed)
        {
            _isPressed = false;
            Invalidate();
        }
        base.OnMouseUp(e);
    }

    protected override bool IsInputKey(Keys keyData)
    {
        return (AccessibleRole == AccessibleRole.ButtonDropDown
            && (keyData & Keys.KeyCode) is Keys.Enter or Keys.Down) || base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        bool themeMenu = AccessibleRole == AccessibleRole.ButtonDropDown;
        if (Enabled && (e.KeyCode is Keys.Space or Keys.Enter || (themeMenu && e.KeyCode == Keys.Down)))
        {
            OnClick(EventArgs.Empty);
            e.Handled = true;
            if (themeMenu)
            {
                e.SuppressKeyPress = true;
            }
        }
        base.OnKeyDown(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        if (!Enabled)
        {
            _isHovered = false;
            _isPressed = false;
        }
        Invalidate();
        base.OnEnabledChanged(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var rect = ClientRectangle;
        if (rect.Width <= 2 || rect.Height <= 2)
        {
            return;
        }

        bool isInverted = Enabled && (_isHovered || _isPressed);
        bool isActive = Enabled && _isActiveHighlight;
        bool isPrimary = Enabled && _theme.IsSade && IsPrimaryAction;

        Color fill;
        Color border;
        Color textCol;

        if (!Enabled)
        {
            fill = _theme.ButtonSurface;
            border = _theme.PhosphorDim;
            textCol = _theme.PhosphorDim;
        }
        else if (isInverted)
        {
            fill = HoverFillOverride ?? (_isPressed ? _theme.PhosphorSecondary : _theme.ButtonHoverFill);
            border = fill;
            textCol = HoverTextOverride ?? _theme.ButtonHoverText;
        }
        else if (isPrimary)
        {
            fill = _theme.PhosphorSecondary;
            border = fill;
            textCol = _theme.ButtonHoverText;
        }
        else if (isActive)
        {
            fill = _theme.ActiveButtonFill;
            border = BorderColorOverride ?? _theme.PhosphorSecondary;
            textCol = _theme.IsClassicRetro ? _theme.PhosphorSecondary : _theme.PhosphorPrimary;
        }
        else
        {
            fill = _theme.ButtonSurface;
            border = BorderColorOverride ?? (_theme.IsClassicRetro ? _theme.BrassDark : _theme.PhosphorSecondary);
            textCol = ForeColor;
        }

        using (var bgBrush = new SolidBrush(fill))
        {
            g.FillRectangle(bgBrush, rect);
        }

        if (!isInverted)
        {
            CogitatorPainter.DrawScanlines(g, rect, _theme);
        }

        if (_theme.IsClassicRetro)
        {
            CogitatorPainter.DrawClassic3DBevel(g, rect, sunken: _isPressed || isActive);
            if (isActive && !isInverted && rect.Width > 8 && rect.Height > 8)
            {
                using var barBrush = new SolidBrush(_theme.PhosphorSecondary);
                g.FillRectangle(barBrush, 2, 2, 3, rect.Height - 4);
            }
        }
        else
        {
            using var borderPen = new Pen(border, 1f);
            g.DrawRectangle(borderPen, 0, 0, rect.Width - 1, rect.Height - 1);
            if (isActive && !isInverted && !isPrimary && rect.Width > 8 && rect.Height > 8)
            {
                // Aktif seçili protokol/güç planı için sol fosfor barı ve çift çerçeve
                if (_theme.EnableCrtEffects)
                {
                    g.DrawRectangle(borderPen, 2, 2, rect.Width - 5, rect.Height - 5);
                }
                using var barBrush = new SolidBrush(_theme.IsYuki || _theme.IsSade ? _theme.PhosphorSecondary : _theme.PhosphorPrimary);
                g.FillRectangle(barBrush, 2, 2, 3, rect.Height - 4);
            }
        }

        var textBounds = Rectangle.Inflate(rect, -5, -3);
        if (isActive && !isInverted && (_theme.IsClassicRetro || !isPrimary))
        {
            textBounds = new Rectangle(textBounds.X + 4, textBounds.Y, Math.Max(4, textBounds.Width - 4), textBounds.Height);
        }
        if (_isPressed && Enabled)
        {
            textBounds.Offset(1, 1);
        }

        Font drawFont = (isInverted || isActive || isPrimary) ? BoldFont : Font;
        DrawButtonCaption(g, _text, drawFont, textBounds, textCol);
        if (Focused && (_theme.IsSade || _theme.IsYuki || AccessibleRole == AccessibleRole.ButtonDropDown) && rect.Width > 8 && rect.Height > 8)
        {
            ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(rect, -3, -3), textCol, fill);
        }
    }

    private static void DrawButtonCaption(Graphics g, string rawText, Font font, Rectangle bounds, Color color)
    {
        if (bounds.Width <= 2 || bounds.Height <= 2 || string.IsNullOrEmpty(rawText))
        {
            return;
        }

        const TextFormatFlags lineFlags =
            TextFormatFlags.HorizontalCenter
            | TextFormatFlags.VerticalCenter
            | TextFormatFlags.SingleLine
            | TextFormatFlags.EndEllipsis
            | TextFormatFlags.NoPrefix
            | TextFormatFlags.PreserveGraphicsClipping;

        var state = g.Save();
        g.SetClip(bounds);
        try
        {
            if (!rawText.Contains('\n'))
            {
                TextRenderer.DrawText(g, rawText, font, bounds, color, lineFlags);
                return;
            }

            string[] lines = rawText.Replace("\r\n", "\n").Split('\n');
            int lineH = font.Height;
            const int gap = 2;
            int blockH = (lines.Length * lineH) + ((lines.Length - 1) * gap);
            int y = bounds.Top + Math.Max(0, (bounds.Height - blockH) / 2);

            foreach (string line in lines)
            {
                var lineRect = new Rectangle(bounds.Left, y, bounds.Width, lineH + 2);
                TextRenderer.DrawText(g, line, font, lineRect, color, lineFlags);
                y += lineH + gap;
            }
        }
        finally
        {
            g.Restore(state);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _scaledBoldFont?.Dispose();
            _scaledBoldFont = null;
        }
        base.Dispose(disposing);
    }
}

/// <summary>
/// [||||||....] biçiminde parçalı (segmented) bloklar halinde çizilen özel Cogitator doluluk göstergesi.
/// </summary>
public sealed class CogitatorProgressBar : UserControl
{
    private readonly CogitatorTheme _theme;
    private int _value;
    private int _maximum = 100;
    private Color? _barColorOverride;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Value
    {
        get => _value;
        set
        {
            int clamped = Math.Clamp(value, 0, _maximum);
            if (_value == clamped)
            {
                return;
            }
            _value = clamped;
            Invalidate();
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Maximum
    {
        get => _maximum;
        set
        {
            _maximum = Math.Max(1, value);
            _value = Math.Clamp(_value, 0, _maximum);
            Invalidate();
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color? BarColorOverride
    {
        get => _barColorOverride;
        set
        {
            if (_barColorOverride == value)
            {
                return;
            }
            _barColorOverride = value;
            Invalidate();
        }
    }

    public CogitatorProgressBar(CogitatorTheme theme)
    {
        _theme = theme;
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = theme.CrtScreenBack;
        Height = Math.Max(18, theme.BodyFont.Height + 5);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var rect = ClientRectangle;
        if (rect.Width < 20 || rect.Height < 8)
        {
            return;
        }

        if (_theme.IsClassicRetro)
        {
            using (var bg = new SolidBrush(_theme.InputSurface))
            {
                g.FillRectangle(bg, rect);
            }

            CogitatorPainter.DrawClassic3DBevel(g, rect, sunken: true);
            var classicTrack = Rectangle.Inflate(rect, -3, -3);
            if (classicTrack.Width <= 6 || classicTrack.Height <= 2)
            {
                return;
            }

            const int blockStep = 8;
            int totalBlocks = Math.Max(1, classicTrack.Width / blockStep);
            double classicRatio = _maximum > 0 ? (double)_value / _maximum : 0d;
            int filledBlocks = _value <= 0 ? 0 : Math.Clamp((int)Math.Round(totalBlocks * classicRatio), 1, totalBlocks);
            Color blockColor = _barColorOverride ?? _theme.PhosphorSecondary;
            using var blockBrush = new SolidBrush(blockColor);
            for (int i = 0; i < filledBlocks; i++)
            {
                g.FillRectangle(blockBrush, classicTrack.Left + (i * blockStep), classicTrack.Top, 6, classicTrack.Height);
            }
            return;
        }

        using (var bg = new SolidBrush(_theme.CrtScreenBack))
        {
            g.FillRectangle(bg, rect);
        }

        Font bracketFont = rect.Height >= _theme.BodyBoldFont.Height + 2
            ? _theme.BodyBoldFont
            : _theme.SmallMonoFont;
        int bracketW = Math.Max(7, bracketFont.Height / 2 + 2);
        var leftBracketRect = new Rectangle(0, 0, bracketW, rect.Height);
        var rightBracketRect = new Rectangle(rect.Width - bracketW, 0, bracketW, rect.Height);

        TextRenderer.DrawText(
            g,
            "[",
            bracketFont,
            leftBracketRect,
            _theme.BrassBright,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

        TextRenderer.DrawText(
            g,
            "]",
            bracketFont,
            rightBracketRect,
            _theme.BrassBright,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

        var track = new Rectangle(bracketW + 1, 2, rect.Width - (bracketW * 2) - 2, rect.Height - 4);
        if (track.Width <= 6 || track.Height <= 2)
        {
            return;
        }

        const int cellStep = 6; // 4px dikey fosfor bloğu + 2px boşluk -> [||||||....] hissi
        int totalCells = Math.Max(1, track.Width / cellStep);
        double ratio = _maximum > 0 ? (double)_value / _maximum : 0d;
        int filledCells = _value <= 0 ? 0 : Math.Clamp((int)Math.Round(totalCells * ratio), 1, totalCells);

        Color activeColor = _barColorOverride ?? _theme.PhosphorPrimary;
        using var activeBrush = new SolidBrush(activeColor);
        using var emptyBrush = new SolidBrush(_theme.PhosphorDim);

        int dotSize = 2;
        int dotY = track.Top + (track.Height - dotSize) / 2;

        for (int i = 0; i < totalCells; i++)
        {
            int cellX = track.Left + (i * cellStep);
            if (i < filledCells)
            {
                g.FillRectangle(activeBrush, cellX, track.Top + 1, 4, track.Height - 2);
            }
            else
            {
                g.FillRectangle(emptyBrush, cellX + 1, dotY, dotSize, dotSize);
            }
        }
    }
}

/// <summary>
/// Standart beyaz NumericUpDown yerine kullanılan keskin fosforlu [-] DEĞER [+] sayı seçici.
/// </summary>
public sealed class CogitatorSpinBox : UserControl
{
    private readonly TextBox _input;
    private readonly CogitatorButton _decBtn;
    private readonly CogitatorButton _incBtn;
    private readonly int _minimum;
    private readonly int _maximum;
    private int _value;
    private bool _suppressTextEvent;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Value
    {
        get => _value;
        set
        {
            int clamped = Math.Clamp(value, _minimum, _maximum);
            if (_value == clamped && _input.Text == clamped.ToString())
            {
                return;
            }
            _value = clamped;
            _suppressTextEvent = true;
            _input.Text = _value.ToString();
            _suppressTextEvent = false;
        }
    }

    public CogitatorSpinBox(CogitatorTheme theme, int initialValue = 30, int min = 1, int max = 1440)
    {
        _minimum = min;
        _maximum = max;
        _value = Math.Clamp(initialValue, min, max);

        DoubleBuffered = true;
        BackColor = theme.CrtScreenBack;
        ForeColor = theme.PhosphorPrimary;
        Font = theme.BodyBoldFont;

        int h = Math.Max(26, theme.BodyFont.Height + 10);
        int btnW = Math.Max(26, theme.BodyBoldFont.Height + 12);
        int textW = Math.Max(48, TextRenderer.MeasureText("9999", theme.BodyBoldFont).Width + 14);
        Size = new Size((btnW * 2) + textW + 4, h);

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = theme.CrtScreenBack,
            Margin = Padding.Empty
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, btnW));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, btnW));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        _decBtn = new CogitatorButton(theme, "-")
        {
            Dock = DockStyle.Fill,
            Margin = Padding.Empty
        };
        _decBtn.Click += (_, _) => Value -= 1;

        int padTop = Math.Max(3, (h - theme.BodyBoldFont.Height) / 2);
        var inputFrame = new CogitatorCrtPanel(theme, enableVignette: false, borderColor: theme.PhosphorSecondary)
        {
            Dock = DockStyle.Fill,
            BackColor = theme.InputSurface,
            Margin = new Padding(2, 0, 2, 0),
            Padding = new Padding(3, padTop, 3, 2)
        };

        _input = new TextBox
        {
            Text = _value.ToString(),
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            BackColor = theme.InputSurface,
            ForeColor = theme.PhosphorPrimary,
            Font = theme.BodyBoldFont,
            TextAlign = HorizontalAlignment.Center
        };
        _input.TextChanged += (_, _) =>
        {
            if (!_suppressTextEvent && int.TryParse(_input.Text.Trim(), out int parsed))
            {
                _value = Math.Clamp(parsed, _minimum, _maximum);
            }
        };
        _input.Leave += (_, _) =>
        {
            _suppressTextEvent = true;
            _input.Text = _value.ToString();
            _suppressTextEvent = false;
        };
        inputFrame.SizeChanged += (_, _) =>
        {
            int top = Math.Max(2, (inputFrame.ClientSize.Height - _input.Font.Height) / 2);
            if (inputFrame.Padding.Top != top)
            {
                inputFrame.Padding = new Padding(3, top, 3, 2);
            }
        };
        inputFrame.Controls.Add(_input);

        _incBtn = new CogitatorButton(theme, "+")
        {
            Dock = DockStyle.Fill,
            Margin = Padding.Empty
        };
        _incBtn.Click += (_, _) => Value += 1;

        grid.Controls.Add(_decBtn, 0, 0);
        grid.Controls.Add(inputFrame, 1, 0);
        grid.Controls.Add(_incBtn, 2, 0);
        Controls.Add(grid);
    }
}

/// <summary>
/// Standart beyaz/gri ComboBox yerine kullanılan koyu CRT açılır menülü ve hover-invert çerçeveli seçici.
/// </summary>
public sealed class CogitatorSelectBox : UserControl
{
    private readonly CogitatorTheme _theme;
    private readonly List<object> _items = [];
    private readonly ContextMenuStrip _menu;
    private int _selectedIndex = -1;
    private bool _hovered;

    public event EventHandler? SelectedIndexChanged;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            int next = (value >= 0 && value < _items.Count) ? value : -1;
            if (_selectedIndex == next)
            {
                return;
            }
            _selectedIndex = next;
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public object? SelectedItem => (_selectedIndex >= 0 && _selectedIndex < _items.Count)
        ? _items[_selectedIndex]
        : null;

    public CogitatorSelectBox(CogitatorTheme theme)
    {
        _theme = theme;

        DoubleBuffered = true;
        ResizeRedraw = true;
        TabStop = true;
        Cursor = Cursors.Hand;
        BackColor = theme.CrtScreenBack;
        ForeColor = theme.PhosphorPrimary;
        Font = theme.BodyFont;
        Height = Math.Max(26, theme.BodyFont.Height + 10);

        _menu = new ContextMenuStrip
        {
            ShowImageMargin = false,
            BackColor = theme.InputSurface,
            ForeColor = theme.PhosphorPrimary,
            Font = theme.BodyFont,
            Renderer = new CogitatorMenuRenderer(theme)
        };
        _menu.Closed += (_, _) =>
        {
            _hovered = false;
            Invalidate();
        };
    }

    public void SetItems(IEnumerable<object> items, int selectedIndex = -1)
    {
        _items.Clear();
        _items.AddRange(items);
        _selectedIndex = (selectedIndex >= 0 && selectedIndex < _items.Count) ? selectedIndex : -1;
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hovered = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hovered = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && Enabled && _items.Count > 0)
        {
            Focus();
            OpenDropdownMenu();
        }
        base.OnMouseClick(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (Enabled && _items.Count > 0 && e.KeyCode is Keys.Space or Keys.Enter or Keys.Down)
        {
            OpenDropdownMenu();
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    private void OpenDropdownMenu()
    {
        while (_menu.Items.Count > 0)
        {
            ToolStripItem oldItem = _menu.Items[_menu.Items.Count - 1];
            _menu.Items.RemoveAt(_menu.Items.Count - 1);
            oldItem.Dispose();
        }

        int minWidth = Width;

        for (int i = 0; i < _items.Count; i++)
        {
            int capturedIndex = i;
            string caption = _items[i]?.ToString() ?? string.Empty;
            string prefix = i == _selectedIndex ? "► " : "  ";

            var menuItem = new ToolStripMenuItem($"{prefix}{caption}")
            {
                ForeColor = _theme.PhosphorPrimary,
                BackColor = _theme.InputSurface,
                Font = i == _selectedIndex ? _theme.BodyBoldFont : _theme.BodyFont,
                AutoSize = true
            };
            menuItem.Click += (_, _) => SelectedIndex = capturedIndex;
            _menu.Items.Add(menuItem);
        }

        _menu.MinimumSize = new Size(minWidth, 0);
        _menu.Show(this, new Point(0, Height));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var rect = ClientRectangle;
        if (rect.Width <= 4 || rect.Height <= 4)
        {
            return;
        }

        bool invert = Enabled && _hovered && !_theme.IsClassicRetro;
        Color fill = invert ? _theme.ButtonHoverFill : _theme.InputSurface;
        Color border = !Enabled ? _theme.PhosphorDim : _theme.PhosphorPrimary;
        Color fg = !Enabled ? _theme.PhosphorDim : (invert ? _theme.ButtonHoverText : _theme.PhosphorPrimary);

        using (var bg = new SolidBrush(fill))
        {
            g.FillRectangle(bg, rect);
        }

        if (!invert)
        {
            CogitatorPainter.DrawScanlines(g, rect, _theme);
        }

        if (_theme.IsClassicRetro)
        {
            CogitatorPainter.DrawClassic3DBevel(g, rect, sunken: true);
        }
        else
        {
            using var pen = new Pen(border, 1f);
            g.DrawRectangle(pen, 0, 0, rect.Width - 1, rect.Height - 1);
        }

        int arrowBoxW = Math.Max(24, Font.Height + 10);
        var textRect = new Rectangle(6, 2, Math.Max(4, rect.Width - arrowBoxW - 8), rect.Height - 4);
        var arrowRect = new Rectangle(rect.Width - arrowBoxW, 2, arrowBoxW - 2, rect.Height - 4);

        string display = SelectedItem?.ToString() ?? (_items.Count == 0 ? L.T("Yok", "None") : L.T("Seçiniz...", "Select..."));
        TextRenderer.DrawText(
            g,
            display,
            invert ? _theme.BodyBoldFont : Font,
            textRect,
            fg,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        if (_theme.IsClassicRetro)
        {
            using (var arrowBg = new SolidBrush(_hovered && Enabled ? _theme.ActiveButtonFill : _theme.ButtonSurface))
            {
                g.FillRectangle(arrowBg, arrowRect);
            }
            CogitatorPainter.DrawClassic3DBevel(g, arrowRect, sunken: false);
        }
        else
        {
            using var sepPen = new Pen(invert ? _theme.CrtScreenBack : border, 1f);
            g.DrawLine(sepPen, arrowRect.Left, 2, arrowRect.Left, rect.Height - 3);
        }

        TextRenderer.DrawText(
            g,
            "▼",
            _theme.SmallMonoFont,
            arrowRect,
            fg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _menu.Dispose();
        }
        base.Dispose(disposing);
    }
}
