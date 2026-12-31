#!/usr/bin/env python3
"""Şablonlarda ve galeride kullanılan özgün soyut görselleri üretir (telifsiz, tamamı kodla çizilir)."""
import numpy as np, os
from PIL import Image, ImageFilter, ImageDraw
W, H = 1600, 900; out = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'resources', 'gallery')
Y, X = np.mgrid[0:H, 0:W].astype(np.float32); u, v = X / W, Y / H; rng = np.random.default_rng(7)
def hx(s): s = s.lstrip('#'); return np.array([int(s[i:i+2], 16) for i in (0, 2, 4)], np.float32)
def mix(a, b, t): t = np.clip(t, 0, 1)[..., None]; return a * (1 - t) + b * t
def save(n, a, q=86, grain=3):
    a = a + rng.normal(0, grain, (H, W, 1)); Image.fromarray(np.clip(a, 0, 255).astype(np.uint8)).save(f'{out}/{n}.jpg', quality=q, optimize=True, progressive=True)
def ramp(cols, t):
    cols = [hx(c) for c in cols]; t = np.clip(t, 0, 1) * (len(cols) - 1); i = np.minimum(t.astype(int), len(cols) - 2); f = (t - i)[..., None]; c = np.stack(cols); return c[i] * (1 - f) + c[i + 1] * f
def noise(sc, seed, oct=3):
    r = np.random.default_rng(seed); s = np.zeros((H, W), np.float32); amp = 1
    for o in range(oct):
        k = max(2, int(sc * 2 ** o)); g = Image.fromarray(r.random((k, int(k * W / H) + 1)).astype(np.float32)).resize((W, H), Image.BICUBIC); s += amp * np.asarray(g); amp *= .5
    return (s - s.min()) / (s.max() - s.min())
def mesh(n, base, blobs):
    a = np.ones((H, W, 3), np.float32) * hx(base)
    for (x, y, r, c, s) in blobs: a = mix(a, hx(c), s * np.exp(-(((u - x) * W / H) ** 2 + (v - y) ** 2) / (2 * r * r)))
    save(n, a)
def dunes(n, sky, layers, seed, sun=None):
    a = ramp(sky, v)
    if sun: x, y, r, c = sun; d = np.sqrt(((u - x) * W / H) ** 2 + (v - y) ** 2); a = mix(a, hx(c), .5 * np.exp(-(d / (r * 2.6)) ** 2)); a = mix(a, hx(c), np.clip((r - d) * 400, 0, 1))
    r = np.random.default_rng(seed)
    for i, (c1, c2, y0, amp) in enumerate(layers):
        p = r.random(6) * 6.28; line = y0 + amp * (np.sin(u * (2.1 + i * .7) + p[0]) * .6 + np.sin(u * (4.7 + i) + p[1]) * .3 + np.sin(u * 11 + p[2]) * .07); m = np.clip((v - line) * H / 1.6, 0, 1); a = mix(a, mix(np.ones((H, W, 3), np.float32) * hx(c1), hx(c2), (v - line) / .38), m)
    save(n, a)
mesh('akisan-mor', '#1a1040', [(.15, .2, .35, '#ff5fa2', .95), (.8, .15, .4, '#5b5bff', .95), (.6, .85, .38, '#ff9d5c', .8), (.1, .95, .3, '#7a2bff', .9)])
mesh('akisan-okyanus', '#04263a', [(.2, .25, .35, '#19b5a5', .9), (.85, .3, .35, '#0a6cff', .8), (.55, .95, .35, '#b8f3d4', .55), (.0, .9, .3, '#001122', .6)])
mesh('akisan-sabah', '#fff4ea', [(.1, .1, .35, '#ffc7a8', .9), (.85, .2, .35, '#ffd9f0', .9), (.7, .95, .4, '#c7dcff', .9), (.2, .9, .3, '#fff0b8', .9)])
mesh('akisan-orman', '#0c1f17', [(.2, .8, .4, '#1f6b46', .9), (.8, .2, .4, '#9ec957', .65), (.55, .5, .25, '#2e8f6a', .7)])
dunes('dag-safak', ['#1d2b53', '#7e4f8a', '#f08a7b', '#ffd6a5'], [('#8d5a86', '#6c4676', .55, .07), ('#5a3c6b', '#43305a', .66, .07), ('#33264d', '#231a3a', .78, .06), ('#1a1430', '#110d22', .9, .05)], 3, (.68, .46, .07, '#fff1d0'))
dunes('kum-tepeleri', ['#f6e3cd', '#f3d2b3'], [('#e8b48a', '#d99a6c', .45, .08), ('#d98f63', '#c0744a', .6, .09), ('#b9653f', '#97482b', .76, .08), ('#8a3d25', '#6a2a18', .92, .06)], 12, (.25, .24, .09, '#fffaf0'))
dunes('buz-daglari', ['#dfeef7', '#bcd8ea'], [('#9fc4dc', '#86b0cc', .5, .08), ('#6d9dbd', '#4f83a7', .64, .08), ('#386a8f', '#275271', .78, .07), ('#1a3d57', '#102a3e', .92, .05)], 21)
n = noise(3, 5, 2); f = np.abs(((n * 16) % 1) - .5) * 2; a = mix(np.ones((H, W, 3), np.float32) * hx('#0f1b2d'), hx('#5fd0c5'), np.clip(1 - np.abs(f - 1) * 26, 0, 1) * .75); save('topografya', a, grain=1)
n = noise(3, 9, 2); f = np.abs(((n * 13) % 1) - .5) * 2; a = mix(np.ones((H, W, 3), np.float32) * hx('#f4efe6'), hx('#b48a5a'), np.clip(1 - np.abs(f - 1) * 24, 0, 1) * .6); save('topografya-acik', a, grain=1)
# kemerler
def arches(n, bg, cols, seed):
    S = 2; im = Image.new('RGB', (W * S, H * S), bg); d = ImageDraw.Draw(im); r = np.random.default_rng(seed); cw = 200 * S
    for j in range(5):
        for i in range(8):
            x, y = i * cw, j * cw; c = cols[r.integers(len(cols))]; k = r.integers(6); c2 = cols[r.integers(len(cols))]
            if k == 0: d.pieslice([x, y, x + 2 * cw, y + 2 * cw], 180, 270, fill=c)
            elif k == 1: d.pieslice([x - cw, y, x + cw, y + 2 * cw], 270, 360, fill=c)
            elif k == 2: d.rectangle([x, y, x + cw, y + cw], fill=c2); d.ellipse([x + cw * .15, y + cw * .15, x + cw * .85, y + cw * .85], fill=c)
            elif k == 3: d.polygon([(x, y + cw), (x + cw, y + cw), (x + cw, y)], fill=c)
            elif k == 4:
                for q, cc in zip((1, .72, .44), (c, bg, c2)): d.pieslice([x + cw * (1 - q) - 0, y + cw * (1 - q), x + cw * (1 + q), y + cw * (1 + q)], 180, 270, fill=cc)
            else: d.rectangle([x, y, x + cw, y + cw], fill=c)
    save(n, np.asarray(im.resize((W, H), Image.LANCZOS)).astype(np.float32), grain=2)
arches('geometri-sicak', '#f7ead9', ['#e4572e', '#f3a712', '#29335c', '#a8c686', '#f7ead9', '#669bbc'], 4)
arches('geometri-gece', '#12142b', ['#5f4bff', '#ff5d8f', '#1f2350', '#2bd4c0', '#12142b', '#ffc857'], 11)
# dalga çizgileri
a = np.ones((H, W, 3), np.float32) * hx('#0b0f1e'); acc = np.zeros((H, W), np.float32)
for i in range(46):
    yy = .5 + (i - 23) * .011 * np.sin(u * 3.1 + 1) + .22 * np.sin(u * 5 + i * .035) * np.exp(-((u - .55) * 1.8) ** 2); acc += np.exp(-((v - yy) * H / 1.1) ** 2) * (.25 + .75 * i / 46)
a = a + np.clip(acc, 0, 1.4)[..., None] * (ramp(['#5b7cff', '#b06bff', '#ff6fa8'], u) - 10) * .8; save('isik-dalgasi', a, grain=1)
# küreler
def spheres(n, bg, bl):
    a = ramp(bg, v)
    for (x, y, r, c1, c2) in bl:
        d = np.sqrt(((u - x) * W / H) ** 2 + (v - y) ** 2) / r; sh = np.sqrt(((u - x - r * .25) * W / H) ** 2 + (v - y - r * .45) ** 2) / (r * 1.15); a = mix(a, a * .72, np.clip(1 - sh, 0, 1) * 1.2); li = np.clip(1 - np.sqrt(((u - x + r * .22) * W / H) ** 2 + (v - y + r * .4) ** 2) / (r * 1.5), 0, 1); col = mix(np.ones((H, W, 3), np.float32) * hx(c2), hx(c1), li ** 1.1); a = mix(a, col, np.clip((1 - d) * r * H / 1.5, 0, 1))
    save(n, a)
spheres('kureler', ['#eef0ff', '#dfe3fb'], [(.72, .45, .3, '#ffb199', '#ff5a5f'), (.42, .68, .17, '#a9c1ff', '#3d5afe'), (.55, .22, .09, '#fff0b8', '#ffb400'), (.9, .82, .12, '#b8fff0', '#00b8a9')])
spheres('kureler-koyu', ['#161a2c', '#0c0e1a'], [(.7, .5, .32, '#8f7bff', '#2b1f7a'), (.38, .3, .12, '#5ff0dd', '#0d6b66'), (.48, .78, .16, '#ff9ec2', '#8f1f55')])
# bina cephesi
S = 2; im = Image.new('RGB', (W * S, H * S), '#dfe5ee'); d = ImageDraw.Draw(im); r = np.random.default_rng(2)
for (x0, w, y0, c, win) in [(0, 380, 260, '#8fa3bf', '#b8c7dc'), (330, 300, 90, '#5c7597', '#86a0c3'), (600, 420, 200, '#34507a', '#6f90bf'), (980, 290, 40, '#1f3557', '#ffd58a'), (1230, 400, 170, '#4a658c', '#93add0')]:
    d.rectangle([x0 * S, y0 * S, (x0 + w) * S, H * S], fill=c)
    for yy in range(y0 + 24, H, 44):
        for xx in range(x0 + 20, x0 + w - 24, 40):
            if r.random() < .82: d.rectangle([xx * S, yy * S, (xx + 24) * S, (yy + 26) * S], fill=win if r.random() < .8 else '#f4f7fb')
save('sehir', np.asarray(im.resize((W, H), Image.LANCZOS)).astype(np.float32), grain=2)
# yapraklar
S = 2; im = Image.new('RGB', (W * S, H * S), '#eef3e6'); d = ImageDraw.Draw(im, 'RGBA'); r = np.random.default_rng(8)
for i in range(34):
    cx, cy = r.random() * W, r.random() * H; L = 150 + r.random() * 260; ang = r.random() * 6.28; t = np.linspace(0, 1, 40); wd = np.sin(t * np.pi) ** .8 * L * .2; ex, ey = np.cos(ang), np.sin(ang); pts = [((cx + ex * L * a - ey * b) * S, (cy + ey * L * a + ex * b) * S) for a, b in zip(t, wd)] + [((cx + ex * L * a + ey * b) * S, (cy + ey * L * a - ex * b) * S) for a, b in zip(t[::-1], wd[::-1])]
    c = [(47, 107, 79), (122, 162, 92), (193, 211, 154), (30, 74, 58), (226, 178, 98)][r.integers(5)]; d.polygon(pts, fill=c + (225,)); d.line([(cx * S, cy * S), ((cx + ex * L) * S, (cy + ey * L) * S)], fill=(255, 255, 255, 110), width=3)
save('yapraklar', np.asarray(im.resize((W, H), Image.LANCZOS)).astype(np.float32), grain=2)
# kâğıt dokusu
n = noise(60, 3, 3); save('kagit', np.ones((H, W, 3), np.float32) * hx('#f3eee3') + (n[..., None] - .5) * 14, grain=4)
