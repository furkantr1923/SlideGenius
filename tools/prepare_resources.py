#!/usr/bin/env python3
"""Kaynak hazırlama betiği: Lucide ikonları, OOXML şekil tanımları, yazı tipleri ve sözlükler.
Kullanım: python3 tools/prepare_resources.py <indirilen-paketler-klasörü>"""
import sys, json, os, re, shutil, gzip
import xml.etree.ElementTree as ET
src, root = sys.argv[1], os.path.join(os.path.dirname(os.path.abspath(__file__)), '..')
out = os.path.join(root, 'resources')

# --- ikonlar -> tek biçimli path verisi
def n(v):
    s = f'{float(v):.3f}'.rstrip('0').rstrip('.')
    return s or '0'
def topath(tag, a):
    g = lambda k, d=0: float(a.get(k, d))
    if tag == 'path':
        d = a['d'].strip()   # parçalar birleşince göreli başlangıç kaymasın diye ilk nokta mutlak yapılır
        m = re.match(r'm\s*(-?[\d.]*\d)[\s,]*(-?\.?\d[\d.]*|-\.\d+)(.*)', d, re.S)
        if not m: return d
        rest = m[3].lstrip(' ,'); return f'M{m[1]} {m[2]}' + (('l' if rest[:1] in '-.0123456789' and rest else '') + rest)
    if tag == 'line': return f"M{n(g('x1'))} {n(g('y1'))}L{n(g('x2'))} {n(g('y2'))}"
    if tag in ('polyline', 'polygon'):
        p = re.split(r'[ ,]+', a['points'].strip())
        pts = [f'{n(p[i])} {n(p[i+1])}' for i in range(0, len(p)-1, 2)]
        return 'M' + 'L'.join(pts) + ('Z' if tag == 'polygon' else '')
    if tag in ('circle', 'ellipse'):
        cx, cy = g('cx'), g('cy'); rx = g('rx', a.get('r', 0)); ry = g('ry', a.get('r', 0))
        return f"M{n(cx-rx)} {n(cy)}A{n(rx)} {n(ry)} 0 1 0 {n(cx+rx)} {n(cy)}A{n(rx)} {n(ry)} 0 1 0 {n(cx-rx)} {n(cy)}Z"
    if tag == 'rect':
        x, y, w, h = g('x'), g('y'), g('width'), g('height'); r = g('rx', a.get('ry', 0)); r = min(r, w/2, h/2)
        if r <= 0: return f'M{n(x)} {n(y)}H{n(x+w)}V{n(y+h)}H{n(x)}Z'
        A = lambda dx, dy: f'A{n(r)} {n(r)} 0 0 1 {n(dx)} {n(dy)}'
        return f'M{n(x+r)} {n(y)}H{n(x+w-r)}{A(x+w,y+r)}V{n(y+h-r)}{A(x+w-r,y+h)}H{n(x+r)}{A(x,y+h-r)}V{n(y+r)}{A(x+r,y)}Z'
    raise ValueError(tag)
nodes = json.load(open(f'{src}/lucide/icon-nodes.json')); tags = json.load(open(f'{src}/lucide/tags.json'))
icons = {}
for name, els in sorted(nodes.items()):
    icons[name] = {'d': ' '.join(topath(t, a) for t, a, *_ in els), 't': tags.get(name, [])[:14]}
# icon-nodes.json'da bulunmayanlar SVG dosyasından okunur; aynı çizimin ikinci adı takma ad olur
bypath = {v['d']: k for k, v in icons.items()}
for f in sorted(os.listdir(f'{src}/lucide/icons')):
    name = f[:-4]
    if not f.endswith('.svg') or name in icons: continue
    r = ET.parse(f'{src}/lucide/icons/{f}').getroot(); d = ' '.join(topath(e.tag.split('}')[1], e.attrib) for e in r)
    if d in bypath: icons[name] = {'a': bypath[d]}
    else: icons[name] = {'d': d, 't': tags.get(name, [])[:14]}; bypath[d] = name
os.makedirs(f'{out}/icons', exist_ok=True)
json.dump(icons, open(f'{out}/icons/lucide.json', 'w'), separators=(',', ':'), ensure_ascii=False)
shutil.copy(f'{src}/lucide/LICENSE', f'{out}/icons/LICENSE-lucide.txt')
print('ikon', len(icons))

# --- şekiller
t = open(f'{src}/presets.xml', encoding='utf-8').read()
t = re.sub(r' xmlns="[^"]*"', '', t); t = re.sub(r'<ahLst>.*?</ahLst>|<ahLst />', '', t, flags=re.S)
t = re.sub(r' extrusionOk="\w+"', '', t); t = re.sub(r'>\s+<', '><', t)
r = ET.fromstring(t); seen = set()
for c in list(r):
    if c.tag in seen: r.remove(c)
    seen.add(c.tag)
os.makedirs(f'{out}/shapes', exist_ok=True)
open(f'{out}/shapes/presets.xml', 'w', encoding='utf-8').write(ET.tostring(r, encoding='unicode'))
print('şekil', len(seen))

# --- yazı tipleri
want = {'inter': 'RBIZ', 'poppins': 'RBIZ', 'playfair-display': 'RBIZ', 'dm-sans': 'RBIZ', 'space-grotesk': 'RB', 'manrope': 'RB', 'oswald': 'RB',
        'lora': 'RBIZ', 'sora': 'RB', 'outfit': 'RB', 'fraunces': 'RBIZ', 'plus-jakarta-sans': 'RBIZ', 'archivo': 'RBIZ', 'archivo-black': 'R',
        'roboto-slab': 'RB', 'jetbrains-mono': 'RBIZ', 'dm-serif-display': 'RI', 'barlow-condensed': 'RBIZ'}
sty = {'R': '400Regular', 'B': '700Bold', 'I': '400Regular_Italic', 'Z': '700Bold_Italic'}
os.makedirs(f'{out}/fonts', exist_ok=True); lic = ''
for f, ss in want.items():
    for s in ss:
        d = f'{src}/f/{f}/{sty[s]}'; ttf = [x for x in os.listdir(d) if x.endswith('.ttf')][0]
        shutil.copy(f'{d}/{ttf}', f'{out}/fonts/{ttf}')
# --- sözlükler
os.makedirs(f'{out}/dictionaries', exist_ok=True)
for l, nme in (('tr', 'tr_TR'), ('en', 'en_US')):
    for e in ('aff', 'dic'):
        with open(f'{src}/dict-{l}/index.{e}', 'rb') as i, gzip.GzipFile(f'{out}/dictionaries/{nme}.{e}.gz', 'wb', 9, mtime=0) as o: o.write(i.read())
    shutil.copy(f'{src}/dict-{l}/license', f'{out}/dictionaries/LICENSE-{nme}.txt')
