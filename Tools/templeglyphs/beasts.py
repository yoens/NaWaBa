# Renders the four guardian beasts of the jungle temple as carved, gilded reliefs (256 px PNG).
# Pure Python (no imaging library): shapes are signed distance fields, edges anti-aliased,
# a bevel lit from the upper left, engraved details inlaid dark.
import math, struct, zlib, sys, os, random

N = 256

def length(x, y): return math.sqrt(x * x + y * y)
def circle(px, py, cx, cy, r): return length(px - cx, py - cy) - r
def ellipse(px, py, cx, cy, a, b, rot=0.0):
    x, y = px - cx, py - cy
    if rot:
        c, s = math.cos(rot), math.sin(rot); x, y = c * x + s * y, -s * x + c * y
    k = length(x / a, y / b)
    return (k - 1) * min(a, b)
def capsule(px, py, ax, ay, bx, by, ra, rb=None):
    if rb is None: rb = ra
    dx, dy = bx - ax, by - ay
    t = ((px - ax) * dx + (py - ay) * dy) / max(1e-9, dx * dx + dy * dy)
    t = min(1, max(0, t))
    return length(px - ax - dx * t, py - ay - dy * t) - (ra + (rb - ra) * t)
def polygon(px, py, pts):
    d = (px - pts[0][0]) ** 2 + (py - pts[0][1]) ** 2; s = 1; n = len(pts); j = n - 1
    for i in range(n):
        ex, ey = pts[j][0] - pts[i][0], pts[j][1] - pts[i][1]
        wx, wy = px - pts[i][0], py - pts[i][1]
        t = min(1, max(0, (wx * ex + wy * ey) / (ex * ex + ey * ey)))
        bx, by = wx - ex * t, wy - ey * t
        d = min(d, bx * bx + by * by)
        c1 = py >= pts[i][1]; c2 = py < pts[j][1]; c3 = ex * wy > ey * wx
        if (c1 and c2 and c3) or (not c1 and not c2 and not c3): s = -s
        j = i
    return s * math.sqrt(d)
def smin(a, b, k):
    h = max(k - abs(a - b), 0) / k
    return min(a, b) - h * h * k * .25
def union(*ds): return min(ds)
def sub(a, b): return max(a, -b)
def curve(px, py, pts, r0, r1, steps=18):
    # tapered tube along a quadratic/cubic bezier given by 3 or 4 control points
    def at(t):
        if len(pts) == 3:
            (ax, ay), (bx, by), (cx, cy) = pts
            u = 1 - t; return (u * u * ax + 2 * u * t * bx + t * t * cx, u * u * ay + 2 * u * t * by + t * t * cy)
        (ax, ay), (bx, by), (cx, cy), (dx, dy) = pts; u = 1 - t
        return (u**3 * ax + 3 * u * u * t * bx + 3 * u * t * t * cx + t**3 * dx, u**3 * ay + 3 * u * u * t * by + 3 * u * t * t * cy + t**3 * dy)
    d = 1e9; prev = at(0)
    for i in range(1, steps + 1):
        t = i / steps; p = at(t)
        d = min(d, capsule(px, py, prev[0], prev[1], p[0], p[1], r0 + (r1 - r0) * (t - 1 / steps), r0 + (r1 - r0) * t))
        prev = p
    return d

# ---------------- the beasts: (body sdf, engraved detail sdf), coordinates -1..1, y up ----------------
def jaguar(x, y):
    # fierce frontal mask: broad cheeks, small rounded-pointed ears, slanted eyes, fangs
    head = ellipse(x, y, 0, .02, .56, .5)
    cheeks = union(ellipse(x, y, -.38, -.16, .34, .3, .3), ellipse(x, y, .38, -.16, .34, .3, -.3))
    jaw = ellipse(x, y, 0, -.38, .3, .24)
    ears = union(polygon(x, y, [(-.62, .3), (-.6, .66), (-.3, .44)]), polygon(x, y, [(.62, .3), (.6, .66), (.3, .44)]))
    body = smin(smin(smin(head, cheeks, .12), jaw, .1), ears, .1)
    d = union(polygon(x, y, [(-.56, .38), (-.55, .56), (-.4, .45)]), polygon(x, y, [(.56, .38), (.55, .56), (.4, .45)]))
    for sx in (-1, 1):
        eye = ellipse(x, y, sx * .24, .1, .16, .07, sx * -.45)
        slit = ellipse(x, y, sx * .24, .1, .018, .06)
        d = union(d, sub(eye, -sub(-slit, 0) if False else slit))
        d = union(d, capsule(x, y, sx * .06, .2, sx * .38, .26, .03, .015))          # brow ridge
        d = union(d, curve(x, y, [(sx * .1, -.08), (sx * .22, -.02), (sx * .36, -.06)], .014, .008))
        for (wx, wy) in ((.12, -.26), (.2, -.31), (.13, -.36), (.22, -.38)):
            d = union(d, circle(x, y, sx * wx, wy, .018))
        d = union(d, polygon(x, y, [(sx * .07, -.43), (sx * .14, -.43), (sx * .1, -.56)]))   # fang
        # rosettes: rings of dots round a spot
        for (rx, ry) in ((.44, .08), (.46, -.3), (.2, .38)):
            for k in range(5):
                a = k * 1.256 + rx * 3
                d = union(d, circle(x, y, sx * rx + math.cos(a) * .065, ry + math.sin(a) * .065, .022))
            d = union(d, circle(x, y, sx * rx, ry, .016))
    d = union(d, polygon(x, y, [(-.13, -.14), (.13, -.14), (0, -.28)]))
    d = union(d, capsule(x, y, 0, -.28, 0, -.36, .02))
    d = union(d, curve(x, y, [(-.16, -.42), (0, -.36), (.16, -.42)], .02, .02))
    for k in range(3):
        d = union(d, circle(x, y, (k - 1) * .09, .32 + (k % 2) * .05, .03))
    return body, d

def snake(x, y):
    # coil on the ground, body rising in an S, hooded head looking left
    coil = sub(ellipse(x, y, 0, -.55, .62, .28), ellipse(x, y, .02, -.52, .34, .1))
    coil2 = sub(ellipse(x, y, -.02, -.42, .44, .19), ellipse(x, y, 0, -.4, .2, .06))
    rise = curve(x, y, [(.38, -.38), (.62, .0), (-.05, .1), (.05, .48)], .15, .1, 28)
    hood = ellipse(x, y, .05, .48, .2, .2)
    head = ellipse(x, y, -.12, .62, .22, .13, .25)
    body = union(coil, coil2, rise)
    body = smin(body, smin(hood, head, .08), .06)
    tail = curve(x, y, [(-.55, -.6), (-.8, -.62), (-.82, -.45)], .08, .02)
    body = smin(body, tail, .04)
    tongue = union(capsule(x, y, -.33, .58, -.47, .56, .018), capsule(x, y, -.47, .56, -.55, .62, .014), capsule(x, y, -.47, .56, -.54, .5, .014))
    body = union(body, tongue)
    # engraved: eye, nostril, mouth line, belly line, diamond scales along the body
    d = union(sub(circle(x, y, -.13, .68, .05), circle(x, y, -.13, .68, .015)), circle(x, y, -.28, .66, .015))
    d = union(d, curve(x, y, [(-.32, .6), (-.18, .56), (-.02, .6)], .014, .014))
    def diamond(cx, cy, s):
        return polygon(x, y, [(cx, cy + s), (cx + s * .8, cy), (cx, cy - s), (cx - s * .8, cy)])
    for t in range(1, 8):
        u = t / 8.0; v = 1 - u
        cx = v**3 * .38 + 3 * v * v * u * .62 + 3 * v * u * u * -.05 + u**3 * .05
        cy = v**3 * -.38 + 3 * v * v * u * 0 + 3 * v * u * u * .1 + u**3 * .48
        d = union(d, diamond(cx, cy, .055 - .02 * u))
    for a in range(9):
        ang = math.pi * (.15 + a * .1)
        d = union(d, diamond(math.cos(ang) * .48, -.55 - math.sin(ang) * .2, .045))
    d = union(d, sub(ellipse(x, y, .05, .44, .11, .13), ellipse(x, y, .05, .44, .075, .095)))
    return body, d

def eagle(x, y):
    # heraldic eagle: wings raised, head in profile to the left with a big hooked beak
    body = ellipse(x, y, 0, -.08, .2, .34)
    neck = capsule(x, y, 0, .15, -.04, .36, .13, .11)
    head = ellipse(x, y, -.07, .46, .18, .15)
    beak = polygon(x, y, [(-.18, .56), (-.36, .54), (-.48, .42), (-.47, .28), (-.4, .34), (-.36, .4), (-.2, .38)])
    wings = 1e9; fe = []
    for sx in (-1, 1):
        w = polygon(x, y, [(sx * .1, .2), (sx * .3, .5), (sx * .55, .74), (sx * .82, .8), (sx * .9, .62), (sx * .86, .4), (sx * .2, -.06)])
        for k in range(6):
            t = k / 5.0
            ax, ay = sx * (.22 + .64 * t), -.02 + .44 * t
            fx, fy = ax + sx * (.04 + .06 * t), ay - .3 + .06 * t
            fe.append((sx, ax, ay, fx, fy))
            w = smin(w, capsule(x, y, ax, ay, fx, fy, .07, .035), .04)
        wings = min(wings, w)
    tail = 1e9
    for i in range(5):
        a = math.radians(-90 + (i - 2) * 13)
        tail = min(tail, capsule(x, y, 0, -.3, math.cos(a) * .4, -.3 + math.sin(a) * .4, .07, .06))
    legs = union(capsule(x, y, -.1, -.3, -.17, -.5, .05), capsule(x, y, .1, -.3, .17, -.5, .05))
    talons = 1e9
    for sx in (-1, 1):
        for k in (-1, 0, 1):
            talons = min(talons, capsule(x, y, sx * .17, -.5, sx * .17 + k * .07, -.6, .024, .01))
    b = smin(body, smin(neck, head, .06), .05)
    b = union(smin(b, wings, .06), beak, smin(tail, body, .06), legs, talons)
    # engraved: eye and brow, beak line, feather shafts, covert scallops, breast chevrons, tail shafts
    d = union(sub(circle(x, y, -.1, .49, .05), circle(x, y, -.1, .49, .016)), capsule(x, y, -.2, .55, .04, .57, .018))
    d = union(d, curve(x, y, [(-.2, .45), (-.34, .45), (-.44, .36)], .014, .01))
    d = union(d, abs(min(beak, head)) - .014)
    for (sx, ax, ay, fx, fy) in fe:
        d = union(d, capsule(x, y, ax + (fx - ax) * .15, ay + (fy - ay) * .15, ax + (fx - ax) * .85, ay + (fy - ay) * .85, .011))
    for sx in (-1, 1):
        for k in range(5):
            t = (k + .5) / 5.0
            cx, cy = sx * (.22 + .56 * t), .14 + .46 * t
            d = union(d, sub(circle(x, y, cx, cy, .07), circle(x, y, cx, cy + .03, .07)))
        d = union(d, curve(x, y, [(sx * .18, .12), (sx * .5, .5), (sx * .84, .72)], .012, .01))
    for i in range(4):
        cy = .1 - i * .11
        d = union(d, curve(x, y, [(-.12, cy), (0, cy - .06), (.12, cy)], .014, .014))
    for i in range(5):
        a = math.radians(-90 + (i - 2) * 13)
        d = union(d, capsule(x, y, math.cos(a) * .14, -.3 + math.sin(a) * .14, math.cos(a) * .36, -.3 + math.sin(a) * .36, .01))
    return b, d

def monkey(x, y):
    head = circle(x, y, 0, .02, .5)
    ears = union(circle(x, y, -.6, .02, .19), circle(x, y, .6, .02, .19))
    tuft = union(polygon(x, y, [(-.18, .44), (0, .68), (-.02, .48)]), polygon(x, y, [(.02, .48), (.2, .66), (.16, .44)]), polygon(x, y, [(-.08, .48), (.08, .74), (.08, .48)]))
    body = smin(smin(head, ears, .1), tuft, .05)
    # face plate: heart of two eye discs and a muzzle, inlaid lighter (drawn as a second relief level)
    plate = smin(union(circle(x, y, -.17, .1, .19), circle(x, y, .17, .1, .19)), ellipse(x, y, 0, -.2, .3, .22), .12)
    d = union(circle(x, y, -.6, .02, .09), circle(x, y, .6, .02, .09))
    d = union(d, sub(sub(plate, sub(plate, ellipse(x, y, 0, -.02, 1, 1))), plate + .035))  # outline of the plate
    for sx in (-1, 1):
        d = union(d, sub(circle(x, y, sx * .17, .11, .085), circle(x, y, sx * .17 + .02, .13, .028)))
        d = union(d, curve(x, y, [(sx * .3, .25), (sx * .17, .32), (sx * .04, .24)], .022, .016))
        d = union(d, ellipse(x, y, sx * .05, -.13, .028, .04, sx * .4))
    d = union(d, curve(x, y, [(-.16, -.28), (0, -.38), (.16, -.28)], .022, .022))
    return body, d, plate

INK = [(1.0, .77, .29), (.54, .94, .51), (.55, .86, 1.0), (1.0, .65, .51)]
STONE = (.09, .13, .13)

def render(fn, ink, seed, path):
    rnd = random.Random(seed)
    S = N; px = 2.0 / S; scale = 1.12   # shapes use about 0.9 of the tile
    # signed distances on a grid (pixel centres)
    body = [[0.0] * S for _ in range(S)]; det = [[0.0] * S for _ in range(S)]; pl = None
    for j in range(S):
        y = (1 - (j + .5) * px) * scale
        for i in range(S):
            x = ((i + .5) * px - 1) * scale
            r = fn(x, y)
            body[j][i] = r[0] / scale; det[j][i] = r[1] / scale
            if len(r) > 2:
                if pl is None: pl = [[0.0] * S for _ in range(S)]
                pl[j][i] = r[2] / scale
    noise = [[rnd.random() for _ in range(S // 8 + 2)] for _ in range(S // 8 + 2)]
    def stone_noise(i, j):
        u, v = i / 8.0, j / 8.0; a, b = int(u), int(v); fu, fv = u - a, v - b
        n = (noise[b][a] * (1 - fu) + noise[b][a + 1] * fu) * (1 - fv) + (noise[b + 1][a] * (1 - fu) + noise[b + 1][a + 1] * fu) * fv
        return n
    bevel = .07; L = (-.6, .7); Ln = length(*L); L = (L[0] / Ln, L[1] / Ln)
    out = bytearray()
    def h(grid, i, j):
        i = min(S - 1, max(0, i)); j = min(S - 1, max(0, j))
        return min(1, max(0, -grid[j][i] / bevel))
    for j in range(S):
        out.append(0)
        for i in range(S):
            # stone background with a recessed frame line
            n = stone_noise(i, j)
            col = [c * (.85 + .3 * n) for c in STONE]
            x = (i + .5) * px - 1; y = 1 - (j + .5) * px
            frame = max(abs(x), abs(y))
            fa = min(1, max(0, 1 - abs(frame - .9) / .02))
            col = [c * (1 - fa) + k * .55 * fa for c, k in zip(col, ink)]
            # drop shadow of the relief
            sh = body[min(S - 1, j - 4) if j >= 4 else 0][max(0, i + 4) if i + 4 < S else S - 1]
            sa = min(1, max(0, 1 - (sh + .01) / .05)) * .55
            col = [c * (1 - sa) for c in col]
            d = body[j][i]
            a = min(1, max(0, .5 - d / px))
            if a > 0:
                # bevel normal from the height field
                gx = h(body, i + 1, j) - h(body, i - 1, j); gy = h(body, i, j - 1) - h(body, i, j + 1)
                lit = .72 + 1.4 * (gx * L[0] + gy * L[1])
                top = min(1, max(0, -d / bevel))
                shade = lit * (.8 + .2 * top) * (.92 + .16 * n)
                c2 = [min(1, k * shade + max(0, shade - 1.05) * .5) for k in ink]
                if pl is not None:   # monkey face plate: lighter, raised
                    pa = min(1, max(0, .5 - pl[j][i] / px))
                    c2 = [cc * (1 - pa) + min(1, (k * .45 + .55) * (.95 + .5 * (gx * L[0] + gy * L[1]))) * pa for cc, k in zip(c2, ink)]
                # engraved details: dark inlay with a lit lower rim
                dd = det[j][i]
                da = min(1, max(0, .5 - dd / px))
                if da > 0:
                    rim = min(1, max(0, 1 + dd / .012))
                    inlay = [k * .18 + .03 for k in ink]
                    c2 = [cc * (1 - da) + ii * da for cc, ii in zip(c2, inlay)]
                col = [cc * (1 - a) + k * a for cc, k in zip(col, c2)]
            out += bytes(int(min(255, max(0, c * 255)) + .5) for c in col) + b'\xff'
    def chunk(tag, data): return struct.pack('>I', len(data)) + tag + data + struct.pack('>I', zlib.crc32(tag + data) & 0xffffffff)
    png = b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', S, S, 8, 6, 0, 0, 0)) + chunk(b'IDAT', zlib.compress(bytes(out), 9)) + chunk(b'IEND', b'')
    open(path, 'wb').write(png)

if __name__ == '__main__':
    out = sys.argv[1]
    which = sys.argv[2:] or ['0', '1', '2', '3']
    fns = [jaguar, snake, eagle, monkey]
    for w in which:
        k = int(w)
        render(fns[k], INK[k], k, os.path.join(out, 'Beast%d.png' % k))
        print('wrote', k)
