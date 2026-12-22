using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DynamicIsland.Services;

public readonly record struct WallpaperLyricLine(double TimeSec, string Text);

public sealed record WallpaperState(
    string Key,
    string Title,
    string Artist,
    BitmapSource? Cover,
    Color Accent,
    Color AlbumBg,
    string BgMode,
    string TextSize,
    Color[] Palette,
    string Style,
    bool Playing,
    float Peak,
    bool Loading,
    double PosSec,
    double DurSec,
    string EmptyTitle,
    string EmptySubtitle,
    IReadOnlyList<WallpaperLyricLine> Lines);
