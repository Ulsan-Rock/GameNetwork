# -*- coding: utf-8 -*-
"""
애니멀 파이터 도트 그래픽 만들기

  python tools/pixelart/make_pixelart.py

모든 그림을 코드로 한 점씩 찍습니다 (16x16 · 8x8).
결과는 Unity 프로젝트의 Assets/Resources/PixelArt/ 에 PNG 로 저장되고,
README 용 미리보기는 docs/pixelart_preview.png 에 저장됩니다.

  캐릭터   char_{rabbit|bear|fox|turtle}_{down|up|side}_{0|1}.png   (side 는 오른쪽, 왼쪽은 뒤집어서 씀)
           char_turtle_shell.png · char_ghost.png
  총알     proj_{rabbit|bear|fox|turtle|env}.png   (8x8)
  아이템   item_{heal|shoes|chili|shield}.png
  타일     tile_{grass|stone|dirt}_{0..3}.png · wall_{grass|stone|dirt}.png
           tile_hole.png · tile_crack.png · tile_storm.png
  기타     shadow.png · marker.png · bubble.png
"""
import os
import random
from PIL import Image

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT = os.path.join(ROOT, "AnimalFighterClient", "Assets", "Resources", "PixelArt")
DOCS = os.path.join(ROOT, "docs")


def hexc(h, a=255):
    h = h.lstrip("#")
    return (int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16), a)


def mix(c, d, t):
    return tuple(int(round(c[i] * (1 - t) + d[i] * t)) for i in range(3)) + (c[3],)


def darker(c, t=0.22):
    return mix(c, (0, 0, 0, 255), t)


def lighter(c, t=0.22):
    return mix(c, (255, 255, 255, 255), t)


OUTLINE = hexc("#2a1d1f")


class Canvas:
    def __init__(self, w=16, h=16):
        self.w, self.h = w, h
        self.px = [[None] * w for _ in range(h)]
        self.out = [[False] * w for _ in range(h)]

    def inside(self, x, y):
        return 0 <= x < self.w and 0 <= y < self.h

    def set(self, x, y, c):
        if self.inside(x, y):
            self.px[y][x] = c
            self.out[y][x] = False

    def get(self, x, y):
        return self.px[y][x] if self.inside(x, y) else None

    def ellipse(self, cx, cy, rx, ry, c):
        for y in range(self.h):
            for x in range(self.w):
                if ((x + 0.5 - cx) / rx) ** 2 + ((y + 0.5 - cy) / ry) ** 2 <= 1.0:
                    self.set(x, y, c)

    def rect(self, x0, y0, x1, y1, c):
        for y in range(y0, y1 + 1):
            for x in range(x0, x1 + 1):
                self.set(x, y, c)

    def tri(self, pts, c):
        (x1, y1), (x2, y2), (x3, y3) = pts

        def sign(ax, ay, bx, by, cx, cy):
            return (ax - cx) * (by - cy) - (bx - cx) * (ay - cy)

        for y in range(self.h):
            for x in range(self.w):
                px, py = x + 0.5, y + 0.5
                d1 = sign(px, py, x1, y1, x2, y2)
                d2 = sign(px, py, x2, y2, x3, y3)
                d3 = sign(px, py, x3, y3, x1, y1)
                neg = d1 < 0 or d2 < 0 or d3 < 0
                pos = d1 > 0 or d2 > 0 or d3 > 0
                if not (neg and pos):
                    self.set(x, y, c)

    def outline(self, c=OUTLINE, diagonal=False):
        add = []
        for y in range(self.h):
            for x in range(self.w):
                if self.px[y][x] is not None:
                    continue
                nb = [(1, 0), (-1, 0), (0, 1), (0, -1)]
                if diagonal:
                    nb += [(1, 1), (-1, 1), (1, -1), (-1, -1)]
                for dx, dy in nb:
                    n = self.get(x + dx, y + dy)
                    if n is not None and not self.out[y + dy][x + dx]:
                        add.append((x, y))
                        break
        for x, y in add:
            self.px[y][x] = c
            self.out[y][x] = True

    def shade(self, dark=0.18, light=0.14):
        """아래쪽 가장자리는 어둡게, 위쪽 가장자리는 밝게 — 입체감"""
        new = [row[:] for row in self.px]
        for y in range(self.h):
            for x in range(self.w):
                c = self.px[y][x]
                if c is None or self.out[y][x]:
                    continue
                below = self.get(x, y + 1)
                above = self.get(x, y - 1)
                if below is None or (self.inside(x, y + 1) and self.out[y + 1][x]) or y == self.h - 1:
                    new[y][x] = darker(c, dark)
                elif above is None or (self.inside(x, y - 1) and self.out[y - 1][x]):
                    new[y][x] = lighter(c, light)
        self.px = new

    def flip(self):
        c = Canvas(self.w, self.h)
        for y in range(self.h):
            for x in range(self.w):
                c.px[y][x] = self.px[y][self.w - 1 - x]
                c.out[y][x] = self.out[y][self.w - 1 - x]
        return c

    def image(self):
        img = Image.new("RGBA", (self.w, self.h), (0, 0, 0, 0))
        for y in range(self.h):
            for x in range(self.w):
                c = self.px[y][x]
                if c is not None:
                    img.putpixel((x, y), c)
        return img


SPRITES = {}   # 이름 → Image


def save(name, canvas):
    SPRITES[name] = canvas.image() if isinstance(canvas, Canvas) else canvas


# ═══════════════════════════════════════════════
#  캐릭터
# ═══════════════════════════════════════════════
EYE = hexc("#1b1416")
WHITE = hexc("#ffffff")


def feet(c, frame, color, xs=(5.5, 10.5), y=13.6):
    """발 두 개 — frame 1 은 한쪽 발을 들어 걷는 느낌"""
    l, r = xs
    if frame == 0:
        c.ellipse(l, y, 1.4, 1.0, color)
        c.ellipse(r, y, 1.4, 1.0, color)
    else:
        c.ellipse(l + 0.6, y - 0.6, 1.4, 1.0, color)
        c.ellipse(r - 0.6, y, 1.4, 1.0, color)


# ── 토끼 ──
R_BODY = hexc("#f5efe6")
R_SHADE = hexc("#d9cbbd")
R_PINK = hexc("#f4a6b8")
R_NOSE = hexc("#e8657f")


def rabbit(view, frame):
    c = Canvas()
    if view in ("down", "up"):
        c.ellipse(5.6, 3.6, 1.35, 3.4, R_BODY)          # 귀
        c.ellipse(10.4, 3.6, 1.35, 3.4, R_BODY)
        feet(c, frame, R_SHADE, (5.8, 10.2), 13.8)
        c.ellipse(8, 11.4, 4.0, 2.9, R_BODY)            # 몸
        c.ellipse(8, 7.6, 4.6, 3.6, R_BODY)             # 머리
        c.outline()
        c.shade()
        if view == "down":
            for y in (2, 3, 4):
                c.set(5, y, R_PINK); c.set(10, y, R_PINK)
            c.set(6, 7, EYE); c.set(9, 7, EYE)
            c.set(6, 6, WHITE) if False else None
            c.set(7, 8, R_NOSE); c.set(8, 8, R_NOSE)
            c.set(4, 9, R_PINK); c.set(11, 9, R_PINK)
        else:
            c.ellipse(8, 12.6, 1.3, 1.0, WHITE)         # 꼬리
            c.set(8, 12, lighter(WHITE, 0))
    else:  # side — 오른쪽을 봄
        c.ellipse(7.2, 3.4, 1.3, 3.3, R_BODY)           # 귀 (뒤)
        c.ellipse(9.0, 3.2, 1.3, 3.2, R_BODY)           # 귀 (앞)
        feet(c, frame, R_SHADE, (6.0, 9.6), 13.8)
        c.ellipse(7.0, 11.2, 4.4, 2.9, R_BODY)          # 몸
        c.ellipse(9.4, 7.6, 3.8, 3.4, R_BODY)           # 머리
        c.ellipse(2.8, 10.6, 1.3, 1.2, WHITE)           # 꼬리
        c.outline()
        c.shade()
        for y in (1, 2, 3, 4):
            c.set(9, y, R_PINK)
        c.set(11, 7, EYE)
        c.set(13, 8, R_NOSE)
        c.set(11, 9, R_PINK)
    return c


# ── 곰 ──
B_BODY = hexc("#9b6a43")
B_DARK = hexc("#6e4529")
B_MUZ = hexc("#e2c49b")


def bear(view, frame):
    c = Canvas()
    if view in ("down", "up"):
        c.ellipse(4.4, 3.6, 1.9, 1.9, B_BODY)           # 귀
        c.ellipse(11.6, 3.6, 1.9, 1.9, B_BODY)
        feet(c, frame, B_DARK, (5.4, 10.6), 13.9)
        c.ellipse(8, 11.4, 5.2, 3.1, B_BODY)            # 몸 (크게)
        c.ellipse(8, 7.4, 5.0, 3.9, B_BODY)             # 머리
        c.outline()
        c.shade()
        if view == "down":
            c.set(4, 3, B_MUZ); c.set(11, 3, B_MUZ)     # 귀 안쪽
            c.ellipse(8, 9.0, 2.2, 1.5, B_MUZ)          # 주둥이
            c.set(7, 8, EYE); c.set(8, 8, EYE)          # 코
            c.set(5, 6, EYE); c.set(10, 6, EYE)         # 눈
            c.set(7, 9, B_DARK); c.set(8, 9, B_DARK) if False else None
        else:
            c.ellipse(8, 12.4, 1.2, 1.0, B_DARK)        # 꼬리
    else:
        c.ellipse(7.2, 3.6, 1.8, 1.8, B_BODY)           # 귀
        feet(c, frame, B_DARK, (5.6, 9.8), 13.9)
        c.ellipse(6.8, 11.2, 5.0, 3.0, B_BODY)
        c.ellipse(9.2, 7.4, 4.2, 3.7, B_BODY)
        c.ellipse(12.6, 8.4, 1.9, 1.5, B_BODY)          # 주둥이 앞으로
        c.outline()
        c.shade()
        c.set(7, 3, B_MUZ)
        c.ellipse(12.8, 8.6, 1.4, 1.0, B_MUZ)
        c.set(14, 8, EYE)                               # 코
        c.set(10, 6, EYE)                               # 눈
    return c


# ── 여우 ──
F_BODY = hexc("#ef7a2a")
F_LIGHT = hexc("#fff3e3")
F_DARK = hexc("#3a2620")


def fox(view, frame):
    c = Canvas()
    if view in ("down", "up"):
        if view == "down":
            c.ellipse(13.0, 11.0, 2.0, 2.6, F_BODY)     # 꼬리가 옆으로 보임
        c.tri([(3.0, 6.0), (4.6, 0.8), (7.0, 4.6)], F_BODY)     # 귀
        c.tri([(13.0, 6.0), (11.4, 0.8), (9.0, 4.6)], F_BODY)
        feet(c, frame, F_DARK, (5.8, 10.2), 13.9)
        c.ellipse(8, 11.4, 3.8, 2.9, F_BODY)
        c.ellipse(8, 7.4, 4.8, 3.5, F_BODY)
        if view == "up":
            c.ellipse(8, 12.8, 2.2, 2.2, F_BODY)        # 꼬리 (뒤)
        c.outline()
        c.shade()
        c.set(4, 2, F_DARK); c.set(11, 2, F_DARK)       # 귀 끝
        if view == "down":
            c.ellipse(8, 9.0, 3.0, 1.6, F_LIGHT)        # 흰 뺨
            c.ellipse(8, 11.8, 2.0, 1.8, F_LIGHT)       # 흰 가슴
            c.set(5, 7, EYE); c.set(10, 7, EYE)
            c.set(7, 9, EYE); c.set(8, 9, EYE)          # 코
            c.set(13, 9, F_LIGHT) if False else None
        else:
            c.set(8, 14, F_LIGHT); c.set(7, 14, F_LIGHT)    # 꼬리 끝
    else:
        c.ellipse(2.8, 9.6, 2.2, 2.6, F_BODY)           # 꼬리
        c.tri([(8.2, 5.4), (9.2, 0.8), (11.4, 4.6)], F_BODY)    # 귀
        feet(c, frame, F_DARK, (6.0, 9.6), 13.9)
        c.ellipse(7.0, 11.2, 4.0, 2.7, F_BODY)
        c.ellipse(9.6, 7.4, 3.6, 3.2, F_BODY)
        c.tri([(11.0, 6.4), (15.4, 8.6), (11.0, 9.8)], F_BODY)  # 주둥이
        c.outline()
        c.shade()
        c.set(9, 2, F_DARK)
        c.set(1, 8, F_LIGHT); c.set(1, 9, F_LIGHT); c.set(2, 7, F_LIGHT)   # 꼬리 끝
        c.ellipse(11.4, 9.2, 2.0, 1.0, F_LIGHT)         # 흰 턱
        c.set(14, 8, EYE)                               # 코
        c.set(11, 6, EYE)                               # 눈
    return c


# ── 거북 ──
T_SKIN = hexc("#8fd16a")
T_SHELL = hexc("#3f8a3a")
T_RIM = hexc("#c9a35a")
T_PAT = hexc("#2c6a2b")


def turtle(view, frame):
    c = Canvas()
    if view in ("down", "up"):
        feet(c, frame, T_SKIN, (4.4, 11.6), 12.8)
        c.ellipse(4.0, 9.0, 1.4, 1.2, T_SKIN)           # 앞발
        c.ellipse(12.0, 9.0, 1.4, 1.2, T_SKIN)
        if view == "down":
            c.ellipse(8, 10.2, 5.4, 4.2, T_SHELL)       # 등껍질
            c.ellipse(8, 5.6, 3.3, 3.1, T_SKIN)         # 머리 (앞)
        else:
            c.ellipse(8, 4.6, 2.4, 2.0, T_SKIN)         # 머리 (뒤 — 조금만)
            c.ellipse(8, 9.6, 5.6, 4.6, T_SHELL)
            c.ellipse(8, 14.4, 1.0, 1.0, T_SKIN)        # 꼬리
        c.outline()
        c.shade()
        if view == "down":
            c.set(6, 5, EYE); c.set(9, 5, EYE)
            c.set(7, 7, darker(T_SKIN, 0.35)); c.set(8, 7, darker(T_SKIN, 0.35))
            for x in range(4, 12):
                c.set(x, 13, T_RIM) if c.get(x, 13) not in (None, OUTLINE) else None
            c.set(7, 10, T_PAT); c.set(8, 10, T_PAT); c.set(5, 11, T_PAT); c.set(10, 11, T_PAT)
        else:
            for (x, y) in [(7, 8), (8, 8), (6, 9), (9, 9), (7, 11), (8, 11), (5, 11), (10, 11), (4, 9), (11, 9)]:
                c.set(x, y, T_PAT)
    else:
        feet(c, frame, T_SKIN, (4.6, 10.6), 13.2)
        c.ellipse(13.0, 8.4, 2.4, 2.1, T_SKIN)          # 머리 (앞으로)
        c.ellipse(7.4, 10.0, 5.6, 3.8, T_SHELL)         # 등껍질
        c.ellipse(1.6, 11.2, 1.0, 0.8, T_SKIN)          # 꼬리
        c.outline()
        c.shade()
        c.set(14, 7, EYE)
        for x in range(3, 13):
            if c.get(x, 12) not in (None, OUTLINE):
                c.set(x, 12, T_RIM)
        for (x, y) in [(6, 8), (7, 8), (8, 9), (5, 10), (9, 10), (7, 10)]:
            c.set(x, y, T_PAT)
    return c


def turtle_shell():
    c = Canvas()
    c.ellipse(8, 9.4, 6.0, 4.6, T_SHELL)
    c.outline()
    c.shade()
    for (x, y) in [(7, 7), (8, 7), (6, 8), (9, 8), (5, 10), (10, 10), (7, 10), (8, 10), (4, 9), (11, 9)]:
        c.set(x, y, T_PAT)
    for x in range(3, 13):
        if c.get(x, 12) not in (None, OUTLINE):
            c.set(x, 12, T_RIM)
    return c


def ghost():
    c = Canvas()
    G = hexc("#e9edf7", 220)
    c.ellipse(8, 6.6, 4.6, 4.6, G)
    c.rect(4, 7, 11, 12, G)
    for x in (4, 7, 10):                                # 아래 물결
        c.set(x, 13, G); c.set(x + 1, 13, G)
    c.outline(hexc("#5b6278", 230))
    c.set(6, 6, EYE); c.set(9, 6, EYE)
    c.set(7, 9, hexc("#5b6278")); c.set(8, 9, hexc("#5b6278"))
    return c


CHARS = {"rabbit": rabbit, "bear": bear, "fox": fox, "turtle": turtle}
for name, fn in CHARS.items():
    for view in ("down", "up", "side"):
        for frame in (0, 1):
            save(f"char_{name}_{view}_{frame}", fn(view, frame))
save("char_turtle_shell", turtle_shell())
save("char_ghost", ghost())


# ═══════════════════════════════════════════════
#  총알 (8x8) — 캐릭터마다 다른 모양
# ═══════════════════════════════════════════════
def proj_rabbit():                                      # 당근 — 오른쪽을 향함 (클라가 날아가는 방향으로 돌림)
    c = Canvas(8, 8)
    c.tri([(7.0, 4.0), (2.0, 2.2), (2.0, 5.8)], hexc("#ff8a2a"))
    c.outline()
    c.set(0, 3, hexc("#5cc94a")); c.set(0, 4, hexc("#5cc94a")); c.set(0, 2, hexc("#3e9e35")); c.set(0, 5, hexc("#3e9e35"))
    return c


def proj_bear():                                        # 꿀방울
    c = Canvas(8, 8)
    c.ellipse(4, 4.6, 2.4, 2.4, hexc("#ffc23a"))
    c.tri([(4, 0.8), (2.2, 4), (5.8, 4)], hexc("#ffc23a"))
    c.outline()
    c.set(3, 3, hexc("#fff3c4"))
    return c


def proj_fox():                                         # 불꽃
    c = Canvas(8, 8)
    c.ellipse(4, 4, 3.0, 3.0, hexc("#ff5a1f"))
    c.ellipse(4, 4, 1.8, 1.8, hexc("#ffd23a"))
    c.set(4, 4, hexc("#fff6c0"))
    c.outline(hexc("#7a1d0e"))
    return c


def proj_turtle():                                      # 물방울
    c = Canvas(8, 8)
    c.ellipse(4, 4, 2.8, 2.8, hexc("#5ac8ff"))
    c.outline(hexc("#1d4f7a"))
    c.set(3, 3, WHITE); c.set(2, 4, hexc("#bfeaff"))
    return c


def proj_env():                                         # 맵 총알 — 보라 구슬
    c = Canvas(8, 8)
    c.ellipse(4, 4, 3.0, 3.0, hexc("#b45cff"))
    c.ellipse(4, 4, 1.6, 1.6, hexc("#e2b8ff"))
    c.outline(hexc("#3a1660"))
    return c


save("proj_rabbit", proj_rabbit())
save("proj_bear", proj_bear())
save("proj_fox", proj_fox())
save("proj_turtle", proj_turtle())
save("proj_env", proj_env())


# ═══════════════════════════════════════════════
#  아이템 (16x16)
# ═══════════════════════════════════════════════
def item_heal():
    c = Canvas()
    c.rect(3, 4, 12, 12, hexc("#f7f7f7"))
    c.rect(6, 2, 9, 3, hexc("#d9d9d9"))                 # 손잡이
    c.outline()
    c.shade(0.12, 0.0)
    green = hexc("#2fb34f")
    c.rect(7, 5, 8, 11, green)
    c.rect(4, 7, 11, 8, green)
    return c


def item_shoes():
    c = Canvas()
    body = hexc("#3fb8e8")
    c.rect(4, 3, 8, 10, body)                           # 목
    c.ellipse(8.4, 11.2, 5.4, 2.4, body)                # 발
    c.outline()
    c.shade()
    c.rect(3, 13, 13, 13, hexc("#f2f2f2"))              # 밑창
    c.set(5, 5, WHITE); c.set(6, 6, WHITE); c.set(5, 7, WHITE)   # 끈
    c.set(1, 6, hexc("#fff38a")); c.set(1, 9, hexc("#fff38a")); c.set(0, 8, hexc("#fff38a"))  # 속도선
    return c


def item_chili():
    c = Canvas()
    red = hexc("#e8321f")
    c.ellipse(8.6, 8.2, 3.0, 3.6, red)
    c.tri([(6.0, 9.0), (11.0, 9.0), (6.0, 15.0)], red)
    c.rect(8, 2, 9, 4, hexc("#3e9e35"))                 # 꼭지
    c.rect(6, 4, 11, 4, hexc("#3e9e35"))
    c.outline()
    c.shade()
    c.set(7, 7, hexc("#ff9a8a")); c.set(7, 8, hexc("#ff9a8a"))
    return c


def item_shield():
    c = Canvas()
    blue = hexc("#3d6fe0")
    c.rect(3, 2, 12, 8, blue)
    c.tri([(3.0, 8.0), (13.0, 8.0), (8.0, 15.2)], blue)
    c.outline()
    c.shade()
    gold = hexc("#ffd34a")
    star = ["...##...",
            "...##...",
            "########",
            ".######.",
            "..####..",
            ".##..##.",
            "##....##"]
    for yy, row in enumerate(star):
        for xx, ch in enumerate(row):
            if ch == "#":
                c.set(4 + xx, 4 + yy, gold)
    return c


save("item_heal", item_heal())
save("item_shoes", item_shoes())
save("item_chili", item_chili())
save("item_shield", item_shield())


# ═══════════════════════════════════════════════
#  타일 (16x16)
# ═══════════════════════════════════════════════
def noise_tile(base, spots, seed, extra=None):
    rnd = random.Random(seed)
    img = Image.new("RGBA", (16, 16), base)
    for _ in range(spots):
        x, y = rnd.randrange(16), rnd.randrange(16)
        img.putpixel((x, y), rnd.choice(extra))
    return img


GRASS = hexc("#5e9e48")
GRASS_SPOTS = [hexc("#6fb256"), hexc("#4f8a3d"), hexc("#7cc15f")]


def grass(i):
    img = noise_tile(GRASS, 22, 100 + i, GRASS_SPOTS)
    rnd = random.Random(200 + i)
    for _ in range(3):                                  # 풀잎
        x, y = rnd.randrange(1, 15), rnd.randrange(2, 15)
        img.putpixel((x, y), hexc("#86cc66")); img.putpixel((x, y - 1), hexc("#86cc66"))
    if i == 3:                                          # 꽃
        for (x, y, col) in [(4, 4, "#ffe36a"), (11, 10, "#ff9ad0"), (7, 12, "#ffffff")]:
            img.putpixel((x, y), hexc(col))
            for dx, dy in [(1, 0), (-1, 0), (0, 1), (0, -1)]:
                img.putpixel((x + dx, y + dy), hexc("#ffffff") if col != "#ffffff" else hexc("#ffe36a"))
    return img


STONE = hexc("#8a8f99")


def stone(i):
    img = Image.new("RGBA", (16, 16), STONE)
    mortar = hexc("#6b7079")
    for x in range(16):
        img.putpixel((x, 7), mortar); img.putpixel((x, 15), mortar)
    off = 4 if i % 2 else 0
    for y in range(0, 7):
        img.putpixel(((7 + off) % 16, y), mortar)
    for y in range(8, 15):
        img.putpixel(((15 + off) % 16, y), mortar)
    rnd = random.Random(300 + i)
    for _ in range(14):
        x, y = rnd.randrange(16), rnd.randrange(16)
        if img.getpixel((x, y)) == STONE:
            img.putpixel((x, y), rnd.choice([hexc("#9aa0aa"), hexc("#7e838d")]))
    for x in range(16):                                 # 벽돌 윗면 밝게
        if img.getpixel((x, 0)) == STONE: img.putpixel((x, 0), hexc("#a3a8b2"))
        if img.getpixel((x, 8)) == STONE: img.putpixel((x, 8), hexc("#a3a8b2"))
    return img


DIRT = hexc("#a0703f")


def dirt(i):
    img = noise_tile(DIRT, 26, 400 + i, [hexc("#b07e4a"), hexc("#8a5f34"), hexc("#94683a")])
    rnd = random.Random(500 + i)
    for _ in range(2):                                  # 자갈
        x, y = rnd.randrange(1, 14), rnd.randrange(1, 14)
        img.putpixel((x, y), hexc("#c9b8a0")); img.putpixel((x + 1, y), hexc("#a8977f"))
    return img


def wall(theme):
    if theme == "grass":                                # 덤불
        img = Image.new("RGBA", (16, 16), hexc("#2f6b2a"))
        rnd = random.Random(700)
        for _ in range(60):
            x, y = rnd.randrange(16), rnd.randrange(16)
            img.putpixel((x, y), rnd.choice([hexc("#3c8335"), hexc("#265a22"), hexc("#4a9a40")]))
        for x in range(16):
            img.putpixel((x, 0), hexc("#5bb04e"))
        return img
    if theme == "stone":                                # 큰 벽돌
        img = Image.new("RGBA", (16, 16), hexc("#5a5e68"))
        m = hexc("#3e414a")
        for x in range(16):
            img.putpixel((x, 7), m); img.putpixel((x, 15), m)
        for y in range(7):
            img.putpixel((8, y), m)
        for y in range(8, 15):
            img.putpixel((0, y), m)
        for x in range(16):
            if img.getpixel((x, 0)) != m: img.putpixel((x, 0), hexc("#737884"))
            if img.getpixel((x, 8)) != m: img.putpixel((x, 8), hexc("#737884"))
        return img
    img = Image.new("RGBA", (16, 16), hexc("#6b5038"))  # 바위
    c = Canvas()
    c.ellipse(5, 6, 4.5, 4.0, hexc("#8a7a6a"))
    c.ellipse(11.5, 10.5, 4.2, 4.0, hexc("#7a6a5a"))
    c.outline(hexc("#3a2c20"))
    c.shade()
    img.alpha_composite(c.image())
    return img


def hole():
    img = Image.new("RGBA", (16, 16), hexc("#0b0b10"))
    rim = hexc("#3a2a1e")
    for x in range(16):
        img.putpixel((x, 0), rim); img.putpixel((x, 1), hexc("#21160f"))
    for y in range(16):
        img.putpixel((0, y), hexc("#17120e")); img.putpixel((15, y), hexc("#17120e"))
    for (x, y) in [(5, 6), (11, 9), (8, 12), (3, 11)]:
        img.putpixel((x, y), hexc("#16161f"))
    return img


def crack():
    img = Image.new("RGBA", (16, 16), (0, 0, 0, 0))
    col = hexc("#2a1a10", 255)
    path = [(8, 1), (8, 2), (7, 3), (7, 4), (8, 5), (9, 6), (8, 7), (7, 8), (6, 9), (6, 10), (7, 11), (8, 12), (8, 13), (9, 14)]
    side = [(10, 6), (11, 5), (12, 5), (13, 4), (5, 8), (4, 7), (3, 7), (6, 12), (5, 13)]
    for p in path + side:
        img.putpixel(p, col)
    glow = hexc("#ff9a3a", 120)
    for (x, y) in path[::2]:
        if x + 1 < 16 and img.getpixel((x + 1, y))[3] == 0:
            img.putpixel((x + 1, y), glow)
    return img


def storm():
    # 자기장 칸 — 풀밭 · 돌 · 흙 어디에 깔려도 "위험" 으로 보이게 진한 자주빛 빨강 + 빗금
    #   (처음엔 옅은 빨강이었는데 풀밭 위에서 흙색처럼 보여서 진하게)
    img = Image.new("RGBA", (16, 16), (150, 20, 90, 150))
    for i in range(-16, 16, 4):                         # 빗금
        for t in range(16):
            x, y = i + t, t
            if 0 <= x < 16:
                img.putpixel((x, y), (255, 60, 120, 200))
    return img


for i in range(4):
    save(f"tile_grass_{i}", grass(i))
    save(f"tile_stone_{i}", stone(i))
    save(f"tile_dirt_{i}", dirt(i))
for t in ("grass", "stone", "dirt"):
    save(f"wall_{t}", wall(t))
save("tile_hole", hole())
save("tile_crack", crack())
save("tile_storm", storm())


# ═══════════════════════════════════════════════
#  기타
# ═══════════════════════════════════════════════
def shadow():
    c = Canvas()
    c.ellipse(8, 14.0, 5.6, 1.7, (0, 0, 0, 90))
    return c


def marker():                                           # 내 캐릭터 머리 위 ▼
    c = Canvas(8, 8)
    c.tri([(0.5, 1.0), (7.5, 1.0), (4.0, 6.5)], hexc("#ffe94d"))
    c.outline(hexc("#6b5300"))
    return c


def bubble():                                           # 방패 보호막
    c = Canvas()
    for y in range(16):
        for x in range(16):
            d = ((x + 0.5 - 8) ** 2 + (y + 0.5 - 8) ** 2) ** 0.5
            if 6.2 <= d <= 7.6:
                c.set(x, y, (120, 180, 255, 200))
            elif d < 6.2:
                c.set(x, y, (120, 180, 255, 45))
    c.set(5, 4, (255, 255, 255, 220)); c.set(4, 5, (255, 255, 255, 220))
    return c


save("shadow", shadow())
save("marker", marker())
save("bubble", bubble())


# ═══════════════════════════════════════════════
#  저장 + 미리보기
# ═══════════════════════════════════════════════
# ═══════════════════════════════════════════════
#  Unity 가져오기 설정 (.meta)
#    스프라이트 · 점 필터(흐려지지 않게) · 압축 안 함 · 16픽셀 = 1칸
#    GUID 는 파일 이름으로 정해서 다시 만들어도 같게
# ═══════════════════════════════════════════════
import uuid

META_TEMPLATE = """fileFormatVersion: 2
guid: {guid}
TextureImporter:
  internalIDToNameTable: []
  externalObjects: {{}}
  serializedVersion: 13
  mipmaps:
    mipMapMode: 0
    enableMipMap: 0
    sRGBTexture: 1
    linearTexture: 0
    fadeOut: 0
    borderMipMap: 0
    mipMapsPreserveCoverage: 0
    alphaTestReferenceValue: 0.5
    mipMapFadeDistanceStart: 1
    mipMapFadeDistanceEnd: 3
  bumpmap:
    convertToNormalMap: 0
    externalNormalMap: 0
    heightScale: 0.25
    normalMapFilter: 0
    flipGreenChannel: 0
  isReadable: 0
  streamingMipmaps: 0
  streamingMipmapsPriority: 0
  vTOnly: 0
  ignoreMipmapLimit: 0
  grayScaleToAlpha: 0
  generateCubemap: 6
  cubemapConvolution: 0
  seamlessCubemap: 0
  textureFormat: 1
  maxTextureSize: 2048
  textureSettings:
    serializedVersion: 2
    filterMode: 0
    aniso: 1
    mipBias: 0
    wrapU: 1
    wrapV: 1
    wrapW: 1
  nPOTScale: 0
  lightmap: 0
  compressionQuality: 50
  spriteMode: 1
  spriteExtrude: 1
  spriteMeshType: 0
  alignment: 0
  spritePivot: {{x: 0.5, y: 0.5}}
  spritePixelsToUnits: 16
  spriteBorder: {{x: 0, y: 0, z: 0, w: 0}}
  spriteGenerateFallbackPhysicsShape: 0
  alphaUsage: 1
  alphaIsTransparency: 1
  spriteTessellationDetail: -1
  textureType: 8
  textureShape: 1
  singleChannelComponent: 0
  flipbookRows: 1
  flipbookColumns: 1
  maxTextureSizeSet: 0
  compressionQualitySet: 0
  textureFormatSet: 0
  ignorePngGamma: 0
  applyGammaDecoding: 0
  swizzle: 50462976
  cookieLightType: 0
  platformSettings:
  - serializedVersion: 4
    buildTarget: DefaultTexturePlatform
    maxTextureSize: 2048
    resizeAlgorithm: 0
    textureFormat: -1
    textureCompression: 0
    compressionQuality: 50
    crunchedCompression: 0
    allowsAlphaSplitting: 0
    overridden: 0
    ignorePlatformSupport: 0
    androidETC2FallbackOverride: 0
    forceMaximumCompressionQuality_BC6H_BC7: 0
  - serializedVersion: 4
    buildTarget: Standalone
    maxTextureSize: 2048
    resizeAlgorithm: 0
    textureFormat: -1
    textureCompression: 0
    compressionQuality: 50
    crunchedCompression: 0
    allowsAlphaSplitting: 0
    overridden: 0
    ignorePlatformSupport: 0
    androidETC2FallbackOverride: 0
    forceMaximumCompressionQuality_BC6H_BC7: 0
  spriteSheet:
    serializedVersion: 2
    sprites: []
    outline: []
    customData: 
    physicsShape: []
    bones: []
    spriteID: 5e97eb03825dee720800000000000000
    internalID: 0
    vertices: []
    indices: 
    edges: []
    weights: []
    secondaryTextures: []
    spriteCustomMetadata:
      entries: []
    nameFileIdTable: {{}}
  mipmapLimitGroupName: 
  pSDRemoveMatte: 0
  userData: 
  assetBundleName: 
  assetBundleVariant: 
"""

FOLDER_META = """fileFormatVersion: 2
guid: {guid}
folderAsset: yes
DefaultImporter:
  externalObjects: {{}}
  userData: 
  assetBundleName: 
  assetBundleVariant: 
"""


def guid_for(name):
    return uuid.uuid5(uuid.NAMESPACE_URL, "animalfighter/pixelart/" + name).hex


def write_meta(path, name):
    with open(path + ".meta", "w", encoding="utf-8", newline="\n") as f:
        f.write(META_TEMPLATE.format(guid=guid_for(name)))


def write_folder_meta(folder):
    meta = folder.rstrip("/\\") + ".meta"
    if os.path.exists(meta):
        return
    with open(meta, "w", encoding="utf-8", newline="\n") as f:
        f.write(FOLDER_META.format(guid=guid_for("folder/" + os.path.basename(folder))))


def main():
    os.makedirs(OUT, exist_ok=True)
    os.makedirs(DOCS, exist_ok=True)
    for name, img in SPRITES.items():
        img.save(os.path.join(OUT, name + ".png"))
        write_meta(os.path.join(OUT, name + ".png"), name)
    write_folder_meta(os.path.dirname(OUT))   # Resources
    write_folder_meta(OUT)                    # PixelArt

    # 미리보기 — 8배 확대
    S = 8
    rows = [
        [f"char_{n}_{v}_{f}" for n in ("rabbit", "bear") for v in ("down", "side", "up") for f in (0, 1)],
        [f"char_{n}_{v}_{f}" for n in ("fox", "turtle") for v in ("down", "side", "up") for f in (0, 1)],
        ["char_turtle_shell", "char_ghost", "item_heal", "item_shoes", "item_chili", "item_shield",
         "proj_rabbit", "proj_bear", "proj_fox", "proj_turtle", "proj_env", "marker"],
        [f"tile_grass_{i}" for i in range(4)] + ["wall_grass"] + [f"tile_stone_{i}" for i in range(2)] + ["wall_stone"]
        + [f"tile_dirt_{i}" for i in range(2)] + ["wall_dirt", "tile_hole"],
        ["tile_crack", "tile_storm", "bubble", "shadow"],
    ]
    cols = max(len(r) for r in rows)
    cell = 16 * S + 8
    sheet = Image.new("RGBA", (cols * cell + 8, len(rows) * cell + 8), hexc("#1d2233"))
    for ry, row in enumerate(rows):
        for rx, name in enumerate(row):
            img = SPRITES[name]
            big = img.resize((img.width * S, img.height * S), Image.NEAREST)
            bg = Image.new("RGBA", (16 * S, 16 * S), hexc("#2a3047"))
            ox = (16 * S - big.width) // 2
            oy = (16 * S - big.height) // 2
            bg.alpha_composite(big, (ox, oy))
            sheet.alpha_composite(bg, (8 + rx * cell, 8 + ry * cell))
    sheet.save(os.path.join(DOCS, "pixelart_preview.png"))

    # 예시 장면 — 자기장 맵 일부에 캐릭터 · 아이템 · 총알
    W, H = 12, 7
    scene = Image.new("RGBA", (W * 16, H * 16))
    rnd = random.Random(9)
    for y in range(H):
        for x in range(W):
            t = SPRITES[f"tile_grass_{rnd.choice([0, 0, 0, 1, 1, 2, 2, 3])}"] if 0 < x < W - 1 and 0 < y < H - 1 else SPRITES["wall_grass"]
            scene.alpha_composite(t, (x * 16, y * 16))
    for x in range(1, W - 1):
        scene.alpha_composite(SPRITES["tile_storm"], (x * 16, 1 * 16))
    for (name, x, y) in [("char_rabbit_side_0", 2, 3), ("char_bear_down_1", 8, 2), ("char_fox_side_0", 6, 5),
                         ("char_turtle_up_0", 9, 4), ("item_shield", 4, 2), ("item_chili", 10, 5)]:
        scene.alpha_composite(SPRITES["shadow"], (x * 16, y * 16))
        scene.alpha_composite(SPRITES[name], (x * 16, y * 16))
    for (name, x, y) in [("proj_rabbit", 3.6, 3.25), ("proj_fox", 7.6, 5.25), ("proj_env", 5.2, 1.3)]:
        scene.alpha_composite(SPRITES[name], (int(x * 16), int(y * 16)))
    scene = scene.resize((scene.width * 4, scene.height * 4), Image.NEAREST)
    scene.save(os.path.join(DOCS, "pixelart_scene.png"))

    print(f"{len(SPRITES)}개 저장 → {OUT}")


if __name__ == "__main__":
    main()
