using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Services;

namespace DynamicIsland.Views;

public sealed partial class NativeWallpaperCanvas
{
    private static readonly Brush DeckDark = Freeze(new LinearGradientBrush(Color.FromRgb(42, 44, 51), Color.FromRgb(18, 19, 23), 45));
    private static readonly Brush CavityDark = Freeze(new SolidColorBrush(Color.FromRgb(11, 12, 16)));
    private static readonly Brush TapeBrown = Freeze(new SolidColorBrush(Color.FromRgb(44, 31, 26)));
    private static readonly Brush PaperCream = Freeze(new LinearGradientBrush(Color.FromRgb(243, 239, 230), Color.FromRgb(229, 223, 211), 90));
    private static readonly Brush InkDark = Freeze(new SolidColorBrush(Color.FromRgb(20, 20, 24)));
    private static readonly Brush InkMuted = Freeze(new SolidColorBrush(Color.FromArgb(160, 20, 20, 24)));
    private static readonly Brush MetalSilver = Freeze(new LinearGradientBrush(Color.FromRgb(186, 190, 200), Color.FromRgb(58, 61, 70), 45));
    private static readonly Brush BrassGold = Freeze(new LinearGradientBrush(Color.FromRgb(231, 198, 135), Color.FromRgb(106, 78, 34), 45));
    private static readonly Brush VinylBlack = Freeze(new SolidColorBrush(Color.FromRgb(16, 17, 20)));
    private static readonly Pen GroovePen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)), 0.8));
    private static readonly Pen TapeRibbonPen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(64, 43, 34)), 3.2));

    // ==================== 8. VINYL TURNTABLE ====================

    private void DrawVinyl(DrawingContext dc, double w, double h, WallpaperState s, double pos, double pct, Brush accent)
    {
        double deckW = Clamp(w * 0.38, 430, 560);
        double deckH = deckW * 0.78;
        double sleeveSz = deckH * 0.86;
        double totalW = deckW + sleeveSz * 0.56;
        double baseX = (w - totalW) / 2;
        double deckX = baseX + sleeveSz * 0.56;
        double deckY = (h - deckH) / 2 - 10;

        // Tilted album sleeve behind left side
        double slX = baseX, slY = deckY + (deckH - sleeveSz) / 2 + 6;
        dc.PushTransform(new RotateTransform(-6, slX + sleeveSz / 2, slY + sleeveSz / 2));
        DrawCoverRect(dc, s.Cover, new Rect(slX, slY, sleeveSz, sleeveSz), 8);
        var scrim = new LinearGradientBrush(Color.FromArgb(160, 0, 0, 0), Colors.Transparent, 90); scrim.Freeze();
        dc.DrawRoundedRectangle(scrim, null, new Rect(slX, slY, sleeveSz, sleeveSz * 0.38), 8, 8);
        DrawTextLeft(dc, s.Artist.ToUpperInvariant(), FontUiBold, 10, White65, slX + 14, slY + 12, sleeveSz - 28);
        DrawTextLeft(dc, string.IsNullOrEmpty(s.Title) ? s.EmptyTitle : s.Title, FontUiBold, 17, White, slX + 14, slY + 28, sleeveSz - 28);
        dc.Pop();

        // Turntable plinth
        var deckRect = new Rect(deckX, deckY, deckW, deckH);
        dc.DrawRoundedRectangle(DeckDark, Border16, deckRect, 14, 14);

        // Platter & strobe ring
        double platterR = deckH * 0.42;
        var pCenter = new Point(deckX + deckW * 0.41, deckY + deckH * 0.50);
        var strobePen = new Pen(new SolidColorBrush(Color.FromRgb(156, 163, 175)), 3.2) { DashStyle = new DashStyle([1.6, 2.2], 0) };
        strobePen.Freeze();
        dc.DrawEllipse(CavityDark, strobePen, pCenter, platterR, platterR);

        // Spinning grooved vinyl disc
        DrawSpinningVinylDisc(dc, pCenter, platterR * 0.94, s.Cover, _vinylAngle);

        // Tonearm assembly
        var pivot = new Point(deckX + deckW * 0.82, deckY + deckH * 0.24);
        dc.DrawEllipse(MetalSilver, Border16, pivot, 22, 22);
        dc.DrawEllipse(CavityDark, Border10, pivot, 12, 12);

        dc.PushTransform(new RotateTransform(_armAngle, pivot.X, pivot.Y));
        double armLen = deckH * 0.56;
        dc.DrawRoundedRectangle(MetalSilver, null, new Rect(pivot.X - 6, pivot.Y - 26, 12, 18), 3, 3); // counterweight
        dc.DrawLine(Freeze(new Pen(MetalSilver, 4.2)), new Point(pivot.X, pivot.Y), new Point(pivot.X, pivot.Y + armLen));
        dc.DrawRoundedRectangle(Freeze(new SolidColorBrush(Color.FromRgb(30, 31, 36))), Border16, new Rect(pivot.X - 6, pivot.Y + armLen - 4, 12, 22), 2, 2);
        dc.DrawEllipse(accent, null, new Point(pivot.X, pivot.Y + armLen + 14), 2.5, 2.5);
        dc.Pop();

        // Power LED & RPM buttons (bottom-left)
        dc.DrawEllipse(s.Playing ? accent : White28, null, new Point(deckX + 24, deckY + deckH - 46), 4.5, 4.5);
        dc.DrawRoundedRectangle(CavityDark, Border10, new Rect(deckX + 16, deckY + deckH - 32, 34, 18), 3, 3);
        dc.DrawRoundedRectangle(CavityDark, Border10, new Rect(deckX + 56, deckY + deckH - 32, 24, 18), 3, 3);
        DrawTextCentered(dc, "33", FontMonoBold, 8.5, s.Playing ? White : White50, deckX + 68, deckY + deckH - 28, 22);

        // Pitch fader (right)
        double fx = deckX + deckW * 0.89, fy = deckY + deckH * 0.54, fh = deckH * 0.34;
        dc.DrawRoundedRectangle(CavityDark, Border10, new Rect(fx - 3, fy, 6, fh), 3, 3);
        double knobY = fy + 6 + pct * (fh - 20);
        dc.DrawRoundedRectangle(MetalSilver, Border10, new Rect(fx - 10, knobY, 20, 10), 2, 2);

        DrawTextCentered(dc, $"{Fmt(pos)} / {Fmt(s.DurSec)}", FontMono, 12, White40, w / 2, deckY + deckH + 22, 240);
    }

    // ==================== 9. SLEEVE ====================

    private void DrawSleeve(DrawingContext dc, double w, double h, WallpaperState s, double pos, double pct)
    {
        double covSz = Clamp(w * 0.25, 260, 370);
        double totalW = covSz * 1.44;
        double x0 = (w - totalW) / 2;
        double y0 = (h - (covSz + 115)) / 2;

        // Half-exposed spinning vinyl peeking right
        var discCenter = new Point(x0 + covSz * 0.96, y0 + covSz / 2);
        DrawSpinningVinylDisc(dc, discCenter, covSz * 0.47, s.Cover, _vinylAngle);

        // Crisp square sleeve on top
        DrawCoverRect(dc, s.Cover, new Rect(x0, y0, covSz, covSz), 8);
        string title = string.IsNullOrEmpty(s.Title) ? s.EmptyTitle : s.Title;

        // Clean Sleeve footer
        double fy = y0 + covSz + 26;
        DrawTextLeft(dc, title, FontUiBold, Clamp(w * 0.020, 22, 30), White, x0, fy, totalW);
        DrawTextLeft(dc, s.Artist, FontUi, 14.5, White50, x0, fy + 34, totalW);
        DrawProgressBar(dc, new Rect(x0, fy + 64, totalW, 3), pct, White16, White);
        DrawTimesRow(dc, x0, fy + 74, totalW, Fmt(pos), "-" + Fmt(Math.Max(0, s.DurSec - pos)), White40);
    }

    // ==================== 10. CASSETTE PRECISION STUDIO ====================

    private void DrawCassette(DrawingContext dc, double w, double h, WallpaperState s, double pos, double pct, Brush accent)
    {
        double casW = Clamp(w * 0.40, 460, 590);
        double casH = casW * (405.0 / 640.0);
        double jcW = casW * 0.40;
        double jcH = casH * 0.96;
        double totalW = casW + jcW * 0.65;
        double baseX = (w - totalW) / 2;
        double casX = baseX + jcW * 0.65;
        double casY = (h - (casH + 125)) / 2;

        // 1. Tilted crystal J-Card case peeking left
        double jcX = baseX, jcY = casY + 12;
        dc.PushTransform(new RotateTransform(-7, jcX + jcW / 2, jcY + jcH / 2));
        dc.DrawRoundedRectangle(CavityDark, Border16, new Rect(jcX, jcY, jcW, jcH), 8, 8);
        dc.DrawRectangle(Freeze(new SolidColorBrush(Color.FromRgb(24, 26, 32))), Border10, new Rect(jcX + 1, jcY + 1, 22, jcH - 2));
        DrawCoverRect(dc, s.Cover, new Rect(jcX + 23, jcY + 2, jcW - 25, jcH - 4), 6);
        var gloss = new LinearGradientBrush(Color.FromArgb(40, 255, 255, 255), Colors.Transparent, 45); gloss.Freeze();
        dc.DrawRoundedRectangle(gloss, null, new Rect(jcX + 23, jcY + 2, jcW - 25, jcH * 0.45), 6, 6);
        dc.Pop();

        // 2. Hero Smoked Translucent Audiophile Cassette (640x405 coordinate space scaled crisply)
        double sc = casW / 640.0;
        dc.PushTransform(new TranslateTransform(casX, casY));
        dc.PushTransform(new ScaleTransform(sc, sc));

        // Outer shell & molded inner wall
        dc.DrawRoundedRectangle(DeckDark, Freeze(new Pen(White16, 2)), new Rect(2, 2, 636, 401), 22, 22);
        dc.DrawRoundedRectangle(CavityDark, null, new Rect(48, 2, 38, 8), 2, 2);
        dc.DrawRoundedRectangle(CavityDark, null, new Rect(554, 2, 38, 8), 2, 2);
        dc.DrawRoundedRectangle(CavityDark, Border10, new Rect(18, 16, 604, 373), 14, 14);

        // Physical left/right tape pack radii (left shrinks 82->42, right grows 42->82)
        double rL = 82 - pct * 40;
        double rR = 42 + pct * 40;

        // Visible magnetic tape ribbon path around brass guide rollers
        double lx = 204 - rL * 0.92, rx = 436 + rR * 0.92;
        var tapeGeo = new StreamGeometry();
        using (var g = tapeGeo.Open())
        {
            g.BeginFigure(new Point(lx, 222), false, false);
            g.PolyLineTo([new Point(96, 354), new Point(146, 376), new Point(494, 376), new Point(544, 354), new Point(rx, 222)], true, true);
        }
        tapeGeo.Freeze();
        dc.DrawGeometry(null, TapeRibbonPen, tapeGeo);

        // Faint outer tape packs through smoked body
        dc.PushOpacity(0.42);
        dc.DrawEllipse(TapeBrown, null, new Point(204, 209), rL, rL);
        dc.DrawEllipse(TapeBrown, null, new Point(436, 209), rR, rR);
        dc.Pop();

        // Machined brass guide rollers
        foreach (double rxPos in new[] { 96.0, 544.0 })
        {
            var pt = new Point(rxPos, 352);
            dc.DrawEllipse(Freeze(new SolidColorBrush(Color.FromRgb(24, 25, 30))), Border16, pt, 14, 14);
            dc.DrawEllipse(BrassGold, null, pt, 8.5, 8.5);
            dc.DrawEllipse(CavityDark, null, pt, 3, 3);
        }

        // Editorial Brushed Upper Label
        dc.DrawRoundedRectangle(PaperCream, null, new Rect(44, 34, 552, 104), 9, 9);
        dc.PushClip(new RectangleGeometry(new Rect(44, 34, 552, 104), 9, 9));
        dc.DrawRectangle(accent, null, new Rect(44, 34, 552, 32));
        dc.Pop();
        DrawTextLeft(dc, "SIDE A  ·  TYPE IV METAL  ·  C-90", FontMonoBold, 11.5, White, 60, 43, 400);
        DrawTextRight(dc, Fmt(s.DurSec), FontMonoBold, 11.5, White, 580, 43);

        string lblTitle = string.IsNullOrEmpty(s.Title) ? s.EmptyTitle : s.Title;
        dc.DrawLine(Freeze(new Pen(Freeze(new SolidColorBrush(Color.FromArgb(40, 20, 20, 24))), 1)), new Point(60, 101), new Point(580, 101));
        DrawTextLeft(dc, lblTitle, FontUiBold, 19, InkDark, 60, 74, 515);
        DrawTextLeft(dc, s.Artist, FontMonoBold, 12, InkMuted, 60, 107, 360);
        DrawTextRight(dc, "BIAS 70µs · NR", FontMonoBold, 10, InkMuted, 580, 109);

        // Panoramic Smoked Viewing Window
        var winRect = new Rect(74, 148, 492, 122);
        dc.DrawRoundedRectangle(CavityDark, Freeze(new Pen(White16, 1.5)), new Rect(70, 144, 500, 130), 19, 19);
        dc.PushClip(new RectangleGeometry(winRect, 16, 16));
        dc.DrawRectangle(Freeze(new SolidColorBrush(Color.FromRgb(13, 14, 18))), null, winRect);
        dc.DrawRectangle(Freeze(new SolidColorBrush(Color.FromRgb(25, 19, 17))), null, new Rect(204, 187, 232, 44));

        // Full-contrast tape packs & spinning 6-tooth hubs inside window
        dc.DrawEllipse(TapeBrown, Freeze(new Pen(CavityDark, 2)), new Point(204, 209), rL, rL);
        dc.DrawEllipse(null, GroovePen, new Point(204, 209), Math.Max(36, rL - 14), Math.Max(36, rL - 14));
        dc.DrawEllipse(TapeBrown, Freeze(new Pen(CavityDark, 2)), new Point(436, 209), rR, rR);
        dc.DrawEllipse(null, GroovePen, new Point(436, 209), Math.Max(36, rR - 14), Math.Max(36, rR - 14));

        DrawCassetteHub(dc, new Point(204, 209), _reelAngleL);
        DrawCassetteHub(dc, new Point(436, 209), _reelAngleR);

        // Gauge marks & tape counter
        DrawTextCentered(dc, "100 · 50 · 0", FontMonoBold, 9, White40, 320, 162, 140);
        DrawTextCentered(dc, $"{(int)Math.Floor(pos) % 10000:D4}", FontMonoBold, 11, White50, 320, 248, 120);
        dc.Pop();

        // Bottom Trapezoidal Head Bridge
        var bridge = new StreamGeometry();
        using (var g = bridge.Open())
        {
            g.BeginFigure(new Point(118, 403), true, true);
            g.PolyLineTo([new Point(148, 304), new Point(492, 304), new Point(522, 403)], true, true);
        }
        bridge.Freeze();
        dc.DrawGeometry(Freeze(new SolidColorBrush(Color.FromRgb(24, 25, 30))), Border16, bridge);
        dc.DrawEllipse(CavityDark, Border16, new Point(192, 364), 11, 11);
        dc.DrawEllipse(CavityDark, Border16, new Point(448, 364), 11, 11);
        dc.DrawRoundedRectangle(CavityDark, Border10, new Rect(284, 354, 72, 49), 4, 4);
        dc.DrawRectangle(TapeBrown, null, new Rect(286, 376, 68, 7));
        dc.DrawRoundedRectangle(BrassGold, null, new Rect(303, 366, 34, 4), 1, 1);
        dc.DrawRoundedRectangle(PaperCream, null, new Rect(311, 369, 18, 7), 1, 1);

        // 5 Precision Phillips Screws
        foreach (var sp in new[] { new Point(26, 26), new Point(614, 26), new Point(26, 379), new Point(614, 379), new Point(320, 326) })
        {
            dc.DrawEllipse(MetalSilver, Freeze(new Pen(CavityDark, 1)), sp, 6.5, 6.5);
            dc.DrawLine(Freeze(new Pen(CavityDark, 1.3)), new Point(sp.X - 3, sp.Y), new Point(sp.X + 3, sp.Y));
            dc.DrawLine(Freeze(new Pen(CavityDark, 1.3)), new Point(sp.X, sp.Y - 3), new Point(sp.X, sp.Y + 3));
        }

        dc.Pop();
        dc.Pop();

        // 3. Clean Sleeve-Style Footer with Live 32-Segment Stereo Level Strip
        double fy = casY + casH + 26;
        DrawTextLeft(dc, lblTitle, FontUiBold, Clamp(w * 0.018, 20, 26), White, casX, fy, casW - 150);
        DrawTextLeft(dc, s.Artist, FontUi, 14, White50, casX, fy + 30, casW - 150);

        // Status pill
        string pillText = s.Playing ? "PLAYING · SIDE A" : "PAUSED";
        var pillW = 136.0;
        dc.DrawRoundedRectangle(White10, Border10, new Rect(casX + casW - pillW, fy + 6, pillW, 24), 6, 6);
        dc.DrawEllipse(s.Playing ? accent : White40, null, new Point(casX + casW - pillW + 14, fy + 18), 3.5, 3.5);
        DrawTextLeft(dc, pillText, FontMonoBold, 9.5, White65, casX + casW - pillW + 24, fy + 12, pillW - 28);

        // 32-segment live WASAPI audio energy strip
        double meterY = fy + 58;
        int segs = 32;
        double gap = 3, segW = (casW - gap * (segs - 1)) / segs;
        int lit = (int)Math.Round(_casEnergy * segs);
        for (int i = 0; i < segs; i++)
        {
            Brush br = i < lit ? (i >= 22 ? accent : White85) : White10;
            dc.DrawRoundedRectangle(br, null, new Rect(casX + i * (segW + gap), meterY, segW, 6), 1.5, 1.5);
        }

        DrawProgressBar(dc, new Rect(casX, meterY + 16, casW, 3), pct, White16, White);
        DrawTimesRow(dc, casX, meterY + 26, casW, Fmt(pos), "-" + Fmt(Math.Max(0, s.DurSec - pos)), White40);
    }

    private static void DrawCassetteHub(DrawingContext dc, Point center, double angle)
    {
        dc.PushTransform(new RotateTransform(angle, center.X, center.Y));
        dc.DrawEllipse(Freeze(new SolidColorBrush(Color.FromRgb(236, 238, 242))), Freeze(new Pen(Color.FromRgb(34, 36, 42) is var c ? Freeze(new SolidColorBrush(c)) : White, 2)), center, 34, 34);
        dc.DrawEllipse(Freeze(new SolidColorBrush(Color.FromRgb(24, 25, 31))), null, center, 26, 26);
        for (int i = 0; i < 6; i++)
        {
            dc.PushTransform(new RotateTransform(i * 60, center.X, center.Y));
            dc.DrawRoundedRectangle(Freeze(new SolidColorBrush(Color.FromRgb(236, 238, 242))), null, new Rect(center.X - 3, center.Y - 27, 6, 10), 1, 1);
            dc.Pop();
        }
        dc.DrawEllipse(CavityDark, Border16, center, 14, 14);
        dc.Pop();
    }

    // ==================== 11. CD JEWEL CASE ====================

    private void DrawCd(DrawingContext dc, double w, double h, WallpaperState s, double pos, double pct)
    {
        double caseSz = Clamp(w * 0.25, 250, 355);
        double totalW = caseSz * 1.42;
        double x0 = (w - totalW) / 2;
        double y0 = (h - (caseSz + 115)) / 2;

        // Spinning optical CD disc peeking right
        var center = new Point(x0 + caseSz * 0.96, y0 + caseSz / 2);
        double r = caseSz * 0.46;
        dc.PushTransform(new RotateTransform(_vinylAngle, center.X, center.Y));
        var cdBrush = new LinearGradientBrush(Color.FromRgb(215, 224, 238), Color.FromRgb(118, 128, 146), 45);
        cdBrush.GradientStops.Add(new GradientStop(Color.FromRgb(185, 210, 248), 0.35));
        cdBrush.GradientStops.Add(new GradientStop(Color.FromRgb(220, 198, 240), 0.65));
        cdBrush.Freeze();
        dc.DrawEllipse(cdBrush, Border16, center, r, r);
        dc.DrawEllipse(null, Freeze(new Pen(White50, 1.2)), center, r * 0.36, r * 0.36);
        dc.DrawEllipse(CavityDark, Border16, center, r * 0.14, r * 0.14);
        dc.Pop();

        // Jewel case with spine
        dc.DrawRoundedRectangle(Freeze(new SolidColorBrush(Color.FromRgb(24, 25, 30))), Border16, new Rect(x0, y0, caseSz, caseSz), 8, 8);
        dc.DrawRectangle(Freeze(new SolidColorBrush(Color.FromRgb(16, 17, 21))), Border10, new Rect(x0 + 1, y0 + 1, 22, caseSz - 2));
        DrawCoverRect(dc, s.Cover, new Rect(x0 + 24, y0 + 4, caseSz - 28, caseSz - 8), 5);
        var cdGloss = new LinearGradientBrush(Color.FromArgb(46, 255, 255, 255), Colors.Transparent, 35); cdGloss.Freeze();
        dc.DrawRectangle(cdGloss, null, new Rect(x0 + 24, y0 + 4, caseSz - 28, caseSz * 0.42));

        string title = string.IsNullOrEmpty(s.Title) ? s.EmptyTitle : s.Title;
        double fy = y0 + caseSz + 26;
        DrawTextLeft(dc, title, FontUiBold, Clamp(w * 0.020, 22, 30), White, x0, fy, totalW);
        DrawTextLeft(dc, s.Artist, FontUi, 14.5, White50, x0, fy + 34, totalW);
        DrawProgressBar(dc, new Rect(x0, fy + 64, totalW, 3), pct, White16, White);
        DrawTimesRow(dc, x0, fy + 74, totalW, Fmt(pos), "-" + Fmt(Math.Max(0, s.DurSec - pos)), White40);
    }

    // ==================== 12. CLASSIC CLICK-WHEEL PLAYER ====================

    private void DrawClassic(DrawingContext dc, double w, double h, WallpaperState s, double pos, double pct, Brush accent)
    {
        double shellW = Clamp(w * 0.21, 270, 330);
        double shellH = shellW * 1.66;
        double x0 = (w - shellW) / 2, y0 = (h - shellH) / 2;

        dc.DrawRoundedRectangle(DeckDark, Border16, new Rect(x0, y0, shellW, shellH), 28, 28);

        // Screen
        var scr = new Rect(x0 + 18, y0 + 20, shellW - 36, shellH * 0.43);
        dc.DrawRoundedRectangle(CavityDark, Border16, scr, 8, 8);
        DrawTextLeft(dc, s.Playing ? "▶" : "❚❚", FontUiBold, 11, White65, scr.X + 12, scr.Y + 8, 24);
        DrawTextCentered(dc, "Now Playing", FontUiBold, 11, White65, scr.X + scr.Width / 2, scr.Y + 8, 120);
        dc.DrawRoundedRectangle(null, Border16, new Rect(scr.Right - 30, scr.Y + 10, 18, 9), 2, 2);
        dc.DrawRectangle(Freeze(new SolidColorBrush(Color.FromRgb(74, 222, 128))), null, new Rect(scr.Right - 28, scr.Y + 12, 14, 5));
        dc.DrawLine(Border10, new Point(scr.X + 10, scr.Y + 26), new Point(scr.Right - 10, scr.Y + 26));

        double artSz = Math.Min(88, scr.Height * 0.48);
        DrawCoverRect(dc, s.Cover, new Rect(scr.X + 12, scr.Y + 38, artSz, artSz), 6);
        string title = string.IsNullOrEmpty(s.Title) ? s.EmptyTitle : s.Title;
        DrawTextLeft(dc, title, FontUiBold, 14.5, White, scr.X + 24 + artSz, scr.Y + 52, scr.Width - artSz - 34);
        DrawTextLeft(dc, s.Artist, FontUi, 12, White50, scr.X + 24 + artSz, scr.Y + 74, scr.Width - artSz - 34);

        DrawProgressBar(dc, new Rect(scr.X + 12, scr.Bottom - 32, scr.Width - 24, 6), pct, White16, accent);
        DrawTimesRow(dc, scr.X + 12, scr.Bottom - 20, scr.Width - 24, Fmt(pos), "-" + Fmt(Math.Max(0, s.DurSec - pos)), White40);

        // Click Wheel
        double wr = shellW * 0.34;
        var wc = new Point(x0 + shellW / 2, scr.Bottom + (y0 + shellH - scr.Bottom) / 2);
        dc.DrawEllipse(Freeze(new SolidColorBrush(Color.FromRgb(20, 21, 25))), Border10, wc, wr, wr);
        dc.DrawEllipse(DeckDark, Border10, wc, wr * 0.36, wr * 0.36);
        DrawTextCentered(dc, "MENU", FontUiBold, 10, White50, wc.X, wc.Y - wr + 14, 60);
        DrawTextCentered(dc, "►❚❚", FontUiBold, 11, White50, wc.X, wc.Y + wr - 26, 60);
        DrawTextCentered(dc, "◄◄", FontUiBold, 11, White50, wc.X - wr + 20, wc.Y - 7, 30);
        DrawTextCentered(dc, "►►", FontUiBold, 11, White50, wc.X + wr - 20, wc.Y - 7, 30);
    }

    // ==================== 13. SWISS EXHIBITION POSTER ====================

    private void DrawPoster(DrawingContext dc, double w, double h, WallpaperState s, double pos, double pct, Brush accent)
    {
        double cardW = Clamp(w * 0.31, 380, 470);
        double artSz = cardW - 68;
        double cardH = artSz + 266;
        double x0 = (w - cardW) / 2, y0 = (h - cardH) / 2;

        dc.DrawRoundedRectangle(Freeze(new SolidColorBrush(Color.FromRgb(17, 17, 21))), Border16, new Rect(x0, y0, cardW, cardH), 8, 8);
        double ix = x0 + 24, iw = cardW - 48, y = y0 + 18;

        DrawTextLeft(dc, "EDITION 01 // STEREO HI-FI", FontMonoBold, 10, White50, ix, y, iw - 70);
        dc.DrawEllipse(s.Playing ? accent : White28, null, new Point(ix + iw - 42, y + 6), 3.5, 3.5);
        DrawTextRight(dc, Fmt(s.DurSec), FontMonoBold, 10, White50, ix + iw, y);
        y += 22;
        dc.DrawLine(Border10, new Point(ix, y), new Point(ix + iw, y));
        y += 14;

        // Crop marks + crisp square cover
        var artRect = new Rect(ix + 10, y + 10, artSz, artSz);
        DrawCropMarks(dc, new Rect(ix, y, artSz + 20, artSz + 20));
        DrawCoverRect(dc, s.Cover, artRect, 2);
        y += artSz + 32;

        // 4 hex swatches
        double swGap = 8, swW = (iw - swGap * 3) / 4;
        for (int i = 0; i < 4 && i < s.Palette.Length; i++)
        {
            var c = s.Palette[i];
            var br = new SolidColorBrush(c); br.Freeze();
            double sx = ix + i * (swW + swGap);
            dc.DrawRoundedRectangle(br, null, new Rect(sx, y, swW, 13), 2, 2);
            DrawTextLeft(dc, $"#{c.R:X2}{c.G:X2}{c.B:X2}", FontMono, 9.5, White40, sx, y + 17, swW);
        }
        y += 40;
        dc.DrawLine(Border10, new Point(ix, y), new Point(ix + iw, y));
        y += 12;

        string title = string.IsNullOrEmpty(s.Title) ? s.EmptyTitle : s.Title;
        DrawTextLeft(dc, title, FontUiBlack, Clamp(w * 0.020, 22, 30), White, ix, y, iw);
        y += 36;
        dc.DrawRectangle(accent, null, new Rect(ix, y + 7, 22, 2));
        DrawTextLeft(dc, s.Artist.ToUpperInvariant(), FontUiBold, 12, White65, ix + 30, y, iw - 30);
        y += 28;

        // 3-column metadata grid
        dc.DrawLine(Border10, new Point(ix, y), new Point(ix + iw, y));
        double colW = iw / 3;
        DrawTextLeft(dc, "ELAPSED", FontMono, 9, White40, ix, y + 8, colW);
        DrawTextLeft(dc, Fmt(pos), FontMonoBold, 13, White, ix, y + 21, colW);
        dc.DrawLine(Border10, new Point(ix + colW, y + 6), new Point(ix + colW, y + 40));
        DrawTextCentered(dc, "PROGRESS", FontMono, 9, White40, ix + iw / 2, y + 8, colW);
        DrawTextCentered(dc, $"{(int)Math.Round(pct * 100)}%", FontMonoBold, 13, White, ix + iw / 2, y + 21, colW);
        dc.DrawLine(Border10, new Point(ix + colW * 2, y + 6), new Point(ix + colW * 2, y + 40));
        DrawTextRight(dc, "REMAINING", FontMono, 9, White40, ix + iw, y + 8);
        DrawTextRight(dc, "-" + Fmt(Math.Max(0, s.DurSec - pos)), FontMonoBold, 13, White, ix + iw, y + 21);
        y += 46;
        dc.DrawLine(Border10, new Point(ix, y), new Point(ix + iw, y));

        DrawProgressBar(dc, new Rect(ix, y + 10, iw, 2.5), pct, White16, accent);

        // Crisp barcode + archive footer
        double by = y + 22;
        int[] bars = [2, 1, 3, 1, 2, 4, 1, 2, 1, 3, 2, 1, 4, 1, 2, 1, 3, 2, 1, 3];
        double bx = ix;
        for (int i = 0; i < bars.Length; i++)
        {
            dc.DrawRectangle(White65, null, new Rect(bx, by, bars[i], 14));
            bx += bars[i] + 2.5;
        }
        DrawTextRight(dc, "SOLIN AUDIO ARCHIVE", FontMonoBold, 9.5, White40, ix + iw, by + 2);
    }

    private static void DrawCropMarks(DrawingContext dc, Rect r)
    {
        var pen = Freeze(new Pen(White40, 1.5));
        double k = 12;
        dc.DrawLine(pen, new Point(r.Left, r.Top), new Point(r.Left + k, r.Top));
        dc.DrawLine(pen, new Point(r.Left, r.Top), new Point(r.Left, r.Top + k));
        dc.DrawLine(pen, new Point(r.Right, r.Top), new Point(r.Right - k, r.Top));
        dc.DrawLine(pen, new Point(r.Right, r.Top), new Point(r.Right, r.Top + k));
        dc.DrawLine(pen, new Point(r.Left, r.Bottom), new Point(r.Left + k, r.Bottom));
        dc.DrawLine(pen, new Point(r.Left, r.Bottom), new Point(r.Left, r.Bottom - k));
        dc.DrawLine(pen, new Point(r.Right, r.Bottom), new Point(r.Right - k, r.Bottom));
        dc.DrawLine(pen, new Point(r.Right, r.Bottom), new Point(r.Right, r.Bottom - k));
    }

    // ==================== 14. LIVE STUDIO SPECTRUM ====================

    private void DrawSpectrum(DrawingContext dc, double w, double h, WallpaperState s, double pos, double pct, Brush accent)
    {
        double covSz = Clamp(w * 0.16, 175, 235);
        double specW = Math.Min(820, w * 0.84);
        double specH = 185;
        double totalH = covSz + 96 + specH + 58;
        double cx = w / 2, top = (h - totalH) / 2;

        DrawCoverRect(dc, s.Cover, new Rect(cx - covSz / 2, top, covSz, covSz), 16);
        string title = string.IsNullOrEmpty(s.Title) ? s.EmptyTitle : s.Title;
        DrawTextCentered(dc, title, FontUiBold, Clamp(w * 0.020, 22, 30), White, cx, top + covSz + 20, 720);
        DrawTextCentered(dc, s.Artist, FontUi, 15, White65, cx, top + covSz + 56, 720);

        double sx = cx - specW / 2, sy = top + covSz + 96;
        const int count = 48;
        double gap = Math.Max(2, Math.Round(specW * 0.0075));
        double barW = Math.Max(3, Math.Floor((specW - gap * (count - 1)) / count));
        double usedW = barW * count + gap * (count - 1);
        double startX = cx - usedW / 2;

        // Baseline
        dc.DrawRectangle(White16, null, new Rect(startX, sy + specH - 1, usedW, 1));

        double segStep = 7.5, segH = 5.0, capH = 3.5;
        for (int i = 0; i < count; i++)
        {
            double x = startX + i * (barW + gap);
            double barPx = _specSmooth[i] * (specH - 6);
            if (barPx >= 2)
            {
                for (double yOff = 2; yOff < barPx; yOff += segStep)
                {
                    double y = sy + specH - 2 - yOff - segH;
                    if (y < sy) break;
                    double frac = yOff / (specH - 6);
                    Brush br = frac > 0.56 ? accent : (frac > 0.22 ? White : White65);
                    dc.DrawRectangle(br, null, new Rect(x, y, barW, Math.Min(segH, barPx - yOff + 2)));
                }
            }
            if (_specPeaks[i] > 0.04f)
            {
                double py = Math.Max(sy, sy + specH - 2 - _specPeaks[i] * (specH - 6) - capH - 3);
                dc.DrawRectangle(White, null, new Rect(x, py, barW, capH));
            }
        }

        // Hz axis labels
        string[] hzs = ["30Hz", "120Hz", "500Hz", "2kHz", "8kHz", "16kHz"];
        for (int i = 0; i < hzs.Length; i++)
        {
            double hx = startX + usedW * i / (hzs.Length - 1);
            if (i == 0) DrawTextLeft(dc, hzs[i], FontMono, 9.5, White28, hx, sy + specH + 8, 60);
            else if (i == hzs.Length - 1) DrawTextRight(dc, hzs[i], FontMono, 9.5, White28, hx, sy + specH + 8);
            else DrawTextCentered(dc, hzs[i], FontMono, 9.5, White28, hx, sy + specH + 8, 60);
        }

        DrawProgressBar(dc, new Rect(startX, sy + specH + 28, usedW, 2.5), pct, White16, accent);
        DrawTimesRow(dc, startX, sy + specH + 38, usedW, Fmt(pos), Fmt(s.DurSec), White40);
    }

    private static void DrawSpinningVinylDisc(DrawingContext dc, Point center, double r, BitmapSource? cover, double angle)
    {
        dc.PushTransform(new RotateTransform(angle, center.X, center.Y));
        dc.DrawEllipse(VinylBlack, Border10, center, r, r);
        for (double f = 0.92; f >= 0.42; f -= 0.07)
            dc.DrawEllipse(null, GroovePen, center, r * f, r * f);

        double lr = r * 0.34;
        dc.PushClip(new EllipseGeometry(center, lr, lr));
        dc.DrawEllipse(CardBg, null, center, lr, lr);
        if (cover != null) dc.DrawImage(cover, new Rect(center.X - lr, center.Y - lr, lr * 2, lr * 2));
        dc.Pop();
        dc.DrawEllipse(null, Border16, center, lr, lr);
        dc.DrawEllipse(MetalSilver, null, center, Math.Max(3, r * 0.03), Math.Max(3, r * 0.03));
        dc.Pop();
    }
}
