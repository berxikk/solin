using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace DynamicIsland.Services;

/// <summary>
/// Hosts a WebView2 lyrics wallpaper directly inside the Windows desktop layer
/// (Progman below SHELLDLL_DefView on Windows 11 24H2/25H2+, or sibling WorkerW on older builds)
/// using a plain native Win32 child HWND so Chromium/DirectComposition renders reliably
/// behind desktop icons with zero visible window, zero taskbar button, and zero Alt+Tab entry.
/// </summary>
public sealed class WebWallpaperHost : IDisposable
{
    private const uint SMTO_NORMAL = 0x0000;
    private const int GWL_STYLE = -16;
    private const int WS_POPUP = unchecked((int)0x80000000);
    private const int WS_CLIPCHILDREN = 0x02000000;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const int SW_SHOWNOACTIVATE = 4;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint GA_PARENT = 1;
    private const uint GW_CHILD = 5;
    private const uint GW_HWNDNEXT = 2;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string? lpszClass, string? lpszWindow);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam, uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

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
    private static extern bool ScreenToClient(IntPtr hWnd, ref POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    private sealed class HostNativeWindow : NativeWindow
    {
        private const int WM_MOUSEACTIVATE = 0x0021;
        private const int MA_NOACTIVATE = 3;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_MOUSEACTIVATE)
            {
                m.Result = new IntPtr(MA_NOACTIVATE);
                return;
            }
            base.WndProc(ref m);
        }
    }

    private HostNativeWindow? _window;
    private CoreWebView2Controller? _controller;
    private CoreWebView2? _webview;
    private bool _ready;
    private bool _disposed;
    private string? _pendingJson;
    private IntPtr _nudgedProgman;

    public bool IsActive => !_disposed && _window != null && _window.Handle != IntPtr.Zero && IsWindow(_window.Handle);
    public event Action? Ready;

    public async Task<bool> StartAsync()
    {
        if (IsActive) return true;

        string htmlPath = Path.Combine(AppContext.BaseDirectory, "Assets", "wallpaper", "index.html");
        if (!File.Exists(htmlPath))
        {
            Log.Write($"web-wallpaper: missing {htmlPath}");
            return false;
        }

        var (parent, defView) = FindDesktopTarget();
        if (parent == IntPtr.Zero)
        {
            Log.Write("web-wallpaper: desktop target not found");
            return false;
        }

        GetClientRect(parent, out var pRect);
        int pw = Math.Max(1, pRect.Right - pRect.Left);
        int ph = Math.Max(1, pRect.Bottom - pRect.Top);
        var bounds = new System.Drawing.Rectangle(0, 0, pw, ph);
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

        _window = new HostNativeWindow();
        _window.CreateHandle(cp);
        IntPtr hwnd = _window.Handle;

        AttachAndOrder(hwnd, parent, defView, bounds);
        ShowWindow(hwnd, SW_SHOWNOACTIVATE);

        string userData = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DynamicIsland", "WebView2", "wallpaper");
        Directory.CreateDirectory(userData);

        var options = new CoreWebView2EnvironmentOptions(
            "--disable-features=CalculateNativeWinOcclusion --autoplay-policy=no-user-gesture-required " +
            "--in-process-gpu --renderer-process-limit=1 --disable-gpu-shader-disk-cache " +
            "--disable-extensions --disable-background-networking --disable-sync --disable-component-update " +
            "--disable-default-apps --no-first-run --disable-speech-api --disable-metrics --disable-metrics-reporting " +
            "--disable-domain-reliability --disable-client-side-phishing-detection --disable-print-preview " +
            "--js-flags=--max-old-space-size=48");

        try
        {
            var env = await CoreWebView2Environment.CreateAsync(null, userData, options);
            if (_disposed || _window == null) return false;

            try
            {
                _controller = await env.CreateCoreWebView2ControllerAsync(hwnd);
            }
            catch (COMException)
            {
                await Task.Delay(400);
                if (_disposed || _window == null) return false;
                _controller = await env.CreateCoreWebView2ControllerAsync(hwnd);
            }
        }
        catch (Exception ex)
        {
            Log.Write($"web-wallpaper: init failed: {ex.Message}");
            Dispose();
            return false;
        }
        if (_disposed || _window == null) { _controller.Close(); return false; }

        _controller.DefaultBackgroundColor = System.Drawing.Color.Black;
        GetClientRect(hwnd, out var rc);
        _controller.Bounds = new System.Drawing.Rectangle(0, 0, Math.Max(1, rc.Right - rc.Left), Math.Max(1, rc.Bottom - rc.Top));
        _controller.IsVisible = true;

        _webview = _controller.CoreWebView2;
        _webview.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
        _webview.Settings.AreDefaultContextMenusEnabled = false;
        _webview.Settings.AreDevToolsEnabled = false;
        _webview.Settings.IsStatusBarEnabled = false;
        _webview.Settings.IsZoomControlEnabled = false;
        _webview.NavigationCompleted += (_, _) =>
        {
            _ready = true;
            if (_pendingJson != null)
            {
                var j = _pendingJson;
                _pendingJson = null;
                _ = PushRawJsonAsync(j);
            }
            Ready?.Invoke();
        };

        _webview.Navigate(new Uri(htmlPath).AbsoluteUri);
        Log.Write($"web-wallpaper: started hwnd=0x{hwnd:X} in parent=0x{parent:X} defView=0x{defView:X} ({bounds.Width}x{bounds.Height})");
        return true;
    }

    public void ReconcileZOrder()
    {
        if (!IsActive || _window == null) return;
        var (parent, defView) = FindDesktopTarget();
        if (parent == IntPtr.Zero) return;
        GetClientRect(parent, out var pRect);
        var bounds = new System.Drawing.Rectangle(0, 0, Math.Max(1, pRect.Right - pRect.Left), Math.Max(1, pRect.Bottom - pRect.Top));
        AttachAndOrder(_window.Handle, parent, defView, bounds);
    }

    public void UpdateState(object payload)
    {
        string json = JsonSerializer.Serialize(payload);
        if (!_ready || _webview == null)
        {
            _pendingJson = json;
            return;
        }
        _ = PushRawJsonAsync(json);
    }

    private int _bandsInFlight;

    public void UpdateBands(float[] bands)
    {
        if (!_ready || _disposed || _webview == null) return;
        if (Interlocked.CompareExchange(ref _bandsInFlight, 1, 0) != 0) return;
        var sb = new System.Text.StringBuilder(bands.Length * 6 + 48);
        sb.Append("window.updateBands&&window.updateBands([");
        for (int i = 0; i < bands.Length; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(Math.Clamp(bands[i], 0f, 1f).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
        }
        sb.Append("]);");
        _ = ExecuteBandsAsync(sb.ToString());
    }

    private async Task ExecuteBandsAsync(string script)
    {
        try
        {
            if (!_disposed && _webview != null)
                await _webview.ExecuteScriptAsync(script);
        }
        catch { }
        finally { Interlocked.Exchange(ref _bandsInFlight, 0); }
    }

    private async Task PushRawJsonAsync(string json)
    {
        if (_disposed || _webview == null) return;
        try { await _webview.ExecuteScriptAsync($"window.updateLyrics && window.updateLyrics({json});"); }
        catch { }
    }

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

    private void AttachAndOrder(IntPtr hwnd, IntPtr parent, IntPtr defView, System.Drawing.Rectangle bounds)
    {
        if (GetAncestor(hwnd, GA_PARENT) != parent)
            SetParent(hwnd, parent);

        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, bounds.Width, bounds.Height, SWP_NOZORDER | SWP_NOACTIVATE);

        if (_controller != null)
        {
            GetClientRect(hwnd, out var rc);
            var target = new System.Drawing.Rectangle(0, 0, Math.Max(1, rc.Right - rc.Left), Math.Max(1, rc.Bottom - rc.Top));
            if (_controller.Bounds != target) _controller.Bounds = target;
        }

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

    private static string ClassOf(IntPtr h)
    {
        var sb = new System.Text.StringBuilder(64);
        GetClassName(h, sb, sb.Capacity);
        return sb.ToString();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _ready = false;
        try { _controller?.Close(); } catch { }
        _controller = null;
        _webview = null;
        if (_window != null)
        {
            try { _window.DestroyHandle(); } catch { }
            _window = null;
        }
    }
}
