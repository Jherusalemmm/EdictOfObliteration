using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.UI.Themes;

/// <summary>
/// Her uygulama için 2× süper-örneklemeli (64×64 -> hedef boyut HighQualityBicubic)
/// dolgun silüetli, yüksek kontrastlı Cogitator fosfor/pirinç vektör logosu üretir ve önbelleğe alır.
/// Kullanıcı Data/icons/&lt;PaketID&gt;.png eklerse otomatik olarak CRT fosfor tonuna boyayarak kullanır.
/// </summary>
public sealed partial class CogitatorAppIconRenderer : IDisposable
{
    private readonly CogitatorTheme _theme;
    private readonly string _iconsDirectory;
    private readonly Dictionary<(string Key, int Size, bool Active), Bitmap> _cache = [];
    private bool _disposed;

    public CogitatorAppIconRenderer(CogitatorTheme theme, string? iconsDirectory = null)
    {
        _theme = theme;
        _iconsDirectory = string.IsNullOrWhiteSpace(iconsDirectory)
            ? Path.Combine(AppContext.BaseDirectory, "Data", "icons")
            : iconsDirectory;
    }

    public Bitmap GetIcon(WingetAppItem app, int size, bool isHighlighted)
    {
        return GetIcon(app.Id, app.Name, size, isHighlighted);
    }

    public Bitmap GetIcon(string id, string name, int size, bool isHighlighted)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        int clampedSize = Math.Clamp(size, 24, 64);
        string key = string.IsNullOrWhiteSpace(id) ? name : id;
        var cacheKey = (key.ToLowerInvariant(), clampedSize, isHighlighted);

        if (_cache.TryGetValue(cacheKey, out var cached))
        {
            return cached;
        }

        Bitmap bmp = TryLoadTintedPngIcon(id, clampedSize, isHighlighted)
            ?? RenderSupersampledVectorIcon(id, name, clampedSize, isHighlighted);

        _cache[cacheKey] = bmp;
        return bmp;
    }

    public void ClearCache()
    {
        foreach (var bmp in _cache.Values)
        {
            bmp.Dispose();
        }
        _cache.Clear();
    }

    private Bitmap? TryLoadTintedPngIcon(string appId, int size, bool isHighlighted)
    {
        if (string.IsNullOrWhiteSpace(appId)
            || appId.Contains("..", StringComparison.Ordinal)
            || appId.IndexOfAny(['\\', '/', ':']) >= 0
            || !Directory.Exists(_iconsDirectory))
        {
            return null;
        }

        string safeFile = Path.Combine(_iconsDirectory, $"{appId}.png");
        if (!File.Exists(safeFile))
        {
            return null;
        }

        try
        {
            byte[] rawBytes = File.ReadAllBytes(safeFile);
            using var ms = new MemoryStream(rawBytes);
            using var source = Image.FromStream(ms);

            Color tint = isHighlighted ? _theme.PhosphorPrimary : _theme.PhosphorSecondary;
            float r = tint.R / 255f;
            float gr = tint.G / 255f;
            float b = tint.B / 255f;

            var matrix = new ColorMatrix(
            [
                [0.299f * r, 0.299f * gr, 0.299f * b, 0f, 0f],
                [0.587f * r, 0.587f * gr, 0.587f * b, 0f, 0f],
                [0.114f * r, 0.114f * gr, 0.114f * b, 0f, 0f],
                [0f,         0f,          0f,         1f, 0f],
                [0.02f,      0.06f,       0.02f,      0f, 1f]
            ]);

            using var attrs = new ImageAttributes();
            attrs.SetColorMatrix(matrix, ColorMatrixFlag.Default, ColorAdjustType.Bitmap);

            int pad = 2;
            var destRect = new Rectangle(pad, pad, size - (pad * 2), size - (pad * 2));

            return CogitatorPainter.RenderBitmap(size, size, g =>
            {
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.Clear(Color.Transparent);
                g.DrawImage(source, destRect, 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attrs);
            });
        }
        catch
        {
            return null;
        }
    }

    private Bitmap RenderSupersampledVectorIcon(string appId, string appName, int targetSize, bool isHighlighted)
    {
        // 2× süper-örnekleme (64×64 kanvas üzerinde yüksek hassasiyetli çizim -> keskin ölçekleme)
        const int canvas = 64;
        using var hiRes = new Bitmap(canvas, canvas, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(hiRes))
        {
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.Clear(Color.Transparent);

            Color primary = _theme.GetIconPrimary(isHighlighted);
            Color bright = _theme.GetIconPrimary(highlighted: true);
            Color brass = _theme.GetIconAccent(isHighlighted);
            Color darkBg = _theme.GetIconTileBottom(isHighlighted);
            Color deepHole = _theme.IconDeepHole;
            Color midFill = _theme.GetIconMidFill(isHighlighted);
            Color frameCol = isHighlighted ? primary : _theme.BrassDark;

            // Rozet zemini + keskin çerçeve (Cogitator koyu metalik / Retro Classic açık seramik karo)
            var boxRect = new Rectangle(2, 2, canvas - 4, canvas - 4);
            using (var bgGrad = new LinearGradientBrush(boxRect, _theme.IconTileTop, darkBg, LinearGradientMode.Vertical))
            {
                g.FillRectangle(bgGrad, boxRect);
            }
            using (var borderPen = new Pen(frameCol, 2f))
            {
                g.DrawRectangle(borderPen, 2, 2, canvas - 5, canvas - 5);
            }
            using (var innerPen = new Pen(Color.FromArgb(45, primary), 1.5f))
            {
                g.DrawRectangle(innerPen, 4.5f, 4.5f, canvas - 10, canvas - 10);
            }

            using var p = new IconPalette(primary, bright, brass, deepHole, midFill);
            string normalizedId = appId.ToLowerInvariant();
            if (!TryDrawBuiltInIcon(normalizedId, g, p)
                && !TryDrawToolOrBrowserIcon(normalizedId, g, p)
                && !TryDrawAppOrStoreIcon(normalizedId, g, p)
                && !TryDrawStoreCatalogIcon(normalizedId, g, p))
            {
                DrawMonogramFallback(g, appName, p);
            }
        }

        return CogitatorPainter.ScaleSquareIcon(hiRes, targetSize);
    }

    internal static bool HasCustomVectorIcon(string appId)
    {
        if (string.IsNullOrWhiteSpace(appId))
        {
            return false;
        }

        using var dummyBmp = new Bitmap(4, 4, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(dummyBmp);
        using var p = new IconPalette(Color.White, Color.White, Color.White, Color.Black, Color.Gray);
        string normalizedId = appId.ToLowerInvariant();
        return TryDrawBuiltInIcon(normalizedId, g, p)
            || TryDrawToolOrBrowserIcon(normalizedId, g, p)
            || TryDrawAppOrStoreIcon(normalizedId, g, p)
            || TryDrawStoreCatalogIcon(normalizedId, g, p);
    }

    private static bool TryDrawBuiltInIcon(string normalizedId, Graphics g, IconPalette p)
    {
        switch (normalizedId)
        {
            case "google.chrome": DrawChrome(g, p); return true;
            case "brave.brave": DrawBrave(g, p); return true;
            case "opera.operagx": DrawOperaGx(g, p); return true;
            case "zen-team.zen-browser": DrawZenBrowser(g, p); return true;
            case "mozilla.firefox": DrawFirefox(g, p); return true;
            case "7zip.7zip": Draw7Zip(g, p); return true;
            case "rarlab.winrar": DrawWinRar(g, p); return true;
            case "notepad++.notepad++": DrawNotepadPlusPlus(g, p); return true;
            case "voidtools.everything": DrawEverything(g, p); return true;
            case "videolan.vlc": DrawVlc(g, p); return true;
            case "valve.steam": DrawSteam(g, p); return true;
            case "epicgames.epicgameslauncher": DrawEpicGames(g, p); return true;
            case "electronicarts.eadesktop": DrawEaApp(g, p); return true;
            case "ubisoft.connect": DrawUbisoft(g, p); return true;
            case "blizzard.battlenet": DrawBattleNet(g, p); return true;
            case "gog.galaxy": DrawGogGalaxy(g, p); return true;
            case "playnite.playnite": DrawPlaynite(g, p); return true;
            case "thedocumentfoundation.libreoffice": DrawLibreOffice(g, p); return true;
            case "obsproject.obsstudio": DrawObs(g, p); return true;
            case "discord.discord": DrawDiscord(g, p); return true;
            case "revouninstaller.revouninstaller": DrawRevoUninstaller(g, p); return true;
            case "subhra74.xtremedownloadmanager": DrawXdm(g, p); return true;
            case "jamsoftware.treesize.free": DrawTreeSize(g, p); return true;
            case "klocman.bulkcrapuninstaller": DrawBulkCrapUninstaller(g, p); return true;
            case "cagritaskn.splitwire-turkey": DrawSplitWire(g, p); return true;
            case "9ncbcszsjrsb": DrawSpotify(g, p); return true;
            case "9nksqgp7f2nh": DrawWhatsApp(g, p); return true;
            case "9pm860492szd": DrawPcManager(g, p); return true;
            case "9np83lwlpz9k": DrawAppleDevices(g, p); return true;
            case "9pfhdd62mxs1": DrawAppleMusic(g, p); return true;
            default: return false;
        }
    }

    private sealed class IconPalette : IDisposable
    {
        public Color Primary { get; }
        public Color Bright { get; }
        public Color Brass { get; }
        public Color Dark { get; }

        public SolidBrush PrimaryBrush { get; }
        public SolidBrush BrightBrush { get; }
        public SolidBrush BrassBrush { get; }
        public SolidBrush DarkBrush { get; }
        public SolidBrush SoftBrush { get; }

        public Pen PrimaryPen { get; }
        public Pen BrightPen { get; }
        public Pen BrassPen { get; }
        public Pen DarkPen { get; }

        public IconPalette(Color primary, Color bright, Color brass, Color dark, Color soft)
        {
            Primary = primary;
            Bright = bright;
            Brass = brass;
            Dark = dark;

            PrimaryBrush = new SolidBrush(primary);
            BrightBrush = new SolidBrush(bright);
            BrassBrush = new SolidBrush(brass);
            DarkBrush = new SolidBrush(dark);
            SoftBrush = new SolidBrush(soft);

            PrimaryPen = new Pen(primary, 3.2f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
            BrightPen = new Pen(bright, 3.2f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
            BrassPen = new Pen(brass, 2.8f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
            DarkPen = new Pen(dark, 3.2f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        }

        public void Dispose()
        {
            PrimaryBrush.Dispose();
            BrightBrush.Dispose();
            BrassBrush.Dispose();
            DarkBrush.Dispose();
            SoftBrush.Dispose();
            PrimaryPen.Dispose();
            BrightPen.Dispose();
            BrassPen.Dispose();
            DarkPen.Dispose();
        }
    }

    // 1. Google Chrome: 3 tonlu sektör halkası + teğet ayraçlar + parlak merkez çekirdek
    private static void DrawChrome(Graphics g, IconPalette p)
    {
        var outer = new RectangleF(10, 10, 44, 44);
        g.FillPie(p.BrightBrush, outer.X, outer.Y, outer.Width, outer.Height, -150, 120);
        g.FillPie(p.BrassBrush, outer.X, outer.Y, outer.Width, outer.Height, -30, 120);
        g.FillPie(p.PrimaryBrush, outer.X, outer.Y, outer.Width, outer.Height, 90, 120);

        // 3 teğet ayırıcı kesik
        g.DrawLine(p.DarkPen, 32, 22, 53, 22);
        g.DrawLine(p.DarkPen, 23, 37, 13, 19);
        g.DrawLine(p.DarkPen, 41, 37, 30, 54);

        g.FillEllipse(p.DarkBrush, 20.5f, 20.5f, 23, 23);
        g.FillEllipse(p.BrightBrush, 24, 24, 16, 16);
    }

    // 2. Brave: Keskin fasetli aslan kalkanı
    private static void DrawBrave(Graphics g, IconPalette p)
    {
        PointF[] mane = [new(18, 10), new(24, 14), new(40, 14), new(46, 10), new(52, 22), new(47, 42), new(32, 54), new(17, 42), new(12, 22)];
        g.FillPolygon(p.BrassBrush, mane);
        g.DrawPolygon(p.BrightPen, mane);

        PointF[] face = [new(21, 20), new(32, 17), new(43, 20), new(44, 34), new(32, 47), new(20, 34)];
        g.FillPolygon(p.DarkBrush, face);

        // Kaş, burun ve çene fasetleri
        g.DrawLines(p.BrightPen, [new PointF(21, 25), new PointF(28, 28), new PointF(32, 25), new PointF(36, 28), new PointF(43, 25)]);
        PointF[] nose = [new(28, 34), new(36, 34), new(32, 41)];
        g.FillPolygon(p.BrightBrush, nose);
    }

    // 3. Opera GX: Kalın eğimli "O" halkası + keskin oyuncu çentiği
    private static void DrawOperaGx(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.PrimaryBrush, 12, 9, 40, 46);
        g.FillEllipse(p.DarkBrush, 22, 16, 20, 32);
        using var innerRim = new Pen(p.Brass, 2.4f);
        g.DrawEllipse(innerRim, 22, 16, 20, 32);
        // Sağdaki keskin GX kanat çentiği
        g.DrawLine(p.DarkPen, 41, 32, 54, 32);
        g.DrawLines(p.BrightPen, [new PointF(44, 25), new PointF(53, 32), new PointF(44, 39)]);
    }

    // 4. Zen Browser: İkonik 3 iç içe kademeli halka
    private static void DrawZenBrowser(Graphics g, IconPalette p)
    {
        using var outerPen = new Pen(p.Bright, 4.2f);
        using var midPen = new Pen(p.Brass, 3.0f);
        g.DrawEllipse(outerPen, 11, 11, 42, 42);
        g.DrawEllipse(midPen, 19.5f, 19.5f, 25, 25);
        g.FillEllipse(p.BrightBrush, 27, 27, 10, 10);
    }

    // 5. Mozilla Firefox: Küre + sarılan keskin alevli tilki hilali
    private static void DrawFirefox(Graphics g, IconPalette p)
    {
        // İç küre
        g.FillEllipse(p.SoftBrush, 17, 17, 30, 30);
        g.DrawEllipse(p.BrassPen, 18, 18, 28, 28);

        // Kalın sarılan kuyruk yayı
        using var tailPen = new Pen(p.Bright, 6.2f) { StartCap = LineCap.Round, EndCap = LineCap.Triangle };
        g.DrawArc(tailPen, 12, 12, 40, 40, 20, 260);

        // Tilki başı / kulak silüeti
        PointF[] head = [new(24, 15), new(33, 10), new(36, 19), new(46, 21), new(34, 29), new(24, 24)];
        g.FillPolygon(p.BrassBrush, head);
        g.DrawPolygon(p.BrightPen, head);
    }

    // 6. 7-Zip: Gerçek logosundaki ikonik çift bölmeli "7 | Z" blok amblemi
    private static void Draw7Zip(Graphics g, IconPalette p)
    {
        // Sol parlak dolu kutu + koyu "7"
        g.FillRectangle(p.BrightBrush, 8, 14, 24, 36);
        using var cutPen = new Pen(p.Dark, 5.2f) { LineJoin = LineJoin.Miter, StartCap = LineCap.Square, EndCap = LineCap.Square };
        g.DrawLines(cutPen, [new PointF(13, 22), new PointF(26.5f, 22), new PointF(17.5f, 43)]);

        // Sağ koyu kutu + parlak "Z"
        g.FillRectangle(p.DarkBrush, 32, 14, 24, 36);
        g.DrawRectangle(p.BrightPen, 32, 14, 24, 36);
        using var zPen = new Pen(p.Brass, 4.4f) { LineJoin = LineJoin.Miter, StartCap = LineCap.Square, EndCap = LineCap.Square };
        g.DrawLines(zPen, [new PointF(37.5f, 23), new PointF(50.5f, 23), new PointF(37.5f, 41), new PointF(50.5f, 41)]);
    }

    // 7. WinRAR: Kemerle bağlanmış 3 katlı klasik kitap yığını
    private static void DrawWinRar(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.BrightBrush, 12, 12, 40, 11);
        g.FillRectangle(p.BrassBrush, 12, 26.5f, 40, 11);
        g.FillRectangle(p.PrimaryBrush, 12, 41, 40, 11);

        // Sol cilt omurgası çizgileri
        g.DrawLine(p.DarkPen, 18, 12, 18, 52);
        // Orta kemer kayışı + toka
        g.FillRectangle(p.DarkBrush, 27, 10, 10, 44);
        g.DrawRectangle(p.BrightPen, 27, 10, 10, 44);
        g.FillRectangle(p.BrassBrush, 28.5f, 28, 7, 8);
    }

    // 8. Notepad++: Katlı sayfa + büyük "++" rozeti
    private static void DrawNotepadPlusPlus(Graphics g, IconPalette p)
    {
        PointF[] doc = [new(12, 10), new(36, 10), new(46, 20), new(46, 52), new(12, 52)];
        g.FillPolygon(p.SoftBrush, doc);
        g.DrawPolygon(p.PrimaryPen, doc);
        g.DrawLines(p.BrassPen, [new PointF(36, 10), new PointF(36, 20), new PointF(46, 20)]);

        // Büyük belirgin "++"
        using var plusPen = new Pen(p.Bright, 4.2f) { StartCap = LineCap.Square, EndCap = LineCap.Square };
        g.DrawLine(plusPen, 18, 32, 32, 32);
        g.DrawLine(plusPen, 25, 25, 25, 39);
        g.DrawLine(plusPen, 35, 41, 49, 41);
        g.DrawLine(plusPen, 42, 34, 42, 48);
    }

    // 9. Everything: İkonik kalın büyüteç + parlama çizgisi
    private static void DrawEverything(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.SoftBrush, 12, 11, 30, 30);
        using var rimPen = new Pen(p.Bright, 4.5f);
        g.DrawEllipse(rimPen, 12, 11, 30, 30);

        // Kalın çapraz sap
        using var handlePen = new Pen(p.Brass, 6.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(handlePen, 37.5f, 36.5f, 52, 51);

        // Mercek içi parlama yayı
        g.DrawArc(p.BrassPen, 17, 16, 20, 20, 195, 75);
    }

    // 10. VLC: Dolgun trafik konisi + 2 parlak şerit + geniş taban
    private static void DrawVlc(Graphics g, IconPalette p)
    {
        PointF[] basePlate = [new(10, 49), new(54, 49), new(51, 55), new(13, 55)];
        g.FillPolygon(p.BrassBrush, basePlate);

        PointF[] cone = [new(27, 10), new(37, 10), new(48, 49), new(16, 49)];
        g.FillPolygon(p.BrassBrush, cone);

        // 2 parlak reflektör şeridi
        PointF[] stripe1 = [new(24.5f, 20), new(39.5f, 20), new(42, 28), new(22, 28)];
        PointF[] stripe2 = [new(20.5f, 35), new(43.5f, 35), new(46, 43), new(18, 43)];
        g.FillPolygon(p.BrightBrush, stripe1);
        g.FillPolygon(p.BrightBrush, stripe2);
        g.DrawPolygon(p.BrightPen, cone);
    }

    // 11. Steam: İkonik dairesel gövde + kalın çapraz piston kolu
    private static void DrawSteam(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.SoftBrush, 9, 9, 46, 46);
        g.DrawEllipse(p.BrightPen, 9, 9, 46, 46);

        // Kalın bağlantı kolu
        using var armPen = new Pen(p.Bright, 8.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(armPen, 25, 42, 39, 25);
        g.DrawLine(armPen, 10, 34, 25, 42);

        // Üst-sağ büyük mafsal + alt-sol küçük mafsal
        g.FillEllipse(p.BrightBrush, 30, 15, 19, 19);
        g.FillEllipse(p.DarkBrush, 34.5f, 19.5f, 10, 10);
        g.FillEllipse(p.BrassBrush, 37, 22, 5, 5);

        g.FillEllipse(p.BrightBrush, 18, 35, 14, 14);
        g.FillEllipse(p.DarkBrush, 21.5f, 38.5f, 7, 7);
    }

    // 12. Epic Games: Klasik uzun kalkan + kalın "E" + alt çizgi
    private static void DrawEpicGames(Graphics g, IconPalette p)
    {
        PointF[] shield = [new(14, 9), new(50, 9), new(50, 42), new(32, 55), new(14, 42)];
        g.FillPolygon(p.SoftBrush, shield);
        g.DrawPolygon(p.BrightPen, shield);

        using var ePen = new Pen(p.Bright, 4.4f) { LineJoin = LineJoin.Miter, StartCap = LineCap.Square, EndCap = LineCap.Square };
        g.DrawLines(ePen, [new PointF(40, 17), new PointF(24, 17), new PointF(24, 37), new PointF(40, 37)]);
        g.DrawLine(ePen, 24, 27, 36.5f, 27);
        g.DrawLine(p.BrassPen, 22, 44, 42, 44);
    }

    // 13. EA App: Dairesel rozet içinde kalın eğik "EA" amblemi
    private static void DrawEaApp(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.SoftBrush, 9, 9, 46, 46);
        g.DrawEllipse(p.BrassPen, 9, 9, 46, 46);

        using var letterPen = new Pen(p.Bright, 4.2f) { LineJoin = LineJoin.Miter, StartCap = LineCap.Square, EndCap = LineCap.Square };
        // Eğik E
        g.DrawLines(letterPen, [new PointF(30, 22), new PointF(20, 22), new PointF(17, 42), new PointF(28, 42)]);
        g.DrawLine(letterPen, 18.5f, 32, 28, 32);
        // Eğik A
        g.DrawLines(letterPen, [new PointF(32, 42), new PointF(40, 22), new PointF(46, 42)]);
        g.DrawLine(letterPen, 35.5f, 35, 43.5f, 35);
    }

    // 14. Ubisoft Connect: İkonik kalın içe kıvrılan spiral girdap
    private static void DrawUbisoft(Graphics g, IconPalette p)
    {
        using var outerPen = new Pen(p.Bright, 4.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var midPen = new Pen(p.Brass, 3.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(outerPen, 10, 10, 44, 44, 15, 295);
        g.DrawArc(midPen, 18, 18, 28, 28, 160, 255);
        g.FillEllipse(p.BrightBrush, 26, 26, 12, 12);
        g.FillEllipse(p.DarkBrush, 29.5f, 29.5f, 5, 5);
    }

    // 15. Battle.net: 3 açılı kesişen yörünge halkası + parlak çekirdek
    private static void DrawBattleNet(Graphics g, IconPalette p)
    {
        var state = g.Save();
        g.TranslateTransform(32, 32);

        using var ring1 = new Pen(p.Bright, 3.2f);
        using var ring2 = new Pen(p.Brass, 2.8f);
        for (int i = 0; i < 3; i++)
        {
            g.DrawEllipse(i == 0 ? ring1 : ring2, -23, -9.5f, 46, 19);
            g.RotateTransform(60f);
        }

        g.FillEllipse(p.BrightBrush, -5.5f, -5.5f, 11, 11);
        g.Restore(state);
    }

    // 16. GOG Galaxy: Köşeli 2×2 galaksi modülü + parlak yıldız çekirdeği
    private static void DrawGogGalaxy(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.BrightBrush, 12, 12, 17, 17);
        g.FillRectangle(p.BrassBrush, 35, 12, 17, 17);
        g.FillRectangle(p.BrassBrush, 12, 35, 17, 17);
        g.FillRectangle(p.BrightBrush, 35, 35, 17, 17);

        // Merkez elmas çekirdek
        PointF[] diamond = [new(32, 20), new(44, 32), new(32, 44), new(20, 32)];
        g.FillPolygon(p.DarkBrush, diamond);
        g.DrawPolygon(p.BrightPen, diamond);
        g.FillEllipse(p.BrightBrush, 28.5f, 28.5f, 7, 7);
    }

    // 17. Playnite: Keskin dolu oynat üçgeni + iç konsol çentiği
    private static void DrawPlaynite(Graphics g, IconPalette p)
    {
        PointF[] outerTri = [new(15, 11), new(53, 32), new(15, 53)];
        g.FillPolygon(p.BrightBrush, outerTri);

        PointF[] innerCut = [new(22, 22), new(40, 32), new(22, 42)];
        g.FillPolygon(p.DarkBrush, innerCut);

        PointF[] coreTri = [new(25, 27), new(34, 32), new(25, 37)];
        g.FillPolygon(p.BrassBrush, coreTri);
    }

    // 18. LibreOffice: İkonik kesik köşeli belge + ayrı köşe üçgeni
    private static void DrawLibreOffice(Graphics g, IconPalette p)
    {
        PointF[] page = [new(13, 10), new(36, 10), new(50, 24), new(50, 54), new(13, 54)];
        g.FillPolygon(p.SoftBrush, page);
        g.DrawPolygon(p.BrightPen, page);

        PointF[] corner = [new(41, 10), new(50, 10), new(50, 19)];
        g.FillPolygon(p.BrassBrush, corner);

        g.DrawLine(p.BrightPen, 20, 29, 43, 29);
        g.DrawLine(p.BrassPen, 20, 37, 43, 37);
        g.DrawLine(p.BrassPen, 20, 45, 35, 45);
    }

    // 19. OBS Studio: 3 kavisli diyafram bıçağı (120° simetrik)
    private static void DrawObs(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.SoftBrush, 9, 9, 46, 46);
        g.DrawEllipse(p.BrassPen, 9, 9, 46, 46);

        var state = g.Save();
        g.TranslateTransform(32, 32);
        using var bladePen = new Pen(p.Bright, 5.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        for (int i = 0; i < 3; i++)
        {
            g.DrawArc(bladePen, -10, -19, 20, 20, 130, 195);
            g.RotateTransform(120f);
        }
        g.FillEllipse(p.DarkBrush, -5, -5, 10, 10);
        g.Restore(state);
    }

    // 20. Discord: İkonik dolgun Clyde vizör silüeti + 2 parlak oval göz
    private static void DrawDiscord(Graphics g, IconPalette p)
    {
        PointF[] body =
        [
            new(18, 17), new(25, 15), new(27, 19), new(37, 19), new(39, 15), new(46, 17),
            new(53, 39), new(43, 47), new(37, 43), new(27, 43), new(21, 47), new(11, 39)
        ];
        g.FillPolygon(p.BrightBrush, body);
        g.DrawPolygon(p.BrassPen, body);

        // 2 belirgin koyu göz yuvası
        g.FillEllipse(p.DarkBrush, 20, 26, 8.5f, 10);
        g.FillEllipse(p.DarkBrush, 35.5f, 26, 8.5f, 10);
    }

    // 21. Revo Uninstaller: Dairesel temizleme halkası + kalın "R" + silme çentiği
    private static void DrawRevoUninstaller(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.SoftBrush, 10, 10, 44, 44);
        using var ringPen = new Pen(p.Brass, 3.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(ringPen, 10, 10, 44, 44, 30, 300);

        // Kalın "R" gövdesi
        using var rPen = new Pen(p.Bright, 4.4f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(rPen, 23, 20, 23, 45);
        g.DrawLines(rPen, [new PointF(23, 20), new PointF(35, 20), new PointF(39, 24), new PointF(39, 30), new PointF(35, 33), new PointF(23, 33)]);
        g.DrawLine(rPen, 32, 33, 41, 45);

        // Sağ üstte kaldırma [×] işareti
        g.DrawLine(p.BrassPen, 44, 14, 52, 22);
        g.DrawLine(p.BrassPen, 52, 14, 44, 22);
    }

    // 22. Xtreme Download Manager: Hız halkası içinde kalın aşağı indirme oku + taban tepsisi
    private static void DrawXdm(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.SoftBrush, 10, 10, 44, 44);
        g.DrawEllipse(p.BrassPen, 10, 10, 44, 44);

        // Kalın aşağı indirme oku
        PointF[] arrow =
        [
            new(27, 16), new(37, 16), new(37, 32), new(45, 32),
            new(32, 46), new(19, 32), new(27, 32)
        ];
        g.FillPolygon(p.BrightBrush, arrow);

        // Alt tepsi barı
        g.FillRectangle(p.BrassBrush, 18, 47, 28, 4.5f);
    }

    // 23. TreeSize Free: Katmanlı ağaç silüeti + klasör boyut çubuğu vurgusu
    private static void DrawTreeSize(Graphics g, IconPalette p)
    {
        // Üç katmanlı çam/ağaç silüeti
        PointF[] top = [new(32, 10), new(44, 24), new(20, 24)];
        PointF[] mid = [new(32, 19), new(48, 34), new(16, 34)];
        PointF[] bot = [new(32, 28), new(52, 44), new(12, 44)];

        g.FillPolygon(p.PrimaryBrush, bot);
        g.FillPolygon(p.BrightBrush, mid);
        g.FillPolygon(p.BrightBrush, top);
        g.DrawPolygon(p.BrassPen, bot);

        // Gövde + disk analiz çubuğu
        g.FillRectangle(p.BrassBrush, 28.5f, 44, 7, 10);
        g.DrawLine(p.BrassPen, 14, 53, 50, 53);
    }

    private static void DrawBulkCrapUninstaller(Graphics g, IconPalette p)
    {
        // Bulk Crap Uninstaller: pirinç kapaklı toplu temizlik çöp kovası silüeti + 3 dikey oyuk şerit
        g.FillRectangle(p.BrassBrush, 25, 11, 14, 4.5f);
        g.FillRectangle(p.BrassBrush, 14, 16, 36, 5.5f);

        PointF[] binBody =
        [
            new(17.5f, 23.5f),
            new(46.5f, 23.5f),
            new(43.0f, 52.5f),
            new(21.0f, 52.5f)
        ];
        g.FillPolygon(p.PrimaryBrush, binBody);
        g.DrawPolygon(p.BrightPen, binBody);

        // 3 temiz dikey oyuk çizgi
        g.DrawLine(p.DarkPen, 25.5f, 29, 26.8f, 46.5f);
        g.DrawLine(p.DarkPen, 32.0f, 29, 32.0f, 46.5f);
        g.DrawLine(p.DarkPen, 38.5f, 29, 37.2f, 46.5f);
    }

    private static void DrawSplitWire(Graphics g, IconPalette p)
    {
        // SplitWire: giriş hattının pirinç düğüm noktasından iki fosfor dala ayrılan tünel simgesi
        g.DrawLine(p.PrimaryPen, 11, 32, 27, 32);
        g.DrawLine(p.BrightPen, 27, 32, 43, 18);
        g.DrawLine(p.BrightPen, 27, 32, 43, 46);
        g.DrawLine(p.PrimaryPen, 43, 18, 52, 18);
        g.DrawLine(p.PrimaryPen, 43, 46, 52, 46);

        // Giriş ve iki çıkış uç düğümü
        g.FillEllipse(p.PrimaryBrush, 9, 28.5f, 7, 7);
        g.FillEllipse(p.BrightBrush, 48, 14.5f, 7, 7);
        g.FillEllipse(p.BrightBrush, 48, 42.5f, 7, 7);

        // Merkez pirinç yönlendirici çekirdek
        g.FillEllipse(p.BrassBrush, 22.5f, 27.5f, 9, 9);
        g.FillEllipse(p.DarkBrush, 25.2f, 30.2f, 3.6f, 3.6f);
    }

    private static void DrawSpotify(Graphics g, IconPalette p)
    {
        // Spotify: dolgun fosfor disk içinde 3 yay şeklinde ses dalgası
        g.FillEllipse(p.PrimaryBrush, 10, 10, 44, 44);
        g.DrawEllipse(p.BrightPen, 10, 10, 44, 44);

        using var waveWide = new Pen(p.Dark, 4.0f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var waveMid = new Pen(p.Dark, 3.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var waveThin = new Pen(p.Dark, 3.0f) { StartCap = LineCap.Round, EndCap = LineCap.Round };

        g.DrawArc(waveWide, 14, 20, 38, 22, 206, 124);
        g.DrawArc(waveMid, 17, 29, 32, 18, 208, 120);
        g.DrawArc(waveThin, 20, 37, 26, 14, 210, 114);
    }

    private static void DrawWhatsApp(Graphics g, IconPalette p)
    {
        // WhatsApp: kuyruklu yuvarlak konuşma balonu + telefon ahizesi
        g.FillEllipse(p.PrimaryBrush, 11, 10, 42, 42);
        PointF[] tail = [new(13, 41), new(10, 53), new(23, 49)];
        g.FillPolygon(p.PrimaryBrush, tail);
        g.FillEllipse(p.DarkBrush, 16, 15, 32, 32);

        // Ahize yayı + iki uç kapağı
        using var phoneArc = new Pen(p.Bright, 5.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(phoneArc, 21, 20, 22, 22, 132, 106);
        g.FillEllipse(p.BrassBrush, 21, 21, 6, 6);
        g.FillEllipse(p.BrassBrush, 35, 35, 6, 6);
    }

    private static void DrawPcManager(Graphics g, IconPalette p)
    {
        // Microsoft PC Manager: pirinç kenarlı kalkan + hız/boost göstergesi
        PointF[] shield =
        [
            new(32, 9),
            new(51, 16),
            new(49, 36),
            new(32, 54),
            new(15, 36),
            new(13, 16)
        ];
        g.FillPolygon(p.SoftBrush, shield);
        g.DrawPolygon(p.BrassPen, shield);

        // İç hız ibresi yayı ve ok
        using var gaugePen = new Pen(p.Bright, 3.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(gaugePen, 20, 21, 24, 24, 185, 170);
        g.DrawLine(p.BrightPen, 32, 35, 41, 25);
        g.FillEllipse(p.BrassBrush, 29, 32, 6, 6);
    }

    private static void DrawAppleDevices(Graphics g, IconPalette p)
    {
        // Apple Aygıtları: telefon silüeti + pirinç senkronizasyon halkası
        g.FillRectangle(p.SoftBrush, 14, 11, 22, 40);
        g.DrawRectangle(p.PrimaryPen, 14, 11, 22, 40);
        g.FillRectangle(p.DarkBrush, 17, 16, 16, 28);
        g.FillEllipse(p.BrassBrush, 23, 46, 4, 4);

        // Sağda senkronizasyon / elma cihaz rozeti
        g.FillEllipse(p.DarkBrush, 32, 26, 22, 22);
        g.DrawArc(p.BrassPen, 34, 28, 18, 18, 20, 140);
        g.DrawArc(p.BrightPen, 34, 28, 18, 18, 200, 140);
        g.FillEllipse(p.BrightBrush, 41, 35, 4, 4);
    }

    private static void DrawAppleMusic(Graphics g, IconPalette p)
    {
        // Apple Music: eğik üst köprülü parlak çift sekizlik müzik notası
        PointF[] beam =
        [
            new(26, 15),
            new(48, 11),
            new(48, 18),
            new(26, 22)
        ];
        g.FillPolygon(p.BrassBrush, beam);

        using var stemPen = new Pen(p.Bright, 3.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(stemPen, 26, 18, 26, 44);
        g.DrawLine(stemPen, 47, 14, 47, 40);

        g.FillEllipse(p.PrimaryBrush, 15, 39, 13, 10);
        g.DrawEllipse(p.BrightPen, 15, 39, 13, 10);

        g.FillEllipse(p.PrimaryBrush, 36, 35, 13, 10);
        g.DrawEllipse(p.BrightPen, 36, 35, 13, 10);
    }

    private static void DrawMonogramFallback(Graphics g, string name, IconPalette p)
    {
        g.FillRectangle(p.SoftBrush, 10, 10, 44, 44);
        g.DrawRectangle(p.BrassPen, 10, 10, 44, 44);

        string monogram = BuildMonogram(name);
        using var font = new Font("Consolas", 18f, FontStyle.Bold);
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(monogram, font, p.BrightBrush, new RectangleF(8, 8, 48, 48), sf);
    }

    private static string BuildMonogram(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "AP";
        }

        string[] words = name.Split([' ', '-', '.'], StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return "AP";
        }
        if (words.Length >= 2)
        {
            return $"{char.ToUpper(words[0][0])}{char.ToUpper(words[1][0])}";
        }

        string single = words[0];
        return single.Length >= 2
            ? $"{char.ToUpper(single[0])}{char.ToUpper(single[1])}"
            : char.ToUpper(single[0]).ToString();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;
        ClearCache();
    }
}
