using System;
using System.Collections.Generic;
using Godot;

namespace FinTale.Desktop;

/// <summary>窗口轮廓的一块（视口逻辑坐标 + 圆角半径）。轮廓同时决定可点击范围与视觉裁切范围。</summary>
public readonly record struct WindowRegion(Rect2 LogicalRect, int CornerRadius);

/// <summary>
/// 浮窗的桌面行为：窗口标志、窗口轮廓（局部穿透）、拖动移动、显示/隐藏、工作区夹取与显示器变化响应。
/// 只管窗口层，不包含任何玩法规则。
/// </summary>
public partial class DesktopWindow : Node
{
    [Export] public int DefaultCornerMargin = 24;

    private readonly List<WindowRegion> _regions = new();
    private IntPtr _hwnd;
    private bool _nativeReady;
    private bool _shown = true;
    private Vector2 _logicalToClient = Vector2.One;
    private bool _clampPending;
    private bool _dragging;
    private Vector2I _dragCursorStart;
    private Vector2I _dragWindowStart;

    public bool IsNativeReady => _nativeReady;

    /// <summary>浮窗当前是否处于显示状态（托盘隐藏后为 false）。</summary>
    public bool IsShown => _shown;

    public override void _Ready()
    {
        Window window = GetWindow();

        // 标志先由 Godot 设置（project.godot 里也写了同样一份）；原生样式补丁必须在这之后应用，
        // 因为 Godot 每次切换窗口标志都会整体重写 GWL_EXSTYLE。
        window.Borderless = true;
        window.AlwaysOnTop = true;
        window.Transparent = true;
        window.Unfocusable = true;
        window.Unresizable = true;
        window.TransparentBg = true;

        if (DisplayServer.GetName() == "headless")
        {
            GD.Print("[Desktop] headless 显示驱动，跳过原生窗口设置");
            return;
        }

        _hwnd = new IntPtr(DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle, window.GetWindowId()));
        if (_hwnd == IntPtr.Zero)
        {
            GD.PushWarning("[Desktop] 取不到原生窗口句柄，桌面能力不可用");
            return;
        }

        long ex = NativeWindow.ApplyOverlayStyles(_hwnd);
        NativeWindow.InstallHook(_hwnd, OnNativeEnvironmentChanged);
        _nativeReady = true;

        PlaceAtDefaultCorner();
        RefreshClientScale();

        GD.Print($"[Desktop] hwnd=0x{_hwnd.ToInt64():X} exstyle=0x{ex:X} rect={NativeWindow.GetWindowRectangle(_hwnd)} client={NativeWindow.GetClientSize(_hwnd)} logical={GetViewport().GetVisibleRect().Size} scale={_logicalToClient}");
    }

    public override void _Process(double delta)
    {
        if (!_nativeReady)
            return;

        if (_clampPending)
        {
            _clampPending = false;
            RefreshClientScale();
            ApplyRegionToNative();
            MoveClamped(NativeWindow.GetWindowRectangle(_hwnd).Position);
            GD.Print($"[Desktop] 显示环境变化（显示器/DPI/工作区），重新夹取窗口 rect={NativeWindow.GetWindowRectangle(_hwnd)}");
        }

        if (_dragging)
        {
            // 用原生主按钮状态而不是 Godot 输入状态：拖出窗口外松开时 Godot 可能收不到抬起事件；
            // 主按钮已按 SM_SWAPBUTTON 适配交换主次键
            if (!NativeWindow.IsPrimaryButtonDown())
            {
                _dragging = false;
                GD.Print($"[Desktop] 拖动结束 rect={NativeWindow.GetWindowRectangle(_hwnd)}");
                return;
            }

            Vector2I offset = NativeWindow.GetCursorPosition() - _dragCursorStart;
            MoveClamped(_dragWindowStart + offset);
        }
    }

    /// <summary>
    /// 设置窗口轮廓（视口逻辑坐标，多块圆角矩形取并集）。
    /// 轮廓之外窗口不存在：点击由系统路由到下方任意窗口，轮廓外的绘制同时被裁掉。
    /// 因此所有可见内容必须落在轮廓内（或把装饰也纳入轮廓）。
    /// </summary>
    public void SetRegions(IEnumerable<WindowRegion> regions)
    {
        _regions.Clear();
        _regions.AddRange(regions);
        RefreshClientScale();
        ApplyRegionToNative();
    }

    /// <summary>由拖动把手在左键按下时调用；之后每帧跟踪光标，松开左键结束。</summary>
    public void BeginDrag()
    {
        if (!_nativeReady)
            return;

        _dragging = true;
        _dragCursorStart = NativeWindow.GetCursorPosition();
        _dragWindowStart = NativeWindow.GetWindowRectangle(_hwnd).Position;
        GD.Print("[Desktop] 拖动开始");
    }

    /// <summary>光标当前是否落在窗口轮廓内（各区域并集；遛鱼时离开即自动暂挂）。</summary>
    public bool IsCursorInsideRegions()
    {
        return TryGetCursorLogical(out Vector2 logical) && IsLogicalPointInRegions(logical);
    }

    public bool IsLogicalPointInRegions(Vector2 logical)
    {
        foreach (WindowRegion region in _regions)
        {
            if (region.LogicalRect.HasPoint(logical))
                return true;
        }
        return false;
    }

    /// <summary>把系统光标位置换算成窗口内逻辑坐标；headless 或未就绪时返回 false。</summary>
    public bool TryGetCursorLogical(out Vector2 logical)
    {
        logical = default;
        if (!_nativeReady)
            return false;

        Rect2I rect = NativeWindow.GetWindowRectangle(_hwnd);
        if (rect.Size.X <= 0 || rect.Size.Y <= 0)
            return false;

        Vector2I cursor = NativeWindow.GetCursorPosition();
        logical = new Vector2(
            (cursor.X - rect.Position.X) / _logicalToClient.X,
            (cursor.Y - rect.Position.Y) / _logicalToClient.Y);
        return true;
    }

    /// <summary>系统主按钮（交换主次键后为物理右键）当前是否按下。</summary>
    public bool IsPrimaryButtonDown() => _nativeReady && NativeWindow.IsPrimaryButtonDown();

    /// <summary>
    /// 托盘切换显示/隐藏。Godot 的 Window 不允许改根窗口可见性（会报 Can't change visibility of main window），
    /// 所以直接用原生 ShowWindow：显示用 SW_SHOWNOACTIVATE 不抢焦点。返回切换后是否可见。
    /// </summary>
    public bool ToggleShown()
    {
        if (!_nativeReady)
            return true;

        _shown = !_shown;
        if (_shown)
        {
            // 隐藏期间显示器布局可能变化，显示前重新对齐轮廓并夹回工作区
            RefreshClientScale();
            ApplyRegionToNative();
            MoveClamped(NativeWindow.GetWindowRectangle(_hwnd).Position);
            NativeWindow.ShowWindowNoActivate(_hwnd);
        }
        else
        {
            NativeWindow.HideWindow(_hwnd);
        }
        return _shown;
    }

    /// <summary>Godot 切换窗口标志（如置顶开关）会重写 exstyle，改完标志后调用这里恢复原生样式。</summary>
    public void ReapplyOverlayStyles()
    {
        if (_nativeReady)
            NativeWindow.ApplyOverlayStyles(_hwnd);
    }

    private void OnNativeEnvironmentChanged()
    {
        _clampPending = true;
    }

    private void RefreshClientScale()
    {
        if (!_nativeReady)
            return;

        Vector2 logical = GetViewport().GetVisibleRect().Size;
        Vector2I client = NativeWindow.GetClientSize(_hwnd);
        if (logical.X > 0 && logical.Y > 0 && client.X > 0 && client.Y > 0)
            _logicalToClient = new Vector2(client.X / logical.X, client.Y / logical.Y);
    }

    private void ApplyRegionToNative()
    {
        if (!_nativeReady)
            return;

        var pieces = new List<NativeWindow.RegionPiece>(_regions.Count);
        foreach (WindowRegion region in _regions)
        {
            var position = new Vector2I(
                Mathf.RoundToInt(region.LogicalRect.Position.X * _logicalToClient.X),
                Mathf.RoundToInt(region.LogicalRect.Position.Y * _logicalToClient.Y));
            var size = new Vector2I(
                Mathf.RoundToInt(region.LogicalRect.Size.X * _logicalToClient.X),
                Mathf.RoundToInt(region.LogicalRect.Size.Y * _logicalToClient.Y));
            int cornerDiameter = Mathf.RoundToInt(region.CornerRadius * 2f * _logicalToClient.X);
            pieces.Add(new NativeWindow.RegionPiece(new Rect2I(position, size), cornerDiameter));
        }

        NativeWindow.ApplyWindowRegion(_hwnd, pieces);
    }

    private void PlaceAtDefaultCorner()
    {
        Rect2I rect = NativeWindow.GetWindowRectangle(_hwnd);
        if (rect.Size.X <= 0 || rect.Size.Y <= 0)
            return;

        Rect2I work = NativeWindow.GetPrimaryWorkArea();
        Vector2I desired = new(work.End.X - rect.Size.X - DefaultCornerMargin, work.End.Y - rect.Size.Y - DefaultCornerMargin);
        Vector2I pos = NativeWindow.ClampToWorkArea(work, rect.Size, desired);
        NativeWindow.MoveWindow(_hwnd, pos);
    }

    private void MoveClamped(Vector2I desiredTopLeft)
    {
        Rect2I rect = NativeWindow.GetWindowRectangle(_hwnd);
        var target = new Rect2I(desiredTopLeft, rect.Size);
        // 按目标矩形中心所在显示器夹取：中心越过屏幕边界后即可拖到另一块显示器
        Rect2I work = NativeWindow.GetWorkAreaForRect(target);
        Vector2I clamped = NativeWindow.ClampToWorkArea(work, rect.Size, desiredTopLeft);
        if (clamped != rect.Position)
            NativeWindow.MoveWindow(_hwnd, clamped);
    }
}
