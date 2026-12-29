# 参与贡献

感谢关注 FinTale。项目目前由维护者主导开发，欢迎通过 Issue 反馈问题或提出建议，也欢迎范围明确的 Pull Request。较大的改动建议先开 Issue 对齐方案，避免重复劳动。

## 开发环境

- Windows 10 / 11 x64
- Godot 4.8-stable（.NET 版）
- .NET SDK 10.0+
- Python 3.10+（仅修改数值配置或重新生成美术时需要）

首次准备与运行步骤见 [README.md](README.md#快速开始)，更详细的命令见 [docs/run.md](docs/run.md)。

## 提交前检查

```powershell
dotnet build FinTale.csproj
dotnet run --project tests/FinTale.Tests.csproj
```

要求构建 0 警告 0 错误、自动测试全部通过；涉及界面、桌面行为或手感的改动，请在 PR 中说明实机验证结果（Windows 版本、缩放、是否多屏等）。

CI 会在 Windows runner 上重跑上述检查，并额外执行 `python tools/import_fish_catalog.py`、`python tools/check_fish_catalog.py` 与 Godot 4.8 资源导入 / 无头冒烟；生成产物与提交不一致会导致 CI 失败。发布流程见 [README.md](README.md#持续集成与发布)。

## 代码约定

- C# 使用文件范围命名空间、4 空格缩进，保持 `Nullable` 启用且无警告。
- 纯 C# 核心模块（`scripts/fishing/`、`scripts/inventory/`、`scripts/collection/`、`scripts/audio/FishingCues.cs`、`scripts/audio/MusicTracks.cs`、`scripts/desktop/SingleInstanceGuard.cs`、`scripts/gameplay/FishCatchPool.cs`）**不得引用 Godot 类型**，它们会被 `tests/FinTale.Tests.csproj` 直接编译做自动测试。
- 自动测试是控制台运行器：在 `tests/Program.cs` 的 `Main` 中用 `Run("用例名", 方法)` 注册，测试方法放在同目录的 `partial class Program` 文件中，用 `Assert(条件, "说明")` 断言；不引入外部测试框架。
- 数值配置只修改 `docs/reference/stardew-fish/fintale-catalog.json`，然后运行 `python tools/import_fish_catalog.py` 与 `python tools/check_fish_catalog.py`；**不要手改** `scripts/fishing/FishingRules.Generated.cs`、`data/fish_*.tres`、`data/scene_*.tres` 与 `assets/art/fish/*.png`。
- 修改存档格式时递增 `InventorySave.CurrentVersion`，保证旧版本可读取，并补充迁移、校验与异常恢复测试。
- 美术素材由 `tools/` 下的脚本生成；替换或新增 `assets/` 素材后需要用带窗口的 Godot 执行一次 `--import`，并把生成的 `.import` 文件一并提交。
- 注释只写关键逻辑、业务规则与设计原因；用户可见文案保持中文。
- 不提交 `.godot/`、`bin/`、`obj/`、`.screenshots/` 等本地生成目录（已在 `.gitignore` 中）。

## 提交与 PR

- 提交信息使用 `feat:` / `fix:` / `docs:` / `refactor:` / `test:` / `chore:` 前缀加中文简述。
- 一个 PR 聚焦一个可验证的目标；改动行为时同步更新相关文档（`docs/run.md`、`docs/known-issues.md` 等）。
- 改动数值配置或生成产物时，把重新生成的 `data/`、`FishingRules.Generated.cs` 一起提交，并说明数值变化对玩法的影响。
- 请填写 PR 模板中的验证清单。

## 版权

请勿提交从其他游戏、维基或素材站复制的图片、文本、音频或数据。仓库中现有的星露谷参考素材仅用于原型开发，不接受新增同类来源的素材；新素材请使用原创内容或明确允许再分发的授权素材。
