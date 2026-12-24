# 春溪塘湖岸

[抛竿与收杆动图](previews/cast-retrieve.gif) · [原尺寸实机画面](previews/final-ui.png) · [三倍放大看场景](previews/lakeshore-3x.png) · [满力抛竿](previews/lakeshore-max.png) · [蓄力和遛鱼对照](previews/spring.png)

场景为 288 × 236 像素。按木框内的岸线估算，湖面约占 69%，向左延伸出画面。右岸的男角色是棕色短发、绿色眼睛，穿黄边绿色外套、蓝裤子和白鞋。人物高 34 像素，约为场景高度的 1/7。[查看握竿和休息时的造型](previews/angler.png)

## 素材与定位

| 文件 | 用途 |
| --- | --- |
| `bank.png` | 湖水、泥岸、岩石、睡莲、树木和鱼篓。人物、竿线及浮标独立绘制 |
| `angler.png` | 20 × 34 透明人物，原尺寸绘制在场景坐标 (194, 98)。手心在贴图坐标 (3, 20)，呼吸和挥竿时双脚固定 |
| `floating-ball.png`、`floating-ball-female.png` | [男女角色的休息图标](previews/resting-characters.png)。第一行 8 帧中两人都闭眼握竿休息，仅人物不同。其余 5 行完全相同 |
| `angler-female.png` | 20 × 34 透明女角色，金色长卷发、蓝色百褶裙和深蓝鞋。手心在 (3, 20)，与默认男角色共用挥竿动作。[查看两位角色的湖岸预览](previews/characters.png) |
| `float.png` | 9 × 12 红白浮标，水线在 (4, 9)。落点沿场景内 y = 145 的开阔水面移动 |
| `fish.png` | 金色鱼标，供标题和鱼跃动效使用 |
| `title.png`、`frame.png` | 蓝绿色拖动标题栏、带铜钉的场景木框 |
| `gauge.png`、`marker.png` | 40 × 120 拉鱼条和独立蓝色鱼标，水槽从第 6 行起，高 108 像素 |
| `app-icon.png` | 256 × 256 应用与托盘图标（圆角像素图标，取自用户提供的徽标合成图右侧），`config/icon` 与 `TrayController` 共用 |
| `boot-splash.png` | 288 × 236 透明底启动徽标（徽标居中），由 `MainWindow` 的应用内启动页叠在黑色背景上原尺寸显示；Godot 内置 `boot_splash` 已关闭 |

浮窗为 288 × 236，窗口与场景等大（展开时四周无透明边距）。蓄力条在人物头顶，纵向拉鱼条在人物右侧。操作见 [运行说明](run.md)。

## 海洋与地下河

[切换面板实机截图](previews/scene-picker.png) · [海洋设计稿](previews/ocean.png) · [地下河设计稿](previews/underground.png)

两个钓场共用河流的角色、鱼篓位置和浮标落点。海浪、瀑布、水晶和矿灯的动态效果在 `scripts/ui/pond_light.gdshader` 中绘制。调整岸线或瀑布位置时同步调整着色器中的坐标。

运行 `python -B tools/generate_scene_art.py` 可重新生成两张背景和设计稿，需要 Pillow。背景路径由 `tools/import_fish_catalog.py` 写入各钓场配置。选择面板直接读取背景缩略图。

## 重新生成

在项目根目录执行 `python -B tools/generate_fishing_art.py` 生成湖岸和角色，再执行 `python -B tools/generate_floating_ball.py` 同步悬浮球里的造型。用 Godot 打开工程导入贴图。两个脚本只依赖 Python 标准库。湖岸和植被由 `tools/lakeshore.py` 绘制，像素绘制和 PNG 编码在 `tools/pixel_art.py`。旧版坐姿素材不再由游戏加载。
