using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Interop;
using System.Windows.Media;
using DynamicIsland.Views;

namespace DynamicIsland.Services;

/// <summary>
/// Hosts a 100% native WPF / Direct2D desktop wallpaper strictly behind desktop icons
/// (inside Progman/WorkerW below SHELLDLL_DefView) using the exact proven WS_POPUP host window
/// + same-process child WPF HwndSource. Zero WebView2 / Chromium overhead.
/// </summary>
public sealed class NativeWallpaperHost : IDisposable
{
    private const uint SMTO_NORMAL = 0x0000;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint GA_PARENT = 1;
    private const uint GW_CHILD = 5;
    private const uint GW_HWNDNEXT = 2;
    private const int SW_SHOWNOACTIVATE = 4;
    private const int WS_POPUP = unchecked((int)0x80000000);
    private const int WS_CHILD = 0x40000000;
    private const int WS_VISIBLE = 0x10000000;
    private const int WS_CLIPCHILDREN = 0x02000000;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const int WM_MOUSEACTIVATE = 0x0021;
    private const int MA_NOACTIVATE = 3;
    private const int WM_NCHITTEST = 0x0084;
    private const int HTTRANSPARENT = -1;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parentHandle, IntPtr childAfter, string? className, string? windowTitle);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);

    [DllImport("user32.dll")]
    private static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    private sealed class HostNativeWindow : NativeWindow
    {
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_MOUSEACTIVATE) { m.Result = (IntPtr)MA_NOACTIVATE; return; }
            if (m.Msg == WM_NCHITTEST) { m.Result = (IntPtr)HTTRANSPARENT; return; }
            base.WndProc(ref m);
        }
    }

    private HostNativeWindow? _host;
    private HwndSource? _wpfSource;
    private NativeWallpaperCanvas? _canvas;
    private IntPtr _nudgedProgman;
    private bool _disposed;

    public bool IsActive => !_disposed && _host != null && _host.Handle != IntPtr.Zero && IsWindow(_host.Handle);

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

        var cp = new CreateParams
        {
            Caption = "SolinWallpaper",
            Style = WS_POPUP | WS_CLIPCHILDREN,
            ExStyle = WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE,
            X = 0,
            Y = 0,
            Width = pw,
            Height = ph,
        };

        _host = new HostNativeWindow();
        _host.CreateHandle(cp);
        IntPtr hostHwnd = _host.Handle;

        AttachAndOrder(hostHwnd, parent, defView, pw, ph);
        ShowWindow(hostHwnd, SW_SHOWNOACTIVATE);

        _canvas = new NativeWallpaperCanvas();
        var root = new System.Windows.Controls.Grid
        {
            HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
            VerticalAlignment = System.Windows.VerticalAlignment.Stretch,
        };
        root.Children.Add(_canvas);

        var sp = new HwndSourceParameters("SolinWallpaperSurface")
        {
            ParentWindow = hostHwnd,
            WindowStyle = WS_CHILD | WS_VISIBLE,
            PositionX = 0,
            PositionY = 0,
            Width = pw,
            Height = ph,
            UsesPerPixelOpacity = false,
            AcquireHwndFocusInMenuMode = false,
        };
        _wpfSource = new HwndSource(sp)
        {
            SizeToContent = SizeToContent.Manual,
            RootVisual = root,
        };
        if (_wpfSource.CompositionTarget != null)
            _wpfSource.CompositionTarget.BackgroundColor = Color.FromRgb(9, 9, 11);

        // Ensure child WPF HWND matches host client size exactly
        SetWindowPos(_wpfSource.Handle, IntPtr.Zero, 0, 0, pw, ph, SWP_NOZORDER | SWP_NOACTIVATE);

        Log.Write($"native-wallpaper: started hwnd=0x{hostHwnd:X} wpf=0x{_wpfSource.Handle:X} in parent=0x{parent:X} defView=0x{defView:X} ({pw}x{ph})");
        return true;
    }

    public void ReconcileZOrder()
    {
        if (!IsActive || _host == null) return;
        var (parent, defView) = FindDesktopTarget();
        if (parent == IntPtr.Zero) return;
        GetClientRect(parent, out var pRect);
        int pw = Math.Max(1, pRect.Right - pRect.Left);
        int ph = Math.Max(1, pRect.Bottom - pRect.Top);
        AttachAndOrder(_host.Handle, parent, defView, pw, ph);
        if (_wpfSource != null && _wpfSource.Handle != IntPtr.Zero)
            SetWindowPos(_wpfSource.Handle, IntPtr.Zero, 0, 0, pw, ph, SWP_NOZORDER | SWP_NOACTIVATE);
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

        // Pre-24H2 Windows 10/11: sibling WorkerW immediately after the WorkerW containing SHELLDLL_DefView.
        IntPtr iconHost = IntPtr.Zero;
        while (true)
        {
            iconHost = FindWindowEx(IntPtr.Zero, iconHost, "WorkerW", null);
            if (iconHost == IntPtr.Zero) break;
            if (FindWindowEx(iconHost, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
            {
                IntPtr worker = FindWindowEx(IntPtr.Zero, iconHost, "WorkerW", null);
                if (worker != IntPtr.Zero) return (worker, IntPtr.Zero);
            }
        }
        return (IntPtr.Zero, IntPtr.Zero);
    }

    private void AttachAndOrder(IntPtr hwnd, IntPtr parent, IntPtr defView, int pw, int ph)
    {
        if (GetAncestor(hwnd, GA_PARENT) != parent)
            SetParent(hwnd, parent);

        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, pw, ph, SWP_NOZORDER | SWP_NOACTIVATE);

        if (defView == IntPtr.Zero) return;

        // Verify z-order: strictly below SHELLDLL_DefView and above WorkerW.
        bool sawIcons = false, sawWorker = false;
        IntPtr h = GetWindow(parent, GW_CHILD);
        while (h != IntPtr.Zero && h != hwnd)
        {
            if (h == defView) sawIcons = true;
            else if (ClassOf(h) == "WorkerW") sawWorker = true;
            h = GetWindow(h, GW_HWNDNEXT);
        }

        if (!sawIcons || sawWorker)
            SetWindowPos(hwnd, defView, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    private static string ClassOf(IntPtr hwnd)
    {
        var sb = new System.Text.StringBuilder(64);
        int n = GetClassName(hwnd, sb, sb.Capacity);
        return n > 0 ? sb.ToString(0, n) : "";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _canvas?.Detach(); } catch { }
        try { _wpfSource?.Dispose(); } catch { }
        try { _host?.DestroyHandle(); } catch { }
        _canvas = null;
        _wpfSource = null;
        _host = null;
    }
}
