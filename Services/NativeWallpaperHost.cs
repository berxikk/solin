using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using DynamicIsland.Views;

namespace DynamicIsland.Services;

/// <summary>
/// Hosts a 100% native WPF / Direct2D desktop wallpaper window strictly behind desktop icons
/// (inside Progman/WorkerW below SHELLDLL_DefView). Zero WebView2 / Chromium overhead.
/// </summary>
public sealed class NativeWallpaperHost : IDisposable
{
    private const uint SMTO_NORMAL = 0x0000;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const int GWL_STYLE = -16;
    private const int GWL_EXSTYLE = -20;
    private const int WS_CHILD = 0x40000000;
    private const int WS_POPUP = unchecked((int)0x80000000);
    private const int WS_CLIPCHILDREN = 0x02000000;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const int WS_EX_TRANSPARENT = 0x00000020;

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parentHandle, IntPtr childAfter, string? className, string? windowTitle);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);

    [DllImport("user32.dll")]
    private static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    private Window? _window;
    private NativeWallpaperCanvas? _canvas;
    private IntPtr _hwnd;
    private IntPtr _nudgedProgman;
    private bool _disposed;

    public bool IsActive => !_disposed && _window != null && _hwnd != IntPtr.Zero && IsWindow(_hwnd);

    public bool Start()
    {
        if (IsActive) return true;

        var (parent, defView) = FindDesktopTarget();
        if (parent == IntPtr.Zero)
        {
            Log.Write("native-wallpaper: desktop target not found");
            return false;
        }

        GetClientRect(parent, out var pRect);
        int pw = Math.Max(1, pRect.Right - pRect.Left);
        int ph = Math.Max(1, pRect.Bottom - pRect.Top);

        _canvas = new NativeWallpaperCanvas();
        _window = new Window
        {
            Title = "SolinWallpaper",
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            ShowActivated = false,
            AllowsTransparency = false,
            Background = new SolidColorBrush(Color.FromRgb(9, 9, 11)),
            Left = 0,
            Top = 0,
            Width = pw,
            Height = ph,
            Content = _canvas
        };

        var helper = new WindowInteropHelper(_window);
        _hwnd = helper.EnsureHandle();

        // Make click-through & tool-window before showing so it never steals focus or taskbar slots
        int exStyle = GetWindowLongPtr(_hwnd, GWL_EXSTYLE).ToInt32();
        SetWindowLongPtr(_hwnd, GWL_EXSTYLE, (IntPtr)(exStyle | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT));

        _window.Show();
        AttachAndOrder(_hwnd, parent, defView, pw, ph);

        Log.Write($"native-wallpaper: started hwnd=0x{_hwnd:X} in parent=0x{parent:X} defView=0x{defView:X} ({pw}x{ph})");
        return true;
    }

    public void ReconcileZOrder()
    {
        if (!IsActive) return;
        var (parent, defView) = FindDesktopTarget();
        if (parent == IntPtr.Zero) return;
        GetClientRect(parent, out var pRect);
        int pw = Math.Max(1, pRect.Right - pRect.Left);
        int ph = Math.Max(1, pRect.Bottom - pRect.Top);
        AttachAndOrder(_hwnd, parent, defView, pw, ph);
    }

    public void UpdateState(WallpaperState state) => _canvas?.UpdateState(state);

    public void UpdateBands(float[] bands) => _canvas?.UpdateBands(bands);

    private (IntPtr Parent, IntPtr DefView) FindDesktopTarget()
    {
        IntPtr progman = FindWindow("Progman", null);
        if (progman == IntPtr.Zero) return (IntPtr.Zero, IntPtr.Zero);

        if (progman != _nudgedProgman)
        {
            SendMessageTimeout(progman, 0x052C, IntPtr.Zero, IntPtr.Zero, SMTO_NORMAL, 1000, out _);
            _nudgedProgman = progman;
        }

        // Windows 11 24H2 / 25H2+: SHELLDLL_DefView is a direct child of Progman.
        IntPtr defView = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
        if (defView != IntPtr.Zero) return (progman, defView);

        // Classic Windows 10 / 11 <=23H2: SHELLDLL_DefView lives inside a WorkerW.
        IntPtr workerW = IntPtr.Zero;
        EnumWindows((top, _) =>
        {
            IntPtr dv = FindWindowEx(top, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (dv != IntPtr.Zero)
            {
                workerW = FindWindowEx(IntPtr.Zero, top, "WorkerW", null);
                if (workerW == IntPtr.Zero) workerW = top;
                defView = dv;
                return false;
            }
            return true;
        }, IntPtr.Zero);

        return workerW != IntPtr.Zero ? (workerW, defView) : (progman, IntPtr.Zero);
    }

    private void AttachAndOrder(IntPtr hwnd, IntPtr parent, IntPtr defView, int pw, int ph)
    {
        const uint GA_PARENT = 1;
        if (GetAncestor(hwnd, GA_PARENT) != parent)
        {
            int style = GetWindowLongPtr(hwnd, GWL_STYLE).ToInt32();
            style = (style & ~WS_POPUP) | WS_CHILD | WS_CLIPCHILDREN;
            SetWindowLongPtr(hwnd, GWL_STYLE, (IntPtr)style);
            SetParent(hwnd, parent);
        }

        // Place strictly behind SHELLDLL_DefView (desktop icons) when sharing Progman
        IntPtr insertAfter = (defView != IntPtr.Zero && GetAncestor(defView, GA_PARENT) == parent)
            ? defView
            : new IntPtr(1); // HWND_BOTTOM

        SetWindowPos(hwnd, insertAfter, 0, 0, pw, ph, SWP_NOACTIVATE | SWP_SHOWWINDOW);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _canvas?.Detach(); } catch { }
        try { _window?.Close(); } catch { }
        _canvas = null;
        _window = null;
        _hwnd = IntPtr.Zero;
    }
}
