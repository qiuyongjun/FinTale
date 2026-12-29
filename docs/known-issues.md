# 已知问题、技术决定与限制（T2 画面版阶段）

## 当前状态

当前浮窗为 288 × 236 像素，窗口与场景等大（展开时四周无透明边距），只有湖岸。人物头顶显示力度条，右侧显示拉鱼条。鱼讯前点击场景收杆，有鱼讯时点击开始拉鱼，结算期间可以直接开始下一竿。位置和操作见 [运行说明](run.md)，下文各轮记录为历史版本。

- T0/T1 完成（桌面验收 2026-12-21 全部通过）；T2 已交付并历经三轮用户反馈改版：
  ① 遛鱼改星露谷式升降条、移除暂停/暂挂（`8855d60`）；② 画面升级为星露谷风像素场景 + 蓄力抛竿（`f33697a`）；
  ③ **人物分离为精灵并加入动作 + 水面/环境动效层**（待试玩），等待用户按 `docs/acceptance-t2.md` 复测。
- 已实现：抛竿（按住蓄力→松开，力度控落点远近）→等待→鱼讯→遛鱼（星露谷式升降条：按住上浮/松开下沉，
  接鱼条与鱼重叠涨进度、离开掉进度；鱼行为=平稳游动+周期拉扯+带预警冲刺）→成功/失败→待机的纯 C# 状态机；
  失败只剩 漏鱼 / 脱钩；鱼种参数在 `data/fish_crucian.tres`（Godot Resource）中，可调；
  岸边鱼篓库存（第一阶段）：成功渔获自动入库、同鱼种同品质堆叠、按鱼种与品质排序、悬停详情、数量与价值统计、
  `user://inventory.json` 自动存档（见技术决定 10、`docs/run.md` 鱼篓库存）。
  库存第二阶段（2026-12-22）：选中格子单独出售（1 条/整格）、一键出售（二次确认、跳过锁定格）、金币累计与展示、
  整格收藏锁定、顶部排序/筛选循环切换、存档 v2（金币与锁定，兼容 v1，见技术决定 12）。
- 用户拍板（覆盖任务书对应条款）：① 取消暂挂/暂停（跑了就跑了，接着钓）；② 其它系统（图鉴/升级）暂缓，先把画面做好
  （鱼篓库存与本地存档已于 2026-12-21 按库存方案实现第一阶段；第二阶段出售/金币/锁定/排序筛选于 2026-12-22 实现，现可购买鱼竿）；
  ③ 移除托盘的「显示 / 隐藏浮窗」入口，托盘只保留退出。
- 图鉴/时间天气/多场景数据（2026-12-22 完成）：77 鱼种、3 场景 80 格、图鉴纪录/场景解锁/全铱星进度、40 分钟游戏日与晴雨天气、松手快照筛选与保底提示已接入；现已支持切换钓场和商店升级鱼竿、浮漂及购买鱼饵。
- 图鉴目标简化：已移除印章与徽章判定、数量和提示，保留图鉴集齐、解锁场景、全铱星进度及首次达成提示。此前关于印章和徽章的记录作为历史保留。存档继续使用 v3，进度按原有钓获纪录计算。主项目编译通过，58 项测试通过，包含重复钓获补齐铱星与存档恢复后的完成提示检查。界面改动待窗口试玩核对。
- 已接入钓鱼与交易音效、钓场环境声和雨声，托盘可切换全部音效、仅咬钩提醒和静音。
- 尚未实现：设置界面/系统中断冻结/帧率节流（T5）。
- 渲染为满帧循环，尚未实现任务书 4.2 的 10–15 FPS 待机节流与隐藏/暂停停更（T5 处理；状态机已按秒与 0.1s 步长上限设计，降帧不影响逻辑）。
- 仅支持 Windows x64；`--headless` 下跳过全部原生窗口逻辑与原生输入（无 HWND），只用于导入与冒烟。
- 中文文本依赖 TextServer 的系统字体回退（Windows 下为微软雅黑等），未打包自定义字体。
- 切到别的窗口后游戏不暂停：等待/鱼讯计时继续，遛鱼时没人操作进度会耗尽、鱼跑掉回待机；
  系统中断（锁屏/休眠/全屏）冻结在 T5 统一处理。

## 已知问题

1. **headless 编辑器 + C# 工程启动崩溃（引擎侧，已定位复现条件）**
   现象：`--headless --import`（或任何 headless 编辑器模式）在本机遇到根目录存在 `.csproj` 的工程时，启动阶段即报
   `ERROR: Parameter "_p" is null. at: _unref (core/variant/dictionary.cpp:371)` 并段错误退出（exit 139）。
   已确认：空工程、或删掉 `.csproj` 的工程不崩；Godot 自己生成的模板 csproj 同样崩；带窗口的 `--import` 正常退出并完成导入；
   无头**运行**游戏（非编辑器）正常。与工程内容和 csproj 写法无关。
   规避：资源导入用带窗口的 `--import`（`docs/run.md`）；CI 与导出场景改用 `--display-driver windows --rendering-driver dummy`（仍是带窗口显示驱动，无需 GPU，不触发该崩溃）。该问题不影响编辑器正常使用与游戏运行。
2. 托盘图标为 256×256 PNG（Godot 用 `CreateIconFromResourceEx` + `LR_DEFAULTSIZE` 生成 HICON），16/20/24px 显示下的细节清晰度建议高 DPI 实机复核。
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
   - 夹取对象是**当前可见轮廓**（`_regions` 并集在客户区的物理像素外接矩形，`DesktopWindow.RegionBoundsClient`）
     而不是整个窗口矩形：收起态窗口内只有右下角 48×48 的球圆可见，其余是透明边距，按整窗夹取时球离屏幕左边
     至少 240px、上边 180px、下边 8px（右边可贴边；原 320×300 窗口时为 256/192/60px 且右边 16px），
     到不了屏幕边缘。收起态轮廓是 48×48 的球圆，可贴工作区任意边；展开态窗口与 288×236 的场景等大，轮廓
     就是场景本身。`SetRegions` 切换轮廓后立即按新轮廓重夹（展开贴边时主界面不出屏）；收起时先切回球轮廓
     再执行 `MoveLogicalPointToScreen(BallCenter, 锚点)`，球才能回到按下位置。
   - 选屏按**可见轮廓矩形中心**用 `MonitorFromPoint` 选显示器工作区（而不是按当前窗口/当前屏）：拖动时球心越过屏幕
     边界即可进入另一块显示器，并在该屏工作区内夹取；无屏区域落到最近屏。
   - `WndProc` 子类监听 `WM_DISPLAYCHANGE`、`WM_DPICHANGED` 与 `WM_SETTINGCHANGE`（`wParam == SPI_SETWORKAREA`，
     任务栏移动/改大小/切换自动隐藏引起工作区变化时会广播）：回调只置 `_clampPending`，主线程下一帧重建轮廓并重新
     夹取到可见轮廓中心所在屏幕的工作区。
5. **托盘**：Godot 4.8 `StatusIndicator` + `PopupMenu`（`Menu` 为相对 NodePath，在节点入树时解析，需先设置再 `AddChild`）。
   图标为 32x32 SVG（源码核实托盘 HICON 用 `LR_DEFAULTSIZE` 加载，32px 为系统默认图标尺寸）。
   菜单只保留「退出 FinTale」；「显示 / 隐藏浮窗」已按用户要求移除（2026-12-21），连同 `DesktopWindow.ToggleShown()` 与
   `NativeWindow` 的 `ShowWindow` 显隐调用一并删除。此前查明的限制仅作存档：根窗口不可用 `Window.Visible`
   （`Can't change visibility of main window.`），Godot 4.8 DisplayServer 也没有窗口可见性接口。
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
   - 遛鱼中按住=接鱼条上浮、松开=下沉，只看按钮状态、不看鼠标位置，也不因失焦/离开窗口而暂停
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
10. **鱼篓库存（2026-12-21 库存方案第一阶段）**
    - 架构：`scripts/inventory/`（`InventoryItem` / `InventoryService` / `InventorySave`）为纯 C#、不引用 Godot，
      已链接进 `tests/`；`scripts/ui/InventoryView` 负责鱼篓面板与篮子悬停微光，`InventorySlotView` 负责单格。
      物品模型含 `Category` / `ItemId` / `Quality` / `UnitPrice` / `Count`，`InventoryService.TryRemove` 为后续出售预留；
      鱼饵和浮漂单独保存，避免一键卖鱼时误卖。
    - 规则：`FishingGameplay` 在进入成功结算的瞬间触发一次 `CatchCaught`；`MainWindow.OnFishCaught` 转成 `InventoryItem`
      入 `InventoryService`（按 分类+鱼种+品质 堆叠、每次 Add 后按 分类→鱼种→品质从高到低 排序）并立即 `InventorySave.Save`。
      不设容量上限；面板按 5 列 × 3 行展示，每页 15 格（40×44 格子、24×24 鱼图、品质星标叠在鱼图右下角），超出后滚轮/滚动条滚动。
    - 交互：岸边鱼篓点击区为场景局部 `(217,124,26,24)`（鱼篓在 `bank.png` 中位于 x 220..238、y 128..144），
      不改原美术；悬停时用代码绘制呼吸微光描边。展开且非结算卡片、且处于待机/抛投/等待时，左键按下沿打开面板；
      咬钩/遛鱼时不抢钓鱼操作。面板打开期间跳过 `FishingGameplay.Tick`（钓鱼状态机冻结），保留 `UpdatePresence`。
      移出窗口后收起为悬浮球，展开时恢复面板。每帧用 `SyncPointerBaseline` 同步主按钮基线，保证关闭那次点击/按住不会误触抛竿。
      关闭方式：关闭按钮、点击窗口内的面板外区域、ESC。ESC 用 `GetAsyncKeyState` 轮询；滚轮在 `NativeWindow` 的
      WndProc 钩子里累计 `WM_MOUSEWHEEL` 增量，`MainWindow` 每帧读取并只在面板内生效；滚动条支持拖动与点击轨道翻页。
    - 存档：`user://inventory.json`（Windows `%APPDATA%\FinTale\inventory.json`），带 `version` 的 UTF-8 可读 JSON；
      先写进程独立临时文件（`inventory.json.<pid>.tmp`）再 `File.Move(overwrite)`；读档结果由 `InventoryStore` 按
      Missing / Ok / Corrupt / ReadFailed / VersionTooNew 分类决定能否覆盖原文件（详见技术决定 11）；无效条目跳过、
      重复格在 `InventoryService.Load` 中合并。第一阶段实现不含出售/金币/锁定；第二阶段已补齐出售/一键出售/金币/收藏锁定/排序筛选
      （见技术决定 12），图鉴仍待 T3。
11. **存档保护、单实例与悬浮球按下沿（2026-12-22 评审修复）**
    - 存档：`InventorySave.Load` 改为返回 `InventoryLoadResult`，区分 `Missing`（没有存档）/ `Ok` / `Corrupt`（非法 JSON
      或空内容）/ `ReadFailed`（I/O、权限或文件被占用）/ `VersionTooNew`（版本高于当前程序），纯读取不改文件。
      `InventoryStore` 按结果决定本次会话能否写入：损坏先 `TryBackup` 复制为 `inventory.json.corrupt-<时间>.bak`
      （不覆盖旧备份），备份成功才允许从空鱼篓开始并覆盖；版本过高和读取失败一律禁止覆盖原文件，
      `InventoryStore.Save` 直接返回 false 并给出原因（内存中的库存照常累加）。临时文件按进程区分，避免并发同名 `.tmp`。
    - 单实例：`SingleInstanceGuard` 用会话内命名 `Mutex`（`FinTale.SingleInstance`），在 `MainWindow._Ready` 最先获取，
      第二个实例输出警告后 `Quit`（不建托盘、不读档）；`_ExitTree` 释放锁，异常退出由系统自动释放。
    - 悬浮球：`UpdatePresence(delta, pressed)` 只认 `_Process` 的主按钮按下沿 `pressed` 且光标在球内才开始
      `_ballPressPending`，在其他窗口按住鼠标经过悬浮球不再触发拖动或展开；`_Ready` 用启动时的按钮状态初始化
      `_uiPrevPrimaryDown`，启动前已按住也不算新按下。
12. **鱼篓库存第二阶段（2026-12-22）**
    - 模型与业务（纯 C#，`tests/` 覆盖）：`InventoryItem.Locked`（整格锁定）；`InventoryService.Gold`、
      `Sell`（按格单价结算，返回是否成功并通过 out 输出获得金币，零单价成功出售时金币为 0；锁定/数量不足返回 false 且不改动）、`SellAllUnlocked`（跳过锁定格）、`SetLocked`、
      `SellableCount / SellableValue`（一键出售确认框用）。锁定按整格生效：同格新增渔获仍留在锁定格。
    - 排序与筛选：`InventoryQuery`（纯 C#）提供 默认/单价/数量/总价（后三种降序、稳定排序）与
      全部/普通/银星/金星/铱星/未锁定；只作用于面板显示列表与底部统计，不改动 `InventoryService` 内部顺序。
    - 界面：`InventoryView` 顶部新增排序/筛选两个循环按钮；点击格子选中（亮色边框），底部操作栏
      `卖1条 / 卖整格 / 锁定·解锁 / 一键出售`；锁定格左下角画金色小锁、详情浮窗追加“状态 已锁定”行；
      一键出售弹出确认框（取消/确认出售，ESC 优先关确认框）；按钮为 Panel+Label 像素按钮，按悬停/禁用/高亮换色。
      出售/锁定通过 `SellOneRequested / SellStackRequested / ToggleLockRequested / SellAllRequested` 事件交给
      `MainWindow` 执行并立即存档，再调用 `InventoryView.Refresh` 原地刷新（保留选中、滚动、排序筛选）。
    - 存档 v2：`InventorySave.CurrentVersion = 2`，顶层新增 `gold`、物品新增 `locked`；`InventoryLoadResult.Gold`；
      `Save(items, gold, out error)`。v1 存档缺省金币 0、未锁定，可直接读取；守卫规则不变。
    - 金币可在商店逐级升级鱼竿和浮漂，也可补充鱼饵。
13. **存档校验、数值上限与保存失败处理（2026-12-22 评审修复）**
    - 存档严格校验：`InventorySave.Load` 用 `JsonDocument` 校验顶层结构（根为对象、`version` 为 ≥1 的整数、`items` 为数组、
      v2 必须含整数 `gold`）；`{}`、`items: null`、缺字段或字段类型错误一律 `Corrupt`。条目字段类型错误、空 Id、
      数量 ≤0 或超过上限、单价越界、重复格合并后超过上限均计入 `DroppedItemCount` 并返回 `Recovered`；
      金币为负或超过上限时夹取到 0~`MaxGold` 并标记 `GoldAdjusted`。`InventoryStore` 对 `Corrupt`
      （备份名 `.corrupt-<时间>.bak`）与 `Recovered`（`.recovered-<时间>.bak`）都先 `TryBackup` 原文件，
      备份成功才允许覆盖；备份失败禁止保存。`MainWindow` 启动后以顶部横幅与日志明确提示备份/恢复结果。
    - 统一上限与溢出保护：新增 `InventoryLimits`（单格 `MaxStackCount = 999999`、单价 `MaxUnitPrice = 999999`、
      金币 `MaxGold = 999999999`）；`InventoryItem.TotalValue`、库存统计与出售收入改用 `long`。`Add` 合并超上限抛
      `InvalidOperationException` 且不修改状态；`Sell` 先以 `long` 计算收入并检查 `MaxGold - Gold`，失败保留库存与金币；
      `SellAllUnlocked` 改为 `TrySellAllUnlocked(out long gained)`，总额超上限整次失败；`InventorySave.Save` 拒绝越界
      金币/物品/合并超上限且不覆盖原文件；`InventoryService.Load` 过滤非法/越界条目并夹取金币。
    - 保存失败处理：新增纯 C# `InventorySaveSession`（待保存标记、`LastError`、2s→4s→8s→10s 退避重试、禁止写入判断）。
      `MainWindow` 入库/出售/锁定后立即保存，失败时顶部横幅显示“尚未保存，正在重试…”或“尚未保存：存档无法写入”，
      每帧推进重试并在成功时输出补存日志；读档失败/版本过高/备份失败时持久显示“存档…：本次无法保存”。
      托盘退出时先立即重试，仍失败则展开主界面弹出确认框（取消 / 重试保存 / 仍然退出，ESC 取消），避免误以为已保存而退出；
      出售或入库因上限失败时横幅提示且保持原状态。
14. **评审修复：读取失败判定、退出弹窗输入、图鉴丢弃备份与普通鱼等待覆盖（2026-12-23）**
    - 存档缺失判定：`InventorySave.Load` 不再先调用 `File.Exists`（权限不足或路径不可读时它会静默返回 false），
      改为直接 `File.ReadAllText` 并按异常分类：仅 `FileNotFoundException` / `DirectoryNotFoundException` 返回 `Missing`；
      其余 `IOException` / `UnauthorizedAccessException` / `NotSupportedException`（含无读取权限、同名目录占用）返回 `ReadFailed`，
      由 `InventoryStore` 禁止本次会话覆盖原存档。
    - 退出确认框：`UpdateQuitDialog` 每帧与 `CloseQuitDialog` 同步 `FishingGameplay.SyncPointerBaseline()`，
      弹窗期间冻结状态机时仍跟踪主按钮基线，取消/ESC 关闭时仍按住的鼠标不会被下一帧当成新的场景按下沿。
    - 图鉴异常记录备份：`InventorySave.Load` 只做结构校验，无法识别未知鱼种/场景；`CompendiumService.LoadFrom` 丢弃条目后，
      `MainWindow.ProtectDiscardedCompendium` 调用 `InventoryStore.ProtectCompendiumBeforeOverwrite`：本次会话尚无备份时先复制为
      `inventory.json.compendium-<时间>.bak`（已有备份则复用），备份失败设置禁止保存并提示“图鉴异常且备份失败：无法保存”。
    - 普通鱼等待覆盖：`tools/import_fish_catalog.py` 对未设置 `fight_override` 但配置了 `wait_override_seconds` 的鱼种也写出
      `WaitMinSeconds` / `WaitMaxSeconds`（直收类禁止等待覆盖）；`tools/check_fish_catalog.py` 核对生成资源与 JSON 逐鱼等待设置一致。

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

### 2026-12-21 第 8 轮（春溪塘版试玩反馈：蓄力条来回摆动 / 移除底部提示窗口 / 遛鱼仪表缩小到人物身后）

- 用户反馈：① 蓄力力度条不能只涨不跌，改为来回涨跌、玩家看准时机松开；② 移除主界面底部的提示窗口；③ 遛鱼时仪表挡住池塘，改小并合理安排位置（如放到人物背后）。本轮只改代码，不动素材与画面资源。
- 核心（`FishingSession`）：`Charging` 由递增封顶改为三角波——单程 `CastChargeSeconds=1.1s`，0→1→0 循环往复；松开时锁定当前力度并线性映射落点距离（`MinCastPowerT` 最小落点保护不变）。`ChargePower` 逐帧按相位时间求值，大间隔仍只推进 `MaxStepSeconds`。
- 布局（`MainWindow` + `project.godot`）：删除底部操作区（`16,300,288,88`、`note.png` 加载、状态/提示文字与失败原因文案）；视口与窗口 320x400 → **320x300**，窗口轮廓改为「标题栏 + 场景」两块圆角矩形；游戏操作区 = 场景。蓄力条移到场景内底部 `(52,208,184,16)`（相对场景左上角；缩放/位置常量在 `MainWindow` 顶部）。
- 遛鱼仪表：`FightGaugeView` 整控件 `Scale=0.45`（约 48x92），位置在场景右上角 `(235,5)`，并挂在 `PondEffectsView` 之前——人物精灵画在仪表前面，形成“人物身后”的层次；不遮挡池塘。遮挡核算：人物帽子只在仪表左下角压住边框和进度条最底部一小块（进度 0~3%、约 1/3 条宽），初始进度 25% 及以上、接鱼条、鱼标记、“!”均完整可见。
- 验证：`dotnet build FinTale.csproj` 0 警告 0 错误；核心测试 10/10 通过（蓄力用例改为往返摆动：满力/回零/长按反复摆动、去程与回程半力一致、轻点最小落点保护；`大间隔` 等其余用例回归）；无头冒烟 exit 0；带窗口临时截图核对 idle / 蓄力去程 45% / 蓄力峰值 100% / 抛竿 / 落水 / 鱼讯“!” / 遛鱼 / 冲刺预警“!”：窗口 320x300、无底部面板、力度条在场景底部、仪表在右上角人物身后且“!”可辨（临时截图脚本已删除）。
- 未改动：`assets/art/spring/`（`note.png` 保留但不再加载）、`docs/previews/spring.png`（旧版界面预览图，仅更新了图注说明）。

### 2026-12-21 第 9 轮（移除托盘「显示 / 隐藏浮窗」）

- 用户要求：移除托盘的显示/隐藏浮窗功能。托盘菜单只保留「退出 FinTale」；删除 `TrayController.ToggleWindowRequested`、
  `MainWindow.ToggleWindowVisibility`、`DesktopWindow.ToggleShown/_shown` 以及 `NativeWindow` 的 `ShowWindow` /
  `IsWindowVisible` 调用和相关常量。
- `dotnet build FinTale.csproj`：0 警告 0 错误；核心测试 13/13 通过；无头/带窗口冒烟 exit 0（`[Desktop]` 与 `[Game]` 日志正常，无报错）。
- docs：run.md / acceptance-t1.md（第 9 项标注已移除）/ acceptance-t2.md（第 16 项去掉托盘隐藏）/ known-issues.md 同步。

### 2026-12-21 第 10 轮（夹取改按可见轮廓：悬浮球可贴屏幕任意边缘）

- 用户反馈：悬浮球拖不进屏幕左侧约 250px 的红色区域。原因：夹取用整个 320×300 窗口矩形，球在窗口内
  `(256,192,48,48)`，左侧 256px 透明边距成了隐形墙（顶部 192 / 右 16 / 下 60 同理）。
- 改动：`DesktopWindow` 新增 `RegionBoundsClient` / `ClampByVisibleRegion`，拖动、环境变化重夹、
  `MoveLogicalPointToScreen`、`CenterWindowOnLogicalPoint` 改为按当前 `_regions` 外接矩形选屏并夹取；
  `SetRegions` 切换轮廓后立即重夹；`MainWindow.SetExpanded` 改为先切轮廓再回锚点（收起时按球轮廓夹取才能回到按下位置）。
- 验证：`dotnet build FinTale.csproj` 0 警告 0 错误；核心测试 14/14 通过；无头 / 带窗口冒烟 exit 0。
  临时自测钩子（`FINTALE_CLAMP_SELFTEST=1`，已移除）10/10：球轮廓贴左缘 (-276,284)→(-256,284)、
  远景 (-5000,-900)→(-256,-192)、右下越界→(1616,792)、轮廓内不动；场景轮廓贴左/右下夹取；
  `MoveLogicalPointToScreen` 贴左缘、`CenterWindowOnLogicalPoint`、展开/收起轮廓切换均符合预期。
  真实鼠标注入拖动（部分被用户同时操作干扰，干净的几段）：拖到 x=-300 后窗口 (-256,84)、球 [0,48]×[276,324]
  贴住主屏工作区左缘（旧逻辑球左缘最左只能到 256）；贴边点击展开 scene=[0,162]–[288,398] 不出屏，
  离开后收起回到按下位置 (24,300)。
- 备注：测试时本机只接了主屏 1920x1080（副屏未接入），跨屏待副屏接回后按验收表第 12 项复测。
  预期行为：球心越过屏幕边界即切入另一屏；贴缝处球最多跳动一个球宽（48px，始终完整落在所选屏工作区内）；
  显示器错位形成的无屏空洞区域按最近屏夹取。

### 2026-12-21 第 11 轮（鱼篓库存第一阶段：点击篮子开库存 + 自动入库 + 本地 JSON 存档）

- 按用户库存方案实现第一阶段：新增 `scripts/inventory/`（`InventoryItem`、`InventoryService`、`InventorySave`）与
  `scripts/ui/InventoryView.cs`、`scripts/ui/InventorySlotView.cs`；`FishingGameplay` 增加成功渔获事件
  `CatchCaught` 与 `SyncPointerBaseline`；`NativeWindow`/`DesktopWindow` 增加 ESC 原生轮询与 `WM_MOUSEWHEEL` 钩子累计；
  `MainWindow` 接入鱼篓悬停/点击、面板交互、钓鱼冻结、自动入库与存档读写。界面为代码绘制的像素木牌占位（沿用结算卡片配色，
  鱼图与品质星标使用现有素材），待用户后续替换正式界面素材。
- `dotnet build FinTale.csproj`：0 警告 0 错误；核心与库存测试 `dotnet run --project tests/FinTale.Tests.csproj`：
  **18/18 通过**（新增 4 项：堆叠与统计、按鱼种分组/品质降序、JSON 往返与缺失/损坏容错/重复格合并、`TryRemove`）；
  带窗口 `--import` exit 0（新脚本生成 `.uid`）；无头冒烟 exit 0；带窗口冒烟 exit 0；`[Inventory] 鱼篓：0 格... path=...` 日志正常。
- 临时验证钩子（已删除）核对：
  - 实机渲染：鱼篓悬停微光、4 格示例面板（共 14 条 / 价值 551 金币）与悬停详情浮窗、空鱼篓提示 + 6 个占位格、
    10 格时滚动条与滚动后的格子裁切均正常；截图核对过程中把品质星标从原图左下 24×24 区域裁出显示，并加高详情浮窗避免两行描述被裁。
  - 逻辑与输入通路：`HandlePress` 命中测试（关闭按钮 / 面板内 / 面板外 / 格子）通过；`autoopen` 打开后光标移出窗口不再收起为悬浮球，
    `keybd_event` 触发 ESC 关闭且不误触抛竿；`PostMessage(WM_MOUSEWHEEL)` 经 WndProc 钩子累计（delta=-120）并驱动滚轮滚动成功；
    临时钩子驱动一次成功遛鱼后日志依次出现 `[Game] 结算：成功` → `[Inventory] 入库：鲤鱼（银星）×1 → 该格 ×1；共 1 条，价值 37 金币`，
    `%APPDATA%\FinTale\inventory.json` 生成且内容正确，重启日志读取为 `鱼篓：1 格，共 1 条，价值 37 金币`。
  - 说明：本轮测试期间桌面有用户同时操作鼠标/键盘，直接注入鼠标的点击流程多次被移动的物理光标干扰，故改用上述钩子与
    `PostMessage`/`keybd_event` 验证各通路；真实鼠标“点击篮子打开 / 点击关闭按钮 / 点击面板外关闭”待实机确认。
- 备注：测试期间同一工作区另有并行改动（托盘切换男女角色、`MainWindow` 角色偏好读写、女角色贴图）落盘；发现
  `tray.GenderChanged += SetFemaleCharacter` 与 `Action<bool>` 委托不匹配导致编译失败，已改为
  `tray.GenderChanged += isFemale => SetFemaleCharacter(isFemale);`（仅此一处，未改动其角色功能）。

### 2026-12-22 第 12 轮（主界面透明边距优化：窗口与场景等大）

- 用户反馈：主界面四周（左/右各 16px、上 12px、下 52px）透明空白过大，要求优化。
- 改动：视口/窗口 320×300 → **288×236**（`project.godot`）；`MainWindow.SceneRect` 改为 `(0,0,288,236)`，
  场景、动效、鱼线浮标、力度条、拉鱼条、结算与鱼篓均按 `SceneRect` 定位，自动贴合整个窗口；收起态悬浮球
  改为场景局部 `(240,180,48,48)`（与原 320×300 窗口内 `(256,192)` 相对场景的位置一致）。
- 验证：`dotnet build FinTale.csproj` 0 警告 0 错误；核心与库存测试 18/18 通过；带窗口冒烟
  `rect=(1608,772),(288,236)`、`client=(288,236)`、`logical=(288,236)`、`scale=(1,1)`，无报错；
  临时展开预览（已移除）截屏确认展开态画面正好铺满 288×236 窗口、四周无透明边距；收起态截屏确认窗口仍为
  288×236、仅右下角悬浮球可见（其余透明区域由窗口轮廓裁掉）。

### 2026-12-22 第 12 轮（鱼篓详情浮窗布局：修复文字行与分隔线重叠、调整间距）

- 用户反馈：鱼的详情浮窗里「数量」上方间隔过多，「总价」与下方分隔线重叠。
- 根因：`InventoryView.AddLabel` / `InventorySlotView` 先设 Label 的 `Size`、后加 `font_size` 主题覆盖，
  Label 会被默认 16 号字的最小高度（约 23px）撑高且不再缩回；设计 14px 的数据行实际占 23px，
  文字比设计位置偏低约 4px，三行数据相互挤压，最后一行压过暗分隔线，而首行与标题线之间空出一截。
- 改动：`InventoryView.AddLabel` 与 `InventorySlotView` 的数量标签改为入树后设 `Size`（字号覆盖已生效）；
  `InventoryView` 详情浮窗改为动态排版（`LayoutTooltip` / `CountDescriptionLines` / `PlaceTooltipRow`）：
  行高取字体实际行高、按 `GetMultilineStringSize` 预算描述行数并自适应浮窗高度（删除固定 `TooltipHeight`，
  位置夹取改用实际高度）。本机字体（9 号行高 13、12 号行高 17）下节奏为：标题 6、亮线 26、三行数据 31/46/61、
  暗线 79、描述 84 起，行距统一 15、总价到暗线 8px、描述底到边框 7px；鲢鱼（2 行描述）浮窗高 119、鲤鱼（1 行）高 103。
- 验证：`dotnet build` 0 警告 0 错误；核心与库存测试 18/18 通过；无头 / 带窗口冒烟 exit 0；
  临时预览钩子截图核对鲢鱼 / 鲤鱼浮窗排版与格子数量角标（已删除钩子与临时截图）。

### 2026-12-22 第 13 轮（修复托盘切换女角色失败 + 托盘图标换新）

- 托盘图标：`TrayController` 改为加载 `res://assets/art/spring/app-icon.png`（原仍指向 `assets/placeholder/icon.svg` 旧占位图）。
- 女角色切换失败根因：`assets/art/spring/floating-ball-female.png`（23:18 新增）没有 `.import` 和 `.ctex`，运行时
  `GD.Load<Texture2D>` 报 `No loader found for resource` 并返回 null，`FloatingBallView._atlas` 被置空，收起态悬浮球消失。
  托盘菜单与 `GenderChanged → MainWindow.SetFemaleCharacter` 通路本身正常（日志可见已触发，`settings.cfg` 写入 `female=true`，
  场景人物 `angler-female.png` 已导入可用）。
- 处理：带窗口执行 `--import`，生成 `floating-ball-female.png.import` 与对应 `.ctex`；无头启动（读取 `female=true`）日志无报错。
  新增或替换 `assets/` 素材后需先导入再运行（见 `docs/run.md`）。
- 注意：`floating-ball.png` 与 `floating-ball-female.png` 只有第 1 行（待机休息 8 帧）人物不同（男棕发 / 女金发），
  其余 5 行状态图完全相同，展开后的场景人物由 `angler.png` / `angler-female.png` 切换。

### 2026-12-22 第 14 轮（托盘菜单：男女角色两项合并为单一切换项）

- 用户建议：托盘的「男角色 / 女角色」两个单选项收起来做成性别切换功能。
- 改动：`TrayController` 移除 `IdMale` / `IdFemale` 与 `UpdateGenderChecks`，改为单项 `IdToggleGender`，
  文案随状态刷新为 `切换角色（当前：男）` / `切换角色（当前：女）`，点击即翻转 `_isFemale` 并通过 `GenderChanged` 通知
  `MainWindow.SetFemaleCharacter`；菜单由 4 行（2 单选项 + 分隔线 + 退出）缩减为 3 行（切换项 + 分隔线 + 退出）。
- 对外接口不变：`SetFemaleSelected(bool)`、`GenderChanged`、`QuitRequested` 保持原样，`MainWindow` 无需改动。

### 2026-12-22 第 15 轮（评审修复：读档失败覆盖 / 多实例覆盖 / 悬浮球误触）

- 对应评审三项：① 存档读取失败后后续钓鱼覆盖原存档；② 同时启动两个游戏互相覆盖库存；③ 在其他窗口按住鼠标经过悬浮球误触拖动或展开。
- 改动：`InventorySave` 返回结构化读档结果并新增损坏备份与按进程临时文件；新增 `InventoryStore` 守卫并在 `MainWindow.LoadInventory / OnFishCaught` 接入；
  新增 `SingleInstanceGuard`（命名 Mutex）并在 `MainWindow._Ready` 最先获取、`_ExitTree` 释放；`UpdatePresence` 改为按按下沿触发并初始化 `_uiPrevPrimaryDown`。
- 验证：`dotnet build FinTale.csproj` 0 警告 0 错误；`dotnet run --project tests/FinTale.Tests.csproj` **21/21 通过**
  （新增 3 项：损坏存档先备份再覆盖+缺失存档新建、版本过高/独占读取失败禁止覆盖原文件、单实例互斥与释放后重获）；
  带窗口 `--import` exit 0（生成 `InventoryStore.cs.uid`、`SingleInstanceGuard.cs.uid`）；
  无头双实例冒烟：首实例正常读档（日志 `鱼篓：8 格，共 12 条 ... 自动保存=开启`），第二实例仅输出
  `[App] 已有 FinTale 实例在运行，本次启动退出…` 后退出，未读取存档。
- 未覆盖：悬浮球误触为代码路径修复，需实机鼠标确认；损坏/版本过高/读取失败存档场景由自动测试使用临时目录覆盖，未改动用户真实 `%APPDATA%\FinTale\inventory.json`。

### 2026-12-22 第 16 轮（鱼篓库存第二阶段：出售/金币/收藏锁定/排序筛选）

- 按用户确认的方案实现：单独出售可选 1 条/整格；一键出售全部未锁定格并二次确认；整格锁定；
  面板顶部紧凑按钮循环切换排序（默认/单价/数量/总价）与筛选（全部/普通/银星/金星/铱星/未锁定）。
- 改动：新增 `scripts/inventory/InventoryQuery.cs`；扩展 `InventoryItem`（`Locked`）、`InventoryService`
  （`Gold`、`Sell`、`SellAllUnlocked`、`SetLocked`、`SellableCount/SellableValue`、`Load(items, gold)`）、
  `InventorySave/InventoryStore`（v2 存档与金币参数）、`InventoryView`（顶部按钮、底部操作栏、选中态、
  确认框、锁定行）、`InventorySlotView`（选中边框与左下角像素锁）、`MainWindow`（出售/锁定事件、保存与日志）。
- 验证：`dotnet build FinTale.csproj` 0 警告 0 错误；`dotnet run --project tests/FinTale.Tests.csproj`
  **25/25 通过**（新增 4 项：出售/锁定/金币、一键出售跳过锁定、v1 旧存档兼容、排序筛选查询；原存档往返
  用例改为 v2 并校验金币与锁定）。
- 临时预览钩子（已删除）用样例库存渲染 6 张 288×236 截图核对：默认面板、锁定格悬停详情（含“状态 已锁定”）、
  选中格与按钮启用、一键出售确认框（共 17 条 / 预计 775 金币）、锁定格选中（卖1条/卖整格禁用、按钮变“解锁”）、
  筛选“普通”（显示 2 格、统计 共 9 条 / 价值 350 金币、筛选按钮高亮）；排版无重叠、无溢出。
- 未覆盖：完整游戏冒烟因用户当前已有 FinTale 实例在运行（单实例互斥）未能执行；需重启游戏加载新程序集后
  实机确认出售、锁定、确认框、筛选与存档 v2 写回。

### 2026-12-22 第 17 轮（启动画面与应用/托盘图标换新）

- 用户提供 `钓鱼物语像素徽标与应用图标.png`（左：像素徽标，右：圆角应用图标），要求替换启动界面与托盘图标。
- 素材（PIL 裁切，源图 1774×887 透明底）：
  - 应用/托盘图标：取右侧图标（bbox 358×364）居中补成正方形，LANCZOS 缩为 256×256，覆盖 `assets/art/spring/app-icon.png`
    （`project.godot` 的 `config/icon` 与 `TrayController` 托盘图标共用该文件，两处同步生效；原 128×128 旧图已替换）。
  - 启动画面：取左侧徽标（1202×549）缩至 272×124，居中排入 288×236 透明画布，新增 `assets/art/spring/boot-splash.png`。
- 配置：`project.godot` 打开 `boot_splash/show_image=true`、`boot_splash/image="res://assets/art/spring/boot-splash.png"`、
  `boot_splash/use_filter=false`、`boot_splash/minimum_display_time=2500`，`boot_splash/bg_color` 保持 `Color(0,0,0,0)`。
  Godot 4.8 启动画面直接 `ImageLoader::load_image` 读 PNG，默认 `stretch_mode=Keep` 按窗口（288×236）等比适配。
  用户反馈 1000ms 停留过短，实测窗口可见仅约 0.3–0.9 秒（引擎初始化消耗了大部分最短显示时间）；先调 3000ms（可见约 2.9 秒）后按用户意见定为 2500ms（实测可见约 2.3 秒）。
- 验证：带窗口 `--import` exit 0（新增 `boot-splash.png.import` / `.ctex`，`app-icon.png.ctex` 重新生成）；
  无头 8 帧与带窗口 180 帧冒烟均 exit 0；启动逐帧截屏确认透明底徽标在屏幕中央显示约 2.3 秒后收起为悬浮球；
  托盘溢出区截图确认新图标已显示。
- 注意：启动画面图按 288×236 排版，若以后改窗口尺寸需重排；停留时长由 `minimum_display_time`（毫秒）控制，当前 2500。

### 2026-12-22 第 18 轮（评审修复：异常存档保护 / 数值溢出 / 保存失败提示与退出提醒）

- 对应评审三项：① 异常存档（`{}`、`items: null`、非法数量条目）被当成 `Ok` 并可能被后续保存覆盖；
  ② 数量与金币 int 溢出导致负数/资产丢失；③ 保存失败无界面提示、无补存、退出无提醒。
- 改动：`InventoryItem`（`InventoryLimits`、`TotalValue` 改 long、`IsValidForStorage`）、`InventorySave`（JsonDocument
  严格校验、`Recovered` 状态、异常条目/金币夹取、`Save` 校验、备份 tag）、`InventoryStore`（`Recovered` 先备份、
  `BackupPath`）、`InventoryService`（上限检查、long 金额、`TrySellAllUnlocked`、`Load` 过滤）、新增
  `InventorySaveSession`、`InventoryView`（长整型统计/确认框）、`MainWindow`（保存状态横幅、定时补存、读档异常提示、
  退出确认框、上限失败提示）。
- 验证：`dotnet build FinTale.csproj` 0 警告 0 错误；`dotnet run --project tests/FinTale.Tests.csproj` **29/29 通过**
  （新增 4 项：异常存档严格校验、异常条目/越界金币先备份再恢复、上限与溢出保护、保存会话待保存/退避重试/禁止写入；
  原“重复格合并、无效条目忽略”用例改为校验 `Recovered` 与 `DroppedItemCount = 2`）。
- 未覆盖：完整游戏冒烟因用户当前已有 FinTale 实例在运行（单实例互斥）未能执行；新横幅/退出确认框为代码路径，
  未做窗口交互验证，需重启游戏加载新程序集后实机确认。

### 2026-12-22 第 19 轮（试玩反馈：蓄力提速与 MAX 更难 / 上鱼节奏保持 / 遛鱼后期加压）

- 用户反馈：① 抛竿力度条改快、让 MAX 更难；② 上鱼时间按当前差不多的节奏保持，先说明当前设定；③ 遛鱼后期增加难度，尤其难度大的鱼，让钓起来更有成就感。
- 上鱼时间（核对后保持不变）：抛竿飞行 0.45 秒后进入等待，随机 60–180 秒（均匀分布，平均 120 秒）后进入鱼讯；鱼讯窗口 7 秒内点击抬杆。调试版默认开启轻松测试会把等待改为 1–2 秒（`FINTALE_EASY=0` 可关闭，`FINTALE_WAIT_MIN/MAX` 可覆盖），正式节奏不变。
- 抛竿：`CastChargeSeconds` 1.1 → 0.8、峰值停留 0.1 → 0.05；峰值停留按审查建议纳入配置 `CastMaxHoldSeconds`（`FishConfig`、`FishDefinition` 抛竿导出组与三份 `data/*.tres` 同步，`FishingSession.ChargePowerAt` 从 `_cfg` 读取）。力度 ≥0.99 的 MAX 命中窗口由约 0.122 秒收窄到约 0.066 秒；`MaxCastThreshold=0.99` 与落点/品质规则不变。
- 遛鱼后期加压：`FishConfig`/`FishDefinition` 新增 `LateFightStartProgress`（默认 0.6）与 `LateFightSpeedBoost`（默认 0.35）；`FishingSession` 维护 `_latePressure`（进度过阈值后平滑上升、只升不降）与鱼时间线时钟 `_behaviorClock`，按 `1 + LateFightSpeedBoost × 强度` 加速 `FishBehavior` 采样；冲刺预警按倍率换算，实际预警时长不变（实测 0.675–0.7 秒）。tres 配置：鲤鱼 0.6 / +50%，鲢鱼 0.55 / +60%，鲫鱼 0.6 / +35%；`FishDefinition.ToConfig` 校验越界值。
- 验证：`dotnet build FinTale.csproj` 0 警告 0 错误；`dotnet run --project tests/FinTale.Tests.csproj` **30/30 通过**：新增「遛鱼后期」用例（未过阈值不加压、进度到 0.8 后时间线快于真实时间、加速参数越大倍率越高、进度回落加压不降）；蓄力用例断言单程 0.8 秒、MAX 窗口约 0.066 秒并在临时把 `CastMaxHoldSeconds` 调为 0.02 秒时验证窗口随之缩短；预警用例补充后期强加速（+60%）下预警仍约 0.7 秒；大间隔用例改为读取默认蓄力时长。临时数值模拟（已删除）显示后期加速对慢反应操作的成功率明显下降，简单跟踪策略仍可通过。
- 未覆盖：无头冒烟因用户当前已有 FinTale 实例在运行（单实例互斥）未能执行；需重启游戏加载新程序集后实机确认蓄力 MAX 手感和后期加压强度。试玩正式难度请设 `$env:FINTALE_EASY="0"`（可配 `FINTALE_WAIT_MIN=5`、`FINTALE_WAIT_MAX=8` 缩短等待）。

### 2026-12-22 第 20 轮（补齐图鉴奖励与进度反馈，对应审查报告第 3 项）

- 背景：审查报告指出全铱星进度/徽章、场景集齐印章、保底触发提示、80 格总进度展示缺失。
- 改动：
  - `CompendiumService`：`SceneProgress` 新增 `IridiumCount/IridiumTotal/BadgeEarned/StampEarned`（`normal_only` 直收物不参与铱星目标，目标为河流 24、海洋 30、地下河 20 共 74 格）；新增 `CollectionProgress` 与 `GetOverallProgress()`（总收集、全铱星、印章数、徽章数、`AllCompleted`）；`CompendiumUpdate` 新增 `StampEarned/BadgeEarned/AllScenesCompleted` 首次达成标记（印章/徽章由现有纪录推导，不新增存档字段）。
  - `FishPoolPicker`/`PickResult`：保底就绪但本段无可钓新鱼时返回 `GuaranteeHint`（前置/天气/时段下一可钓条件）；`FishDrawRequest.FishDrawResult` 与 `FishCatchPool` 透传 `UsedGuarantee/GuaranteeHint`；`FishingGameplay` 新增 `GuaranteeNotice` 事件。
  - `MainWindow`：顶部提示保底触发/待命条件（`[Game] 保底触发…` / `[Game] 保底待命…` 日志）；首次达成印章/徽章时提示「图鉴奖励：…」并记录日志；扩展 `DiscoveryReward`。
  - `FishingSettlementView`：结算卡奖励行支持解锁下一站、三场景 80/80、印章、全铱星徽章组合。
  - `CompendiumView`：底部新增总进度行「总收集 N/80 · 全铱星 N/74 · 印章 N/3 · 徽章 N/3」；场景提示行显示本场铱星进度或印章/徽章状态与解锁提示，末场景集齐显示「三场景图鉴完成 · 80/80」。
- 验证：`dotnet build FinTale.csproj` 0 警告 0 错误；`dotnet run --project tests/FinTale.Tests.csproj` **58/58 通过**（新增「图鉴：场景印章、全铱星徽章与 80 格总进度」「保底提示：待命条件与条件满足后兑现」两项，并在配置一致性用例中校验三场景可铱星格数 24/30/20）；无头 8 帧冒烟正常加载 77 鱼种 / 3 场景 / 80 格。
- 未覆盖：图鉴页底部新排版、结算卡奖励文案与保底横幅未实机截图核对，需窗口试玩确认无文字溢出；触发保底的完整游戏流程需实机试玩观察。

### 2026-12-22 第 21 轮（统一数值配置来源，对应审查报告第 4 项）

- 背景：审查报告指出难度、品质与时间规则在 JSON 草案与 C# 代码中分别维护，改配置容易漏改。
- 改动：
  - `docs/reference/stardew-fish/fintale-catalog.json` 的 `rules` 新增 `quality_names`；`tools/check_fish_catalog.py` 校验品质名称与顺序表等长。
  - `tools/import_fish_catalog.py` 新增 `write_rules_csharp()`：先校验 rules 结构，再由 JSON 生成 `scripts/fishing/FishingRules.Generated.cs`（use_time/use_weather、duplicate_limit、bite_seconds、initial_progress、perfect_rank_bonus、游戏日起止与时间轴换算常量、real_minutes_per_game_day、max_consecutive_same_weather_days、weather_codes、quality_order/quality_names/quality_percent、profiles、behavior_modifiers），重复执行结果一致。
  - `FishingRules.cs` 改为 `partial`，删除手工规则表仅保留标识常量与逻辑；`ProfileForDifficulty` 改为遍历生成表按 `MaxDifficulty` 判定，不再硬编码 30/50/70/90/110。
  - `DifficultyPresets.FightBaseline.Create()` 的等待、鱼讯、初始进度与难度档位字段改读 `FishingRules` 生成表（原数值与 easy 档/规则一致）；`FishConfig.BiteWindowSeconds`、`FightInitialProgress` 引用规则常量；`ItemQuality.Names` 与 `FishingRules.QualityNames` 共用同一份。
  - `RulesMatchCatalogJson` 补充 `quality_names`、时钟分钟/时间轴常量校验，失败提示改 JSON 后需重新运行导入脚本。
- 验证：`python tools/import_fish_catalog.py` 后 `data/*.tres` 哈希不变、生成文件再跑一次哈希不变；`python tools/check_fish_catalog.py` 通过；`dotnet build FinTale.csproj` 0 警告 0 错误；`dotnet run --project tests/FinTale.Tests.csproj` **58/58 通过**；无头 8 帧冒烟因当前已有 FinTale 实例在运行（单实例互斥）未能执行。
- 后续：修改数值只改 JSON 草案并重跑 `import_fish_catalog.py`；新增规则字段时在生成器补映射并同步测试校验。

### 2026-12-22 第 22 轮（复审修复：重复钓获徽章结算、图鉴双进度、保底完整条件、文档与节奏复核）

- 对应复审 5 项：
  1. 全铱星徽章结算反馈遗漏：`MainWindow.OnFishCaught` 在 `NewDiscovery` 之外，遇到 `StampEarned / BadgeEarned / AllScenesCompleted` 也生成 `DiscoveryReward`；`DiscoveryReward` 新增 `NewDiscovery`，`FishingSettlementView` 对重复钓获补齐徽章显示「全铱星达成」、铱星进度与「全铱星徽章」奖励行。
  2. 集齐鱼种后铱星进度消失：`CompendiumView.BuildInfoText` 在集齐后同时保留印章/徽章与铱星进度（如「已获印章 · 铱星 10/24」），三场景完成行也附全铱星进度。
  3. 保底提示：`FishPoolPicker.BuildGuaranteeHint` 改为输出「鱼名 · 完整天气/时段/前置条件」，24:00 作为游戏日终点显示；`FishingGameplay` 顶部提示改为「保底待命 · 鲶鱼 · 雨天 06:00–24:00」格式；同步更新自动测试断言。
  4. 过期文档：更新 `docs/run.md`、`docs/fish-balance-plan.md` 中“时间天气未启用”的描述；`tools/check_fish_catalog.py` 生成说明改为“当前已启用时段天气，表中概率为关闭筛选的基准值”，并重新生成 `docs/reference/stardew-fish/fintale-balance.md`（终点 00:00 统一显示为 24:00）。
  5. 正式节奏复核：按正式等待、4 次保底、已启用时段/天气与 40 分钟游戏日重新模拟 2,000 个种子：河流集齐中位数 88 竿，纯等待中位数约 144.5 分钟（80% 约 111–188 分钟），计入遛鱼最短时间与每竿约 2 秒操作间隔后约 162 分钟（80% 约 124–210 分钟，约 4.1 个游戏日）；同模型关闭时段/天气复现旧口径 61 竿 / 93 分钟。结果写入 `docs/fish-balance-plan.md`。
- 验证：`dotnet build FinTale.csproj` 0 警告 0 错误；`dotnet run --project tests/FinTale.Tests.csproj` **58/58 通过**；`python tools/check_fish_catalog.py` 通过（77 鱼种 / 80 格 / 9 鱼池 / 4 种开关组合）。
- 未覆盖：结算卡「全铱星达成」与图鉴页新提示行未实机截图核对，需窗口试玩确认排版；正式节奏为模拟值，仍需真人试玩校准。

### 2026-12-22 第 23 轮（第 22 轮界面改动的窗口截图核对：图鉴徽章提示行折行溢出）

- 背景：第 22 轮遗留「结算卡『全铱星达成』与图鉴页新提示行未实机截图核对」。本轮用临时 C# 探针（`PreviewProbeTemp.cs` + 临时 GDScript，核对后已删除）在 288×236 真实窗口下实例化 `CompendiumView` 与 `FishingSettlementView` 截图核对。
- 结果：
  - 结算卡（河流 26/26、铱星 24/24，重复钓获鲶鱼铱星）：标题「全铱星达成」、右上「河流 铱星 24 / 24」与进度条、底行「全铱星徽章」均单行完整显示，无溢出。
  - 图鉴页：集齐未全铱星「已获印章 · 铱星 10/24 · 已解锁海洋图鉴」（158px）单行正常；海洋未开放态与非当前钓场的「钓场暂未开放 · 铱星 0/30」正常；末场景「三场景图鉴完成 · 80/80 · 铱星 74/74」（146px）可单行放下。
  - 发现问题：全铱星后提示行「印章+全铱星徽章 · 铱星 24/24 · 已解锁海洋图鉴」超出 `_infoLabel` 166px 行宽折成两行（标签高 20px，两行约 26px），第二行「洋图鉴」压到面板底边；同结构缩短版「全铱星徽章 · 铱星 24/24 · 已解锁海洋图鉴」字体实测 167px，同样超出。
- 修复：`CompendiumView.BuildInfoText` 徽章状态改用与总进度行一致的简称「印章+徽章 · 铱星 24/24」（整行 163px），重新截图确认单行完整显示；`docs/run.md` 对应文案同步。
- 验证：`dotnet build FinTale.csproj` 0 警告 0 错误；`dotnet run --project tests/FinTale.Tests.csproj` 58/58 通过；`python tools/check_fish_catalog.py` 通过（77 鱼种 / 80 格 / 9 鱼池）；临时探针已删除后再次编译通过；核对截图留在 `.screenshots/.tmp/review-*.png`。
- 仍未覆盖：正式节奏（第 22 轮第 5 项）为 2,000 种子模拟值，需真人按正式等待试玩校准；保底待命顶部提示（如「保底待命 · 鲶鱼 · 雨天 06:00–24:00」）的横幅排版未单独截图，仅确认文案由第 22 轮的自动测试覆盖。

### 2026-12-23 第 24 轮（正式版等待时间上限压缩到 30 秒）

- 用户反馈：正式版本上鱼等待时间控制到 30 秒以内，避免玩家等太久；玩家不会长时间关注，游戏难点应放在遛鱼而不是等待时间上。
- 改动：
  - `docs/reference/stardew-fish/fintale-catalog.json`：`rules.profiles.wait_seconds` 全部压缩为直收 5–10、简单 8–16、普通 10–20、较难 12–24、困难 15–27、极难 18–30 秒（档位仍按难度小幅递增，上限 30 秒）；鲤鱼、鲢鱼 `wait_override_seconds` 60–180 → 8–16 / 10–20（对齐简单 / 普通档）。
  - 重新运行 `python tools/import_fish_catalog.py`：同步 `scripts/fishing/FishingRules.Generated.cs`、`data/fish_carp.tres`、`data/fish_chub.tres`；未引用旧资源 `data/fish_crucian.tres` 等待同步改为 8/16。
  - `tools/import_fish_catalog.py` 与 `tools/check_fish_catalog.py` 新增 30 秒上限校验（档位、等待覆写、逐鱼有效区间），后续配置超限直接失败；`docs/reference/stardew-fish/fintale-balance.md` 重新生成并注明等待上限。
  - `FishConfig` 默认等待改读 `FishingRules.Profiles[FishProfiles.Easy]`（不再硬编码 60/180）；`tests/Program.cs`、`tests/FishingCatalogTests.cs` 同步断言（所有档位 ≤30 秒、直收 5–10 秒、显式覆盖用例改为 12–24 秒）。
  - 文档同步：`README.md`、`docs/run.md`、`docs/development-plan.md`、`docs/acceptance-t2.md`、`docs/fish-balance-plan.md` 的等待数值与说明。
- 节奏重算：同一 2,000 种子模型（每个力度段集齐、4 次重复保底、时段/天气筛选、40 分钟/游戏日、全成功、每竿约 2 秒操作间隔）下，河流集齐中位数约 240 竿；纯等待中位数约 56.9 分钟（中间 80% 约 33.8–99.1 分钟）；计入遛鱼与操作约 101.6 分钟（中间 80% 约 60.9–179.2 分钟，约 2.5 个游戏日）；此前 25–180 秒配置为约 162 分钟 / 4.1 个游戏日。等待缩短使单竿周期由约 100 秒降到约 25 秒，但受雨天/夜间窗口限制，集齐所需竿数变多。
- 验证：`python tools/import_fish_catalog.py`、`python tools/check_fish_catalog.py` 通过；`dotnet build FinTale.csproj` 0 警告 0 错误；`dotnet run --project tests/FinTale.Tests.csproj` 58/58 通过。
- 未覆盖：无头冒烟/实机未执行，等待新旧节奏与遛鱼手感需重启游戏后实机确认。

### 2026-12-23 第 25 轮（评审修复：读取失败误判、取消退出误触、图鉴丢弃备份、普通鱼等待覆盖）

- 对应评审四项：
  1. **[高] 读取失败误判为没有存档**：`File.Exists` 在目录无读取权限等错误下返回 false；改为直接读取并按异常区分
     `Missing`（仅文件/目录不存在）与 `ReadFailed`（权限、I/O、同名目录占用等），读取失败会话继续禁止覆盖原存档。
  2. **[中] 取消退出可能误触钓鱼**：退出弹窗期间每帧同步 `FishingGameplay` 主按钮基线，关闭弹窗时再同步一次，
     按住取消/ESC 关闭后的鼠标状态不会被当成场景新按下。
  3. **[中] 丢弃异常图鉴记录前没有备份**：`CompendiumService.LoadFrom` 忽略未知鱼种/场景后，由 `InventoryStore`
     先备份为 `.compendium-<时间>.bak` 才允许保存；备份失败禁止覆盖并显示横幅提示。
  4. **[中] 普通鱼单独设置等待时间不生效**：生成器对非 `fight_override` 的 `wait_override_seconds` 也写出
     `WaitMinSeconds` / `WaitMaxSeconds`；校验脚本核对生成资源与草案一致（直收类禁止等待覆盖）。
- 验证：`dotnet build FinTale.csproj -warnaserror` 0 警告 0 错误；`dotnet run --project tests/FinTale.Tests.csproj`
  **60/60 通过**（新增「存档读取：仅文件不存在按新游戏处理，无权限或不可读路径禁止覆盖」「存档 v3：丢弃未知鱼种/场景图鉴记录前先备份，备份失败禁止覆盖」；
  保存失败模拟改为读档后再用同名目录占位）；`python tools/import_fish_catalog.py`、`python tools/check_fish_catalog.py` 通过；
  临时副本中给鲷鱼（bream）加入 `wait_override_seconds: [12, 24]` 后生成资源含 `WaitMinSeconds = 12.0` / `WaitMaxSeconds = 24.0`，
  且删掉这两行后校验脚本报错，确认回归保护有效；仓库重新生成产物无额外差异。
- 未覆盖：退出弹窗取消/ESC 的鼠标状态为代码路径修复，未做窗口实机交互；存档读取权限场景用同名目录占位模拟（同属 `File.Exists` 返回 false、读取抛
  `UnauthorizedAccessException` 的路径），未改用户真实 `%APPDATA%\FinTale\inventory.json`。

### 2026-12-24 第 26 轮（启动页改为应用内显示在默认停靠位置；默认悬浮球改到右侧中间）

- 用户反馈：启动页显示在屏幕正中间与软件默认贴在屏幕边缘不一致；要求 ① 启动页显示在浮窗位置，启动时与主界面
  大小一致（288×236）、背景纯黑、启动图居中；② 默认悬浮球位置改为右侧中间（原来在底部，很难发现）。
- 原因与方案：Godot 内置 `boot_splash` 在引擎初始化阶段绘制，窗口按默认 `initial_position_type` 居中且脚本运行前
  无法改位置，因此关闭内置启动画面（`project.godot`：`boot_splash/show_image=false`、`bg_color` 保持
  `Color(0,0,0,0)` 避免早期底色闪烁，移除 `boot_splash/image`、`use_filter` 与 `minimum_display_time`），改由
  `MainWindow` 自绘启动页：`BuildSplash` 在根节点下叠一张 `ColorRect` 纯黑底 + `boot-splash.png` 全尺寸 `TextureRect`
  （徽标图原尺寸居中，最近邻过滤），`BeginSplash` 显示启动页并切到主界面轮廓 `MainRegions`（圆角 12，与展开态同形），
  期间 `_Process` 只更新按键/ESC/滚轮基线后提前返回（点击不展开、不触发拖动）；以 `Time.GetTicksMsec()` 计时
  `SplashDurationMs = 2300`（原内置启动画面 2500ms 实测可见约 2.3 秒），到时 `UpdateSplash` 隐藏启动页、切回
  悬浮球轮廓并 `SyncPointerBaseline`，打印 `[Splash] 启动画面结束，显示悬浮球`。
- 默认停靠：`DesktopWindow` 移除 `PlaceAtDefaultCorner` / `DefaultCornerMargin`，新增
  `PlaceAtDefaultRightMiddle(Rect2 logicalVisibleRect)` 与 `DefaultEdgeMargin = 24`：按给定逻辑矩形（收起态为
  `BallRect`）换算客户区物理像素，把其右缘放到主显示器工作区右缘左 24 物理像素、垂直居中（工作区不足时按该矩形
  `ClampToWorkArea` 夹取，不依赖当前 `_regions`）；`MainWindow._Ready` 在 `ApplyMode(false)` 后调用它，待玩法与图鉴
  初始化完成后再 `BeginSplash()`（避免初始化耗时计入启动页展示时长）。`[Desktop]` 日志移到该方法，仍打印
  `hwnd/exstyle/rect/client/logical/scale`。
- 验证：`dotnet build FinTale.csproj -warnaserror` 0 警告 0 错误；`dotnet run --project tests/FinTale.Tests.csproj`
  60/60 通过；无头冒烟（8 帧）exit 0；带窗口实测（主屏 1920×1080、工作区 1920×1032、缩放 100%）：
  - 启动日志 `[Desktop] rect=(1608, 312), (288, 236) client=(288, 236) logical=(288, 236) scale=(1, 1)`；
    启动页纯黑面板屏幕区域 `(1608,312)–(1896,548)`（288×236、圆角 12），徽标非黑像素 bbox 中心 `(1752,430)`
    与面板中心重合；全程高频抓屏对比屏幕中央旧位置 `(816,398)–(1104,634)` 差异为 0（窗口在场景就绪前透明不可见，
    无居中闪现）；启动页可见约 2.35 秒。
  - 结束后悬浮球占 `(1848,492)–(1896,540)`：右缘距工作区右缘 24px，球心 y=516 为主屏工作区垂直中点。
  - 交互：启动页期间点击球位不产生 `[Ball] 展开主界面`；结束后点击悬浮球正常展开（`[Ball] 展开主界面`），
    鼠标移开后收起回右侧中间（`[Ball] 鼠标离开，收起为悬浮球`）。
- 未覆盖 / 注意：高 DPI 与多显示器下的默认停靠未实机复测（逻辑沿用 `_logicalToClient` 物理像素换算与可见轮廓
  夹取）；场景就绪前（实测约 0.9 秒）Godot 仍会在屏幕中央创建透明主窗口，肉眼不可见但会短暂拦截该区域点击。
  文档同步：`README.md`、`docs/run.md`、`docs/pond-art.md`、`docs/acceptance-t1.md`（第 1 项按新默认位置标注待复测）。

### 2026-12-28 第 27 轮（代码审查修复：抛竿基准参数、鱼行为续生、存档与输入健壮性）

- 审查范围：`scripts/` 全部 C# 文件、`tests/`、`tools/` 与文档；构建 0 警告 0 错误、67/67 测试通过。以下按审查结论逐项修复：
  - `FishingSession` 的蓄力/落点/飞行时长/单步上限改为在构造时从基准配置捕获，不再随上一竿抽中的鱼变化（此前全部鱼种参数一致而未显现，现作为固定约束并由回归用例覆盖）；`FloatLevel` 越界夹取到合法档位，`Tackle.HalfHeight` 对浮漂索引同样夹取。
  - `FishBehavior` 时间线按 300 秒分块续生：`Sample` 超过已生成范围时按固定块长调用 `GenerateUntil`，同种子可复现且与帧率无关，长局（>5 分钟）鱼不再停在最后位置。
  - `FishDefinition.ValidateOverride` 补齐与 `ValidateFight` 一致的校验（天气、档位与难度分值一致性、行为标签、四档价格、尺寸），避免结算生成长度时因越界配置抛异常。
  - `FishingGameplay.TryEnvDouble` 拒绝负数与非有限值（NaN/Infinity），避免调试等待被污染为永不结束；`Tick` 日志按点击前阶段区分“抬竿成功，直收结算 / 进入遛鱼”，不再误记为“玩家收杆”。
  - 待保存状态只在重试到期的那一帧构造 `ExportSave` 快照，避免每帧深拷贝图鉴；结算鱼图按路径缓存，不再每帧 `GD.Load`。
  - ESC 响应用光标位于主窗口内作为前置条件，避免在其他程序按 ESC 误关面板/退出框。
  - `InventorySave.Save` 写临时文件后先 `Flush(flushToDisk: true)` 再替换原档。
  - `CompendiumService.LoadFrom` 在补齐解锁资格后校验上次场景，未解锁场景不再恢复为 `LastScene`；`MainWindow` 移除冗余的 `LoadFrom(null)` 并在用完后释放待恢复的读档对象。
  - 文档同步：README 测试数量（70 项，含 CI 段旧值 58 项）；托盘提示与 `project.godot` 描述移除「T1 原型」；`CONTRIBUTING.md` 与 `docs/run.md` 的纯 C# 清单补上 `scripts/audio/FishingCues.cs`；`docs/run.md` 注明 ESC 仅在光标位于主窗口内生效。
- 新增回归用例：抛竿基准参数与浮漂夹取、鱼行为 300 秒后续生、图鉴未解锁上次场景忽略（67→70 项）。
- 未在本轮处理（保留在审查记录中）：UI 格子全量重建与滚动列表节点复用（需窗口实测）、`tools/import_fish_catalog.py` 对生成资源反读旧版覆写参数的自举问题、时钟/偏好 `ConfigFile.Save` 的原子写入、滚轮依赖系统“滚动非活动窗口”设置。
- 验证：`dotnet build FinTale.csproj -warnaserror` 0 警告 0 错误；`dotnet run --project tests/FinTale.Tests.csproj` 70/70 通过；`python tools/check_fish_catalog.py` 通过。Godot 窗口交互改动（ESC 门控、鱼图缓存）未做实机复测。

### 2026-12-28 第 28 轮（代码审查修复：配乐选曲回落、覆写校验补齐与音频工程收尾）

- 审查范围：全部未提交改动（第 27 轮修复 + 音效/配乐/托盘接入）及关联模块、CI 配置与文档。审查基线：`dotnet build` 0 警告 0 错误、70/70 测试通过；第 27 轮 3 个新增回归用例在 HEAD 旧代码上反向验证全部变红（67 过 / 3 败）后回绿；隔离 worktree 重跑 `import_fish_catalog.py` 与 `check_fish_catalog.py` 后 `git status` 无差异。审查结论：P1 无，P2×2 修复如下，P3 文档与 `.cs.uid` 收尾；其余低价值项仅记录不改。
- 修复 P2-1（配乐选曲回落失效导致全场静音）：原 `BackgroundMusic.Sync` 在缺本钓场专属曲时固定选 `"theme"`，玩家只放部分分场曲目而未放 `theme` 时 `_tracks` 中没有该键，所有播放器淡出暂停，而托盘「背景音乐」仍勾选显示可用。现抽出纯 C# `MusicTracks.SelectKey`（`scripts/audio/MusicTracks.cs`），按「本钓场 → `theme` → `river`/`ocean`/`underground` 固定顺序 → 其余 key 字典序首个」选曲，空集返回 `null`；`BackgroundMusic` 调用该方法并更新类注释。
- 修复 P2-2（`FishDefinition.ValidateOverride` 漏检遛鱼参数）：补 `FishMargin`（`0 < FishMargin < 0.5`）与 `PullBurstStepsMin/Max`（`Min >= 1` 且 `Max >= Min`）校验。此前非法值会被启动校验放行，在抬竿 `Hook()` 创建 `FishBehavior` 时抛 `ArgumentException`（`Math.Clamp` 下限大于上限）或 `ArgumentOutOfRangeException`（`Random.Next` 下限大于上限）使本竿卡死。现有 `carp`/`chub` 值合法（0.1、2..4），全量 77 鱼启动校验通过。
- 回归反向验证（新用例先红后绿）：
  - 纯 C# 单测新增 `MusicTrackFallback`（注册名「配乐：缺专属曲或主题曲时回落到已有曲目且不静音」），`tests/FinTale.Tests.csproj` 链接 `MusicTracks.cs`（70→71 项）。在临时目录把 `MusicTracks` 换回旧逻辑后该用例如期失败；恢复后 71/71 通过。
  - 临时 Godot `SceneTree` 探针（`--script` 运行，不进主窗口、不读写玩家库存存档，验证后已删除并重新编译）直接驱动真实 `BackgroundMusic`（Dummy 音频驱动播放外部目录 WAV）与 `FishDefinition.ToConfig()`：旧代码上 8 项断言失败（只放 `underground.wav` 时在河流场景无可听播放器、只放 `river.wav` 时在海洋场景无可听播放器，外加 6 项非法 `FishMargin`/拉扯步数配置未拒绝），进程退出码 1；修复版 13/13 通过（另覆盖合法边界 `FishMargin=0.45`、`PullSteps 4..4`、`PauseAll` 后展开续播与全量目录校验），退出码 0，日志无 `ERROR`。
- P3 收尾与导入检查：`scripts/fishing/Tackle.cs` 补上漏交的 `Tackle.cs.uid`，新文件 `MusicTracks.cs.uid` 一并生成，`scripts/` 下 `.cs` 与 `.cs.uid` 恢复 1:1。执行 `--display-driver windows --rendering-driver dummy --audio-driver Dummy --path . --import`（退出码 0，日志 0 条 `^ERROR:` / `SCRIPT ERROR:`），对比导入前后 `git status`，除两个 `.cs.uid` 外无新增未跟踪文件、无已跟踪文件被改动。
- 文档同步：`README.md`（测试数 70→71、提示音清单补全、BGM 选曲回落规则、`audio/` 目录说明）；`docs/run.md`（纯 C# 清单加 `MusicTracks.cs`、覆盖范围与目录结构补 `audio/`、新增「音效与背景音乐」一节）；`CONTRIBUTING.md` 纯 C# 清单同步加 `MusicTracks.cs`。
- 仅记录未改：UI 格子重建与列表复用、`import_fish_catalog.py` 自举覆写、时钟/偏好 `ConfigFile.Save` 非原子写入、滚轮依赖系统设置（沿用第 27 轮记录）；`FishBehavior.Sample` 从头线性扫 `_segments` 且列表只增不减（正常一局无感）、300 秒固定分块边界可能截断单次拉扯后重起新段（仍同种子可复现且线段首尾相接）、写档 `Flush(true)` 的同步刷盘开销（注释已注明的断电保护取舍）。
- 验证：`dotnet build FinTale.csproj -warnaserror` 与 `dotnet build FinTale.sln` 均 0 警告 0 错误；`dotnet run --project tests/FinTale.Tests.csproj` 71/71 通过；`python tools/check_fish_catalog.py` 通过且生成文件无 diff；Godot 带窗口 dummy 导入与无头冒烟通过。窗口实机听感（循环接缝、音量配比）、原生托盘菜单实点、导出 Release 包后 exe 同级 `music/` 读取未实测（本机未装导出模板）。

## 待实机确认（T2 动效版复测关注点，详见 `docs/acceptance-t2.md`）

- 音效与配乐（第 28 轮新增，未实机听测）：托盘右键三档音效切换与重启保留、切静音/仅咬钩后尾音与环境声立即停；收起为悬浮球时只响咬钩、不补播其他提示音；雨天环境声叠加与开面板压低；往仓库 `music/` 只放 `underground.wav`（不放 `theme`）重启后，河流场景展开应能听到该曲并在咬钩时压低音量，同时核对导出后 `FinTale.exe` 同级 `music/` 读取。

- 待机动效（第 2 项）：人物呼吸、水面波光/涟漪/鱼影、花瓣、蝴蝶是否可见且不喧宾夺主（工作量：每帧几十个 `DrawRect/Arc`，可忽略）。
- 抛竿/鱼讯/上鱼动效（第 3 项）：蓄力后仰抖动、松手前冲、落水水花+涟漪、鱼讯大水花、成功鱼跃是否到位；动画幅度是否合适（常量在 `PondEffectsView.FisherOffset` 等）。
- 既有流程回归（第 4–19 项）：蓄力抛竿、等待、升降条、成功/失败、无暂停、不抢焦点。
- 鱼篓库存（第一阶段）：展开后把鼠标移到岸边鱼篓看微光；点击打开空鱼篓（提示文案 + 共 0 条 / 价值 0 金币）；
  分别用关闭按钮、点击面板外、ESC 关闭；等待鱼讯时打开鱼篓停留几秒确认鱼讯不会在打开期间出现、关闭后继续；
  钓上鱼后确认结算出现的同时自动入库，关闭结算后打开鱼篓看到对应鱼种/品质格与数量，退出重开确认仍在；
  多钓几竿凑出同鱼种不同品质后确认堆叠、排序与悬停详情，超过 15 格时试滚轮、拖动滚动条、点击轨道翻页。
  存档位置：`%APPDATA%\FinTale\inventory.json`（删掉该文件即重置鱼篓）。
- 鱼篓库存（第二阶段）：打开鱼篓点选一个未锁定格，确认底部“卖1条 / 卖整格 / 锁定 / 一键出售”变为可用；
  卖 1 条后看数量减 1、金币增加、日志出现 `[Inventory] 出售：...`；卖整格后该格消失；点“锁定”后格子左下角
  出现小锁、悬停详情显示“状态 已锁定”、卖1条/卖整格禁用、按钮变“解锁”；点“一键出售”核对确认框里的条数与
  预计金币（不含锁定格），取消/ESC 不卖、确认后未锁定格清空且金币增加；顶部“排序”与“筛选”逐次点击循环切换，
  核对显示顺序、筛选后的格子与底部统计；退出重开确认金币、锁定状态与库存都保留，旧 v1 存档能直接读取。
- 本轮修复复测关注点：① 在文件管理器按住文件或在文本里按住选字，拖过悬浮球再松开，不应拖走悬浮球或展开主界面；
  在悬浮球上正常点击展开、按住拖动仍生效。② 故意改坏 `inventory.json` 后启动，应生成 `inventory.json.corrupt-*.bak`
  备份且日志提示从空鱼篓开始；把 `version` 改为 99 后启动，应保留原文件、日志提示已停止自动保存，钓到鱼后原文件不变。
  ③ 已有实例运行时再次启动，新进程应立即退出，日志出现 `[App] 已有 FinTale 实例在运行…`。
  ④ 把 `inventory.json` 改成 `{}` 或 `items: null` 后启动：应生成 `.corrupt-*.bak` 备份并从空鱼篓开始，顶部横幅提示已备份；
  在存档里写入数量 0 / 超上限数量 / 负金币：应生成 `.recovered-*.bak` 并只载入可用条目；把 `version` 改为 99 或独占占用文件：
  应显示“存档…：本次无法保存”横幅且原文件不变。⑤ 写入失败（如把存档目录设为只读或占用）后入库/出售：顶部应显示
  “尚未保存，正在重试…”，解除后自动补存并消失；仍失败时从托盘退出应弹出确认框（取消 / 重试保存 / 仍然退出）。
  ⑥ 金币接近上限（可临时改存档为 `gold: 999999980`）时出售：应提示“无法出售：金币已达上限”，鱼和金币保持原值且不出现负数。
- 想调的地方：动效强度/密度在 `PondEffectsView`（波光数量 16、花瓣 6、蝴蝶 2、鱼影 2、水花数量等）；
  落点几何在 `MainWindow` 顶部常量；时长/数值在 `data/fish_crucian.tres`；鱼篓面板布局/配色/文案在 `InventoryView` 顶部常量与 `_Draw`。
