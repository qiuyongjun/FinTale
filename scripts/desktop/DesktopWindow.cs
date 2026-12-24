using System;
using System.Collections.Generic;
using Godot;

namespace FinTale.Desktop;

/// <summary>窗口轮廓的一块（视口逻辑坐标 + 圆角半径）。轮廓同时决定可点击范围与视觉裁切范围。</summary>
public readonly record struct WindowRegion(Rect2 LogicalRect, int CornerRadius);

/// <summary>
/// 浮窗的桌面行为：窗口标志、窗口轮廓（局部穿透）、拖动移动、工作区夹取与显示器变化响应。
/// 只管窗口层，不包含任何玩法规则。
/// </summary>
public partial class DesktopWindow : Node
{
    [Export] public int DefaultEdgeMargin = 24;

    private readonly List<WindowRegion> _regions = new();
    private IntPtr _hwnd;
    private long _exStyle;
    private bool _nativeReady;
    private Vector2 _logicalToClient = Vector2.One;
    private bool _clampPending;
    private bool _dragging;
    private Vector2I _dragCursorStart;
    private Vector2I _dragWindowStart;

    public bool IsNativeReady => _nativeReady;

    public bool IsDragging => _dragging;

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

        _exStyle = NativeWindow.ApplyOverlayStyles(_hwnd);
        NativeWindow.InstallHook(_hwnd, OnNativeEnvironmentChanged);
        _nativeReady = true;

        RefreshClientScale();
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
    /// 设置窗口轮廓（视口逻辑坐标，多块圆角矩形取并集），并按新轮廓重新夹取窗口。
    /// 轮廓之外窗口不存在：点击由系统路由到下方任意窗口，轮廓外的绘制同时被裁掉。
    /// 因此所有可见内容必须落在轮廓内（或把装饰也纳入轮廓）。
    /// </summary>
    public void SetRegions(IEnumerable<WindowRegion> regions)
    {
        _regions.Clear();
        _regions.AddRange(regions);
        RefreshClientScale();
        ApplyRegionToNative();
        // 轮廓切换后按新轮廓重夹，保证切换后的可见轮廓（展开的场景 / 收起的球）完整留在工作区内
        if (_nativeReady)
            MoveClamped(NativeWindow.GetWindowRectangle(_hwnd).Position);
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

    /// <summary>读取当前鼠标的屏幕物理坐标，供点击与拖动手势区分使用。</summary>
    public bool TryGetCursorScreen(out Vector2I screen)
    {
        screen = default;
        if (!_nativeReady)
            return false;

        screen = NativeWindow.GetCursorPosition();
        return true;
    }

    /// <summary>把窗口中心移到指定逻辑点当前的屏幕位置，再按可见轮廓夹取。</summary>
    public void CenterWindowOnLogicalPoint(Vector2 logicalPoint)
    {
        if (!_nativeReady)
            return;

        Rect2I rect = NativeWindow.GetWindowRectangle(_hwnd);
        Vector2I screenPoint = new(
            Mathf.RoundToInt(rect.Position.X + logicalPoint.X * _logicalToClient.X),
            Mathf.RoundToInt(rect.Position.Y + logicalPoint.Y * _logicalToClient.Y));
        MoveLogicalPointToScreen(logicalPoint, screenPoint, rect, centerWindow: true);
    }

    /// <summary>把指定逻辑点放回指定屏幕坐标，并按可见轮廓夹取窗口。</summary>
    public void MoveLogicalPointToScreen(Vector2 logicalPoint, Vector2I screenPoint)
    {
        if (!_nativeReady)
            return;

        MoveLogicalPointToScreen(logicalPoint, screenPoint, NativeWindow.GetWindowRectangle(_hwnd), centerWindow: false);
    }

    private void MoveLogicalPointToScreen(Vector2 logicalPoint, Vector2I screenPoint, Rect2I rect, bool centerWindow)
    {
        Vector2I desired = centerWindow
            ? new Vector2I(
                Mathf.RoundToInt(screenPoint.X - rect.Size.X / 2f),
                Mathf.RoundToInt(screenPoint.Y - rect.Size.Y / 2f))
            : new Vector2I(
                Mathf.RoundToInt(screenPoint.X - logicalPoint.X * _logicalToClient.X),
                Mathf.RoundToInt(screenPoint.Y - logicalPoint.Y * _logicalToClient.Y));
        NativeWindow.MoveWindow(_hwnd, ClampByVisibleRegion(desired));
    }

    /// <summary>系统主按钮（交换主次键后为物理右键）当前是否按下。</summary>
    public bool IsPrimaryButtonDown() => _nativeReady && NativeWindow.IsPrimaryButtonDown();

    /// <summary>ESC 键当前是否按下；窗口不抢焦点，键盘同样只能轮询原生状态。</summary>
    public bool IsEscapeDown() => _nativeReady && NativeWindow.IsKeyDown(NativeWindow.VkEscape);

    /// <summary>读取并清空窗口收到的滚轮增量（一格 120）；未就绪或没有滚轮事件时为 0。</summary>
    public int ConsumeWheelDelta() => _nativeReady ? NativeWindow.ConsumeWheelDelta() : 0;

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
            int cornerDiameter = Mathf.RoundToInt(region.CornerRadius * 2f * _logicalToClient.X);
            pieces.Add(new NativeWindow.RegionPiece(ToClientRect(region.LogicalRect), cornerDiameter));
        }

        NativeWindow.ApplyWindowRegion(_hwnd, pieces);
    }

    /// <summary>当前可见轮廓（各区域并集）在客户区物理像素下的外接矩形；尚无轮廓时退化为整个客户区。</summary>
    private Rect2I RegionBoundsClient()
    {
        if (_regions.Count == 0)
            return new Rect2I(Vector2I.Zero, NativeWindow.GetClientSize(_hwnd));

        int left = int.MaxValue, top = int.MaxValue, right = int.MinValue, bottom = int.MinValue;
        foreach (WindowRegion region in _regions)
        {
            Rect2I r = ToClientRect(region.LogicalRect);
            left = Math.Min(left, r.Position.X);
            top = Math.Min(top, r.Position.Y);
            right = Math.Max(right, r.End.X);
            bottom = Math.Max(bottom, r.End.Y);
        }
        return new Rect2I(left, top, right - left, bottom - top);
    }

    private Rect2I ToClientRect(Rect2 logicalRect)
    {
        var position = new Vector2I(
            Mathf.RoundToInt(logicalRect.Position.X * _logicalToClient.X),
            Mathf.RoundToInt(logicalRect.Position.Y * _logicalToClient.Y));
        var size = new Vector2I(
            Mathf.RoundToInt(logicalRect.Size.X * _logicalToClient.X),
            Mathf.RoundToInt(logicalRect.Size.Y * _logicalToClient.Y));
        return new Rect2I(position, size);
    }

    /// <summary>
    /// 按可见轮廓而不是整个窗口矩形夹取：候选位置下让可见轮廓完整落在其中心所在显示器的工作区内，返回夹取后的窗口左上角。
    /// 收起态窗口只有右下角一小块是可见的球，其余透明边距从不显示，按整窗夹取会让球到不了屏幕边缘、也跨不了屏。
    /// </summary>
    private Vector2I ClampByVisibleRegion(Vector2I desiredTopLeft)
    {
        Rect2I visible = RegionBoundsClient();
        var target = new Rect2I(desiredTopLeft + visible.Position, visible.Size);
        Rect2I work = NativeWindow.GetWorkAreaForRect(target);
        Vector2I clampedVisible = NativeWindow.ClampToWorkArea(work, visible.Size, target.Position);
        return clampedVisible - visible.Position;
    }

    /// <summary>
    /// 默认停靠到主显示器工作区右侧中间：给定逻辑矩形（收起时真正可见的悬浮球）右缘距工作区右缘 DefaultEdgeMargin 物理像素、
    /// 垂直居中；工作区不足时按该矩形夹取。窗口内其余透明边距允许伸出屏幕外。
    /// </summary>
    public void PlaceAtDefaultRightMiddle(Rect2 logicalVisibleRect)
    {
        if (!_nativeReady)
            return;

        RefreshClientScale();
        Rect2I anchor = ToClientRect(logicalVisibleRect);
        Rect2I work = NativeWindow.GetPrimaryWorkArea();
        Vector2I desired = new(
            work.End.X - DefaultEdgeMargin - anchor.Size.X,
            work.Position.Y + (work.Size.Y - anchor.Size.Y) / 2);
        NativeWindow.MoveWindow(_hwnd, NativeWindow.ClampToWorkArea(work, anchor.Size, desired) - anchor.Position);

        GD.Print($"[Desktop] hwnd=0x{_hwnd.ToInt64():X} exstyle=0x{_exStyle:X} rect={NativeWindow.GetWindowRectangle(_hwnd)} client={NativeWindow.GetClientSize(_hwnd)} logical={GetViewport().GetVisibleRect().Size} scale={_logicalToClient}");
    }

    private void MoveClamped(Vector2I desiredTopLeft)
    {
        Rect2I rect = NativeWindow.GetWindowRectangle(_hwnd);
        Vector2I clamped = ClampByVisibleRegion(desiredTopLeft);
        if (clamped != rect.Position)
            NativeWindow.MoveWindow(_hwnd, clamped);
    }
}
