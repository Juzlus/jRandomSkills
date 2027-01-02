# draws the particle textures as white-on-transparent PNG files (the particles tint them), needs numpy and Pillow
import math

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

EDGE = .92
RNG = np.random.default_rng()


def grid(size):
    a = (np.arange(size) + .5) / size * 2 - 1
    x, y = np.meshgrid(a, -a)
    return x, y, np.hypot(x, y), np.arctan2(y, x)


def step(v, lo, hi):
    t = np.clip((v - lo) / (hi - lo), 0, 1)
    return t * t * (3 - 2 * t)


def line(d, half, soft):
    return 1 - step(np.abs(d), half, half + soft)


def glow(d, width):
    return np.exp(-(d / width) ** 2)


def noise(size, cells, octaves=4, wrap=False):
    out = np.zeros((size, size))
    amp = 1.0
    total = 0
    for _ in range(octaves):
        n = RNG.random((cells + 1, cells + 1))
        img = Image.fromarray((n * 255).astype(np.uint8)).resize((size, size), Image.BICUBIC)
        out += np.asarray(img) / 255 * amp
        total += amp
        amp *= .5
        cells *= 2
    return out / total


def voronoi(x, y, count, spread=1.0):
    pts = RNG.uniform(-spread, spread, (count, 2))
    first = np.full(x.shape, 9.0)
    second = np.full(x.shape, 9.0)
    for px, py in pts:
        d = np.hypot(x - px, y - py)
        second = np.where(d < first, first, np.minimum(second, d))
        first = np.minimum(first, d)
    return first, second - first


def segment(x, y, ax, ay, bx, by):
    dx, dy = bx - ax, by - ay
    t = np.clip(((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy), 0, 1)
    return np.hypot(x - ax - t * dx, y - ay - t * dy)


def zone(s):
    x, y, r, a = grid(s)
    inside = 1 - step(r, EDGE - .012, EDGE)
    fill = (.30 + .34 * step(r, .25, EDGE)) * inside
    rim = line(r - EDGE, .012, .008)
    band = line(r - (EDGE - .085), .032, .006) * (np.mod(a / (2 * math.pi) * 48 + r * 6, 1) < .5)
    return np.maximum(np.maximum(fill, rim), band * .85)


def reticle(s):
    x, y, r, a = grid(s)
    quarter = np.abs(np.mod(a + math.pi / 4, math.pi / 2) - math.pi / 4)
    arc = line(r - EDGE, .014, .008) * (quarter < .52)
    ticks = line(np.minimum(np.abs(x), np.abs(y)), .010, .006) * (r > EDGE - .2) * (r < EDGE)
    inner = line(r - .30, .008, .006) * .8
    dot = 1 - step(r, .035, .045)
    fill = .10 * (1 - step(r, EDGE - .012, EDGE))
    return np.maximum.reduce([arc, ticks, inner, dot, fill])


def cross(s):
    x, y, r, a = grid(s)
    u, v = (x + y) / math.sqrt(2), (x - y) / math.sqrt(2)
    wear = noise(s, 10, 5)
    out = np.zeros_like(x)
    for along, across in ((u, v), (v, u)):
        ragged = .115 + (wear - .5) * .05
        limit = .78 + (wear - .5) * .1
        bar = (1 - step(np.abs(across), ragged, ragged + .012)) * (1 - step(np.abs(along), limit, limit + .02))
        out = np.maximum(out, bar)
    return out * (.62 + .38 * step(wear, .36, .46))


def ring(s):
    x, y, r, a = grid(s)
    return np.maximum(line(r - EDGE, .010, .010), .55 * glow(r - EDGE, .035)) * (r < 1)


def fill(s):
    x, y, r, a = grid(s)
    body = (.30 + .20 * step(r, .15, EDGE)) * (1 - step(r, EDGE - .012, EDGE))
    return np.maximum(body, np.maximum(line(r - EDGE, .012, .008), .55 * glow(r - EDGE, .03)) * (r < 1))


def swirl(s):
    x, y, r, a = grid(s)
    n = noise(s, 9, 4)
    arms = np.zeros_like(r)
    for count, twist, power, gain in ((3, 5.2, 3.0, 1.0), (7, 7.5, 5.0, .55)):
        phase = count * a + twist * np.log(np.maximum(r, .02)) * count / 2 + n * 2.2
        arms += gain * ((np.cos(phase) + 1) / 2) ** power
    falloff = step(r, .07, .22) * (1 - step(r, .55, .985))
    core = glow(r - .15, .07) * .6
    return np.clip(arms * falloff * (.55 + .9 * n) + core, 0, 1)


def hole(s):
    x, y, r, a = grid(s)
    n = noise(s, 14, 4)
    shadow = 1 - step(r, .335, .36)
    photon = glow(r - .385, .022)
    lens = glow(r - .47, .085) * (.55 + .45 * n) * (.75 + .25 * np.sin(a))
    ry = y * 5.2 + x * .35
    rr = np.hypot(x, ry)
    disc = np.exp(-((rr - .66) / .20) ** 2) * (.55 + .7 * n) * (1 - step(np.abs(x), .72, .98))
    front = 1 - step(ry, -.04, .10)
    light = np.clip(np.maximum(photon, lens) + disc, 0, 1.6) * (1 - shadow) + disc * front * shadow
    alpha = np.clip(shadow + light, 0, 1)
    heat = np.clip(light, 0, 1.6)[..., None]
    base = np.array([.60, .25, 1.0])
    white = np.array([1.0, .93, 1.0])
    mix = np.clip(heat - .45, 0, 1)
    rgb = np.clip(base * np.minimum(heat, 1) * (1 - mix) + white * mix + base * mix * .3, 0, 1)
    rgb = np.where((heat < .02), 0, rgb)
    return rgb, alpha


def frost(s):
    x, y, r, a = grid(s)
    n = noise(s, 7, 5)
    wx, wy = x + (n - .5) * .22, y + (noise(s, 7, 5) - .5) * .22
    _, e1 = voronoi(wx, wy, 60)
    _, e2 = voronoi(wx, wy, 260)
    veins = np.maximum(np.exp(-e1 / .012), .6 * np.exp(-e2 / .008))
    limit = EDGE - .10 * noise(s, 26, 3) - .02
    inside = 1 - step(r, limit, limit + .03)
    rimfrost = step(r, .45, EDGE) * (.35 + .65 * n)
    speck = (RNG.random(x.shape) > .985) * step(n, .45, .7)
    body = .16 + .48 * rimfrost + .55 * veins * (.35 + .65 * step(r, .1, .8)) + .4 * speck
    edge = glow(r - limit, .022) * .8
    return np.clip(np.maximum(body * inside, edge), 0, 1)


def hexes(s):
    x, y, r, a = grid(s)
    k = 9.0
    qx, qy = x * k, y * k
    sx, sy = 1.0, math.sqrt(3)
    ax, ay = np.mod(qx, sx) - sx / 2, np.mod(qy, sy) - sy / 2
    bx, by = np.mod(qx - sx / 2, sx) - sx / 2, np.mod(qy - sy / 2, sy) - sy / 2
    pick = np.hypot(ax, ay) < np.hypot(bx, by)
    gx, gy = np.where(pick, ax, bx), np.where(pick, ay, by)
    d = np.maximum(np.abs(gx), np.abs(gx) * .5 + np.abs(gy) * math.sqrt(3) / 2)
    cx, cy = (qx - gx) / k, (qy - gy) / k
    cr = np.hypot(cx, cy)
    seed = np.mod(np.sin(np.round(cx * k * 2) * 12.9898 + np.round(cy * k * 2) * 78.233) * 43758.5453, 1)
    keep = (cr < EDGE - .055)
    border = step(d, .40, .44) * (1 - step(d, .455, .475))
    plate = (d < .42) * (.05 + .30 * (seed > .72)) * step(cr, .15, .85)
    cells = keep * np.maximum.reduce([np.full_like(r, .2), border * (.12 + .75 * step(cr, .25, .85)), plate])
    rim = np.maximum(line(r - EDGE, .013, .008), .5 * glow(r - EDGE, .03) * (r < 1))
    return np.clip(np.maximum(cells, rim), 0, 1)


def arcs(s):
    x, y, r, a = grid(s)
    out = np.zeros_like(r)
    for k in range(3):
        n = RNG.normal(size=96)
        path = np.zeros_like(n)
        for w, g in ((1, .012), (3, .010), (8, .010)):
            path += g * np.convolve(np.tile(n, 3), np.ones(w) / math.sqrt(w), 'same')[96:192]
            n = RNG.normal(size=96)
        wobble = np.interp((a + math.pi) / (2 * math.pi) * 96, np.arange(97), np.append(path, path[0]))
        d = r - (EDGE - .035 - k * .018) - wobble
        on = np.interp((a + math.pi) / (2 * math.pi) * 14, np.arange(15), np.tile(RNG.random(14), 2)[:15]) > (.12 + k * .16)
        out = np.maximum(out, on * np.maximum(line(d, .005, .006), .45 * glow(d, .028)))
    for k in range(9):
        ang = k / 9 * 2 * math.pi + RNG.uniform(-.2, .2)
        px, py = math.cos(ang) * (EDGE - .04), math.sin(ang) * (EDGE - .04)
        length = RNG.uniform(.16, .42)
        for j in range(6):
            ang += RNG.uniform(-.55, .55)
            qx, qy = px - math.cos(ang) * length / 6, py - math.sin(ang) * length / 6
            d = segment(x, y, px, py, qx, qy)
            f = 1 - j / 7
            out = np.maximum(out, f * np.maximum(line(d, .003, .005), .3 * glow(d, .018)))
            px, py = qx, qy
    return out * (r < .995)


def scorch(s):
    x, y, r, a = grid(s)
    n = noise(s, 8, 5)
    wx, wy = x + (n - .5) * .16, y + (noise(s, 8, 5) - .5) * .16
    _, e = voronoi(wx, wy, 90)
    limit = EDGE - .07 * noise(s, 18, 3)
    inside = 1 - step(r, limit - .02, limit)
    cracks = np.maximum(np.exp(-e / .010), .55 * np.exp(-e / .035))
    rgb_heat = np.clip(cracks * (1.05 - .55 * r) + glow(r - limit, .03) * .9, 0, 1)
    char = (.42 + .30 * n) * inside * (1 - .4 * r)
    alpha = np.clip(np.maximum(char, rgb_heat * np.maximum(inside, glow(r - limit, .03))), 0, 1)
    h = rgb_heat[..., None]
    rgb = np.clip(np.array([1.0, .30, .05]) * h * 1.25 + np.array([.0, .55, .25]) * np.clip(h - .55, 0, 1), 0, 1) + np.array([.05, .03, .02])
    return np.clip(rgb, 0, 1), alpha


def chevron(s):
    x, y, r, a = grid(s)
    out = np.zeros_like(x)
    for off, g in ((.34, 1.0), (-.06, .6), (-.46, .28)):
        d = np.abs(y - off + np.abs(x) * .75)
        out = np.maximum(out, g * (1 - step(d, .085, .105)) * (1 - step(np.abs(x), .56, .60)))
    return out


def dot(s):
    x, y, r, a = grid(s)
    return np.clip(np.exp(-(r / .34) ** 2) - .0003, 0, 1) * (r < 1)


def flake(s):
    x, y, r, a = grid(s)
    out = np.zeros_like(x)
    for k in range(6):
        t = k * math.pi / 3
        cx, cy = math.cos(t), math.sin(t)
        out = np.maximum(out, line(segment(x, y, 0, 0, cx * .86, cy * .86), .030, .03))
        for f, l in ((.40, .24), (.64, .17)):
            for sgn in (-1, 1):
                b = t + sgn * math.pi / 3
                out = np.maximum(out, line(segment(x, y, cx * f, cy * f, cx * f + math.cos(b) * l, cy * f + math.sin(b) * l), .022, .03))
    return np.maximum(out, .35 * np.exp(-(r / .4) ** 2))


def puff(s):
    x, y, r, a = grid(s)
    n = noise(s, 5, 6)
    return np.clip((1 - step(r + (n - .5) * .9, .25, .92)) * (.35 + .9 * n), 0, 1)


# strands of smoke that run from bottom to top, the top meets the bottom
def trail(s):
    x, y, r, a = grid(s)
    seam = step(y, .4, 1)
    n = noise(s, 4, 5)
    n = n * (1 - seam) + n[::-1] * seam
    out = np.zeros((s, s))
    for shift, sway, turns, width, power in ((0, .16, 1, .15, 1), (.12, .22, 2, .09, .7), (-.14, .20, 3, .07, .55)):
        path = shift + sway * np.sin(y * math.pi * turns + shift * 20) + .06 * np.sin(y * math.pi * (turns + 3))
        out += glow(x - path + (n - .5) * .35, width) * power
    return np.clip(out * (.25 + 1.1 * n) * (1 - step(np.abs(x), .6, .95)), 0, 1)


def wall(s):
    x, y, r, a = grid(s)
    up = (y + 1) / 2
    d = np.abs(np.mod(x * 2 + up * 1.2, 1) - .5)
    light = np.clip((1 - up) ** 2 * (.16 + .5 * line(d, .06, .14)) + glow(up, .04) * .8, 0, 1) * (1 - step(up, .85, 1))
    return np.repeat(light[..., None], 3, 2), np.ones_like(x)


def ice(s):
    x, y, r, a = grid(s)
    up = (y + 1) / 2
    n = noise(s, 6, 5)
    _, e = voronoi(x + n * .2, y, 26)
    t = np.clip(up + (n - .5) * .35, 0, 1)[..., None]
    rgb = np.array([.13, .38, .66]) * (1 - t) + np.array([.80, .94, 1.0]) * t
    return np.clip(rgb + (.35 * np.exp(-e / .02))[..., None], 0, 1), np.ones_like(x)


def bumps(h, strength):
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * strength
    dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * strength
    length = np.sqrt(dx * dx + dy * dy + 1)
    return np.dstack([(-dx / length + 1) / 2, (dy / length + 1) / 2, (1 / length + 1) / 2]), np.ones_like(h)


def lettering(size, text, box, font='arialbd.ttf'):
    img = Image.new('L', (size, size))
    x0, y0, x1, y1 = (round(v * size) for v in box)
    face = ImageFont.truetype(font, 400)
    left, top, right, bottom = face.getbbox(text)
    word = Image.new('L', (right - left, bottom - top))
    ImageDraw.Draw(word).text((-left, -top), text, 255, face)
    img.paste(word.resize((x1 - x0, y1 - y0), Image.LANCZOS), (x0, y0))
    return np.asarray(img) / 255


def rope_height(s):
    x, y, r, a = grid(s)
    u, v = (x + 1) / 2, (y + 1) / 2
    strand = np.mod(u * 3 + v * 2, 1) - .5
    yarn = np.mod(u * 12 - v * 14, 1) - .5
    return np.sqrt(np.clip(1 - (strand * 2) ** 2, 0, 1)) + .16 * np.sqrt(np.clip(1 - (yarn * 2) ** 2, 0, 1)), strand


def rope(s):
    h, strand = rope_height(s)
    fibre = noise(s, 32, 4)
    shade = (.16 + .84 * step(h, .3, 1.08)) * (.74 + .5 * fibre)
    return np.clip(np.array([.68, .575, .43]) * shade[..., None], 0, 1), np.ones_like(h)


def rope_n(s):
    return bumps(rope_height(s)[0], s / 60)


def seam(s):
    x, y, r, a = grid(s)
    lon, lat = x * math.pi, y * math.pi / 2
    p = np.stack([np.cos(lat) * np.cos(lon), np.cos(lat) * np.sin(lon), np.sin(lat)])
    count, tilt = 432, .44
    t = np.arange(count) / count * 4 * math.pi
    w = math.pi / 2 - (math.pi / 2 - tilt) * np.cos(t)
    q = np.stack([np.sin(w) * np.cos(t / 2 + tilt * np.sin(2 * t)), np.sin(w) * np.sin(t / 2 + tilt * np.sin(2 * t)), np.cos(w)])
    best, near = np.full(x.shape, -2.0), np.zeros(x.shape, int)
    for i in range(count):
        dot = q[0, i] * p[0] + q[1, i] * p[1] + q[2, i] * p[2]
        near = np.where(dot > best, i, near)
        best = np.maximum(best, dot)
    along = np.roll(q, -1, 1) - np.roll(q, 1, 1)
    along /= np.linalg.norm(along, axis=0)
    away = p - q[:, near]
    run = near + (away * along[:, near]).sum(0) / (4 * math.pi / count)
    return np.arccos(np.clip(best, -1, 1)), run


def ball(s):
    d, run = seam(s)
    thread = (d > .022) * (d < .105) * (np.abs(np.mod(run / 4 - d * 5, 1) - .5) < .22)
    leather = .86 + .24 * noise(s, 40, 3)
    rgb = np.array([.16, .52, .17]) * leather[..., None]
    rgb = rgb * (1 - .55 * (1 - step(d, .004, .016)))[..., None]
    return np.clip(np.where(thread[..., None], np.array([.93, .90, .80]), rgb), 0, 1), np.ones_like(d)


def ball_n(s):
    d, run = seam(s)
    thread = (d > .022) * (d < .105) * (np.abs(np.mod(run / 4 - d * 5, 1) - .5) < .22)
    return bumps(.9 * step(d, 0, .022) + .8 * thread + .16 * noise(s, 90, 2), s / 400)


def barrel_wear(s):
    x, y, r, a = grid(s)
    return step(noise(s, 9, 6, True), .60, .66)


def barrel(s):
    x, y, r, a = grid(s)
    u, v = (x + 1) / 2, (y + 1) / 2
    wear = barrel_wear(s)
    grime = noise(s, 6, 5)
    rgb = np.ones((s, s, 3)) * np.array([.60, .055, .035])
    stripes = np.mod(u * 16 + v * 5.5, 1) < .5
    band = (np.abs(v - .5) < .115)
    rgb = np.where(band[..., None], np.where(stripes[..., None], np.array([.86, .60, .05]), np.array([.05, .05, .055])), rgb)
    for k in range(2):
        cx = .25 + k * .5
        dx, dy = np.abs(u - cx) * 2.05, np.abs(v - .5)
        plate = dx + dy
        rgb = np.where((plate < .215)[..., None], np.array([.92, .90, .85]), rgb)
        rgb = np.where(((plate < .195))[..., None], np.array([.74, .05, .03]), rgb)
        fx, fy = (u - cx) * 2.05, v - .485
        body = np.hypot(fx / .062, (fy + .012) / .070)
        tongue = np.hypot((fx - .020 * np.sin(fy * 38)) / (.052 * np.clip(1 - (fy - .0) / .125, .02, 1)), np.maximum(-fy, 0) / .06)
        flame = (body < 1) | ((tongue < 1) & (fy > -.02) & (fy < .115))
        core = np.hypot(fx / .028, (fy + .030) / .040) < 1
        rgb = np.where((flame & ~core)[..., None], np.array([.95, .93, .88]), rgb)
        rgb = np.where(((np.abs(fy + .098) < .008) & (np.abs(fx) < .062))[..., None], np.array([.95, .93, .88]), rgb)
    rust = np.array([.25, .13, .075]) * (.6 + .8 * noise(s, 40, 3))[..., None]
    ribs = np.minimum(np.abs(v - .335), np.minimum(np.abs(v - .665), np.minimum(v, 1 - v) + .004))
    worn = np.clip(wear + .75 * (1 - step(ribs + (grime - .5) * .035, .004, .016)), 0, 1)[..., None]
    rgb = rgb * (1 - worn) + rust * worn
    return np.clip(rgb * (.62 + .55 * grime)[..., None], 0, 1), np.ones_like(x)


def barrel_n(s):
    return bumps(1 - .8 * barrel_wear(s) + .10 * noise(s, 60, 3), s / 700)


def steel(s):
    x, y, r, a = grid(s)
    n = noise(s, 6, 6)
    scratch = np.asarray(Image.fromarray((RNG.random((s // 3, 10)) * 255).astype(np.uint8)).resize((s, s), Image.BICUBIC)) / 255
    return np.clip(np.array([.50, .51, .53]) * (.55 + .55 * n + .25 * (scratch - .5))[..., None], 0, 1), np.ones_like(x)


def fur(s):
    x, y, r, a = grid(s)
    hair = np.asarray(Image.fromarray((RNG.random((14, s // 5)) * 255).astype(np.uint8)).resize((s, s), Image.BICUBIC)) / 255
    return np.clip(np.array([.90, .88, .86]) * (.70 + .32 * hair + .12 * (noise(s, 5, 4) - .5))[..., None], 0, 1), np.ones_like(x)


def shell(s):
    x, y, r, a = grid(s)
    z = np.sqrt(np.clip(1 - (r / EDGE) ** 2, 0, 1))
    bend = np.arcsin(np.clip(r / EDGE, 0, 1)) / np.maximum(r, 1e-4)
    k = 3.4
    qx, qy = x * bend * k, y * bend * k
    sx, sy = 1.0, math.sqrt(3)
    ax, ay = np.mod(qx, sx) - sx / 2, np.mod(qy, sy) - sy / 2
    bx, by = np.mod(qx - sx / 2, sx) - sx / 2, np.mod(qy - sy / 2, sy) - sy / 2
    pick = np.hypot(ax, ay) < np.hypot(bx, by)
    gx, gy = np.where(pick, ax, bx), np.where(pick, ay, by)
    d = np.maximum(np.abs(gx), np.abs(gx) * .5 + np.abs(gy) * math.sqrt(3) / 2)
    inside = 1 - step(r, EDGE - .008, EDGE)
    rim = (1 - z) ** 2.2
    lines = step(d, .43, .485)
    glint = glow(np.hypot(x + .34, y - .42), .20) * .30
    return np.clip(inside * (.05 + .72 * rim + lines * (.10 + .55 * rim) + glint) + .5 * glow(r - EDGE, .02) * (r < 1), 0, 1)


def shard(s):
    x, y, r, a = grid(s)
    d = np.maximum(np.abs(x), np.abs(x) * .5 + np.abs(y) * math.sqrt(3) / 2)
    return np.maximum(.35 * (1 - step(d, .72, .74)), line(d - .68, .045, .03))


def plus(s):
    x, y, r, a = grid(s)
    def arm(p, q, w, l):
        return np.maximum(np.abs(p) - w, np.abs(q) - l)
    d = np.minimum(arm(x, y, .22, .68), arm(y, x, .22, .68))
    return np.maximum(1 - step(d, 0, .035), .38 * np.exp(-np.clip(d, 0, 1) / .10) * (r < 1))


def skull(s):
    x, y, r, a = grid(s)
    dome = np.hypot(x / .62, (y - .16) / .58) < 1
    jaw = (np.abs(x) < .36 - .05 * step(-y, .3, .7)) & (y < -.1) & (y > -.72)
    eyes = np.hypot((np.abs(x) - .26) / .17, (y - .06) / .19) < 1
    nose = (np.abs(x) < .09 * step(-y, .10, .30)) & (y < -.10) & (y > -.30)
    teeth = (np.mod(x * 6 + .5, 1) < .16) & (y < -.44)
    solid = (dome | jaw) & ~eyes & ~nose & ~teeth
    img = Image.fromarray((solid * 255).astype(np.uint8))
    soft = np.asarray(img.filter(ImageFilter.GaussianBlur(s / 16))) / 255
    return np.maximum(solid * .95, soft * .5)


def scrap(s):
    x, y, r, a = grid(s)
    return (1 - step(np.abs(x), .60, .66)) * (1 - step(np.abs(y), .38, .44))


def flame(s):
    x, y, r, a = grid(s)
    n = noise(s, 5, 5)
    up = (y + 1) / 2
    bend = x + (n - .5) * .55 * up
    width = .50 * np.sqrt(np.clip(up / .18, 0, 1)) * np.clip(1 - up, 0, 1) ** .75 + .001
    body = np.exp(-(bend / width) ** 2 * 1.6)
    return np.clip(body * (.45 + 1.0 * n) * step(up, .02, .14) * (1 - step(up, .75, .97)), 0, 1)


def fly(s):
    x, y, r, a = grid(s)
    body = np.hypot(x / .20, y / .42) < 1
    wings = (np.hypot((np.abs(x) - .36) / .34, (y - .12 - np.abs(x) * .4) / .17) < 1) * .45
    return np.maximum(body * 1.0, wings)


def wisp(s):
    x, y, r, a = grid(s)
    n = noise(s, 5, 5)
    head = np.exp(-np.hypot(x / .42, (y - .25) / .42) ** 2 * 1.5)
    tail = np.exp(-(np.abs(x + .16 * np.sin(y * 7)) / (.10 + .22 * step(y, -.9, .3))) ** 2) * step(y, -.95, -.2) * (1 - step(y, -.05, .35))
    eyes = np.hypot((np.abs(x) - .17) / .085, (y - .28) / .13)
    mouth = np.hypot(x / .10, (y - .02) / .13)
    face = step(np.minimum(eyes, mouth), .8, 1.15)
    return np.clip(np.maximum(head, tail * .8) * (.62 + .7 * n) * face, 0, 1)


def phoenix(s):
    x, y, r, a = grid(s)
    x, y = np.abs(x) * 1.22, y * 1.22 + .02
    out = np.maximum(1 - step(np.hypot(x / .105, (y + .08) / .30), .8, 1.1), 1 - step(np.hypot(x / .075, (y - .27) / .10), .8, 1.1))
    out = np.maximum(out, (1 - step(x - .035 * np.clip((y - .33) / .09, 0, 1), 0, .03)) * step(y, .33, .36) * (1 - step(y, .40, .47)))
    for i in range(11):
        t = i / 10
        ax, ay = .06 + .56 * t, .06 + .40 * math.sin(t * 2.0)
        way, length = math.radians(-78 + 118 * t ** 1.25), .34 + .20 * math.sin(t * 2.6)
        bx, by = ax + math.cos(way) * length, ay + math.sin(way) * length
        run = np.clip(((x - ax) * (bx - ax) + (y - ay) * (by - ay)) / length ** 2, 0, 1)
        d = segment(x, y, ax, ay, bx, by)
        out = np.maximum(out, (1 - step(d - .052 * (1 - run) ** .6, 0, .022)) * (1 - .55 * run))
    for lean, length in ((0, .58), (.16, .50), (.34, .38)):
        run = np.clip((-.30 - y) / length, 0, 1)
        d = np.abs(x - lean * run ** 1.4 - .02 * np.sin(run * 9))
        out = np.maximum(out, (1 - step(d - .050 * (1 - run) ** .7, 0, .025)) * (y < -.28) * (y > -.30 - length) * (1 - .6 * run))
    soft = np.asarray(Image.fromarray((np.clip(out, 0, 1) * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(s / 28))) / 255
    return np.maximum(out * .95, soft * .55) * (1 - step(r, .93, .99))


def heart(s):
    x, y, r, a = grid(s)
    px, py = x * 1.38, y * 1.38 + .16
    d = (px ** 2 + py ** 2 - .62) ** 3 - px ** 2 * np.sign(py) * np.abs(py) ** 3 * 1.35
    solid = d < 0
    soft = np.asarray(Image.fromarray((solid * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(s / 18))) / 255
    core = np.asarray(Image.fromarray((solid * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(s / 30))) / 255
    return np.clip(np.maximum(solid * (1 - .55 * step(core, .80, 1.0)), soft * .45), 0, 1) * (1 - step(r, .93, .99))


def bolt(s):
    x, y, r, a = grid(s)
    out = np.zeros_like(x)
    def crack(ax, ay, way, length, wide):
        nonlocal out
        for i in range(7):
            turn = way + RNG.uniform(-.85, .85)
            bx, by = ax + math.cos(turn) * length / 7, ay + math.sin(turn) * length / 7
            d = segment(x, y, ax, ay, bx, by)
            out = np.maximum(out, np.maximum(1 - step(d, wide, wide + .012), .5 * glow(d, wide * 5)))
            if wide > .012 and RNG.random() < .45:
                crack(bx, by, turn + RNG.choice([-.8, .8]), length * .4, .008)
            ax, ay = bx, by
    crack(-.78, 0, 0, 1.75, .018)
    return out * (1 - step(np.maximum(np.abs(x), np.abs(y)), .85, .98))


def bubble(s):
    x, y, r, a = grid(s)
    rim = np.maximum(line(r - .80, .045, .05), .45 * glow(r - .80, .10)) * (r < .97)
    shine = np.exp(-(((x + .34) / .20) ** 2 + ((y - .36) / .15) ** 2) * 1.4)
    return np.maximum(np.maximum(rim, shine), (.16 + .22 * step(r, .2, .8)) * (r < .80))


# one sheet for the money: note on top, page edges in the middle, paper band at the bottom
def bill(s):
    paper, ink = (196, 214, 172), (36, 82, 50)
    img = Image.new('RGB', (s, s), paper)
    d = ImageDraw.Draw(img)
    h = int(s * .47)
    font = lambda px: ImageFont.truetype('georgiab.ttf', int(px))
    for k, (gap, wide) in enumerate(((.018, .012), (.042, .005))):
        d.rectangle([s * gap, s * gap, s - s * gap, h - s * gap], outline=ink, width=max(1, int(s * wide)))
    for k in range(14):
        d.arc([s * (.30 - k * .012), h * (.5 - .34 - k * .012), s * (.70 + k * .012), h * (.5 + .34 + k * .012)], 0, 360, fill=(150, 182, 134), width=1)
    d.ellipse([s * .37, h * .13, s * .63, h * .87], fill=(222, 232, 200), outline=ink, width=int(s * .008))
    d.text((s * .5, h * .5), '$', font=font(h * .66), fill=ink, anchor='mm')
    for x, y in ((.12, .24), (.88, .24), (.12, .76), (.88, .76)):
        d.text((s * x, h * y), '100', font=font(h * .20), fill=ink, anchor='mm')
    for x in (.235, .765):
        d.text((s * x, h * .5), '$', font=font(h * .26), fill=(84, 128, 88), anchor='mm')
    rgb = np.asarray(img) / 255.0
    rgb[:h] *= (.93 + .10 * noise(s, 40, 3))[:h, :, None]
    x, y, r, a = grid(s)
    pages = np.repeat(RNG.random((s, 1)), s, 1) * .75 + noise(s, 24, 4) * .25
    edges = np.array([.80, .84, .70]) * (.52 + .52 * pages)[..., None]
    band = np.array([.90, .72, .30]) * (.92 + .10 * noise(s, 30, 3))[..., None]
    rgb[h:int(s * .8)] = edges[h:int(s * .8)]
    rgb[int(s * .8):] = band[int(s * .8):]
    return np.clip(rgb, 0, 1), np.ones((s, s))


TEXTURES = {
    'zone': (zone, 512), 'reticle': (reticle, 512), 'cross': (cross, 512), 'ring': (ring, 512), 'fill': (fill, 512), 'swirl': (swirl, 512),
    'hole': (hole, 512), 'frost': (frost, 512), 'hexes': (hexes, 1024), 'arcs': (arcs, 512), 'scorch': (scorch, 512),
    'chevron': (chevron, 128), 'dot': (dot, 64), 'flake': (flake, 128),
    'puff': (puff, 256), 'trail': (trail, 256), 'wall': (wall, 256), 'ice': (ice, 256),
    'rope': (rope, 256), 'rope_n': (rope_n, 256), 'ball': (ball, 512), 'ball_n': (ball_n, 512), 'barrel': (barrel, 1024), 'barrel_n': (barrel_n, 512),
    'bill': (bill, 256), 'steel': (steel, 256), 'fur': (fur, 256),
    'shell': (shell, 512), 'shard': (shard, 64), 'plus': (plus, 128), 'skull': (skull, 128), 'scrap': (scrap, 32), 'flame': (flame, 256), 'fly': (fly, 32), 'wisp': (wisp, 256), 'phoenix': (phoenix, 512), 'heart': (heart, 256), 'bolt': (bolt, 256), 'bubble': (bubble, 128),
}


def draw(name):
    global RNG
    RNG = np.random.default_rng(sum(map(ord, name)))
    fn, size = TEXTURES[name]
    out = fn(size * 2)
    rgb, alpha = out if isinstance(out, tuple) else (np.ones((size * 2, size * 2, 3)), out)
    data = np.dstack([rgb, np.clip(alpha, 0, 1)])
    data = data.reshape(size, 2, size, 2, 4).mean(axis=(1, 3))
    return Image.fromarray((data * 255 + .5).astype(np.uint8), 'RGBA')
