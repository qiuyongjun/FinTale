using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Godot;

namespace FinTale.Desktop;

/// <summary>
/// 集中管理浮窗用到的全部 Win32 调用：扩展样式、窗口区域（局部穿透）、显示/隐藏、光标与显示器工作区。
/// 几何坐标一律为物理像素（进程按 Per-Monitor DPI 感知运行）；仅支持 Windows x64。
/// </summary>
internal static class NativeWindow
{
    /// <summary>窗口区域的一块：客户区物理像素矩形 + 圆角直径（0 表示直角）。</summary>
    public readonly record struct RegionPiece(Rect2I ClientRect, int CornerDiameter);

    private const int GWL_EXSTYLE = -20;
    private const int GWLP_WNDPROC = -4;

    private const long WS_EX_TOOLWINDOW = 0x00000080L;
    private const long WS_EX_APPWINDOW = 0x00040000L;

    private const uint WM_SETTINGCHANGE = 0x001A;
    private const uint WM_DISPLAYCHANGE = 0x007E;
    private const uint WM_DPICHANGED = 0x02E0;

    private const int SPI_SETWORKAREA = 0x002F;
    private const int SM_SWAPBUTTON = 23;

    private const int RGN_OR = 2;
    private const int SW_HIDE = 0;
    private const int SW_SHOWNOACTIVATE = 4;

    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;

    private const uint MONITOR_DEFAULTTONEAREST = 0x00000002;
    private const uint SPI_GETWORKAREA = 0x0030;
    private const int VK_LBUTTON = 0x01;
    private const int VK_RBUTTON = 0x02;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int CbSize;
        public RECT RcMonitor;
        public RECT RcWork;
        public uint DwFlags;
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    // 委托与旧窗口过程必须常驻，原生代码持有它们的指针
    private static WndProcDelegate? _wndProcDelegate;
    private static IntPtr _oldWndProc;
    private static IntPtr _hookedHwnd;
    private static Action? _onEnvironmentChanged;

    /// <summary>
    /// 让主窗口脱离任务栏与 Alt+Tab（WS_EX_TOOLWINDOW）。
    /// Godot 在切换窗口标志时会整体重写 exstyle，所以每次 Godot 改动窗口标志后都要重新调用。
    /// 返回应用后的 exstyle，供日志核对。
    /// </summary>
    public static long ApplyOverlayStyles(IntPtr hwnd)
    {
        long ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        ex = (ex | WS_EX_TOOLWINDOW) & ~WS_EX_APPWINDOW;
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(ex));
        return ex;
    }

    /// <summary>子类化窗口过程：监听显示器/DPI/工作区变化（回调只应置标志，实际处理留给主线程轮询）。</summary>
    public static void InstallHook(IntPtr hwnd, Action onEnvironmentChanged)
    {
        if (_hookedHwnd == hwnd)
            return;

        _onEnvironmentChanged = onEnvironmentChanged;
        _wndProcDelegate = HookedWndProc;

        IntPtr newProc = Marshal.GetFunctionPointerForDelegate(_wndProcDelegate);
        _oldWndProc = SetWindowLongPtr(hwnd, GWLP_WNDPROC, newProc);
        _hookedHwnd = hwnd;
    }

    private static IntPtr HookedWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        // WM_SETTINGCHANGE + SPI_SETWORKAREA：任务栏移动/改大小/切换自动隐藏导致工作区变化时会广播
        if (msg == WM_DISPLAYCHANGE || msg == WM_DPICHANGED || (msg == WM_SETTINGCHANGE && wParam.ToInt64() == SPI_SETWORKAREA))
            _onEnvironmentChanged?.Invoke();

        return CallWindowProcW(_oldWndProc, hWnd, msg, wParam, lParam);
    }

    /// <summary>
    /// 把窗口形状设为若干圆角矩形的并集（客户区物理像素），区域之外点击由系统直接路由到下方
    /// 任意进程的窗口。注意：区域同时会裁掉轮廓外的绘制，所以传入的必须是“视觉轮廓与可交互区域”的并集。
    /// 不能用 WM_NCHITTEST 返回 HTTRANSPARENT 来做这件事：它只对同线程窗口生效，跨进程无效。
    /// </summary>
    public static void ApplyWindowRegion(IntPtr hwnd, IReadOnlyList<RegionPiece> pieces)
    {
        IntPtr region = IntPtr.Zero;
        foreach (RegionPiece piece in pieces)
        {
            Rect2I r = piece.ClientRect;
            IntPtr part = piece.CornerDiameter > 0
                ? CreateRoundRectRgn(r.Position.X, r.Position.Y, r.End.X, r.End.Y, piece.CornerDiameter, piece.CornerDiameter)
                : CreateRectRgn(r.Position.X, r.Position.Y, r.End.X, r.End.Y);
            if (part == IntPtr.Zero)
                continue;

            if (region == IntPtr.Zero)
            {
                region = part;
            }
            else
            {
                CombineRgn(region, region, part, RGN_OR);
                DeleteObject(part);
            }
        }

        // 成功后 region 归系统所有，不能再 DeleteObject；region 为空时恢复整窗矩形
        SetWindowRgn(hwnd, region, true);
    }

    public static void HideWindow(IntPtr hwnd) => ShowWindow(hwnd, SW_HIDE);

    public static void ShowWindowNoActivate(IntPtr hwnd) => ShowWindow(hwnd, SW_SHOWNOACTIVATE);

    public static bool IsWindowVisibleNative(IntPtr hwnd) => IsWindowVisible(hwnd);

    /// <summary>
    /// 系统“主按钮”是否按下：默认是物理左键，交换主次键后主按钮是物理右键（SM_SWAPBUTTON 非零）。
    /// Godot 的 MouseButton.Left 对应系统主按钮，这里必须同一语义，否则交换主次键后按下能开始拖动、
    /// 轮询却读到未按下而立即结束。
    /// </summary>
    public static bool IsPrimaryButtonDown()
    {
        int vk = GetSystemMetrics(SM_SWAPBUTTON) != 0 ? VK_RBUTTON : VK_LBUTTON;
        return (GetAsyncKeyState(vk) & 0x8000) != 0;
    }

    public static Vector2I GetCursorPosition()
    {
        GetCursorPos(out POINT p);
        return new Vector2I(p.X, p.Y);
    }

    public static Rect2I GetWindowRectangle(IntPtr hwnd)
    {
        if (!GetWindowRect(hwnd, out RECT r))
            return new Rect2I();
        return ToRect(r);
    }

    public static Vector2I GetClientSize(IntPtr hwnd)
    {
        if (!GetClientRect(hwnd, out RECT r))
            return Vector2I.Zero;
        return new Vector2I(r.Right - r.Left, r.Bottom - r.Top);
    }

    public static void MoveWindow(IntPtr hwnd, Vector2I topLeft)
    {
        SetWindowPos(hwnd, IntPtr.Zero, topLeft.X, topLeft.Y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
    }

    /// <summary>
    /// 窗口矩形中心所在（或最近）显示器的工作区（不含任务栏），物理像素。
    /// 按目标矩形选屏而不是按当前窗口选屏，拖动时才能跨到另一块显示器；原屏被移除时也能落到最近的屏。
    /// </summary>
    public static Rect2I GetWorkAreaForRect(Rect2I windowRect)
    {
        var center = new POINT
        {
            X = windowRect.Position.X + windowRect.Size.X / 2,
            Y = windowRect.Position.Y + windowRect.Size.Y / 2,
        };
        IntPtr monitor = MonitorFromPoint(center, MONITOR_DEFAULTTONEAREST);
        var info = new MONITORINFO { CbSize = Marshal.SizeOf<MONITORINFO>() };
        if (monitor != IntPtr.Zero && GetMonitorInfoW(monitor, ref info))
            return ToRect(info.RcWork);
        return GetPrimaryWorkArea();
    }

    /// <summary>主显示器工作区（不含任务栏），物理像素。</summary>
    public static Rect2I GetPrimaryWorkArea()
    {
        if (SystemParametersInfoW(SPI_GETWORKAREA, 0, out RECT r, 0))
            return ToRect(r);
        return new Rect2I(0, 0, 1280, 720);
    }

    /// <summary>把窗口左上角夹在工作区内，保证窗口完整可见。</summary>
    public static Vector2I ClampToWorkArea(Rect2I work, Vector2I windowSize, Vector2I desiredTopLeft)
    {
        int maxX = Math.Max(work.Position.X, work.Position.X + work.Size.X - windowSize.X);
        int maxY = Math.Max(work.Position.Y, work.Position.Y + work.Size.Y - windowSize.Y);
        return new Vector2I(
            Math.Clamp(desiredTopLeft.X, work.Position.X, maxX),
            Math.Clamp(desiredTopLeft.Y, work.Position.Y, maxY));
    }

    private static Rect2I ToRect(RECT r) => new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", EntryPoint = "CallWindowProcW")]
    private static extern IntPtr CallWindowProcW(IntPtr lpPrevWndFunc, IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowRgn(IntPtr hWnd, IntPtr hRgn, [MarshalAs(UnmanagedType.Bool)] bool bRedraw);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRoundRectRgn(int x1, int y1, int x2, int y2, int w, int h);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRectRgn(int x1, int y1, int x2, int y2);

    [DllImport("gdi32.dll")]
    private static extern int CombineRgn(IntPtr hrgnDst, IntPtr hrgnSrc1, IntPtr hrgnSrc2, int iMode);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr hObject);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfoW(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfoW(uint uiAction, uint uiParam, out RECT pvParam, uint fWinIni);
}
