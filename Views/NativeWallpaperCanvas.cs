using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicIsland.Services;

namespace DynamicIsland.Views;

/// <summary>
/// Hardware-accelerated 100% native WPF / Direct2D renderer for all 14 Solin desktop wallpaper modes.
/// Zero WebView2, zero HTML/JS, zero blur, zero Base64/JSON IPC overhead.
/// </summary>
public sealed partial class NativeWallpaperCanvas : FrameworkElement
{
    private static readonly Typeface FontUi = new(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.Regular, FontStretches.Normal);
    private static readonly Typeface FontUiSemi = new(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Typeface FontUiBold = new(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    private static readonly Typeface FontUiBlack = new(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.Black, FontStretches.Normal);
    private static readonly Typeface FontUiItalicBold = new(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Italic, FontWeights.Bold, FontStretches.Normal);
    private static readonly Typeface FontMono = new(new FontFamily("Cascadia Mono, Consolas, Courier New"), FontStyles.Normal, FontWeights.Regular, FontStretches.Normal);
    private static readonly Typeface FontMonoBold = new(new FontFamily("Cascadia Mono, Consolas, Courier New"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    private static readonly Brush White = Brushes.White;
    private static readonly Brush White85 = Freeze(new SolidColorBrush(Color.FromArgb(217, 255, 255, 255)));
    private static readonly Brush White65 = Freeze(new SolidColorBrush(Color.FromArgb(166, 255, 255, 255)));
    private static readonly Brush White50 = Freeze(new SolidColorBrush(Color.FromArgb(128, 255, 255, 255)));
    private static readonly Brush White40 = Freeze(new SolidColorBrush(Color.FromArgb(102, 255, 255, 255)));
    private static readonly Brush White28 = Freeze(new SolidColorBrush(Color.FromArgb(72, 255, 255, 255)));
    private static readonly Brush White16 = Freeze(new SolidColorBrush(Color.FromArgb(41, 255, 255, 255)));
    private static readonly Brush White10 = Freeze(new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)));
    private static readonly Brush CardBg = Freeze(new SolidColorBrush(Color.FromRgb(20, 20, 24)));
    private static readonly Pen Border10 = Freeze(new Pen(White10, 1));
    private static readonly Pen Border16 = Freeze(new Pen(White16, 1));

    private readonly Stopwatch _sw = Stopwatch.StartNew();
    private double _lastRenderSec;
    private double _clockBasePos;
    private double _clockBaseNow;

    private WallpaperState? _state;
    private double _dpi = 1.0;

    // Smooth animation state
    private double _scrollY;
    private double _targetScrollY;
    private double _vinylAngle;
    private double _armAngle;
    private double _reelAngleL;
    private double _reelAngleR;

    // Word-by-word & Lens transition state
    private string _lastWordSig = "";
    private double _lensPulseStart = -10;
    private FisheyeEffect? _fisheye;

    // Live audio spectrum & cassette energy state (direct in-memory from WASAPI)
    private readonly float[] _specTarget = new float[48];
    private readonly float[] _specSmooth = new float[48];
    private readonly float[] _specPeaks = new float[48];
    private double _lastBandsSec = -10;
    private double _specAgcPeak = 0.45;
    private double _casEnergy;

    private bool _dirty = true;
    private bool _hooked;

    public NativeWallpaperCanvas()
    {
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        RenderOptions.SetEdgeMode(this, EdgeMode.Unspecified);
        Loaded += (_, _) => Attach();
        Unloaded += (_, _) => Detach();
    }

    private void Attach()
    {
        if (_hooked) return;
        _hooked = true;
        _dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        _lastRenderSec = _sw.Elapsed.TotalSeconds;
        CompositionTarget.Rendering += OnFrame;
    }

    public void Detach()
    {
        if (!_hooked) return;
        _hooked = false;
        CompositionTarget.Rendering -= OnFrame;
    }

    public void UpdateState(WallpaperState next)
    {
        double now = _sw.Elapsed.TotalSeconds;
        double est = LivePos(now);
        if (_state == null || next.Key != _state.Key || next.Playing != _state.Playing || Math.Abs(next.PosSec - est) > 0.16)
        {
            _clockBasePos = next.PosSec;
            _clockBaseNow = now;
        }
        bool styleChanged = _state == null || _state.Style != next.Style;
        _state = next;
        if (styleChanged)
        {
            _lastWordSig = "";
            UpdateLensEffect(next);
        }
        _dirty = true;
        InvalidateVisual();
    }

    public void UpdateBands(float[] bands)
    {
        int n = Math.Min(48, bands.Length);
        for (int i = 0; i < n; i++) _specTarget[i] = Math.Clamp(bands[i], 0f, 1f);
        for (int i = n; i < 48; i++) _specTarget[i] = 0f;
        _lastBandsSec = _sw.Elapsed.TotalSeconds;
        if (_state?.Style is "spectrum" or "cassette") _dirty = true;
    }

    private void UpdateLensEffect(WallpaperState s)
    {
        bool wantLens = s.Style == "lens" && s.Lines.Count > 0;
        if (wantLens)
        {
            _fisheye ??= FisheyeEffect.TryCreate();
            if (!ReferenceEquals(Effect, _fisheye)) Effect = _fisheye;
        }
        else if (Effect != null)
        {
            Effect = null;
        }
    }

    private double LivePos(double now)
    {
        if (_state == null) return 0;
        if (!_state.Playing) return _clockBasePos;
        double est = _clockBasePos + Math.Max(0, now - _clockBaseNow);
        return _state.DurSec > 0 ? Math.Min(_state.DurSec, est) : est;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        if (_state == null) return;
        double now = _sw.Elapsed.TotalSeconds;
        double dt = Math.Clamp(now - _lastRenderSec, 0.0, 0.1);
        _lastRenderSec = now;

        bool needsFrame = _dirty || _state.Playing;
        if (Math.Abs(_targetScrollY - _scrollY) > 0.5) needsFrame = true;
        if (now - _lensPulseStart < 0.28) needsFrame = true;
        if (_state.Style == "vinyl")
        {
            double targetArm = (_state.Playing && !string.IsNullOrEmpty(_state.Title)) ? (19 + ProgressFrac(LivePos(now)) * 14) : 0;
            if (Math.Abs(targetArm - _armAngle) > 0.1) needsFrame = true;
        }
        if (_state.Style == "spectrum")
        {
            for (int i = 0; i < 48; i++) if (_specSmooth[i] > 0.005f || _specPeaks[i] > 0.005f) { needsFrame = true; break; }
        }
        if (_state.Style == "cassette" && _casEnergy > 0.005) needsFrame = true;

        if (!needsFrame) return;

        StepAnimations(now, dt);
        _dirty = false;
        InvalidateVisual();
    }

    private void StepAnimations(double now, double dt)
    {
        var s = _state!;
        double pos = LivePos(now);
        double p = ProgressFrac(pos);

        // Smooth scroll interpolation for Aura & Split
        _scrollY += (_targetScrollY - _scrollY) * Math.Min(1.0, dt * 8.5);

        // Vinyl / Sleeve / CD disc rotation
        if (s.Playing)
        {
            if (s.Style is "vinyl" or "sleeve") _vinylAngle = (_vinylAngle + dt * 200) % 360;
            else if (s.Style == "cd") _vinylAngle = (_vinylAngle + dt * 170) % 360;
            else if (s.Style == "cassette")
            {
                _reelAngleL = (_reelAngleL + dt * (88 + p * 92)) % 360;
                _reelAngleR = (_reelAngleR + dt * (180 - p * 92)) % 360;
            }
        }

        if (s.Style == "vinyl")
        {
            double targetArm = (s.Playing && !string.IsNullOrEmpty(s.Title)) ? (19 + p * 14) : 0;
            _armAngle += (targetArm - _armAngle) * Math.Min(1.0, dt * 6.0);
        }

        // Update Lens GPU shader vibration ONLY during 220ms word transitions
        UpdateLensEffect(s);
        if (_fisheye != null && s.Style == "lens")
        {
            double elapsed = now - _lensPulseStart;
            if (elapsed >= 0 && elapsed < 0.22)
            {
                double u = elapsed / 0.22;
                double damp = (1.0 - u) * (1.0 - u);
                double vib = Math.Sin(u * Math.PI * 5.0) * damp;
                _fisheye.Bulge = 0.78 + 0.14 * damp;
                _fisheye.CenterScale = 0.56 - 0.04 * damp;
                _fisheye.Dispersion = 0.024 + 0.018 * damp;
                _fisheye.CenterX = 0.5 + vib * 0.008;
                _fisheye.CenterY = 0.48 + vib * 0.006;
            }
            else
            {
                _fisheye.Bulge = 0.78;
                _fisheye.CenterScale = 0.56;
                _fisheye.Dispersion = 0.024;
                _fisheye.CenterX = 0.5;
                _fisheye.CenterY = 0.48;
            }
        }

        // Live audio AGC & ballistics for Spectrum and Cassette
        if (s.Style is "spectrum" or "cassette")
        {
            bool freshBands = (now - _lastBandsSec) < 1.2;
            float pk = Math.Clamp(s.Peak, 0f, 1f);
            double framePeak = 0;
            Span<float> shaped = stackalloc float[48];
            if (s.Playing && freshBands)
            {
                for (int i = 0; i < 48; i++)
                {
                    double tilt = 0.86 + 0.62 * Math.Pow(i / 47.0, 0.72);
                    float v = (float)Math.Max(0, (_specTarget[i] - 0.13) * tilt);
                    shaped[i] = v;
                    if (v > framePeak) framePeak = v;
                }
                if (framePeak > _specAgcPeak) _specAgcPeak += (framePeak - _specAgcPeak) * 0.42;
                else _specAgcPeak = Math.Max(0.22, _specAgcPeak - dt * 0.16);
            }

            if (s.Style == "spectrum")
            {
                for (int i = 0; i < 48; i++)
                {
                    float tgt = 0;
                    if (s.Playing)
                    {
                        if (freshBands && framePeak > 0.008)
                        {
                            double norm = Math.Min(1.0, shaped[i] / Math.Max(0.22, _specAgcPeak));
                            tgt = (float)Math.Pow(norm, 1.28);
                        }
                        else if (pk > 0.01f)
                        {
                            double bell = 0.30 + 0.70 * Math.Sin((i / 47.0) * Math.PI);
                            tgt = (float)Math.Min(0.95, pk * 1.45 * bell);
                        }
                    }
                    float rate = tgt > _specSmooth[i] ? 0.74f : 0.24f;
                    _specSmooth[i] += (tgt - _specSmooth[i]) * rate;
                    if (_specSmooth[i] < 0.004f) _specSmooth[i] = 0f;
                    if (_specSmooth[i] > _specPeaks[i]) _specPeaks[i] = _specSmooth[i];
                    else _specPeaks[i] = Math.Max(_specSmooth[i], _specPeaks[i] - (float)(dt * 0.52));
                }
            }
            else
            {
                double targetEnergy = 0;
                if (s.Playing)
                {
                    if (freshBands && framePeak > 0.008)
                    {
                        double sum = 0;
                        for (int i = 0; i < 40; i++) sum += shaped[i];
                        targetEnergy = Math.Min(1.0, ((sum / 40.0) * 1.45 + framePeak * 0.65) / Math.Max(0.28, _specAgcPeak));
                    }
                    else targetEnergy = Math.Min(1.0, pk * 1.35);
                }
                _casEnergy += (targetEnergy - _casEnergy) * (targetEnergy > _casEnergy ? 0.65 : 0.22);
                if (_casEnergy < 0.004) _casEnergy = 0;
            }
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 2 || h < 2) return;

        var s = _state;
        Color bgColor = s == null ? Color.FromRgb(9, 9, 11)
            : s.BgMode == "black" ? Colors.Black
            : s.BgMode == "dark" ? Color.FromRgb(9, 9, 11)
            : s.AlbumBg;

        var bgBrush = new SolidColorBrush(bgColor);
        bgBrush.Freeze();
        dc.DrawRectangle(bgBrush, null, new Rect(0, 0, w, h));

        if (s == null) return;

        double now = _sw.Elapsed.TotalSeconds;
        double pos = LivePos(now);
        double pct = ProgressFrac(pos);
        var accentBrush = new SolidColorBrush(s.Accent);
        accentBrush.Freeze();
        double textScale = s.TextSize == "small" ? 0.86 : s.TextSize == "large" ? 1.18 : 1.0;

        bool isMusicMode = s.Style is "vinyl" or "sleeve" or "cassette" or "cd" or "classic" or "poster" or "spectrum";
        if (!isMusicMode && s.Lines.Count == 0)
        {
            DrawPlayerOnly(dc, w, h, s, pos, pct, accentBrush);
            return;
        }

        switch (s.Style)
        {
            case "aura": DrawAura(dc, w, h, s, pos, pct, bgColor, textScale); break;
            case "kinetic": DrawKinetic(dc, w, h, s, pos, pct, accentBrush, textScale); break;
            case "wordbyword": DrawWordByWord(dc, w, h, s, pos, pct, textScale, isLens: false); break;
            case "lens": DrawWordByWord(dc, w, h, s, pos, pct, textScale, isLens: true); break;
            case "spotlight": DrawSpotlight(dc, w, h, s, pos, pct, textScale); break;
            case "typewriter": DrawTypewriter(dc, w, h, s, pos, pct, accentBrush, textScale); break;
            case "split": DrawSplit(dc, w, h, s, pos, pct, bgColor, textScale); break;
            case "vinyl": DrawVinyl(dc, w, h, s, pos, pct, accentBrush); break;
            case "sleeve": DrawSleeve(dc, w, h, s, pos, pct); break;
            case "cassette": DrawCassette(dc, w, h, s, pos, pct, accentBrush); break;
            case "cd": DrawCd(dc, w, h, s, pos, pct); break;
            case "classic": DrawClassic(dc, w, h, s, pos, pct, accentBrush); break;
            case "poster": DrawPoster(dc, w, h, s, pos, pct, accentBrush); break;
            case "spectrum": DrawSpectrum(dc, w, h, s, pos, pct, accentBrush); break;
            default: DrawAura(dc, w, h, s, pos, pct, bgColor, textScale); break;
        }
    }

    // ==================== PLAYER ONLY (NO LYRICS FALLBACK) ====================

    private void DrawPlayerOnly(DrawingContext dc, double w, double h, WallpaperState s, double pos, double pct, Brush accent)
    {
        double coverSz = Clamp(w * 0.20, 220, 320);
        double cx = w / 2, top = h / 2 - coverSz * 0.68;
        DrawCoverRect(dc, s.Cover, new Rect(cx - coverSz / 2, top, coverSz, coverSz), 18);

        string title = string.IsNullOrEmpty(s.Title) ? s.EmptyTitle : s.Title;
        string artist = string.IsNullOrEmpty(s.Title) ? s.EmptySubtitle : s.Artist;

        double y = top + coverSz + 26;
        DrawTextCentered(dc, title, FontUiBold, Clamp(w * 0.022, 24, 34), White, cx, y, Math.Min(720, w * 0.8));
        y += 42;
        if (!string.IsNullOrEmpty(artist))
            DrawTextCentered(dc, artist, FontUi, 16, White65, cx, y, Math.Min(680, w * 0.78));

        double barW = Math.Min(360, w * 0.45);
        y += 34;
        DrawProgressBar(dc, new Rect(cx - barW / 2, y, barW, 3.5), pct, White16, White);
        DrawTimesRow(dc, cx - barW / 2, y + 10, barW, Fmt(pos), Fmt(s.DurSec), White40);
    }

    // ==================== 1. AURA ====================

    private void DrawAura(DrawingContext dc, double w, double h, WallpaperState s, double pos, double pct, Color bgColor, double scale)
    {
        double padX = Math.Max(48, w * 0.06);
        double cardW = Clamp(w * 0.24, 280, 360);
        double cardX = padX;
        double cardY = (h - (cardW + 120)) / 2;

        DrawCoverRect(dc, s.Cover, new Rect(cardX, cardY, cardW, cardW), 16);
        string title = string.IsNullOrEmpty(s.Title) ? s.EmptyTitle : s.Title;
        DrawTextLeft(dc, title, FontUiBold, Clamp(w * 0.019, 20, 28), White, cardX, cardY + cardW + 22, cardW);
        DrawTextLeft(dc, s.Artist, FontUi, 15, White65, cardX, cardY + cardW + 58, cardW);
        DrawProgressBar(dc, new Rect(cardX, cardY + cardW + 90, cardW, 3), pct, White16, White);

        double rightX = cardX + cardW + Clamp(w * 0.05, 48, 84);
        double rightW = Math.Max(200, w - rightX - padX);
        DrawScrollingLyrics(dc, new Rect(rightX, h * 0.08, rightW, h * 0.84), s, pos, bgColor, Clamp(w * 0.027, 26, 44) * scale);
    }

    // ==================== 2. KINETIC ====================

    private void DrawKinetic(DrawingContext dc, double w, double h, WallpaperState s, double pos, double pct, Brush accent, double scale)
    {
        int idx = ActiveLineIndex(s, pos, out double lp);
        string prev = idx > 0 ? s.Lines[idx - 1].Text : "";
        string cur = idx >= 0 ? s.Lines[idx].Text : (string.IsNullOrEmpty(s.Title) ? "♪" : s.Title);
        string next = idx >= 0 && idx + 1 < s.Lines.Count ? s.Lines[idx + 1].Text : s.Artist;

        double cx = w / 2, cy = h / 2;
        double mainSz = Clamp(w * 0.044, 38, 68) * scale;
        double subSz = Clamp(w * 0.016, 17, 24) * scale;

        if (!string.IsNullOrEmpty(prev))
            DrawTextCentered(dc, prev, FontUiSemi, subSz, White28, cx, cy - mainSz * 1.45, w * 0.78);

        var words = cur.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) words = ["♪"];
        DrawProgressiveWordLine(dc, words, lp, FontUiBlack, mainSz, White, accent, White28, cx, cy, w * 0.84, lift: true);

        if (!string.IsNullOrEmpty(next))
            DrawTextCentered(dc, next, FontUiSemi, subSz, White28, cx, cy + mainSz * 1.15, w * 0.78);

        DrawMinimalFooter(dc, w, h, s, pct, White85);
    }

    // ==================== 3. WORD BY WORD & 4. LENS ====================

    private void DrawWordByWord(DrawingContext dc, double w, double h, WallpaperState s, double pos, double pct, double scale, bool isLens)
    {
        int idx = ActiveLineIndex(s, pos, out double lp);
        string prevWord = "", curWord = "♪", nextWord = "";
        string sig = "intro";

        if (idx >= 0 && idx < s.Lines.Count)
        {
            var curWords = SplitWords(s.Lines[idx].Text);
            int totalW = 0;
            foreach (var cw in curWords) totalW += Math.Max(2, cw.Length);
            int acc = 0, wIdx = 0;
            for (int i = 0; i < curWords.Length; i++)
            {
                int wt = Math.Max(2, curWords[i].Length);
                double wStart = (double)acc / totalW * 0.94;
                acc += wt;
                if (lp >= wStart) wIdx = i; else break;
            }
            prevWord = wIdx > 0 ? curWords[wIdx - 1]
                : (idx > 0 ? SplitWords(s.Lines[idx - 1].Text)[^1] : "");
            curWord = curWords[wIdx];
            nextWord = wIdx + 1 < curWords.Length ? curWords[wIdx + 1]
                : (idx + 1 < s.Lines.Count ? SplitWords(s.Lines[idx + 1].Text)[0] : "");
            sig = $"{idx}:{wIdx}";
        }
        else if (s.Lines.Count > 0)
        {
            nextWord = SplitWords(s.Lines[0].Text)[0];
        }

        if (sig != _lastWordSig)
        {
            _lastWordSig = sig;
            if (isLens) _lensPulseStart = _sw.Elapsed.TotalSeconds;
        }

        double cx = w / 2, cy = h * 0.48;
        double curSz = Clamp(w * (curWord.Length > 9 ? Math.Max(0.052, 1.05 / curWord.Length) : 0.088), 46, 152) * scale;
        double prevSz = Clamp(w * 0.027, 24, 44) * scale;
        double nextSz = Clamp(w * 0.030, 26, 48) * scale;

        if (!string.IsNullOrEmpty(prevWord))
            DrawTextCentered(dc, prevWord, FontUiBold, prevSz, White50, cx, cy - curSz * 0.85 - prevSz * 0.5, w * 0.85);

        DrawTextCentered(dc, curWord, FontUiBlack, curSz, White, cx, cy - curSz * 0.58, w * 0.90);

        if (!string.IsNullOrEmpty(nextWord))
            DrawTextCentered(dc, " " + nextWord + " ", FontUiItalicBold, nextSz, White50, cx, cy + curSz * 0.58, w * 0.85);

        if (!isLens) DrawMinimalFooter(dc, w, h, s, pct, White85);
    }

    // ==================== 5. SPOTLIGHT ====================

    private void DrawSpotlight(DrawingContext dc, double w, double h, WallpaperState s, double pos, double pct, double scale)
    {
        int idx = ActiveLineIndex(s, pos, out double lp);
        string cur = idx >= 0 ? s.Lines[idx].Text : (string.IsNullOrEmpty(s.Title) ? "♪" : s.Title);
        string next = idx >= 0 && idx + 1 < s.Lines.Count ? s.Lines[idx + 1].Text : s.Artist;

        double cx = w / 2, cy = h / 2;
        double mainSz = Clamp(w * 0.044, 38, 70) * scale;
        var words = SplitWords(cur);
        DrawProgressiveWordLine(dc, words, lp, FontUiBlack, mainSz, White, White, White28, cx, cy, w * 0.84, lift: false);

        if (!string.IsNullOrEmpty(next))
            DrawTextCentered(dc, next, FontUiSemi, Clamp(w * 0.016, 18, 24) * scale, White28, cx, cy + Clamp(h * 0.09, 68, 112), w * 0.78);

        DrawMinimalFooter(dc, w, h, s, pct, White85);
    }

    // ==================== 6. TYPEWRITER ====================

    private void DrawTypewriter(DrawingContext dc, double w, double h, WallpaperState s, double pos, double pct, Brush accent, double scale)
    {
        int idx = ActiveLineIndex(s, pos, out double lp);
        string prev2 = idx > 1 ? s.Lines[idx - 2].Text : "";
        string prev1 = idx > 0 ? s.Lines[idx - 1].Text : "";
        string full = idx >= 0 ? s.Lines[idx].Text : (string.IsNullOrEmpty(s.Title) ? "♪" : s.Title);
        int chars = Math.Clamp((int)Math.Round(Math.Min(1.0, lp * 1.15) * full.Length), 0, full.Length);
        string shown = full[..chars];

        double boxW = Math.Min(860, w * 0.84);
        double left = (w - boxW) / 2;
        double cy = h * 0.48;
        double subSz = Clamp(w * 0.017, 18, 26) * scale;
        double curSz = Clamp(w * 0.029, 28, 46) * scale;

        if (!string.IsNullOrEmpty(prev2)) DrawTextLeft(dc, prev2, FontMono, subSz, White16, left, cy - 115, boxW);
        if (!string.IsNullOrEmpty(prev1)) DrawTextLeft(dc, prev1, FontMono, subSz, White40, left, cy - 68, boxW);

        var ft = MakeText(shown, FontMonoBold, curSz, White, boxW);
        dc.DrawText(ft, new Point(left, cy - 14));

        // Blinking accent block cursor
        if (((int)(_sw.Elapsed.TotalSeconds * 2.2) % 2) == 0)
        {
            double curX = left + ft.WidthIncludingTrailingWhitespace + 4;
            dc.DrawRectangle(accent, null, new Rect(Math.Min(left + boxW - 14, curX), cy - 8, curSz * 0.52, curSz * 0.96));
        }

        double footY = cy + Math.Max(curSz * 1.4, ft.Height) + 34;
        dc.DrawLine(Border10, new Point(left, footY), new Point(left + boxW, footY));
        string meta = string.IsNullOrEmpty(s.Artist) ? $"> {s.Title}" : $"> {s.Title}  ·  {s.Artist}";
        DrawTextLeft(dc, meta, FontMono, 13, White40, left, footY + 12, boxW - 110);
        DrawTextRight(dc, $"{Fmt(pos)} / {Fmt(s.DurSec)}", FontMono, 13, White40, left + boxW, footY + 12);
        DrawProgressBar(dc, new Rect(left, footY + 38, boxW, 2.5), pct, White16, accent);
    }

    // ==================== 7. SPLIT ====================

    private void DrawSplit(DrawingContext dc, double w, double h, WallpaperState s, double pos, double pct, Color bgColor, double scale)
    {
        double leftW = w * 0.42;
        dc.DrawRectangle(Freeze(new SolidColorBrush(Color.FromArgb(7, 255, 255, 255))), null, new Rect(0, 0, leftW, h));
        dc.DrawLine(Border10, new Point(leftW, 0), new Point(leftW, h));

        double cardSz = Clamp(w * 0.22, 260, 340);
        double cardX = (leftW - cardSz) / 2;
        double cardY = (h - (cardSz + 135)) / 2;

        DrawCoverRect(dc, s.Cover, new Rect(cardX, cardY, cardSz, cardSz), 14);

        // 4 palette swatches
        double swGap = 4, swW = (cardSz - swGap * 3) / 4;
        for (int i = 0; i < 4 && i < s.Palette.Length; i++)
        {
            var sb = new SolidColorBrush(s.Palette[i]); sb.Freeze();
            dc.DrawRoundedRectangle(sb, null, new Rect(cardX + i * (swW + swGap), cardY + cardSz + 16, swW, 4), 2, 2);
        }

        string title = string.IsNullOrEmpty(s.Title) ? s.EmptyTitle : s.Title;
        DrawTextLeft(dc, title, FontUiBold, Clamp(w * 0.018, 20, 26), White, cardX, cardY + cardSz + 32, cardSz);
        DrawTextLeft(dc, s.Artist, FontUi, 14.5, White65, cardX, cardY + cardSz + 66, cardSz);
        DrawProgressBar(dc, new Rect(cardX, cardY + cardSz + 96, cardSz, 3), pct, White16, White);
        DrawTimesRow(dc, cardX, cardY + cardSz + 106, cardSz, Fmt(pos), "-" + Fmt(Math.Max(0, s.DurSec - pos)), White40);

        double rightPad = w * 0.06;
        DrawScrollingLyrics(dc, new Rect(leftW + rightPad, 0, w - leftW - rightPad * 2, h), s, pos, bgColor, Clamp(w * 0.028, 28, 44) * scale);
    }

    // ==================== SHARED LYRICS & DRAWING HELPERS ====================

    private void DrawScrollingLyrics(DrawingContext dc, Rect bounds, WallpaperState s, double pos, Color bgColor, double fontSize)
    {
        int idx = ActiveLineIndex(s, pos, out _);
        double lineStep = fontSize * 1.72;
        _targetScrollY = idx >= 0 ? idx * lineStep : 0;

        dc.PushClip(new RectangleGeometry(bounds));
        double anchorY = bounds.Top + bounds.Height * 0.38;
        int first = Math.Max(0, (int)((_scrollY - anchorY + bounds.Top) / lineStep) - 2);
        int last = Math.Min(s.Lines.Count - 1, first + (int)(bounds.Height / lineStep) + 6);

        for (int i = first; i <= last; i++)
        {
            double y = anchorY + i * lineStep - _scrollY;
            Brush br = i == idx ? White : (i < idx ? White40 : White28);
            DrawTextLeft(dc, s.Lines[i].Text, FontUiBold, fontSize, br, bounds.Left, y, bounds.Width);
        }

        // Crisp top & bottom fade into solid bgColor
        var topFade = new LinearGradientBrush(bgColor, Color.FromArgb(0, bgColor.R, bgColor.G, bgColor.B), 90);
        var botFade = new LinearGradientBrush(Color.FromArgb(0, bgColor.R, bgColor.G, bgColor.B), bgColor, 90);
        topFade.Freeze(); botFade.Freeze();
        dc.DrawRectangle(topFade, null, new Rect(bounds.Left, bounds.Top, bounds.Width, 92));
        dc.DrawRectangle(botFade, null, new Rect(bounds.Left, bounds.Bottom - 92, bounds.Width, 92));
        dc.Pop();
    }

    private void DrawProgressiveWordLine(DrawingContext dc, string[] words, double lp, Typeface tf, double size,
        Brush activeBrush, Brush sungBrush, Brush dimBrush, double cx, double cy, double maxW, bool lift)
    {
        // Measure words & wrap cleanly into centered rows
        var fts = new FormattedText[words.Length];
        double space = size * 0.30;
        var rows = new List<(int Start, int End, double RowW)>();
        int rowStart = 0; double rowW = 0;

        for (int i = 0; i < words.Length; i++)
        {
            fts[i] = MakeText(words[i], tf, size, White, maxW);
            double add = (i == rowStart ? 0 : space) + fts[i].Width;
            if (i > rowStart && rowW + add > maxW)
            {
                rows.Add((rowStart, i - 1, rowW));
                rowStart = i;
                rowW = fts[i].Width;
            }
            else rowW += add;
        }
        rows.Add((rowStart, words.Length - 1, rowW));

        double rowH = size * 1.24;
        double startY = cy - (rows.Count * rowH) / 2;

        int totalWeight = 0;
        foreach (var wd in words) totalWeight += Math.Max(2, wd.Length);
        int acc = 0;
        var wStarts = new double[words.Length];
        for (int i = 0; i < words.Length; i++)
        {
            wStarts[i] = (double)acc / totalWeight * 0.90;
            acc += Math.Max(2, words[i].Length);
        }

        for (int r = 0; r < rows.Count; r++)
        {
            var (st, en, rw) = rows[r];
            double x = cx - rw / 2;
            double y = startY + r * rowH;
            for (int i = st; i <= en; i++)
            {
                bool on = lp >= wStarts[i];
                double yOff = 0;
                Brush br = dimBrush;
                if (on)
                {
                    double raw = Math.Clamp((lp - wStarts[i]) / Math.Max(0.14, 0.9 / words.Length), 0, 1);
                    if (lift) yOff = (1 - EaseOutCubic(raw)) * 12;
                    br = raw > 0.45 ? sungBrush : activeBrush;
                }
                var drawFt = MakeText(words[i], tf, size, br, maxW);
                dc.DrawText(drawFt, new Point(x, y + yOff));
                x += fts[i].Width + space;
            }
        }
    }

    private void DrawMinimalFooter(DrawingContext dc, double w, double h, WallpaperState s, double pct, Brush barFill)
    {
        string meta = string.IsNullOrEmpty(s.Artist) ? s.Title : $"{s.Title}  ·  {s.Artist}";
        if (!string.IsNullOrEmpty(meta))
            DrawTextCentered(dc, meta.ToUpperInvariant(), FontUiSemi, 12.5, White40, w / 2, h - 42, w * 0.8);
        DrawProgressBar(dc, new Rect(w * 0.10, h - 12, w * 0.80, 2.5), pct, White10, barFill);
    }

    private int ActiveLineIndex(WallpaperState s, double pos, out double lp)
    {
        lp = 0;
        if (s.Lines.Count == 0) return -1;
        int idx = -1;
        double look = pos + 0.14;
        for (int i = 0; i < s.Lines.Count; i++)
        {
            if (s.Lines[i].TimeSec <= look) idx = i; else break;
        }
        if (idx >= 0)
        {
            double curStart = s.Lines[idx].TimeSec;
            double curEnd = idx + 1 < s.Lines.Count
                ? Math.Max(curStart + 0.85, s.Lines[idx + 1].TimeSec)
                : Math.Max(curStart + 3.5, s.DurSec > 0 ? s.DurSec : 4.0);
            lp = Math.Clamp((pos - curStart) / Math.Max(0.75, curEnd - curStart), 0, 1);
        }
        return idx;
    }

    private double ProgressFrac(double pos) => _state != null && _state.DurSec > 0 ? Math.Clamp(pos / _state.DurSec, 0, 1) : 0;

    private static string[] SplitWords(string text)
    {
        var arr = (text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return arr.Length > 0 ? arr : ["♪"];
    }

    private FormattedText MakeText(string text, Typeface tf, double size, Brush brush, double maxW = 2000)
    {
        var ft = new FormattedText(text ?? "", CultureInfo.CurrentCulture, FlowDirection.LeftToRight, tf, Math.Max(6, size), brush, _dpi)
        {
            MaxTextWidth = Math.Max(10, maxW),
            MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis
        };
        return ft;
    }

    private void DrawTextLeft(DrawingContext dc, string text, Typeface tf, double size, Brush brush, double x, double y, double maxW)
        => dc.DrawText(MakeText(text, tf, size, brush, maxW), new Point(x, y));

    private void DrawTextRight(DrawingContext dc, string text, Typeface tf, double size, Brush brush, double rightX, double y)
    {
        var ft = MakeText(text, tf, size, brush);
        dc.DrawText(ft, new Point(rightX - ft.Width, y));
    }

    private void DrawTextCentered(DrawingContext dc, string text, Typeface tf, double size, Brush brush, double cx, double y, double maxW)
    {
        var ft = MakeText(text, tf, size, brush, maxW);
        dc.DrawText(ft, new Point(cx - ft.Width / 2, y));
    }

    private static void DrawCoverRect(DrawingContext dc, BitmapSource? cover, Rect rect, double radius)
    {
        var clip = new RectangleGeometry(rect, radius, radius);
        dc.PushClip(clip);
        dc.DrawRectangle(CardBg, null, rect);
        if (cover != null)
        {
            // Center-crop cover fill without stretching
            double imgRatio = (double)cover.PixelWidth / Math.Max(1, cover.PixelHeight);
            double boxRatio = rect.Width / Math.Max(1, rect.Height);
            Rect drawRect = rect;
            if (imgRatio > boxRatio)
            {
                double dw = rect.Height * imgRatio;
                drawRect = new Rect(rect.X - (dw - rect.Width) / 2, rect.Y, dw, rect.Height);
            }
            else
            {
                double dh = rect.Width / imgRatio;
                drawRect = new Rect(rect.X, rect.Y - (dh - rect.Height) / 2, rect.Width, dh);
            }
            dc.DrawImage(cover, drawRect);
        }
        dc.Pop();
        dc.DrawRoundedRectangle(null, Border10, rect, radius, radius);
    }

    private static void DrawProgressBar(DrawingContext dc, Rect rect, double pct, Brush track, Brush fill)
    {
        double r = rect.Height / 2;
        dc.DrawRoundedRectangle(track, null, rect, r, r);
        double fw = rect.Width * Math.Clamp(pct, 0, 1);
        if (fw > 0.5) dc.DrawRoundedRectangle(fill, null, new Rect(rect.X, rect.Y, fw, rect.Height), r, r);
    }

    private void DrawTimesRow(DrawingContext dc, double x, double y, double width, string left, string right, Brush brush)
    {
        DrawTextLeft(dc, left, FontMono, 11.5, brush, x, y, width * 0.5);
        DrawTextRight(dc, right, FontMono, 11.5, brush, x + width, y);
    }

    private static string Fmt(double sec)
    {
        int s = Math.Max(0, (int)Math.Floor(sec));
        return $"{s / 60}:{s % 60:D2}";
    }

    private static double Clamp(double v, double lo, double hi) => Math.Max(lo, Math.Min(hi, v));
    private static double EaseOutCubic(double x) => 1 - Math.Pow(1 - x, 3);
    private static T Freeze<T>(T f) where T : Freezable { f.Freeze(); return f; }
}
