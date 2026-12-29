"""FinTale 原创拟音。只依赖 Python 标准库，时间以秒计，频率以 Hz 计。"""

from array import array
from math import cos, exp, pi, sin, sqrt, tanh, tau
from pathlib import Path
from random import Random
import sys
import wave

OUT = Path(__file__).resolve().parents[1] / 'assets' / 'audio'
RATE = 24000


class Clip:
    """离线叠加水滴、木材、空气和金属的瞬态与共振。"""

    def __init__(self, name, seconds):
        """按文件名固定随机源，单独调整一个音效不会影响其他文件。"""
        self.name = name
        self.rng = Random(name)
        self.data = [0.] * round(seconds * RATE)

    def ping(self, at, length, freq, end, gain, decay=5, attack=.002, grit=0):
        """阻尼振动叠加快速滑音，轻微削波保留像素游戏的颗粒感。"""
        start = round(at * RATE)
        phase = 0.
        for i in range(min(round(length * RATE), len(self.data) - start)):
            u = i / (length * RATE)
            phase += tau / RATE * (end + (freq - end) * (1 - u) ** 3)
            x = sin(phase)
            if grit:
                x = tanh(x * (1 + grit))
            env = min(1, i / (attack * RATE), (1 - u) * 10) * exp(-decay * u)
            self.data[start + i] += x * gain * env

    def rush(self, at, length, low, high, gain, attack=.01, decay=4):
        """用两个低通之差限制噪声频带，区分挥竿的风声与较厚的水声。"""
        start = round(at * RATE)
        a, b = [1 - exp(-tau * f / RATE) for f in (low, high)]
        slow = fast = 0.
        for i in range(min(round(length * RATE), len(self.data) - start)):
            noise = self.rng.uniform(-1, 1)
            slow += a * (noise - slow)
            fast += b * (noise - fast)
            u = i / (length * RATE)
            env = min(1, i / (attack * RATE), (1 - u) * 9) * exp(-decay * u)
            self.data[start + i] += gain * env * (fast - slow)

    def tap(self, at, freq, gain=1):
        """短促的空心木片敲击，叠加接触瞬间的摩擦声。"""
        self.ping(at, .077, freq, freq * .76, gain, 6, .001, .6)
        self.ping(at, .041, freq * 2.42, freq * 2.2, gain * .35)
        self.rush(at, .034, 870, 5100, gain * .63, .001)

    def ratchet(self, at, steps, interval, gain):
        """卷线器的棘轮逐渐减速，齿距和力度有少量偏差。"""
        for i in range(steps):
            self.tap(at, self.rng.uniform(780, 1050), gain * (1 - .7 * i / steps))
            at += interval * self.rng.uniform(.91, 1.08)
            interval *= 1.16

    def spray(self, at, length, count, gain):
        """水泡破裂时频率上滑，水滴从密到疏散开。"""
        for _ in range(count):
            t = self.rng.random() ** 2
            f = self.rng.uniform(380, 1950)
            self.ping(at + length * t, 30 / f, f, 1.52 * f,
                      gain * self.rng.uniform(.3, 1) * (1 - .65 * t), 3)

    def glint(self, at, freq, gain, length):
        """非整数倍的金属共振，越高的泛音越快衰减。"""
        for ratio, weight in ((1, 1), (1.013, .38), (2.56, .25), (4.17, .09)):
            self.ping(at, length / sqrt(ratio), freq * ratio, freq * ratio,
                      gain * weight, 5, .003)

    def save(self, loop=False):
        """环境声首尾等功率交叉淡化，短音效保留峰值余量，避免爆音。"""
        samples = self.data
        if loop:
            overlap = RATE
            for i in range(overlap):
                theta = i * pi / (2 * overlap)
                samples[i] = samples[i - overlap] * cos(theta) + samples[i] * sin(theta)
            del samples[-overlap:]
        else:
            for i in range(240):
                samples[-i - 1] *= i / 240
        peak = max(map(abs, samples))
        block = RATE // 20
        loudest = max(sqrt(sum(x*x for x in samples[i:i+block]) / block)
                      for i in range(0, len(samples), block))
        gain = min(.79 / peak, (.16 if loop else .23) / loudest)
        pcm = array('h', (round(x * gain * 32767) for x in samples))
        if sys.byteorder != 'little':
            pcm.byteswap()
        with wave.open(str(OUT / (self.name + '.wav')), 'wb') as out:
            out.setparams((1, 2, RATE, len(pcm), 'NONE', ''))
            out.writeframes(pcm.tobytes())


def casting():
    """竿柄轻响、满力弹片、挥竿风声与浮漂入水。"""
    c = Clip('charge', .145)
    c.tap(0, 365)
    c.rush(.009, .13, 490, 2760, .5, .035)
    c.ping(.012, .11, 250, 510, .24, 3, .015, 1)
    c.save()

    c = Clip('max', .17)
    c.tap(0, 935, .6)
    c.ping(.003, .16, 665, 1320, .7, 4, .004, 1.4)
    c.save()

    c = Clip('cast', .37)
    c.rush(0, .32, 240, 1470, 1.6, .079, 2.8)
    c.rush(.049, .22, 1290, 5250, .48, .048, 3)
    c.ping(.025, .22, 785, 182, .26, 3.8, .056, .6)
    c.ratchet(.097, 6, .018, .23)
    c.save()

    c = Clip('splash', .42)
    c.ping(0, .12, 152, 328, .82, 5, .002, .6)
    c.rush(0, .33, 175, 3200, .88, .009, 5)
    c.spray(.007, .3, 52, .29)
    c.ping(.105, .101, 515, 890, .27)
    c.save()


def fishing():
    """让咬钩的清亮铃声与冲刺前绷紧的鱼线容易区分。"""
    c = Clip('bite', .56)
    c.rush(0, .155, 240, 2480, .75)
    c.ping(0, .104, 320, 831, .64, 3, .003, 1.6)
    c.spray(0, .132, 18, .14)
    c.glint(.064, 1175, .44, .46)
    c.glint(.143, 1187, .28, .36)
    c.save()

    c = Clip('hook', .32)
    c.tap(.002, 510)
    c.rush(0, .193, 400, 4230, 1, .03)
    c.ping(.008, .17, 210, 805, .44, 3.4, .008, 1.3)
    c.ratchet(.051, 6, .019, .65)
    c.save()

    c = Clip('reel', .18)
    c.ratchet(0, 4, .023, .9)
    c.rush(0, .15, 590, 1950, .62, .009)
    c.save()

    c = Clip('warning', .32)
    c.ratchet(.008, 3, .017, .65)
    c.ping(0, .264, 420, 952, .42, 2.9, .018, 2)
    c.ping(.012, .236, 441, 984, .19, 3, .028, .8)
    c.rush(.006, .28, 770, 3350, .51, .048)
    c.save()

    c = Clip('landing', .62)
    c.rush(0, .42, 190, 4100, 1.21, .025)
    c.rush(.062, .4, 130, 1250, 1.46, .033)
    c.ping(0, .19, 175, 525, .53, 4, .009, .6)
    c.spray(.008, .51, 108, .29)
    c.save()

    c = Clip('escape', .41)
    c.ping(0, .288, 660, 126, .59, 3.2, .004, 1.2)
    c.rush(.07, .24, 180, 1900, .7)
    c.spray(.092, .23, 22, .21)
    c.save()


def rewards():
    """入篓时碰到竹编，新发现额外泛起一层闪光声。"""
    for special in (False, True):
        c = Clip('discovery' if special else 'basket', .73 if special else .29)
        c.tap(0, 286)
        c.tap(.048, 475, .54)
        c.rush(.008, .206, 570, 4430, .56, .01)
        c.ping(.018, .19, 209, 153, .41)
        if special:
            c.ping(.035, .2, 550, 1620, .24, 2.7, .04, .8)
            c.glint(.103, 1485, .45, .611)
            c.spray(.093, .27, 16, .14)
        c.save()

    c = Clip('coins', .38)
    for t, f, g in ((0, 1810, .55), (.043, 1530, .38), (.084, 1880, .26)):
        c.tap(t, 695, g)
        c.glint(t, f, g, .26)
    c.save()

    c = Clip('latch', .147)
    c.tap(0, 1080, .73)
    c.tap(.045, 431)
    c.rush(.023, .088, 910, 5540, .65)
    c.save()

    for name, f, end in (('open', 367, 683), ('close', 532, 269)):
        c = Clip(name, .152)
        c.tap(0, f, .6)
        c.ping(.004, .123, f, end, .61, 3.5, .003, 1.8)
        c.rush(.004, .135, 630, 2890, .37, .021)
        c.save()


def ambience():
    """溪流以细泡为主，海水有退潮间隙，洞穴保留滴水回声，雨声独立叠加。"""
    length = 13
    c = Clip('river', length)
    c.rush(0, length, 165, 1360, .66, .12, 0)
    c.rush(0, length, 1300, 4200, .12, .12, 0)
    for i in range(43):
        t = i * .29
        c.rush(t, 1.12, 340, 2120, c.rng.uniform(.08, .51), .25, 2.8)
        c.spray(t, .51, 36, c.rng.uniform(.04, .12))
    c.save(loop=True)

    c = Clip('ocean', length)
    c.rush(0, length, 62, 433, 1, .1, 0)
    for t, strength in ((.33, .81), (4.4, 1), (8.09, .69)):
        c.rush(t, 4.44, 58, 520, 3.4 * strength, 1.15, 2.36)
        c.rush(t + .675, 2.93, 427, 3710, .65 * strength, .53, 3.2)
        c.rush(t + 1.48, 2.046, 1510, 5120, .15 * strength, .34, 2.7)
        c.spray(t + 1.1, 1.88, 130, .071 * strength)
    c.save(loop=True)

    c = Clip('underground', length)
    c.rush(0, length, 93, 456, .64, .115, 0)
    for t, f, level in ((1.41, 713, .64), (1.77, 895, .32), (5.48, 594, .8), (10.1, 812, .51)):
        for i in range(8):
            at = t + .128 * i + c.rng.random() * .016
            c.ping(at, .134, f, f * 1.53, level * .64**i, 4, .004)
            c.rush(at, .19, 475, 1954, .27 * .69**i, .008)
    c.save(loop=True)

    c = Clip('rain', length)
    c.rush(0, length, 460, 3460, .55, .16, 0)
    for _ in range(2350):
        t = c.rng.uniform(0, length)
        f = c.rng.uniform(660, 2730)
        c.rush(t, .044, f * .58, f * 2.4, c.rng.uniform(.12, .65), .001)
        c.ping(t, .028, f, f * 1.34, c.rng.uniform(.018, .16), 4, .001)
    c.save(loop=True)


if __name__ == '__main__':
    OUT.mkdir(parents=True, exist_ok=True)
    casting()
    fishing()
    rewards()
    ambience()
