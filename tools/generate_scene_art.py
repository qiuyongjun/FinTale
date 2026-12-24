"""生成海洋和地下河的原尺寸背景与界面设计稿（需要 Pillow）。"""
from math import sin, cos, hypot
from random import Random

from PIL import Image, ImageDraw, ImageChops
from generate_fishing_art import creel
from pixel_art import Canvas, ROOT, W, H

ART = ROOT / 'assets/art'
PREVIEW = ROOT / 'docs/previews'
rng = Random()
r, pick = rng.randint, rng.choice


def palette(colors):
    """把色阶转换成画笔颜色。"""
    return ['#' + c for c in colors.split()]


def water(cave):
    """用分层水色和短波纹留出浮标的辨识空间。"""
    sea = palette('155397 1763a9 1674b6 1186bc 119ac4 17aecc 27c2d1 48d6d5 7ae4d5 a5eedc')
    deep = palette('101534 151c46 172659 18346a 164778 115987 107197 108ca4 28afbc 73e9d9')
    colors = deep if cave else sea
    rgb = {c: tuple(bytes.fromhex(c[1:])) for c in colors}
    hexes = {v:k for k,v in rgb.items()}
    for y in range(H):
        for x in range(W):
            wave = sin(x*.085+y*.29) + .6*sin(x*.24+y*.56) + .3*sin(x*.42+y*1.7)
            if cave:
                d = min(hypot(x-126, (y-51)*1.25), hypot(x-28, (y-198)*1.6)+28,
                        hypot(x-205, (y-176)*1.6)+42)
                level = 8.7 - d*.064 + wave*.35
            else:
                level = 1.9 + x*.027 + 1.25*cos(y*.029) + wave*.38
            im.putpixel((x,y), rgb[colors[max(1,min(8,int(level)))]])
    for _ in range(1250):
        x,y = r(0,W-1),r(0,H-1)
        i = colors.index(hexes[im.getpixel((x,y))])
        line([(x,y),(x+r(1,6),y)], colors[max(0,min(9,i+pick([-1,1])))])
    for _ in range(52):
        x,y = r(0,W),r(0,H)
        line([(x,y),(x+r(1,4),y)], '#56b9c9' if cave else '#bffff2')


def rock(x,y,w,h,stone):
    """石块朝左上受光，底部留深色轮廓。"""
    a,b,c,d,e = stone
    poly([(x-w,y),(x-w+2,y-h//2),(x-w//2,y-h),(x+w//3,y-h),
          (x+w,y-h//2),(x+w,y),(x+w//2,y+3),(x-w//2,y+3)],a)
    poly([(x-w+1,y),(x-w//2,y-h+1),(x+w//3,y-h+1),(x+w-1,y-2),
          (x+w//2,y+1),(x-w//2,y+1)],b)
    poly([(x-w+2,y),(x-w//2,y-h+1),(x+w//3,y-h+1),(x+1,y-2)],c)
    poly([(x-w+3,y-h//2),(x-w//2,y-h+1),(x+w//3,y-h+1),(x,y-h//2)],d)
    line([(x-w//2,y-h+1),(x-1,y-h+1)],e)


def palm(x,y,lean):
    """弯曲的树干和分叉叶片从边缘伸进画面。"""
    for t in range(46):
        u,v = x+round(lean*(t/45)**2), y-t
        line([(u-4,v),(u+4,v)],'#442533')
        line([(u-3,v),(u+2,v)],['#965034','#b06632','#dc8b41','#67312a'][t%4])
        line([(u-3,v),(u-2,v)],'#ffc065')
    green = palette('083b40 065646 078052 32aa48 78cb39 c2e953')
    for dx,dy,k in [(-37,4,0),(33,6,0),(-28,23,0),(19,27,0),(-23,-12,1),
                    (27,-13,1),(-36,12,1),(31,17,1),(-10,30,1),(8,-20,1)]:
        for t in range(33):
            f = t/32
            a,b = round(u+dx*f),round(v+dy*f-10*sin(f*3.14))
            size = round(6*sin(f*3.14)**.6)
            if t%7 in (4,5):
                size //= 2
            line([(a,b-1),(a,b+size+2)],green[0],2)
            line([(a,b),(a,b+size)],green[k+1],2)
            line([(a,b),(a,b+size//2)],green[k+2],2)
            line([(a,b-1),(a+1,b-1)],green[k+3+(t%4==1)])


def pier():
    """栈桥覆盖原角色脚点，缆绳避开鱼竿。"""
    box((187,118,269,154),'#492b36')
    for x in range(188,270,9):
        box((x,116+r(-1,0),x+7,151),'#9c482c')
        box((x,117,x+7,147),pick(['#df8a44','#f19f50','#e79248']))
        line([(x,117),(x,147)],'#ffcb70')
        for _ in range(8):
            a,b=x+r(1,7),r(118,144)
            line([(a,b),(a,b+r(1,4))],pick(['#c76a37','#ffba61']))
        for b in (119,145):
            box((x+4,b,x+5,b+1),'#804431')
    y=145
    for col,off in [('#502733',2),('#ffe99a',0)]:
        line([(x,y+off+round(6*sin((x-191)*3.14/52))) for x in range(191,244)],col,2)
    for x in (191,243):
        box((x-4,y-3,x+4,y+11),'#442334')
        box((x-3,y,x+2,y+9),'#a65730')
        box((x-3,y,x-2,y+8),'#ee9b42')
        for j in (2,4):
            line([(x-4,y+j),(x+4,y+j)],'#ffe095')
        oval((x-5,y-6,x+5,y),'#ffce72','#482336')
        oval((x-2,y-4,x+2,y-2),'#b46233')


def ocean():
    """用浪花、海星和棕榈围出热带沙滩。"""
    water(False)
    for y in range(H):
        edge = round(224+21*sin(.037*y-1)+9*sin(.081*y)+3*sin(y*.21))
        for offset,col in [(-24,'#70e3d7'),(-17,'#a6f3dd'),(-10,'#e5ffed'),
                           (-6,'#95ead4'),(-2,'#e69b55'),(4,'#f5ba67'),(12,'#ffda86')]:
            x=edge+offset+r(-1,1)
            line([(x,y),(W,y)],col)
        for _ in range(4):
            x=edge+r(1,85)
            line([(x,y),(x+r(0,2),y)],pick(['#fff0ab','#efac5d','#ffd07a']))
        x=edge-r(11,28)
        line([(x,y),(x+r(0,3),y)],'#efffeb')
    stone=palette('443448 784944 a86448 e39b66 ffd18a')
    for x,y in [(32,66),(121,24),(75,205),(201,183),(252,78),(275,212)]:
        group=sorted([(y+r(-4,4),x+r(-13,13)) for _ in range(5)])
        for b,a in group:
            oval((a-12,b-3,a+12,b+4),'#7ee3d9','#defff4')
        for b,a in group:
            rock(a,b,r(5,11),r(5,10),stone)
    for x,y in [(165,213),(217,165),(260,95),(244,59),(63,194),(44,76)]:
        for dx,dy in [(0,-5),(-5,-1),(5,-1),(-3,4),(3,4)]:
            line([(x,y),(x+dx,y+dy)],'#ae4832',3)
            line([(x,y),(x+dx,y+dy)],'#ff7241',2)
        box((x,y,x+1,y+1),'#ffdc72')
    for x,y in [(115,63),(68,95),(135,174),(29,186),(185,51)]:
        for _ in range(9):
            a,b=x+r(-12,12),y+r(-4,4)
            oval((a-3,b-2,a+3,b+1),'#116699','#1778ab')
            line([(a-2,b-1),(a,b-1)],'#299ac0')
    for x,y in [(28,99),(61,166),(130,70),(140,199),(178,84),(79,51)]:
        for i in range(3):
            a=x+i*6
            b=y+r(-2,2)
            line([(a,b),(a+4,b)],'#befff4')
            if i==1:
                line([(a+2,b-2),(a+2,b+2)],'#ecfff4')
    pier()
    palm(282,93,-19)
    palm(268,242,-33)
    palm(304,218,-26)


def crystal(x,y,h,dx,pink):
    """用三面色阶区分两种发光矿石。"""
    a,b,c,d = palette('53268a a344e5 f089ff ffdeff' if pink else '0e5589 008ec4 35eeec dffff9')
    w=h//5
    u,v=x+dx,y-h
    poly([(x-w,y),(u-w,v+w+1),(u,v),(u+w,v+w),(x+w,y)],a)
    poly([(x-w,y),(u-w,v+w+1),(u,v),(x+1,y)],c)
    poly([(u,v),(u+w,v+w),(x+1,y)],b)
    line([(x-w,y-2),(u-w,v+w),(u,v),(u+w,v+w)],d)
    line([(u,v),(u,v+w+4)],d)


def underground():
    """瀑布照亮洞口，岸边用暖色矿灯标出人物位置。"""
    water(True)
    stone=palette('100f2b 21193f 393061 594886 8b79b8')
    poly([(0,46),(83,25),(115,13),(178,20),(240,62),(288,62),(288,0),(0,0)],stone[0])
    for x in range(0,W,8):
        y=round(32+14*cos(x*.045))
        rock(x,y,r(11,22),r(30,56),stone)
    for x in range(109,144):
        y=r(48,55)
        line([(x,0),(x,y)],pick(palette('1783bd 21bada 36d6ef 71efff')))
        a=r(2,41)
        line([(x,a),(x,a+r(4,13))],'#bdfbff')
    for w in (34,26,20):
        oval((126-w,53-w//4,126+w,53+w//4),'#3bd5e2','#bafaff')
    for _ in range(72):
        x,y=r(105,148),r(46,56)
        oval((x,y,x+r(1,5),y+r(1,4)),pick(palette('79f9fc dfffff 47dfeb')))
    for _ in range(95):
        y=r(60,118)
        x=126+r(-23,23)
        line([(x,y),(x+r(1,5),y)],'#62ecee' if y<83 else '#208fae')
    shore=[(247,0),(234,68),(211,87),(211,101),(186,115),(186,140),
           (201,150),(223,151),(230,168),(214,184),(198,185),(176,212),(147,224),(147,236)]
    for offset,c in [(13,'#11548a'),(8,'#1b90ac'),(6,'#10102b'),(0,'#302653'),(-3,'#655182')]:
        poly([(x,y+offset) for x,y in shore]+[(288,260),(288,0)],c)
    for a,b in zip(shore,shore[1:]):
        line([a,b],'#9c79a8')
    for x,y in [(217,95),(226,86),(193,146),(214,154),(230,172),(206,191),(184,207)]:
        for _ in range(4):
            rock(x+r(-3,6),y+r(-2,2),r(4,8),r(4,7),stone)
    for _ in range(270):
        x,y=r(188,287),r(88,159)
        if im.getpixel((x,y))==(101,81,130):
            line([(x,y),(x+r(1,4),y)],pick(palette('92749d 473765 786193')))
    for x,y in [(12,54),(83,34),(176,37),(259,76),(282,163),(244,221),(187,235),(24,216)]:
        oval((x-32,y-6,x+32,y+6),'#163559','#2399b0')
        for _ in range(12):
            rock(x+r(-25,25),y+r(-9,1),r(8,18),r(8,27),stone)
        for j,dx in enumerate([-14,11,-4]):
            crystal(x+j*6-6,y-6,r(16,25)+j*5,dx,x in (83,259,187))
        for _ in range(6):
            rock(x+r(-18,18),y+r(-2,4),r(4,8),r(4,6),stone)
        for _ in range(13):
            u,v=x+r(-26,26),y-r(3,39)
            box((u,v,u+1,v+1),pick(['#64ffff','#bea4fe']))
    for x,y in [(272,103),(259,174),(213,212),(44,220),(68,45)]:
        for i in range(3):
            u,v=x+i*6,y+r(-4,4)
            box((u,v-6,u+1,v),'#fff0ab')
            oval((u-4,v-9,u+4,v-4),'#fa5362','#692349')
            box((u-2,v-8,u,v-7),'#ffca7a')
    for radius in range(31,0,-1):
        color=(255,155,50,6)
        ImageDraw.Draw(im,'RGBA').ellipse((265-radius,120-radius,265+radius,120+radius),color)
    box((263,82,266,113),'#201633')
    box((259,111,270,126),'#331930')
    box((260,113,269,123),'#ff8826')
    box((262,114,267,122),'#fff58a')
    for y in (111,125):
        box((257,y,272,y+1),'#552530')


def export(scene):
    """背景只烘焙鱼篓，预览从现有主界面提取控件和持竿角色。"""
    layer=Canvas()
    creel(layer)
    for y,row in enumerate(layer.rows):
        for x,c in enumerate(row):
            if c:
                draw.point((x,y),'#'+c if c!='c27b36' else '#522c42')
    folder=ART/scene
    folder.mkdir(exist_ok=True)
    im.save(folder/'bank.png')
    base=Image.open(ART/'spring/bank.png').convert('RGB')
    ui=Image.open(PREVIEW/'main-window.png').convert('RGB').resize((W,H),Image.Resampling.NEAREST)
    mask=ImageChops.difference(ui,base).convert('L').point(lambda p: 255 if p else 0)
    preview=im.copy()
    frame=Image.open(ART/'spring/frame.png')
    preview.paste(frame,mask=frame.getchannel('A'))
    for bounds in [(6,6,103,39),(183,7,282,39),(157,94,214,134)]:
        preview.paste(ui.crop(bounds),bounds,mask.crop(bounds))
    preview.resize((W*2,H*2),Image.Resampling.NEAREST).save(PREVIEW/f'{scene}.png')


if __name__ == '__main__':
    for scene,paint in [('ocean',ocean),('underground',underground)]:
        rng.seed(scene)
        im=Image.new('RGB',(W,H))
        draw=ImageDraw.Draw(im)
        box,oval,line,poly=draw.rectangle,draw.ellipse,draw.line,draw.polygon
        paint()
        export(scene)
