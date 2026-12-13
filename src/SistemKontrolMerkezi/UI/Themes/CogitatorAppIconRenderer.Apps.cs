using System.Drawing.Drawing2D;

namespace SistemKontrolMerkezi.UI.Themes;

public sealed partial class CogitatorAppIconRenderer
{
    private static bool TryDrawAppOrStoreIcon(string normalizedId, Graphics g, IconPalette p)
    {
        switch (normalizedId)
        {
            case "adobe.acrobat.reader.64-bit": DrawAcrobatReader(g, p); return true;
            case "aimp.aimp": DrawAimp(g, p); return true;
            case "anydesk.anydesk": DrawAnyDesk(g, p); return true;
            case "audacity.audacity": DrawAudacity(g, p); return true;
            case "blenderfoundation.blender": DrawBlender(g, p); return true;
            case "bytedance.capcut": DrawCapCut(g, p); return true;
            case "docker.dockerdesktop": DrawDocker(g, p); return true;
            case "dropbox.dropbox": DrawDropbox(g, p); return true;
            case "peterpawlowski.foobar2000": DrawFoobar2000(g, p); return true;
            case "foxit.foxitreader": DrawFoxitReader(g, p); return true;
            case "gimp.gimp.3": DrawGimp(g, p); return true;
            case "google.googledrive": DrawGoogleDrive(g, p); return true;
            case "handbrake.handbrake": DrawHandBrake(g, p); return true;
            case "inkscape.inkscape": DrawInkscape(g, p); return true;
            case "kde.kdenlive": DrawKdenlive(g, p); return true;
            case "xbmcfoundation.kodi": DrawKodi(g, p); return true;
            case "kde.krita": DrawKrita(g, p); return true;
            case "mega.megasync": DrawMega(g, p); return true;
            case "microsoft.teams": DrawTeams(g, p); return true;
            case "mozilla.thunderbird": DrawThunderbird(g, p); return true;
            case "clsid2.mpc-hc": DrawMpcHc(g, p); return true;
            case "mpv-player.mpv-ci.msvc": DrawMpv(g, p); return true;
            case "notion.notion": DrawNotion(g, p); return true;
            case "obsidian.obsidian": DrawObsidian(g, p); return true;
            case "microsoft.onedrive": DrawOneDrive(g, p); return true;
            case "onlyoffice.desktopeditors": DrawOnlyOffice(g, p); return true;
            case "dotpdn.paintdotnet": DrawPaintDotNet(g, p); return true;
            case "postman.postman": DrawPostman(g, p); return true;
            case "daum.potplayer": DrawPotPlayer(g, p); return true;
            case "qbittorrent.qbittorrent": DrawQBittorrent(g, p); return true;
            case "meltytech.shotcut": DrawShotcut(g, p); return true;
            case "openwhispersystems.signal": DrawSignal(g, p); return true;
            case "slacktechnologies.slack": DrawSlack(g, p); return true;
            case "sumatrapdf.sumatrapdf": DrawSumatraPdf(g, p); return true;
            case "teamviewer.teamviewer": DrawTeamViewer(g, p); return true;
            case "telegram.telegramdesktop": DrawTelegram(g, p); return true;
            case "oracle.virtualbox": DrawVirtualBox(g, p); return true;
            case "microsoft.visualstudiocode": DrawVsCode(g, p); return true;
            case "kingsoft.wpsoffice": DrawWpsOffice(g, p); return true;
            case "zoom.zoom": DrawZoom(g, p); return true;
            case "xpffzhvgqwwlhb": DrawOneNote(g, p); return true;
            case "9p4clt2rj1rs": DrawMusicBee(g, p); return true;
            case "xp8clzl93f5z4p": DrawNvidiaApp(g, p); return true;
            default: return false;
        }
    }

    // Adobe Acrobat Reader: ikonik PDF üçlü kurdele döngüsü
    private static void DrawAcrobatReader(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.SoftBrush, 11, 11, 42, 42);
        g.DrawRectangle(p.BrassPen, 11, 11, 42, 42);

        using var ribbon = new Pen(p.Bright, 3.6f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawBezier(ribbon, 31, 16, 36, 34, 46, 38, 46, 42);
        g.DrawBezier(ribbon, 31, 16, 28, 34, 20, 44, 17, 45);
        g.DrawBezier(ribbon, 17, 45, 25, 36, 39, 36, 46, 42);
    }

    // AIMP: kalın halka içinde keskin oynat üçgeni
    private static void DrawAimp(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.BrassBrush, 10, 10, 44, 44);
        g.FillEllipse(p.DarkBrush, 16, 16, 32, 32);
        PointF[] play = [new(26, 21), new(44, 32), new(26, 43)];
        g.FillPolygon(p.BrightBrush, play);
    }

    // AnyDesk: iki iç içe geçmiş açılı elmas
    private static void DrawAnyDesk(Graphics g, IconPalette p)
    {
        PointF[] leftDiamond = [new(26, 15), new(43, 32), new(26, 49), new(9, 32)];
        g.FillPolygon(p.BrightBrush, leftDiamond);
        using var rightPen = new Pen(p.Brass, 4.4f) { LineJoin = LineJoin.Miter, StartCap = LineCap.Square, EndCap = LineCap.Square };
        g.DrawLines(rightPen, [new PointF(37, 17), new PointF(52, 32), new PointF(37, 47)]);
    }

    // Audacity: kulaklık yayı + ortada ses dalgası
    private static void DrawAudacity(Graphics g, IconPalette p)
    {
        using var band = new Pen(p.Bright, 4.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(band, 13, 12, 38, 36, 180, 180);
        g.FillRectangle(p.BrightBrush, 10, 30, 8, 18);
        g.FillRectangle(p.BrightBrush, 46, 30, 8, 18);

        // Orta ses dalgası
        using var wave = new Pen(p.Brass, 3.0f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLines(wave, [new PointF(21, 39), new PointF(25, 29), new PointF(29, 44), new PointF(33, 25), new PointF(37, 45), new PointF(41, 33), new PointF(43, 39)]);
    }

    // Blender: 3 kollu Blender gözü
    private static void DrawBlender(Graphics g, IconPalette p)
    {
        using var arm = new Pen(p.Brass, 5.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(arm, 28, 17, 44, 26);
        g.DrawLine(arm, 12, 30, 30, 30);
        g.DrawLine(arm, 15, 45, 30, 35);

        g.FillEllipse(p.BrassBrush, 24, 21, 28, 28);
        g.FillEllipse(p.DarkBrush, 30, 27, 16, 16);
        g.FillEllipse(p.BrightBrush, 33.5f, 30.5f, 9, 9);
    }

    // CapCut: ikonik kesişen şerit / kesim amblemi
    private static void DrawCapCut(Graphics g, IconPalette p)
    {
        using var cutPen = new Pen(p.Bright, 4.6f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLines(cutPen, [new PointF(13, 20), new PointF(26, 20), new PointF(49, 44)]);
        g.DrawLines(cutPen, [new PointF(13, 44), new PointF(26, 44), new PointF(49, 20)]);
        g.DrawLine(p.BrassPen, 13, 20, 13, 44);
    }

    // Docker Desktop: balina silüeti + üstünde konteyner kutuları
    private static void DrawDocker(Graphics g, IconPalette p)
    {
        // Konteyner kutuları
        g.FillRectangle(p.BrassBrush, 16, 22, 7, 6);
        g.FillRectangle(p.BrassBrush, 25, 22, 7, 6);
        g.FillRectangle(p.BrassBrush, 34, 22, 7, 6);
        g.FillRectangle(p.BrightBrush, 25, 14, 7, 6);

        // Balina gövdesi + kuyruk
        PointF[] whale = [new(11, 31), new(46, 31), new(53, 25), new(52, 34), new(44, 46), new(18, 46), new(11, 38)];
        g.FillPolygon(p.PrimaryBrush, whale);
        g.DrawPolygon(p.BrightPen, whale);
        g.FillEllipse(p.DarkBrush, 20, 36, 4, 4);
    }

    // Dropbox: 4 elmaslı açık kutu amblemi
    private static void DrawDropbox(Graphics g, IconPalette p)
    {
        PointF[] tl = [new(21, 13), new(32, 21), new(21, 29), new(10, 21)];
        PointF[] tr = [new(43, 13), new(54, 21), new(43, 29), new(32, 21)];
        PointF[] bl = [new(21, 29), new(32, 37), new(21, 45), new(10, 37)];
        PointF[] br = [new(43, 29), new(54, 37), new(43, 45), new(32, 37)];

        g.FillPolygon(p.BrightBrush, tl);
        g.FillPolygon(p.PrimaryBrush, tr);
        g.FillPolygon(p.PrimaryBrush, bl);
        g.FillPolygon(p.BrightBrush, br);
        g.DrawLine(p.BrassPen, 21, 49, 32, 55);
        g.DrawLine(p.BrassPen, 43, 49, 32, 55);
    }

    // foobar2000: ikonik uzaylı/kulaklı müzik maskotu silüeti
    private static void DrawFoobar2000(Graphics g, IconPalette p)
    {
        PointF[] head = [new(20, 12), new(26, 20), new(38, 20), new(44, 12), new(48, 28), new(42, 49), new(32, 54), new(22, 49), new(16, 28)];
        g.FillPolygon(p.BrightBrush, head);
        g.DrawPolygon(p.BrassPen, head);
        g.FillEllipse(p.DarkBrush, 22, 29, 7, 9);
        g.FillEllipse(p.DarkBrush, 35, 29, 7, 9);
        g.DrawLine(p.DarkPen, 28, 44, 36, 44);
    }

    // Foxit PDF Reader: kıvrımlı tilki/F belgesi
    private static void DrawFoxitReader(Graphics g, IconPalette p)
    {
        PointF[] page = [new(13, 10), new(40, 10), new(51, 21), new(51, 54), new(13, 54)];
        g.FillPolygon(p.SoftBrush, page);
        g.DrawPolygon(p.BrassPen, page);

        using var fPen = new Pen(p.Bright, 4.6f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLines(fPen, [new PointF(41, 21), new PointF(24, 21), new PointF(24, 46)]);
        g.DrawLine(fPen, 24, 33, 38, 33);
    }

    // GIMP: Wilber silüeti + fırça
    private static void DrawGimp(Graphics g, IconPalette p)
    {
        PointF[] snout = [new(15, 20), new(24, 24), new(40, 22), new(49, 14), new(50, 35), new(36, 46), new(18, 42), new(13, 32)];
        g.FillPolygon(p.SoftBrush, snout);
        g.DrawPolygon(p.BrightPen, snout);

        g.FillEllipse(p.BrightBrush, 24, 26, 8, 8);
        g.FillEllipse(p.DarkBrush, 27, 29, 3.5f, 3.5f);
        g.FillEllipse(p.BrightBrush, 35, 25, 8, 8);
        g.FillEllipse(p.DarkBrush, 38, 28, 3.5f, 3.5f);

        // Fırça
        g.DrawLine(p.BrassPen, 16, 47, 50, 40);
        g.FillEllipse(p.BrightBrush, 11, 44, 8, 6);
    }

    // Google Drive: 3 şeritli eşkenar üçgen
    private static void DrawGoogleDrive(Graphics g, IconPalette p)
    {
        PointF[] leftBar = [new(26, 13), new(34, 13), new(19, 44), new(11, 44)];
        PointF[] rightBar = [new(30, 13), new(38, 13), new(53, 44), new(45, 44)];
        PointF[] bottomBar = [new(15, 43), new(49, 43), new(45, 51), new(19, 51)];

        g.FillPolygon(p.PrimaryBrush, leftBar);
        g.FillPolygon(p.BrightBrush, rightBar);
        g.FillPolygon(p.BrassBrush, bottomBar);
    }

    // HandBrake: kadeh + ananas/dişli silüeti
    private static void DrawHandBrake(Graphics g, IconPalette p)
    {
        // Kokteyl kadehi
        PointF[] cup = [new(13, 18), new(37, 18), new(25, 34)];
        g.FillPolygon(p.BrightBrush, cup);
        g.DrawLine(p.BrightPen, 25, 34, 25, 50);
        g.DrawLine(p.BrightPen, 17, 50, 33, 50);

        // Ananas / dönüştürücü meyve
        g.FillEllipse(p.BrassBrush, 34, 27, 17, 23);
        g.DrawLine(p.BrightPen, 42, 27, 38, 17);
        g.DrawLine(p.BrightPen, 42, 27, 46, 17);
    }

    // Inkscape: karlı dağ / mürekkep damlası silüeti
    private static void DrawInkscape(Graphics g, IconPalette p)
    {
        PointF[] mountain = [new(32, 10), new(53, 35), new(42, 41), new(48, 49), new(32, 54), new(16, 47), new(22, 40), new(11, 35)];
        g.FillPolygon(p.PrimaryBrush, mountain);
        g.DrawPolygon(p.BrightPen, mountain);

        PointF[] peak = [new(32, 13), new(41, 24), new(35, 22), new(32, 26), new(28, 22), new(23, 24)];
        g.FillPolygon(p.BrightBrush, peak);
    }

    // Kdenlive: zaman çizelgesi çubukları + oynatma kafası
    private static void DrawKdenlive(Graphics g, IconPalette p)
    {
        // Sol zaman çizelgesi şeritleri
        g.FillRectangle(p.PrimaryBrush, 16, 18, 13, 5);
        g.FillRectangle(p.BrightBrush, 10, 28, 19, 5);
        g.FillRectangle(p.PrimaryBrush, 14, 38, 15, 5);

        // Orta oynatma kafası
        PointF[] head = [new(28, 11), new(36, 11), new(32, 17)];
        g.FillPolygon(p.BrassBrush, head);
        g.DrawLine(p.BrassPen, 32, 16, 32, 53);

        // Sağ oynat üçgeni
        PointF[] play = [new(38, 22), new(53, 32), new(38, 42)];
        g.FillPolygon(p.BrightBrush, play);
    }

    // Kodi: 4 parçalı elmas kalkan + oynat kesiti
    private static void DrawKodi(Graphics g, IconPalette p)
    {
        PointF[] diamond = [new(32, 9), new(55, 32), new(32, 55), new(9, 32)];
        g.FillPolygon(p.PrimaryBrush, diamond);
        g.DrawPolygon(p.BrightPen, diamond);

        g.DrawLine(p.DarkPen, 23, 18, 23, 46);
        g.DrawLine(p.DarkPen, 23, 32, 41, 18);
        g.DrawLine(p.DarkPen, 23, 32, 41, 46);
    }

    // Krita: renk halkası + çapraz boya fırçası
    private static void DrawKrita(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.SoftBrush, 11, 11, 42, 42);
        using var ring = new Pen(p.Brass, 4.2f);
        g.DrawEllipse(ring, 11, 11, 42, 42);

        using var brushPen = new Pen(p.Bright, 5.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(brushPen, 16, 16, 40, 40);
        PointF[] tip = [new(38, 38), new(50, 42), new(46, 51), new(36, 46)];
        g.FillPolygon(p.BrassBrush, tip);
    }

    // MEGA Desktop App: dolgun daire içinde kalın "M"
    private static void DrawMega(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.PrimaryBrush, 10, 10, 44, 44);
        g.DrawEllipse(p.BrightPen, 10, 10, 44, 44);

        using var mPen = new Pen(p.Dark, 5.0f) { LineJoin = LineJoin.Miter, StartCap = LineCap.Square, EndCap = LineCap.Square };
        g.DrawLines(mPen, [new PointF(19, 43), new PointF(19, 22), new PointF(32, 34), new PointF(45, 22), new PointF(45, 43)]);
    }

    // Microsoft Teams: ekip silüeti + kalın "T" rozeti
    private static void DrawTeams(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.BrassBrush, 35, 13, 13, 13);
        g.FillRectangle(p.SoftBrush, 29, 27, 23, 22);
        g.DrawRectangle(p.BrassPen, 29, 27, 23, 22);

        // Sol ön "T" kutusu
        g.FillRectangle(p.BrightBrush, 11, 20, 24, 24);
        using var tPen = new Pen(p.Dark, 4.0f) { StartCap = LineCap.Square, EndCap = LineCap.Square };
        g.DrawLine(tPen, 16, 26, 30, 26);
        g.DrawLine(tPen, 23, 26, 23, 39);
    }

    // Mozilla Thunderbird: mektup/küre + saran kuş kanadı
    private static void DrawThunderbird(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.SoftBrush, 14, 15, 36, 36);
        g.DrawEllipse(p.PrimaryPen, 14, 15, 36, 36);

        // Zarf çizgisi
        g.DrawLines(p.BrassPen, [new PointF(20, 29), new PointF(32, 38), new PointF(44, 29)]);
        // Kuş kanadı yayı
        using var wing = new Pen(p.Bright, 5.6f) { StartCap = LineCap.Round, EndCap = LineCap.Triangle };
        g.DrawArc(wing, 11, 11, 42, 42, 160, 220);
    }

    // MPC-HC: film şeridi çerçevesi + oynat üçgeni
    private static void DrawMpcHc(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.SoftBrush, 10, 13, 44, 38);
        g.DrawRectangle(p.BrightPen, 10, 13, 44, 38);
        for (int x = 14; x <= 46; x += 8)
        {
            g.FillRectangle(p.BrassBrush, x, 16, 4, 4);
            g.FillRectangle(p.BrassBrush, x, 44, 4, 4);
        }

        PointF[] play = [new(26, 23), new(42, 32), new(26, 41)];
        g.FillPolygon(p.BrightBrush, play);
    }

    // mpv: iç içe daireler + ortada oynat üçgeni
    private static void DrawMpv(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.SoftBrush, 10, 10, 44, 44);
        g.DrawEllipse(p.BrightPen, 10, 10, 44, 44);
        g.DrawEllipse(p.BrassPen, 18, 18, 28, 28);

        PointF[] play = [new(28, 24), new(40, 32), new(28, 40)];
        g.FillPolygon(p.BrightBrush, play);
    }

    // Notion: 3B belge küpü + kalın "N"
    private static void DrawNotion(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.SoftBrush, 14, 14, 38, 40);
        g.DrawRectangle(p.BrightPen, 14, 14, 38, 40);
        g.DrawLines(p.BrassPen, [new PointF(14, 14), new PointF(20, 9), new PointF(52, 9), new PointF(52, 48)]);

        using var nPen = new Pen(p.Bright, 4.4f) { LineJoin = LineJoin.Miter, StartCap = LineCap.Square, EndCap = LineCap.Square };
        g.DrawLines(nPen, [new PointF(23, 44), new PointF(23, 24), new PointF(43, 44), new PointF(43, 24)]);
    }

    // Obsidian: fasetli keskin kristal
    private static void DrawObsidian(Graphics g, IconPalette p)
    {
        PointF[] stone = [new(34, 9), new(49, 23), new(44, 52), new(22, 54), new(14, 34), new(23, 16)];
        g.FillPolygon(p.PrimaryBrush, stone);
        g.DrawPolygon(p.BrightPen, stone);

        // İç faset çizgileri
        g.DrawLine(p.DarkPen, 34, 9, 28, 33);
        g.DrawLine(p.DarkPen, 49, 23, 28, 33);
        g.DrawLine(p.DarkPen, 28, 33, 44, 52);
        g.DrawLine(p.BrassPen, 28, 33, 14, 34);
    }

    // OneDrive: iki katmanlı yumuşak bulut
    private static void DrawOneDrive(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.PrimaryBrush, 11, 25, 22, 22);
        g.FillEllipse(p.BrightBrush, 20, 17, 25, 25);
        g.FillEllipse(p.BrassBrush, 35, 27, 18, 20);
        g.FillRectangle(p.PrimaryBrush, 20, 35, 25, 12);
        g.DrawLine(p.BrightPen, 17, 47, 46, 47);
    }

    // ONLYOFFICE: 3 üst üste yatay perspektif katman
    private static void DrawOnlyOffice(Graphics g, IconPalette p)
    {
        PointF[] top = [new(32, 11), new(52, 20), new(32, 29), new(12, 20)];
        PointF[] mid = [new(32, 23), new(52, 32), new(32, 41), new(12, 32)];
        PointF[] bot = [new(32, 35), new(52, 44), new(32, 53), new(12, 44)];

        g.FillPolygon(p.PrimaryBrush, bot);
        g.FillPolygon(p.BrassBrush, mid);
        g.FillPolygon(p.BrightBrush, top);
        g.DrawPolygon(p.DarkPen, top);
    }

    // Paint.NET: tuval/manzara + çapraz boya fırçası
    private static void DrawPaintDotNet(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.SoftBrush, 10, 14, 44, 36);
        g.DrawRectangle(p.BrightPen, 10, 14, 44, 36);

        // Manzara tepesi
        PointF[] hills = [new(12, 48), new(24, 31), new(34, 41), new(42, 33), new(52, 48)];
        g.FillPolygon(p.PrimaryBrush, hills);
        g.FillEllipse(p.BrassBrush, 16, 19, 8, 8);

        // Çapraz fırça
        g.DrawLine(p.BrightPen, 28, 45, 50, 16);
    }

    // Postman: daire içinde roket / gönderim silüeti
    private static void DrawPostman(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.BrassBrush, 10, 10, 44, 44);
        g.DrawEllipse(p.BrightPen, 10, 10, 44, 44);

        PointF[] rocket = [new(44, 20), new(38, 36), new(28, 26)];
        g.FillPolygon(p.DarkBrush, rocket);
        g.DrawLine(p.DarkPen, 20, 44, 36, 28);
        g.FillEllipse(p.BrightBrush, 32, 26, 6, 6);
    }

    // PotPlayer: yuvarlak köşeli kare içinde oynat üçgeni
    private static void DrawPotPlayer(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.BrassBrush, 12, 12, 40, 40);
        g.DrawRectangle(p.BrightPen, 12, 12, 40, 40);
        PointF[] play = [new(25, 20), new(44, 32), new(25, 44)];
        g.FillPolygon(p.DarkBrush, play);
    }

    // qBittorrent: iki tonlu daire içinde "q" ve "b"
    private static void DrawQBittorrent(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.SoftBrush, 10, 10, 44, 44);
        g.DrawEllipse(p.BrightPen, 10, 10, 44, 44);

        // Sol "q"
        g.DrawEllipse(p.BrightPen, 16, 25, 12, 12);
        g.DrawLine(p.BrightPen, 28, 25, 28, 45);
        // Sağ "b"
        g.DrawLine(p.BrassPen, 35, 19, 35, 39);
        g.DrawEllipse(p.BrassPen, 35, 27, 12, 12);
    }

    // Shotcut: film şeridi + ikiye ayrılmış kesim karesi
    private static void DrawShotcut(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.PrimaryBrush, 11, 13, 19, 38);
        g.FillRectangle(p.BrassBrush, 34, 13, 19, 38);
        g.DrawRectangle(p.BrightPen, 11, 13, 19, 38);
        g.DrawRectangle(p.BrightPen, 34, 13, 19, 38);
        g.DrawLine(p.DarkPen, 32, 9, 32, 55);
    }

    // Signal: kesikli dış çember + konuşma balonu
    private static void DrawSignal(Graphics g, IconPalette p)
    {
        using var dashed = new Pen(p.Brass, 2.8f) { DashStyle = DashStyle.Dash };
        g.DrawEllipse(dashed, 9, 9, 46, 46);

        g.FillEllipse(p.BrightBrush, 15, 15, 34, 34);
        PointF[] tail = [new(18, 41), new(14, 51), new(26, 47)];
        g.FillPolygon(p.BrightBrush, tail);
        g.FillEllipse(p.DarkBrush, 24, 24, 16, 16);
    }

    // Slack: 4 yönlü ikonik hashtag/kapsül amblemi
    private static void DrawSlack(Graphics g, IconPalette p)
    {
        using var bar1 = new Pen(p.Bright, 5.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var bar2 = new Pen(p.Brass, 5.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(bar1, 24, 13, 24, 51);
        g.DrawLine(bar2, 40, 13, 40, 51);
        g.DrawLine(bar2, 13, 24, 51, 24);
        g.DrawLine(bar1, 13, 40, 51, 40);
    }

    // SumatraPDF: açık kitap + yer imi şeridi
    private static void DrawSumatraPdf(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.SoftBrush, 11, 14, 21, 36);
        g.FillRectangle(p.SoftBrush, 32, 14, 21, 36);
        g.DrawRectangle(p.BrightPen, 11, 14, 21, 36);
        g.DrawRectangle(p.BrightPen, 32, 14, 21, 36);

        // Yer imi şeridi
        PointF[] ribbon = [new(38, 14), new(46, 14), new(46, 36), new(42, 31), new(38, 36)];
        g.FillPolygon(p.BrassBrush, ribbon);
    }

    // TeamViewer: daire içinde çift yönlü <-> ok
    private static void DrawTeamViewer(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.SoftBrush, 10, 10, 44, 44);
        g.DrawEllipse(p.BrightPen, 10, 10, 44, 44);

        PointF[] leftTip = [new(15, 32), new(25, 24), new(25, 40)];
        PointF[] rightTip = [new(49, 32), new(39, 24), new(39, 40)];
        g.FillPolygon(p.BrightBrush, leftTip);
        g.FillPolygon(p.BrightBrush, rightTip);
        g.FillRectangle(p.BrassBrush, 24, 29, 16, 6);
    }

    // Telegram Desktop: daire + kâğıt uçak
    private static void DrawTelegram(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.SoftBrush, 10, 10, 44, 44);
        g.DrawEllipse(p.PrimaryPen, 10, 10, 44, 44);

        PointF[] plane = [new(47, 19), new(16, 31), new(27, 36), new(41, 45)];
        g.FillPolygon(p.BrightBrush, plane);
        g.DrawLine(p.DarkPen, 27, 36, 44, 22);
    }

    // VirtualBox: 3B küp + osiloskop "V" çizgisi
    private static void DrawVirtualBox(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.SoftBrush, 11, 11, 42, 42);
        g.DrawRectangle(p.BrassPen, 11, 11, 42, 42);

        using var trace = new Pen(p.Bright, 3.6f) { LineJoin = LineJoin.Miter, StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLines(trace, [new PointF(14, 28), new PointF(21, 28), new PointF(26, 44), new PointF(32, 20), new PointF(37, 38), new PointF(42, 28), new PointF(50, 28)]);
    }

    // Visual Studio Code: ikonik kurdele / sağ kenar şeridi
    private static void DrawVsCode(Graphics g, IconPalette p)
    {
        PointF[] rightBar = [new(41, 11), new(51, 16), new(51, 48), new(41, 53)];
        g.FillPolygon(p.BrightBrush, rightBar);

        using var ribbon = new Pen(p.Primary, 5.4f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(ribbon, 14, 22, 43, 47);
        g.DrawLine(ribbon, 14, 42, 43, 17);
        g.DrawLine(p.BrassPen, 14, 22, 14, 42);
    }

    // WPS Office: keskin geometrik "W" şeridi
    private static void DrawWpsOffice(Graphics g, IconPalette p)
    {
        using var wPen = new Pen(p.Bright, 5.2f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLines(wPen, [new PointF(12, 18), new PointF(22, 46), new PointF(32, 26), new PointF(42, 46), new PointF(52, 18)]);
        g.FillEllipse(p.BrassBrush, 29, 20, 6, 6);
    }

    // Zoom Workplace: yuvarlak kare içinde video kamera silüeti
    private static void DrawZoom(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.SoftBrush, 10, 12, 44, 40);
        g.DrawRectangle(p.BrightPen, 10, 12, 44, 40);

        g.FillRectangle(p.BrightBrush, 15, 22, 22, 20);
        PointF[] lens = [new(39, 27), new(49, 21), new(49, 43), new(39, 37)];
        g.FillPolygon(p.BrassBrush, lens);
    }

    // Microsoft OneNote (Store): sekmeli not defteri + kalın "N" rozeti
    private static void DrawOneNote(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.SoftBrush, 20, 11, 32, 42);
        g.DrawRectangle(p.BrassPen, 20, 11, 32, 42);
        g.DrawLine(p.BrassPen, 44, 20, 52, 20);
        g.DrawLine(p.BrassPen, 44, 32, 52, 32);
        g.DrawLine(p.BrassPen, 44, 44, 52, 44);

        g.FillRectangle(p.BrightBrush, 11, 19, 25, 26);
        using var nPen = new Pen(p.Dark, 3.8f) { LineJoin = LineJoin.Miter, StartCap = LineCap.Square, EndCap = LineCap.Square };
        g.DrawLines(nPen, [new PointF(17, 39), new PointF(17, 25), new PointF(30, 39), new PointF(30, 25)]);
    }

    // MusicBee (Store): altıgen petek + sekizlik müzik notası
    private static void DrawMusicBee(Graphics g, IconPalette p)
    {
        PointF[] hex = [new(32, 9), new(52, 20), new(52, 44), new(32, 55), new(12, 44), new(12, 20)];
        g.FillPolygon(p.SoftBrush, hex);
        g.DrawPolygon(p.BrassPen, hex);

        g.DrawLine(p.BrightPen, 34, 19, 34, 40);
        g.DrawLine(p.BrassPen, 34, 19, 44, 23);
        g.FillEllipse(p.BrightBrush, 22, 35, 13, 10);
    }

    // NVIDIA App (Store): ikonik spiral göz silüeti
    private static void DrawNvidiaApp(Graphics g, IconPalette p)
    {
        using var outer = new Pen(p.Bright, 4.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var inner = new Pen(p.Brass, 3.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(outer, 10, 14, 44, 36, 170, 230);
        g.DrawArc(inner, 18, 20, 28, 24, 350, 220);
        g.FillEllipse(p.BrightBrush, 27, 27, 10, 10);
        g.FillEllipse(p.DarkBrush, 30, 30, 4, 4);
    }
}
