"""检查 FinTale 图鉴配置，并从同一份数据生成逐鱼试玩表。"""
import json
from collections import Counter
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
BASE = ROOT / "docs/reference/stardew-fish"
DATA = json.loads((BASE / "fintale-catalog.json").read_text(encoding="utf-8"))
RULES = DATA["rules"]
ITEMS = DATA["items"]
ZONES = {"near": "近岸", "middle": "中距离", "far": "远水"}
WEATHER = {"any": "不限", "sunny": "晴", "rain": "雨"}
# 正式版本等待上限：玩家不会长时间盯守，难点放在遛鱼而非等待。
MAX_WAIT_SECONDS = 30


def minute(clock):
    """把跨午夜的时段放在从开局到次日的连续时间轴上。"""
    h, m = map(int, clock.split(":"))
    assert 0 <= h < 24 and 0 <= m < 60
    start = int(RULES["day_start"][:2])
    return (h + 24 * (h < start)) * 60 + m


def check_pool(rows):
    """按整分钟验证四种开关组合，先锁住二代检查最小鱼池。"""
    start, end = map(minute, (RULES["day_start"], RULES["day_end"]))
    ids = {r["id"] for r in rows}
    assert len(ids) == len(rows) and all(r["weight"] > 0 for r in rows)
    masks = {}
    for key in ids:
        item = ITEMS[key]
        parent = item["requires_catch"]
        if parent:
            assert parent in ids and ITEMS[parent]["category"] == "legendary"
        a = item["availability"]
        spans = [(minute(l), minute(r)) for l, r in a["windows"]] or [(start, end)]
        assert all(start <= l < r <= end for l, r in spans)
        assert a["weather"] in WEATHER
        masks[key] = (spans, a["weather"])

    # 所有条件只在区间端点变化，检查各段起点即可覆盖整天。
    points = {start}
    for spans, _ in masks.values():
        points.update(t for span in spans for t in span if t < end)
    for timed in (False, True):
        for wet in (False, True):
            reachable = set()
            for t in sorted(points):
                for sky in RULES["weather_codes"]:
                    eligible = {k for k, (spans, weather) in masks.items()
                                if (not wet or weather in ("any", sky))
                                and (not timed or any(l <= t < r for l, r in spans))}
                    assert any(not ITEMS[k]["requires_catch"] for k in eligible), (ids, t, sky)
                    reachable.update(eligible)
            assert reachable == ids, ids - reachable


def make_table():
    """输出普通抽取概率，前置未解锁和已解锁分列。"""
    lines = ["# FinTale 逐鱼概率与可钓时间", "",
             "由 tools/check_fish_catalog.py 生成。当前游戏已启用时段与天气筛选；下表“初始 / 二代全开放”两列是关闭时段和天气、未触发保底时的基准概率，便于对比调参。实际每竿概率会按松手时的时刻和天气剔除不可钓项后变化，例如河流近岸鲤鱼基准 20.33%，晴天 12:00 剔除鲷鱼后为 22.94%。初始列锁住全部二代，开放列已解锁全部二代。百分比四舍五入。", "",
             "时段和天气列是实际筛选条件，起点包含、终点不包含；次日 02:00 结束，24:00 表示游戏日终点，全天按游戏日计算。夜市鱼的夜间窗口是项目建议。难度括号内为参考分，蟹笼类为暂定分。品质“随竿”指竹竿普通、银、金、铱依次为 70%、25%、5%、0%，完美升一档。", "",
             "详见[实施规则](../../fish-balance-plan.md)和[图鉴与价格](fintale-catalog.md)。等待秒数为正式配置的落水后等待区间，各档位均不超过 30 秒。", ""]
    assert all(0 < p["wait_seconds"][0] <= p["wait_seconds"][1] <= MAX_WAIT_SECONDS
               for p in RULES["profiles"].values()), "存在超过 30 秒的等待档位"
    total = Counter()
    for scene, title, count in zip(DATA["scene_order"], ["河流","海洋","地下河"], [26,32,22], strict=True):
        slots = DATA["scenes"][scene]
        assert len(slots) == len({r["id"] for r in slots}) == count
        assert all(r["zone"] in ZONES for r in slots)
        total.update(r["id"] for r in slots)
        lines += [f"## {title}（{count}）", "",
                  "| 力度 | 渔获 | 初始 | 二代全开放 | 难度 | 等待秒数 | 品质 | 可钓时间 | 天气 | 须先钓到 |",
                  "|---|---|---:|---:|---|---|---|---|---|---|"]
        for zone, label in ZONES.items():
            rows = [r for r in slots if r["zone"] == zone]
            check_pool(rows)
            full = sum(r["weight"] for r in rows)
            base = sum(r["weight"] for r in rows if not ITEMS[r["id"]]["requires_catch"])
            for r in rows:
                x = ITEMS[r["id"]]
                parent = x["requires_catch"]
                a = x["availability"]
                profile = RULES["profiles"][x["profile"]]
                direct = x["mode"] == "direct"
                assert not (direct and "wait_override_seconds" in x), (x["id"], "直收类不应配置等待覆盖")
                low, high = x.get("wait_override_seconds", profile["wait_seconds"])
                assert 0 < low <= high <= MAX_WAIT_SECONDS, (x["id"], low, high)
                assert (BASE / x["sprite"]).is_file()
                assert (x["quality_rule"] == "normal_only") == direct
                assert direct or x["behavior"] in RULES["behavior_modifiers"]
                score = profile["label"] + ("" if direct else f"（{x['difficulty']}）")
                hours = "、".join(
                    f"{'24:00' if l == '00:00' else l}–{'24:00' if r == '00:00' else r}"
                    for l, r in a["windows"]) or "全天"
                cells = [label, x["name"], "0%" if parent else f"{r['weight']/base:.2%}",
                         f"{r['weight']/full:.2%}", score, f"{low}–{high}",
                         "普通" if direct else "随竿", hours, WEATHER[a["weather"]],
                         ITEMS[parent]["name"] if parent else "—"]
                lines.append("| " + " | ".join(cells) + " |")
        lines.append("")
    assert set(total) == set(ITEMS) and len(total) == 77
    assert all(len(v) == 4 and min(v) >= 0 and sum(v) == 100 for v in RULES["quality_percent"].values())
    assert len(RULES["quality_names"]) == len(RULES["quality_order"]) == 4
    return "\n".join(lines)


def check_generated_wait_fields():
    """生成资源必须与配置草案的逐鱼等待设置一致，含普通鱼单独设置的 wait_override_seconds。"""
    for fish_id, item in ITEMS.items():
        path = ROOT / "data" / f"fish_{fish_id}.tres"
        assert path.is_file(), f"缺少生成资源：{path.relative_to(ROOT)}"
        fields = {}
        for line in path.read_text(encoding="utf-8").splitlines():
            key, sep, value = line.partition(" = ")
            if sep:
                fields[key.strip()] = value.strip()
        wait = item.get("wait_override_seconds")
        if wait is None:
            assert "WaitMinSeconds" not in fields and "WaitMaxSeconds" not in fields, (
                f"{fish_id} 未设置等待覆盖，但生成资源包含 WaitMin/Max 字段"
            )
            continue
        assert len(wait) == 2 and 0 < wait[0] <= wait[1] <= MAX_WAIT_SECONDS, (fish_id, wait)
        actual = (fields.get("WaitMinSeconds"), fields.get("WaitMaxSeconds"))
        expected = (f"{wait[0]:.1f}", f"{wait[1]:.1f}")
        assert actual == expected, (
            f"{fish_id} 生成资源等待覆盖 {actual} 与配置草案 {wait} 不一致；请重新运行 tools/import_fish_catalog.py"
        )


if __name__ == "__main__":
    check_generated_wait_fields()
    (BASE / "fintale-balance.md").write_text(make_table(), encoding="utf-8", newline="\n")
    print("OK: 77 items, 80 slots, 9 pools, 4 time/weather modes; generated wait overrides match catalog")
