import json
import math
import os

from shapely import affinity as af
from shapely.geometry import LineString, Point, box
from shapely.geometry import Polygon as Shape
from shapely.geometry.polygon import orient
from shapely.ops import unary_union

W = 2


def Polygon(p):
    return Shape(p).buffer(0)


def U(*g):
    return unary_union(g)


def line(*p, w=W, cap=1):
    return LineString([(p[i], p[i + 1]) for i in range(0, len(p), 2)]).buffer(w / 2, cap_style=cap, join_style=1, quad_segs=4)


def poly(*p, r=0):
    g = Polygon([(p[i], p[i + 1]) for i in range(0, len(p), 2)])
    return g.buffer(-r).buffer(r, quad_segs=4) if r else g


def dot(x, y, r):
    return Point(x, y).buffer(r, quad_segs=8)


def ring(x, y, r, w=W):
    return dot(x, y, r + w / 2) - dot(x, y, r - w / 2)


def pts(x, y, r, a, b, n=20, ry=None):
    ry = r if ry is None else ry
    return [(x + r * math.cos(math.radians(a + (b - a) * i / n)), y + ry * math.sin(math.radians(a + (b - a) * i / n))) for i in range(n + 1)]


def arc(x, y, r, a, b, w=W, ry=None):
    return LineString(pts(x, y, r, a, b, ry=ry)).buffer(w / 2, quad_segs=4)


def rect(x, y, w, h, r=0):
    return box(x + r, y + r, x + w - r, y + h - r).buffer(r, quad_segs=4) if r else box(x, y, x + w, y + h)


def ell(x, y, rx, ry):
    return af.scale(dot(x, y, 1), rx, ry, origin=(x, y))


def T(g, s=1, x=0, y=0, rot=0, flip=False):
    g = af.scale(g, -s if flip else s, s, origin=(12, 12))
    return af.translate(af.rotate(g, rot, origin=(12, 12)), x, y)


def cut(base, badge, m=1.3):
    return U(base - badge.buffer(m, quad_segs=4), badge)


def arrow(x1, y1, x2, y2, h=3.6, w=W):
    a = math.atan2(y2 - y1, x2 - x1)
    left = (x2 - h * math.cos(a - 0.75), y2 - h * math.sin(a - 0.75))
    right = (x2 - h * math.cos(a + 0.75), y2 - h * math.sin(a + 0.75))
    return U(line(x1, y1, x2, y2, w=w), line(*left, x2, y2, *right, w=w))


def star(x, y, R, r, n=5, a=-90):
    p = []
    for i in range(n * 2):
        t = math.radians(a + 180 * i / n)
        q = R if i % 2 == 0 else r
        p += [x + q * math.cos(t), y + q * math.sin(t)]
    return poly(*p)


def ban(g, m=1.2):
    slash = line(4, 4, 20, 20, w=2.2)
    return U(g - slash.buffer(m), slash)


def nope(g):
    slash = line(5.2, 5.2, 18.8, 18.8, w=2)
    return U(T(g, 0.62) - slash.buffer(1.1), slash, ring(12, 12, 9.8, 2))


PLUS = U(rect(10, 4, 4, 16, 0.6), rect(4, 10, 16, 4, 0.6))
CROSS = U(line(6, 6, 18, 18, w=3), line(18, 6, 6, 18, w=3))
MINUS = rect(4, 10, 16, 4, 0.6)
BOLT = poly(14, 1.5, 4.5, 13.5, 11, 13.5, 9, 22.5, 19.5, 9.5, 12.7, 9.5)
HEART = Polygon([(12 + 0.6 * 16 * math.sin(t) ** 3, 11.2 - 0.62 * (13 * math.cos(t) - 5 * math.cos(2 * t) - 2 * math.cos(3 * t) - math.cos(4 * t))) for t in [i * math.pi / 24 for i in range(48)]]).buffer(0)
SHIELD = Polygon([(12, 2), (20.5, 5), (20.5, 12)] + pts(12, 12, 8.5, 0, 90, 8, 10.2)[1:] + pts(12, 12, 8.5, 90, 180, 8, 10.2)[1:] + [(3.5, 5)])
SHIELD_O = SHIELD - SHIELD.buffer(-2)
SKULL = U(ell(12, 10, 9, 8), rect(7.5, 14, 9, 7, 1)) - U(ell(8.3, 11, 2.3, 2.5), ell(15.7, 11, 2.3, 2.5), poly(12, 13, 10.7, 15.8, 13.3, 15.8), line(10.4, 18.5, 10.4, 22, w=1), line(13.6, 18.5, 13.6, 22, w=1))
HEAD = dot(12, 6.5, 4.3)
BODY = Polygon(pts(12, 21.5, 8.2, 180, 360, 20, 9))
MAN = U(HEAD, BODY)
WALK = U(dot(13.5, 3.8, 2.4), line(12.6, 8, 11, 14, w=3.2), line(11, 14, 14.4, 17, 13.8, 21.6, w=2.3), line(11, 14, 9, 18, 5.6, 21, w=2.3), line(12.4, 8.4, 16, 11.2, 19, 10.4, w=2), line(12, 8.2, 8, 9.6, 6.6, 13, w=2))
STAND = U(dot(12, 3.8, 2.6), rect(8.4, 7.4, 7.2, 8, 1.6), line(10.2, 14, 10.2, 21, w=2.6), line(13.8, 14, 13.8, 21, w=2.6), line(7.4, 8.8, 6.6, 14.6, w=2), line(16.6, 8.8, 17.4, 14.6, w=2))
EYE_L = dot(12, 19.5, 12.5).intersection(dot(12, 4.5, 12.5))
EYE = EYE_L - ring(12, 12, 3.6, 1.6)
CROSSHAIR = U(ring(12, 12, 6.8), line(12, 1.5, 12, 7), line(12, 17, 12, 22.5), line(1.5, 12, 7, 12), line(17, 12, 22.5, 12))
AIM = U(CROSSHAIR, dot(12, 12, 1.5))
PISTOL = U(rect(2, 6, 19, 5.4, 0.8), poly(12.5, 10.5, 18.6, 10.5, 21, 20, 15.2, 20), line(8.4, 11, 9.4, 14.6, 13.4, 14.6, w=1.6)) - rect(4, 7.8, 8, 1.1)
RIFLE = U(rect(1, 9, 6, 1.8), rect(5.5, 8, 11, 4.4, 0.5), poly(16, 8.4, 23, 9, 23, 14, 20.5, 14, 16, 11.8), poly(9, 12, 12, 12, 10.6, 18.4, 7.4, 17.6), poly(13.6, 12, 16, 12, 17, 16.4, 14.6, 16.4), rect(8, 5.6, 5.5, 1.5), rect(9.8, 6.4, 1.6, 2))
SNIPER = U(rect(0.5, 11, 9, 1.5), rect(8, 10, 8, 3.4, 0.4), poly(15.5, 10.4, 23.5, 11, 23.5, 16, 21, 16, 15.5, 13.2), rect(8.6, 6.4, 7.4, 2.4, 1), rect(11.4, 8, 1.6, 2.6), poly(12.8, 13, 15, 13, 16, 17, 13.8, 17), line(4.4, 12, 3, 17, w=1.2), line(4.4, 12, 6, 17, w=1.2))
PISTOL, RIFLE, SNIPER = T(PISTOL, flip=True), T(RIFLE, flip=True), T(SNIPER, flip=True)
KNIFE = T(U(poly(1.5, 9.4, 14, 9.4, 14, 14.6, 6, 14.6), rect(13.6, 7.8, 1.8, 8.4, 0.4), rect(15.8, 9.8, 7, 4.4, 1.2)), 1, 0, 0, 45)
BULLET = U(Polygon([(8, 10)] + pts(12, 10, 4, 180, 360, 14, 8) + [(16, 10)]), rect(8, 11.2, 8, 7.4), rect(7, 19.6, 10, 2.4, 0.4))
AMMO = T(BULLET, 0.62)
AMMO3 = U(T(BULLET, 0.72, -7), T(BULLET, 0.72), T(BULLET, 0.72, 7))
HE = U(ell(11, 15, 7, 7.4), rect(8.4, 3.4, 5.6, 4.6, 0.6), line(13.4, 4.6, 18, 6, 19.2, 12, w=1.8), ring(6, 5.4, 1.9, 1.2)) - U(line(4, 13, 18, 13, w=1), line(4, 17.2, 18, 17.2, w=1), line(11, 8, 11, 23, w=1))
CAN = U(rect(7.4, 7.6, 9.2, 14.8, 1.4), rect(9.4, 3, 5.2, 4, 0.5), line(14, 4, 18.2, 5.4, 18.6, 10.4, w=1.7))
DECOY = CAN - U(rect(6, 11, 12, 1.2), rect(6, 17.6, 12, 1.2))
FLASHB = CAN - U(dot(12, 11.6, 1.1), dot(12, 15, 1.1), dot(12, 18.4, 1.1))
SMOKE = CAN - rect(6, 11, 12, 3)
CLOUD = U(dot(7, 14.6, 4.6), dot(12, 9.6, 5.8), dot(17.4, 14, 4.8), rect(7, 13, 10.5, 6.2, 2))
FLAME = Polygon([(12.6, 1.5), (13.6, 6), (17.6, 10), (19.2, 14.6), (17.8, 19.2), (14.4, 22), (9.8, 22), (6.2, 19.2), (4.8, 14.6), (6.4, 10.4), (8.2, 8.4), (8.8, 11.4), (10.4, 12.2), (10, 7)]).buffer(-0.5).buffer(0.9)
FLAME_O = FLAME - T(FLAME, 0.48, 0.2, 4.4)
MOLLY = U(T(FLAME, 0.42, 0, -8), rect(10.2, 8, 3.6, 4), rect(7.4, 11, 9.2, 11.4, 1.8)) - rect(7.4, 14.4, 9.2, 3.6)
C4 = U(rect(2.5, 6, 19, 14, 1.4), line(6, 6, 6, 2.8, 12, 2.8, 12, 6, w=1.4)) - U(rect(5, 8.6, 8, 3.6), *[dot(x, y, 0.8) for x in (6, 9, 12) for y in (14.6, 17.4)], rect(15.4, 8.6, 3.8, 8.8))
BOMB = U(dot(11, 14.4, 7.8), rect(13.4, 4.4, 4.6, 4.6), line(16.4, 5, 18.6, 2.4, 21.4, 3, w=1.5)) - arc(11, 14.4, 5, 180, 260, 1.4)
COIN = U(dot(12, 12, 10)) - U(arc(12, 9.6, 2.6, 20, -270 + 0, 1.8), arc(12, 14.4, 2.6, -90, 200 - 0, 1.8), line(12, 4.4, 12, 7, w=1.6), line(12, 17, 12, 19.6, w=1.6))
DOLLAR = U(LineString(pts(12, 8.6, 3.6, -20, -270) + pts(12, 15.4, 3.6, -90, 160)).buffer(1.2), line(12, 2.6, 12, 21.4, w=1.8))
COINS = U(*[ell(12, y, 8, 2.6) - T(ell(12, y, 8, 2.6), 1, 0, -1.4) for y in (20, 16.8, 13.6)], ell(12, 8.4, 8, 3.4))
CLOCK = U(ring(12, 13, 8.4), line(12, 8.4, 12, 13, 15.4, 15, w=1.8), rect(9.6, 1.4, 4.8, 2), rect(11.2, 2.6, 1.6, 2.4))
SPEAK = U(poly(2, 9, 6.4, 9, 12, 4, 12, 20, 6.4, 15, 2, 15))
SOUND = U(SPEAK, arc(12, 12, 4.4, -45, 45), arc(12, 12, 8.6, -45, 45))
SHOE = U(poly(3, 4, 10.4, 4, 11, 11, 20, 14, 21.8, 18, 3, 18, r=0.6), rect(3, 19, 18.8, 2.4, 0.6))
WING = Polygon([(2, 5), (21, 3.6), (18.6, 8.4), (20, 9), (16.4, 13), (17, 14), (12, 17.6), (7, 18), (4.6, 14), (3.4, 9)])
MAG = U(ring(10, 10, 6.6, 2.2), line(15, 15, 21, 21, w=3.2))
RADAR = U(ring(12, 12, 9.6, 1.6), ring(12, 12, 4.8, 1.2), Polygon([(12, 12)] + pts(12, 12, 9.4, -80, -30, 10)), dot(16.6, 14.4, 1.4), dot(7.4, 8.6, 1.4))
GHOST = Polygon([(4.5, 21.5), (4.5, 10)] + pts(12, 9.5, 7.5, 180, 360, 16) + [(19.5, 21.5), (17, 19), (14.5, 21.5), (12, 19), (9.5, 21.5), (7, 19)]) - U(ell(9.2, 10, 1.5, 2), ell(14.8, 10, 1.5, 2))
BIRD = U(ell(11, 14, 7, 5.6), dot(16.4, 7.6, 3.6), poly(12.4, 9, 19.6, 9, 17.8, 14.6, 12, 14), poly(19.4, 6.6, 23, 8, 19.4, 9.4), poly(1.6, 7.4, 7, 11, 5, 16.4), rect(9, 18.6, 1.6, 4), rect(12.8, 18.6, 1.6, 4), dot(15.4, 3.6, 1.2), dot(17.4, 3.4, 1.2)) - dot(17.2, 7, 0.8)
DOORARC = arc(12, 12, 8.4, -60, 210)
UNDO = U(arc(12.5, 12.5, 8, -150, 120), T(poly(2, 3.4, 2, 11.4, 9.6, 9.6)))
CYCLE = U(arc(12, 12, 8, 200, 330), arc(12, 12, 8, 20, 150), poly(16.4, 9.4, 22.2, 9.4, 21, 3.8), poly(7.6, 14.6, 1.8, 14.6, 3, 20.2))
SWAP = U(arrow(3, 8, 21, 8, 4.2, 2.2), arrow(21, 16, 3, 16, 4.2, 2.2))
PIN = Polygon(pts(12, 9.4, 7.4, 150, 390, 20) + [(12, 22.5)]) - dot(12, 9.4, 2.9)
LOCK = U(rect(4.6, 10.4, 14.8, 11, 1.4), arc(12, 10, 4.6, 180, 360, 2.2)) - U(dot(12, 15, 1.6), rect(11.3, 15, 1.4, 3.6))
CROWN = poly(2.5, 6, 7.4, 11, 12, 3.4, 16.6, 11, 21.5, 6, 19.6, 19.6, 4.4, 19.6)
MASK = Polygon([(3, 5.6), (12, 7.6), (21, 5.6), (20.4, 13), (16.8, 18.8), (12, 21.4), (7.2, 18.8), (3.6, 13)]) - U(ell(8.2, 11.4, 2.3, 1.4), ell(15.8, 11.4, 2.3, 1.4), arc(12, 13.4, 3.6, 30, 150, 1.3))
HAT = U(poly(6.6, 14, 8, 4, 16, 4, 17.4, 14, r=0.6), ell(12, 15.6, 10.6, 2.8)) - rect(6, 10.6, 12, 1.4)
BRAIN = U(dot(8.4, 8, 4), dot(15.6, 8, 4), dot(6.2, 13, 3.8), dot(17.8, 13, 3.8), dot(9, 17, 3.8), dot(15, 17, 3.8), rect(8, 7, 8, 11)) - U(line(12, 3, 12, 22, w=1.2), arc(7.4, 11, 2.4, -90, 60, 1.1), arc(16.6, 11, 2.4, 120, 270, 1.1))
FEATHER = Polygon([(20.6, 2.6), (20, 9), (17, 13.4), (11.6, 16), (8, 16), (8, 12.4), (10.4, 7), (14.6, 4)])
CAMERA = U(rect(1.8, 7, 14, 11, 1.6), poly(16.6, 11, 22.4, 7.6, 22.4, 17.4, 16.6, 14))
HAND = U(rect(6, 10.4, 11, 10.6, 3), line(7.4, 11, 7.4, 6, w=2.2), line(10.4, 10, 10.4, 3.8, w=2.2), line(13.4, 10, 13.4, 4.2, w=2.2), line(16.2, 11, 16.2, 6.4, w=2.2), line(7, 16.6, 3.4, 12.6, w=2.4))
FIST = U(rect(4, 8, 15, 10, 2.6), rect(6, 17, 10, 5, 0.8)) - U(line(7.8, 7, 7.8, 12, w=0.9), line(11.4, 7, 11.4, 12, w=0.9), line(15, 7, 15, 12, w=0.9), line(5, 13.6, 13, 13.6, w=0.9))
MAGNET = U(LineString([(5.4, 3), (5.4, 11)] + pts(12, 11.6, 6.6, 180, 0, 20)[1:] + [(18.6, 3)]).buffer(2.4, cap_style=2)) - U(rect(2, 6, 7, 1.3), rect(15, 6, 7, 1.3))
SKULLS = T(SKULL, 0.55)
SPARK = star(12, 12, 10.5, 3.6, 4)
BOOM = star(12, 12, 11, 5.6, 9)
STARS = U(star(12, 12, 10, 4.2))
SNOW = U(*[T(U(line(12, 2, 12, 22, w=1.6), line(9, 4, 12, 7, 15, 4, w=1.4), line(9, 20, 12, 17, 15, 20, w=1.4)), 1, 0, 0, a) for a in (0, 60, 120)])
DROP = Polygon([(12, 1.8), (18.4, 12)] + pts(12, 14.6, 7, -15, 195, 20) + [(5.6, 12)])
SYRINGE = T(U(rect(9.2, 6, 5.6, 11), rect(7.6, 4.6, 8.8, 1.6), rect(11, 1.4, 2, 4), rect(9, 0.6, 6, 1.6), rect(11.3, 17, 1.4, 6)) - U(rect(9.2, 9, 3, 1), rect(9.2, 12, 3, 1)), 1, 0, 0, 45)
GEAR = U(*[T(rect(10, 1.6, 4, 5, 0.6), 1, 0, 0, a) for a in range(0, 360, 45)], dot(12, 12, 7.6)) - dot(12, 12, 3.2)
HOME = poly(12, 2.4, 22.4, 11.6, 19.4, 11.6, 19.4, 21, 14.6, 21, 14.6, 14.6, 9.4, 14.6, 9.4, 21, 4.6, 21, 4.6, 11.6, 1.6, 11.6)
FLAG = U(rect(4, 2, 2, 20.4, 0.5), poly(6.6, 3, 20.4, 6.8, 6.6, 12.4))
UP = poly(12, 2, 20.5, 11, 15, 11, 15, 21.5, 9, 21.5, 9, 11, 3.5, 11)
CHEV = U(line(5, 12, 12, 5, 19, 12, w=2.8), line(5, 19, 12, 12, 19, 19, w=2.8))
WAVES = U(arc(12, 12, 4, 200, 340), arc(12, 12, 8, 210, 330))
Z1 = line(5, 6, 11, 6, 5, 13, 11, 13, w=2)
QM = U(LineString(pts(12, 7.6, 4.6, 190, 400) + [(12, 14.6)]).buffer(1.5), dot(12, 19.6, 1.9))
CARD = rect(5, 2, 14, 20, 1.8)
TASER = U(rect(4, 6, 15, 6, 1), poly(12, 11.5, 18, 11.5, 20.4, 20.6, 14.4, 20.6), rect(1.4, 6.6, 1.8, 1.6), rect(1.4, 9.8, 1.8, 1.6)) - T(BOLT, 0.24, 0.2, -3)
TASER = T(TASER, flip=True)
MISSILE = U(poly(12, 1, 15.4, 6, 15.4, 15, 8.6, 15, 8.6, 6), poly(8.6, 10, 4.6, 16.4, 8.6, 15), poly(15.4, 10, 19.4, 16.4, 15.4, 15), line(12, 17.6, 12, 21.6, w=2.4))
FOOT = U(ell(12, 10, 3.4, 5), ell(12, 17.4, 2.4, 2))
MAIL = rect(1.8, 4.6, 20.4, 14.8, 1.4) - line(2.4, 6, 12, 13, 21.6, 6, w=1.6)
CLAW = U(*[LineString([(x, 2.6), (x - 1.6, 11), (x - 4, 21)]).buffer(1.3) for x in (9, 14.6, 20.2)])
TEETH = Polygon([(2.4, 5), (21.6, 5), (20, 10), (18, 9), (16.4, 18), (14, 9.6), (10, 9.6), (7.6, 18), (6, 9), (4, 10)])
PARA = Polygon([(2, 11)] + pts(12, 11, 10, 180, 360, 20, 9) + [(17, 9.4), (12, 11), (7, 9.4)])
HELMET = Polygon([(3, 14)] + pts(12, 13, 9, 180, 360, 20, 10) + [(21, 17), (15.6, 17), (15.6, 13.4), (3, 13.4), (3, 17)])
VEST = Polygon([(7, 2.4), (9.2, 2.4), (9.6, 6), (14.4, 6), (14.8, 2.4), (17, 2.4), (17.4, 7), (20, 10), (19, 21), (5, 21), (4, 10), (6.6, 7)]) - U(rect(7, 11.4, 4.2, 3), rect(12.8, 11.4, 4.2, 3), rect(7, 16, 10, 1.4))
BARREL = U(rect(5, 2.6, 14, 19, 2.4)) - U(rect(4, 7, 16, 1.2), rect(4, 16, 16, 1.2), T(FLAME, 0.3, 0, -0.2))
HOOK = T(U(rect(11, 1.6, 2, 13), arc(7.6, 14, 4.4, 0, 170, 2), arc(16.4, 14, 4.4, 10, 180, 2), dot(12, 2.8, 2.2)), 1, 0, 0.6, 0)
FENCE = U(rect(2, 4, 20, 5, 0.6), rect(2, 10.4, 20, 5, 0.6), rect(2, 16.8, 20, 5, 0.6)) - U(rect(8, 3, 1, 7), rect(15, 9.6, 1, 6.4), rect(8, 16.4, 1, 6))
JACK = U(dot(12, 4, 2.6), rect(10, 7, 4, 8, 1.6), line(11, 8.4, 5, 4.6, w=2), line(13, 8.4, 19, 4.6, w=2), line(11.2, 14, 7, 20.4, w=2.2), line(12.8, 14, 17, 20.4, w=2.2))
MOON = dot(12, 12, 9.6) - dot(16.4, 9, 8)
GLASS = U(ring(6.6, 13, 4, 2), ring(17.4, 13, 4, 2), arc(12, 13, 2, 200, 340, 1.6), line(3, 11, 4.6, 6, w=1.6), line(21, 11, 19.4, 6, w=1.6))
BAT = T(U(poly(10, 2, 14, 2, 13.2, 15.6, 10.8, 15.6, r=0.6), rect(11, 15, 2, 6), rect(9.8, 20.6, 4.4, 2)), 1, -1, 0, 40)
LEGS = U(rect(6.6, 2, 10.8, 4.6, 0.8), rect(6.6, 5.4, 4.4, 14), rect(13, 5.4, 4.4, 14), rect(3.6, 18.4, 7.4, 3.2, 1), rect(13, 18.4, 7.4, 3.2, 1))
MONEYBAG = U(ell(12, 15, 8.4, 7.4), poly(8, 2.4, 16, 2.4, 14.2, 7.4, 9.8, 7.4)) - T(DOLLAR, 0.42, 0, 3.4)
TARGET = U(ring(12, 12, 9.6, 1.9), ring(12, 12, 5.4, 1.9), dot(12, 12, 2))
BOOK = U(poly(2, 5, 11, 7, 11, 20, 2, 18), poly(22, 5, 13, 7, 13, 20, 22, 18))
LINK = T(U(rect(1.6, 8, 11, 8, 4) - rect(3.8, 10.2, 6.6, 3.6, 1.8), rect(11.4, 8, 11, 8, 4) - rect(13.6, 10.2, 6.6, 3.6, 1.8), rect(8, 11, 8, 2)), 1, 0, 0, -45)
HOUR = U(rect(4.6, 1.6, 14.8, 2.4), rect(4.6, 20, 14.8, 2.4), poly(6.4, 4, 17.6, 4, 12.8, 12, 17.6, 20, 6.4, 20, 11.2, 12))
PILL = T(rect(3, 7.6, 18, 8.8, 4.4) - rect(11.4, 7, 1.2, 10), 1, 0, 0, -45)
DOLL = U(dot(12, 6, 4.2), rect(8.4, 9.6, 7.2, 8, 2), line(8.6, 12, 3.6, 11, w=2.6), line(15.4, 12, 20.4, 11, w=2.6), line(10, 17, 9, 21.4, w=2.6), line(14, 17, 15, 21.4, w=2.6)) - U(T(CROSS, 0.16, -1.8, -6), T(CROSS, 0.16, 1.8, -6), line(12, 11.4, 12, 16.4, w=0.9))


GAME = json.load(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'game_shapes.json'), encoding='utf-8'))


def G(name, *parts):
    data = GAME[name]
    return U(*[Shape(p[0], p[1:]).buffer(0) for i in (parts or range(len(data))) for p in data[i]['p']])


PISTOL, RIFLE, SNIPER, SMG, TASER = G('PISTOL'), G('RIFLE'), G('SNIPER'), G('MP5'), G('TASER')
KNIFE, HE, FLASHB, SMOKE, DECOY, MOLLY, C4 = G('MELEE'), G('HE'), G('FLASHB', 1), G('SMOKE'), G('DECOY', 0), G('MOLLY'), G('C4')
SKULL, HEART, MAN, STAND, WALK, LOCK, CLOCK, CAMERA, MAG = G('SKULL'), G('HEART'), G('MAN'), G('STAND'), G('RUN'), G('LOCK'), G('CLOCK'), G('CAMERA'), G('MAG')
FLAME, SNOW, FEATHER, COINS, DOLLAR, CLOUD, BOLT, AIM, CROSSHAIR = G('FLAME'), G('SNOW'), G('FEATHER'), G('COINS'), G('DOLLAR'), G('CLOUD'), G('BOLT'), G('AIM'), G('AIM')
BIRD, VEST, HELMET, SHIELD, HOME, MAIL, EYE, BOOM, SAPPER, JACK = G('BIRD'), G('VEST'), G('HELMET'), G('SHIELD'), G('HOME'), G('MAIL'), G('EYE'), G('BOOM'), G('PLIERS'), G('CHEER')
MISSILE, PLACE, REFRESH, UNDO, PLAYERS, BULLET = G('MISSILE'), G('PIN'), G('REFRESH'), G('UNDO'), G('TWO'), T(G('BULLETS'), 1).intersection(rect(8.6, 0, 6.8, 24))
AMMO3 = G('BULLETS')
PRICE = dot(12, 12, 10) - T(DOLLAR, 0.72)
MONEYBAG = U(ell(12, 15, 8.4, 7.4), poly(8, 2.4, 16, 2.4, 14.2, 7.4, 9.8, 7.4)) - T(DOLLAR, 0.46, 0, 3.2)
BARREL = U(rect(5, 2.6, 14, 19, 2.4)) - U(rect(4, 7, 16, 1.2), rect(4, 16, 16, 1.2), T(FLAME, 0.32, 0, -0.2))


def side(a, b, sa=0.72, sb=0.58, m=1.1):
    return cut(T(a, sa, -2.8, -2.8), T(b, sb, 5.2, 5.2), m)


def pair(a, b, s=0.56):
    return U(T(a, s, -5.6), T(b, s, 5.6))


SPRING = line(6.4, 14.4, 17.6, 14.4, 6.4, 18, 17.6, 21.6, 6.4, 21.6, w=2)
SWORD = T(U(poly(11, 15.4, 11, 3.6, 12, 1, 13, 3.6, 13, 15.4).buffer(0.5), rect(7.6, 15.8, 8.8, 2, 0.6), rect(11, 17.6, 2, 5.4, 0.6)), 1.08, 0, 0, 45)
PUFF = U(dot(6.4, 14, 4.8), dot(12, 9.4, 6.4), dot(18, 13.6, 5), rect(6, 13, 12, 5.8, 2))

LETTER = U(line(3, 20, 8, 4, w=2.8), line(13, 20, 8, 4, w=2.8), line(5, 14.6, 11, 14.6, w=2.4))
JUMPER = U(dot(12, 3.6, 2.7), line(12, 8, 12, 14, w=4), line(10.8, 8, 5.6, 2.8, w=2.1), line(13.2, 8, 18.4, 2.8, w=2.1), line(11.2, 13.6, 6.4, 15.6, 8.2, 20.6, w=2.3), line(12.8, 13.6, 17.6, 15.6, 15.8, 20.6, w=2.3))
KUNAI = T(U(poly(12, 0, 15.6, 7.4, 12, 14.4, 8.4, 7.4), rect(11, 13.4, 2, 6.2), ring(12, 21.4, 1.9, 1.5)), 1, 0, 0, 45)
BLOCKMAN = U(dot(12, 4.4, 3.2), rect(7.2, 8.4, 9.6, 8, 2.2), rect(8.4, 13, 3.1, 9.4, 1), rect(12.5, 13, 3.1, 9.4, 1))
FANGS = poly(1, 2, 23, 2, 22, 8, 19.4, 7.4, 16.8, 16.4, 14, 7.6, 10, 7.6, 7.2, 16.4, 4.6, 7.4, 2, 8)
SHELL = dot(13.6, 10.6, 7) - LineString([(13.6 + (.5 + 5.2 * t) * math.cos(.6 - 3.4 * math.pi * t), 10.6 + (.5 + 5.2 * t) * math.sin(.6 - 3.4 * math.pi * t)) for t in [k / 60 for k in range(61)]]).buffer(.62)
SNAIL = U(LineString([(22.6, 20), (6, 20), (3.4, 18.4), (3, 14), (3.4, 10.6)]).buffer(1.7), line(3, 10.6, .9, 5.6, w=1.2), line(4, 10.4, 5.4, 5.4, w=1.2), dot(.9, 5.2, 1), dot(5.4, 5, 1), SHELL)
SHOT = U(Polygon(pts(17, 12, 6, -90, 90, 14, 3.2) + [(10, 15.2), (10, 8.8)]), rect(6.4, 8.2, 2.6, 7.6, .4))

SK = {
    'adrenaline': cut(T(WALK, 0.92, -2, 0), T(BOLT, 0.58, 6.2, 4.6)),
    'aimbot': G('HEADHIT'),
    'aimlock': side(AIM, LOCK),
    'airstrike': cut(T(MISSILE, 0.84, 3, -3, 225), T(BOOM, 0.5, -5.6, 5.8)),
    'anomaly': G('RECENT'),
    'antyflash': ban(FLASHB),
    'antyhead': HELMET,
    'areareaper': cut(T(PLACE, 0.86, -3, -1.4), T(CROSS, 0.55, 6, 5.6)),
    'armored': VEST,
    'assassin': cut(T(MAN, 0.8, -3, -1), T(KNIFE, 0.6, 5, 4)),
    'astronaut': U(U(dot(12, 11, 9.4), rect(5.4, 17, 13.2, 5.4, 2)) - rect(5.2, 6.4, 13.6, 9.4, 4.4), rect(6.8, 8, 10.4, 6.2, 3) - T(line(9.4, 10.2, 12, 10.2, w=1.5)), rect(0.8, 8.2, 2.6, 6, 1), rect(20.6, 8.2, 2.6, 6, 1)),
    'bankrupt': cut(T(PRICE, 0.82, -2, -2), T(MINUS, 0.55, 6, 7)),
    'baseball': cut(BAT, dot(5.6, 6, 3.6), 1),
    'behind': U(T(CYCLE, 1), T(MAN, 0.42)),
    'berserker': T(U(rect(10.8, 0.8, 2.4, 22.6, 0.9), *[T(Polygon([(13.8, 6.2), (17.4, 5), (19.4, 1.8)] + pts(13, 8.6, 9.4, -46, 46, 12, 9.2) + [(19.4, 15.4), (17.4, 12.2), (13.8, 11)]), 1, 0, 0, 0, f) for f in (False, True)]), 1, 0, 0, 38),
    'blademaster': cut(SWORD, T(SWORD, 1, 0, 0, 0, True), 1),
    'blastshot': cut(T(SMG, 1, 0, 4), T(BOOM, 0.52, 5, -5.6)),
    'bounty': U(rect(4, 1.8, 16, 20.4, 1) - U(rect(6.4, 4.2, 11.2, 2), T(MAN, 0.42, 0, 0), rect(7.4, 17.6, 9.2, 1.8))),
    'bowlegs': U(arrow(12, 11, 12, 2.4, 3, 2), arrow(12, 13, 12, 21.6, 3, 2), arrow(9.6, 12, 2.4, 12, 3, 2), arrow(14.4, 12, 21.6, 12, 3, 2)),
    'breachzone': U(T(DECOY, 0.56), *[arc(12, 12, 10, a, a + 50, 1.8) for a in (20, 110, 200, 290)]),
    'bunnyhop': U(ell(8.8, 6, 1.9, 5), ell(15.2, 6, 1.9, 5), ell(12, 15.4, 7, 6.4)) - U(dot(9.4, 14, 1.1), dot(14.6, 14, 1.1), poly(10.9, 17, 13.1, 17, 12, 18.6)),
    'c4camouflage': cut(T(GHOST, 0.86, 2.6, -2), T(C4, 0.62, -4.6, 4.6), 1),
    'carefulbullets': U(T(BULLET, 1, -4), rect(14, 2, 3.4, 13, 0.8), dot(15.7, 19.8, 2.2)),
    'catapult': U(line(3, 20, 21, 20), line(12, 20, 12, 13), T(UP, 0.5, 6, -5.6), line(4, 17.4, 19, 12, w=2.2)),
    'chain': LINK,
    'chameleon': U(Polygon([(1.4, 14.6), (5, 9), (10, 5.4), (16, 1.6), (18.4, 5.6), (21.4, 11), (20.4, 17), (15, 19), (7, 18.4)]).buffer(-0.8).buffer(1.4)) - U(ring(12.4, 10.4, 3.8, 1.3), dot(12.4, 10.4, 1.4), line(0, 15.6, 9.4, 15.2, w=1.1)),
    'chicken': BIRD,
    'chillout': cut(T(C4, 0.8, -2.4, 2.6), T(SNOW, 0.5, 6, -5.6)),
    'coins': COINS,
    'colorless': U(DROP - DROP.buffer(-2.2), DROP.buffer(-3.6).intersection(rect(0, 0, 12, 24))),
    'cutter': KNIFE,
    'cypher': CAMERA,
    'darkness': MOON,
    'dash': U(T(WALK, 0.8, 4.4), T(G('FF'), 0.46, -6.8, 0)),
    'deactivator': U(T(rect(3, 6.4, 18, 9, 1.8) - rect(9.4, 5, 1.5, 12), 1, 0.6, -1.4, -40), rect(3, 20, 18, 2.2, 0.8)),
    'deaf': ban(G('EAR', 0, 1)),
    'deathbomb': cut(star(12, 12, 12.4, 7.6, 11), T(BLOCKMAN, 0.6), 1),
    'demoneye': U(T(EYE, 1, 0, 2.6), line(4, 3.8, 6.4, 6.6, w=1.8), line(20, 3.8, 17.6, 6.6, w=1.8), line(12, 1.4, 12, 5, w=1.8)),
    'disarmament': U(T(PISTOL, 0.86, 0.6, 4.4, 28), line(6, 1.6, 6, 6, w=2), line(11.6, 1.6, 11.6, 5, w=2), line(17.2, 1.6, 17.2, 7.4, w=2)),
    'distancer': U(rect(1.6, 9, 20.8, 7, 0.8) - U(*[rect(x, 9, 1.2, 3.4 if i % 2 else 2.2) for i, x in enumerate((4.4, 7.6, 10.8, 14, 17.2))]), arrow(12, 4.6, 2.4, 4.6, 2.6, 1.6), arrow(12, 4.6, 21.6, 4.6, 2.6, 1.6)),
    'dracula': U(FANGS, T(DROP, 0.52, 0, 6.6) - T(PLUS, 0.25, 0, 7.7)),
    'duplicator': G('COPY'),
    'dwarf': U(T(MAN, 0.6, -4.6, 4.6), arrow(18, 12, 18, 2.6, 4, 2.2), arrow(18, 12, 18, 21.4, 4, 2.2)),
    'echo': U(T(HE, 0.6, -5.4, 0), arc(10, 12, 5.6, -50, 50), arc(10, 12, 9.4, -50, 50)),
    'empgrenade': cut(T(HE, 0.86, -2.6, 1.6), T(BOLT, 0.56, 6.6, -4.4)),
    'enemyspawn': cut(T(FLAG, 0.9, 1.6, -0.6), T(arrow(3, 12, 20, 12, 7, 3.4), 0.42, -6, 6)),
    'expensiveammo': cut(T(BULLET, 1, -4), T(PRICE, 0.62, 4.6, 4.6)),
    'explodingbarrel': BARREL,
    'explosiveshot': cut(T(BOOM, 0.76, 4, -4), T(BULLET, 0.74, -5, 5, 45)),
    'falconeye': cut(T(G('WING'), 0.9, 0, -3.6), T(EYE, 0.62, 0, 6.2)),
    'fastreload': cut(REFRESH, T(BULLET, 0.56), 0.6),
    'firerain': U(T(PUFF, 0.92, 0, -4.4), *[T(FLAME, k, x, y) for k, x, y in ((0.36, -7, 5.2), (0.44, 0, 7), (0.36, 7, 5.2))]),
    'flash': U(T(WALK, 0.96, 3), *[line(1.4, y, 1.4 + d, y, w=1.6) for y, d in ((4.6, 7), (9.4, 5), (14.2, 4))]),
    'flashlight': U(T(U(rect(9.4, 10, 5.2, 12, 0.8), poly(9.4, 9.4, 14.6, 9.4, 17, 4.6, 7, 4.6)), 0.9, -3.4, 3.4, 45), line(17, 1.6, 17, 4, w=1.6), line(20, 7, 22.4, 7, w=1.6), line(19.4, 4.6, 21.4, 2.6, w=1.6)),
    'fortnite': FENCE,
    'fragilebomb': C4 - LineString([(14.4, 0), (11, 7), (14.6, 12), (10.6, 24)]).buffer(0.8),
    'friendlyfire': cut(T(MAN, 0.86, -2.4, 0), T(PLUS, 0.5, 6.4, -4)),
    'frozendecoy': cut(T(DECOY, 0.86, -3.4, 1), T(SNOW, 0.6, 5.4, -4.4)),
    'gambler': U(rect(3, 3, 18, 18, 3) - U(*[dot(x, y, 1.8) for x, y in ((7.8, 7.8), (16.2, 7.8), (12, 12), (7.8, 16.2), (16.2, 16.2))])),
    'ghost': GHOST,
    'giant': U(T(STAND, 1, 2.6), T(UP, 0.42, -8, -4)),
    'glasscannon': U(T(poly(2, 8.4, 17, 6.6, 20, 6, 20, 16, 17, 15.4, 2, 13.6, r=0.8), 1, 1.4, -2.4, -24), ring(8.4, 17, 4.4, 2.2), dot(8.4, 17, 1.2)) - U(ring(8.4, 17, 6, 1), LineString([(13.6, 2.6), (15, 6.6), (12.6, 8.4), (14.6, 12.4)]).buffer(0.75)),
    'glaz': cut(CLOUD, T(EYE, 0.62, 0, 0.6), 0.9),
    'glitch': ban(RADAR),
    'glue': U(poly(9, 1.6, 15, 1.6, 15.6, 7, 8.4, 7), rect(5.6, 8, 12.8, 14, 2) - T(HE, 0.42, 0, 3)),
    'godmode': U(arc(12, 4, 6, 0, 360, 1.7, 2.2), T(MAN, 0.76, 0, 4)),
    'grapple': HOOK,
    'gravitydecoy': cut(T(DECOY, 0.86, -3.6, 0), T(U(arrow(8, 21, 8, 3, 5, 2.6), arrow(17, 3, 17, 21, 5, 2.6)), 0.6, 5.6, 0)),
    'grenadier': cut(T(HE, 0.7, -4.6, -2.6), T(HE, 0.7, 4.4, 3.4), 1),
    'healingchicken': cut(T(BIRD, 0.86, -1.6, 2), T(PLUS, 0.46, -6, -6.6)),
    'healingsmoke': cut(T(SMOKE, 0.94, -3), T(PLUS, 0.5, 6, -4)),
    'heavyweight': U(poly(5.4, 9, 18.6, 9, 21.4, 21.4, 2.6, 21.4, r=0.8), ring(12, 5.6, 3, 2)),
    'hermit': U(REFRESH, T(SKULL, 0.46)),
    'holyhandgrenade': U(T(HE, 0.72, 0, 2), *[T(line(12, 0.8, 12, 4.4, w=2), 1, 0, 0, a) for a in (-90, -58, -28, 28, 58, 90)]),
    'homingnades': cut(T(HE, 0.72, -4.4, 3.6), T(AIM, 0.56, 5.6, -5.4)),
    'hotbomb': cut(T(C4, 0.86, -2.6, 1.6), T(FLAME, 0.56, 6, -4.6), 0.9),
    'hunter': T(U(arc(5, 12, 11, -66, 66, 2.6), line(9.4, 2.4, 9.4, 21.6, w=1.1), arrow(1.4, 12, 22.6, 12, 5, 2.2), line(1.6, 9, 4.4, 12, 1.6, 15, w=1.8)), 1, 0, 0, -45),
    'iana': cut(U(*[T(MAN, 0.8, 4.4, -1).intersection(rect(0, y, 24, 1.2)) for y in range(1, 24, 2)]), T(MAN, 0.76, -4.4, 2), 1),
    'illiterate': ban(U(T(LETTER, 1, -1.2, 0), *[line(16.4, y, 22.4, y, w=2.2) for y in (5.4, 11.4, 17.4)]), 1.3),
    'illusionist': cut(T(WALK, 0.86, 4.6, 0) - T(WALK, 0.86, 4.6, 0).buffer(-0.7), T(WALK, 0.86, -3.6, 0), 0.8),
    'impostor': MASK,
    'infiniteammo': U(T(AMMO3, 0.72, 0, -4), LineString([(12 + 7.4 * math.cos(t) / (1 + math.sin(t) ** 2), 19 + 8 * math.sin(t) * math.cos(t) / (1 + math.sin(t) ** 2)) for t in [i * math.pi / 20 for i in range(41)]]).buffer(0.9)),
    'inheritance': cut(T(SKULL, 0.7, -4.2, -3.6), T(arrow(3, 4, 20, 20, 9, 3.6), 0.5, 5.4, 5.4)),
    'jackal': U(*[T(FOOT, 0.62, x, y, 10) for x, y in ((-5, 5), (4, 1), (-4, -6), (6, -9.4))]),
    'jammer': G('NOSCOPE'),
    'jester': U(poly(3, 9, 7, 3.4, 12, 9, 17, 3.4, 21, 9, 18.6, 16, 5.4, 16), dot(3, 10, 1.9), dot(21, 10, 1.9), dot(12, 5.4, 1.9), rect(5.4, 17.4, 13.2, 3.4, 0.8)),
    'jetkick': U(T(SHOE, 0.78, 1.4, -4), T(FLAME, 0.4, -4.4, 7, 180), T(FLAME, 0.4, 5, 7, 180)),
    'jumpban': U(T(STAND, 1.3, 0, 3.2).intersection(rect(0, 0, 24, 14.6)), T(CROSS, 0.62, 0, 8.4)),
    'jumpcurse': U(T(JUMPER, 0.62, -6.4, 2.2), T(U(JUMPER - dot(12, 3.6, 4.2), T(SKULL, 0.44, 0, -9.2)), 0.86, 4.4, 0), line(1, 21.8, 23, 21.8, w=1.8)),
    'jumpingjack': U(T(HEART, 0.7, 0, -5), SPRING),
    'killerflash': cut(T(FLASHB, 0.94, -3.4, 0), T(SKULL, 0.54, 4.8, -4)),
    'knockback': U(T(PISTOL, 0.74, 2.8, -2.6), arrow(20, 20, 3, 20, 3.6, 2)),
    'lastgasp': cut(T(SKULL, 0.84, -2, -2), T(arrow(12, 21, 12, 3, 8, 4), 0.46, 7, 6)),
    'laststand': SHIELD - T(STAND, 0.62, 0, -0.8).buffer(0.25),
    'lifeswap': cut(T(HEART, 0.74, 0, -4.2), T(SWAP, 0.62, 0, 7), 0.8),
    'longknife': cut(T(KNIFE, 0.86, -1.6, 1.6, 90), T(arrow(5, 19, 19, 5, 7, 3), 0.42, 6.6, 6.6)),
    'longzeus': U(T(TASER, 0.74, -4, 1.6), *[LineString([(18.4, y), (20.4, y - 2.4), (21, y + 1.2), (23.2, y - 1.4)]).buffer(0.7) for y in (7.4, 12.4)]),
    'magneticdecoy': cut(T(DECOY, 0.8, -4, 1.4), T(MAGNET, 0.56, 5.2, -4.6)),
    'magneto': U(T(MAGNET, 0.8, 0, 3.6), line(3, 1.4, 5.6, 4, w=1.6), line(21, 1.4, 18.4, 4, w=1.6), line(12, 1, 12, 5, w=1.6)),
    'magnifier': MAG,
    'medic': G('SYRINGE'),
    'miner': U(ell(12, 16, 9.4, 5), rect(9, 7.6, 6, 4.6, 0.8), line(6, 11, 4.4, 6.6, w=1.7), line(18, 11, 19.6, 6.6, w=1.7), line(12, 7, 12, 3, w=1.7)) - rect(4, 16, 16, 1.3),
    'moneyswap': cut(T(DOLLAR, 0.74, 0, -4), T(SWAP, 0.62, 0, 6.8), 0.8),
    'nemesis': G('NEMESIS'),
    'nightmare': U(EYE_L - ell(12, 12, 4, 4.4), dot(12, 12, 1.8), *[line(x, 17.6, x, 21.6, w=1.8) for x in (8, 12, 16)]),
    'ninja': dot(12, 12, 10) - U(Polygon([(3, 9), (21, 9), (20, 14.6), (4, 14.6)]) - U(ell(8.2, 11.8, 2.2, 1.5), ell(15.8, 11.8, 2.2, 1.5))),
    'noclip': cut(T(FENCE, 0.92), T(WALK, 0.74), 1),
    'nonades': ban(HE),
    'none': U(ring(12, 12, 8.6), line(6, 6, 18, 18)),
    'norecoil': U(T(PISTOL, 0.8, 0, -3), line(3, 20, 21, 20)),
    'oneshot': cut(T(SKULL, 0.86, 2.4, 1.8), T(BULLET, 0.74, -6, -5, 135), 1),
    'onlyhead': G('HEADSHOT'),
    'partner': cut(T(PLAYERS, 0.9, 0, 2), T(HEART, 0.44, 6, -6), 0.9),
    'paweljumper': G('EXOJUMP'),
    'phoenix': U(cut(U(T(WING, 0.72, 7.6, -3, -14), T(WING, 0.72, -7.6, -3, 14, True)), T(FLAME, 0.92, 0, 1), 1.2), poly(12, 0.6, 14.6, 4.2, 9.4, 4.2)) - T(FLAME, 0.4, 0, 5.4),
    'pickpocket': cut(T(HAND, 0.86, -2.6, 2.4), T(HE, 0.56, 6, -5)),
    'pilot': U(poly(12, 1.4, 14, 6, 14, 9.4, 22.6, 14.4, 22.6, 16.8, 14, 14.4, 13.6, 18.6, 16.4, 20.8, 16.4, 22.4, 12, 21.2, 7.6, 22.4, 7.6, 20.8, 10.4, 18.6, 10, 14.4, 1.4, 16.8, 1.4, 14.4, 10, 9.4, 10, 6)),
    'planter': cut(T(C4, 0.8, 0, -3.6), T(arrow(12, 2, 12, 21, 7, 3.6), 0.4, 0, 7.4), 0.9),
    'poison': DROP - T(SKULL, 0.46, 0, 2.6),
    'primaryban': ban(T(RIFLE, 1.06, 0, 0, -45)),
    'prosthesis': U(rect(8.4, 1.4, 7.2, 8.4, 1.6), dot(12, 12, 2.6), rect(9.4, 14.4, 5.2, 5, 0.8), rect(9.4, 18.6, 10, 3.6, 1.2)) - dot(12, 12, 1),
    'psychicdefusing': cut(T(BRAIN, 0.78, 0, -4), T(SAPPER, 0.6, 0, 7.4), 0.9),
    'punisher': G('REVENGE'),
    'push': U(T(STAND, 0.96, -6), arrow(11, 12, 22, 12, 5, 3), line(12, 5.4, 16, 5.4, w=1.8), line(12, 18.6, 16, 18.6, w=1.8)),
    'pyro': cut(T(MOLLY, 0.9, -2.6, 0), T(PLUS, 0.46, 6.4, -4)),
    'quickshot': G('AUTO'),
    'radarhack': RADAR,
    'rambo': cut(MAN, U(rect(6.6, 4.4, 10.8, 1.8), line(17, 5.4, 21.4, 8.4, w=1.6), line(17, 5.4, 21.6, 4.4, w=1.6)), 0.6),
    'randomweapon': cut(T(G('SHUFFLE'), 0.72, 0, -4.4), T(RIFLE, 1, 0, 6.4), 0.8),
    'reactivearmor': cut(VEST, T(BOLT, 0.6, 0, 1.6), 0.9),
    'regeneration': HEART - T(REFRESH, 0.52),
    'replicator': cut(T(STAND, 0.86, 4.8, -1), T(STAND, 0.86, -4.4, 1.6), 1),
    'retreat': cut(T(HOME, 0.82, 2.6, -2.4), T(arrow(21, 12, 3, 12, 8, 4), 0.46, -5.6, 7)),
    'returntosender': cut(T(MAIL, 0.9, 1.2, -2.6), T(UNDO, 0.5, -5.6, 6.6)),
    'rewind': cut(T(PLACE, 0.86, 3, -1), T(UNDO, 0.56, -5.4, 5.6)),
    'rezombie': U(T(HAND, 0.86, 0, -2.6), poly(1.4, 18.4, 6, 16.4, 12, 18, 18, 16.4, 22.6, 18.4, 22.6, 22.4, 1.4, 22.4)),
    'richboy': MONEYBAG,
    'ricochet': U(line(2, 21.4, 22, 21.4), LineString([(2.6, 6), (10, 18.4), (14, 12.4)]).buffer(0.9), T(BULLET, 0.62, 5.6, -5, 34)),
    'robinhood': U(arc(8, 12, 10, -70, 70, 2), line(11.4, 2.8, 11.4, 21.2, w=1), arrow(1.6, 12, 22.4, 12, 4, 1.8)),
    'rubber': U(T(SNAIL, 0.86, 1.8, 3), T(SHOT, 0.56, -1.4, -9.6), line(1, 1.2, 4.4, 1.2, w=1.2), line(0, 3.6, 4.4, 3.6, w=1.2)),
    'saper': SAPPER,
    'scavenger': cut(T(SKULL, 0.74, -4, -3.6), T(PLUS, 0.44, 6.6, -5.4), 0.8).union(T(PRICE, 0.46, 5.4, 6)),
    'secondlife': HEART - LineString(pts(12, 9.4, 2.6, 200, 390) + [(9.6, 15), (14.8, 15)]).buffer(0.9),
    'secondwind': U(LineString([(2, 9), (14, 9)] + pts(14, 6, 3, 90, -170)[1:]).buffer(1), LineString([(2, 13), (19, 13)] + pts(19, 16 - 0.4, 2.6, -90, 160)[1:]).buffer(1), line(4, 17, 12, 17)),
    'shade': U(Polygon([(12, 1.4), (18, 5.4), (19.4, 13), (22, 22.4), (2, 22.4), (4.6, 13), (6, 5.4)]).buffer(-0.6).buffer(1) - ell(12, 10.8, 5, 5.6), poly(8.2, 9.6, 11.2, 11.2, 11, 12.6, 8.8, 12), poly(15.8, 9.6, 12.8, 11.2, 13, 12.6, 15.2, 12)),
    'shortbomb': cut(T(C4, 0.82, -2, 3), T(CLOCK, 0.56, 5.6, -5)),
    'silent': cut(T(SHOE, 0.84, -1, 3), U(line(14, 3, 20, 9), line(20, 3, 14, 9)), 1),
    'sizethief': U(T(STAND, 1, 5), T(STAND, 0.5, -7.4, 5.4), arrow(1.6, 6, 10, 6, 4, 2.2)),
    'smoker': cut(T(CLOUD, 0.76, 3.6, -4.6), T(SMOKE, 0.74, -4, 4)),
    'sniperelite': U(T(PISTOL, 0.6, -5.2, -6.4), af.scale(T(SNIPER, 1.04, 0, 7), 1, 1.3, origin=(12, 19)), arc(13.4, 10.6, 5.4, -90, 0, 2.2), poly(14.8, 9.8, 22.8, 9.8, 18.8, 14.4)),
    'soldier': G('RANK'),
    'soulthrower': cut(T(GHOST, 0.76, 3.4, -2), U(line(1.6, 16, 6, 16, w=1.6), line(1.6, 20, 9, 20, w=1.6)), 0.8),
    'soundmaker': ell(12, 11, 8.6, 9.4) - U(dot(8.6, 8.4, 1.5), dot(15.4, 8.4, 1.5), ell(12, 14.4, 2.8, 3.8)),
    'spectator': EYE,
    'swapposition': cut(U(T(STAND, 0.72, -5.4, -3), T(STAND, 0.72, 5.4, -3)), T(SWAP, 0.6, 0, 8), 0.8),
    'takeammo': cut(T(HAND, 0.86, -2.6, 2.4), T(AMMO3, 0.56, 6, -5)),
    'teamteleport': cut(T(MAN, 0.72, -3.4, -3), ell(16, 18, 7, 3.6) - ell(16, 18, 4.6, 1.8), 0.8),
    'teleporter': U(ell(12, 12, 6.6, 10.4) - ell(12, 12, 4.4, 8), line(1.4, 12, 9.6, 12, w=2.2), poly(8.6, 8, 14.4, 12, 8.6, 16)),
    'thief': U(HAT, ell(8, 20, 2.6, 1.8), ell(16, 20, 2.6, 1.8), line(10, 20, 14, 20, w=1.2)),
    'thirdeye': cut(CAMERA, T(MAN, 0.42, -3.4, 0.6), 0.9),
    'thorns': U(star(12, 12, 11, 6.4, 8) - dot(12, 12, 4)),
    'throwingknife': U(T(KUNAI, 0.86, 2.4, -2.4), *[line(x, y, x - e, y + e, w=2) for x, y, e in ((5.4, 11.4, 4.4), (8, 16, 6), (12.6, 18.6, 4.4))]),
    'thundergod': cut(T(CLOUD, 0.86, 0, -4), T(BOLT, 0.66, 0, 5.6), 1),
    'titan': U(T(STAND, 1, 3), T(CHEV, 0.42, -6.6, -3)),
    'toxicsmoke': cut(T(SMOKE, 0.94, -3.4), T(SKULL, 0.52, 5.4, 4.6)),
    'tripwire': U(rect(1.4, 4, 3, 16, 0.6), rect(19.6, 4, 3, 16, 0.6), line(4, 12, 20, 12, w=1.4), *[dot(x, 12, 1.5) for x in (8, 12, 16)]),
    'truearmor': cut(VEST, T(HEART, 0.48, 0, 1.6), 0.9),
    'turtleshield': U(Polygon([(3, 15.4)] + pts(11, 15.4, 8, 180, 360, 20, 9) + [(19, 15.4)]) - U(line(7.4, 15, 9, 9, 13, 9, 14.6, 15, w=1)), dot(20.4, 12.6, 2.4), rect(5, 16.4, 3.4, 3.4, 1), rect(13.4, 16.4, 3.4, 3.4, 1)),
    'voodoo': cut(DOLL, line(14, 14, 21.4, 5, w=1.2), 0.5),
    'wallhack': cut(FENCE, T(EYE, 0.72), 1),
    'wanderer': U(ring(12, 12, 9.6, 1.9), poly(16.6, 7.4, 13.6, 13.6, 7.4, 16.6, 10.4, 10.4)) - dot(12, 12, 1.2),
    'watchmaker': CLOCK,
    'weaponsswap': cut(T(RIFLE, 0.78, 0, -5), T(SWAP, 0.66, 0, 5.6), 0.8),
    'weightless': cut(T(HE, 0.76, 2.4, 2.6), T(FEATHER, 0.62, -5.4, -5.4)),
    'wildthrow': U(T(HE, 0.62, 5, -4.6), LineString([(2, 20), (4, 13), (8, 19), (11, 12), (13, 16)]).buffer(0.9)),
    'zeus': TASER,
}

RIBBON = {
    'pistol': nope(T(PISTOL, 1.12)),
    'rifle': nope(T(RIFLE, 1.42)),
    'weapon': nope(AMMO3),
    'grenade': nope(HE),
    'jump': nope(JACK),
    'zoom': nope(MAG),
    'knife': nope(T(KNIFE, 1.1, 0, 0, 90)),
}


def path(g, digits=2):
    parts = g.geoms if hasattr(g, 'geoms') else [g]
    out = []
    for p in parts:
        if not isinstance(p, Shape) or p.area < 0.05:
            continue
        p = orient(p.simplify(0.03))
        for r in [p.exterior, *p.interiors]:
            c = [f'{round(x, digits):g} {round(y, digits):g}' for x, y in list(r.coords)[:-1]]
            out.append('M' + 'L'.join(c) + 'Z')
    return ''.join(out)


def fit(g, pad=1.0, size=24):
    x0, y0, x1, y1 = g.bounds
    s = (size - 2 * pad) / max(x1 - x0, y1 - y0)
    g = af.translate(g, -(x0 + x1) / 2, -(y0 + y1) / 2)
    return af.translate(af.scale(g, s, s, origin=(0, 0)), size / 2, size / 2)


def svg(g, w=24, h=24, color='#ffffff', px=64):
    return (f'<svg xmlns="http://www.w3.org/2000/svg" width="{px * w // h}" height="{px}" viewBox="0 0 {w} {h}">'
            f'<path fill="{color}" d="{path(g)}"/></svg>\n')
