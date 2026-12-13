using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using SistemKontrolMerkezi.Services;

namespace SistemKontrolMerkezi.UI.Themes;

/// <summary>
/// Desteklenen arayüz tema profilleri.
/// </summary>
public enum ThemePreset
{
    Cogitator,
    RetroClassic,
    Yuki,
    Sade
}

/// <summary>
/// Kullanıcının tema tercihini Kayıt Defteri kullanmadan %LocalAppData%\SistemKontrolMerkezi\theme.txt içinde saklar.
/// </summary>
public static class ThemePreferenceStore
{
    private static readonly string PreferencePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SistemKontrolMerkezi",
        "theme.txt");

    public static ThemePreset Load() => Load(PreferencePath);

    internal static ThemePreset Load(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                string raw = File.ReadAllText(path).Trim();
                if (string.Equals(raw, "classic", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(raw, "retro", StringComparison.OrdinalIgnoreCase))
                {
                    return ThemePreset.RetroClassic;
                }

                if (string.Equals(raw, "yuki", StringComparison.OrdinalIgnoreCase))
                {
                    return ThemePreset.Yuki;
                }

                if (string.Equals(raw, "sade", StringComparison.OrdinalIgnoreCase))
                {
                    return ThemePreset.Sade;
                }
            }
        }
        catch
        {
            // Dosya okunamazsa varsayılan Cogitator teması açılır.
        }

        return ThemePreset.Cogitator;
    }

    public static void Save(ThemePreset preset) => Save(preset, PreferencePath);

    internal static void Save(ThemePreset preset, string path)
    {
        try
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            File.WriteAllText(path, preset switch
            {
                ThemePreset.RetroClassic => "classic",
                ThemePreset.Yuki => "yuki",
                ThemePreset.Sade => "sade",
                _ => "cogitator"
            });
        }
        catch
        {
            // Tercih yazılamasa da geçerli oturumda tema değişimi çalışmaya devam eder.
        }
    }
}

/// <summary>
/// Edict of Obliteration tema motoru:
/// 1) Cogitator 884-OMEGA (Warhammer 40K Adeptus Mechanicus koyu CRT + kararmış demir/pirinç)
/// 2) Retro Classic 98 (Klasik Windows 95/98 3D kabartmalı gri kasa + lacivert başlık + yüksek kontrast)
/// 3) Yuki (pastel lila yüzeyler, lavanta vurgular ve koyu mor metin)
/// 4) Sade (sıcak bej zemin, koyu metin ve ölçülü mavi vurgular)
/// </summary>
public sealed class CogitatorTheme : IDisposable
{
    // Yuki için erişilebilir koyu mor ve etkileşimlerde kullanılan pembe aksan.
    private static readonly Color YukiPurple = Color.FromArgb(111, 61, 125); // #6F3D7D
    private static readonly Color YukiPink = Color.FromArgb(185, 83, 145); // #B95391
    private readonly Bitmap _scanlinePatternBitmap;
    private readonly Dictionary<int, Bitmap> _vignettes = [];

    public ThemePreset Preset { get; }
    public bool IsClassicRetro => Preset == ThemePreset.RetroClassic;
    public bool IsYuki => Preset == ThemePreset.Yuki;
    public bool IsSade => Preset == ThemePreset.Sade;
    public bool EnableCrtEffects => Preset == ThemePreset.Cogitator;

    public string ThemeName => Preset switch
    {
        ThemePreset.RetroClassic => "RETRO CLASSIC 98",
        ThemePreset.Yuki => "YUKI",
        ThemePreset.Sade => L.T("SADE", "SIMPLE"),
        _ => "COGITATOR 884-OMEGA"
    };
    public string TitleBarBanner => $"EDICT OF OBLITERATION // {(IsClassicRetro ? "CLASSIC 98" : ThemeName)}";
    public string ThemeMenuButtonText => L.T($"Tema: {GetMenuLabel(Preset)} ▾", $"Theme: {GetMenuLabel(Preset)} ▾");
    public string LanguageToggleButtonText => L.IsEnglish ? "Lang: EN ⇄" : "Dil: TR ⇄";

    internal static string GetMenuLabel(ThemePreset preset) => preset switch
    {
        ThemePreset.RetroClassic => "Retro Classic",
        ThemePreset.Yuki => "Yuki",
        ThemePreset.Sade => L.T("Sade", "Simple"),
        _ => "Cogitator"
    };

    // --- Ana Ekran, Panel & Metin Renk Paleti ---
    public Color CrtScreenBack => IsSade ? Color.FromArgb(238, 229, 211) : IsYuki ? Color.FromArgb(248, 242, 250) : IsClassicRetro ? Color.FromArgb(212, 208, 200) : Color.FromArgb(6, 13, 6);
    public Color CrtPanelBack => IsSade ? Color.FromArgb(246, 237, 221) : IsYuki ? Color.FromArgb(253, 249, 254) : IsClassicRetro ? Color.FromArgb(236, 233, 226) : Color.FromArgb(10, 20, 10);
    public Color InputSurface => IsSade ? Color.FromArgb(250, 244, 232) : IsYuki ? Color.FromArgb(255, 252, 255) : IsClassicRetro ? Color.FromArgb(255, 255, 255) : Color.FromArgb(6, 13, 6);
    public Color ButtonSurface => IsSade ? Color.FromArgb(244, 236, 221) : IsYuki ? Color.FromArgb(238, 222, 244) : IsClassicRetro ? Color.FromArgb(212, 208, 200) : Color.FromArgb(6, 13, 6);
    public Color ButtonHoverFill => IsSade ? Color.FromArgb(51, 83, 105) : IsYuki ? YukiPurple : IsClassicRetro ? Color.FromArgb(0, 0, 128) : Color.FromArgb(51, 255, 51);
    public Color ButtonHoverText => IsSade ? Color.White : IsYuki ? Color.White : IsClassicRetro ? Color.White : Color.FromArgb(6, 13, 6);

    public Color PhosphorPrimary => IsSade ? Color.FromArgb(31, 41, 48) : IsYuki ? Color.FromArgb(54, 35, 62) : IsClassicRetro ? Color.FromArgb(12, 12, 12) : Color.FromArgb(51, 255, 51);
    public Color PhosphorSecondary => IsSade ? Color.FromArgb(44, 78, 100) : IsYuki ? YukiPurple : IsClassicRetro ? Color.FromArgb(0, 0, 128) : Color.FromArgb(82, 196, 26);
    public Color PhosphorReadableMuted => IsSade ? Color.FromArgb(69, 81, 88) : IsYuki ? Color.FromArgb(99, 77, 106) : IsClassicRetro ? Color.FromArgb(61, 69, 80) : Color.FromArgb(77, 168, 77);
    public Color PhosphorDim => IsSade ? Color.FromArgb(82, 96, 104) : IsYuki ? Color.FromArgb(127, 106, 135) : IsClassicRetro ? Color.FromArgb(120, 120, 120) : Color.FromArgb(30, 89, 30);
    public Color PhosphorFaint => IsSade ? Color.FromArgb(206, 213, 215) : IsYuki ? Color.FromArgb(218, 197, 224) : IsClassicRetro ? Color.FromArgb(184, 180, 172) : Color.FromArgb(18, 46, 18);

    // --- Kasa, Çerçeve & Başlık Paleti ---
    public Color IronOuter => IsSade ? Color.FromArgb(228, 216, 192) : IsYuki ? Color.FromArgb(230, 211, 237) : IsClassicRetro ? Color.FromArgb(192, 192, 192) : Color.FromArgb(28, 28, 28);
    public Color IronDeep => IsSade ? Color.FromArgb(102, 121, 133) : IsYuki ? Color.FromArgb(92, 59, 101) : IsClassicRetro ? Color.FromArgb(64, 64, 64) : Color.FromArgb(12, 12, 12);
    public Color BrassBright => IsSade ? PhosphorSecondary : IsYuki ? PhosphorSecondary : IsClassicRetro ? Color.FromArgb(30, 64, 120) : Color.FromArgb(156, 122, 54);
    public Color BrassDark => IsSade ? Color.FromArgb(157, 170, 176) : IsYuki ? YukiPink : IsClassicRetro ? Color.FromArgb(128, 128, 128) : Color.FromArgb(92, 67, 24);
    public Color BrassHeaderFill => IsSade ? Color.FromArgb(233, 221, 200) : IsYuki ? Color.FromArgb(239, 218, 245) : IsClassicRetro ? Color.FromArgb(43, 76, 126) : Color.FromArgb(24, 20, 11);
    public Color BrassGlint => IsSade ? InputSurface : IsYuki ? InputSurface : IsClassicRetro ? Color.FromArgb(255, 255, 255) : Color.FromArgb(196, 158, 80);

    // --- Başlık Çubuğu & Modül Başlık Gradyanları ---
    public Color TitleBarGradientStart => IsSade ? BrassHeaderFill : IsYuki ? Color.FromArgb(225, 195, 238) : IsClassicRetro ? Color.FromArgb(0, 0, 128) : Color.FromArgb(38, 30, 15);
    public Color TitleBarGradientEnd => IsSade ? BrassHeaderFill : IsYuki ? Color.FromArgb(246, 219, 239) : IsClassicRetro ? Color.FromArgb(16, 132, 208) : Color.FromArgb(18, 14, 8);
    public Color TitleBarFore => IsSade ? PhosphorPrimary : IsYuki ? PhosphorPrimary : IsClassicRetro ? Color.White : PhosphorPrimary;
    public Color TitleBarAdminFore => IsSade ? PhosphorSecondary : IsYuki ? PhosphorSecondary : IsClassicRetro ? Color.FromArgb(220, 238, 255) : PhosphorSecondary;
    public Color TitleBarStandardFore => IsSade ? PhosphorReadableMuted : IsYuki ? AmberAlert : IsClassicRetro ? Color.FromArgb(254, 240, 138) : AmberAlert;

    public Color BoxHeaderGradientStart => IsSade ? BrassHeaderFill : IsYuki ? BrassHeaderFill : IsClassicRetro ? Color.FromArgb(43, 76, 126) : Color.FromArgb(34, 27, 14);
    public Color BoxHeaderGradientEnd => IsSade ? BrassHeaderFill : IsYuki ? ButtonSurface : IsClassicRetro ? Color.FromArgb(74, 114, 168) : Color.FromArgb(18, 15, 9);
    public Color BoxHeaderTitleFore => IsSade ? PhosphorPrimary : IsYuki ? PhosphorPrimary : IsClassicRetro ? Color.White : PhosphorPrimary;
    public Color BoxHeaderBadgeFore => IsSade ? PhosphorReadableMuted : IsYuki ? PhosphorReadableMuted : IsClassicRetro ? Color.FromArgb(220, 232, 248) : BrassBright;

    // --- Seçili Satır, Kart, Kaydırma Çubuğu & İkon Zeminleri ---
    public Color ActiveButtonFill => IsSade ? Color.FromArgb(214, 230, 239) : IsYuki ? Color.FromArgb(225, 194, 237) : IsClassicRetro ? Color.FromArgb(214, 228, 247) : Color.FromArgb(14, 38, 14);
    public Color ActiveRowFill => IsSade ? Color.FromArgb(221, 234, 241) : IsYuki ? Color.FromArgb(246, 211, 235) : IsClassicRetro ? Color.FromArgb(214, 228, 247) : Color.FromArgb(16, 44, 16);
    public Color HoverRowFill => IsSade ? Color.FromArgb(232, 239, 241) : IsYuki ? Color.FromArgb(237, 218, 246) : IsClassicRetro ? Color.FromArgb(234, 239, 247) : Color.FromArgb(13, 30, 13);
    public Color DisabledCardFill => IsSade ? Color.FromArgb(231, 232, 228) : IsYuki ? Color.FromArgb(235, 226, 238) : IsClassicRetro ? Color.FromArgb(220, 218, 211) : Color.FromArgb(14, 10, 10);
    public Color AmberBannerBack => IsSade ? Color.FromArgb(250, 236, 211) : IsYuki ? Color.FromArgb(255, 239, 213) : IsClassicRetro ? Color.FromArgb(254, 243, 199) : Color.FromArgb(38, 22, 4);
    public Color ScrollbarTrack => IsSade ? Color.FromArgb(231, 219, 197) : IsYuki ? Color.FromArgb(239, 225, 244) : IsClassicRetro ? Color.FromArgb(228, 226, 220) : CrtScreenBack;
    public Color ScrollbarThumb => IsSade ? Color.FromArgb(104, 126, 141) : IsYuki ? YukiPink : IsClassicRetro ? Color.FromArgb(166, 162, 154) : BrassDark;
    public Color ScrollbarThumbActive => IsSade ? PhosphorSecondary : IsYuki ? YukiPurple : IsClassicRetro ? Color.FromArgb(110, 107, 100) : BrassBright;

    public Color IconTileTop => IsSade ? InputSurface : IsYuki ? InputSurface : IsClassicRetro ? Color.FromArgb(255, 255, 255) : Color.FromArgb(20, 38, 20);
    public Color GetIconTileBottom(bool highlighted) => IsYuki || IsSade
        ? (highlighted ? ActiveButtonFill : ButtonSurface)
        : IsClassicRetro
        ? (highlighted ? Color.FromArgb(220, 232, 250) : Color.FromArgb(232, 230, 223))
        : (highlighted ? Color.FromArgb(14, 34, 14) : Color.FromArgb(10, 22, 10));
    public Color IconDeepHole => IsSade ? ButtonSurface : IsYuki ? ButtonSurface : IsClassicRetro ? Color.FromArgb(244, 243, 238) : Color.FromArgb(7, 15, 7);
    public Color GetIconMidFill(bool highlighted) => IsYuki || IsSade
        ? Color.FromArgb(highlighted ? 84 : 46, PhosphorSecondary)
        : IsClassicRetro
        ? (highlighted ? Color.FromArgb(55, 0, 0, 128) : Color.FromArgb(35, 30, 64, 120))
        : (highlighted ? Color.FromArgb(90, 51, 255, 51) : Color.FromArgb(62, 82, 196, 26));
    public Color GetIconPrimary(bool highlighted) => IsYuki || IsSade
        ? PhosphorSecondary
        : IsClassicRetro
        ? (highlighted ? Color.FromArgb(0, 0, 128) : Color.FromArgb(30, 64, 120))
        : (highlighted ? PhosphorPrimary : PhosphorSecondary);
    public Color GetIconAccent(bool highlighted) => IsYuki || IsSade
        ? (highlighted ? PhosphorSecondary : IronDeep)
        : IsClassicRetro
        ? (highlighted ? Color.FromArgb(180, 83, 9) : Color.FromArgb(74, 106, 154))
        : (highlighted ? BrassGlint : BrassBright);

    // --- Uyarı & Kritik Durumlar ---
    public Color AmberAlert => IsSade ? Color.FromArgb(119, 69, 18) : IsYuki ? Color.FromArgb(116, 53, 10) : IsClassicRetro ? Color.FromArgb(180, 83, 9) : Color.FromArgb(217, 119, 6);
    public Color CrimsonAlert => IsSade ? Color.FromArgb(131, 39, 48) : IsYuki ? Color.FromArgb(133, 31, 63) : IsClassicRetro ? Color.FromArgb(185, 28, 28) : Color.FromArgb(153, 27, 27);
    public Color CrimsonBright => IsSade ? CrimsonAlert : IsYuki ? CrimsonAlert : IsClassicRetro ? Color.FromArgb(185, 28, 28) : Color.FromArgb(248, 113, 113);

    // --- Yazı Tipleri ---
    public Font TitleFont { get; }
    public Font BodyFont { get; }
    public Font BodyBoldFont { get; }
    public Font SmallMonoFont { get; }

    /// <summary>
    /// Her 3 pikselde bir çok düşük opaklıklı (Alpha: 20) yatay siyah tarama çizgisi çizen önbellekli fırça.
    /// </summary>
    public TextureBrush ScanlineBrush { get; }

    /// <summary>
    /// Gömülü çok boyutlu (16–256px) uygulama görev çubuğu ve pencere simgesi.
    /// </summary>
    public Icon? AppIcon { get; }

    public CogitatorTheme(ThemePreset preset = ThemePreset.Cogitator)
    {
        Preset = preset;

        string monoFamily = ResolveMonospaceFamily();
        string uiFamily = IsYuki || IsSade ? "Segoe UI" : IsClassicRetro ? ResolveClassicUiFamily() : monoFamily;

        TitleFont = new Font(uiFamily, IsSade ? 10f : 9.5f, FontStyle.Bold);
        BodyFont = new Font(uiFamily, 9.0f, FontStyle.Regular);
        BodyBoldFont = new Font(uiFamily, 9.0f, FontStyle.Bold);
        SmallMonoFont = new Font(monoFamily, IsSade ? 8.5f : 8.25f, FontStyle.Regular);

        _scanlinePatternBitmap = CreateScanlinePatternBitmap();
        ScanlineBrush = new TextureBrush(_scanlinePatternBitmap, WrapMode.Tile);
        AppIcon = ThemeTaskbarIcon.Create(Preset);
    }

    private static string ResolveClassicUiFamily()
    {
        try
        {
            using var probe = new FontFamily("Tahoma");
            if (string.Equals(probe.Name, "Tahoma", StringComparison.OrdinalIgnoreCase))
            {
                return "Tahoma";
            }
        }
        catch
        {
            // Güvenli geri dönüş: Segoe UI
        }

        return "Segoe UI";
    }

    private static string ResolveMonospaceFamily()
    {
        // InstalledFontCollection tüm sistem fontlarını tarayıp soğuk açılışı 200-400ms geciktirir;
        // doğrudan FontFamily yoklaması <1ms sürer.
        try
        {
            using var probe = new FontFamily("Cascadia Mono");
            if (string.Equals(probe.Name, "Cascadia Mono", StringComparison.OrdinalIgnoreCase))
            {
                return "Cascadia Mono";
            }
        }
        catch
        {
            // Güvenli geri dönüş: Consolas her modern Windows sürümünde yerleşiktir.
        }

        return "Consolas";
    }

    private static Bitmap CreateScanlinePatternBitmap()
    {
        return CogitatorPainter.RenderBitmap(64, 3, static g =>
        {
            g.Clear(Color.Transparent);
            using var scanBrush = new SolidBrush(Color.FromArgb(20, 0, 0, 0));
            g.FillRectangle(scanBrush, 0, 2, 64, 1);
        });
    }

    public void Dispose()
    {
        foreach (var texture in _vignettes.Values)
        {
            texture.Dispose();
        }
        _vignettes.Clear();
        AppIcon?.Dispose();
        ScanlineBrush.Dispose();
        _scanlinePatternBitmap.Dispose();
        TitleFont.Dispose();
        BodyFont.Dispose();
        BodyBoldFont.Dispose();
        SmallMonoFont.Dispose();
    }

    internal void DrawVignette(Graphics graphics, Rectangle bounds, int edgeAlpha = 115)
    {
        if (!EnableCrtEffects || bounds.Width < 24 || bounds.Height < 24)
        {
            return;
        }

        if (!_vignettes.TryGetValue(edgeAlpha, out var texture))
        {
            texture = CogitatorPainter.CreateVignetteOverlay(192, 192, edgeAlpha, drawEdge: false)!;
            _vignettes.Add(edgeAlpha, texture);
        }

        graphics.DrawImage(texture, bounds);
        CogitatorPainter.DrawVignetteEdge(graphics, bounds);
    }
}

/// <summary>
/// Cogitator kasa çerçeveleri, perçinler (rivets), statik CRT tarama çizgileri,
/// bombeli cam gölgelendirmesi ve Klasik Windows 95/98 3D kabartma çizim yardımcıları.
/// </summary>
public static class CogitatorPainter
{
    // Yalnızca çizim tamamlanırsa bitmap'in sahipliği çağırana geçer.
    internal static Bitmap RenderBitmap(int width, int height, Action<Graphics> draw)
    {
        var bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        try
        {
            using var graphics = Graphics.FromImage(bitmap);
            draw(graphics);
            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    internal static Bitmap ScaleSquareIcon(Bitmap source, int size) =>
        RenderBitmap(size, size, g =>
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(source, 0, 0, size, size);
        });

    public static void DrawScanlines(Graphics g, Rectangle bounds, CogitatorTheme theme)
    {
        if (!theme.EnableCrtEffects || bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        g.FillRectangle(theme.ScanlineBrush, bounds);
    }

    /// <summary>
    /// Yalnızca kontrol boyutu değiştiğinde çağrılır; PathGradientBrush ile köşeleri kurum/yağ lekeli
    /// bombeli CRT cam gölgelendirme (vignette) katmanı üretir.
    /// </summary>
    public static Bitmap? CreateVignetteOverlay(int width, int height, int edgeAlpha = 115, bool drawEdge = true)
    {
        if (width < 24 || height < 24)
        {
            return null;
        }

        return RenderBitmap(width, height, g =>
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            using var path = new GraphicsPath();
            path.AddRectangle(new Rectangle(0, 0, width, height));

            using var pgb = new PathGradientBrush(path)
            {
                CenterPoint = new PointF(width * 0.5f, height * 0.5f),
                CenterColor = Color.FromArgb(0, 0, 0, 0),
                SurroundColors = [Color.FromArgb(Math.Clamp(edgeAlpha, 0, 200), 8, 6, 2)],
                FocusScales = new PointF(0.72f, 0.68f)
            };

            g.FillRectangle(pgb, 0, 0, width, height);

            if (drawEdge)
            {
                DrawVignetteEdge(g, new Rectangle(0, 0, width, height));
            }
        });
    }

    internal static void DrawVignetteEdge(Graphics graphics, Rectangle bounds)
    {
        using var pen = new Pen(Color.FromArgb(65, 18, 12, 4), 2f);
        graphics.DrawRectangle(pen, bounds.Left + 1, bounds.Top + 1, bounds.Width - 3, bounds.Height - 3);
    }

    /// <summary>
    /// Klasik Windows 95/98 3D kabartmalı (raised) veya gömülü (sunken) kenarlık çizer.
    /// </summary>
    public static void DrawClassic3DBevel(Graphics g, Rectangle bounds, bool sunken)
    {
        if (bounds.Width < 4 || bounds.Height < 4)
        {
            return;
        }

        int l = bounds.Left;
        int t = bounds.Top;
        int r = bounds.Right - 1;
        int b = bounds.Bottom - 1;

        Color outerTL = sunken ? Color.FromArgb(128, 128, 128) : Color.White;
        Color outerBR = sunken ? Color.White : Color.FromArgb(64, 64, 64);
        Color innerTL = sunken ? Color.FromArgb(64, 64, 64) : Color.FromArgb(236, 233, 226);
        Color innerBR = sunken ? Color.FromArgb(224, 220, 212) : Color.FromArgb(128, 128, 128);

        using var pOuterTL = new Pen(outerTL, 1f);
        using var pOuterBR = new Pen(outerBR, 1f);
        g.DrawLine(pOuterTL, l, t, r - 1, t);
        g.DrawLine(pOuterTL, l, t, l, b - 1);
        g.DrawLine(pOuterBR, l, b, r, b);
        g.DrawLine(pOuterBR, r, t, r, b);

        if (bounds.Width >= 8 && bounds.Height >= 8)
        {
            using var pInnerTL = new Pen(innerTL, 1f);
            using var pInnerBR = new Pen(innerBR, 1f);
            g.DrawLine(pInnerTL, l + 1, t + 1, r - 2, t + 1);
            g.DrawLine(pInnerTL, l + 1, t + 1, l + 1, b - 2);
            g.DrawLine(pInnerBR, l + 1, b - 1, r - 1, b - 1);
            g.DrawLine(pInnerBR, r - 1, t + 1, r - 1, b - 1);
        }
    }

    /// <summary>
    /// Etkin temanın pencere ve panel çerçevesini çizer.
    /// </summary>
    public static void DrawHeavyChassisFrame(
        Graphics g,
        Rectangle bounds,
        CogitatorTheme theme,
        bool drawCornerRivets = true,
        int rivetInset = 5)
    {
        if (bounds.Width < 12 || bounds.Height < 12)
        {
            return;
        }

        if (theme.IsClassicRetro)
        {
            DrawClassic3DBevel(g, bounds, sunken: false);
            return;
        }

        if (theme.IsYuki || theme.IsSade)
        {
            DrawPhosphorFrame(g, bounds, theme.BrassDark);
            return;
        }

        using var ironOuterPen = new Pen(theme.IronOuter, 2f);
        using var ironDeepPen = new Pen(theme.IronDeep, 1f);
        using var brassBrightPen = new Pen(theme.BrassBright, 1f);
        using var brassDarkPen = new Pen(theme.BrassDark, 1f);

        g.DrawRectangle(ironDeepPen, bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1);
        g.DrawRectangle(ironOuterPen, bounds.X + 1, bounds.Y + 1, bounds.Width - 3, bounds.Height - 3);

        int bx = bounds.X + 2;
        int by = bounds.Y + 2;
        int br = bounds.Right - 3;
        int bb = bounds.Bottom - 3;

        g.DrawLine(brassBrightPen, bx, by, br, by);
        g.DrawLine(brassBrightPen, bx, by, bx, bb);
        g.DrawLine(brassDarkPen, bx, bb, br, bb);
        g.DrawLine(brassDarkPen, br, by, br, bb);

        if (drawCornerRivets && bounds.Width > (rivetInset * 3) && bounds.Height > (rivetInset * 3))
        {
            DrawRivet(g, bounds.Left + rivetInset, bounds.Top + rivetInset, theme);
            DrawRivet(g, bounds.Right - rivetInset - 1, bounds.Top + rivetInset, theme);
            DrawRivet(g, bounds.Left + rivetInset, bounds.Bottom - rivetInset - 1, theme);
            DrawRivet(g, bounds.Right - rivetInset - 1, bounds.Bottom - rivetInset - 1, theme);
        }
    }

    /// <summary>
    /// Cogitator temasında GDI+ ile tek bir 5x5 metalik pirinç/demir perçin çizer.
    /// </summary>
    public static void DrawRivet(Graphics g, int centerX, int centerY, CogitatorTheme theme)
    {
        if (!theme.EnableCrtEffects)
        {
            return;
        }

        var oldMode = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var socketRect = new Rectangle(centerX - 2, centerY - 2, 5, 5);
        var capRect = new Rectangle(centerX - 2, centerY - 2, 4, 4);

        using (var socketBrush = new SolidBrush(theme.IronDeep))
        {
            g.FillEllipse(socketBrush, socketRect);
        }

        using (var brassBrush = new SolidBrush(theme.BrassDark))
        {
            g.FillEllipse(brassBrush, capRect);
        }

        using (var rimPen = new Pen(theme.BrassBright, 1f))
        {
            g.DrawEllipse(rimPen, capRect);
        }

        using (var glintBrush = new SolidBrush(theme.BrassGlint))
        {
            g.FillRectangle(glintBrush, centerX - 1, centerY - 1, 1, 1);
        }

        g.SmoothingMode = oldMode;
    }

    /// <summary>
    /// İnce keskin fosfor çerçevesi ve isteğe bağlı köşe çentikleri çizer.
    /// </summary>
    public static void DrawPhosphorFrame(Graphics g, Rectangle bounds, Color borderColor, Color? tickColor = null)
    {
        if (bounds.Width < 4 || bounds.Height < 4)
        {
            return;
        }

        using var borderPen = new Pen(borderColor, 1f);
        g.DrawRectangle(borderPen, bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1);

        if (tickColor is { } tc && bounds.Width >= 16 && bounds.Height >= 14)
        {
            using var tickPen = new Pen(tc, 1f);
            const int len = 4;
            int l = bounds.Left;
            int t = bounds.Top;
            int r = bounds.Right - 1;
            int b = bounds.Bottom - 1;

            g.DrawLine(tickPen, l, t, l + len, t);
            g.DrawLine(tickPen, l, t, l, t + len);
            g.DrawLine(tickPen, r - len, t, r, t);
            g.DrawLine(tickPen, r, t, r, t + len);
            g.DrawLine(tickPen, l, b - len, l, b);
            g.DrawLine(tickPen, l, b, l + len, b);
            g.DrawLine(tickPen, r - len, b, r, b);
            g.DrawLine(tickPen, r, b - len, r, b);
        }
    }
}
