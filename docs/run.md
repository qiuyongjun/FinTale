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

## 冒烟（可选）

```powershell
# 无头运行 5 帧（跳过原生窗口逻辑，验证脚本与资源加载）
& "...\Godot_v4.8-stable_mono_win64_console.exe" --headless --path D:\QYJ\MyProject\FinTale --quit-after 5

# 带窗口运行 240 帧后自动退出（验证真实窗口创建与原生样式挂接）
& "...\Godot_v4.8-stable_mono_win64_console.exe" --path D:\QYJ\MyProject\FinTale --quit-after 240
```

启动日志里的 `[Desktop]` 行会打印 `hwnd / exstyle / rect / client / logical / scale`，用于核对窗口状态。

## 运行

- 编辑器：用 `Godot_v4.8-stable_mono_win64.exe` 打开 `D:\QYJ\MyProject\FinTale`，按 F5。
- 命令行（先 `dotnet build`）：

```powershell
& "D:\QYJ\Tools\Godot\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64_console.exe" --path D:\QYJ\MyProject\FinTale
```

## 目录结构

```text
project.godot / FinTale.csproj     工程与版本固定
scenes/main.tscn                   T1 主浮窗（根节点挂 scripts/ui/MainWindow.cs）
scripts/
  desktop/NativeWindow.cs          全部 Win32 调用（扩展样式、命中测试子类化、工作区/光标）
  desktop/DesktopWindow.cs         浮窗桌面行为：标志、命中区域、拖动、夹取、显示器变化
  desktop/TrayController.cs        系统托盘（StatusIndicator + 原生菜单）
  ui/MainWindow.cs                 T1 占位画面与交互入口
  fishing/ gameplay/ progression/ persistence/   T2/T3 业务模块（暂空）
assets/placeholder/                T1 占位图（icon / pond / bobber，SVG）
data/ tests/ docs/                 配置、测试、文档（暂空/见下）
docs/run.md                        本文件
docs/acceptance-t1.md              T1 人工验收步骤与观察点
docs/known-issues.md               已知问题、技术决定与限制
```

## T1 原型布局（320x400 逻辑像素）

| 区域 | 矩形 (x, y, w, h) | 行为 |
| --- | --- | --- |
| 拖动把手 | 32, 12, 104, 32（圆角 14） | 左键按住拖动浮窗；只拖动，不触发操作区 |
| 钓场占位 | 32, 56, 256, 228（圆角 14） | 可点击（T1 无动作），浮标占位呼吸动画 |
| 操作区占位 | 32, 300, 256, 84（圆角 16） | 左键点击计数 +1（模拟抛竿） |
| 其余空白 | — | 不在窗口轮廓内：不显示、不接收输入，点击由系统直接落到下方窗口 |

窗口轮廓 = 三块圆角矩形的并集（`SetWindowRgn`）。轮廓同时决定可点击范围和绘制裁切范围，
后续任何可见元素必须放在轮廓内，或并入轮廓（并入部分将不再穿透），详见 `docs/known-issues.md`。
