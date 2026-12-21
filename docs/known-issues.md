# 已知问题、技术决定与限制（T1 阶段）

## 当前状态

- T1 原型只有占位画面与桌面行为，无玩法、无存档、无设置界面（T2 起接入）。
- 渲染为满帧循环，尚未实现任务书 4.2 的 10–15 FPS 待机节流与隐藏/暂停停更（T2/T5 处理）。
- 仅支持 Windows x64；`--headless` 下跳过全部原生窗口逻辑（无 HWND），只用于导入与冒烟。
- 中文文本依赖 TextServer 的系统字体回退（Windows 下为微软雅黑等），未打包自定义字体。

## 已知问题

1. **headless 编辑器 + C# 工程启动崩溃（引擎侧，已定位复现条件）**
   现象：`--headless --import`（或任何 headless 编辑器模式）在本机遇到根目录存在 `.csproj` 的工程时，启动阶段即报
   `ERROR: Parameter "_p" is null. at: _unref (core/variant/dictionary.cpp:371)` 并段错误退出（exit 139）。
   已确认：空工程、或删掉 `.csproj` 的工程不崩；Godot 自己生成的模板 csproj 同样崩；带窗口的 `--import` 正常退出并完成导入；
   无头**运行**游戏（非编辑器）正常。与工程内容和 csproj 写法无关。
   规避：资源导入用带窗口的 `--import`（`docs/run.md`）；该问题不影响编辑器正常使用与游戏运行。
2. 托盘图标在 125%/150% 缩放下的清晰度待实机确认（必要时换 16/32px PNG）。

## 技术决定（基于 Godot 4.8-stable 源码核实 + 本机实测）

1. **不抢焦点**：使用 Godot 自带 `WINDOW_FLAG_NO_FOCUS`（project.godot 的 `display/window/size/no_focus` + 代码兜底）。
   源码核实（`platform/windows/display_server_windows.cpp`）：NoFocus 时 exstyle 带 `WS_EX_NOACTIVATE | WS_EX_TOPMOST`，
   `WM_MOUSEACTIVATE` 返回 `MA_NOACTIVATE`，显示用 `SW_SHOWNOACTIVATE/SW_SHOWNA`。已人工验收通过。
2. **局部穿透用窗口区域（SetWindowRgn），不用 WM_NCHITTEST / WindowSetMousePassthrough**
   - 第一版用 WndProc 子类返回 `HTTRANSPARENT`，实测跨进程不穿透。原因（MSDN 明确）：`HTTRANSPARENT` 只会把消息
     转给**同一线程**的其他窗口，对下方其他进程的窗口无效。
   - Godot 的 `WindowSetMousePassthrough` 在 Windows 上同样走 `SetWindowRgn`。
   - 最终方案：`NativeWindow.ApplyWindowRegion` 用 `CreateRoundRectRgn` + `CombineRgn(RGN_OR)` 把窗口形状设为
     三块圆角矩形（把手/钓场/操作区，圆角 14/14/16）的并集，`SetWindowRgn` 应用。区域之外窗口在系统层面不存在，
     点击（悬停、按下）直接路由到下方任意进程窗口，跨进程可靠。
   - 约束：区域同时裁掉轮廓外的绘制。当前所有可见内容都在三块矩形内，实测渲染无变化；**后续新增的任何可见元素
     （光晕、气泡、飘字等）必须落在轮廓内，或把装饰并入轮廓（并入部分将不再穿透）**。
   - 高 DPI 下轮廓按 `client/logical` 比例换算为物理像素（`DesktopWindow.ApplyRegionToNative`），显示器/DPI 变化时重建。
3. **脱离任务栏 / Alt+Tab**：Godot 主窗口即使无边框也会带 `WS_EX_APPWINDOW`（源码核实）。
   `NativeWindow.ApplyOverlayStyles` 追加 `WS_EX_TOOLWINDOW` 并去掉 `WS_EX_APPWINDOW`。
   注意：Godot 每次 `window_set_flag`（如置顶开关、NoFocus 切换）都会整体重写 `GWL_EXSTYLE`，
   之后必须调用 `DesktopWindow.ReapplyOverlayStyles()`。
4. **拖动、夹取与环境变化响应全走原生**
   - 几何用 `GetCursorPos / GetWindowRect / SetWindowPos / GetMonitorInfoW` 物理像素，避免 Godot 逻辑坐标与 Win32 混用。
   - 松开判定用 `GetAsyncKeyState`（鼠标拖到窗口外松开也能正确结束）；按键按“系统主按钮”语义取：
     `GetSystemMetrics(SM_SWAPBUTTON)` 非零时读 `VK_RBUTTON`，否则 `VK_LBUTTON`——与 Godot `MouseButton.Left`
     （系统主按钮）保持一致，交换主次键后拖动不再立即结束。
   - 夹取按**目标矩形中心**用 `MonitorFromPoint` 选显示器工作区（而不是按当前窗口/当前屏），拖动时窗口中心越过屏幕
     边界即可进入另一块显示器，并在该屏工作区内夹取。
   - `WndProc` 子类监听 `WM_DISPLAYCHANGE`、`WM_DPICHANGED` 与 `WM_SETTINGCHANGE`（`wParam == SPI_SETWORKAREA`，
     任务栏移动/改大小/切换自动隐藏引起工作区变化时会广播）：回调只置 `_clampPending`，主线程下一帧重建轮廓并重新
     夹取到目标中心所在屏幕的工作区。
5. **托盘**：Godot 4.8 `StatusIndicator` + `PopupMenu`（`Menu` 为相对 NodePath，在节点入树时解析，需先设置再 `AddChild`）。
   图标为 32x32 SVG（源码核实托盘 HICON 用 `LR_DEFAULTSIZE` 加载，32px 为系统默认图标尺寸）。
   **显隐不通过 `Window.Visible`**：源码 `Window::set_visible` 对根窗口直接 `ERR_FAIL_NULL_MSG(get_parent(), "Can't change visibility of main window.")`，
   赋值无效。改为 `ToggleShown()` 直接调原生 `ShowWindow(SW_HIDE / SW_SHOWNOACTIVATE)`，显示前重建轮廓并夹回工作区；
   Godot 4.8 的 DisplayServer 没有窗口可见性接口。

## 自动验证记录

### 2026-12-21 第 1 轮（初版：HTTRANSPARENT 方案）

- `dotnet build`：0 警告 0 错误；无头运行 exit 0；带窗口运行 exit 0。
- `exstyle=0x8000098`（TOOLWINDOW+NOACTIVATE+TOPMOST+ACCEPTFILES，无 APPWINDOW）；`rect=(1576,608) 320x400`；
  `client=(320,400) logical=(320,400) scale=(1,1)`；截图确认逐像素透明与排版正常（修复过一处 `SetAnchorsPreset`
  不拉伸尺寸导致的文字贴边，改用 `SetAnchorsAndOffsetsPreset`）。
- 人工验收：不抢焦点、拖动、夹取、任务栏/Alt+Tab 隐藏、托盘退出通过；**穿透失败、托盘显隐失败**（见技术决定 2、5）。

### 2026-12-21 第 2 轮（修正：SetWindowRgn 轮廓 + 原生 ShowWindow）

- `dotnet build`：0 警告 0 错误。
- 托盘显隐自测（临时钩子，已移除）：切换后原生 `IsWindowVisible` 依次为 `False` / `True`，日志 `[Tray] 浮窗可见性 = False/True`。
- 穿透探测（窗口运行中，PowerShell `WindowFromPoint` 跨进程查询，窗口在 (1576,608)）：
  - 透明确认（命中下方窗口而非本窗口，下方为 Progman 桌面或浏览器窗口）：右侧空白带、钓场与操作区间隙、
    左侧空白带、顶部空白、把手与钓场间隙、钓场圆角外侧像素。
  - 可交互确认（命中本窗口 `Engine` 类）：钓场中心、把手中心、操作区中心、钓场圆角内侧像素。
- 截图确认：套用窗口区域后渲染无裁剪变化（三块圆角区域完整，透明处透出下方窗口/壁纸）。

### 2026-12-21 第 3 轮（评审 P2 修复：跨屏拖动 / 主次键交换 / 工作区变化）

- Git 基线：`13f7450`（修复前状态，便于 diff 与回退）。
- `dotnet build`：0 警告 0 错误；无头运行 exit 0。
- 跨屏夹取自测（双屏：主屏 (0,0) 1920x1080、副屏 (-1920,-504) 1920x1080；临时钩子，已移除）：
  - 初始 (1576,608) → 移到副屏 (-1820,-404)：保持 (-1820,-404)（修复前会被夹回主屏）；
  - 副屏越界目标 (-5000,-900)：夹到副屏工作区左上 (-1920,-504)；
  - 回主屏 (100,100)：落在 (100,100)。
- 工作区变化响应：对运行中的窗口用 `SendMessageTimeoutW(hwnd, WM_SETTINGCHANGE, SPI_SETWORKAREA, 0)`（Explorer 广播
  同款调用）投递后，日志出现 `[Desktop] 显示环境变化（显示器/DPI/工作区），重新夹取窗口 rect=(1576, 608), (320, 400)`。
- 主次键交换为逻辑修正（`SM_SWAPBUTTON` → `VK_LBUTTON/VK_RBUTTON`），未自动改动系统设置，需人工验收表第 14 项确认。

## 待实机确认（T1 验收关注点）

- 透明空白处点击穿透是否落到下方窗口（已用 `WindowFromPoint` 验证系统命中路由，需实机点击复核）。
- 托盘菜单「显示 / 隐藏浮窗」恢复后窗口不抢焦点、位置保留。
- 点击游戏后原工作软件是否继续接收键盘输入（第 1 轮验收已通过，回归时复核）。
- 高 DPI 下命中区域与画面是否对齐（日志打印 `client / logical / scale`；150% 缩放预期 `client=(480,600)`、`scale=(1.5,1.5)`）。
- 跨屏拖动（验收表第 12 项，本机双屏）、交换主次键后拖动（第 14 项）、任务栏自动隐藏切换后的避让（第 15 项）。
- 锁屏/休眠恢复后窗口可见性与输入是否正常（T5 再做完整的系统中断冻结处理）。
