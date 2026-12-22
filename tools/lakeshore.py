"""春溪塘的湖岸、植被和水面，使用原生像素坐标。"""

import math
import random

from pixel_art import Canvas, H, W

rng = random.Random()
rnd, pick = rng.randint, rng.choice
WATER = '2869a3 2c71ac 317cb6 3885bd 408fc5 489bcd 54abd2 6bbdd6 90d8dd'.split()
GRASS = '347436 488f32 62aa30 77be33 90cf37 a9db42 cdee62'.split()
SAND = '8d482b b8682c cf8335 df953f eda84b f4b959 f9ca6b'.split()
LEAVES = '163f3c 1b5936 237330 389029 58ac29 7bc926 a5dc34 c9ec57'.split()

# 转折处保留短直边，使岸线读起来像俯视地图中的地块。
BANK = [(0, 196), (19, 196), (29, 208), (33, 227), (44, 236), (72, 236),
        (81, 224), (83, 214), (97, 211), (104, 192), (112, 187), (136, 187),
        (142, 195), (144, 213), (152, 220), (175, 220), (185, 209),
        (186, 189), (197, 179), (210, 179), (216, 159), (224, 152), (236, 152)]


def coast(y):
    """按高度计算右岸和上方小岬角，水道在两者之间穿过。"""
    for (a, start), (b, end) in zip(BANK, BANK[1:]):
        if a <= y < b:
            x = round(start + (end-start)*(y-a)/(b-a))
            break
    x += 5 + pick([-1, 0, 0, 0, 1])
    spans = [(x, W+1)]
    if y < 37:
        left = 96 + max(0, y-13)//2 + max(0, y-30)
        right = 160 - min(7, y//2) - max(0, y-17)//2 - max(0, y-31)*2
        spans.append((left+rnd(-1, 1), right+rnd(-1, 1)))
    return spans


def lake(c):
    """浅色短波叠在成片的蓝色水纹上，中部留给浮标和鱼线。"""
    for _ in range(1550):
        x, y = rnd(-12, W), rnd(-5, H)
        tone = pick([1, 2, 2, 3, 3, 4])
        for j in range(rnd(2, 6)):
            c.box(x+j*2+rnd(-2, 2), y-j*2, rnd(4, 11), 2, WATER[tone])
    for _ in range(670):
        x, y = rnd(0, W), rnd(0, H)
        tone = pick([1, 2, 4, 4, 5])
        c.box(x, y, rnd(2, 7), 1, WATER[tone])
        c.box(x+4, y-1, rnd(2, 4), 1, WATER[tone])
    for x, y in [(18, 72), (64, 51), (95, 86), (176, 65), (174, 180), (57, 206),
                 (127, 218), (23, 186), (12, 110), (79, 8), (199, 91)]:
        for _ in range(6):
            u, v, a = x+rnd(-11, 9), y+rnd(-6, 6), rnd(1, 3)
            c.oval(u, v, a, a-1, '2b6593')
            c.oval(u, v-1, a-1, max(0, a-2), pick(['467fa3', '538ba7', '497796']))
            c.box(u-a+1, v-2, a, 1, '719fb2')
    for _ in range(60):
        x, y = rnd(0, 226), rnd(0, H)
        c.stamp(x, y, '.....mm.. .mmww.... h.......m', dict(m=WATER[6], w=WATER[7], h=WATER[5]))


def terrain(c):
    """同一轮廓向下投出浅滩、石壁和泥土层，避免岸边有空隙。"""
    rows = [coast(y) for y in range(H)]
    for pad, depth, tone in [(12, 25, 4), (8, 21, 5), (5, 17, 6), (3, 14, 2), (2, 12, 0)]:
        for y, spans in enumerate(rows):
            for x, end in spans:
                n = pad+rnd(-1, 1)
                c.box(x-n, y, end-x+n*2, depth, WATER[tone])
                c.box(x-n-rnd(1, 6), y+depth, rnd(2, 7), 1, WATER[min(7, tone+1)])
    for y, spans in enumerate(rows):
        for x, end in spans:
            c.box(x-1, y, end-x+2, 12, '42495b')
            c.box(x-2, y+12, end-x+3, 1, pick(['598ead', '8dc9d5', '4081a3']))
            for u in range(x, end, 6):
                d = rnd(7, 11)
                c.box(u, y, 5, d, pick(['726467', '7f6f6a', '625d64']))
                c.box(u, y+d-2, 3, 2, pick(['998275', 'b29777', '72686a']))
            c.box(x-1, y, end-x+1, 6, SAND[0])
            c.box(x, y, end-x, 4, SAND[1])
            c.box(x+1, y+1, end-x-2, 2, SAND[2])
    for y, spans in enumerate(rows):
        for x, end in spans:
            c.box(x+1, y, end-x-2, 1, SAND[4])
            c.box(x, y, rnd(1, 3), 1, SAND[2])
            c.box(x+2, y, rnd(0, 2), 1, SAND[5])
            for _ in range((end-x)//10):
                u = rnd(x+4, end-3)
                c.box(u, y, rnd(1, 4), 1, pick(SAND[3:]))
                if rnd(0, 10) == 0:
                    c.stamp(u, y-1, '.ll. llls .ss.', dict(l='ffda86', s='b57233'))
            margin = 9 if x < 150 else 15+round(5*math.sin(y*.11))+round(29*math.exp(-((y-128)/25)**2))
            start = x+margin+rnd(-2, 2)
            stop = end - (9 if x < 150 else 0)
            if start >= stop:
                continue
            c.box(start-2, y, stop-start+4, 1, GRASS[1])
            c.box(start, y, stop-start, 1, GRASS[3])
            for u in range(start, stop, 4):
                if u > start and rnd(0, 4):
                    continue
                c.stamp(u, y-2, pick(['..l lhb .b.', 'l.. .bl .hb', '..b .bh h..']),
                        dict(l=pick(GRASS[4:]), b=pick(GRASS[1:4]), h=GRASS[4]))


def stone(c, x, y, wet=False):
    """石块上缘接光，水中的底边被波纹打断。"""
    c.stamp(x-7, y-8, """
    ....oooooo.....
    ..oowwwwwboo...
    .owwwllllaabo..
    .owlhhlbaassbo.
    owlhlbbbaassso.
    obllbbbaassssso
    .oabbaaassssso.
    ..oossssssooo..
    ....oooooo.....
    """, dict(zip('owhlbas', ('445773 9fbebe b4d2c1 92aaa8 778d96 637786 4c637c' if wet else
                              '603e37 ffc985 ffe6a4 e5b479 bc8659 98604c 74463b').split())))
    if wet:
        c.stamp(x-10, y-1, '...bb........bb.... bwwwbbbbbbbbbbbbwwb ....bb..www.bb.....',
                dict(b=WATER[5], w='abebf0'))


def lily(c, x, y, blossom=False):
    """带缺口的睡莲，花瓣用三层粉色。"""
    c.stamp(x-6, y-4, """
    ....ggggg....
    ..gghhhhlgg..
    .ghhhlllg..g.
    ghlhlllg..lbg
    gllllllbbbdbg
    .gbbbbbbbbdg.
    .dgggggggggd.
    w.ddddddddd.w
    """, dict(g='236044', h='c2ed43', l='86c92b', b='57a729', d='215f86', w='96dcdf'))
    if blossom:
        c.stamp(x-5, y-9, """
        .....p.....
        ..p.pwp.p..
        .pwpwywpwp.
        .pwwyyywwp.
        ..pffwffp..
        ...sssss...
        """, dict(p='f87dac', w='fff8da', y='ffbc32', f='ffabd1', s='ad4581'))


def reeds(c, x, y, tall=False):
    """分开的水草和浅滩香蒲。"""
    for dx in [-7, -3, 0, 3, 6]:
        h = rnd(11, 23) if tall else rnd(4, 9)
        u = x+dx
        v = y+rnd(-2, 1)
        a = u+dx//2
        c.line([(u, v), (u, v-h//2), (a, v-h)], '316238' if tall else '297b76', 2)
        c.line([(u, v-2), (u, v-h//2), (a, v-h)], 'add239' if tall else '56af88')
        if tall and dx in (-3, 3):
            c.box(a-1, v-h-5, 3, 8, '71372a')
            c.box(a, v-h-4, 1, 4, 'e58433')
    for _ in range(4):
        c.box(x+rnd(-9, 3), y+rnd(0, 3), rnd(2, 7), 1, pick(WATER[5:]))


def foliage(c, x, y, radius, height, pal=LEAVES):
    """树冠由下往上叠放，枝叶各有受光面和暗边。"""
    for row in range(5):
        w = round(radius*[.55, .9, 1, .83, .52][row])
        v = y+round((1.8-row)*height*.38)
        for u in range(x-w+3, x+w+4, 9):
            cy = v+rnd(-3, 3)
            a, b = rnd(7, 11), rnd(5, 9)
            t = 1+row//2 + int(u < x)
            c.oval(u, cy, a, b, pal[0])
            c.oval(u, cy-2, a-1, b-1, pal[t])
            c.oval(u-1, cy-b//2, a-2, b//2, pal[t+1])
            for _ in range(16):
                dx, dy = rnd(-a+1, a-2), rnd(-b, b-1)
                if (dx/a)**2+(dy/b)**2 > 1:
                    continue
                level = max(1, min(6, t + (1 if dy < 0 else 0)+rnd(-1, 1)))
                c.stamp(u+dx-1, cy+dy-1, pick(['.ll lhh .s.', '..l llh ss.', '.l. lhl .ss']),
                        dict(l=pal[level+1], h=pal[level], s=pal[level-1]))


def tree(c, x, y):
    """湖边老树的分叉、树根和层叠树冠。"""
    c.oval(x+2, y, 22, 5, '48832d')
    for pts, width in [([(x-14, y+2), (x-4, y-6), (x-4, y-30)], 6),
                       ([(x+11, y), (x+1, y-8), (x+1, y-31)], 5),
                       ([(x-3, y-13), (x-21, y-33)], 6), ([(x, y-9), (x+13, y-29)], 6)]:
        for j, shade in enumerate(['512a2a', '8d4626', 'c16a30']):
            c.line([(u+j, v-j) for u, v in pts], shade, width-2*j)
    c.line([(x, y-1), (x-1, y-9), (x+3, y-16)], '643022', 2)
    foliage(c, x-3, y-47, 36, 29)


def meadow(c):
    """花草成簇，钓鱼人的脚下保留一片空地。"""
    for _ in range(480):
        u, v = rnd(106, W-1), rnd(0, H-1)
        if c.rows[v][u] in GRASS:
            tone = pick(GRASS[2:5])
            c.box(u, v, 6, 2, tone)
            c.box(u+2, v-1, 6, 3, tone)
            c.stamp(u, v-2, '...a.. a..ha. .hhh.. .b.bb.', dict(a=GRASS[5], h=GRASS[4], b=GRASS[2]))
    for x, y in [(240, 28), (255, 93), (247, 162), (212, 204), (197, 218), (261, 138),
                 (125, 19), (276, 117), (274, 188), (261, 70), (251, 220), (234, 101)]:
        for _ in range(6):
            u, v = x+rnd(-9, 9), y+rnd(-6, 6)
            c.stamp(u-3, v-4, '...a..a a..h.a. .hah.h. .bkhhb. ..kkk..',
                    dict(a='cdf04d', h='87c730', k='418129', b='669f25'))
            if rnd(0, 1):
                c.stamp(u-1, v-6, '.f. fyf .s.', dict(f=pick(['fff5ce', 'ff8290', 'ffdc38']), y='ffac1c', s='b76237'))
    for x, y in [(236, 88), (248, 91), (208, 197), (236, 176), (183, 224), (149, 12)]:
        stone(c, x, y)
    tree(c, 268, 73)
    foliage(c, 278, 86, 17, 10)
    foliage(c, 282, 189, 13, 11)
    foliage(c, 261, 229, 34, 18)
    foliage(c, 221, 236, 14, 10)
    foliage(c, 208, 3, 12, 9)
    foliage(c, 113, -5, 16, 9)


def background():
    """输出不含人物、鱼竿和浮标的湖岸。"""
    rng.seed(2706)
    c = Canvas(fill=WATER[2])
    lake(c)
    terrain(c)
    meadow(c)
    for x, y in [(29, 92), (135, 71), (75, 179), (122, 205), (49, 28), (17, 213), (200, 82)]:
        reeds(c, x, y)
    for x, y in [(171, 218), (214, 167), (93, 32), (234, 65)]:
        reeds(c, x, y, True)
    for x, y in [(178, 225), (186, 218), (224, 71), (211, 173), (90, 37), (83, 33)]:
        stone(c, x, y, True)
    for x, y, bloom in [(21, 57, 0), (36, 64, 1), (49, 59, 0), (155, 56, 0), (169, 49, 1),
                        (186, 85, 0), (191, 185, 0), (58, 188, 1), (43, 193, 0), (77, 202, 0),
                        (143, 222, 0), (126, 213, 1), (47, 9, 0)]:
        lily(c, x, y, bloom)
    return c
