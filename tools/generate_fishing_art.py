"""用 Python 标准库生成游戏内的像素素材。"""

from lakeshore import background
from pixel_art import ART, Canvas, H, W

INK = '39212c'
WOOD = '39212c 652f28 92402a b8562a e58237 ffae48 ffd675 fff2ae'.split()


male = """
.......kkkkkk.......
.....kkbaaaabkk.....
....kbaalllaabahk...
...kbalaabbbbaaabk..
..kbaabaabhhhbbaak..
..kbbabbbhssshbbbk..
.khbbhbbhsfttshbhk..
..khhkkstffhhhshhk..
...khEEwfffEEwthtk..
...khiiwfffiiwtfsk..
....eIIwfffIIwtshk..
....errfffftrrshk...
.....etfffffftsk....
......eettttsek.....
.....kdgkesskdggk...
....kGLYgkkgYLLGgk..
....kGgyYvvYyGggdk..
...kGGgyvVVygdGGgk..
..kgggdyvVVydGLLGk..
.keeeedyvVVydGGGgk..
.kffftkeeeekgGGGgk..
.kttsbhffftkLGGggk..
..keekbsttskgGGgdk..
.....kdheeehddgdk...
.....kggyvvygggdk...
.....knnppppppnnk...
.....kPppnnnpPpnk...
.....kPpnk.kpPpnk...
.....kPpnk..kPppnk..
.....kppnk..kPppnk..
.....knnnk..knnnnk..
....kcwwck..kcwwck..
...kwwwCCk.kwwwCCk..
...kkkkkkk.kkkkkkk..
"""
male_palette = dict(k='281c2b', h='582529', b='9e4124', a='db6721', l='ffad43',
                    e='a04b3d', s='ea865d', t='ffbd85', f='ffdfb5', r='fa886a',
                    E='15282a', i='08603c', I='37bb56', w='fffcea',
                    d='123c2a', g='276128', G='53972c', L='95cd3e', Y='ffe34a',
                    y='e4a626', v='103e4d', V='167282', n='1c285a', p='364daf',
                    P='5c81ed', c='d9cea9', C='847e89')

female = """
.......kkkkkk.......
.....kkgyyyyggkk....
....kgylllyyyggok...
...kylhlyggylllygk..
..kyllygoggyllhlyk..
..klygoSTTogyyyyygk.
.kgygoTFFFFTogyyggk.
.kygoSTFFFFTTogggyk.
.kgokkkFFFkkkkogylk.
.kyodkWFFdWkWTgylhk.
..kyBbWFFBbBWTglyyk.
.kygrrFFFrrrTogygok.
.kylSTFrFFTTegygokk.
.kgyokTTTTSeogyllygk
..kogokkSSTTkoogylhk
..kgykTTFFFTTkggylyk
.kylykWLLLLWFTkoygk.
.kygkTBbbbbdFTkgyyk.
..kkSTdbBBdkFTkylhgk
..keTsekkkeFFSkglyk.
.kTFFTeTTTFFTSkogok.
.kSTTsSTTSSeekgyyk..
..kkkekygkdddkoylgk.
......kBbbBbbBdkgyyk
......kbLbBbLbBdkokk
.....kBbLbBbLbbdk...
....kBbbbBbbBbbBdk..
.....kddkkddkkddk...
......eTSe..eTSe....
......eFTe..eFTe....
......eFTe..eFTe....
.....kBbbk..kBbbk...
....kLbBdk.kLbBdk...
....kkkkkk.kkkkkk...
"""
female_palette = dict(k='382033', o='ad5529', g='e8952e', y='ffcf49', l='fff492', h='fffcd4',
                      e='913f42', S='ed8868', T='ffc19f', F='ffe8d0', r='f88085', W='fffdf1',
                      d='192753', B='2254ae', b='439bec', L='82dbff', s='d96557')


def make_angler(rows, palette):
    """在固定画布内绘制左向钓鱼站姿。"""
    c = Canvas(20, 34)
    lines = rows.strip().splitlines()
    c.stamp(0, 0, "\n".join(line[:20].ljust(20, '.') for line in lines), palette)
    return c


def angler(sleeping=False, *, is_female=False):
    """悬浮球和岸边共用人物，按各自的眼睛位置绘制睡颜。"""
    if is_female:
        sprite = make_angler(female, female_palette)
        if sleeping:
            sprite.stamp(4, 8, 'TFF...FFFT FFF..FFFF. kkk..kkkF.', female_palette)
        return sprite

    sprite = make_angler(male, male_palette)
    if sleeping:
        for x in (5, 11):
            sprite.stamp(x, 8, 'fff fff EEE', male_palette)
    return sprite


def creel(c):
    """岸边的小鱼篓与人物分层。"""
    c.oval(230, 144, 11, 2, 'c27b36')
    c.stamp(220, 128, """
    .......kkkkk.......
    .....kkwwwwwkk.....
    ....kwk.....kwk....
    ...kwk.......kwk...
    ..kkwkkkkkkkkkwkk..
    .kwwwwwwwwwwwwwwwk.
    .kwbbbbbbbbbbbbbwk.
    ..kwhhhhhhhhhhhwk..
    .kbkkkkkkkkkkkkkbk.
    .kwawawawawawawadk.
    khbbbbbbbbbbbbbbbhk
    khawawawawawawawbhk
    khbbbbbbbbbbbbbbbhk
    .kbawawawawawawbhk.
    .khbbbbbbbbbbbbbhk.
    ..khahhhhhhhhhhhk..
    ...kkkkkkkkkkkkk...
    """, dict(k='542b28', w='ffe38c', b='b55d29', a='f49932', h='844125', d='da7232'))


def bobber():
    """浮标水线落在第 9 行，保留白边便于在深水中识别。"""
    c = Canvas(9, 12)
    c.stamp(0, 0, """
    ....k....
    ....w....
    ....r....
    ...kkk...
    ..kwwwk..
    .kwwwwwk.
    .kwrrrdk.
    .krrrddk.
    ..krddk..
    bb.kkk.bb
    ..bbbb...
    ...ss....
    """, dict(k=INK, w='fffbe5', r='ff432e', d='c51e43', b='c2f6fa', s='235f91'))
    return c


def feather_float():
    """青羽向右上方展开，金色束环下接细长的碧色漂身。"""
    c = Canvas(9, 12)
    c.stamp(0, 0, """
    ....kkkk.
    ...kwwmk.
    ..kwmwmk.
    ..kmwtk..
    ...kwkk..
    ...kgok..
    ..kwmtk..
    ..kmttk..
    ...ktk...
    .bb.k.bb.
    ...bbb...
    ....s....
    """, dict(k='14233c', w='f3ffe3', m='63ffd3', t='00a991',
              g='ffdf60', o='ef8436', b='c2f6fa', s='235f91'))
    return c


def koi_float():
    """上翘的双尾和朱红斑纹让锦鲤漂在远水也能辨认。"""
    c = Canvas(9, 12)
    c.stamp(0, 0, """
    .kk.k.kk.
    .krkkkrk.
    ..kogok..
    ...krk...
    ..kwwwk..
    .kwrrrok.
    kogrwwrgk
    .kwkwwkk.
    ..kookk..
    bb.kkk.bb
    ..bbbb...
    ...ss....
    """, dict(k='402032', w='fff9d9', r='ff582d', o='ff9925',
              g='ffdc60', b='c2f6fa', s='235f91'))
    return c


def star_float():
    """金色星芒包住紫晶，深色外轮廓在浅水中依然可见。"""
    c = Canvas(9, 12)
    c.stamp(0, 0, """
    ....k....
    ...kwk...
    ...kgk...
    kkkgwgkkk
    kgwwwwwgk
    .kogpgok.
    ..kgvgk..
    .kgokogk.
    .kk.k.kk.
    bb.kkk.bb
    ..byyyb..
    ...ss....
    """, dict(k='2c183e', w='fffbd5', g='ffdc47', o='ff922e',
              p='db97ff', v='8f42f5', b='c2f6fa', y='ffda86', s='235f91'))
    return c


def fish():
    """标题、遛鱼仪表和起鱼动效共用的金鲫。"""
    c = Canvas(32, 20)
    c.stamp(0, 0, """
    ......kkk.......
    ....kkookk....k.
    ..kkggggookk.kgk
    .kgwwggggoookgok
    kgkkggwgwgookook
    kwkkgggggookggok
    .kwwwwwwggk.kook
    ..kkwwkkkok..kk.
    ....kk..kk......
    """, dict(k='342036', w='fff8d5', g='ffc64c', o='ef7c2f'), 2)
    return c


def panel(w, h, face):
    """带内侧暗边、金色倒角和铜铆钉的木框，中心可留透明。"""
    c = Canvas(w, h)
    for i, tone in enumerate([0, 1, 5, 4, 2, 0, None]):
        for y in range(i, h-i):
            dy = min(y-i, h-i-y-1)
            gap = max(0, [8, 6, 4, 3, 2, 2, 1, 1][dy]-i//2) if dy < 8 else 0
            color = face if tone is None else WOOD[tone]
            if i == 2 and y < h//2:
                color = WOOD[6]
            c.box(i+gap, y, w-2*(i+gap), 1, color)
    for a in [1, -1]:
        for b in [1, -1]:
            x, y = (6 if a > 0 else w-7), (6 if b > 0 else h-7)
            for d in range(4):
                c.box(x+d*a, y-2*b, 1, 1, WOOD[5])
                c.box(x-2*a, y+d*b, 1, 1, WOOD[5])
            c.stamp(x-2, y-2, '.ooo. owggo oggao ogaao .ooo.',
                    dict(o=WOOD[1], w=WOOD[7], g=WOOD[6], a=WOOD[3]))
    return c


def title(icon):
    """湖蓝色珐琅木牌，右端三列铜点标示拖动区。"""
    c = panel(W, 32, '195165')
    c.box(11, 6, W-22, 1, '327784')
    c.box(11, 24, W-22, 2, '173649')
    for x in (260, 265, 270):
        for y in (10, 15, 20):
            c.box(x, y, 3, 3, '122e40')
            c.box(x, y, 2, 2, WOOD[6])
    for x in (198, 204, 210):
        c.box(x, 15, 3, 1, '73a195')
    c.stamp(187, 13, '..g.. .gwg. gwwwg .gwg. ..g..', dict(g='dea04c', w='ffe09d'))
    c.paste(icon, 15, 7)
    return c


def gauge():
    """钓竿、竹边蓝色水槽和右侧进度槽按游戏原尺寸绘制。"""
    c = Canvas(40, 120)
    for pad, color in enumerate(['513334', 'c59968', 'fff4d8']):
        for y in range(pad, 120-pad):
            gap = max(0, 5-min(y, 119-y)) + pad
            c.box(4+gap, y, 36-2*gap, 1, color)
        c.line([(pad, 59), (7, 54+pad), (7, 64-pad), (pad, 59)], color)
        for dy in range(-4+pad, 5-pad):
            c.box(abs(dy)+pad, 59+dy, 8-abs(dy)-pad, 1, color)

    c.box(12, 3, 25, 114, INK)
    c.box(13, 4, 23, 112, WOOD[4])
    c.box(14, 5, 22, 110, WOOD[2])
    c.box(15, 6, 13, 108, '224c88')
    for i, color in enumerate(['66c4eb', '53aeda', '4698d1', '4087c9', '417ac1', '366ab4']):
        c.box(15, 6+i*18, 13, 18, color)
    for x, y in [(19, 31), (24, 42), (17, 75), (23, 91), (19, 98)]:
        c.stamp(x, y, '.b. b.b .b.', dict(b='8dd6ef'))
    c.stamp(16, 105, '...a.....a. a..a..a..a. .a..a.a.a.. .a..b.a.b.a ..b.b.b.b.a ..b.bbb.b.b ...bbbbbbb. ....bbbbb..',
            dict(a='7acb8b', b='40988a'))
    for x in (12, 28):
        for dx, shade in enumerate([1, 5, 3]):
            c.box(x+dx, 6, 1, 108, WOOD[shade])
        for y in range(17, 113, 19):
            c.box(x, y, 3, 3, WOOD[1])
            c.box(x, y, 3, 1, WOOD[6])
            c.box(x+1, y+1, 1, 1, WOOD[4])
    c.box(31, 5, 6, 110, '633321')
    c.box(32, 6, 4, 108, '995129')
    c.box(8, 6, 2, 108, '513030')
    c.box(9, 8, 1, 86, 'b6a991')
    for y in range(12, 96, 16):
        c.box(8, y, 3, 2, '63402c')
    c.stamp(5, 96, '..kkk.. .kgggk. kgwgggk kgghhkk .khhkk. ..kkk..',
            dict(k=WOOD[1], g=WOOD[5], w=WOOD[7], h=WOOD[3]))
    return c


def marker():
    """蓝绿色鱼标与金色起鱼动效独立，便于在绿色接鱼条上辨认。"""
    c = Canvas(13, 10)
    c.stamp(0, 0, """
    ....kk.......
    ..kkbbkk.....
    .kaaaaabk...k
    kaawaaaabk.ka
    kakkwaabbkkak
    kwwwwaaabbbbk
    .kwwwwbbkkkbk
    ..kkkkbak..kk
    ......kk.....
    .............
    """, dict(k='232349', w='edffff', a='21dfef', b='247abe'))
    return c


def main():
    """生成游戏场景、两种角色和仪表素材。"""
    ART.mkdir(parents=True, exist_ok=True)
    bank = background()
    creel(bank)
    icon = fish()
    for name, sprite in [('bank', bank), ('angler', angler()),
                         ('angler-female', angler(is_female=True)),
                         ('float', bobber()), ('float-feather', feather_float()),
                         ('float-koi', koi_float()), ('float-star', star_float()), ('fish', icon),
                         ('title', title(icon)), ('frame', panel(W, H, None)),
                         ('gauge', gauge()), ('marker', marker())]:
        sprite.save(name+'.png')


if __name__ == '__main__':
    main()
