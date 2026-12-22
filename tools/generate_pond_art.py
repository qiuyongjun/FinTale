"""生成 FinTale 的原创像素池塘素材，无需第三方依赖。"""

import math
import random
import struct
import zlib
from pathlib import Path

OUTPUT = Path(__file__).resolve().parents[1] / "assets" / "art"
WIDTH, HEIGHT = 144, 118


class Canvas:
    """在低分辨率网格上绘制像素，再整数放大输出。"""

    def __init__(self, color=None):
        self.pixels = [[color for _ in range(WIDTH)] for _ in range(HEIGHT)]

    def dot(self, x, y, color):
        """限制绘制范围，允许图形自然延伸到画面外。"""
        x, y = round(x), round(y)
        if 0 <= x < WIDTH and 0 <= y < HEIGHT:
            self.pixels[y][x] = color

    def rect(self, x, y, w, h, color):
        """绘制像素矩形。"""
        for yy in range(y, y + h):
            for xx in range(x, x + w):
                self.dot(xx, yy, color)

    def ellipse(self, x, y, rx, ry, color):
        """用硬边椭圆组成像素轮廓。"""
        for yy in range(-ry, ry + 1):
            for xx in range(-rx, rx + 1):
                if (xx / max(rx, 1)) ** 2 + (yy / max(ry, 1)) ** 2 <= 1:
                    self.dot(x + xx, y + yy, color)

    def line(self, points, color, width=1):
        """连接折线，用于树枝、工具和鱼竿。"""
        for (x1, y1), (x2, y2) in zip(points, points[1:]):
            steps = max(abs(x2 - x1), abs(y2 - y1), 1)
            for i in range(steps + 1):
                x, y = x1 + (x2 - x1) * i / steps, y1 + (y2 - y1) * i / steps
                self.rect(round(x), round(y), width, width, color)

    def polygon(self, points, color):
        """用扫描线填充不规则岸线和衣物。"""
        for y in range(min(p[1] for p in points), max(p[1] for p in points) + 1):
            intersections = []
            for (x1, y1), (x2, y2) in zip(points, points[1:] + points[:1]):
                if min(y1, y2) <= y < max(y1, y2):
                    intersections.append(x1 + (y - y1) * (x2 - x1) / (y2 - y1))
            intersections.sort()
            for left, right in zip(intersections[::2], intersections[1::2]):
                for x in range(math.ceil(left), math.floor(right) + 1):
                    self.dot(x, y, color)

    def save(self, name, bounds=(0, 0, WIDTH, HEIGHT)):
        """输出两倍大小的透明或不透明 PNG。"""
        x0, y0, x1, y1 = bounds
        rows = bytearray()
        for y in range(y0, y1):
            row = bytearray([0])
            for x in range(x0, x1):
                value = self.pixels[y][x]
                rgba = bytes.fromhex(value + "ff") if value else bytes(4)
                row.extend(rgba * 2)
            rows.extend(row * 2)

        def chunk(kind, data):
            """封装 PNG 数据块。"""
            return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data) & 0xffffffff)

        header = struct.pack(">IIBBBBB", (x1 - x0) * 2, (y1 - y0) * 2, 8, 6, 0, 0, 0)
        data = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header) + chunk(b"IDAT", zlib.compress(rows, 9)) + chunk(b"IEND", b"")
        (OUTPUT / name).write_bytes(data)


def draw_scene():
    """绘制完整闭合的池岸、草地和岸边小物。"""
    rng = random.Random(42)
    c = Canvas("739349")
    grass = ["668741", "7c9c4e", "88a655", "6f9045"]
    for _ in range(2400):
        x, y = rng.randrange(WIDTH), rng.randrange(HEIGHT)
        c.rect(x, y, rng.choice([1, 2, 3]), 1, rng.choice(grass))

    # 外圈泥土、浅滩和水面共用轮廓，四周都留有陆地。
    shore = [(7, 51), (16, 42), (31, 37), (48, 36), (65, 39), (79, 44),
             (90, 53), (94, 65), (93, 79), (87, 92), (77, 102), (59, 109),
             (39, 111), (22, 107), (10, 99), (5, 87), (4, 70)]
    water = [(10, 53), (18, 46), (32, 41), (48, 40), (64, 43), (77, 48),
             (86, 56), (90, 66), (89, 78), (83, 90), (74, 98), (58, 105),
             (40, 107), (24, 103), (13, 96), (9, 85), (8, 70)]
    c.polygon([(x, y + 2) for x, y in shore], "555f31")
    c.polygon(shore, "a48448")
    c.line(shore + shore[:1], "c09e5d")
    c.polygon(water, "66aa9a")
    inner = [(13, 55), (21, 48), (34, 44), (49, 43), (63, 46), (75, 51),
             (83, 58), (87, 68), (85, 79), (80, 88), (71, 96), (56, 102),
             (40, 104), (26, 100), (16, 94), (12, 84), (11, 70)]
    c.polygon(inner, "398d87")
    c.polygon([(16, 64), (25, 53), (39, 48), (56, 49), (71, 54), (80, 62),
               (83, 72), (78, 84), (66, 94), (49, 99), (33, 97), (20, 91), (15, 80)], "32817e")
    for _ in range(300):
        x, y = rng.randrange(15, 82), rng.randrange(47, 101)
        if ((x - 48) / 33) ** 2 + ((y - 74) / 25) ** 2 < 0.88:
            c.rect(x, y, rng.choice([1, 2, 3, 5]), 1, rng.choice(["47938c", "3b8882", "559e92", "60a69a"]))
    for x, y in [(17, 57), (23, 51), (72, 53), (79, 86), (25, 96), (65, 96)]:
        c.ellipse(x, y + 1, 3, 1, "306e61")
        c.ellipse(x, y, 3, 1, "659c57")
        c.dot(x + 1, y - 1, "9cb970")

    # 草丛和小石沿岸分布，避免覆盖落点区域。
    for x, y in shore:
        for _ in range(7):
            xx, yy = x + rng.randrange(-3, 4), y + rng.randrange(-2, 3)
            c.rect(xx, yy, rng.choice([1, 2]), 1, rng.choice(["b79759", "907641", "c6a464"]))
    for x, y in [(5, 43), (15, 37), (32, 32), (55, 33), (78, 39), (92, 49),
                 (99, 62), (99, 83), (91, 98), (79, 108), (16, 111), (4, 94)]:
        for dx in range(-3, 4):
            c.line([(x + dx, y), (x + dx + rng.choice([-1, 0, 1]), y - rng.randrange(2, 5))],
                   rng.choice(["456d36", "547b39", "90ad53"]))

    # 远处木栅栏与树冠形成上方背景。
    c.line([(0, 25), (143, 22)], "685335", 2)
    c.line([(0, 29), (143, 26)], "907044", 2)
    for x in range(4, 145, 13):
        c.rect(x, 21, 3, 11, "614b30")
        c.rect(x + 1, 21, 1, 9, "a4824e")
    for x, y, r in [(3, 6, 17), (24, -2, 17), (49, 2, 16), (77, -3, 16), (102, 0, 19), (135, 6, 23)]:
        c.rect(x - 2, y + 4, 5, 17, "624b32")
        c.rect(x - 1, y + 5, 2, 13, "997342")
        c.ellipse(x + 1, y + 1, r, 10, "365c35")
        c.ellipse(x, y - 2, r - 1, 9, "4b7438")
        for _ in range(35):
            xx, yy = x + rng.randrange(-r + 2, r - 1), y + rng.randrange(-8, 5)
            if ((xx - x) / r) ** 2 + ((yy - y + 2) / 9) ** 2 < 0.8:
                c.rect(xx, yy, 2, 1, rng.choice(["5c853e", "689244", "789b49"]))
    for _ in range(70):
        x, y = rng.randrange(100, 144), rng.randrange(33, 117)
        if rng.random() < 0.55:
            c.line([(x, y), (x - 1, y - 2)], "52753b")
            c.dot(x + 1, y - 2, "90a953")
        else:
            c.dot(x, y, "e4c86c")
            c.dot(x + 1, y, "f1df9a")

    # 工具箱、鱼篓和备用工具放在角色身后。
    c.ellipse(135, 94, 8, 3, "526d38")
    c.rect(128, 85, 13, 8, "5d422a")
    c.rect(129, 85, 11, 6, "9c713d")
    c.rect(128, 84, 13, 3, "b18a4e")
    c.rect(133, 87, 3, 3, "d2ae60")
    c.ellipse(118, 100, 7, 3, "526d38")
    c.rect(112, 93, 12, 6, "795332")
    c.ellipse(118, 93, 6, 2, "b1874c")
    c.ellipse(118, 93, 4, 1, "61472d")
    for x in range(113, 124, 2):
        c.rect(x, 95, 1, 4, "b58b50")
    c.line([(129, 103), (139, 98)], "604a30", 2)
    c.line([(129, 102), (139, 97)], "b28a4e")
    c.rect(138, 96, 4, 3, "78877b")
    c.save("pond_bank_v1.png")
    return c


def draw_fisher():
    """绘制朝左坐在木板凳上的角色和鱼竿透明图层。"""
    c = Canvas()
    c.ellipse(119, 91, 13, 4, "526d38")
    # 凳腿与座面先画，人物盖住后侧。
    c.line([(117, 85), (115, 92)], "64462d", 2)
    c.line([(127, 85), (129, 92)], "64462d", 2)
    c.rect(115, 83, 15, 4, "5d402b")
    c.rect(115, 83, 15, 2, "bd9255")
    # 腿、靴子、上衣和手臂采用深色轮廓保证缩小后清楚。
    c.polygon([(119, 77), (128, 78), (126, 83), (117, 86), (114, 91), (110, 90), (112, 83)], "493b32")
    c.polygon([(119, 78), (126, 79), (124, 82), (115, 85), (113, 88), (112, 86), (114, 82)], "46667a")
    c.rect(109, 89, 6, 3, "513a29")
    c.rect(110, 89, 4, 1, "92633c")
    c.polygon([(119, 65), (126, 64), (130, 70), (129, 79), (123, 82), (117, 78), (116, 71)], "493b31")
    c.polygon([(120, 66), (125, 66), (128, 71), (127, 78), (122, 79), (118, 76), (118, 71)], "467a9a")
    c.rect(123, 68, 3, 8, "689bb1")
    c.polygon([(119, 68), (122, 70), (118, 75), (112, 75), (111, 73), (116, 72)], "345569")
    c.line([(119, 70), (116, 73), (112, 73)], "6698ab", 2)
    c.rect(110, 72, 3, 3, "d79a61")
    c.ellipse(122, 61, 5, 6, "593b29")
    c.ellipse(120, 61, 4, 5, "dfa66d")
    c.rect(116, 60, 2, 3, "dfa66d")
    c.dot(118, 60, "3d3028")
    c.rect(124, 60, 3, 5, "73492c")
    c.ellipse(121, 56, 9, 3, "71502c")
    c.ellipse(121, 55, 8, 2, "d6a654")
    c.polygon([(116, 54), (118, 50), (124, 50), (127, 54)], "76512d")
    c.polygon([(117, 53), (119, 50), (123, 50), (125, 53)], "e4b966")
    c.rect(117, 53, 9, 1, "a66a36")
    # 竿尖位于场景坐标 (130, 82)，与鱼线起点一致。
    c.line([(65, 41), (78, 48), (94, 58), (111, 71)], "58412b", 2)
    c.line([(65, 41), (78, 48), (94, 58), (111, 71)], "c39653")
    c.line([(108, 69), (115, 74)], "704529", 2)
    c.rect(110, 72, 3, 3, "a8a18a")
    c.save("fisher_seated_v1.png", (60, 38, 134, 96))
    return c


if __name__ == "__main__":
    OUTPUT.mkdir(parents=True, exist_ok=True)
    scene = draw_scene()
    fisher = draw_fisher()
    # 预览图合并静态图层，游戏仍分别加载以支持人物动作。
    for y in range(HEIGHT):
        for x in range(WIDTH):
            if fisher.pixels[y][x] is not None:
                scene.pixels[y][x] = fisher.pixels[y][x]
    scene.save("pond_preview_v1.png")
