# FinTale 运行与构建说明

## 固定版本（T0）

以下命令均在仓库根目录执行。示例用 `$Godot` 代指 `Godot_v4.8-stable_mono_win64_console.exe` 的完整路径，按本机安装位置替换：

```powershell
$Godot = "<Godot 安装目录>\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64_console.exe"
```

| 组件 | 版本 | 位置 / 备注 |
| --- | --- | --- |
| 引擎 | Godot 4.8-stable（.NET / mono，official） | 官方安装包；编辑器 `Godot_v4.8-stable_mono_win64.exe`，命令行用同目录的 `Godot_v4.8-stable_mono_win64_console.exe` |
| .NET SDK | 10.0.x（Godot 4.8 要求 .NET 10+） | `dotnet --version` 查看，本仓库在 10.0.405 上验证 |
| 目标框架 | net10.0（GodotSharp 4.8.0 仅带 net10.0 程序集） | `FinTale.csproj`，`Godot.NET.Sdk/4.8.0` |
| 渲染 | Compatibility（`gl_compatibility`） | `project.godot` |
| 平台 | Windows x64 | 任务书首版范围 |
| 导出模板 | Godot 4.8-stable（.NET）导出模板 | CI / Release 自动下载；本地导出需安装到 `%APPDATA%\Godot\export_templates\4.8.stable.mono\`（约 1.2 GB） |

## 构建

C# 有改动后（首次也要先构建一次）：

```powershell
dotnet build FinTale.csproj
```

产物由 Godot.NET.Sdk 输出到 `.godot\mono\temp\bin\Debug\`，Godot 运行时从该目录加载程序集。

新增或替换资源后，如果运行提示资源未导入，用带窗口编辑器做一次导入（会短暂弹出编辑器窗口，导入完自动退出）：

```powershell
& $Godot --path . --import
```

注意：**不要加 `--headless`**。Godot 4.8.0 在 Windows 上以 headless 编辑器模式打开「工程根目录存在 .csproj」的工程时启动即段错误（`_unref dictionary.cpp:371`，空工程/无 csproj 不复现，带窗口编辑器正常，详见 `docs/known-issues.md`）。运行游戏时的 `--headless` 不受影响。

## 导出 Windows 版本

`export_presets.cfg` 定义 `Windows Desktop` 预设（x86_64、内嵌 PCK、仅调试版带控制台包装）；`FinTale.sln` 是 Godot 导出 C# 项目必需的解决方案文件，不要删除。导出产物为 `build/FinTale.exe` 与 `build/data_FinTale_windows_x86_64/`（随包 .NET 10 运行时与程序集），分发时两者必须放在一起。

GitHub Actions 的 `Release` 工作流会在推送 `v*` 标签时自动完成测试、校验、导入、导出、冒烟、打包与创建 Release；本地复现（需先安装表格中的导出模板）：

```powershell
# 与 CI 一致：带窗口显示驱动 + dummy 渲染器，绕开 headless 编辑器崩溃
& $Godot --display-driver windows --rendering-driver dummy --audio-driver Dummy --path . --import
& $Godot --display-driver windows --rendering-driver dummy --audio-driver Dummy --path . --export-release "Windows Desktop" "build/FinTale.exe"
& .\build\FinTale.exe --headless --audio-driver Dummy --quit-after 8
```

Godot 导出失败时进程退出码仍可能为 0（例如缺少 `.sln` 时只在日志输出 `ERROR: Export .NET Project`，产物缺少 `data_FinTale_windows_x86_64/FinTale.dll`），因此工作流会同时检查导出日志与关键产物。

## 数值配置（单一数据源）

`docs/reference/stardew-fish/fintale-catalog.json` 是数值规则的唯一可编辑来源（`rules`、`duplicate_limit`、`items`、`scenes`）：

- `python tools/import_fish_catalog.py`：由 JSON 生成 `data/fish_<id>.tres`、`data/scene_<scene>.tres`、`scripts/fishing/FishingRules.Generated.cs`（时间/天气常量、品质概率、难度档位与行为修正）及 `assets/art/fish/<id>.png`；重复执行结果一致。
- `python tools/check_fish_catalog.py`：校验草案并重生成逐鱼表 `docs/reference/stardew-fish/fintale-balance.md`；同时核对生成的 `data/fish_<id>.tres` 与草案逐鱼等待设置（含普通鱼单独的 `wait_override_seconds`）一致。
- C# 侧 `FishingRules.cs` 只保留标识常量与纯逻辑（`ProfileForDifficulty` 读取生成表的 `MaxDifficulty` 上限）；`FightBaseline`、`FishConfig` 默认值与 `ItemQuality.Names` 引用生成表，不再另存数值。
- 改完 JSON 后重新运行导入脚本，再执行自动测试；「配置草案与规则常量、场景权重一致」用例会校验生成结果与 JSON 一致，忘记再生成时会失败并提示。

## 自动测试（钓鱼核心）

`tests/` 是独立控制台工程（无外部依赖，直接链接纯 C# 的 `scripts/fishing/`、`scripts/inventory/`、`scripts/collection/`、`scripts/gameplay/FishCatchPool.cs` 与 `scripts/desktop/SingleInstanceGuard.cs`）：

```powershell
dotnet run --project tests/FinTale.Tests.csproj
```

覆盖：状态流转不卡死、漏鱼/脱钩失败路径、抛竿蓄力摆动与落点距离（力度条来回摆动、松开锁定力度、力度越大越远、最小落点保护）、升降条物理与边界、重叠判定与进度增减规则、冲刺预警先于冲刺、大间隔保护、默认参数时序范围、随机种子可复现；库存同鱼种同品质堆叠/不同品质分格、按鱼种分组与同鱼种品质从高到低排序、JSON 存档往返与损坏/缺失容错、扣除接口；出售单条/整格与金币累计、锁定不可出售、一键出售跳过锁定格、v1 旧存档兼容读取、排序与筛选查询；存档守卫（损坏存档先备份再覆盖、缺失存档新建、版本过高/独占读取失败禁止覆盖原存档、仅文件不存在按新游戏处理/不可读路径判读取失败）、单实例命名互斥（阻止第二个实例、释放后可重新获取）；异常存档严格校验（空对象/缺失 version/items/gold 判损坏）、异常条目与越界金币先备份再恢复、丢弃未知鱼种/场景图鉴记录前先备份且备份失败禁止覆盖、数量/单价/金币上限与溢出保护（失败保持原状态）、保存会话待保存状态与退避重试。

## 冒烟（可选）

```powershell
# 无头运行 8 帧（跳过原生窗口逻辑，验证脚本、配置与资源加载）
& $Godot --headless --path . --quit-after 8

# 带窗口运行 180 帧后自动退出（验证真实窗口创建与原生样式挂接）
& $Godot --path . --quit-after 180
```

启动日志：`[Desktop]` 行打印 `hwnd / exstyle / rect / client / logical / scale`，默认停靠在主屏工作区右侧中间（见下方“布局与操作”）；
`[Splash] 启动画面结束，显示悬浮球` 表示启动页展示完毕；
`[Game]` 行打印鱼池和随机种子；
阶段日志：`开始蓄力抛竿` → `抛竿：力度=0.xx 落点距离=0.xx` → `鱼讯：点击抬杆` → `抬竿成功，进入遛鱼` → `结算：成功/失败` → `回到待机`。

## 运行

- 编辑器：用 `Godot_v4.8-stable_mono_win64.exe` 打开仓库根目录，按 F5。
- 命令行（先 `dotnet build`）：

```powershell
& $Godot --path .
```

- 同一用户会话只允许运行一个实例（命名 Mutex）；重复启动会输出 `[App] 已有 FinTale 实例在运行，本次启动退出…` 并直接退出，避免多个进程互相覆盖库存存档。

### 开发用环境变量（不改默认规则，仅便于试玩与复现）

| 变量 | 作用 | 示例（PowerShell） |
| --- | --- | --- |
| `FINTALE_WAIT_MIN` / `FINTALE_WAIT_MAX` | 覆盖等待时长范围（秒） | `$env:FINTALE_WAIT_MIN="5"; $env:FINTALE_WAIT_MAX="8"` |
| `FINTALE_SEED` | 固定随机种子，复现同一轮等待时长与鱼行为 | `$env:FINTALE_SEED="42"` |

`[Game]` 日志会打印实际使用的 seed 与等待范围。清除变量：`Remove-Item Env:FINTALE_WAIT_MIN` 等，或新开终端。

## 目录结构

```text
project.godot / FinTale.csproj     工程与版本固定（csproj 排除 tests/）
FinTale.sln                       解决方案文件（Godot 导出 C# 项目必需）
export_presets.cfg                Windows Desktop 导出预设
scenes/main.tscn                   主浮窗（根节点挂 scripts/ui/MainWindow.cs）
scripts/
  desktop/NativeWindow.cs          全部 Win32 调用（扩展样式、窗口区域、工作区/光标）
  desktop/DesktopWindow.cs         浮窗桌面行为：标志、窗口轮廓、拖动、夹取、环境变化响应
  desktop/TrayController.cs        系统托盘（切换角色、退出）
  desktop/SingleInstanceGuard.cs   单实例命名互斥（阻止多进程同时写库存存档）
  fishing/FishConfig.cs            鱼种参数（纯数据，默认值即首版调参）
  fishing/FishingRules.cs          规则标识与纯逻辑（ProfileForDifficulty、时间段换算）
  fishing/FishingRules.Generated.cs 由 JSON rules 生成的规则表（勿手改）
  fishing/FishBehavior.cs          鱼运动时间线（平稳游动/周期拉扯/带预警冲刺，种子可复现）
  fishing/FishingSession.cs        纯 C# 钓鱼状态机（阶段/蓄力抛竿/升降条/进度/成败）
  gameplay/FishDefinition.cs       鱼种配置 Resource（data/*.tres）→ FishConfig
  gameplay/FishingGameplay.cs      玩法驱动：输入轮询（蓄力/松手抛竿/抬杆/收线）、状态机推进、成功渔获事件
  inventory/InventoryItem.cs       库存物品数据（分类/鱼种/品质/单价/数量/锁定，可由 FishCatch 转换）
  inventory/InventoryService.cs    库存逻辑：入库堆叠、排序、数量/价值统计、出售/一键出售/锁定、金币
  inventory/InventoryQuery.cs      鱼篓面板的排序与筛选查询（默认/单价/数量/总价，品质/未锁定）
  inventory/InventorySave.cs       user://inventory.json 本地 JSON 存档读写（v2 含金币与锁定）、严格校验、损坏/异常备份与原子写入（纯 C#）
  inventory/InventoryStore.cs      存档守卫：区分缺失/损坏/异常恢复/读取失败/版本过高，决定是否允许覆盖原存档
  inventory/InventorySaveSession.cs 自动保存会话：待保存状态、失败原因与退避重试节奏（纯 C#）
  ui/MainWindow.cs                 画面呈现与输入入口（场景/鱼线/浮标/力度条/仪表/鱼篓），只读 Session 状态
  ui/PondEffectsView.cs            场景动效层：人物精灵像素动作、水面波光/鱼影/涟漪/水花/鱼跃、花瓣蝴蝶
  ui/FightGaugeView.cs             遛鱼仪表：进度条 + 星露谷式升降条（接鱼条/鱼标记/冲刺预警）
  ui/CastPowerBar.cs               抛竿蓄力条
  ui/InventoryView.cs              鱼篓面板：篮子悬停微光、像素木牌、滚动条、悬停详情、排序/筛选、操作栏、一键出售确认框
  ui/InventorySlotView.cs          单个鱼格：40×44 格子、24×24 鱼图、品质星标、数量、锁定标记与悬停/选中边框
  progression/ persistence/        T3 业务模块（暂空）
data/fish_carp.tres、data/fish_chub.tres  当前鱼池的两份配置
assets/art/spring/                 春溪塘湖岸、站姿角色、浮标、鱼、木框界面、应用图标与启动画面徽标，详见 docs/pond-art.md
tools/generate_fishing_art.py      生成角色、渔具和界面，调用 lakeshore.py 生成湖岸，pixel_art.py 负责像素绘制和 PNG 输出
assets/placeholder/                旧版占位图标与鱼标记（当前代码未引用）
tests/Program.cs + .csproj         钓鱼核心与库存模块自动测试（含 .gdignore，Godot 不扫描）
docs/run.md                        本文件
docs/acceptance-t1.md              T1 人工验收表（已通过）
docs/acceptance-t2.md              T2 人工验收表
docs/known-issues.md               已知问题、技术决定与验证记录
```

## 布局与操作（288 × 236 逻辑像素）

| 区域 | 矩形 (x, y, w, h) | 行为 |
| --- | --- | --- |
| 湖岸场景 | 0, 0, 288, 236 | 整个窗口就是场景，在画面内按下鼠标主按钮操作 |
| 人物头顶力度条 | 183, 82, 44, 11 | 力度由橙红变黄再变绿，满力时上方显示绿色 MAX |
| 人物右侧拉鱼条 | 219, 44, 40, 120 | 仅遛鱼时可见，右边细槽显示进度 |

窗口与场景等大，展开时四周没有透明空白；窗口轮廓是场景的圆角矩形（半径 12）。收起后窗口仍为 288 × 236，
只有右下角的悬浮球可见并可点击（窗口内 `(240, 180, 48, 48)`），其余透明区域由窗口轮廓裁掉、点击穿透到后方窗口。
启动时窗口默认停靠在主屏工作区右侧中间：悬浮球右缘距工作区右缘 24 物理像素、球心垂直居中。随后先显示约 2.3 秒的启动页——
窗口轮廓为与主界面同大的圆角矩形，纯黑背景，`assets/art/spring/boot-splash.png` 徽标在 288 × 236 面板内居中；
启动页期间点击不生效，结束后只保留悬浮球。
两条仪表都叠在场景内，不拦截点击。

1. 按住场景蓄力，松开抛竿。力度条约 0.8 秒摆到满力，满力只短暂停留约 0.05 秒（显示绿色 MAX），命中 MAX 需要更准的松手时机。蓄力时不显示浮标或落点。松开后立刻抛竿，力度条保留最终值 0.5 秒，再用 0.12 秒淡出。轻点也能近距离抛竿。
2. 浮标飞行或等鱼时再点击场景，人物后仰提竿，浮标沿弧线回到竿尖，再放下鱼竿。收杆动作约 0.54 秒，松开不会重复抛竿，再按可直接开始下一竿。
3. 浮标下沉并出现感叹号时点击场景，开始拉鱼。按住绿色条上升，松开下降。绿色条盖住鱼标，右侧进度上涨，否则下降。冲刺前约 0.7 秒出现预警。遛鱼进入后期（进度超过约 55%–60%）后鱼会逐渐加速挣扎，且只升不降，进度被打回去也不会恢复原速；冲刺预警的实际时长保持不变。
4. 进度满则上鱼，耗尽则脱钩。错过鱼讯也会跑鱼。跑鱼时立即显示鱼名和原因。点击关闭结算，再按住即可蓄力抛竿。

## 渔获规则

调试版默认开启轻松测试，只把等待缩短为 1–2 秒，遛鱼、行为与品质参数保持正式配置。正式版按难度档位等待 5–30 秒（上限 30 秒，避免玩家长时间盯守，难点集中在遛鱼）。启动前设置 `$env:FINTALE_EASY="0"` 恢复正常，设为 `"1"` 强制开启测试；`FINTALE_WAIT_MIN` / `FINTALE_WAIT_MAX` 可进一步覆盖等待区间。

每次松手时按蓄力力度判定分区（低于 1/3 近岸、1/3 至不足 2/3 中距离、至少 2/3 远水，力度条上有两处分界刻度），并按松手时的游戏时刻与天气筛选河流当前力度段的可钓鱼种，再按权重抽取一条鱼，整竿保持不变（等待或遛鱼期间跨时段、变天不重抽）；蓄力中取消或收杆不消耗抽取与保底机会。首版开放河流全部 26 种渔获（含直收的绿藻/河凝胶与蟹笼鱼）；游戏时间与天气筛选已启用：游戏日 06:00–次日 02:00 共 40 分钟现实时间，每 2 秒走 1 游戏分钟，晴雨按日切换（连续两天同天气后必变），规则见 `docs/fish-balance-plan.md`。同一力度段连续 4 条重复渔获后触发保底，优先抽当前可钓的未收集鱼；触发时顶部提示「保底触发：本竿必出未收集鱼种」；没有可用新鱼时保留保底机会并提示鱼名与完整可钓条件（如「保底待命 · 鲶鱼 · 雨天 06:00–24:00」）。

| 鱼种 | 难度 | 普通 / 银星 / 金星 / 铱星 |
| --- | --- | --- |
| 鲤鱼 | 15，混合型 | 30 / 37 / 45 / 60 |
| 鲢鱼 | 35，猛冲型 | 50 / 62 / 75 / 100 |

难度数字和类型用于标识。实际手感由各自资源中的游速、冲刺、接鱼条、进度与后期加压参数控制（`LateFightStartProgress` 起始进度 / `LateFightSpeedBoost` 最大加速比例：鲤鱼 0.6 / +50%，鲢鱼 0.55 / +60%，难度越高配得越大）。初始竹鱼竿概率：普通 70%、银星 25%、金星 5%、铱星 0%，遛鱼全程重叠（完美）再升一档，最高铱星；落点距离与 MAX 只影响落点和提示，不再影响品质。售价在结算卡片展示，入库后可在鱼篓出售换成金币。成功后显示鱼图和价格 3 秒，星标叠在鱼图左下角，可直接重抛。

## 鱼篓库存（第一阶段 + 第二阶段）

岸边鱼篓就是库存入口，不另加背包按钮：

- 展开主界面后，鼠标移到岸边鱼篓上，鱼篓边缘会微微发亮；点击打开鱼篓面板。鱼咬钩、遛鱼和结算卡片显示期间不会抢操作（结算关闭后的待机，以及抛竿飞行/等待鱼讯时都可以打开）。
- 面板内按 5 列 × 3 行展示所有“鱼种 + 品质”格子（每格 40×44）：鱼图使用现有鱼类像素素材并缩到 24×24，品质星标（普通无星标）叠在鱼图右下角，右下角为 `×数量`；底部统计“共 N 条 / 价值 M 金币”；空库存显示“鱼篓还是空的，去钓条鱼吧！”。
- 鼠标悬停在格子上显示详情：鱼名与品质、数量、单价、总价和鱼种描述。超过 15 格（5×3）时右侧出现滚动条，支持鼠标滚轮、拖动滑块或点击轨道翻页。
- 点击右上角关闭按钮、点击面板外部或按 ESC 关闭。窗口不抢焦点，ESC 通过原生按键状态轮询（`GetAsyncKeyState`）读取；滚轮由窗口过程钩子 `WM_MOUSEWHEEL` 累计。
- 打开鱼篓期间钓鱼状态机冻结（不推进等待/鱼讯/遛鱼计时，也不响应抛竿/抬杆/收线），关闭后从原状态继续；关闭面板的那一次点击不会误触抛竿。
- 库存规则：钓鱼成功瞬间自动入库；相同鱼种 + 相同品质自动合并；不同品质各占一格；按鱼种分组、同鱼种品质从高到低（铱星 → 金星 → 银星 → 普通）；容量不设上限。
- 存档：入库、出售、锁定、购买或切换渔具、消耗鱼饵后自动原子写入 `user://inventory.json`（Windows 下为 `%APPDATA%\FinTale\inventory.json`，UTF-8、可读 JSON、带 `version`，临时文件按进程区分）；启动时自动读取并区分“没有存档 / 读取成功 / 含异常内容已恢复 / 存档损坏 / 暂时读取失败 / 版本过高”：只有文件确实不存在（含父目录不存在）才按没有存档处理并允许新建；缺少必要字段（如 `{}`、`items: null`、v2 缺 `gold`）按损坏处理，先把原文件备份为 `inventory.json.corrupt-<时间>.bak`，备份成功后才从空鱼篓开始并允许写入新档；含非法条目（空 Id、数量 ≤0 或超上限、单价越界）或越界金币时忽略异常条目/夹取金币，先把原文件备份为 `inventory.json.recovered-<时间>.bak`，备份成功后才允许用恢复后的库存覆盖；v3 图鉴段结构合法但按运行时鱼种清单校验需丢弃未知鱼种/场景等记录时，首次保存前备份为 `inventory.json.compendium-<时间>.bak`，备份失败则停止保存；版本高于当前程序、读取失败（I/O、权限、文件被占用、同名目录占用等不可读路径）或备份失败时保留原文件并停止自动保存，内存中的渔获仍可继续查看。顶部横幅在展开界面时提示“存档损坏/有异常内容：已备份原文件”或“存档…：本次无法保存”；保存失败时显示“尚未保存，正在重试…”并每 2/4/8/10 秒自动补存，托盘退出前会再立即重试，仍失败则弹出确认框（取消 / 重试保存 / 仍然退出），弹窗期间同步鼠标基线，取消/ESC 关闭时仍按住的鼠标不会误触蓄力或抬竿。存档条目保存分类、鱼种 Id、名称、描述、贴图路径、品质、单价与数量，`InventoryService.TryRemove` 与通用字段为后续出售/鱼饵/鱼竿/宝箱复用预留。
- 数值上限：单格堆叠数量 999999、单价 999999、持有金币 999999999；金额与总价用 `long` 计算，出售/合并/写入前检查上限，失败保持原状态并在界面提示“无法出售：金币已达上限”或“该格数量已达上限，无法入库”。
- 图鉴与旧档迁移：点击主界面左上角的书本图标进入图鉴页，默认显示当前钓场场景；顶部场景按钮可浏览河流/海洋/地下河（不改变实际钓场），可按六类与“只看未收集”筛选，按近岸/中距离/远水分组、每行最多四格并可滚动。未发现格显示剪影与力度提示，已发现格显示鱼图、最高品质星标、累计数量与“新”标记；悬停显示介绍、本地数量/最大长度/最高品质、可钓时段、天气、前置与“现在可钓”判断，点击已发现格标记已读。首次收录时结算卡显示「图鉴新收录」和当前场景进度条。集齐河流 26 格后，结算卡显示「图鉴集齐」和「已解锁海洋图鉴」（永久记录资格，不自动传送）；鱼篓空掉或重启不影响图鉴。图鉴页底部显示三场景总收集（N/80）、全铱星进度（N/74，直收类「其他」不参与）。已解锁场景始终显示本场铱星进度与解锁提示。三场景集齐后显示「三场景图鉴完成 · 80/80」。重复钓获补齐本场最后一条铱星鱼时，结算卡显示「全铱星达成」。从 v3 开始，同一个 `inventory.json` 新增 `compendium`（本地纪录、分区保底计数、永久解锁场景、上次场景）；v1/v2 旧档读取后只为河流补录鱼篓内符合条件的鱼（按鱼种合并数量、取最高品质，长度待测量），其他场景空白并首次进入河流；读档会补齐遗漏的解锁资格且不重复累计。鱼获按尺寸范围独立随机生成长度（直收无尺寸），结算卡片显示长度，鱼篓仍按鱼种+品质堆叠。
- 新增日志：`[Inventory] 鱼篓：N 格，共 M 条，价值 V 金币，持有 G 金币 path=... 自动保存=开启/已停止`（启动读取）、`[Inventory] 入库：<鱼名>（<品质>）×1 → 该格 ×N；共 M 条，价值 V 金币`（自动入库并保存）、`[Inventory] 打开鱼篓：...`、`[Inventory] 关闭鱼篓（ESC / 点击关闭按钮 / 点击面板外部）`、`[Inventory] 存档补存成功：...`；存档损坏/恢复/未载入/保存失败/补存失败会输出 `[Inventory]` 警告说明原因与备份路径。

### 第二阶段：出售、金币、收藏锁定、排序筛选

- 面板顶部新增两个紧凑按钮（点一下循环切换，只影响显示，不改动库存顺序）：
  - `排序：默认 → 单价 → 数量 → 总价`（后三种按降序，并列时保持默认顺序）；
  - `筛选：全部 → 普通 → 银星 → 金星 → 铱星 → 未锁定`。
  - 底部“共 N 条 / 价值 M 金币”随当前筛选后的显示列表统计，右侧“金币 G”为持有金币；筛选后没有可显示鱼时提示“没有符合筛选条件的鱼”。
- 点击格子选中（再次点击取消）：选中格用亮色边框标出，底部操作栏四个按钮变为可用：
  - `卖1条`：出售选中格的 1 条鱼，按该格单价结算，数量减 1（卖光后移除该格）；
  - `卖整格`：一次卖光选中格的全部数量；
  - `锁定 / 解锁`：整格收藏锁定，锁定格左下角显示金色小锁，详情浮窗多一行“状态 已锁定”；锁定格不可出售（卖1条/卖整格禁用），一键出售自动跳过；
  - `一键出售`：点击后弹出确认框（显示“共 N 条，预计获得 M 金币”，只统计未锁定格），点“确认出售”才出售；点“取消”、ESC 或点击确认框外取消。没有可卖鱼时按钮禁用。
- 金币：出售获得并随存档保存，点击主界面左上角的商店逐级购买铁、金、铱鱼竿（3000、9000、20000 金币，接鱼条分别比竹竿加长 3%、6%、9%）。银星及以上基础概率从 30% 依次升至 50%、70%、90%。抛出后购买不改变本竿，直收类仍为普通品质。v6 存档保留 v5 已购买的星辉漂，保存余额、鱼竿、浮漂、鱼饵库存和当前装饵。v4 旧档保留鱼竿，更早的存档默认竹鱼竿。浮漂等级或某种鱼饵数量异常时会备份原档，保留其余有效渔具，自动卸下没有库存的鱼饵。
- 时钟验证：记下右上角时间，分别在鱼篓、图鉴、商店、切换钓场和结算页停留 6 秒，返回后时间应保持不变。收起到悬浮球 6 秒后展开，时间应前进约 3 个游戏分钟。
- 鱼饵提示验证：商店选择鲶鱼专用饵，核对河流中距离、06:00–24:00、雨天。装备后悬停鱼钩图标，晴天应灰显并提示需雨天，出没条件满足且能提高概率时变绿。
- 渔具验证：商店买通用饵，抛出再收竿，确认剩 9 颗。换专用饵后选择不匹配的分区，确认库存不变。重启检查装备与库存。铱鱼竿配星辉漂时，各难度的遛鱼条均占全高 1/3。
- 存档升级到 `version: 2`：新增顶层 `gold` 与每格 `locked`；v1 旧存档可直接读取（金币按 0、物品默认未锁定），下次入库/出售/锁定时按 v2 写回。存档守卫、损坏备份、原子写入规则不变。
- 新增日志：`[Inventory] 出售：<鱼名>（<品质>）×N → +G 金币，持有 T 金币`、`[Inventory] 一键出售：N 条 → +G 金币，持有 T 金币`、`[Inventory] 锁定/解锁：<鱼名>（<品质>）`；每次入库/出售/锁定后立即自动保存，保存失败时界面顶部显示“尚未保存”并安排补存，警告日志为 `[Inventory] 存档保存失败（动作）：原因` / `[Inventory] 存档补存失败：原因`。
