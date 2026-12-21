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

覆盖：状态流转不卡死、漏鱼/脱钩失败路径、升降条物理与边界、重叠判定与进度增减规则、冲刺预警先于冲刺、大间隔保护、默认参数时序范围、随机种子可复现。

## 冒烟（可选）

```powershell
# 无头运行 8 帧（跳过原生窗口逻辑，验证脚本、配置与资源加载）
& "...\Godot_v4.8-stable_mono_win64_console.exe" --headless --path D:\QYJ\MyProject\FinTale --quit-after 8

# 带窗口运行 180 帧后自动退出（验证真实窗口创建与原生样式挂接）
& "...\Godot_v4.8-stable_mono_win64_console.exe" --path D:\QYJ\MyProject\FinTale --quit-after 180
```

启动日志：`[Desktop]` 行打印 `hwnd / exstyle / rect / client / logical / scale`；
`[Game]` 行打印鱼种、seed 与加载到的配置值（用于确认 `data/fish_crucian.tres` 生效）；阶段切换也有日志。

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
  fishing/FishingSession.cs        纯 C# 钓鱼状态机（阶段/升降条/进度/成败）
  gameplay/FishDefinition.cs       鱼种配置 Resource（data/*.tres）→ FishConfig
  gameplay/FishingGameplay.cs      玩法驱动：输入轮询、状态机推进
  ui/MainWindow.cs                 画面呈现与输入入口（只读 Session 状态渲染）
  ui/FightGaugeView.cs             遛鱼仪表：进度条 + 星露谷式升降条（接鱼条/鱼标记/冲刺预警）
  progression/ persistence/        T3 业务模块（暂空）
data/fish_crucian.tres             首版鱼种：鲫鱼（全部数值）
assets/placeholder/                占位图（icon / pond / bobber / fish_marker，SVG）
tests/Program.cs + .csproj         钓鱼核心自动测试（含 .gdignore，Godot 不扫描）
docs/run.md                        本文件
docs/acceptance-t1.md              T1 人工验收表（已通过）
docs/acceptance-t2.md              T2 人工验收表
docs/known-issues.md               已知问题、技术决定与验证记录
```

## 布局与操作（T2，320x400 逻辑像素）

| 区域 | 矩形 (x, y, w, h) | 行为 |
| --- | --- | --- |
| 拖动把手 | 32, 12, 104, 32（圆角 14） | 主按钮按住拖动浮窗；只拖动，不触发游戏操作 |
| 钓场 | 32, 56, 256, 228（圆角 14） | 游戏操作区之一：点击抛竿/抬杆；遛鱼时中央覆盖星露谷式升降条仪表 |
| 操作区 | 32, 300, 256, 84（圆角 16） | 游戏操作区之一：状态文字、失败原因、遛鱼提示 |
| 其余空白 | — | 不在窗口轮廓内：不显示、不接收输入，点击由系统直接落到下方窗口 |

- 窗口轮廓 = 三块圆角矩形的并集（`SetWindowRgn`），同时决定可点击范围与绘制裁切范围；
  任何可见元素必须放在轮廓内，或并入轮廓（并入部分将不再穿透）。
- 全部操作只用鼠标主按钮（交换主次键后为系统主按钮）：待机点击 = 抛竿；鱼讯期间点击 = 抬杆；
  遛鱼（星露谷式升降条）：按住 = 绿色接鱼条上浮，松开 = 下沉；接鱼条与鱼标记重叠时进度上升、否则下降，
  进度满成功、耗尽脱钩；冲刺前约 0.7s 有“!”与文字预警。
- 没有暂停/暂挂（2026-12-21 用户拍板取消）：人离开后鱼跑了就跑了，回来重新抛竿即可。
