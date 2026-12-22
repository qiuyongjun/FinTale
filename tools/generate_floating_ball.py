"""春溪塘悬浮球，每行一种状态，每列一帧。"""

from functools import partial
from math import hypot

from generate_fishing_art import WOOD, angler, fish
from lakeshore import WATER
from pixel_art import Canvas

SIZE = 48
INK = '242038'
FOAM = dict(w='fffef1', b='9df8ff', s='48c2eb', d='225784')


def rim(c, hot):
    """留出一像素透明边，避免系统圆形窗口截断木框。"""
    for y, row in enumerate(c.rows):
        for x in range(SIZE):
            r = hypot(x-23.5, y-23.5)
            if r >= 23:
                row[x] = None
            elif r >= 17.5:
                light = x + 2*y < 66
                edge = (0, 2, 7, 5, 3, 0) if light else (0, 1, 4, 3, 2, 0)
                if hot:
                    edge = (0, 3, 7, 6, 5, 1)
                row[x] = WOOD[edge[int(23-r)]]
    for x, y in [(9, 9), (38, 9), (9, 38), (38, 38)]:
        c.stamp(x-2, y-2, '.kkk. kwggk kggak kaaak .kkk.',
                dict(k=WOOD[1], w=WOOD[7], g=WOOD[6], a=WOOD[3]))


def pond(c, t):
    """把远岸压在上方，给近景的状态图案留出轮廓。"""
    c.box(0, 5, SIZE, 15, '73dafa')
    c.box(0, 11, SIZE, 9, 'acf0ff')
    c.stamp(10, 8, '.....www... ...wwwwww.. .wwwwwwwww. wwwwwwwwwww',
            dict(w='fffde6'))
    c.stamp(3, 11, """
        ..ggg..............................ggg...
        .ggllg..gg......................gg.gllgg.
        glgllgggglg....................glggglllgg
        ggsgggllgggg..aa............aa.gggssggggg
        sgssgggggsggggaaaa..aa....aaagggsggssggss
        ssssgssgsssggssaaaaaaaaaaaaggggsssssssgss
        mmmmmmmmmmssssssssssssssssssssssmmmmmmmmm
        ssmmmmmsssss...............sssssmmmmmssss
    """, dict(s='246654', g='559d31', l='a3d938', m='a4dc49', a='53abb3'))
    for y, tone in [(19, 8), (20, 6), (22, 5), (25, 3), (30, 2), (35, 1), (38, 0)]:
        c.box(0, y, SIZE, SIZE-y, WATER[tone])
    for x, y, n in [(8, 20, 6), (29, 21, 9), (14, 23, 5), (35, 25, 7),
                    (6, 27, 6), (10, 30, 5), (31, 33, 8), (18, 36, 5), (24, 39, 6)]:
        dx = (0, 1, 2, 1)[(t//2+y) % 4]
        c.box(x+dx, y, n, 1, WATER[7 if y < 28 else 5])
        c.box(x+dx-2, y+1, 3, 1, WATER[3 if y < 28 else 0])
    c.stamp(9, 29, """
        ....p.p...
        ...pwpw...
        ..ggppgg..
        .lllg..gg.
        .gggggggs.
        ..sssssd..
    """, dict(p='ff94ae', w='fffce3', g='88cb2e', l='e3ef50', s='267146', d=WATER[0]))


def resting(c, t, *, sprite):
    """两位角色的握竿点相同，共用呼吸节奏和睡眠符号。"""
    y = 12 + int(t in (3, 4, 5))
    c.line([(10, 8), (15, 20), (22, 37)], WOOD[0], 3)
    c.line([(11, 9), (16, 21), (22, 35)], WOOD[5])
    for x, v in [(14, 16), (17, 23), (20, 30)]:
        c.box(x, v, 2, 2, WOOD[1])
        c.box(x, v, 2, 1, WOOD[7])
    c.paste(sprite, 19, y)
    c.stamp(12, 14-t//3, 'kkkkkk kwwwwk kkkwkk .kwkk. kwwwwk kkkkkk', dict(k=INK, w='fffbe5'))
    if t in (2, 3, 4, 5):
        c.stamp(18, 10-t//4, 'www ..w .w. w.. www', dict(w='ffffff'))


def ripple(c, t):
    """前后两段水弧在水线上交替变亮。"""
    n = t % 4
    color = ['fffef1', 'abf9ff', '82def3', '57b0dc'][n]
    c.oval(23, 30, 8, 2, '235685')
    for x in (14-n, 32+n):
        c.box(x, 29, 2, 2, color)
    c.box(16-n, 28, 16+n*2, 1, color)
    c.box(16-n, 31, 16+n*2, 1, color)
    c.box(19-n, 32+n//2, 9+n*2, 1, color)


def waiting(c, t):
    """放大红白浮标，鱼线贴住浮标尖端，底部被水面遮住。"""
    y = 11 + (0, 0, -1, -1, 0, 1, 2, 1)[t]
    c.line([(24, y+1), (30, y), (41, 6)], 'fffbe5')
    ripple(c, t)
    c.stamp(17, y, """
        ......kk......
        .....krrk.....
        .....khhk.....
        .....kwwk.....
        .....kwwk.....
        .....krrk.....
        ....kkkkkk....
        ...kwwwwwbk...
        ..kwwwwwwwbk..
        .kwwwwwwwwbbk.
        .kwwwwwwwbbbk.
        krrrrrrrrrrddk
        krwhhrrrrrdddk
        krhhrrrrrddddk
        .krrrrrrddddk.
        .kdrrrddddddk.
        ..kddddddddk..
        ...kkkkkkkk...
        .....kkkk.....
    """, dict(k=INK, w='fffdee', b='b5dced', r='fc392c', h='ff9170', d='ae1941'))
    c.box(18, 30, 12, 1, FOAM['w'])
    c.box(21, 31, 6, 1, FOAM['b'])
    c.box(22, 34, 4, 1, 'ce6374')


def splash(c, t):
    """两侧水珠错开落下，中间留给鱼讯或鱼身。"""
    for side in (0, 1):
        x = 9 if side == 0 else 31
        n = (t+side*2) % 8
        dy = (0, -2, -3, -3, -2, 0, 2, 3)[n]
        c.stamp(x+1, 20+dy, '.w. wwb .b.', FOAM)
        c.stamp(x+4, 24+dy, 'ww bb', FOAM)
    c.stamp(9, 26, """
        .ww.........................w.
        .wbw....w.............w...wwb.
        ..wbww..bw...........bw.wwbb..
        ...wbbw.bbw.........wbbwwbw...
        .wwwbbbwbbbw.......wbbbbbwwww.
        ....wbbbsbbwwwwwwwwwbbbbbbw...
        ......wwwbbssssssssbbbww......
        .........wwwwwwwwwwww.........
    """, FOAM)


def bite(c, t):
    """鱼讯的感叹号始终可见，跳起时只提亮边框。"""
    c.box(0, 0, 48, 28, 'd43c38')
    for x in range(0, 49, 8):
        c.line([(23, 30), (x, 5)], 'f87336', 3)
    for y in (11, 17, 23):
        c.line([(0, y), (23, 29), (47, y)], 'ff8636', 2)
    c.box(0, 26, 48, 2, 'ffba48')
    splash(c, t)
    c.stamp(19, 8 + (0, 0, 1, 2, 2, 2, 1, 0)[t], """
        ..kkkkkk..
        .kkkkkkkk.
        kkwwwwggkk
        kkwyyygokk
        kkwyyygokk
        kkyyyygokk
        kkyyyygokk
        kkyyyygokk
        .kkyygokk.
        .kkyygokk.
        .kkyygokk.
        .kkggookk.
        ..kkkkkk..
        ...kkkk...
        ..kkkkkk..
        .kkwwygkk.
        .kkyyygkk.
        .kkyygokk.
        .kkggookk.
        ..kkkkkk..
    """, dict(k='501e31', w='fffde8', y='fff749', g='ffca26', o='f07e1f'))


def fighting(c, t):
    """鱼种在结算时才揭晓，遛鱼先用通用金鲫。"""
    y = (12, 11, 10, 11, 13, 14, 15, 14)[t]
    splash(c, t)
    c.line([(8, y+9), (18, 5)], 'fffbe5')
    c.paste(fish(), 8, y)
    c.stamp(12, 31, """
        .kkkkkkkkkkkkkkkkkkkkkk.
        kwwwwwwwwwwwwwwwwwwwwwwk
        kwddddddddddddddddddddwk
        kwddddddddddddddddddddwk
        kwddddddddddddddddddddwk
        kggggggggggggggggggggggk
        .kkkkkkkkkkkkkkkkkkkkkk.
    """, dict(k=INK, w=WOOD[7], g=WOOD[5], d=WOOD[1]))


def caught(c, t):
    """渔获图由游戏叠加在中间，星光避开鱼头。"""
    for x, y, phase in [(14, 15, 0), (21, 10, 3), (35, 24, 5)]:
        if (t+phase) % 8 < 4:
            c.stamp(x-2, y-2, '..g.. .gwg. gwwwg .gwg. ..g..', dict(g='ffd34b', w='fffdec'))
        else:
            c.stamp(x-1, y-1, '.w. www .w.', dict(w='fffdec'))
    c.stamp(24, 26, """
        ..........kkk.
        .........kwwgk
        ........kwwggk
        .kkk...kwwggsk
        kwggk.kwwggsk.
        kwwggkwwggsk..
        kswggggggsk...
        .kswggggsk....
        ..ksgggsk.....
        ...ksssk......
        ....kkk.......
    """, dict(k='193537', w='ebff99', g='81eb15', s='359133'))


def escaped(c, t):
    """空钩与红叉共用一幅失败提示。"""
    ripple(c, t)
    y = 11 + (0, -1, -1, 0, 1, 1, 1, 0)[t]
    c.line([(30, 5), (25, y)], 'fffbe5')
    c.stamp(13, y, """
        ..........kkk..
        .........kwwwk.
        .........kwkbk.
        .........kbbbk.
        ..........kwk..
        ..........kwk..
        ..........kwk..
        ...k......kwk..
        ..kk......kwk..
        .kwkk.....kwk..
        .kwwbk....kwk..
        .kwkk.....kwk..
        .kwk......kwk..
        .kwbk....kwbk..
        ..kwwkkkkwbk...
        ...kwwwwwbk....
        ....kbbbbk.....
        .....kkkk......
    """, dict(k=INK, w='fffde8', b='94bfd3'))
    c.stamp(25, 23, """
        .kkk...kkk.
        kwrrk.kwrrk
        kwwrrkwrrrk
        kdrrrwrrrdk
        .kdrrrrrdk.
        ..kdrrrdk..
        .kwrrrrrdk.
        kwrrrdrrrdk
        krrrdkdrrrk
        kdddk.kdddk
        .kkk...kkk.
    """, dict(k='501e31', r='ff4937', w='ffb787', d='b91e3f'))


def make_sheet(sprite):
    """行序对应 FloatingBallView 的 BallState。"""
    states = (partial(resting, sprite=sprite), waiting, bite, fighting, caught, escaped)
    sheet = Canvas(SIZE*8, SIZE*len(states))
    for row, draw in enumerate(states):
        for t in range(8):
            c = Canvas(SIZE, SIZE)
            pond(c, t)
            draw(c, t)
            rim(c, draw is bite and t in (0, 1, 7))
            sheet.paste(c, t*SIZE, row*SIZE)
    return sheet


def main():
    """只替换休息时的人物，其他图层和状态共用同一套绘制逻辑。"""
    make_sheet(angler(sleeping=True)).save('floating-ball.png')
    make_sheet(angler(sleeping=True, is_female=True)).save('floating-ball-female.png')


if __name__ == '__main__':
    main()
