# 已知问题、技术决定与限制（T2 画面版阶段）

## 当前状态

- T0/T1 完成（桌面验收 2026-12-21 全部通过）；T2 已交付并历经三轮用户反馈改版：
  ① 遛鱼改星露谷式升降条、移除暂停/暂挂（`8855d60`）；② 画面升级为星露谷风像素场景 + 蓄力抛竿（`f33697a`）；
  ③ **人物分离为精灵并加入动作 + 水面/环境动效层**（待试玩），等待用户按 `docs/acceptance-t2.md` 复测。
- 已实现：抛竿（按住蓄力→松开，力度控落点远近）→等待→鱼讯→遛鱼（星露谷式升降条：按住上浮/松开下沉，
  接鱼条与鱼重叠涨进度、离开掉进度；鱼行为=平稳游动+周期拉扯+带预警冲刺）→成功/失败→待机的纯 C# 状态机；
  失败只剩 漏鱼 / 脱钩；鱼种参数在 `data/fish_crucian.tres`（Godot Resource）中，可调。
- 用户拍板（覆盖任务书对应条款）：① 取消暂挂/暂停（跑了就跑了，接着钓）；② 其它系统（金币/图鉴/存档/升级）暂缓，先把画面做好。
- 尚未实现：金币/图鉴/存档/升级（T3）、多鱼种与装饰（T4）、正式音效/设置界面/系统中断冻结/帧率节流（T5）。
- 渲染为满帧循环，尚未实现任务书 4.2 的 10–15 FPS 待机节流与隐藏/暂停停更（T5 处理；状态机已按秒与 0.1s 步长上限设计，降帧不影响逻辑）。
- 仅支持 Windows x64；`--headless` 下跳过全部原生窗口逻辑与原生输入（无 HWND），只用于导入与冒烟。
- 中文文本依赖 TextServer 的系统字体回退（Windows 下为微软雅黑等），未打包自定义字体。
- 隐藏浮窗（托盘）或切走后游戏不暂停：等待/鱼讯计时继续，遛鱼时没人操作进度会耗尽、鱼跑掉回待机；
  系统中断（锁屏/休眠/全屏）冻结在 T5 统一处理。

## 已知问题

1. **headless 编辑器 + C# 工程启动崩溃（引擎侧，已定位复现条件）**
   现象：`--headless --import`（或任何 headless 编辑器模式）在本机遇到根目录存在 `.csproj` 的工程时，启动阶段即报
   `ERROR: Parameter "_p" is null. at: _unref (core/variant/dictionary.cpp:371)` 并段错误退出（exit 139）。
   已确认：空工程、或删掉 `.csproj` 的工程不崩；Godot 自己生成的模板 csproj 同样崩；带窗口的 `--import` 正常退出并完成导入；
   无头**运行**游戏（非编辑器）正常。与工程内容和 csproj 写法无关。
   规避：资源导入用带窗口的 `--import`（`docs/run.md`）；该问题不影响编辑器正常使用与游戏运行。
2. 托盘图标在 125%/150% 缩放下的清晰度待实机确认（必要时换 16/32px PNG）。
3. T2 手感数值（升降条速度、进度增减、鱼速与冲刺频率）仅在自动“简单跟踪”策略下验证：该策略成功遛鱼实测 10~12.1s
   （目标 10–20s），真人通常更慢；需真人试玩校准（改 `data/fish_crucian.tres` 即可，无需动代码）。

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
6. **钓鱼核心为纯 C# 状态机（T2，2026-12-21 按试玩反馈改版）**：`scripts/fishing/` 不引用 Godot 类型，时间单位为秒，
   `Advance(dt, reelHeld)` 单次步长上限 `MaxStepSeconds=0.1`（休眠/卡顿的大间隔按中断丢弃，直接推进不了等待/遛鱼）。
   - 遛鱼＝星露谷式升降条：`barCenter` 按住以 `BarRiseSpeed` 上浮、松开以 `BarFallSpeed` 下沉（夹在 `[BarHalf, 1-BarHalf]`）；
     `|鱼位置 - barCenter| ≤ BarHalfHeight + FishHalfHeight` 判重叠；重叠进度 `+ProgressGainPerSecond`，否则 `-ProgressDecayPerSecond`；
     进度≥1 直接成功，≤0 脱钩（HookOff）。原张力/断线/低张力机制随改版移除，失败只剩 漏鱼(MissedBite) / 脱钩(HookOff)。
   - 鱼运动时间线在开遛时用注入种子的 `Random` 一次生成首尾相接的线段（平稳游动+停留、周期拉扯抖动、带 0.7s 预警的冲刺），
     按时间采样是纯函数 → 同种子可复现且与帧率无关。
   - `tests/` 用独立控制台工程直接链接这些源码做自动测试（不引外部测试框架）；`tests/.gdignore` 让 Godot 不扫描该目录。
7. **输入（T2，改版后无暂停/暂挂）**：输入由 `FishingGameplay.Tick` 轮询原生状态（`DesktopWindow.IsPrimaryButtonDown /
   TryGetCursorLogical`），不依赖 Godot 焦点或 GUI 事件。
   - 游戏操作区 = 钓场 ∪ 操作区；待机点击=抛竿、鱼讯点击=抬杆（仅操作区内的按下沿）。
   - 遛鱼中按住=接鱼条上浮、松开=下沉，只看按钮状态、不看鼠标位置，也不因失焦/离开/托盘隐藏而暂停
     （“跑了就跑了，回来重新抛竿”，用户 2026-12-21 拍板，覆盖任务书 T2 的暂挂/暂停/暂停入口条款）。
   - 抬竿那一下按住可直接延续为接鱼条上浮；把手按压不在游戏操作区内，不会误触抛竿/抬竿。
8. **画面与蓄力抛竿（T2 画面版，2026-12-21）**
   - 场景美术：`assets/art/pond_scene.png`（288x236）由 ImageGen 生成 1280x1024 后定向修图（擦除图内静态鱼线/浮标
     与「AI生成」水印，其余不变），再用 PowerShell(System.Drawing) 处理：裁剪 1164x954 → 双三次缩到 144x118 像素网格
     → 最近邻放大 2 倍存盘（2px 逻辑像素）；浮标为手写 `crispEdges` 像素 SVG（`assets/art/bobber_pixel.svg`）。
     生成源图留在对话工作区 `vibe_images/`，游戏只依赖 `assets/art/` 成品。旧的占位 pond/bobber SVG 已删除。
   - 布局改为「把手 + 场景卡 + 操作区」三块（米色/木色 StyleBoxFlat，圆角=窗口轮廓）；场景内抛竿几何常量
     （`RodTipLocal=(119,73)`、落点通道 y=152、x: 130→22）在 `MainWindow` 顶部，与场景图对应，换图需同步调。
   - 抛竿蓄力：核心新增 `Charging → Casting` 两阶段（`BeginCharge/ReleaseCast`，`CastChargeSeconds=1.1`、
     `CastFlightSeconds=0.45`、`MinCastPowerT=0.15`），`DistanceTFor(power) = MinT + (1-MinT)*power` 线性映射
     落点到近岸→最远；蓄力中 UI 显示力度条（`CastPowerBar`）与水面上半透明落点预览浮标；飞行中浮标走抛物线、
     鱼线用 `Line2D` 三点下垂。落点距离目前只影响画面与 `CastDistanceT`（供 T4 鱼种/稀有度接入），不改变鱼讯概率。
   - 顺手修复 `8855d60` 的显示缺陷：遛鱼时操作区提示此前被 `_statusLabel.Visible = !fighting` 隐藏，
     现在遛鱼全程显示提示（稳稳跟住 / 按住上浮·松开下沉 / 鱼要冲刺了）。
9. **人物动作与动效层（T2 动效版，2026-12-21）**
   - 分层：`pond_scene_bg.png` 无人物背景（ImageGen 在原干净场景上定向擦除“人+板凳+鱼竿”后同管线处理后得到）
     + `fisher_sprite.png`（从上一版 288x236 成品原像素裁剪，`FisherRect=(108,60,116,96)`）叠回原位，静止时与旧画面一致。
   - `PondEffectsView`（288x236 局部坐标，纯展示）：人物按阶段做整数像素偏移——待机呼吸(0/1px)、蓄力后仰(x+1,y-1)+
     满力抖动、松手前冲挥竿(x-2,y+1)、鱼讯抖动、遛鱼前倾、成功上跳 3px、失败垂头；`CurrentFisherOffset` 供鱼线竿尖跟随。
   - 水面用 `pond_scene_bg.png` 采样生成“水色掩膜”（青蓝判定），波光/涟漪随机取点都落在真实水面内（不会出现在岸上）；
     鱼影游动、椭圆涟漪（`DrawSetTransform` 压扁 `DrawArc`）、像素水滴水花（重力抛物线）、成功时 `fish_marker.svg`
     沿抛物线鱼跃出水；环境侧有飘落花瓣/落叶与花丛边扇翅蝴蝶。随机数种子固定(20261221)，仅影响视觉。
   - 另发现并修复：`8855d60` 遛鱼提示被隐藏的问题在画面版已修正，本轮沿用“操作区提示始终可见”。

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
- 用户实机验收（T1 全部 15 项）：全部通过（2026-12-21）。

### 2026-12-21 第 4 轮（T2：一种鱼的完整钓鱼原型）

- `dotnet build FinTale.csproj`：0 警告 0 错误。
- 核心测试 `dotnet run --project tests/FinTale.Tests.csproj`：**11/11 通过**（完整流程、漏鱼、断线、松开卸力、
  进度耗尽脱钩、低张力超时脱钩、成功优先、暂停冻结与恢复、大间隔丢弃、默认参数时序、种子可复现）。
  默认参数正常策略（张力<0.6 且非冲刺预警时按住）5 个种子实测成功遛鱼 **14~17.2s**（目标 10–20s；首调 0.17 进度增速时
  为 19.3~23.9s 偏慢，调至 0.22 后落入目标）。
- 带窗口 `--import`：exit 0，新脚本生成 `.uid`，`FishDefinition` 全局类注册。
- 无头冒烟：exit 0，日志 `[Game] 鱼种=鲫鱼 seed=… 等待=60~180s 鱼讯窗口=7s 进度增速=0.22/s 危险区≥0.85 容忍=1s 低张力<0.15`
  ——确认 `data/fish_crucian.tres` 经 Godot Resource 正确反序列化。
- 带窗口冒烟（3s，默认配置）：exit 0，`[Desktop]` 与 `[Game]` 行正常，无报错。
- 视觉核对（临时 `FINTALE_PREVIEW` 钩子截三张图后已移除）：战斗仪表（张力分区条+白线标记+进度条+冲刺提示+“!”预警）、
  鱼讯提示、暂挂遮罩均正常渲染；暂停键位于右上。

### 2026-12-21 第 5 轮（T2 试玩反馈改版：星露谷式升降条 + 移除暂停/暂挂）

- 用户试玩反馈：① 原张力条遛鱼太简单，改为星露谷式“保持条的位置”；② 成功/失败没问题；③ 不需要暂挂和暂停，跑了就跑了。
- `dotnet build FinTale.csproj`：0 警告 0 错误。
- 核心测试（重写为 9 项）`dotnet run --project tests/FinTale.Tests.csproj`：**9/9 通过**——完整流程、漏鱼、
  升降条物理（上浮/下沉/上下限）、不操作脱钩（seed=7 实测约 3.2s）、静止鱼逐段验证“重叠涨/离开掉”、
  冲刺前约 0.7s 预警、大间隔丢弃、默认参数时序、种子可复现。
  默认参数简单跟踪策略 5 个种子成功遛鱼 **10~12.1s**（目标 10–20s；初版进度 +0.155/-0.14 太快仅 4.8~5.9s，
  调为 +0.075/-0.10 后落入目标，真人应更慢一些）。
- 带窗口 `--import`：exit 0（新增 fish_marker.svg、FightGaugeView.cs；删除 FightHudView）。
- 无头冒烟：exit 0，日志 `[Game] 鱼种=鲫鱼 … 进度+0.075/-0.1每秒 接鱼条=0.22量程 上浮/下沉=0.72/0.64 冲刺预警=0.7s`
  （确认新版 tres 字段全部反序列化）。
- 带窗口冒烟（`FINTALE_WAIT_MIN=1 FINTALE_WAIT_MAX=1.5 FINTALE_SEED=42`）：exit 0，环境变量覆盖生效。
- 视觉核对（临时 `FINTALE_PREVIEW=gauge` 截图后已移除）：进度条、量程列、高亮接鱼条、鱼标记、“!”预警、提示文字正常；
  期间发现一次旧预览进程残留叠窗造成的“幽灵暂停键”，清理进程后复截确认界面已无暂停键（透明处透出后方窗口）。

### 2026-12-21 第 6 轮（T2 画面版：星露谷风像素场景 + 蓄力抛竿）

- 用户要求：暂时不做其它系统，先复刻星露谷风界面——右侧坐小板凳的主人公+工具+环境、左侧带岸边的池塘、向左抛竿并可控力度（越大越远）。
- 美术：ImageGen 生成两版（初版 → 图生图擦除静态鱼线/浮标与「AI生成」水印）→ 后期成 288x236 像素网格场景；手写像素浮标 SVG。
- `dotnet build FinTale.csproj`：0 警告 0 错误。
- 核心测试（新增抛竿蓄力用例，共 10 项）`dotnet run --project tests/FinTale.Tests.csproj`：**10/10 通过**——
  蓄力封顶 1.0、不自动抛竿、飞行 0.45s 内不提前进入等待、半蓄力≈0.5 且落点线性单调、轻点受最小落点保护；其余 9 项回归通过。
- 带窗口 `--import`：exit 0（新增 pond_scene.png / bobber_pixel.svg / CastPowerBar.cs；删除旧占位 pond/bobber）。
- 无头冒烟：exit 0，日志含 `蓄力=1.1s 飞行=0.45s 最小落点=0.15`（新配置字段全部反序列化）。
- 带窗口冒烟：exit 0，无报错。
- 视觉核对（临时 `FINTALE_PREVIEW` 截 idle/charge/wait/fight 四张图后已移除）：场景木框/把手/操作栏、力度条+落点预览浮标、
  鱼线+像素浮标落点、遛鱼仪表叠在场景中央且操作区提示可见，均正常。
- 运行环境备注：Git Bash 的 `timeout` 杀不掉真实引擎进程（console 壳与引擎为两个进程），截图脚本统一改用
  `taskkill //F //IM Godot_v4.8-stable_mono_win64.exe`。

### 2026-12-21 第 7 轮（T2 动效版：人物精灵动作 + 水面/环境动效）

- 用户反馈：背景像一张静态图、人物没动作、没动效，要求更细。方案：人物从背景分离为精灵做像素级动作 + 水面/环境动效层。
- 美术：ImageGen 在原干净场景上定向擦除“人+板凳+鱼竿”→ `pond_scene_bg.png`；原成品裁剪出 `fisher_sprite.png`（116x96）。
- `dotnet build FinTale.csproj`：0 警告 0 错误；核心测试 10/10 通过（逻辑未变）；无头/带窗口冒烟 exit 0。
- 带窗口 `--import`：exit 0（新增 pond_scene_bg.png / fisher_sprite.png；删除已不用的 pond_scene.png）。
- 视觉核对（临时 `FINTALE_PREVIEW` 截 idle/charge/wait/fight/fx 五张图后已移除）：人物精灵与无人物背景贴合无接缝；
  蓄力后仰+力度条+落点预览；等待时浮标+鱼线+水面波光/涟漪/鱼影/花瓣蝴蝶；遛鱼仪表；成功状态金色小鱼跃出水面+水花+人物小跳。
- 动效为代码驱动（`PondEffectsView`），无额外贴图依赖；后续可在此层继续加戏（如挥竿残影、鱼线抖动、季节/天气粒子）。

## 待实机确认（T2 动效版复测关注点，详见 `docs/acceptance-t2.md`）

- 待机动效（第 2 项）：人物呼吸、水面波光/涟漪/鱼影、花瓣、蝴蝶是否可见且不喧宾夺主（工作量：每帧几十个 `DrawRect/Arc`，可忽略）。
- 抛竿/鱼讯/上鱼动效（第 3 项）：蓄力后仰抖动、松手前冲、落水水花+涟漪、鱼讯大水花、成功鱼跃是否到位；动画幅度是否合适（常量在 `PondEffectsView.FisherOffset` 等）。
- 既有流程回归（第 4–19 项）：蓄力抛竿、等待、升降条、成功/失败、无暂停、不抢焦点。
- 想调的地方：动效强度/密度在 `PondEffectsView`（波光数量 16、花瓣 6、蝴蝶 2、鱼影 2、水花数量等）；
  落点几何在 `MainWindow` 顶部常量；时长/数值在 `data/fish_crucian.tres`。
