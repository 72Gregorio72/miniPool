"""Image skins of the cue ball (BallArt: `foto <name>` in Resources/Skins/balls.txt) -> Assets/Resources/Skins/Images/<name>.png.

Equirectangular 1024 x 512, the same mapping as the Ball model's UVs (probed): u = around, pos = (cos lon, 0, sin lon) with
lon = 2 pi u, v = 1 the top pole. Every pixel is drawn from its 3D direction on the ball, so nothing stretches at the poles.
Front = +z (u = 0.25, where the menu turns a ball's number): on that side the viewer's right is -x, up is +y.
Pure Python (no numpy): `python Tools/make_ball_skins.py [Name ...]` (no names = all), a few seconds each, in parallel.
"""
import math, os, struct, sys, zlib
from multiprocessing import Pool

W, H = 1024, 512
OUT = os.path.join(os.path.dirname(__file__), "..", "Assets", "Resources", "Skins", "Images")
PHI = (1 + 5 ** 0.5) / 2


def C(h):
    return tuple(int(h[i:i + 2], 16) / 255 for i in (1, 3, 5))


def mix(a, b, t):
    t = max(0.0, min(1.0, t))
    return tuple(x + (y - x) * t for x, y in zip(a, b))


def shade(c, k):
    return tuple(x * k for x in c)


def norm(v):
    l = math.sqrt(sum(x * x for x in v))
    return tuple(x / l for x in v)


def dot(a, b):
    return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]


def dir_of(lon, lat):
    return (math.cos(lat) * math.cos(math.radians(lon)), math.sin(lat), math.cos(lat) * math.sin(math.radians(lon)))


def deg_dir(lon, lat):
    return dir_of(lon, math.radians(lat))


# ---------- value noise ----------
def hash3(x, y, z, s=0):
    n = (x * 374761393 + y * 668265263 + z * 1274126177 + s * 144665) & 0xFFFFFFFF
    n = ((n ^ (n >> 13)) * 1274126177) & 0xFFFFFFFF
    return ((n ^ (n >> 16)) & 0xFFFFFF) / 16777216


def noise(x, y, z, s=0):
    ix, iy, iz = math.floor(x), math.floor(y), math.floor(z)
    fx, fy, fz = x - ix, y - iy, z - iz
    ux, uy, uz = fx * fx * (3 - 2 * fx), fy * fy * (3 - 2 * fy), fz * fz * (3 - 2 * fz)

    def L(a, b, t):
        return a + (b - a) * t

    c = [hash3(ix + i, iy + j, iz + k, s) for k in (0, 1) for j in (0, 1) for i in (0, 1)]
    v = L(L(L(c[0], c[1], ux), L(c[2], c[3], ux), uy), L(L(c[4], c[5], ux), L(c[6], c[7], ux), uy), uz)
    return v * 2 - 1


def fbm(d, f, octaves=4, s=0):
    total, amp, norm_ = 0.0, 1.0, 0.0
    for o in range(octaves):
        total += amp * noise(d[0] * f + 31.7, d[1] * f + 17.3, d[2] * f + 5.1, s + o)
        norm_ += amp
        amp *= 0.5
        f *= 2
    return total / norm_


def front(d):
    """Sticker coordinates on the +z side: (x to the viewer's right, y up)."""
    return -d[0], d[1]


ICO = [norm(v) for v in [(0, 1, PHI), (0, -1, PHI), (0, 1, -PHI), (0, -1, -PHI), (1, PHI, 0), (-1, PHI, 0), (1, -PHI, 0),
                         (-1, -PHI, 0), (PHI, 0, 1), (-PHI, 0, 1), (PHI, 0, -1), (-PHI, 0, -1)]]
DODE = [norm(v) for v in [(a, b, c) for a in (1, -1) for b in (1, -1) for c in (1, -1)]
        + [(0, a * PHI, b / PHI) for a in (1, -1) for b in (1, -1)]
        + [(a * PHI, b / PHI, 0) for a in (1, -1) for b in (1, -1)]
        + [(a / PHI, 0, b * PHI) for a in (1, -1) for b in (1, -1)]]  # face centers of ICO


# ---------- skins: f(d, lon, lat) -> rgb ----------
def terra(d, lon, lat):
    h = fbm(d, 1.6, 5, 1) + 0.06
    if abs(lat) > math.radians(74 + 6 * fbm(d, 4, 2, 9)):
        return C("#F2F6FA")
    if h < -0.05:
        c = mix(C("#163F86"), C("#1F5CB0"), (h + 0.6) * 2)
    elif h < 0.02:
        c = C("#3C8FD6")
    else:
        dry = fbm(d, 2.5, 3, 4)
        c = C("#D9B56B") if abs(lat) < 0.55 and dry > 0.12 else mix(C("#3E9B3A"), C("#2A6B2A"), h * 3)
        if h > 0.32:
            c = C("#8A7A62")
    cloud = fbm(d, 3, 4, 7)
    return mix(c, (1, 1, 1), (cloud - 0.22) * 6)


def giove(d, lon, lat):
    t = math.sin(lat * 14 + 1.2 * fbm(d, 3, 3, 2))
    pal = [C("#F5EBDD"), C("#EED9B5"), C("#D2A577"), C("#A1663F")]
    c = pal[min(3, int((t + 1) * 2))]
    e = ((math.radians(lon) - math.pi / 2) / 0.34) ** 2 + ((lat + 0.38) / 0.15) ** 2
    if e < 1:
        c = mix(C("#C1502E"), C("#E0805A"), e)
    elif e < 1.4:
        c = C("#F5E3C8")
    return c


CRATERS = [(deg_dir(hash3(i, 1, 0) * 360, math.degrees(math.asin(hash3(i, 2, 0) * 2 - 1))), 2 + 8 * hash3(i, 3, 0) ** 2) for i in range(45)]


def luna(d, lon, lat):
    m = fbm(d, 2, 4, 3)
    c = mix(C("#C9C9C4"), C("#7D7D7A"), (m - 0.05) * 5)
    for cd, r in CRATERS:
        a = math.degrees(math.acos(max(-1, min(1, dot(d, cd)))))
        if a < r:
            c = shade(c, 0.78 + 0.1 * a / r)
        elif a < r * 1.25:
            c = shade(c, 1.15)
    return c


def supernova(d, lon, lat):
    t = abs(fbm(d, 3, 5, 5))
    c = mix(C("#FF5A00"), C("#FFD23F"), t * 3)
    if t < 0.03:
        c = C("#FFF6C0")
    for sd in (deg_dir(80, 15), deg_dir(250, -20), deg_dir(160, 40)):
        if dot(d, sd) > math.cos(math.radians(5 + 2 * fbm(d, 8, 2))):
            c = C("#7A1E00")
    return c


def discoteca(d, lon, lat):
    rows = 36
    r = (lat + math.pi / 2) / math.pi * rows
    ri = min(rows - 1, int(r))
    latc = (ri + 0.5) / rows * math.pi - math.pi / 2
    n = max(3, round(72 * math.cos(latc)))
    c = lon / 360 * n
    ci = int(c) % n
    if r - ri < 0.08 or c - int(c) < 0.08:
        return C("#26262E")
    h, k = hash3(ri, ci, 0, 11), hash3(ri, ci, 1, 11)
    if k < 0.05:
        return C("#FF6FD8")
    if k < 0.1:
        return C("#6FF0FF")
    return mix(C("#7E8696"), C("#F4F7FF"), h)


def basket(d, lon, lat):
    c = shade(C("#E06A1F"), 0.9 + 0.1 * (noise(d[0] * 60, d[1] * 60, d[2] * 60) > 0.4))
    w = 0.022
    # equator, a meridian, and the two curved lines: circles 52 degrees around +x / -x
    if abs(d[1]) < w or abs(d[0]) < w or abs(abs(d[0]) - math.cos(math.radians(52))) < w:
        return C("#1A1A1A")
    return c


def tennis(d, lon, lat):
    f = noise(d[0] * 90, d[1] * 90, d[2] * 90, 4)
    return mix(C("#C8E03A"), C("#E2F26A"), 0.5 + f * 0.5)


def tennis_post(canvas):
    a, b = 0.75, 0.25
    for i in range(4000):
        t = i / 4000 * 2 * math.pi
        p = (a * math.cos(t) + b * math.cos(3 * t), 2 * math.sqrt(a * b) * math.sin(2 * t), a * math.sin(t) - b * math.sin(3 * t))
        stamp(canvas, p, 1.6, C("#F7F7F2"))


def calcio(d, lon, lat):
    # truncated icosahedron: pentagons around the 12 icosahedron vertices, hexagons around the 20 dodecahedron ones;
    # the pentagons are smaller (inradius ~16.7 vs ~20.7 degrees), so their distance counts 4 degrees more
    def ang(c):
        return math.degrees(math.acos(max(-1, min(1, dot(d, c)))))
    best = sorted([(ang(c) + 4, 0) for c in ICO] + [(ang(c), 1) for c in DODE])
    (a1, k1), (a2, _) = best[0], best[1]
    if a2 - a1 < 1.2:
        return C("#6A6A6A")
    return C("#151515") if k1 == 0 else C("#F7F7F7")


def occhio(d, lon, lat):
    sx, sy = front(d)
    a = math.degrees(math.acos(max(-1, min(1, d[2]))))
    if a < 11:
        c = C("#050505")
    elif a < 27:
        ang = math.atan2(sy, sx)
        c = mix(C("#1B5FC2"), C("#4FB3FF"), 0.5 + 0.5 * math.sin(ang * 23) * (a - 11) / 16)
    elif a < 30:
        c = C("#0D2A57")
    else:
        c = mix(C("#FBFBF8"), C("#F6D6D6"), -d[2] * 1.2)
        if d[2] < 0.5 and abs(fbm(d, 4, 3, 21)) < 0.025:
            c = C("#D8333A")
    if dot(d, norm((-0.28, 0.32, 1))) > math.cos(math.radians(4)):
        c = (1, 1, 1)
    return c


def faccina(d, lon, lat):
    c = C("#FFD23F")
    if d[2] <= 0:
        return c
    sx, sy = front(d)
    for ex in (-0.3, 0.3):
        if ((sx - ex) / 0.09) ** 2 + ((sy - 0.25) / 0.15) ** 2 < 1:
            return C("#3A2A10")
        if ((sx - ex * 1.6) / 0.12) ** 2 + ((sy + 0.12) / 0.07) ** 2 < 1:
            c = C("#FF8A6A")
    r = math.hypot(sx, sy - 0.12)
    if abs(r - 0.48) < 0.05 and sy < 0.0:
        return C("#3A2A10")
    return c


SPOTS = [deg_dir(*p) for p in [(200, 30), (340, 30), (160, -20), (20, -20), (270, 15), (230, -50), (310, -50), (270, -75)]]


def coccinella(d, lon, lat):
    if d[2] > math.cos(math.radians(40)):
        sx, sy = front(d)
        if any(((sx - ex) / 0.09) ** 2 + ((sy - 0.42) / 0.09) ** 2 < 1 for ex in (-0.28, 0.28)):
            return C("#F7F7F2")
        return C("#151515")
    if abs(d[0]) < 0.02:
        return C("#151515")
    if any(dot(d, s) > math.cos(math.radians(13)) for s in SPOTS):
        return C("#151515")
    return C("#E0262B")


def fragola(d, lon, lat):
    latd = math.degrees(lat)
    leaf = 62 - 16 * max(0, math.cos(math.radians(lon) * 6))
    if latd > 84:
        return C("#5E7A2A")
    if latd > leaf:
        return C("#3DA33A")
    c = mix(C("#B5121F"), C("#F03246"), (latd + 90) / 120)
    rows = 18
    r = (latd + 90) / 180 * rows
    ri = int(r)
    n = max(3, round(28 * math.cos(math.radians((ri + 0.5) / rows * 180 - 90))))
    cc = lon / 360 * n + 0.5 * (ri % 2)
    fx, fy = cc - math.floor(cc) - 0.5, r - ri - 0.5
    if (fx / 0.12) ** 2 + (fy / 0.2) ** 2 < 1:
        return C("#FFE27A")
    return c


def anguria(d, lon, lat):
    if math.degrees(lat) > 85:
        return C("#7A5A2A")
    s = math.sin(math.radians(lon) * 8 + 2.2 * fbm(d, 2, 3, 6))
    return C("#9BD36A") if s > 0.35 else C("#1E6B2E")


def arancia(d, lon, lat):
    latd = math.degrees(lat)
    if latd > 83:
        return C("#4E8A2A")
    if latd < -86:
        return C("#B5560F")
    dimple = noise(d[0] * 70, d[1] * 70, d[2] * 70, 8)
    return shade(C("#FF8C1A"), 0.92 + 0.08 * dimple)


def zucca(d, lon, lat):
    if math.degrees(lat) > 80:
        return C("#5A6B2A")
    rib = abs(math.sin(math.radians(lon) * 5))
    c = shade(C("#F07D1E"), 0.72 + 0.28 * rib ** 0.5)
    if d[2] > 0.3:
        sx, sy = front(d)
        for ex in (-0.28, 0.28):  # triangle eyes, point up
            if sy > 0.1 and sy < 0.34 and abs(sx - ex) < (0.34 - sy) * 0.7:
                return C("#FFD34D")
        if -0.42 < sy < -0.12 and abs(sx) < 0.46:  # mouth with zigzag teeth on top
            if sy < -0.18 - 0.08 * abs(((sx * 6) % 2) - 1) or sy < -0.3:
                return C("#FFD34D")
    return c


def bowling(d, lon, lat):
    t = fbm((d[0] + 0.6 * fbm(d, 2, 3, 1), d[1], d[2]), 3, 4, 2)
    c = mix(C("#0E1B5C"), C("#2F5BD3"), t * 2 + 0.5)
    if math.sin(t * 30) > 0.85:
        c = C("#A6C8FF")
    if d[2] > 0.5:
        sx, sy = front(d)
        if any(math.hypot(sx - hx, sy - hy) < 0.075 for hx, hy in ((-0.13, 0.3), (0.13, 0.3), (0, 0.02))):
            return C("#050505")
    return c


def tigre(d, lon, lat):
    if math.degrees(lat) < -50:
        return C("#F5F0E6")
    s = math.sin(math.radians(lon) * 9 + 3 * fbm(d, 2, 3, 12))
    taper = 0.55 + 0.35 * abs(lat) / (math.pi / 2)
    return C("#151515") if s > taper else C("#F28C1E")


def zebra(d, lon, lat):
    s = math.sin(math.radians(lon) * 10 + 3.2 * fbm(d, 1.5, 3, 13))
    return C("#151515") if s > 0.15 else C("#F5F5F5")


def pavone(d, lon, lat):
    a = math.degrees(math.acos(max(-1, min(1, max(dot(d, c) for c in ICO)))))
    a += 2 * fbm(d, 6, 2, 14)
    if a < 6:
        return C("#0A1A5C")
    if a < 10:
        return C("#1F6FE0")
    if a < 14:
        return C("#19B0A0")
    if a < 18:
        return C("#E9B83A")
    return mix(C("#0E5C4A"), C("#1A7A5E"), 0.5 + fbm(d, 12, 2, 15))


def galassia(d, lon, lat):
    a, b = fbm(d, 2, 5, 16), fbm(d, 3, 4, 17)
    c = mix(C("#0B0620"), C("#6B2FB3"), a * 2.5 + 0.3)
    c = mix(c, C("#E0459B"), (b - 0.1) * 3)
    c = mix(c, C("#2FB4D9"), (a - b - 0.25) * 3)
    gx, gy = int(lon / 360 * 256), int((lat + math.pi / 2) / math.pi * 128)
    if hash3(gx, gy, 0, 18) < 0.05:
        cx, cy = (gx + 0.5) / 256 * 360, (gy + 0.5) / 128 * math.pi - math.pi / 2
        if dot(d, dir_of(cx, cy)) > math.cos(math.radians(0.45)):
            return (1, 1, 0.95)
    return c


def drago(d, lon, lat):
    a = math.degrees(math.acos(max(-1, min(1, d[2]))))
    if a < 24:
        sx, sy = front(d)
        if a > 22:
            return C("#2A1A05")
        if abs(sx) < 0.05 * max(0, 1 - (sy / 0.4) ** 2):
            return C("#050505")
        return mix(C("#FFD23F"), C("#FF6A00"), a / 22)
    # fish scales: a round scale hangs from the top of each cell; the lower row covers the one above
    rows = 20
    r = (lat + math.pi / 2) / math.pi * rows
    for ri in (int(r), int(r) + 1):
        n = max(6, round(40 * math.cos(min(math.pi / 2, (ri + 0.5) / rows * math.pi - math.pi / 2))))
        c = lon / 360 * n + 0.5 * (ri % 2)
        fx, fy = c - math.floor(c) - 0.5, r - (ri + 1)  # fy <= 0: below the scale's top edge
        dist = math.hypot(fx, fy * 0.5)
        if dist < 0.62:
            return C("#C9A227") if dist > 0.55 else mix(C("#00C46A"), C("#0B3D1E"), dist / 0.55)
    return C("#0B3D1E")


SKINS = dict(Terra=terra, Giove=giove, Luna=luna, Supernova=supernova, Discoteca=discoteca, Basket=basket, Tennis=tennis,
             Calcio=calcio, Occhio=occhio, Faccina=faccina, Coccinella=coccinella, Fragola=fragola, Anguria=anguria,
             Arancia=arancia, Zucca=zucca, Bowling=bowling, Tigre=tigre, Zebra=zebra, Pavone=pavone, Galassia=galassia,
             Drago=drago)
POST = dict(Tennis=tennis_post)


# ---------- canvas ----------
def pixel_dir(x, y):
    lon = (x + 0.5) / W * 360
    lat = (0.5 - (y + 0.5) / H) * math.pi
    return deg_dir(lon, math.degrees(lat)), lon, lat


def stamp(canvas, p, wdeg, color):
    """A round dot of angular radius wdeg at direction p (strokes on the ball: a curve = many dots)."""
    p = norm(p)
    lat = math.asin(p[1])
    lon = math.degrees(math.atan2(p[2], p[0])) % 360
    cx, cy = lon / 360 * W, (0.5 - lat / math.pi) * H
    rr = int(wdeg / 180 * H) + 2
    cosw = math.cos(math.radians(wdeg))
    for y in range(max(0, int(cy) - rr), min(H, int(cy) + rr + 1)):
        rowlat = (0.5 - (y + 0.5) / H) * math.pi
        rx = W // 2 if math.cos(rowlat) < 0.05 else min(W // 2, int(rr / math.cos(rowlat)) + 1)
        for x in range(int(cx) - rx, int(cx) + rx + 1):
            xx = x % W
            if dot(pixel_dir(xx, y)[0], p) > cosw:
                canvas[y][xx] = color


def render(name):
    fn = SKINS[name]
    canvas = [[fn(*pixel_dir(x, y)) for x in range(W)] for y in range(H)]
    if name in POST:
        POST[name](canvas)
    raw = b"".join(b"\0" + bytes(max(0, min(255, round(v * 255))) for px in row for v in px) for row in canvas)
    png = b"\x89PNG\r\n\x1a\n"
    for tag, data in ((b"IHDR", struct.pack(">IIBBBBB", W, H, 8, 2, 0, 0, 0)), (b"IDAT", zlib.compress(raw, 9)), (b"IEND", b"")):
        png += struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data))
    os.makedirs(OUT, exist_ok=True)
    with open(os.path.join(OUT, name + ".png"), "wb") as f:
        f.write(png)
    return name


if __name__ == "__main__":
    names = sys.argv[1:] or list(SKINS)
    with Pool() as pool:
        for n in pool.imap_unordered(render, names):
            print("ok", n)
