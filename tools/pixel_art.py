"""春溪塘的原生像素图层。仅使用 Python 标准库。"""

import math
import struct
import zlib
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
ART = ROOT / 'assets/art/spring'
W, H = 288, 236


def chunk(kind, data):
    """封装 PNG 数据块。"""
    return struct.pack('>I', len(data)) + kind + data + struct.pack('>I', zlib.crc32(kind + data))


class Canvas:
    """整数像素画板，空像素透明。"""

    def __init__(self, w=W, h=H, fill=None):
        """允许每个精灵单独设置尺寸。"""
        self.w, self.h = w, h
        self.rows = [[fill] * w for _ in range(h)]

    def box(self, x, y, w, h, color):
        """在画板边界裁切。"""
        left, right = max(x, 0), min(x+w, self.w)
        if left < right:
            for row in self.rows[max(y, 0):max(y+h, 0)]:
                row[left:right] = [color] * (right-left)

    def oval(self, x, y, a, b, color):
        """硬边像素椭圆。"""
        for dy in range(-b, b+1):
            dx = round(a * math.sqrt(1 - (dy/(b+0.25))**2))
            self.box(x-dx, y+dy, 2*dx+1, 1, color)

    def line(self, points, color, width=1):
        """连接像素折线。"""
        for (x, y), (u, v) in zip(points, points[1:]):
            n = max(abs(u-x), abs(v-y), 1)
            for i in range(n+1):
                self.box(round(x+(u-x)*i/n), round(y+(v-y)*i/n), width, width, color)

    def stamp(self, x, y, rows, palette, scale=1):
        """按调色板绘制手工精灵。"""
        for j, row in enumerate(rows.split()):
            for i, ch in enumerate(row):
                if ch != '.':
                    self.box(x+i*scale, y+j*scale, scale, scale, palette[ch])

    def paste(self, sprite, x, y):
        """叠加透明精灵。"""
        for j, row in enumerate(sprite.rows):
            for i, color in enumerate(row):
                if color:
                    self.box(x+i, y+j, 1, 1, color)

    def save(self, name):
        """输出原尺寸 RGBA 贴图。"""
        header = struct.pack('>IIBBBBB', self.w, self.h, 8, 6, 0, 0, 0)
        data = bytearray()
        for row in self.rows:
            pixels = (bytes.fromhex(c+'ff') if c else bytes(4) for c in row)
            data.extend(b'\0' + b''.join(pixels))
        (ART / name).write_bytes(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', header)
                                 + chunk(b'IDAT', zlib.compress(data, 9)) + chunk(b'IEND', b''))
