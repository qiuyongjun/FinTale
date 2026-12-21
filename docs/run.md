# FinTale 运行与构建说明

## 固定版本（T0）

| 组件 | 版本 | 位置 / 备注 |
| --- | --- | --- |
| 引擎 | Godot 4.8-stable（.NET / mono，official） | `D:\QYJ\Tools\Godot\Godot_v4.8-stable_mono_win64\`；编辑器 `Godot_v4.8-stable_mono_win64.exe`，命令行用 `Godot_v4.8-stable_mono_win64_console.exe` |
| .NET SDK | 10.0.405（Godot 4.8 要求 .NET 10+） | `C:\Program Files\dotnet\sdk\10.0.405` |
| 目标框架 | net10.0（GodotSharp 4.8.0 仅带 net10.0 程序集） | `FinTale.csproj`，`Godot.NET.Sdk/4.8.0` |
| 渲染 | Compatibility（`gl_compatibility`） | `project.godot` |
| 平台 | Windows x64 | 任务书首版范围 |
| 导出模板 | 未安装 | T5 导出时再装（.NET 导出模板约 1GB+） |

## 构建

C# 有改动后（首次也要先构建一次）：

```powershell
dotnet build D:\QYJ\MyProject\FinTale\FinTale.csproj
```

产物由 Godot.NET.Sdk 输出到 `.godot\mono\temp\bin\Debug\`，Godot 运行时从该目录加载程序集。

新增或替换资源后，如果运行提示资源未导入，用带窗口编辑器做一次导入（会短暂弹出编辑器窗口，导入完自动退出）：

```powershell
& "D:\QYJ\Tools\Godot\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64_console.exe" --path D:\QYJ\MyProject\FinTale --import
```

注意：**不要加 `--headless`**。本机 Godot 4.8.0 在「headless 编辑器 + 工程根目录存在 .csproj」时启动即段错误（`_unref dictionary.cpp:371`，空工程/无 csproj 不复现，带窗口编辑器正常，详见 `docs/known-issues.md`）。运行游戏时的 `--headless` 不受影响。

## 自动测试（钓鱼核心）

`tests/` 是独立控制台工程（无外部依赖，直接链接纯 C# 的 `scripts/fishing/`）：

```powershell
dotnet run --project D:\QYJ\MyProject\FinTale\tests\FinTale.Tests.csproj
```

覆盖：状态流转不卡死、漏鱼/脱钩失败路径、抛竿蓄力与落点距离（力度越大越远、最小落点保护）、升降条物理与边界、重叠判定与进度增减规则、冲刺预警先于冲刺、大间隔保护、默认参数时序范围、随机种子可复现。

## 冒烟（可选）

```powershell
# 无头运行 8 帧（跳过原生窗口逻辑，验证脚本、配置与资源加载）
& "...\Godot_v4.8-stable_mono_win64_console.exe" --headless --path D:\QYJ\MyProject\FinTale --quit-after 8

# 带窗口运行 180 帧后自动退出（验证真实窗口创建与原生样式挂接）
& "...\Godot_v4.8-stable_mono_win64_console.exe" --path D:\QYJ\MyProject\FinTale --quit-after 180
```

启动日志：`[Desktop]` 行打印 `hwnd / exstyle / rect / client / logical / scale`；
`[Game]` 行打印鱼种、seed 与加载到的配置值（`等待 / 鱼讯窗口 / 蓄力 / 飞行 / 最小落点 / 进度 / 接鱼条 / 冲刺预警`）；
阶段日志：`开始蓄力抛竿` → `抛竿：力度=0.xx 落点距离=0.xx` → `鱼讯：点击抬杆` → `抬竿成功，进入遛鱼` → `结算：成功/失败` → `回到待机`。

## 运行

- 编辑器：用 `Godot_v4.8-stable_mono_win64.exe` 打开 `D:\QYJ\MyProject\FinTale`，按 F5。
- 命令行（先 `dotnet build`）：

```powershell
& "D:\QYJ\Tools\Godot\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64_console.exe" --path D:\QYJ\MyProject\FinTale
```

### 开发用环境变量（不改默认规则，仅便于试玩与复现）

| 变量 | 作用 | 示例（PowerShell） |
| --- | --- | --- |
| `FINTALE_WAIT_MIN` / `FINTALE_WAIT_MAX` | 覆盖等待时长范围（秒） | `$env:FINTALE_WAIT_MIN="5"; $env:FINTALE_WAIT_MAX="8"` |
| `FINTALE_SEED` | 固定随机种子，复现同一轮等待时长与鱼行为 | `$env:FINTALE_SEED="42"` |

`[Game]` 日志会打印实际使用的 seed 与等待范围。清除变量：`Remove-Item Env:FINTALE_WAIT_MIN` 等，或新开终端。

## 目录结构

```text
project.godot / FinTale.csproj     工程与版本固定（csproj 排除 tests/）
scenes/main.tscn                   主浮窗（根节点挂 scripts/ui/MainWindow.cs）
scripts/
  desktop/NativeWindow.cs          全部 Win32 调用（扩展样式、窗口区域、显示隐藏、工作区/光标）
  desktop/DesktopWindow.cs         浮窗桌面行为：标志、窗口轮廓、拖动、夹取、环境变化响应
  desktop/TrayController.cs        系统托盘（显示/隐藏、暂停/继续、退出）
  fishing/FishConfig.cs            鱼种参数（纯数据，默认值即首版调参）
  fishing/FishBehavior.cs          鱼运动时间线（平稳游动/周期拉扯/带预警冲刺，种子可复现）
  fishing/FishingSession.cs        纯 C# 钓鱼状态机（阶段/蓄力抛竿/升降条/进度/成败）
  gameplay/FishDefinition.cs       鱼种配置 Resource（data/*.tres）→ FishConfig
  gameplay/FishingGameplay.cs      玩法驱动：输入轮询（蓄力/松手抛竿/抬杆/收线）、状态机推进
  ui/MainWindow.cs                 画面呈现与输入入口（场景/鱼线/浮标/力度条/仪表，只读 Session 状态）
  ui/PondEffectsView.cs            场景动效层：人物精灵像素动作、水面波光/鱼影/涟漪/水花/鱼跃、花瓣蝴蝶
  ui/FightGaugeView.cs             遛鱼仪表：进度条 + 星露谷式升降条（接鱼条/鱼标记/冲刺预警）
  ui/CastPowerBar.cs               抛竿蓄力条
  progression/ persistence/        T3 业务模块（暂空）
data/fish_crucian.tres             首版鱼种：鲫鱼（全部数值）
assets/art/                        像素素材（pond_scene_bg.png 无人物背景 288x236、fisher_sprite.png 人物精灵 116x96、
                                   bobber_pixel.svg 像素浮标；ImageGen 生成 + 后期像素化/裁剪）
assets/placeholder/                占位小图（icon 托盘图标 / fish_marker 遛鱼鱼标记与鱼跃贴图）
tests/Program.cs + .csproj         钓鱼核心自动测试（含 .gdignore，Godot 不扫描）
docs/run.md                        本文件
docs/acceptance-t1.md              T1 人工验收表（已通过）
docs/acceptance-t2.md              T2 人工验收表
docs/known-issues.md               已知问题、技术决定与验证记录
```

## 布局与操作（T2 画面版，320x400 逻辑像素）

| 区域 | 矩形 (x, y, w, h) | 行为 |
| --- | --- | --- |
| 拖动把手 | 16, 12, 104, 32（圆角 14，米色木牌） | 主按钮按住拖动浮窗；只拖动，不触发游戏操作 |
| 场景 | 16, 52, 288, 236（圆角 12，木框） | 像素风垂钓池塘：左侧带岸边的池塘、右侧坐小板凳的主人公与工具；游戏操作区之一 |
| 操作区 | 16, 300, 288, 88（圆角 14，深木色） | 游戏操作区之一：状态文字、失败原因、遛鱼提示 |
| 其余空白 | — | 不在窗口轮廓内：不显示、不接收输入，点击由系统直接落到下方窗口 |

- 窗口轮廓 = 三块圆角矩形的并集（`SetWindowRgn`），同时决定可点击范围与绘制裁切范围；
  任何可见元素必须放在轮廓内，或并入轮廓（并入部分将不再穿透）。
- 画面构成：无人物背景（`pond_scene_bg.png`）+ 动效层 `PondEffectsView`（人物精灵 `fisher_sprite.png` 按阶段做像素位移：
  待机呼吸、蓄力后仰+满力抖动、松手前冲挥竿、鱼讯抖动、遛鱼前倾、成功小跳、失败垂头；水面波光/鱼影/涟漪/水花/鱼跃；
  花瓣与蝴蝶）+ 鱼线/浮标/力度条/遛鱼仪表。
- 全部操作只用鼠标主按钮（交换主次键后为系统主按钮）：
  待机**按住**场景/操作区 = 蓄力（力度条 + 水面上半透明落点预览浮标，约 1.1s 蓄满），**松开** = 抛竿
  （浮标沿抛物线飞向左侧池塘，力度越大落点越远；轻点有最小落点保护，不会抛上岸）；
  等待时浮标停在水面并连有鱼线到竿尖；鱼讯期间点击 = 抬杆；
  遛鱼（星露谷式升降条覆盖场景中央）：按住 = 绿色接鱼条上浮，松开 = 下沉；接鱼条与鱼重叠时进度上升、否则下降，
  进度满成功、耗尽脱钩；冲刺前约 0.7s 有“!”与文字预警；操作区全程显示提示（稳稳跟住 / 按住上浮·松开下沉 / 鱼要冲刺了）。
- 没有暂停/暂挂（2026-12-21 用户拍板取消）：人离开后鱼跑了就跑了，回来重新抛竿即可。
