using System.Drawing.Drawing2D;

namespace SistemKontrolMerkezi.UI.Themes;

public sealed partial class CogitatorAppIconRenderer
{
    private static bool TryDrawStoreCatalogIcon(string normalizedId, Graphics g, IconPalette p)
    {
        switch (normalizedId)
        {
            // Mevcut Winget vektör ikonlarıyla ortak Store uygulamaları (26)
            case "xpdp273c0xhqh2": DrawAcrobatReader(g, p); return true;
            case "9pjsdv0vpk04": DrawBitwarden(g, p); return true;
            case "9pp3c07gtvrh": DrawBlender(g, p); return true;
            case "xp9kn75rrb9nhs": DrawCapCut(g, p); return true;
            case "xp8k4rgx25g3gm": DrawCrystalDiskInfo(g, p); return true;
            case "9nk4t08dhq80": DrawDropbox(g, p); return true;
            case "9pnsjclxdz0v": DrawGimp(g, p); return true;
            case "9pd9bhglfc7h": DrawInkscape(g, p); return true;
            case "9nblggh4t892": DrawKodi(g, p); return true;
            case "xp89dcgq3k6vld": DrawPowerToys(g, p); return true;
            case "xp8bt8dw290mpq": DrawTeams(g, p); return true;
            case "9nzvdkpmr9rd": DrawFirefox(g, p); return true;
            case "9mx7tgvgqfcl": DrawThunderbird(g, p); return true;
            case "xpdbvss44r0l9h": DrawNotion(g, p); return true;
            case "xpffh613w8v6lv": DrawObs(g, p); return true;
            case "xp8cf6s8g2d5t6": DrawOpera(g, p); return true;
            case "xpdbz4mprknn30": DrawOperaGx(g, p); return true;
            case "9pnrbtzxmb4z": DrawPython(g, p); return true;
            case "9pc3h3v7q9ch": DrawRufus(g, p); return true;
            case "9nblggh4z1sp": DrawShareX(g, p); return true;
            case "9wzdncrdk3wp": DrawSlack(g, p); return true;
            case "9n97zckpd60q": DrawTelegram(g, p); return true;
            case "xp9khm4bk9fz7q": DrawVsCode(g, p); return true;
            case "xpdm1zw6815mqm": DrawVlc(g, p); return true;
            case "xp8m1zjcz99qjw": DrawWpsOffice(g, p); return true;
            case "xp99j3kp4xz4vv": DrawZoom(g, p); return true;

            // Store'a özel 50 vektör ikon
            case "9p94lh3q1cp5": DrawAdobeExpress(g, p); return true;
            case "9p6rc76msmmj": DrawPrimeVideo(g, p); return true;
            case "9nm4t8b9jqz1": DrawAppleTv(g, p); return true;
            case "xp8jk4hzbvf435": DrawAutoDarkMode(g, p); return true;
            case "xp8k17rnmm8mtn": DrawCanva(g, p); return true;
            case "9plm9xgg6vks": DrawChatGpt(g, p); return true;
            case "9pgzkjc81q7j": DrawCinebench(g, p); return true;
            case "9p6k58ths811": DrawClaude(g, p); return true;
            case "9wzdncrfj15t": DrawCrunchyroll(g, p); return true;
            case "xpdnx7g06blh2g": DrawDeepL(g, p); return true;
            case "9nblggh6j7vv": DrawDeezer(g, p); return true;
            case "9nxqxxlfst89": DrawDisneyPlus(g, p); return true;
            case "9nblggh3zbjq": DrawDittoClipboard(g, p); return true;
            case "9wzdncrfhwqt": DrawDrawboardPdf(g, p); return true;
            case "9nblggh516xp": DrawEarTrumpet(g, p); return true;
            case "9wzdncrfj3mb": DrawEvernote(g, p); return true;
            case "9n9kdphv91jt": DrawFlux(g, p); return true;
            case "9wzdncrfj2wl": DrawFacebook(g, p); return true;
            case "xp8jk4tbq03lz4": DrawFxSound(g, p); return true;
            case "9wzdncrdfng7": DrawHotspotShield(g, p); return true;
            case "9pktq5699m62": DrawICloud(g, p); return true;
            case "9nlvzbz2wz28": DrawILovePdf(g, p); return true;
            case "9nblggh5l9xt": DrawInstagram(g, p); return true;
            case "9pjz3btl5pv6": DrawIrfanView(g, p); return true;
            case "9pb2mz1zmb1s": DrawITunes(g, p); return true;
            case "9wzdncrfj4q7": DrawLinkedIn(g, p); return true;
            case "9ntm2qc6qws7": DrawLivelyWallpaper(g, p); return true;
            case "9p1j8s7ccwwt": DrawClipchamp(g, p); return true;
            case "xp9cxngppj97xx": DrawCopilot(g, p); return true;
            case "9nblggh5r558": DrawMicrosoftToDo(g, p); return true;
            case "9n8g7tscl18r": DrawNanaZip(g, p); return true;
            case "9wzdncrfj3tj": DrawNetflix(g, p); return true;
            case "9nrx63209r7b": DrawOutlook(g, p); return true;
            case "9p3cp9g025rm": DrawPdfX(g, p); return true;
            case "9pfhdsf91b9r": DrawPinterest(g, p); return true;
            case "9p15s8pwmq8c": DrawPlanetVpn(g, p); return true;
            case "xp9cdqw6ml4nqn": DrawPlex(g, p); return true;
            case "9mz1snwt0n5d": DrawPowerShell(g, p); return true;
            case "9nv4bs3l1h4s": DrawQuickLook(g, p); return true;
            case "9nblggh4z1jc": DrawSpeedtest(g, p); return true;
            case "9p7knl5rwt25": DrawSysinternalsSuite(g, p); return true;
            case "9nncb5bs59ph": DrawTidal(g, p); return true;
            case "9nh2gph4jzs4": DrawTikTok(g, p); return true;
            case "9mwf2dws5z9n": DrawTodoist(g, p); return true;
            case "9pf4kz2vn4w9": DrawTranslucentTb(g, p); return true;
            case "9nblggh4xxvw": DrawTrello(g, p); return true;
            case "9pljwwsv01lk": DrawTwinkleTray(g, p); return true;
            case "9pdxgncfsczv": DrawUbuntu(g, p); return true;
            case "9nm8n7dq3z5f": DrawWinDynamicDesktop(g, p); return true;
            case "9n0dx20hk701": DrawWindowsTerminal(g, p); return true;
            default: return false;
        }
    }

    // Adobe Express: keskin "Ae" / "Ex" tasarım karesi
    private static void DrawAdobeExpress(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.SoftBrush, 10, 10, 44, 44);
        g.DrawRectangle(p.BrightPen, 10, 10, 44, 44);
        using var pen = new Pen(p.Bright, 3.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLines(pen, [new PointF(28, 21), new PointF(17, 21), new PointF(17, 43), new PointF(28, 43)]);
        g.DrawLine(pen, 17, 32, 26, 32);
        g.DrawLine(p.BrassPen, 34, 24, 47, 43);
        g.DrawLine(p.BrassPen, 47, 24, 34, 43);
    }

    // Amazon Prime Video: oynat çemberi + alt gülümseme oku
    private static void DrawPrimeVideo(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.SoftBrush, 12, 9, 40, 34);
        g.DrawEllipse(p.PrimaryPen, 12, 9, 40, 34);
        PointF[] play = [new(27, 17), new(41, 26), new(27, 35)];
        g.FillPolygon(p.BrightBrush, play);

        using var smile = new Pen(p.Brass, 3.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(smile, 14, 34, 36, 18, 20, 140);
        g.DrawLines(p.BrassPen, [new PointF(44, 45), new PointF(51, 46), new PointF(47, 52)]);
    }

    // Apple TV: ekran çerçevesi + "tv"
    private static void DrawAppleTv(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.SoftBrush, 10, 14, 44, 36);
        g.DrawRectangle(p.BrightPen, 10, 14, 44, 36);
        using var tvPen = new Pen(p.Bright, 3.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(tvPen, 18, 25, 29, 25);
        g.DrawLine(tvPen, 23.5f, 20, 23.5f, 41);
        g.DrawLines(p.BrassPen, [new PointF(34, 25), new PointF(41, 41), new PointF(48, 25)]);
    }

    // Auto Dark Mode: yarı güneş / yarı hilal çemberi
    private static void DrawAutoDarkMode(Graphics g, IconPalette p)
    {
        g.FillPie(p.BrightBrush, 11, 11, 42, 42, 90, 180);
        g.FillPie(p.DarkBrush, 11, 11, 42, 42, -90, 180);
        g.DrawEllipse(p.BrassPen, 11, 11, 42, 42);
        g.FillEllipse(p.BrassBrush, 35, 22, 10, 10);
        g.FillEllipse(p.DarkBrush, 38, 21, 9, 9);
    }

    // Canva: dairesel rozet içinde zarif "C" yayı
    private static void DrawCanva(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.PrimaryBrush, 10, 10, 44, 44);
        g.DrawEllipse(p.BrightPen, 10, 10, 44, 44);
        using var cPen = new Pen(p.Dark, 5.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(cPen, 19, 18, 26, 28, 45, 270);
    }

    // ChatGPT: 6 yapraklı ikonik OpenAI düğümü
    private static void DrawChatGpt(Graphics g, IconPalette p)
    {
        var state = g.Save();
        g.TranslateTransform(32, 32);
        using var petal = new Pen(p.Bright, 3.2f);
        for (int i = 0; i < 6; i++)
        {
            g.DrawArc(petal, -9, -20, 18, 20, 180, 220);
            g.RotateTransform(60f);
        }
        g.FillEllipse(p.BrassBrush, -4.5f, -4.5f, 9, 9);
        g.Restore(state);
    }

    // Cinebench: 3B sahne küpü + hız ibresi
    private static void DrawCinebench(Graphics g, IconPalette p)
    {
        PointF[] hex = [new(32, 10), new(51, 21), new(51, 43), new(32, 54), new(13, 43), new(13, 21)];
        g.FillPolygon(p.SoftBrush, hex);
        g.DrawPolygon(p.BrassPen, hex);
        g.DrawLine(p.PrimaryPen, 32, 10, 32, 32);
        g.DrawLine(p.PrimaryPen, 32, 32, 51, 43);
        g.DrawLine(p.PrimaryPen, 32, 32, 13, 43);
        g.FillEllipse(p.BrightBrush, 27, 27, 10, 10);
    }

    // Claude: 8 ışınlı ikonik yıldız/kıvılcım amblemi
    private static void DrawClaude(Graphics g, IconPalette p)
    {
        var state = g.Save();
        g.TranslateTransform(32, 32);
        using var ray1 = new Pen(p.Bright, 4.0f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var ray2 = new Pen(p.Brass, 3.0f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        for (int i = 0; i < 8; i++)
        {
            g.DrawLine(i % 2 == 0 ? ray1 : ray2, 0, -6, 0, -21);
            g.RotateTransform(45f);
        }
        g.FillEllipse(p.BrightBrush, -4.5f, -4.5f, 9, 9);
        g.Restore(state);
    }

    // Crunchyroll: dış daire + iç hilal göz
    private static void DrawCrunchyroll(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.BrassBrush, 10, 10, 44, 44);
        g.FillEllipse(p.DarkBrush, 19, 17, 28, 28);
        g.FillEllipse(p.BrightBrush, 25, 22, 17, 17);
        g.FillEllipse(p.DarkBrush, 32, 24, 8, 8);
    }

    // DeepL: geometrik ağ düğümlü altıgen/elmas
    private static void DrawDeepL(Graphics g, IconPalette p)
    {
        PointF[] hex = [new(32, 10), new(51, 21), new(51, 43), new(32, 54), new(13, 43), new(13, 21)];
        g.FillPolygon(p.SoftBrush, hex);
        g.DrawPolygon(p.BrightPen, hex);
        g.DrawLine(p.BrassPen, 22, 24, 32, 34);
        g.DrawLine(p.BrassPen, 42, 24, 32, 34);
        g.DrawLine(p.BrightPen, 32, 34, 32, 46);
        g.FillEllipse(p.BrightBrush, 19, 21, 6, 6);
        g.FillEllipse(p.BrightBrush, 39, 21, 6, 6);
        g.FillEllipse(p.BrassBrush, 29, 43, 6, 6);
    }

    // Deezer: ekolayzır / kalp sütunları
    private static void DrawDeezer(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.PrimaryBrush, 11, 38, 9, 12);
        g.FillRectangle(p.BrassBrush, 22, 28, 9, 22);
        g.FillRectangle(p.BrightBrush, 33, 20, 9, 30);
        g.FillRectangle(p.PrimaryBrush, 44, 30, 9, 20);
        g.DrawLine(p.DarkPen, 10, 44, 54, 44);
        g.DrawLine(p.DarkPen, 10, 36, 54, 36);
    }

    // Disney+: yaylı gökkuşağı + "+"
    private static void DrawDisneyPlus(Graphics g, IconPalette p)
    {
        using var arc = new Pen(p.Brass, 3.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(arc, 10, 14, 42, 30, 195, 150);
        using var dPen = new Pen(p.Bright, 4.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(dPen, 18, 28, 18, 48);
        g.DrawArc(dPen, 12, 28, 22, 20, -90, 180);
        g.DrawLine(p.BrassPen, 44, 31, 44, 45);
        g.DrawLine(p.BrassPen, 37, 38, 51, 38);
    }

    // Ditto Clipboard: üst klipsli pano + satırlar
    private static void DrawDittoClipboard(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.SoftBrush, 14, 15, 36, 39);
        g.DrawRectangle(p.BrightPen, 14, 15, 36, 39);
        g.FillRectangle(p.BrassBrush, 23, 10, 18, 9);
        g.DrawLine(p.BrightPen, 21, 29, 43, 29);
        g.DrawLine(p.PrimaryPen, 21, 37, 43, 37);
        g.DrawLine(p.BrassPen, 21, 45, 36, 45);
    }

    // Drawboard PDF: sayfa + çapraz çizim kalemi
    private static void DrawDrawboardPdf(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.SoftBrush, 11, 11, 36, 42);
        g.DrawRectangle(p.PrimaryPen, 11, 11, 36, 42);
        using var penTool = new Pen(p.Bright, 4.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(penTool, 22, 44, 50, 16);
        g.FillPolygon(p.BrassBrush, [new PointF(17, 49), new PointF(21, 40), new PointF(26, 45)]);
    }

    // EarTrumpet: hoparlör + 3 ses dalgası yayı
    private static void DrawEarTrumpet(Graphics g, IconPalette p)
    {
        PointF[] speaker = [new(12, 26), new(22, 26), new(33, 16), new(33, 48), new(22, 38), new(12, 38)];
        g.FillPolygon(p.BrightBrush, speaker);
        g.DrawArc(p.BrassPen, 34, 23, 10, 18, -60, 120);
        g.DrawArc(p.BrightPen, 37, 17, 14, 30, -60, 120);
    }

    // Evernote: katlı köşeli not karesi + fil/not kıvrımı
    private static void DrawEvernote(Graphics g, IconPalette p)
    {
        PointF[] head = [new(14, 14), new(42, 14), new(50, 22), new(50, 44), new(38, 52), new(28, 48), new(28, 38), new(14, 38)];
        g.FillPolygon(p.PrimaryBrush, head);
        g.DrawPolygon(p.BrightPen, head);
        g.FillPolygon(p.BrassBrush, [new PointF(14, 14), new PointF(24, 14), new PointF(14, 24)]);
        g.FillEllipse(p.DarkBrush, 34, 26, 5, 5);
    }

    // f.lux: daire içinde gün batımı ufku
    private static void DrawFlux(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.SoftBrush, 10, 10, 44, 44);
        g.FillEllipse(p.BrassBrush, 20, 16, 24, 24);
        g.FillPie(p.PrimaryBrush, 10, 10, 44, 44, 15, 150);
        g.DrawEllipse(p.BrightPen, 10, 10, 44, 44);
    }

    // Facebook: yuvarlak rozet içinde kalın "f"
    private static void DrawFacebook(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.PrimaryBrush, 10, 10, 44, 44);
        g.DrawEllipse(p.BrightPen, 10, 10, 44, 44);
        using var fPen = new Pen(p.Dark, 5.2f) { StartCap = LineCap.Round, EndCap = LineCap.Square };
        g.DrawLine(fPen, 33, 52, 33, 24);
        g.DrawArc(fPen, 33, 17, 14, 14, 180, 90);
        g.DrawLine(fPen, 25, 34, 42, 34);
    }

    // FxSound: 3 dikey ses sürgüsü / ekolayzır
    private static void DrawFxSound(Graphics g, IconPalette p)
    {
        g.DrawLine(p.PrimaryPen, 19, 13, 19, 51);
        g.DrawLine(p.PrimaryPen, 32, 13, 32, 51);
        g.DrawLine(p.PrimaryPen, 45, 13, 45, 51);
        g.FillEllipse(p.BrightBrush, 14, 21, 10, 10);
        g.FillEllipse(p.BrassBrush, 27, 35, 10, 10);
        g.FillEllipse(p.BrightBrush, 40, 17, 10, 10);
    }

    // Hotspot Shield VPN: klasik kalkan + merkez yıldız/kalkan çekirdeği
    private static void DrawHotspotShield(Graphics g, IconPalette p)
    {
        PointF[] shield = [new(32, 9), new(51, 17), new(48, 38), new(32, 54), new(16, 38), new(13, 17)];
        g.FillPolygon(p.PrimaryBrush, shield);
        g.DrawPolygon(p.BrightPen, shield);
        g.FillEllipse(p.DarkBrush, 23, 22, 18, 18);
        g.FillEllipse(p.BrassBrush, 27, 26, 10, 10);
    }

    // iCloud: tek parça parlak bulut silüeti
    private static void DrawICloud(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.BrightBrush, 11, 27, 20, 19);
        g.FillEllipse(p.BrightBrush, 20, 16, 24, 24);
        g.FillEllipse(p.BrightBrush, 35, 25, 18, 21);
        g.FillRectangle(p.BrightBrush, 19, 34, 26, 12);
        g.DrawLine(p.BrassPen, 17, 46, 47, 46);
    }

    // iLovePDF: kalp + PDF belgesi
    private static void DrawILovePdf(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.BrassBrush, 14, 15, 19, 19);
        g.FillEllipse(p.BrassBrush, 31, 15, 19, 19);
        PointF[] bottom = [new(15, 28), new(49, 28), new(32, 51)];
        g.FillPolygon(p.BrassBrush, bottom);
        g.FillRectangle(p.DarkBrush, 25, 24, 14, 14);
        g.DrawRectangle(p.BrightPen, 25, 24, 14, 14);
    }

    // Instagram: yuvarlak köşeli kamera + objektif + flaş
    private static void DrawInstagram(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.SoftBrush, 11, 11, 42, 42);
        g.DrawRectangle(p.BrightPen, 11, 11, 42, 42);
        g.DrawEllipse(p.BrightPen, 21, 21, 22, 22);
        g.FillEllipse(p.BrassBrush, 27, 27, 10, 10);
        g.FillEllipse(p.BrassBrush, 42, 16, 5, 5);
    }

    // IrfanView64: klasik kedi/göz çerçevesi + fotoğraf karesi
    private static void DrawIrfanView(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.SoftBrush, 11, 14, 42, 36);
        g.DrawRectangle(p.BrassPen, 11, 14, 42, 36);
        g.FillEllipse(p.BrightBrush, 18, 24, 10, 10);
        g.FillEllipse(p.BrightBrush, 36, 24, 10, 10);
        g.FillEllipse(p.DarkBrush, 21, 27, 4, 4);
        g.FillEllipse(p.DarkBrush, 39, 27, 4, 4);
        g.DrawLines(p.BrassPen, [new PointF(26, 40), new PointF(32, 44), new PointF(38, 40)]);
    }

    // iTunes: çember içinde çift müzik notası
    private static void DrawITunes(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.SoftBrush, 10, 10, 44, 44);
        g.DrawEllipse(p.BrightPen, 10, 10, 44, 44);
        g.FillPolygon(p.BrassBrush, [new PointF(26, 20), new PointF(43, 17), new PointF(43, 22), new PointF(26, 25)]);
        g.DrawLine(p.BrightPen, 26, 22, 26, 40);
        g.DrawLine(p.BrightPen, 42, 19, 42, 37);
        g.FillEllipse(p.BrightBrush, 19, 37, 9, 7);
        g.FillEllipse(p.BrightBrush, 35, 34, 9, 7);
    }

    // LinkedIn: kare rozet içinde "in"
    private static void DrawLinkedIn(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.PrimaryBrush, 10, 10, 44, 44);
        g.DrawRectangle(p.BrightPen, 10, 10, 44, 44);
        g.FillEllipse(p.DarkBrush, 17, 17, 6, 6);
        g.FillRectangle(p.DarkBrush, 17.5f, 26, 5, 19);
        using var nPen = new Pen(p.Dark, 4.6f) { StartCap = LineCap.Square, EndCap = LineCap.Square };
        g.DrawLine(nPen, 29, 27, 29, 44);
        g.DrawArc(nPen, 29, 26, 15, 14, 180, 180);
        g.DrawLine(nPen, 44, 33, 44, 44);
    }

    // Lively Wallpaper: çerçeve + hareketli dalga/dağ
    private static void DrawLivelyWallpaper(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.SoftBrush, 10, 13, 44, 38);
        g.DrawRectangle(p.BrightPen, 10, 13, 44, 38);
        g.FillPolygon(p.PrimaryBrush, [new PointF(12, 49), new PointF(24, 29), new PointF(35, 40), new PointF(44, 26), new PointF(52, 49)]);
        g.FillEllipse(p.BrassBrush, 16, 18, 9, 9);
    }

    // Microsoft Clipchamp: katmanlı video şeritleri
    private static void DrawClipchamp(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.PrimaryBrush, 11, 14, 42, 11);
        g.FillRectangle(p.BrassBrush, 11, 27, 42, 11);
        g.FillRectangle(p.BrightBrush, 11, 40, 42, 11);
        PointF[] play = [new(27, 22), new(41, 32), new(27, 42)];
        g.FillPolygon(p.DarkBrush, play);
    }

    // Microsoft Copilot: iki katlanarak sarılan yapay zekâ şeridi
    private static void DrawCopilot(Graphics g, IconPalette p)
    {
        using var ribbon1 = new Pen(p.Bright, 6.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var ribbon2 = new Pen(p.Brass, 6.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(ribbon1, 12, 13, 24, 36, 120, 210);
        g.DrawArc(ribbon2, 28, 15, 24, 36, -60, 210);
        g.FillEllipse(p.BrightBrush, 27, 27, 10, 10);
    }

    // Microsoft To Do: kalın onay tiki
    private static void DrawMicrosoftToDo(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.SoftBrush, 10, 10, 44, 44);
        g.DrawEllipse(p.PrimaryPen, 10, 10, 44, 44);
        using var checkPen = new Pen(p.Bright, 5.4f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLines(checkPen, [new PointF(18, 33), new PointF(28, 43), new PointF(47, 21)]);
    }

    // NanaZip: modern arşiv kutusu + fermuar şeridi
    private static void DrawNanaZip(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.SoftBrush, 12, 11, 40, 42);
        g.DrawRectangle(p.BrightPen, 12, 11, 40, 42);
        g.FillRectangle(p.BrassBrush, 28, 11, 8, 22);
        g.FillRectangle(p.BrightBrush, 25, 33, 14, 12);
        g.FillRectangle(p.DarkBrush, 29, 36, 6, 6);
    }

    // Netflix: kalın "N" şeridi
    private static void DrawNetflix(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.PrimaryBrush, 16, 11, 8, 42);
        g.FillRectangle(p.PrimaryBrush, 40, 11, 8, 42);
        PointF[] diag = [new(16, 11), new(24, 11), new(48, 53), new(40, 53)];
        g.FillPolygon(p.BrightBrush, diag);
    }

    // Outlook for Windows: zarf + sol "O" rozeti
    private static void DrawOutlook(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.SoftBrush, 21, 14, 32, 36);
        g.DrawRectangle(p.PrimaryPen, 21, 14, 32, 36);
        g.DrawLines(p.BrassPen, [new PointF(21, 18), new PointF(37, 32), new PointF(53, 18)]);

        g.FillRectangle(p.BrightBrush, 10, 20, 22, 24);
        g.DrawEllipse(p.DarkPen, 15, 25, 12, 14);
    }

    // PDF X: belge + büyük "X"
    private static void DrawPdfX(Graphics g, IconPalette p)
    {
        PointF[] doc = [new(13, 10), new(40, 10), new(51, 21), new(51, 54), new(13, 54)];
        g.FillPolygon(p.SoftBrush, doc);
        g.DrawPolygon(p.BrassPen, doc);
        using var xPen = new Pen(p.Bright, 4.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(xPen, 22, 26, 42, 46);
        g.DrawLine(xPen, 42, 26, 22, 46);
    }

    // Pinterest: daire içinde kalın "P" iğnesi
    private static void DrawPinterest(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.PrimaryBrush, 10, 10, 44, 44);
        g.DrawEllipse(p.BrightPen, 10, 10, 44, 44);
        using var pPen = new Pen(p.Dark, 4.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(pPen, 25, 48, 29, 20);
        g.DrawArc(pPen, 22, 18, 20, 18, -110, 230);
    }

    // Planet VPN: halkalı gezegen silüeti
    private static void DrawPlanetVpn(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.PrimaryBrush, 18, 18, 28, 28);
        g.DrawEllipse(p.BrightPen, 18, 18, 28, 28);
        var state = g.Save();
        g.TranslateTransform(32, 32);
        g.RotateTransform(-24f);
        g.DrawEllipse(p.BrassPen, -24, -8, 48, 16);
        g.Restore(state);
    }

    // Plex: kalın sağa ok ">"
    private static void DrawPlex(Graphics g, IconPalette p)
    {
        PointF[] chevron = [new(18, 12), new(32, 12), new(48, 32), new(32, 52), new(18, 52), new(34, 32)];
        g.FillPolygon(p.BrassBrush, chevron);
        g.DrawPolygon(p.BrightPen, chevron);
    }

    // PowerShell: eğik terminal penceresi + ">_"
    private static void DrawPowerShell(Graphics g, IconPalette p)
    {
        PointF[] box = [new(15, 13), new(54, 13), new(49, 51), new(10, 51)];
        g.FillPolygon(p.SoftBrush, box);
        g.DrawPolygon(p.BrightPen, box);
        using var prompt = new Pen(p.Bright, 4.2f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLines(prompt, [new PointF(21, 22), new PointF(33, 32), new PointF(19, 42)]);
        g.DrawLine(p.BrassPen, 33, 42, 44, 42);
    }

    // QuickLook: göz + mercek önizleme
    private static void DrawQuickLook(Graphics g, IconPalette p)
    {
        g.DrawArc(p.BrightPen, 10, 16, 44, 32, 200, 140);
        g.DrawArc(p.BrightPen, 10, 16, 44, 32, 20, 140);
        g.FillEllipse(p.BrassBrush, 23, 23, 18, 18);
        g.FillEllipse(p.DarkBrush, 28, 28, 8, 8);
    }

    // Speedtest by Ookla: hız kadranı + sağa eğik ibre
    private static void DrawSpeedtest(Graphics g, IconPalette p)
    {
        using var arc = new Pen(p.Primary, 4.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(arc, 11, 13, 42, 42, 145, 250);
        g.DrawLine(p.BrightPen, 32, 36, 46, 22);
        g.FillEllipse(p.BrassBrush, 28, 32, 8, 8);
    }

    // Sysinternals Suite: araç kutusu + dişli/yonga
    private static void DrawSysinternalsSuite(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.SoftBrush, 10, 20, 44, 32);
        g.DrawRectangle(p.BrightPen, 10, 20, 44, 32);
        g.DrawRectangle(p.BrassPen, 23, 12, 18, 8);
        g.DrawLine(p.BrassPen, 10, 32, 54, 32);
        g.FillRectangle(p.BrightBrush, 28, 29, 8, 7);
    }

    // TIDAL: 4 küçük elmas "T" dizilimi
    private static void DrawTidal(Graphics g, IconPalette p)
    {
        DrawSmallDiamond(g, p.BrightBrush, 18, 24, 7.5f);
        DrawSmallDiamond(g, p.BrightBrush, 32, 24, 7.5f);
        DrawSmallDiamond(g, p.BrightBrush, 46, 24, 7.5f);
        DrawSmallDiamond(g, p.BrassBrush, 32, 38, 7.5f);
    }

    private static void DrawSmallDiamond(Graphics g, Brush brush, float cx, float cy, float r)
    {
        g.FillPolygon(brush, [new PointF(cx, cy - r), new PointF(cx + r, cy), new PointF(cx, cy + r), new PointF(cx - r, cy)]);
    }

    // TikTok: ikonik çift tonlu sekizlik nota
    private static void DrawTikTok(Graphics g, IconPalette p)
    {
        using var stem = new Pen(p.Bright, 5.0f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(stem, 35, 14, 35, 42);
        g.DrawArc(p.BrassPen, 35, 14, 15, 15, 90, 90);
        g.DrawArc(stem, 18, 32, 17, 17, 0, 270);
    }

    // Todoist: 3 paralel onay çizgisi
    private static void DrawTodoist(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.SoftBrush, 10, 10, 44, 44);
        g.DrawRectangle(p.PrimaryPen, 10, 10, 44, 44);
        g.DrawLines(p.BrightPen, [new PointF(14, 24), new PointF(26, 30), new PointF(46, 18)]);
        g.DrawLines(p.BrassPen, [new PointF(14, 34), new PointF(26, 40), new PointF(46, 28)]);
        g.DrawLines(p.PrimaryPen, [new PointF(14, 44), new PointF(26, 50), new PointF(46, 38)]);
    }

    // TranslucentTB: pencere + alt saydam görev çubuğu
    private static void DrawTranslucentTb(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.SoftBrush, 10, 12, 44, 40);
        g.DrawRectangle(p.PrimaryPen, 10, 12, 44, 40);
        g.FillRectangle(p.BrightBrush, 10, 41, 44, 11);
        g.FillRectangle(p.DarkBrush, 15, 44, 5, 5);
        g.FillRectangle(p.DarkBrush, 24, 44, 5, 5);
        g.FillRectangle(p.DarkBrush, 33, 44, 5, 5);
    }

    // Trello: iki dikey Kanban kolonu
    private static void DrawTrello(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.SoftBrush, 10, 10, 44, 44);
        g.DrawRectangle(p.PrimaryPen, 10, 10, 44, 44);
        g.FillRectangle(p.BrightBrush, 16, 16, 13, 30);
        g.FillRectangle(p.BrassBrush, 35, 16, 13, 20);
    }

    // Twinkle Tray: parlaklık güneşi + ışınlar
    private static void DrawTwinkleTray(Graphics g, IconPalette p)
    {
        g.FillEllipse(p.BrassBrush, 22, 22, 20, 20);
        g.DrawEllipse(p.BrightPen, 22, 22, 20, 20);
        var state = g.Save();
        g.TranslateTransform(32, 32);
        for (int i = 0; i < 8; i++)
        {
            g.DrawLine(p.BrightPen, 0, -15, 0, -21);
            g.RotateTransform(45f);
        }
        g.Restore(state);
    }

    // Ubuntu: 3 düğümlü dostluk halkası
    private static void DrawUbuntu(Graphics g, IconPalette p)
    {
        using var ring = new Pen(p.Brass, 4.2f);
        g.DrawEllipse(ring, 16, 16, 32, 32);
        g.FillEllipse(p.BrightBrush, 43, 27, 10, 10);
        g.FillEllipse(p.BrightBrush, 17, 12, 10, 10);
        g.FillEllipse(p.BrightBrush, 17, 42, 10, 10);
    }

    // WinDynamicDesktop: ekran içinde güneş/ay geçişi
    private static void DrawWinDynamicDesktop(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.SoftBrush, 10, 13, 44, 32);
        g.DrawRectangle(p.BrightPen, 10, 13, 44, 32);
        g.FillRectangle(p.BrassBrush, 24, 46, 16, 5);
        g.FillEllipse(p.BrassBrush, 17, 20, 12, 12);
        g.FillEllipse(p.BrightBrush, 36, 20, 12, 12);
        g.FillEllipse(p.DarkBrush, 40, 19, 10, 10);
    }

    // Windows Terminal: çerçeveli ">_" terminal penceresi
    private static void DrawWindowsTerminal(Graphics g, IconPalette p)
    {
        g.FillRectangle(p.SoftBrush, 10, 12, 44, 40);
        g.DrawRectangle(p.BrightPen, 10, 12, 44, 40);
        g.FillRectangle(p.BrassBrush, 10, 12, 44, 8);
        using var prompt = new Pen(p.Bright, 4.0f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLines(prompt, [new PointF(17, 26), new PointF(28, 34), new PointF(17, 42)]);
        g.DrawLine(p.BrassPen, 32, 42, 46, 42);
    }
}
