# FinTale · 钓鱼物语

Windows 桌面常驻浮窗像素钓鱼游戏：低干扰、单鼠标操作，带蓄力抛竿、升降条遛鱼、图鉴收集与鱼篓经营。

[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)
![Godot](https://img.shields.io/badge/Godot-4.8%20(.NET)-478cbf)
![.NET](https://img.shields.io/badge/.NET-10-512bd4)
![Platform](https://img.shields.io/badge/Platform-Windows%20x64-0078d4)

![游戏界面](docs/previews/main-window.png)

*当前版本主界面：左上为图鉴、场景切换与商店入口，右上为时间天气 HUD（288 × 236 原生分辨率，2 倍最近邻放大）。*

## 项目简介

FinTale 是一款可以一直挂在桌面角落的像素钓鱼游戏：浮窗不抢焦点，透明区域点击穿透，不打断写代码或办公；想钓的时候点一下，其余时间安静等鱼咬钩。项目使用 Godot 4.8（.NET）与 C# 开发，核心玩法是纯 C# 状态机，不依赖 Godot 节点，可以直接用 `dotnet` 跑自动测试。

当前状态：河流、海洋和地下河可按图鉴进度解锁，图鉴、时间天气、鱼篓出售、渔具商店和音效均已可用。

## 主要特性

- **桌面浮窗**（`scripts/desktop/`，Win32 调用集中在 `NativeWindow.cs`）
  - 288 × 236 无边框、透明、置顶窗口；不抢焦点，点击游戏后原工作软件仍可继续输入
  - 用 `SetWindowRgn` 裁剪可见轮廓，轮廓外透明区域的点击直接穿透到下方窗口
  - 默认停靠在主屏工作区右侧中间，可自由拖动；跨屏、DPI / 工作区变化时按可见轮廓夹取；托盘退出与角色切换；单实例互斥；启动页（黑底徽标，显示在默认位置）与图标
- **钓鱼玩法**
  - 蓄力抛竿：按住蓄力，力度条约 0.8 秒摆到满力后回落，松开抛出，力度决定近岸 / 中距离 / 远水落点
  - 等待 5–30 秒（按难度档位递增，正式配置上限 30 秒；调试版默认开启轻松测试，缩短为 1–2 秒）→ 鱼讯 7 秒 → 升降条遛鱼
  - 遛鱼：按住上浮、松开下沉，接鱼条盖住鱼标记涨进度，否则掉进度；鱼会平稳游动、周期拉扯、带预警冲刺，进度越靠后越急躁
  - 漏鱼或脱钩会显示跑掉的鱼和原因。点击关闭结算，再按住即可蓄力抛竿
- **音效**
  - 右键系统托盘图标，选择「全部音效」（默认）、「仅咬钩提醒」或「静音」。重启后保留选择。
  - 展开时可听到溪流、海浪或洞穴滴水，室外雨天会叠加雨声。收起后环境声淡出，只在鱼咬钩时提醒一次，静音时也关闭提醒。
  - 蓄力、满力、挥竿、入水、抬竿、收线、冲刺预警、鱼跃、跑鱼、入篓和新发现各有提示，面板开合、买卖与装备锁定也有轻音效。打开面板时环境声变轻。
- **背景音乐（可选）**
  - 将自己的音乐命名为 `theme.ogg`、`theme.mp3` 或 `theme.wav`，放进 `FinTale.exe` 同级的 `music` 文件夹，重启后所有钓场共用。也可按钓场分别命名为 `river`、`ocean`、`underground`，保留原扩展名。
  - 选曲顺序：优先当前钓场专属曲，没有则用 `theme`；连 `theme` 也没放时，按 `river` → `ocean` → `underground` 顺序用任一已放入的曲目播放，只要放了曲子就不会无声。
  - 检测到音乐后，托盘会显示「背景音乐」开关，默认开启。「仅咬钩提醒」和「静音」都会暂停配乐。收起后暂停，再展开时续播。咬钩和冲刺预警时自动压低音量。
  - 开发运行时使用仓库根目录下的 `music/` 存放个人曲目，打包时排除。正式内置曲目放在 `assets/music/`，同名时外置曲目优先。相同文件名按 Ogg Vorbis、MP3、WAV 的顺序选择。
- **图鉴与收集**
  - 77 个鱼种、3 个场景共 80 格图鉴（河流 26 / 海洋 32 / 地下河 22），集齐当前钓场图鉴解锁下一站
  - 本地纪录、累计数量、最大长度、最高品质，已读标记、场景进度、印章、全铱星徽章与三场景总进度
  - 游戏日 06:00–次日 02:00 约 40 分钟，晴 / 雨按日切换，选鱼按松手时刻的时段与天气筛选；同一力度段连续 4 条重复渔获后触发保底
- **鱼篓与存档**
  - 5 × 3 网格、同鱼种同品质自动堆叠；出售 1 条 / 整格 / 一键出售（二次确认）、金币、整格锁定、排序与筛选
  - `user://inventory.json`（Windows 下为 `%APPDATA%\FinTale\inventory.json`）自动保存，存档 v6 兼容 v1 至 v5
  - 损坏或异常存档先备份再恢复；读取失败或版本过高时禁止覆盖原文件；写盘失败退避补存，退出前确认
- **工程与数据**
  - 数值唯一来源 `docs/reference/stardew-fish/fintale-catalog.json`，脚本生成鱼种 / 场景 Resource 与 C# 规则表
  - `tests/` 为独立控制台测试工程，无外部依赖，当前 71 项用例
  - 美术为代码生成的像素图（`tools/`），可重复生成

## 运行环境

| 组件 | 要求 |
| --- | --- |
| 平台 | Windows 10/11 x64（依赖 Win32 窗口 API，其他平台未支持） |
| 引擎 | [Godot 4.8-stable（.NET 版）](https://godotengine.org/download/windows/) |
| SDK | .NET SDK 10.0+（目标框架 `net10.0`，`Godot.NET.Sdk/4.8.0`） |
| 渲染 | Compatibility（`gl_compatibility`） |
| Python（可选） | 3.10+，仅运行 `tools/` 下的数值与美术脚本时需要 |

## 快速开始

```powershell
# 在仓库根目录执行

# 1. 构建 C# 程序集
dotnet build FinTale.csproj

# 2. 首次克隆或替换素材后导入 Godot 资源（务必用带窗口的编辑器，不要加 --headless）
& "<Godot安装目录>\Godot_v4.8-stable_mono_win64_console.exe" --path . --import

# 3. 运行游戏（也可以直接用 Godot 编辑器打开仓库根目录后按 F5）
& "<Godot安装目录>\Godot_v4.8-stable_mono_win64_console.exe" --path .

# 4. 自动测试
dotnet run --project tests/FinTale.Tests.csproj
```

> Godot 4.8.0 在 Windows 上以 `--headless` 编辑器模式打开含 `.csproj` 的工程会启动崩溃（引擎侧问题），资源导入请使用带窗口的 `--import`；无头**运行**游戏不受影响。详见 [docs/known-issues.md](docs/known-issues.md)。

更多命令行、日志说明与调试方法见 [docs/run.md](docs/run.md)。

### 下载发布版

从 [Releases](https://github.com/qiuyongjun/FinTale/releases) 下载 `FinTale-<tag>-windows-x64.zip`（附 `.sha256` 校验文件），解压后运行 `FinTale.exe`。`data_FinTale_windows_x86_64/` 内是随包分发的 .NET 10 运行时与程序集，必须与 `FinTale.exe` 保持在同一目录，无需另装 Godot 或 .NET 运行时。

### 调试用环境变量

| 变量 | 作用 |
| --- | --- |
| `FINTALE_EASY` | 调试版默认开启轻松测试（等待缩短为 1–2 秒）；设为 `0` 恢复正式等待，设为 `1` 强制开启 |
| `FINTALE_WAIT_MIN` / `FINTALE_WAIT_MAX` | 覆盖等待时长区间（秒） |
| `FINTALE_SEED` | 固定随机种子，复现同一轮等待时长与鱼行为 |

## 玩法与操作

窗口为 288 × 236 逻辑像素，展开时与场景等大；收起后只保留右下角 48 × 48 的悬浮球，默认停靠在主屏工作区右侧中间（悬浮球右缘距屏幕右缘 24px，球心垂直居中）。启动时先在该位置显示与主界面等大的黑底启动页（徽标居中）约 2.3 秒，再收起为悬浮球。

| 阶段 | 操作 |
| --- | --- |
| 切换钓场 | 收竿后点击左上角山景按钮。集齐河流 26 种解锁海洋，集齐海洋 32 种解锁地下河。免费往返，自动记住上次位置。地下河不显示降雨，鱼种仍按右上角的时间和天气出现 |
| 抛竿 | 按住场景蓄力（力度条约 0.8 秒摆到满力后回落），松开抛出，力度决定落点远近 |
| 等待 / 鱼讯 | 浮标下沉并出现感叹号时点击抬竿；鱼讯前点击可收杆 |
| 遛鱼 | 按住上浮、松开下沉，让接鱼条盖住鱼标记：重叠涨进度，离开掉进度；冲刺前约 0.7 秒有预警；进度越靠后鱼越急躁 |
| 结算 | 成功上鱼自动入库，漏鱼或脱钩显示原因。点击关闭结算卡后，再按住蓄力抛竿 |
| 鱼篓 | 点击岸边鱼篓打开：出售、锁定、排序、筛选与一键出售；打开期间钓鱼状态冻结 |

## 画面预览

| 雨天 · 时间天气 HUD | 遛鱼 · 升降条仪表 |
| :---: | :---: |
| ![雨天中的主界面](docs/previews/rain.png) | ![遛鱼界面](docs/previews/fight.png) |
| **图鉴 · 河流 6/26 与全铱星进度** | **鱼篓 · 品质星级、锁定与出售** |
| ![图鉴界面](docs/previews/compendium.png) | ![鱼篓界面](docs/previews/inventory.png) |

*以上均为当前版本实机截图，288 × 236 原生分辨率，2 倍最近邻放大；画面中的存档内容为开发测试数据。*

## 数值配置

`docs/reference/stardew-fish/fintale-catalog.json` 是数值规则的唯一可编辑来源（`rules`、`duplicate_limit`、`items`、`scenes`）：

```powershell
# 由 JSON 生成 data/fish_*.tres、data/scene_*.tres、scripts/fishing/FishingRules.Generated.cs 与 assets/art/fish/*.png
python tools/import_fish_catalog.py

# 校验配置并重生成逐鱼概率表 docs/reference/stardew-fish/fintale-balance.md
python tools/check_fish_catalog.py
```

不要手改生成文件；改完 JSON 后重新运行导入脚本，再执行自动测试（配置一致性用例会校验生成结果与 JSON 一致）。

美术素材由 `tools/` 下的脚本生成（`generate_fishing_art.py`、`generate_floating_ball.py`、`generate_pond_art.py`，仅依赖 Python 标准库），详见 [docs/pond-art.md](docs/pond-art.md)。

音频已随项目提供。需要调整时，修改 `tools/generate_audio.py`，运行 `python tools/generate_audio.py` 重新生成 16 个动作与界面音效、4 段循环环境声，再用 Godot 导入。各类音量在 `scripts/audio/SoundEffects.cs` 中设置。

## 目录结构

```text
project.godot / FinTale.csproj     工程与版本固定
FinTale.sln                       解决方案文件（Godot 导出 C# 项目必需）
export_presets.cfg                Windows Desktop 导出预设（Release 工作流使用）
scenes/main.tscn                   主浮窗场景
scripts/
  audio/                           提示音时机与配乐选曲（纯 C#）、音效与环境声播放、背景音乐
  desktop/                         Win32 原生调用、浮窗行为、托盘、单实例
  fishing/                         纯 C# 钓鱼状态机、鱼行为、时钟、规则与概率
  gameplay/                        输入与玩法连接、鱼池抽取、Resource 配置读取
  inventory/                       鱼篓库存、出售、存档读写与守卫（纯 C#）
  collection/                      图鉴纪录、进度与存档数据（纯 C#）
  ui/                              画面呈现：主窗、动效、仪表、图鉴、鱼篓、HUD
data/                              77 个鱼种与 3 个场景的 Godot Resource（由脚本生成）
assets/art/                        像素场景、角色、界面与鱼图
assets/audio/                      原创短音效与环境声
tools/                             数值导入 / 校验、像素美术和音效生成脚本
tests/                             独立控制台测试工程（71 项，无外部依赖）
docs/                              运行说明、验收表、已知问题、数值与美术文档
```

完整模块说明见 [docs/run.md](docs/run.md#目录结构)。

## 文档

| 文档 | 内容 |
| --- | --- |
| [docs/run.md](docs/run.md) | 运行、构建、测试、布局与渔获规则 |
| [docs/known-issues.md](docs/known-issues.md) | 已知问题、技术决定与各轮验证记录 |
| [docs/acceptance-t1.md](docs/acceptance-t1.md) / [docs/acceptance-t2.md](docs/acceptance-t2.md) | 桌面原型与钓鱼原型人工验收表 |
| [docs/fish-balance-plan.md](docs/fish-balance-plan.md) | 选鱼权重、难度档位、时间天气与收益规则 |
| [docs/fish-collection-plan.md](docs/fish-collection-plan.md) | 三场景解锁与 80 格图鉴方案 |
| [docs/pond-art.md](docs/pond-art.md) | 场景与角色素材说明、重新生成方法 |
| [docs/development-plan.md](docs/development-plan.md) | 项目启动时的开发任务书与里程碑 |

## 开发进度

- 已完成：T0 项目准备、T1 桌面浮窗原型、T2 一种鱼的完整钓鱼原型；图鉴收集、时间天气、鱼篓库存 / 出售、渔具商店与存档 v6 也已接入。
- 进行中：T4 完整首版内容（三处钓场及其图鉴已接入）。
- 计划中：设置界面、锁屏 / 休眠 / 全屏冻结、帧率节流（T5）。

## 已知限制

- 仅支持 Windows x64，其他平台未适配。
- 点击主界面左上角的商店，用金币逐级升级竹鱼竿。铁、金、铱鱼竿分别需要 3000、9000、20000 金币，接鱼条分别比竹竿加长 3%、6%、9%，购买后下一竿生效。
- 鱼篓、图鉴、商店、钓场选择和结算页展开时，时间和天气暂停。鼠标移出窗口约 0.2 秒后收起为悬浮球，游戏时间继续走。点击悬浮球可回到原页面，保留页签、选择和滚动位置。
- 退出确认框保持展开，时间和天气暂停，直到处理完退出提示。
- 商店鱼饵页显示当前时间、天气和目标鱼的出没条件。装备后，主界面鱼钩图标显示余量，绿色表示下一竿可按提示用饵，灰色表示暂不扣饵。悬停可查看钓场、距离、时段、天气及原因。
- 商店可买鱼饵，购买后自动装备，也可切换或卸下。通用饵每包 150 金币，35% 概率等待减半，需遛鱼的鱼种权重翻倍。专用饵每包 600 金币，指定高难鱼权重变为 3 倍。两种均为 10 颗一包，权重倍数不等于最终概率倍数。
- 有效抛竿消耗一颗鱼饵，之后收竿或跑鱼不退。专用饵仅在目标鱼满足条件且有其他候选时消耗，保底优先。
- 浮漂永久升级，默认红白圆漂，依次可升级为轻羽漂（4500 金币）、锦鲤漂（9000 金币）和星辉漂（15000 金币）。商店预览与水面外观一致，下一竿生效。铱鱼竿配星辉漂时，遛鱼条占轨道全高的 1/3。
- 渲染为满帧循环，尚未做待机降帧与隐藏停更。
- 中文文本依赖系统字体回退，未内置字体文件。
- 更多细节与历史记录以 [docs/known-issues.md](docs/known-issues.md) 为准。

## 持续集成与发布

- **CI**（`.github/workflows/ci.yml`）：推送到 `main`、Pull Request 与手动触发时，在 `windows-latest` 上构建主程序集（警告视为错误）、运行 71 项自动测试、重跑数值导入与校验并检查生成产物与提交一致；另用 Godot 4.8 完成资源导入与 8 帧无头冒烟。
- **Release**（`.github/workflows/release.yml`）：推送 `v*` 标签时复跑同一套校验，导出 Windows x64 版本并对导出产物做无头冒烟，生成 `FinTale-<tag>-windows-x64.zip` 与 `.sha256`，创建 GitHub Release；标签带 `-`（如 `v0.1.0-beta.1`）时自动标记为预发布。

```powershell
git tag v0.1.0
git push origin v0.1.0
```

## 贡献

欢迎提交 Issue 与 Pull Request。开始之前请阅读 [CONTRIBUTING.md](CONTRIBUTING.md)，了解构建、测试、数值配置与提交约定。

## 许可与版权说明

- 本仓库的源代码与项目自有素材（`assets/art/spring/`、`assets/art/bobber_pixel.svg` 等）采用 [MIT 许可](LICENSE)。
- `docs/reference/stardew-fish/` 中的鱼图、名称、描述、价格与作息资料整理自《星露谷物语》（Stardew Valley）及其中文维基（来源清单见 `docs/reference/stardew-fish/manifest.csv`）；`assets/art/fish/` 下的运行时鱼图由 `tools/import_fish_catalog.py` 从这些参考图拷贝生成。相关美术与文本版权归原作者 ConcernedApe 及维基贡献者所有，**不在 MIT 许可范围内**，仅作学习与原型开发参考；如需再分发或商用，请自行替换为原创素材与文案。
- 引擎 [Godot Engine](https://godotengine.org/license/) 采用 MIT 许可。
- 钓鱼玩法、品质与鱼类设定参考了《星露谷物语》，本项目与 ConcernedApe 无关联。
