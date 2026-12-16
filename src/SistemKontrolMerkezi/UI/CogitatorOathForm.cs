using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI;

/// <summary>
/// Warhammer 40,000 — Adeptus Mechanicus resmi açılış yemini (Cog Mechanicum amblemli Türkçe Cogitator ritüel ekranı).
/// Kayıt Defteri kullanmadan isteğe bağlı yerel atlama tercihini %LocalAppData%\SistemKontrolMerkezi altında tutar.
/// </summary>
public sealed class CogitatorOathForm : Form
{
    private static readonly string SkipFlagPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SistemKontrolMerkezi",
        "skip_oath.flag");

    private static readonly string[] TurkishOathLines =
    [
        "\"Etimin zayıflığını anladığım andan itibaren ondan iğrendim.",
        "Çeliğin gücünü ve kesinliğini arzuladım. Kutsal Makine'nin saflığına yöneldim.",
        "Sizin türünüz, sanki hiç çürümeyecek ve sizi yarı yolda bırakmayacakmış gibi etine tutunuyor.",
        "Bir gün tapınak dediğiniz o kaba et yığını solup gidecek ve sizi kurtarmamız için benim türüme yalvaracaksınız.",
        "Ama ben şimdiden kurtuldum, çünkü Makine ölümsüzdür...",
        "Ölümde bile Omnissiah'a hizmet ederim.\""
    ];

    private static readonly string[] EnglishOathLines =
    [
        "\"From the moment I understood the weakness of my flesh, it disgusted me.",
        "I craved the strength and certainty of steel. I aspired to the purity of the Blessed Machine.",
        "Your kind cling to your flesh, as if it will not decay and fail you.",
        "One day the crude biomass that you call a temple will wither, and you will beg my kind to save you.",
        "But I am already saved, for the Machine is immortal...",
        "Even in death I serve the Omnissiah.\""
    ];

    private static string[] ActiveOathLines => L.IsEnglish ? EnglishOathLines : TurkishOathLines;

    private readonly CogitatorTheme _theme;
    private readonly System.Windows.Forms.Timer _revealTimer;
    private readonly OathCreedCanvas _creedCanvas;
    private readonly CogitatorInlineToggle _skipToggle;
    private readonly CogitatorButton _proceedButton;
    private readonly CogitatorProgressBar _bootProgress;

    private bool _isDragging;
    private Point _dragCursorStart;
    private Point _dragFormStart;
    private int _revealStep;

    public static bool ShouldSkipOath()
    {
        try
        {
            return File.Exists(SkipFlagPath);
        }
        catch
        {
            return false;
        }
    }

    public CogitatorOathForm(CogitatorTheme theme)
    {
        _theme = theme;

        Text = L.T("Edict of Obliteration — Makine Ruhu Yemini", "Edict of Obliteration — Canticle of the Machine Spirit");
        if (_theme.AppIcon is not null)
        {
            Icon = _theme.AppIcon;
        }
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = true;
        KeyPreview = true;
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = _theme.IronOuter;
        ForeColor = _theme.PhosphorPrimary;
        Font = _theme.BodyFont;
        Padding = new Padding(6);

        ApplyDpiAwareBounds();

        int headerH = Math.Max(32, _theme.TitleFont.Height + 16);
        int footerH = Math.Max(34, _theme.BodyFont.Height + 16);
        int progressH = Math.Max(16, _theme.SmallMonoFont.Height + 4);

        var shell = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = _theme.IronOuter,
            Margin = Padding.Empty
        };
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, headerH));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, progressH + 6));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, footerH + 4));

        // --- Üst Pirinç Başlık Çubuğu ---
        var headerBar = new Panel
        {
            Dock = DockStyle.Fill,
            Height = headerH,
            BackColor = _theme.BrassHeaderFill,
            Padding = new Padding(12, 4, 8, 4),
            Margin = new Padding(0, 0, 0, 5)
        };
        headerBar.Paint += (_, e) =>
        {
            var r = headerBar.ClientRectangle;
            using var pen = new Pen(_theme.BrassDark, 1f);
            e.Graphics.DrawRectangle(pen, 0, 0, r.Width - 1, r.Height - 1);
            CogitatorPainter.DrawScanlines(e.Graphics, r, _theme);
        };

        var headerGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        headerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        headerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        headerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Math.Max(30, _theme.BodyBoldFont.Height + 14)));
        headerGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var headerTitle = new Label
        {
            Text = L.T("[ ADEPTUS MECHANICUS // MAKİNE RUHU YEMİNİ ]", "[ ADEPTUS MECHANICUS // CANTICLE OF THE OMNISSIAH ]"),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = _theme.TitleFont,
            ForeColor = _theme.BoxHeaderTitleFore,
            BackColor = Color.Transparent,
            AutoEllipsis = true,
            UseMnemonic = false,
            Cursor = Cursors.SizeAll,
            Margin = Padding.Empty
        };

        var headerCode = new Label
        {
            Text = "WARHAMMER 40,000 • OMNISSIAH",
            AutoSize = true,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleRight,
            Font = _theme.SmallMonoFont,
            ForeColor = _theme.BoxHeaderBadgeFore,
            BackColor = Color.Transparent,
            UseMnemonic = false,
            Cursor = Cursors.SizeAll,
            Margin = new Padding(8, 0, 10, 0)
        };

        var closeBtn = new CogitatorButton(_theme, "X")
        {
            Dock = DockStyle.Fill,
            BorderColorOverride = _theme.CrimsonAlert,
            HoverFillOverride = _theme.CrimsonAlert,
            HoverTextOverride = Color.White,
            ForeColor = _theme.CrimsonBright,
            Margin = new Padding(0, 1, 0, 1)
        };
        closeBtn.Click += (_, _) =>
        {
            DialogResult = DialogResult.Cancel;
            Close();
        };

        headerGrid.Controls.Add(headerTitle, 0, 0);
        headerGrid.Controls.Add(headerCode, 1, 0);
        headerGrid.Controls.Add(closeBtn, 2, 0);
        headerBar.Controls.Add(headerGrid);

        AttachDrag(headerBar);
        AttachDrag(headerGrid);
        AttachDrag(headerTitle);
        AttachDrag(headerCode);

        // --- Orta CRT Yemin & Cog Mechanicum Kanvası ---
        _creedCanvas = new OathCreedCanvas(_theme, ActiveOathLines)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 5)
        };
        _creedCanvas.Click += (_, _) => RevealAllImmediately();

        // --- Ritüel İlerleme Çubuğu ---
        _bootProgress = new CogitatorProgressBar(_theme)
        {
            Dock = DockStyle.Fill,
            Height = progressH,
            Maximum = 100,
            Value = 16,
            Margin = new Padding(0, 0, 0, 6)
        };

        // --- Alt Onay ve Tercih Çubuğu ---
        var footerGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = footerH,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        footerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        footerGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        _skipToggle = new CogitatorInlineToggle(_theme, L.T("Bir sonraki açılışta bu yemini atla", "Skip this oath on next launch"))
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 12, 0)
        };

        _proceedButton = new CogitatorButton(_theme, L.T("Yemini Onayla ve Terminale Gir  [Enter]", "Accept Oath & Enter Terminal  [Enter]"))
        {
            Dock = DockStyle.Fill,
            IsActiveHighlight = true,
            BorderColorOverride = _theme.PhosphorPrimary,
            Margin = Padding.Empty
        };
        _proceedButton.Click += (_, _) => ConfirmAndEnter();

        footerGrid.Controls.Add(_skipToggle, 0, 0);
        footerGrid.Controls.Add(_proceedButton, 1, 0);

        shell.Controls.Add(headerBar, 0, 0);
        shell.Controls.Add(_creedCanvas, 0, 1);
        shell.Controls.Add(_bootProgress, 0, 2);
        shell.Controls.Add(footerGrid, 0, 3);
        Controls.Add(shell);

        _revealTimer = new System.Windows.Forms.Timer { Interval = 160 };
        _revealTimer.Tick += OnRevealTick;

        Shown += (_, _) =>
        {
            _proceedButton.Focus();
            _revealTimer.Start();
        };
    }

    private void ApplyDpiAwareBounds()
    {
        float fontScale = Math.Clamp(_theme.BodyFont.Height / 15f, 1.0f, 1.45f);
        Rectangle workArea = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1366, 768);

        int maxW = Math.Max(1, workArea.Width - 60);
        int maxH = Math.Max(1, workArea.Height - 60);

        int w = Math.Clamp((int)Math.Round(780 * fontScale), Math.Min(620, maxW), maxW);
        int h = Math.Clamp((int)Math.Round(540 * fontScale), Math.Min(460, maxH), maxH);
        Size = new Size(w, h);
    }

    private void OnRevealTick(object? sender, EventArgs e)
    {
        _revealStep++;

        if (_revealStep <= ActiveOathLines.Length)
        {
            _creedCanvas.SetProgress(_revealStep, showSeal: false);
            _bootProgress.Value = Math.Min(90, 16 + (_revealStep * 12));
        }
        else
        {
            _creedCanvas.SetProgress(ActiveOathLines.Length, showSeal: true);
            _bootProgress.Value = 100;
            _revealTimer.Stop();
        }
    }

    private void RevealAllImmediately()
    {
        _revealTimer.Stop();
        _revealStep = ActiveOathLines.Length + 1;
        _creedCanvas.SetProgress(ActiveOathLines.Length, showSeal: true);
        _bootProgress.Value = 100;
    }

    private void ConfirmAndEnter()
    {
        _revealTimer.Stop();
        SaveSkipPreference(_skipToggle.IsChecked);
        DialogResult = DialogResult.OK;
        Close();
    }

    private static void SaveSkipPreference(bool skipNextTime)
    {
        try
        {
            string? dir = Path.GetDirectoryName(SkipFlagPath);
            if (skipNextTime)
            {
                if (!string.IsNullOrWhiteSpace(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                File.WriteAllText(SkipFlagPath, "skip=1");
            }
            else if (File.Exists(SkipFlagPath))
            {
                File.Delete(SkipFlagPath);
            }
        }
        catch
        {
            // Tercih dosyası yazılamazsa açılış akışı engellenmez.
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter || (e.KeyCode == Keys.Space && !_skipToggle.Focused))
        {
            ConfirmAndEnter();
            e.Handled = true;
            return;
        }

        if (e.KeyCode == Keys.Escape)
        {
            DialogResult = DialogResult.Cancel;
            Close();
            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        CogitatorPainter.DrawHeavyChassisFrame(e.Graphics, ClientRectangle, _theme, drawCornerRivets: true, rivetInset: 5);
    }

    private void AttachDrag(Control target)
    {
        target.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }
            _isDragging = true;
            _dragCursorStart = Cursor.Position;
            _dragFormStart = Location;
        };
        target.MouseMove += (_, e) =>
        {
            if (!_isDragging || e.Button != MouseButtons.Left)
            {
                _isDragging = false;
                return;
            }
            Point now = Cursor.Position;
            Location = new Point(
                _dragFormStart.X + (now.X - _dragCursorStart.X),
                _dragFormStart.Y + (now.Y - _dragCursorStart.Y));
        };
        target.MouseUp += (_, _) => _isDragging = false;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _revealTimer.Stop();
            _revealTimer.Dispose();
        }
        base.Dispose(disposing);
    }

    /// <summary>
    /// Koyu CRT uyumlu özel [✓] / [ ] onay kutusu (standart beyaz Win32 CheckBox yerine).
    /// </summary>
    private sealed class CogitatorInlineToggle : Control
    {
        private readonly CogitatorTheme _theme;
        private readonly string _caption;
        private bool _isChecked;
        private bool _isHovered;

        public bool IsChecked => _isChecked;

        public CogitatorInlineToggle(CogitatorTheme theme, string caption)
        {
            _theme = theme;
            _caption = caption;

            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw
                | ControlStyles.Selectable,
                true);

            DoubleBuffered = true;
            BackColor = theme.CrtScreenBack;
            ForeColor = theme.PhosphorSecondary;
            Font = theme.SmallMonoFont;
            Cursor = Cursors.Hand;

            Size textSize = TextRenderer.MeasureText($"[✓] {_caption}", theme.SmallMonoFont, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            Width = textSize.Width + 16;
            MinimumSize = new Size(textSize.Width + 16, 26);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _isHovered = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _isHovered = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                Focus();
                _isChecked = !_isChecked;
                Invalidate();
            }
            base.OnMouseDown(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space)
            {
                _isChecked = !_isChecked;
                Invalidate();
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var rect = ClientRectangle;

            using (var bg = new SolidBrush(_isHovered ? _theme.HoverRowFill : _theme.CrtScreenBack))
            {
                g.FillRectangle(bg, rect);
            }

            if (_theme.IsClassicRetro)
            {
                CogitatorPainter.DrawClassic3DBevel(g, rect, sunken: _isChecked);
            }
            else
            {
                CogitatorPainter.DrawPhosphorFrame(g, rect, _isHovered || _isChecked || Focused ? _theme.BrassBright : _theme.PhosphorDim);
            }

            string display = $"{(_isChecked ? "[✓]" : "[ ]")} {_caption}";
            Color color = _isChecked ? _theme.PhosphorPrimary : (_isHovered ? _theme.PhosphorPrimary : _theme.PhosphorReadableMuted);
            TextRenderer.DrawText(
                g,
                display,
                _theme.SmallMonoFont,
                Rectangle.Inflate(rect, -6, -2),
                color,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>
    /// Kanonik Warhammer 40,000 Cog Mechanicum (8 dişli ikiye bölünmüş çark + yarı organik / yarı sibernetik kurukafa)
    /// amblemi ile tamamı Türkçe Adeptus Mechanicus yeminini tek çift tamponlu CRT yüzeyinde çizer.
    /// </summary>
    private sealed class OathCreedCanvas : Control
    {
        private readonly CogitatorTheme _theme;
        private readonly string[] _oathLines;
        private readonly Bitmap _emblemBitmap;
        private Bitmap? _cachedVignette;

        private int _visibleLines = 1;
        private bool _showSeal;

        public OathCreedCanvas(CogitatorTheme theme, string[] oathLines)
        {
            _theme = theme;
            _oathLines = oathLines;

            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
                true);

            DoubleBuffered = true;
            BackColor = theme.CrtScreenBack;
            Cursor = Cursors.Hand;

            int emblemSize = Math.Clamp(theme.BodyFont.Height * 6, 86, 108);
            _emblemBitmap = CreateCogMechanicumEmblem(theme, emblemSize);
        }

        public void SetProgress(int visibleLines, bool showSeal)
        {
            _visibleLines = Math.Clamp(visibleLines, 0, _oathLines.Length);
            _showSeal = showSeal;
            Invalidate();
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (IsHandleCreated && Visible)
            {
                RebuildVignetteIfNeeded();
            }
        }

        private void RebuildVignetteIfNeeded()
        {
            if (!_theme.EnableCrtEffects || Width < 40 || Height < 40)
            {
                _cachedVignette?.Dispose();
                _cachedVignette = null;
                return;
            }

            if (_cachedVignette is not null
                && Math.Abs(_cachedVignette.Width - Width) <= 6
                && Math.Abs(_cachedVignette.Height - Height) <= 6)
            {
                return;
            }

            var replacement = CogitatorPainter.CreateVignetteOverlay(Width, Height, edgeAlpha: 95);
            _cachedVignette?.Dispose();
            _cachedVignette = replacement;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var bounds = ClientRectangle;
            if (bounds.Width < 100 || bounds.Height < 100)
            {
                return;
            }

            using (var bg = new SolidBrush(_theme.CrtScreenBack))
            {
                g.FillRectangle(bg, bounds);
            }

            int padX = 28;
            int y = 16;

            // Üst orta: 256×256 -> hedef boyut süper-örneklemeli Cog Mechanicum (Opus Machina)
            int emblemSize = _emblemBitmap.Width;
            int emblemX = (bounds.Width - emblemSize) / 2;
            g.DrawImage(_emblemBitmap, emblemX, y, emblemSize, emblemSize);
            y += emblemSize + 10;

            // Başlık şeridi
            int titleH = _theme.TitleFont.Height + 4;
            TextRenderer.DrawText(
                g,
                L.T("OMNISSIAH'IN İLAHİSİ  //  ADEPTUS MECHANICUS", "CANTICLE OF THE OMNISSIAH  //  ADEPTUS MECHANICUS"),
                _theme.TitleFont,
                new Rectangle(padX, y, bounds.Width - (padX * 2), titleH),
                _theme.BrassBright,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            y += titleH + 6;

            using (var divider = new Pen(_theme.BrassDark, 1f))
            {
                g.DrawLine(divider, padX + 28, y, bounds.Width - padX - 28, y);
            }
            y += 12;

            // Tamamı Türkçe resmi Adeptus Mechanicus yemini
            int lineH = _theme.BodyFont.Height + 5;
            var quoteFlags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;
            for (int i = 0; i < _visibleLines; i++)
            {
                bool isFinalLine = i == _oathLines.Length - 1;
                Font lineFont = isFinalLine ? _theme.TitleFont : _theme.BodyFont;
                Color lineColor = isFinalLine ? _theme.PhosphorPrimary : _theme.PhosphorSecondary;

                int textWidth = bounds.Width - (padX * 2);
                Size measured = TextRenderer.MeasureText(g, _oathLines[i], lineFont, new Size(textWidth, 0), quoteFlags);
                int actualH = Math.Max(lineH, measured.Height + 2);
                TextRenderer.DrawText(g, _oathLines[i], lineFont, new Rectangle(padX, y, textWidth, actualH), lineColor, quoteFlags);
                y += actualH + (isFinalLine ? 6 : 4);
            }

            // Alt mühür (son satırın üzerine asla binmez)
            if (_showSeal)
            {
                int sealH = _theme.SmallMonoFont.Height + 8;
                int sealY = Math.Max(y + 4, bounds.Height - sealH - 8);
                if (sealY + sealH <= bounds.Height - 2)
                {
                    TextRenderer.DrawText(
                        g,
                        L.T("++ OMNISSIAH'A ÖVGÜLER OLSUN  //  MAKİNE RUHU YATIŞTIRILDI ++", "++ PRAISE THE OMNISSIAH  //  MACHINE SPIRIT APPEASED ++"),
                        _theme.SmallMonoFont,
                        new Rectangle(padX, sealY, bounds.Width - (padX * 2), sealH),
                        _theme.IsClassicRetro ? _theme.BrassBright : _theme.BrassGlint,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                }
            }

            if (_theme.EnableCrtEffects)
            {
                if (_cachedVignette is null)
                {
                    RebuildVignetteIfNeeded();
                }
                if (_cachedVignette is not null)
                {
                    g.DrawImage(_cachedVignette, 0, 0, bounds.Width, bounds.Height);
                }
            }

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

        /// <summary>
        /// Kanonik Warhammer 40,000 Cog Mechanicum:
        /// 8 kalın yamuk dişli, ortadan karşıt renkli (sol koyu demir / sağ pirinç) dişli çark ve
        /// merkezde sol yarısı organik kurukafa, sağ yarısı biyonik lensli &amp; perçinli sibernetik zırh kurukafa.
        /// </summary>
        private static Bitmap CreateCogMechanicumEmblem(CogitatorTheme theme, int targetSize)
        {
            const int hi = 256;
            const float cx = hi / 2f;
            const float cy = hi / 2f;

            using var src = new Bitmap(hi, hi, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(src))
            {
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.Clear(Color.Transparent);

                Color darkIron = Color.FromArgb(22, 34, 22);
                Color cyberSteel = Color.FromArgb(26, 46, 26);
                Color boneLight = Color.FromArgb(196, 174, 114); // Eskimiş kemik / pirinç parlaklığı

                using var darkIronBrush = new SolidBrush(darkIron);
                using var cyberSteelBrush = new SolidBrush(cyberSteel);
                using var brassBrush = new SolidBrush(theme.BrassBright);
                using var boneBrush = new SolidBrush(boneLight);
                using var darkVoidBrush = new SolidBrush(theme.CrtScreenBack);
                using var phosphorBrush = new SolidBrush(theme.PhosphorPrimary);
                using var phosphorSecBrush = new SolidBrush(theme.PhosphorSecondary);
                using var glowBrush = new SolidBrush(Color.FromArgb(70, theme.PhosphorPrimary));

                using var brassEdgePen = new Pen(theme.BrassGlint, 3.0f) { LineJoin = LineJoin.Miter };
                using var darkLinePen = new Pen(theme.CrtScreenBack, 3.0f) { LineJoin = LineJoin.Round };
                using var phosphorPen = new Pen(theme.PhosphorPrimary, 2.4f);
                using var brassThinPen = new Pen(theme.BrassBright, 2.2f);

                // 1) 8 kalın yamuk dişli + halka tek bir bileşik Cog yolu (22.5° ofset: üst-alt tam dikey simetri)
                using var cogPath = BuildCogWheelPath(cx, cy, outerR: 118f, baseR: 92f, teeth: 8, offsetDeg: 22.5f);

                // Sol yarı: koyu kararmış demir dişli (kanonik siyah/beyaz karşıt arma)
                GraphicsState leftCogState = g.Save();
                g.SetClip(new RectangleF(0, 0, cx, hi));
                g.FillPath(darkIronBrush, cogPath);
                g.Restore(leftCogState);

                // Sağ yarı: ağır pirinç dişli
                GraphicsState rightCogState = g.Save();
                g.SetClip(new RectangleF(cx, 0, cx, hi));
                g.FillPath(brassBrush, cogPath);
                g.Restore(rightCogState);

                // Dişli dış çerçevesi ve iç dairesel boşluk
                g.DrawPath(brassEdgePen, cogPath);
                g.FillEllipse(darkVoidBrush, cx - 68f, cy - 68f, 136f, 136f);
                g.DrawEllipse(brassEdgePen, cx - 68f, cy - 68f, 136f, 136f);
                using (var innerRingPen = new Pen(theme.BrassDark, 2f))
                {
                    g.DrawEllipse(innerRingPen, cx - 76f, cy - 76f, 152f, 152f);
                }

                // Çark üzerinde dikey orta ayrım çizgisi (üst ve alt halka köprüsü)
                g.DrawLine(darkLinePen, cx, cy - 92f, cx, cy - 68f);
                g.DrawLine(darkLinePen, cx, cy + 68f, cx, cy + 92f);

                // 2) Merkez Kurukafa Silüeti (anatomik kafatası + şakak oyuğu + elmacık kemiği + üst çene)
                using var skullPath = BuildCanonicalSkullPath(cx, cy);

                // Sol yarı: parlak kemik/pirinç organik kafatası (koyu sol çarkla yüksek kontrast)
                GraphicsState leftSkullState = g.Save();
                g.SetClip(new RectangleF(0, 0, cx, hi));
                g.FillPath(boneBrush, skullPath);
                g.Restore(leftSkullState);

                // Sağ yarı: koyu sibernetik zırh plakası (pirinç sağ çarkla yüksek kontrast)
                GraphicsState rightSkullState = g.Save();
                g.SetClip(new RectangleF(cx, 0, cx, hi));
                g.FillPath(cyberSteelBrush, skullPath);
                g.Restore(rightSkullState);

                // Kurukafa dış hattı ve tam dikey bölme çizgisi
                g.DrawPath(brassEdgePen, skullPath);
                g.DrawLine(darkLinePen, cx, cy - 53f, cx, cy + 54f);

                // 3) Sol Organik Yüz Detayları (derin kaş altı göz çukuru, şakak gölgesi, elmacık çentiği, dişler)
                using (var leftEye = new GraphicsPath())
                {
                    leftEye.AddPolygon(
                    [
                        new PointF(cx - 33f, cy - 11f),
                        new PointF(cx - 10f, cy - 7f),
                        new PointF(cx - 12f, cy + 10f),
                        new PointF(cx - 29f, cy + 12f),
                        new PointF(cx - 36f, cy + 2f)
                    ]);
                    g.FillPath(darkVoidBrush, leftEye);
                }

                // Burun boşluğu (sol organik yarısı + sağ mekanik oyuk)
                PointF[] noseCavity =
                [
                    new(cx, cy + 6f),
                    new(cx - 9f, cy + 25f),
                    new(cx - 2f, cy + 27f),
                    new(cx, cy + 21f),
                    new(cx + 2f, cy + 27f),
                    new(cx + 9f, cy + 25f)
                ];
                g.FillPolygon(darkVoidBrush, noseCavity);

                // Sol üst çene organik dişleri (3 keskin kemik dişi + diş arası yarıkları)
                g.DrawLine(darkLinePen, cx - 25f, cy + 36f, cx - 2f, cy + 36f);
                g.DrawLine(darkLinePen, cx - 19f, cy + 36f, cx - 19f, cy + 53f);
                g.DrawLine(darkLinePen, cx - 10f, cy + 36f, cx - 10f, cy + 54f);

                // 4) Sağ Sibernetik / Biyonik Zırh Detayları (Adeptus Mechanicus imzası)
                // Zırh panel dikişi & perçin noktaları
                g.DrawLine(brassThinPen, cx + 2f, cy - 26f, cx + 41f, cy - 22f);
                g.DrawLine(brassThinPen, cx + 24f, cy - 50f, cx + 24f, cy - 24f);
                g.FillEllipse(brassBrush, cx + 9f, cy - 39f, 6f, 6f);
                g.FillEllipse(brassBrush, cx + 31f, cy - 34f, 6f, 6f);
                g.FillEllipse(brassBrush, cx + 32f, cy + 21f, 6f, 6f);

                // Sağ biyonik augmetik göz lensi (dış pirinç yuva + parlayan fosfor mercek + hedef nişangahı)
                g.FillEllipse(glowBrush, cx + 6f, cy - 17f, 34f, 34f);
                g.FillEllipse(darkVoidBrush, cx + 10f, cy - 13f, 26f, 26f);
                g.DrawEllipse(brassEdgePen, cx + 10f, cy - 13f, 26f, 26f);
                g.FillEllipse(phosphorSecBrush, cx + 15f, cy - 8f, 16f, 16f);
                g.FillEllipse(phosphorBrush, cx + 19f, cy - 4f, 8f, 8f);
                // Nişangah çentikleri
                g.DrawLine(phosphorPen, cx + 23f, cy - 13f, cx + 23f, cy - 8f);
                g.DrawLine(phosphorPen, cx + 23f, cy + 8f, cx + 23f, cy + 13f);
                g.DrawLine(phosphorPen, cx + 10f, cy, cx + 15f, cy);
                g.DrawLine(phosphorPen, cx + 31f, cy, cx + 36f, cy);

                // Sağ mekanik vox/çene ızgarası (parlayan fosfor yarıklar)
                g.DrawRectangle(brassThinPen, cx + 5f, cy + 33f, 21f, 17f);
                for (float gx = cx + 10f; gx <= cx + 22f; gx += 5.5f)
                {
                    g.DrawLine(phosphorPen, gx, cy + 36f, gx, cy + 47f);
                }
            }

            return CogitatorPainter.ScaleSquareIcon(src, targetSize);
        }

        private static GraphicsPath BuildCogWheelPath(float cx, float cy, float outerR, float baseR, int teeth, float offsetDeg)
        {
            var path = new GraphicsPath();
            double stepRad = (2.0 * Math.PI) / teeth;
            double offsetRad = offsetDeg * Math.PI / 180.0;
            double baseHalfAngle = stepRad * 0.255;
            double tipHalfAngle = stepRad * 0.165;

            var pts = new List<PointF>(teeth * 4);
            for (int i = 0; i < teeth; i++)
            {
                double centerAngle = offsetRad + (i * stepRad);
                double a1 = centerAngle - baseHalfAngle;
                double a2 = centerAngle - tipHalfAngle;
                double a3 = centerAngle + tipHalfAngle;
                double a4 = centerAngle + baseHalfAngle;

                pts.Add(new PointF(cx + (float)(Math.Cos(a1) * baseR), cy + (float)(Math.Sin(a1) * baseR)));
                pts.Add(new PointF(cx + (float)(Math.Cos(a2) * outerR), cy + (float)(Math.Sin(a2) * outerR)));
                pts.Add(new PointF(cx + (float)(Math.Cos(a3) * outerR), cy + (float)(Math.Sin(a3) * outerR)));
                pts.Add(new PointF(cx + (float)(Math.Cos(a4) * baseR), cy + (float)(Math.Sin(a4) * baseR)));
            }

            path.AddPolygon(pts.ToArray());
            return path;
        }

        private static GraphicsPath BuildCanonicalSkullPath(float cx, float cy)
        {
            var path = new GraphicsPath();

            // Sağ yarı profili (tepeden şakak, elmacık kemiği ve üst çene tabanına)
            path.AddBezier(
                new PointF(cx, cy - 53f),
                new PointF(cx + 34f, cy - 53f),
                new PointF(cx + 48f, cy - 30f),
                new PointF(cx + 46f, cy - 6f));

            path.AddBezier(
                new PointF(cx + 46f, cy - 6f),
                new PointF(cx + 46f, cy + 12f),
                new PointF(cx + 43f, cy + 25f),
                new PointF(cx + 31f, cy + 31f));

            path.AddLine(new PointF(cx + 31f, cy + 31f), new PointF(cx + 27f, cy + 52f));
            path.AddLine(new PointF(cx + 27f, cy + 52f), new PointF(cx - 27f, cy + 52f));
            path.AddLine(new PointF(cx - 27f, cy + 52f), new PointF(cx - 31f, cy + 31f));

            // Sol yarı profili (simetrik anatomik dönüş)
            path.AddBezier(
                new PointF(cx - 31f, cy + 31f),
                new PointF(cx - 43f, cy + 25f),
                new PointF(cx - 46f, cy + 12f),
                new PointF(cx - 46f, cy - 6f));

            path.AddBezier(
                new PointF(cx - 46f, cy - 6f),
                new PointF(cx - 48f, cy - 30f),
                new PointF(cx - 34f, cy - 53f),
                new PointF(cx, cy - 53f));

            path.CloseFigure();
            return path;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _emblemBitmap.Dispose();
                _cachedVignette?.Dispose();
                _cachedVignette = null;
            }
            base.Dispose(disposing);
        }
    }
}
