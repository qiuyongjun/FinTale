"""把 docs/reference/stardew-fish/fintale-catalog.json 导入为 Godot Resource、C# 规则表与运行时鱼图。

生成：
- data/fish_<id>.tres：77 个鱼种（鲤鱼、鲢鱼保留原有 data/fish_carp.tres / fish_chub.tres 的完整遛鱼参数）
- data/scene_<scene>.tres：河流、海洋、地下河 3 个场景配置（力度分区与权重）
- scripts/fishing/FishingRules.Generated.cs：rules 节（时间/天气、品质概率、难度档位与行为修正）
- assets/art/fish/<id>.png：77 张运行时鱼图（按稳定 ID 命名）

JSON 是数值规则的唯一来源，其余文件均为生成产物；重复执行结果一致。
修改数值草案后重新运行本脚本，再执行 tools/check_fish_catalog.py 校验。
"""
import json
import re
import shutil
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
BASE = ROOT / "docs/reference/stardew-fish"
DATA = json.loads((BASE / "fintale-catalog.json").read_text(encoding="utf-8"))
FISH_DATA = json.loads((BASE / "fish-data.json").read_text(encoding="utf-8"))
DESCRIPTIONS = {item["id"]: item["description"] for item in FISH_DATA}
ITEMS = DATA["items"]

SCENE_TITLES = {"river": "河流", "ocean": "海洋", "underground": "地下河"}
SCENE_BACKGROUNDS = {
    "river": "res://assets/art/spring/bank.png",
    "ocean": "res://assets/art/ocean/bank.png",
    "underground": "res://assets/art/underground/bank.png",
}
SCENE_PREREQUISITES = {"river": "", "ocean": "river", "underground": "ocean"}
# 正式版本等待上限：玩家不会长时间盯守，难点放在遛鱼而非等待。
MAX_WAIT_SECONDS = 30

# 旧版鲤鱼、鲢鱼资源里的完整遛鱼/抛竿参数：保留原手感，不套用难度档位与行为修正。
LEGACY_FIGHT_FIELDS = [
    "BiteWindowSeconds", "ResultDisplaySeconds",
    "CastChargeSeconds", "CastMaxHoldSeconds", "CastFlightSeconds", "MinCastPowerT",
    "FightInitialProgress", "FightInitialBar", "FightInitialFish",
    "FishHalfHeight", "BarRiseSpeed", "BarFallSpeed",
    "ProgressGainPerSecond", "ProgressDecayPerSecond",
    "LateFightStartProgress", "LateFightSpeedBoost",
    "FishMargin", "CalmSpeedMin", "CalmSpeedMax", "CalmPauseMin", "CalmPauseMax",
    "CalmMoveMin", "CalmMoveMax",
    "PullIntervalMin", "PullIntervalMax", "PullBurstAmplitude", "PullBurstStepSeconds",
    "PullBurstStepsMin", "PullBurstStepsMax",
    "DashTelegraphSeconds", "DashFirstDelayMin", "DashFirstDelayMax",
    "DashIntervalMin", "DashIntervalMax", "DashSpeed", "MaxDashes",
    "MaxStepSeconds",
]

FISH_HEADER = """[gd_resource type="Resource" script_class="FishDefinition" load_steps=2 format=3]

[ext_resource type="Script" path="res://scripts/gameplay/FishDefinition.cs" id="1_fishdef"]

[resource]
script = ExtResource("1_fishdef")
"""

SCENE_HEADER = """[gd_resource type="Resource" script_class="SceneDefinition" load_steps=2 format=3]

[ext_resource type="Script" path="res://scripts/gameplay/SceneDefinition.cs" id="1_scenedef"]

[resource]
script = ExtResource("1_scenedef")
"""


def literal(value):
    """Godot 文本资源里的字符串字面量。"""
    return json.dumps(value, ensure_ascii=False)


def read_legacy_fight_fields(fish_id):
    """从现有鲤鱼/鲢鱼资源读取完整遛鱼参数，避免覆盖既有手感。"""
    path = ROOT / "data" / f"fish_{fish_id}.tres"
    if not path.is_file():
        raise SystemExit(f"缺少 {path.relative_to(ROOT)}：无法保留 {fish_id} 的原有遛鱼参数")
    values = {}
    for line in path.read_text(encoding="utf-8").splitlines():
        match = re.match(r"^([A-Za-z0-9_]+) = (.+)$", line.strip())
        if match:
            values[match.group(1)] = match.group(2).strip()
    missing = [field for field in LEGACY_FIGHT_FIELDS if field not in values]
    if missing:
        raise SystemExit(f"{path.relative_to(ROOT)} 缺少遛鱼参数：{', '.join(missing)}")
    return [(field, values[field]) for field in LEGACY_FIGHT_FIELDS]


def fish_fields(fish_id, item, legacy_fields=None):
    source = item["source_id"]
    if source not in DESCRIPTIONS:
        raise SystemExit(f"fish-data.json 缺少鱼种描述：{source}")
    price = item["price"]
    direct = item["mode"] == "direct"
    windows = [f"{start}-{end}" for start, end in item["availability"]["windows"]]
    size = item.get("size_cm") or [0, 0]

    lines = [
        ("Id", literal(fish_id)),
        ("DisplayName", literal(item["name"])),
        ("Description", literal(DESCRIPTIONS[source])),
        ("SpritePath", literal(f"res://assets/art/fish/{fish_id}.png")),
        ("BasePrice", str(price["normal"])),
        ("SilverPrice", str(0 if direct else price["silver"])),
        ("GoldPrice", str(0 if direct else price["gold"])),
        ("IridiumPrice", str(0 if direct else price["iridium"])),
        ("Category", literal(item["category"])),
        ("Mode", literal(item["mode"])),
        ("Difficulty", str(0 if direct else item["difficulty"])),
        ("Profile", literal(item["profile"])),
        ("Behavior", literal("" if direct else item["behavior"])),
        ("QualityRule", literal(item["quality_rule"])),
        ("SourceId", literal(source)),
        ("SizeMinCm", str(0 if direct else size[0])),
        ("SizeMaxCm", str(0 if direct else size[1])),
        ("RequiresCatch", literal(item["requires_catch"] or "")),
        ("AvailabilityWeather", literal(item["availability"]["weather"])),
    ]
    if windows:
        lines.append(("AvailabilityWindows", "PackedStringArray(" + ", ".join(literal(w) for w in windows) + ")"))

    wait = item.get("wait_override_seconds")
    if wait is not None:
        if direct:
            raise SystemExit(f"{fish_id} 是直收类，等待时间由难度档位决定，不应设置 wait_override_seconds")
        if len(wait) != 2 or not (0 < wait[0] <= wait[1] <= MAX_WAIT_SECONDS):
            raise SystemExit(
                f"{fish_id} 的 wait_override_seconds 应为 [最小, 最大] 且不超过 {MAX_WAIT_SECONDS} 秒"
            )
    if item.get("fight_override"):
        if not wait:
            raise SystemExit(f"{fish_id} 标记了完整覆写但缺少 wait_override_seconds")
        lines.append(("FightOverride", "true"))
        lines.append(("WaitMinSeconds", f"{wait[0]:.1f}"))
        lines.append(("WaitMaxSeconds", f"{wait[1]:.1f}"))
        lines.extend(legacy_fields or [])
    elif wait:
        # 普通鱼只覆盖落水后等待时间，其余遛鱼/抛竿参数仍按难度档位与行为修正生成。
        lines.append(("WaitMinSeconds", f"{wait[0]:.1f}"))
        lines.append(("WaitMaxSeconds", f"{wait[1]:.1f}"))
    return lines


def write_fish_resources():
    out_dir = ROOT / "data"
    out_dir.mkdir(exist_ok=True)
    override_ids = [fish_id for fish_id, item in ITEMS.items() if item.get("fight_override")]
    legacy_cache = {fish_id: read_legacy_fight_fields(fish_id) for fish_id in override_ids}

    for fish_id, item in ITEMS.items():
        lines = fish_fields(fish_id, item, legacy_cache.get(fish_id))
        body = "".join(f"{key} = {value}\n" for key, value in lines)
        (out_dir / f"fish_{fish_id}.tres").write_text(FISH_HEADER + body, encoding="utf-8", newline="\n")
    return len(ITEMS), override_ids


def scene_fields(scene_id):
    slots = DATA["scenes"][scene_id]
    ids = [slot["id"] for slot in slots]
    if len(ids) != len(set(ids)):
        raise SystemExit(f"场景 {scene_id} 存在重复鱼种")
    lines = [
        ("Id", literal(scene_id)),
        ("DisplayName", literal(SCENE_TITLES[scene_id])),
        ("BackgroundPath", literal(SCENE_BACKGROUNDS[scene_id])),
        ("PrerequisiteScene", literal(SCENE_PREREQUISITES[scene_id])),
    ]
    for zone, prefix in (("near", "Near"), ("middle", "Middle"), ("far", "Far")):
        zone_slots = [slot for slot in slots if slot["zone"] == zone]
        ids_literal = "PackedStringArray(" + ", ".join(literal(s["id"]) for s in zone_slots) + ")"
        weights_literal = "PackedInt32Array(" + ", ".join(str(s["weight"]) for s in zone_slots) + ")"
        lines.append((f"{prefix}FishIds", ids_literal))
        lines.append((f"{prefix}Weights", weights_literal))
    return lines


def write_scene_resources():
    out_dir = ROOT / "data"
    out_dir.mkdir(exist_ok=True)
    for scene_id in DATA["scene_order"]:
        lines = scene_fields(scene_id)
        body = "".join(f"{key} = {value}\n" for key, value in lines)
        (out_dir / f"scene_{scene_id}.tres").write_text(SCENE_HEADER + body, encoding="utf-8", newline="\n")
    return len(DATA["scene_order"])


def copy_sprites():
    out_dir = ROOT / "assets/art/fish"
    out_dir.mkdir(parents=True, exist_ok=True)
    copied = 0
    for fish_id, item in ITEMS.items():
        source = BASE / item["sprite"]
        if not source.is_file():
            raise SystemExit(f"缺少鱼图素材：{item['sprite']}")
        target = out_dir / f"{fish_id}.png"
        if not target.is_file() or target.read_bytes() != source.read_bytes():
            shutil.copyfile(source, target)
            copied += 1
    return len(ITEMS), copied


RULES_CS_HEADER = """// <auto-generated>
// 本文件由 tools/import_fish_catalog.py 根据 docs/reference/stardew-fish/fintale-catalog.json 的 rules 生成。
// 请勿手改；修改数值请编辑 JSON 草案后重新运行：python tools/import_fish_catalog.py
// </auto-generated>
using System.Collections.Generic;

namespace FinTale.Fishing;

public static partial class FishingRules
{
"""


def cs_string(value):
    """C# 字符串字面量。"""
    return json.dumps(value, ensure_ascii=False)


def cs_number(value):
    """C# 数值字面量：保持 JSON 原值，布尔输出 true/false。"""
    if isinstance(value, bool):
        return "true" if value else "false"
    if isinstance(value, int):
        return str(value)
    if isinstance(value, float):
        return repr(value)
    raise SystemExit(f"不支持的规则数值类型：{value!r}")


def clock_minutes(text):
    """把 HH:mm 换算为时钟分钟（用于生成 DayStartClockMinute 等常量）。"""
    parts = text.split(":")
    if len(parts) != 2 or not all(part.isdigit() for part in parts):
        raise SystemExit(f"rules 时钟时间格式无效：{text}")
    hour, minute = map(int, parts)
    if not (0 <= hour < 24 and 0 <= minute < 60):
        raise SystemExit(f"rules 时钟时间超出范围：{text}")
    return hour * 60 + minute


def validate_rules():
    """生成前校验 rules 节的结构，避免错误数值写入 C# 常量。"""
    rules = DATA["rules"]
    order = rules["quality_order"]
    if len(rules.get("quality_names", [])) != len(order):
        raise SystemExit("rules.quality_names 缺失或与 quality_order 数量不一致")
    for rod, values in rules["quality_percent"].items():
        if len(values) != len(order) or min(values) < 0 or sum(values) != 100:
            raise SystemExit(f"rules.quality_percent.{rod} 应为 {len(order)} 档、非负且总和 100")
    for key, profile in rules["profiles"].items():
        wait = profile.get("wait_seconds", [])
        if len(wait) != 2 or not (0 < wait[0] <= wait[1] <= MAX_WAIT_SECONDS):
            raise SystemExit(
                f"rules.profiles.{key}.wait_seconds 应为 [最小, 最大] 且不超过 {MAX_WAIT_SECONDS} 秒"
            )
        if key != "direct" and len(profile.get("calm_speed", [])) != 2:
            raise SystemExit(f"rules.profiles.{key}.calm_speed 应为 [最小, 最大]")
    for key, modifier in rules["behavior_modifiers"].items():
        unknown = set(modifier) - {"max_dashes_delta", "down_chance"}
        if unknown:
            raise SystemExit(f"rules.behavior_modifiers.{key} 含未知字段：{sorted(unknown)}")


def write_rules_csharp():
    """由 JSON rules 生成 C# 规则常量与概率/档位表，取代手工维护。"""
    validate_rules()
    rules = DATA["rules"]
    lines = [
        f"    public const bool DefaultUseTime = {cs_number(rules['use_time'])};",
        f"    public const bool DefaultUseWeather = {cs_number(rules['use_weather'])};",
        f"    public const int DuplicateLimit = {cs_number(DATA['duplicate_limit'])};",
        f"    public const double BiteWindowSeconds = {cs_number(rules['bite_seconds'])};",
        f"    public const double BarHalfHeight = {cs_number(rules['bar_half_height'])};",
        f"    public const double InitialProgress = {cs_number(rules['initial_progress'])};",
        f"    public const int PerfectRankBonus = {cs_number(rules['perfect_rank_bonus'])};",
        f"    /// <summary>游戏日 {rules['day_start']} 起点（时钟分钟）。</summary>",
        f"    public const int DayStartClockMinute = {clock_minutes(rules['day_start'])};",
        f"    /// <summary>游戏日次日 {rules['day_end']} 终点（时钟分钟）。</summary>",
        f"    public const int DayEndClockMinute = {clock_minutes(rules['day_end'])};",
        "    /// <summary>次日终点在连续时间轴上的分钟数（24:00 + 终点）。</summary>",
        "    public const int DayEndTimelineMinute = 24 * 60 + DayEndClockMinute;",
        "    /// <summary>游戏日总分钟数：起点到次日终点。</summary>",
        "    public const int DayLengthMinutes = DayEndTimelineMinute - DayStartClockMinute;",
        f"    public const double RealMinutesPerGameDay = {cs_number(rules['real_minutes_per_game_day'])};",
        f"    public const int MaxConsecutiveSameWeatherDays = {cs_number(rules['max_consecutive_same_weather_days'])};",
        "",
        "    public static readonly string[] WeatherCodes = { "
        + ", ".join(cs_string(code) for code in rules["weather_codes"]) + " };",
        "    public static readonly string[] QualityOrder = { "
        + ", ".join(cs_string(code) for code in rules["quality_order"]) + " };",
        "    public static readonly string[] QualityNames = { "
        + ", ".join(cs_string(name) for name in rules["quality_names"]) + " };",
        "",
        "    public static readonly IReadOnlyDictionary<string, int[]> QualityPercent = new Dictionary<string, int[]>",
        "    {",
    ]
    for rod, values in rules["quality_percent"].items():
        lines.append(f"        [{cs_string(rod)}] = new[] {{ {', '.join(str(v) for v in values)} }},")
    lines += ["    };", ""]
    lines += [
        "    public static readonly IReadOnlyDictionary<string, DifficultyProfile> Profiles = new Dictionary<string, DifficultyProfile>",
        "    {",
    ]
    for key, profile in rules["profiles"].items():
        lines.append(f"        [{cs_string(key)}] = new()")
        lines.append("        {")
        lines.append(f"            Label = {cs_string(profile['label'])},")
        lines.append(f"            MaxDifficulty = {cs_number(profile['max_difficulty'])},")
        wait = profile["wait_seconds"]
        lines.append(f"            WaitMinSeconds = {cs_number(wait[0])},")
        lines.append(f"            WaitMaxSeconds = {cs_number(wait[1])},")
        for json_key, cs_name in (
            ("interval_scale", "IntervalScale"),
            ("progress_gain_per_second", "ProgressGainPerSecond"),
            ("progress_decay_per_second", "ProgressDecayPerSecond"),
        ):
            if json_key in profile:
                lines.append(f"            {cs_name} = {cs_number(profile[json_key])},")
        if "calm_speed" in profile:
            calm = profile["calm_speed"]
            lines.append(f"            CalmSpeedMin = {cs_number(calm[0])},")
            lines.append(f"            CalmSpeedMax = {cs_number(calm[1])},")
        if "max_dashes" in profile:
            lines.append(f"            MaxDashes = {cs_number(profile['max_dashes'])},")
        if "dash_telegraph_seconds" in profile:
            lines.append(f"            DashTelegraphSeconds = {cs_number(profile['dash_telegraph_seconds'])},")
        lines.append("        },")
    lines += ["    };", ""]
    lines += [
        "    public static readonly IReadOnlyDictionary<string, BehaviorModifier> BehaviorModifiers = new Dictionary<string, BehaviorModifier>",
        "    {",
    ]
    for key, modifier in rules["behavior_modifiers"].items():
        assignments = []
        if "max_dashes_delta" in modifier:
            assignments.append(f"MaxDashesDelta = {cs_number(modifier['max_dashes_delta'])}")
        if "down_chance" in modifier:
            assignments.append(f"DownChance = {cs_number(modifier['down_chance'])}")
        suffix = f" {{ {', '.join(assignments)} }}" if assignments else ""
        lines.append(f"        [{cs_string(key)}] = new(){suffix},")
    lines += ["    };", "}", ""]

    out = ROOT / "scripts/fishing/FishingRules.Generated.cs"
    out.write_text(RULES_CS_HEADER + "\n".join(lines), encoding="utf-8", newline="\n")
    return out


def main():
    if len(ITEMS) != 77:
        raise SystemExit(f"鱼种数量异常：{len(ITEMS)}")
    counts = {scene: len(slots) for scene, slots in DATA["scenes"].items()}
    if counts != {"river": 26, "ocean": 32, "underground": 22}:
        raise SystemExit(f"场景图鉴格数量异常：{counts}")

    rules_path = write_rules_csharp()
    fish_count, override_ids = write_fish_resources()
    scene_count = write_scene_resources()
    sprite_count, copied = copy_sprites()
    print(
        f"OK: {fish_count} fish resources, {scene_count} scene resources, "
        f"{sprite_count} runtime sprites ({copied} updated), "
        f"rules -> {rules_path.relative_to(ROOT)}; "
        f"fight overrides: {', '.join(override_ids)}"
    )


if __name__ == "__main__":
    main()
