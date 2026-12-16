"""Render the engraved enamel tiles used by the watchtower. No external dependencies."""
from math import atan2, cos, exp, floor, hypot, pi, sin
from pathlib import Path
import struct
import zlib


def ring(radius, target, width):
    return abs(radius - target) - width


def design(name, x, y):
    r, a = hypot(x, y), atan2(y, x)
    if name == "Sun":
        corona = r - (.53 + .14 * cos(12 * a) + .045 * cos(24 * a))
        disc = r - .32
        return min(corona, disc), min(ring(r, .36, .018), ring(r, .24, .012))
    if name == "Moon":
        crescent = max(r - .61, .56 - hypot(x - .25, y - .16))
        star = abs(x - .35) + abs(y - .26) * .72 - .105
        return min(crescent, star), ring(hypot(x + .03, y), .54, .012)
    if name in ("River", "Wind"):
        lines = []
        for i in range(-1, 2):
            if name == "River":
                centre = .23 * i + .13 * sin(5.8 * x + i * .34)
                lines.append(abs(y - centre) - .065 * max(0, 1 - (x / .76) ** 4))
            else:
                end, base = .32 + i * .13, .29 * i - .09
                centre = base + .055 * (1-cos(5*(x-end)))
                stroke = max(abs(y-centre)-.038, x-end, -.65+.05*i-x)
                dx,dy = x-end,y-base-.102
                curl = max(ring(hypot(dx,dy),.102,.038), min(-dx,-dy))
                lines.append(min(stroke,curl,hypot(dx+.102,dy)-.038))
        return max(min(lines), abs(x) - .76), 1
    if name == "Mountain":
        peaks = min(abs(x + .30) * 1.28 - .12, abs(x - .16) * 1.46 - .58)
        return max(peaks + y, -.43 - y), abs(peaks + y + .25) - .025
    # Pointed tip, round belly and a cut highlight on the water-room solution tile.
    drop = min(hypot(x, y + .19) - .40, max(abs(x) - (.68 - y) * .46, -.19 - y))
    return drop, max(ring(hypot(x, y + .19), .29, .022), x + .08)


def clamp(value):
    return max(0, min(1, value))


def write_png(name, size, raw):
    def chunk(tag, data):
        return struct.pack(">I",len(data))+tag+data+struct.pack(">I",zlib.crc32(tag+data))
    path = Path(__file__).resolve().parents[2]/"Assets/Resources/TempleGlyphs"/("Tower"+name+".png")
    path.write_bytes(b"\x89PNG\r\n\x1a\n"+chunk(b"IHDR",struct.pack(">IIBBBBB",size,size,8,2,0,0,0))
                     +chunk(b"IDAT",zlib.compress(raw,9))+chunk(b"IEND",b""))


def render(name, size=384):
    raw = bytearray()
    for j in range(size):
        raw.append(0)
        for i in range(size):
            x, y = (2*i+1)/size-1, 1-(2*j+1)/size
            r, a = hypot(x, y), atan2(y, x)
            grain = sin(i*78.233 + j*37.719) * 43758.5453 % 1
            grain = .93 + .08 * grain + .055*sin(19*x+3*sin(14*y))
            base = [18 + 9*(1-r), 52 + 20*(1-r), 53 + 13*(1-r)]
            field = max(abs(x), abs(y))
            frame = min(ring(field,.94,.018), ring(field,.885,.006),
                        ring(r,.801,.013), max(ring(r,.755,.017), .66-cos(40*a)))
            d, engraving = design(name,x,y)
            d = min(d, frame)
            alpha = clamp(.5-d*size/2)
            bevel = exp(-abs(d)*76)
            highlight = .74 + .20*cos(3*x+2*y) + bevel*(.15+.42*cos(a-2.2))
            inset = .52 + .48*clamp(engraving*95+.5) if frame > 0 else 1
            metal = [246,185,83]
            for color, gold in zip(base,metal):
                raw.append(round(min(255,grain*((1-alpha)*color + alpha*gold*highlight*inset))))
    write_png(name, size, raw)


def surface(name, size=512):
    raw = bytearray()
    for j in range(size):
        raw.append(0)
        for i in range(size):
            u,v = i/size,j/size
            grain = (sin(i*43.19+j*78.71)*43758.54 % 1)-.5
            if name == "Pelt":
                row = floor(v*6)
                cell = floor(u*10 + row*.5)
                x,y = (u*10 + row*.5)%1-.5,(v*6)%1-.5
                angle = atan2(y,x)+.73*cell+row
                r = hypot(x,y*1.14)
                mottling = .93+.07*cos(2*pi*(2*u-v))
                rosette = clamp((.061-abs(r-.28-.035*sin(5*angle)))*100)*clamp((cos(3*angle)+.69)*9)
                rosette = max(rosette,.65*clamp((.064-r)*90))
                tone = tuple(mottling*(c*(1-rosette)+d*rosette) for c,d in zip((207,153,79),(61,44,33)))
            elif name == "Scales":
                row = floor(v*12)
                x,y = (u*16+row*.5)%1-.5,(v*12)%1
                ridge = y - (.22+.66*(1-(2*x)**2))
                raised = exp(-abs(ridge+.045)*24)
                shade = 1-.48*exp(-abs(ridge)*29)+.31*raised+.08*y
                tone = (57*shade,132*shade,118*shade)
            elif name == "Plume":
                x,y = 2*u-1, v
                barb = sin(2*pi*(12*y-2.3*abs(x)))
                shaft = exp(-abs(x)*40)
                gilding = clamp((abs(x)-.78)*10)
                tone = (49+125*shaft+104*gilding+12*barb,124+37*shaft+22*gilding+14*barb,117-50*shaft-49*gilding+12*barb)
            elif name == "Brocade":
                x,y = abs((u*8)%1-.5),abs((v*4)%1-.5)
                seam = min(abs(x+y-.44), abs(x+y-.56))
                thread = exp(-36*seam)
                hem = clamp((.16-min(v,1-v))*55)
                gold = max(thread,hem*(.8+.2*cos(2*pi*u*32)))
                tone = tuple(c*(1-gold)+d*gold for c,d in zip((24,91,93),(218,163,66)))
            elif name == "Basalt":
                vein = sin(2*pi*(2*u+v)+1.4*sin(2*pi*(u-2*v)))
                shade = 1+.07*vein-.17*exp(-abs(vein)*24)+.05*grain
                tone = (148*shade,149*shade,135*shade)
            elif name == "Mirror":
                edge = min(u,v,1-u,1-v)
                sky = .5+.5*cos(2*pi*(.60*u+.68*v))
                streak = exp(-((u+.66*v-.72)/.040)**2)
                tone = (48+108*sky+65*streak,113+90*sky+42*streak,128+83*sky+34*streak)
                if edge < .046:
                    tone = (185,136,55) if edge < .016 or edge > .036 else (56,61,53)
            elif name == "Water":
                a,b = 2*pi*u,2*pi*v
                wave = sin(3*a + .85*sin(2*b)) + .77*sin(4*b+1.1*sin(a+b)) + .31*cos(4*a-3*b)
                caustic = exp(-9*abs(wave))
                tone = (37+42*caustic,114+44*caustic+8*wave,127+37*caustic+6*wave)
            else:
                row = int(v*4)
                x,y = (u*2+.5*(row%2))%1,(v*4)%1
                edge = min(x*2,(1-x)*2,y,1-y)
                seam = .68+.32*clamp(edge/.047)
                vein = sin(2*pi*(u+2*v)+.8*sin(2*pi*(2*u-v)))
                shade = seam*(.96+.042*vein+.022*sin(6*pi*(u-v)) + .035*cos(pi*(int(u*2+.5*(row%2))+row)))
                tone = (242*shade,234*shade,209*shade)
            raw.extend(round(max(0,min(255,c+grain*9))) for c in tone)
    write_png(name,size,raw)


if __name__ == "__main__":
    for symbol in ("Sun","Moon","River","Mountain","Wind","Drop"):
        render(symbol)
    for name in ("Mirror","Ashlar","Water","Pelt","Scales","Plume","Brocade","Basalt"):
        surface(name)
