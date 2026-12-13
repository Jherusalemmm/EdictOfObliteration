using System.Drawing.Drawing2D;

namespace SistemKontrolMerkezi.UI.Themes;

public sealed partial class CogitatorAppIconRenderer
{
    private static bool TryDrawToolOrBrowserIcon(string normalizedId, Graphics g, IconPalette p)
    {
        switch (normalizedId)
        {
            case "microsoft.edge": DrawEdge(g, p); return true;
            case "opera.opera": DrawOpera(g, p); return true;
            case "microsoft.sysinternals.autoruns": DrawAutoruns(g, p); return true;
            case "bitwarden.bitwarden": DrawBitwarden(g, p); return true;
            case "bleachbit.bleachbit": DrawBleachBit(g, p); return true;
            case "tgrmnsoftware.bulkrenameutility": DrawBulkRename(g, p); return true;
            case "cloudflare.warp": DrawCloudflareWarp(g, p); return true;
            case "cpuid.cpu-z": DrawCpuZ(g, p); return true;
            case "crystaldewworld.crystaldiskinfo": DrawCrystalDiskInfo(g, p); return true;
            case "crystaldewworld.crystaldiskmark": DrawCrystalDiskMark(g, p); return true;
            case "softdeluxe.freedownloadmanager": DrawFreeDownloadManager(g, p); return true;
            case "git.git": DrawGit(g, p); return true;
            case "techpowerup.gpu-z": DrawGpuZ(g, p); return true;
            case "greenshot.greenshot": DrawGreenshot(g, p); return true;
            case "realix.hwinfo": DrawHwInfo(g, p); return true;
            case "appwork.jdownloader": DrawJDownloader(g, p); return true;
            case "keepassxcteam.keepassxc": DrawKeePassXc(g, p); return true;
            case "skillbrains.lightshot": DrawLightshot(g, p); return true;
            case "localsend.localsend": DrawLocalSend(g, p); return true;
            case "malwarebytes.malwarebytes": DrawMalwarebytes(g, p); return true;
            case "microsoft.powertoys": DrawPowerToys(g, p); return true;
            case "guru3d.afterburner": DrawMsiAfterburner(g, p); return true;
            case "giorgiotani.peazip": DrawPeaZip(g, p); return true;
            case "microsoft.sysinternals.processexplorer": DrawProcessExplorer(g, p); return true;
            case "proton.protonvpn": DrawProtonVpn(g, p); return true;
            case "python.python.3.15": DrawPython(g, p); return true;
            case "rufus.rufus": DrawRufus(g, p); return true;
            case "sharex.sharex": DrawShareX(g, p); return true;
            case "tailscale.tailscale": DrawTailscale(g, p); return true;
            case "codesector.teracopy": DrawTeraCopy(g, p); return true;
            case "ventoy.ventoy": DrawVentoy(g, p); return true;
            case "idrix.veracrypt": DrawVeraCrypt(g, p); return true;
            case "antibodysoftware.wiztree": DrawWizTree(g, p); return true;
            default: return false;
        }
    }

    // Microsoft Edge: dalgalı "e" girdap hilali
    private static void DrawEdge(Graphics g, IconPalette p)
    {
        using var outerArc = new Pen(p.Bright, 7.0f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var innerArc = new Pen(p.Brass, 5.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(outerArc, 13, 13, 38, 38, 165, 255);
        g.DrawArc(innerArc, 20, 21, 27, 25, 10, 190);
        g.FillEllipse(p.DarkBrush, 25, 27, 13, 12);
        g.DrawLine(p.BrightPen, 28, 32, 48, 32);
    }

    // Opera: kalın simetrik "O" halkası + iç pirinç çeper
    private static void DrawOpera(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.BrightBrush, 12, 9, 40, 46);
        g.FillEllipse(p.DarkBrush, 22, 16, 20, 32);
        using var rim = new Pen(p.Brass, 2.8f);
        g.DrawEllipse(rim, 22, 16, 20, 32);
    }

    // Autoruns: başlangıç listesi + oynat/başlat oku
    private static void DrawAutoruns(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.SoftBrush, 10, 11, 44, 42);
        g.DrawRectangle(p.PrimaryPen, 10, 11, 44, 42);
        g.FillRectangle(p.BrassBrush, 10, 11, 44, 9);

        g.DrawLine(p.BrightPen, 16, 28, 33, 28);
        g.DrawLine(p.PrimaryPen, 16, 36, 31, 36);
        g.DrawLine(p.PrimaryPen, 16, 44, 28, 44);

        PointF[] arrow = [new(37, 26), new(50, 36), new(37, 46)];
        g.FillPolygon(p.BrightBrush, arrow);
    }

    // Bitwarden: iki yarılı güvenlik kalkanı
    private static void DrawBitwarden(Graphics g, IconPalette p)
    {
        PointF[] leftHalf = [new(32, 10), new(13, 16), new(14, 35), new(32, 54)];
        PointF[] rightHalf = [new(32, 10), new(51, 16), new(50, 35), new(32, 54)];
        g.FillPolygon(p.BrightBrush, leftHalf);
        g.FillPolygon(p.SoftBrush, rightHalf);

        PointF[] outline = [new(32, 10), new(51, 16), new(50, 35), new(32, 54), new(14, 35), new(13, 16)];
        g.DrawPolygon(p.BrassPen, outline);
        g.DrawLine(p.DarkPen, 32, 12, 32, 52);
    }

    // BleachBit: temizlik fırçası + parıltı yıldızı
    private static void DrawBleachBit(Graphics g, IconPalette p)
    {
        // Sap
        using var handle = new Pen(p.Brass, 5.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(handle, 46, 12, 33, 27);
        // Fırça başlığı
        PointF[] brushHead = [new(24, 24), new(41, 34), new(29, 52), new(12, 42)];
        g.FillPolygon(p.PrimaryBrush, brushHead);
        g.DrawPolygon(p.BrightPen, brushHead);
        g.DrawLine(p.DarkPen, 20, 34, 35, 42);
        // Parıltı
        g.DrawLine(p.BrightPen, 48, 36, 48, 48);
        g.DrawLine(p.BrightPen, 42, 42, 54, 42);
    }

    // Bulk Rename Utility: katmanlı dosyalar + A→B yeniden adlandırma oku
    private static void DrawBulkRename(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.SoftBrush, 11, 12, 24, 28);
        g.DrawRectangle(p.BrassPen, 11, 12, 24, 28);
        g.FillRectangle(p.PrimaryBrush, 29, 24, 24, 28);
        g.DrawRectangle(p.BrightPen, 29, 24, 24, 28);

        g.DrawLine(p.BrightPen, 16, 22, 30, 22);
        g.DrawLine(p.DarkPen, 34, 36, 48, 36);
        g.DrawLine(p.DarkPen, 34, 43, 45, 43);

        // Sağ üstte dönüşüm oku
        g.DrawLine(p.BrassPen, 39, 15, 51, 15);
        g.DrawLines(p.BrassPen, [new PointF(47, 11), new PointF(51, 15), new PointF(47, 19)]);
    }

    // Cloudflare WARP: bulut silüeti + hız şimşeği
    private static void DrawCloudflareWarp(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.SoftBrush, 11, 25, 22, 20);
        g.FillEllipse(p.SoftBrush, 21, 15, 24, 24);
        g.FillEllipse(p.SoftBrush, 35, 24, 18, 21);
        g.FillRectangle(p.SoftBrush, 18, 33, 28, 12);
        g.DrawLine(p.BrassPen, 16, 45, 48, 45);

        // Hızlı WARP şimşeği
        PointF[] bolt = [new(35, 16), new(24, 33), new(32, 33), new(27, 49), new(42, 29), new(34, 29)];
        g.FillPolygon(p.BrightBrush, bolt);
    }

    // CPU-Z: pinli işlemci yongası + merkez "Z"
    private static void DrawCpuZ(Graphics g, IconPalette p)
    {
        for (int i = 0; i < 4; i++)
        {
            float pos = 20 + (i * 8);
            g.DrawLine(p.BrassPen, pos, 9, pos, 16);
            g.DrawLine(p.BrassPen, pos, 48, pos, 55);
            g.DrawLine(p.BrassPen, 9, pos, 16, pos);
            g.DrawLine(p.BrassPen, 48, pos, 55, pos);
        }

        g.FillRectangle(p.SoftBrush, 16, 16, 32, 32);
        g.DrawRectangle(p.BrightPen, 16, 16, 32, 32);
        using var zPen = new Pen(p.Bright, 3.8f) { LineJoin = LineJoin.Miter, StartCap = LineCap.Square, EndCap = LineCap.Square };
        g.DrawLines(zPen, [new PointF(24, 24), new PointF(40, 24), new PointF(24, 40), new PointF(40, 40)]);
    }

    // CrystalDiskInfo: elmas kristal + disk halkası + "i"
    private static void DrawCrystalDiskInfo(Graphics g, IconPalette p)
    {
        PointF[] gem = [new(32, 10), new(52, 26), new(32, 54), new(12, 26)];
        g.FillPolygon(p.SoftBrush, gem);
        g.DrawPolygon(p.BrightPen, gem);
        g.DrawLine(p.BrassPen, 12, 26, 52, 26);

        // Merkez bilgi simgesi
        g.FillEllipse(p.BrightBrush, 29.5f, 17, 5, 5);
        using var iPen = new Pen(p.Bright, 4.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(iPen, 32, 30, 32, 43);
    }

    // CrystalDiskMark: elmas kristal + hız ibresi
    private static void DrawCrystalDiskMark(Graphics g, IconPalette p)
    {
        PointF[] gem = [new(32, 10), new(52, 26), new(32, 54), new(12, 26)];
        g.FillPolygon(p.SoftBrush, gem);
        g.DrawPolygon(p.BrassPen, gem);

        // Hız kadranı yayı ve ibresi
        using var arcPen = new Pen(p.Bright, 3.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(arcPen, 20, 22, 24, 24, 190, 160);
        g.DrawLine(p.BrightPen, 32, 35, 42, 25);
        g.FillEllipse(p.BrassBrush, 29, 32, 6, 6);
    }

    // Free Download Manager: dalgalı indirme akışı + aşağı ok
    private static void DrawFreeDownloadManager(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.SoftBrush, 10, 10, 44, 44);
        g.DrawEllipse(p.PrimaryPen, 10, 10, 44, 44);

        PointF[] arrow = [new(26, 15), new(38, 15), new(38, 30), new(46, 30), new(32, 44), new(18, 30), new(26, 30)];
        g.FillPolygon(p.BrightBrush, arrow);

        using var wave = new Pen(p.Brass, 3.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(wave, 16, 40, 16, 10, 180, 180);
        g.DrawArc(wave, 32, 40, 16, 10, 0, 180);
    }

    // Git: eşkenar dörtgen içinde dallanan 3 düğümlü sürüm grafiği
    private static void DrawGit(Graphics g, IconPalette p)
    {
        PointF[] diamond = [new(32, 9), new(55, 32), new(32, 55), new(9, 32)];
        g.FillPolygon(p.SoftBrush, diamond);
        g.DrawPolygon(p.BrassPen, diamond);

        g.DrawLine(p.BrightPen, 24, 17, 32, 25);
        g.DrawLine(p.BrightPen, 32, 25, 32, 43);
        g.DrawLine(p.BrightPen, 32, 25, 42, 35);

        g.FillEllipse(p.BrightBrush, 28, 21, 8, 8);
        g.FillEllipse(p.BrightBrush, 28, 39, 8, 8);
        g.FillEllipse(p.BrassBrush, 38, 31, 8, 8);
    }

    // GPU-Z: ekran kartı gövdesi + fan + PCIe pinleri
    private static void DrawGpuZ(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.SoftBrush, 10, 17, 44, 28);
        g.DrawRectangle(p.BrightPen, 10, 17, 44, 28);

        // Sol fan
        g.FillEllipse(p.DarkBrush, 15, 21, 20, 20);
        g.DrawEllipse(p.BrassPen, 15, 21, 20, 20);
        g.DrawLine(p.BrightPen, 19, 25, 31, 37);
        g.DrawLine(p.BrightPen, 31, 25, 19, 37);

        // Sağ yonga + alt PCIe pinleri
        g.FillRectangle(p.BrassBrush, 39, 23, 10, 16);
        g.DrawLine(p.BrassPen, 16, 48, 34, 48);
        g.DrawLine(p.BrassPen, 39, 48, 48, 48);
    }

    // Greenshot: dairesel nişangâh + kamera deklanşör noktaları
    private static void DrawGreenshot(Graphics g, IconPalette p)
    {
        g.DrawEllipse(p.BrightPen, 14, 14, 36, 36);
        g.FillEllipse(p.SoftBrush, 22, 22, 20, 20);
        g.FillEllipse(p.BrassBrush, 28, 28, 8, 8);

        g.DrawLine(p.BrassPen, 32, 8, 32, 18);
        g.DrawLine(p.BrassPen, 32, 46, 32, 56);
        g.DrawLine(p.BrassPen, 8, 32, 18, 32);
        g.DrawLine(p.BrassPen, 46, 32, 56, 32);
    }

    // HWiNFO: donanım sensör halkası + parlak "i"
    private static void DrawHwInfo(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.SoftBrush, 10, 10, 44, 44);
        using var outer = new Pen(p.Bright, 3.6f);
        g.DrawEllipse(outer, 10, 10, 44, 44);
        g.DrawEllipse(p.BrassPen, 16, 16, 32, 32);

        g.FillEllipse(p.BrassBrush, 29, 20, 6, 6);
        using var bar = new Pen(p.Bright, 5.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(bar, 32, 31, 32, 43);
    }

    // JDownloader 2: küre + indirme okları
    private static void DrawJDownloader(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.SoftBrush, 11, 11, 42, 42);
        g.DrawEllipse(p.PrimaryPen, 11, 11, 42, 42);
        g.DrawArc(p.BrassPen, 11, 24, 42, 16, 0, 180);

        PointF[] arrow = [new(27, 17), new(37, 17), new(37, 33), new(44, 33), new(32, 47), new(20, 33), new(27, 33)];
        g.FillPolygon(p.BrightBrush, arrow);
    }

    // KeePassXC: daire içinde klasik anahtar silüeti
    private static void DrawKeePassXc(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.SoftBrush, 10, 10, 44, 44);
        g.DrawEllipse(p.BrassPen, 10, 10, 44, 44);

        g.FillEllipse(p.BrightBrush, 21, 15, 22, 16);
        g.FillEllipse(p.DarkBrush, 27, 19, 10, 8);
        g.FillRectangle(p.BrightBrush, 29, 29, 6, 20);
        g.FillRectangle(p.BrassBrush, 35, 36, 7, 4);
        g.FillRectangle(p.BrassBrush, 35, 43, 5, 4);
    }

    // Lightshot: zarif mor/fosfor tüy silüeti
    private static void DrawLightshot(Graphics g, IconPalette p)
    {
        PointF[] feather =
        [
            new(48, 12), new(50, 24), new(40, 38), new(25, 46),
            new(18, 42), new(24, 27), new(36, 15)
        ];
        g.FillPolygon(p.PrimaryBrush, feather);
        g.DrawPolygon(p.BrightPen, feather);
        g.DrawLine(p.BrassPen, 14, 52, 44, 18);
    }

    // LocalSend: 4 yapraklı yerel paylaşım çarkı
    private static void DrawLocalSend(Graphics g, IconPalette p)
    {
        var state = g.Save();
        g.TranslateTransform(32, 32);
        for (int i = 0; i < 4; i++)
        {
            g.FillEllipse(i % 2 == 0 ? p.BrightBrush : p.BrassBrush, -5, -21, 10, 18);
            g.RotateTransform(90f);
        }
        g.FillEllipse(p.DarkBrush, -7, -7, 14, 14);
        g.FillEllipse(p.BrightBrush, -3.5f, -3.5f, 7, 7);
        g.Restore(state);
    }

    // Malwarebytes: çember içinde keskin "M" amblemi
    private static void DrawMalwarebytes(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.SoftBrush, 10, 10, 44, 44);
        g.DrawEllipse(p.BrightPen, 10, 10, 44, 44);

        using var mPen = new Pen(p.Bright, 4.8f) { LineJoin = LineJoin.Miter, StartCap = LineCap.Square, EndCap = LineCap.Square };
        g.DrawLines(mPen, [new PointF(18, 43), new PointF(21, 21), new PointF(32, 34), new PointF(43, 21), new PointF(46, 43)]);
        g.FillEllipse(p.BrassBrush, 29, 38, 6, 6);
    }

    // Microsoft PowerToys: 4 bloklu pencere / araç çubuğu
    private static void DrawPowerToys(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.SoftBrush, 10, 12, 44, 40);
        g.DrawRectangle(p.BrightPen, 10, 12, 44, 40);
        g.FillRectangle(p.BrassBrush, 10, 12, 44, 8);

        g.FillRectangle(p.BrightBrush, 15, 25, 15, 10);
        g.FillRectangle(p.PrimaryBrush, 34, 25, 15, 10);
        g.FillRectangle(p.BrassBrush, 15, 38, 15, 9);
        g.FillRectangle(p.BrightBrush, 34, 38, 15, 9);
    }

    // MSI Afterburner: yüksek devir göstergesi + türbin kanatları
    private static void DrawMsiAfterburner(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.SoftBrush, 10, 10, 44, 44);
        using var outer = new Pen(p.Brass, 4.0f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(outer, 10, 10, 44, 44, 135, 270);

        g.DrawLine(p.BrightPen, 32, 34, 46, 20);
        g.FillEllipse(p.BrightBrush, 27, 29, 10, 10);
        g.FillEllipse(p.DarkBrush, 30, 32, 4, 4);
        g.DrawLine(p.BrightPen, 20, 45, 44, 45);
    }

    // PeaZip: iki bölmeli kapsül + fermuar dişleri
    private static void DrawPeaZip(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.PrimaryBrush, 12, 16, 24, 32);
        g.FillEllipse(p.BrassBrush, 28, 16, 24, 32);
        g.DrawEllipse(p.BrightPen, 12, 16, 24, 32);
        g.DrawEllipse(p.BrightPen, 28, 16, 24, 32);

        // Ortada fermuar çizgisi
        g.DrawLine(p.DarkPen, 32, 14, 32, 50);
        for (int y = 20; y <= 44; y += 6)
        {
            g.DrawLine(p.BrightPen, 29, y, 35, y);
        }
    }

    // Process Explorer: işlem ağacı düğümleri + inceleme merceği
    private static void DrawProcessExplorer(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.BrightBrush, 12, 12, 14, 10);
        g.FillRectangle(p.BrassBrush, 22, 28, 14, 9);
        g.FillRectangle(p.PrimaryBrush, 22, 42, 14, 9);
        g.DrawLine(p.PrimaryPen, 17, 22, 17, 46);
        g.DrawLine(p.PrimaryPen, 17, 32, 22, 32);
        g.DrawLine(p.PrimaryPen, 17, 46, 22, 46);

        // Sağda büyüteç
        g.FillEllipse(p.DarkBrush, 35, 16, 17, 17);
        g.DrawEllipse(p.BrightPen, 35, 16, 17, 17);
        g.DrawLine(p.BrassPen, 48, 30, 54, 38);
    }

    // Proton VPN: katmanlı ters üçgen kalkan
    private static void DrawProtonVpn(Graphics g, IconPalette p)
    {
        PointF[] outer = [new(12, 14), new(52, 14), new(32, 53)];
        g.FillPolygon(p.SoftBrush, outer);
        g.DrawPolygon(p.BrightPen, outer);

        PointF[] inner = [new(21, 20), new(45, 20), new(32, 44)];
        g.FillPolygon(p.BrassBrush, inner);
        g.DrawLine(p.DarkPen, 26, 22, 32, 37);
    }

    // Python 3.15: iki kenetlenen yılan bloğu + göz noktaları
    private static void DrawPython(Graphics g, IconPalette p)
    {
        // Üst blok
        g.FillRectangle(p.BrightBrush, 20, 11, 24, 15);
        g.FillRectangle(p.BrightBrush, 12, 22, 22, 14);
        // Alt blok
        g.FillRectangle(p.BrassBrush, 20, 38, 24, 15);
        g.FillRectangle(p.BrassBrush, 30, 28, 22, 14);

        g.DrawLine(p.DarkPen, 20, 26, 44, 26);
        g.DrawLine(p.DarkPen, 20, 38, 44, 38);
        g.FillEllipse(p.DarkBrush, 25, 15, 4.5f, 4.5f);
        g.FillEllipse(p.DarkBrush, 35, 44, 4.5f, 4.5f);
    }

    // Rufus: önyüklenebilir USB bellek gövdesi
    private static void DrawRufus(Graphics g, IconPalette p)
    {
        // Metal USB ucu
        g.FillRectangle(p.BrassBrush, 23, 10, 18, 12);
        g.FillRectangle(p.DarkBrush, 26, 14, 4, 4);
        g.FillRectangle(p.DarkBrush, 34, 14, 4, 4);

        // Gövde
        g.FillRectangle(p.SoftBrush, 17, 22, 30, 31);
        g.DrawRectangle(p.BrightPen, 17, 22, 30, 31);
        g.DrawLine(p.BrightPen, 24, 34, 40, 34);
        g.DrawLine(p.BrassPen, 24, 42, 36, 42);
    }

    // ShareX: iki iç içe kavisli paylaşım çemberi
    private static void DrawShareX(Graphics g, IconPalette p)
    {
        using var ring1 = new Pen(p.Bright, 4.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var ring2 = new Pen(p.Brass, 4.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(ring1, 12, 12, 32, 32, 120, 260);
        g.DrawArc(ring2, 20, 20, 32, 32, -60, 260);
        g.FillEllipse(p.BrightBrush, 28.5f, 28.5f, 7, 7);
    }

    // Tailscale: ikonik 3×3 düğüm matrisi
    private static void DrawTailscale(Graphics g, IconPalette p)
    {
        float[] coords = [16, 32, 48];
        for (int row = 0; row < 3; row++)
        {
            for (int col = 0; col < 3; col++)
            {
                bool active = row == 1 || (row == 2 && col == 1);
                var brush = active ? p.BrightBrush : p.SoftBrush;
                g.FillEllipse(brush, coords[col] - 4.8f, coords[row] - 4.8f, 9.6f, 9.6f);
                if (!active)
                {
                    g.DrawEllipse(p.BrassPen, coords[col] - 4.8f, coords[row] - 4.8f, 9.6f, 9.6f);
                }
            }
        }
    }

    // TeraCopy: hızlı çift dosya aktarım okları
    private static void DrawTeraCopy(Graphics g, IconPalette p)
    {
        PointF[] topArrow = [new(12, 20), new(36, 20), new(36, 13), new(52, 24), new(36, 35), new(36, 28), new(12, 28)];
        PointF[] botArrow = [new(52, 44), new(28, 44), new(28, 51), new(12, 40), new(28, 29), new(28, 36), new(52, 36)];
        g.FillPolygon(p.BrightBrush, topArrow);
        g.FillPolygon(p.BrassBrush, botArrow);
    }

    // Ventoy: USB çerçevesi içinde büyük "V" amblemi
    private static void DrawVentoy(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.SoftBrush, 12, 12, 40, 40);
        g.DrawRectangle(p.BrassPen, 12, 12, 40, 40);

        using var vPen = new Pen(p.Bright, 5.4f) { LineJoin = LineJoin.Miter, StartCap = LineCap.Square, EndCap = LineCap.Square };
        g.DrawLines(vPen, [new PointF(19, 20), new PointF(32, 45), new PointF(45, 20)]);
        g.FillRectangle(p.BrassBrush, 26, 8, 12, 5);
    }

    // VeraCrypt: kilitli kalkan / şifreli "V"
    private static void DrawVeraCrypt(Graphics g, IconPalette p)
    {
        using var shackle = new Pen(p.Brass, 4.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(shackle, 21, 10, 22, 22, 180, 180);

        g.FillRectangle(p.SoftBrush, 14, 24, 36, 28);
        g.DrawRectangle(p.BrightPen, 14, 24, 36, 28);
        using var vPen = new Pen(p.Bright, 4.2f) { LineJoin = LineJoin.Miter, StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLines(vPen, [new PointF(23, 31), new PointF(32, 46), new PointF(41, 31)]);
    }

    // WizTree: treemap disk blokları + hız şimşeği
    private static void DrawWizTree(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.PrimaryBrush, 11, 12, 22, 26);
        g.FillRectangle(p.BrassBrush, 36, 12, 17, 16);
        g.FillRectangle(p.SoftBrush, 36, 31, 17, 21);
        g.FillRectangle(p.SoftBrush, 11, 41, 22, 11);
        g.DrawRectangle(p.BrightPen, 11, 12, 42, 40);

        // Hız şimşeği
        PointF[] bolt = [new(35, 18), new(25, 33), new(32, 33), new(28, 46), new(41, 29), new(34, 29)];
        g.FillPolygon(p.BrightBrush, bolt);
    }
}
