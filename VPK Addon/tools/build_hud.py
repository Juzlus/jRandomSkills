# usage: python build_hud.py [extra C# source folder to collect hud colors from]...
import os
import re
import sys

import hud_editor as he
import icons
from icons import U, dot, poly, pts, rect, ring, svg
from shapely.geometry import Polygon

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
CONTENT = os.path.join(os.path.dirname(HERE), 'Content', 'panorama')
PACK = 'jRandomSkills'
NAME = 'skills'
SCREEN_STYLES = ['main', 'hologram', 'cctv']
IMAGES = 's2r://panorama/images/custom_game/jrandomskills/'
SOURCES = [os.path.join(REPO, 'jRandomSkills - SRC Files', 'src')]

QUOTED = re.compile(r'["\'](#[0-9a-fA-F]{6})["\']')
EXTRA = ['#ffffff', '#00ffff', '#008000', '#ffff00', '#ff0000', '#00ff00']

KEYS = ['skill', 'curse', 'report', 'wheel', 'menu']
POS = {'skill': (32, 31), 'curse': (0, 13), 'report': (0, 13), 'wheel': (32, 31), 'menu': (32, 31)}
SCALES = [0.8, 0.9, 1, 1.15]
OPACITY = {i: he.alpha(o) for i, o in he.BG.items()}

RARITY = ['#8bbfeb', '#be6bfe', '#e314f1', '#f14d4b', '#ffd900']
PRIMARY = '#e5383b'
THEMES = {
    'blue': '#3080ff', 'green': '#00c758', 'purple': '#ac4bff', 'orange': '#fe6e00',
    'yellow': '#edb200', 'cyan': '#00b7d7', 'pink': '#f6339a', 'red': '#f43f5e',
}
FONTS = {
    'stratum': 'Stratum2', 'light': 'Stratum2 Light', 'cond': 'Stratum2 Condensed', 'boldcond': 'Stratum2 Bold Condensed',
    'mono': 'Stratum2 Mono', 'noto': 'Noto Sans', 'serif': 'Noto Serif', 'notomono': 'Noto Mono',
}
SIZES = {
    '.js-info': 15, '.js-name': 22, '.js-seg': 18, '.js-skill.is-long .js-seg': 16, '.js-card-name': 18, '.js-card-info': 17, '.js-menu-title': 22, '.js-menu-info': 16,
    '.js-row-text': 18, '.js-key': 14, '.js-key-t': 15, '.js-menu-pos': 16, '.js-rep-name': 18, '.js-rep-sum': 18, '.js-rr-n': 17, '.js-rr-d': 17, '.js-rr-m': 16,
    '.js-wh-name': 25, '.js-wh-sub': 16,
}
FONT = 'Stratum2, "Arial Unicode MS"'

SEGMENTS, CURSES, ROWS, KEYCAPS, BANS, BLOCKS, VICTIMS = 6, 5, 10, 3, 3, 2, 5
TABS, CARD_COLS, CARD_ROWS = 6, 3, 6
LIST_W, LIST_H, LIST_TOP, LIST_FOOT, LIST_PAD, GAP = 1260, 818, 50, 52, 10, 4
LIST_TEXT = ['.js-list-t', '.js-find-t', '.js-list-none', '.js-lt-n', '.js-lt-c', '.js-lc-n', '.js-lc-d', '.js-list-p']
INK = '#09090b'
KEY_COLORS = ['#8bbfeb', '#5fd38a', '#ff6467']
CUBE = ['#%02x%02x%02x' % (r, g, b) for r in range(0, 256, 51) for g in range(0, 256, 51) for b in range(0, 256, 51)]

WEDGES = 12
STEP = 360 / WEDGES
WHEEL, RIM_IN, OUT, IN, HUB, TOP = 300, 291, 288, 142, 136, 18
SAMPLES = 50
POWER = 2.6
RAMP = 0.06
TURNS = (2, 4, 6)
JITTER = (-9, 2, 10)
DURATIONS = range(20, 85, 5)


def spin(t):
    f = lambda x: 1 - (1 - x) ** POWER
    v = POWER * (1 - RAMP) ** (POWER - 1)
    lead = v * RAMP / 2
    p = v * t * t / (2 * RAMP) if t < RAMP else lead + f(t) - f(RAMP)
    return p / (lead + 1 - f(RAMP))


def spin_time(p):
    a, b = 0.0, 1.0
    for _ in range(40):
        m = (a + b) / 2
        a, b = (m, b) if spin(m) < p else (a, m)
    return b


def rule(sel, **p):
    return f'{sel}\n{{\n' + '\n'.join(f'\t{k.replace("_", "-")}: {v};' for k, v in p.items()) + '\n}\n\n'


def text(size, color='text', bold=True, **p):
    base = dict(font_family=FONT, font_size=f'{size}px', color=color)
    if bold:
        base['font_weight'] = 'bold'
    return {**base, **p}


ONE_LINE = dict(white_space='nowrap', text_overflow='ellipsis')


def wheel_svgs():
    half = he_half = STEP / 2
    c, s = icons.math.cos(icons.math.radians(half)), icons.math.sin(icons.math.radians(half))
    w, h = 2 * round(OUT * s), round(OUT - IN * c) + 1
    ox, oy = w / 2, OUT

    def sector(r0, r1):
        a = pts(ox, oy, r1, -90 - half, -90 + half, 16)
        b = pts(ox, oy, r0, -90 + half, -90 - half, 16)
        return Polygon(a + b).buffer(-0.9, join_style=2)

    wedge = sector(IN, OUT)
    band = sector(OUT - 13, OUT)
    full = 2 * WHEEL
    pegs = [dot(WHEEL + (WHEEL - 5) * icons.math.cos(icons.math.radians(a)), WHEEL + (WHEEL - 5) * icons.math.sin(icons.math.radians(a)), 4.2)
            for a in [i * STEP - 90 + STEP / 2 for i in range(WEDGES)]]
    rim = U(dot(WHEEL, WHEEL, WHEEL).buffer(0, quad_segs=24) - dot(WHEEL, WHEEL, RIM_IN - 1), *pegs)
    rim = Polygon(pts(WHEEL, WHEEL, WHEEL, 0, 360, 96)) - Polygon(pts(WHEEL, WHEEL, RIM_IN, 0, 360, 96))
    pointer = U(poly(4, 4, 28, 4, 16, 42, r=1.5), dot(16, 9, 8))- dot(16, 9, 3)
    return {
        'wh_wedge': (wedge - band.buffer(0.8), w, h), 'wh_band': (band, w, h), 'wh_rim': (rim, full, full), 'wh_pegs': (U(*pegs), full, full),
        'wh_pointer': (pointer, 32, 44),
    }, w, h


def write(path, data):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, 'w', encoding='utf-8', newline='\n') as f:
        f.write(data)


def build_images():
    folder = os.path.join(CONTENT, 'images', 'custom_game', PACK)
    os.makedirs(folder, exist_ok=True)
    for old in os.listdir(folder):
        if old.endswith('.svg'):
            os.remove(os.path.join(folder, old))
    for name, shape in icons.SK.items():
        write(os.path.join(folder, f'sk_{name}.svg'), svg(icons.fit(shape)))
    for name, shape in icons.RIBBON.items():
        write(os.path.join(folder, f'ban_{name}.svg'), svg(icons.fit(shape)))
    write(os.path.join(folder, 'arrow.svg'), svg(icons.poly(16, 5, 16, 19, 7, 12)))
    write(os.path.join(folder, 'close.svg'), svg(icons.fit(icons.CROSS, 4)))
    write(os.path.join(folder, 'kill.svg'), svg(icons.fit(icons.SKULL)))
    write(os.path.join(folder, 'find.svg'), svg(U(ring(10, 10, 6, 2.6), icons.line(14.6, 14.6, 20.4, 20.4, w=3.4))))
    shapes, w, h = wheel_svgs()
    for name, (shape, vw, vh) in shapes.items():
        write(os.path.join(folder, name + '.svg'), svg(shape, vw, vh, px=vh))
    return w, h


def colors(paths):
    found = set(EXTRA) | set(RARITY) | set(CUBE)
    for path in paths:
        if os.path.isdir(path):
            for folder, _, files in os.walk(path):
                if os.sep + 'obj' in folder or os.sep + 'bin' in folder:
                    continue
                for name in files:
                    if name.endswith(('.cs', '.json')):
                        with open(os.path.join(folder, name), encoding='utf-8-sig', errors='ignore') as f:
                            found.update(c.lower() for c in QUOTED.findall(f.read()))
    return sorted(found)


def panel(cls, pid='', body='', hidden=False):
    ident = f'id="{pid}" ' if pid else ''
    off = ' js-off' if hidden else ''
    return f'<Panel {ident}class="{cls}{off}" hittest="false">{body}</Panel>' if body else f'<Panel {ident}class="{cls}{off}" hittest="false" />'


def label(cls, var, pid='', hidden=False):
    ident = f'id="{pid}" ' if pid else ''
    off = ' js-off' if hidden else ''
    return f'<Label {ident}hittest="false" class="{cls}{off}" text="{{s:{var}}}" />'


def segments(prefix, cls='js-seg'):
    return ''.join(label(cls, 'text', f'{prefix}{i}', True) for i in range(SEGMENTS))


def list_xml():
    tabs = ''.join(f'<Button id="js-lt{i}" class="js-lt">{label("js-lt-n", "name")}{label("js-lt-c", "count")}</Button>' for i in range(TABS))
    card = lambda i: f'<Button id="js-lc{i}" class="js-lc">{panel("js-ic js-ic-c", f"js-lci{i}")}{panel("js-lc-b", "", label("js-lc-n", "name") + label("js-lc-d", "info"))}</Button>'
    cards = ''.join(panel(f'js-lcol js-lcol-{c}', '', ''.join(card(c * CARD_ROWS + r) for r in range(CARD_ROWS))) for c in range(CARD_COLS))
    arrow = lambda side: f'<Button id="js-l{side}" class="js-la js-la-{side}"><Panel class="js-la-i" hittest="false" /></Button>'
    return ('<Panel id="js-list" class="js-list js-off" hittest="true">'
            + f'<Panel class="js-list-h" hittest="false">{label("js-list-t", "title")}<Panel class="js-lts" hittest="false">{tabs}</Panel>'
            + f'<Button id="js-lfind" class="js-find"><Panel class="js-find-i" hittest="false" />{label("js-find-t", "find")}<Panel class="js-find-x" hittest="false" /></Button>'
            + '<Button id="js-lx" class="js-edit-x"><Panel class="js-edit-xi" hittest="false" /></Button></Panel>'
            + f'<Panel class="js-lg" hittest="false">{cards}{label("js-list-none", "none")}</Panel>'
            + f'<Panel class="js-list-f" hittest="false"><Panel class="js-list-n" hittest="false">{arrow("prev")}{label("js-list-p", "page")}{arrow("next")}</Panel></Panel></Panel>')


def list_css():
    card_h = (LIST_H - 2 - LIST_TOP - LIST_FOOT - 2 * LIST_PAD) // CARD_ROWS - 2 * GAP
    quick = dict(transition_property='background-color', transition_duration='0.1s')
    return [
        rule('.js-list', width=f'{LIST_W}px', height=f'{LIST_H}px', horizontal_align='center', vertical_align='middle', flow_children='down',
             background_color=f'rgba(9, 9, 11, {he.alpha(0.96)})', border='1px solid hair', border_radius='3px'),
        rule('.js-scope.is-list .he-e', visibility='collapse'),
        rule('.js-list-h', width='100%', height=f'{LIST_TOP}px', flow_children='right', padding='0px 10px 0px 20px', border_bottom='1px solid hair'),
        rule('Label.js-list-t', vertical_align='middle', padding_top='2px', **text(22), white_space='nowrap'),
        rule('.js-lts', width='fill-parent-flow( 1.0 )', height='100%', margin_left='26px', flow_children='right'),
        rule('.js-lt', height='100%', padding='0px 13px', flow_children='right', border_bottom='2px solid transparent', **quick),
        rule('.js-lt:hover', background_color='selected', sound='"UIPanorama.generic_button_rollover"'),
        rule('.js-lt.is-sel', background_color='selected', border_bottom='2px solid text'),
        rule('Label.js-lt-n', vertical_align='middle', padding_top='4px', **text(17), white_space='nowrap'),
        rule('Label.js-lt-c', vertical_align='middle', margin_left='7px', padding_top='4px', **text(15, 'muted')),
        rule('.js-lg', width='100%', height='fill-parent-flow( 1.0 )', padding=f'{LIST_PAD}px', flow_children='right'),
        rule('.js-lcol', width='fill-parent-flow( 1.0 )', height='fit-children', padding=f'0px {GAP}px', flow_children='down'),
        rule('.js-lc', width='100%', height=f'{card_h}px', margin=f'{GAP}px 0px', flow_children='right', background_color='#131316', border='1px solid hair', border_radius='3px', **quick),
        rule('.js-lc:hover', background_color='#1f1f24', border='1px solid #52525b'),
        rule('.js-ic-c', width='48px', height='48px', vertical_align='middle', margin='0px 0px 0px 14px'),
        rule('.js-lc-b', width='fill-parent-flow( 1.0 )', height='fit-children', vertical_align='middle', margin='0px 12px 0px 14px', flow_children='down'),
        rule('Label.js-lc-n', width='100%', text_align='left', **text(20), white_space='nowrap', text_overflow='shrink'),
        rule('Label.js-lc-d', width='100%', text_align='left', **text(16, 'soft', False), line_height='18px'),
        rule('.js-list-f', width='100%', height=f'{LIST_FOOT}px', border_top='1px solid hair', padding='0px 10px'),
        rule('.js-list.one-page .js-list-f', visibility='collapse'),
        rule('.js-list-n', width='fit-children', height='100%', horizontal_align='center', flow_children='right'),
        rule('Label.js-list-p', width='96px', text_align='center', vertical_align='middle', padding_top='2px', **text(19)),
        rule('.js-la', width='120px', height='36px', vertical_align='middle', background_color='#2f2f37', border='1px solid #52525b', border_radius='3px', **quick),
        rule('.js-la:hover', background_color='#fafafa', sound='"UIPanorama.generic_button_rollover"'),
        rule('.js-la.is-end', opacity='0.25'),
        rule('.js-la-i', width='24px', height='24px', horizontal_align='center', vertical_align='middle', **image('arrow'), wash_color='text'),
        rule('.js-la:hover .js-la-i', wash_color=INK),
        rule('.js-find', width='250px', height='34px', vertical_align='middle', margin_right='12px', flow_children='right', background_color='#131316', border='1px solid #52525b', border_radius='3px', **quick),
        rule('.js-find:hover', background_color='#2f2f37', border='1px solid text', sound='"UIPanorama.generic_button_rollover"'),
        rule('.js-find-i', width='18px', height='18px', vertical_align='middle', margin='0px 9px 0px 10px', **image('find'), wash_color='text'),
        rule('Label.js-find-t', width='fill-parent-flow( 1.0 )', vertical_align='middle', text_align='left', padding_top='3px', **text(16, 'soft'), **ONE_LINE),
        rule('.js-find-x', width='14px', height='14px', vertical_align='middle', margin='0px 10px', **image('close'), wash_color='#ff8a8c', visibility='collapse'),
        rule('.js-find.is-on, .js-find.is-typing', border='1px solid #5fd38a'),
        rule('.js-find.is-on .js-find-t, .js-find.is-typing .js-find-t', color='text'),
        rule('.js-find.is-on .js-find-x', visibility='visible'),
        rule('Label.js-list-none', width='100%', text_align='center', margin_top='300px', **text(22, 'soft'), visibility='collapse'),
        rule('.js-list.is-none .js-lcol', visibility='collapse'),
        rule('.js-list.is-none .js-list-none', visibility='visible'),
        rule('.js-list.is-pick .js-find', visibility='collapse'),
        rule('.js-la-next .js-la-i', transform='rotateZ( 180deg )'),
        rule('.js-list.is-pick', width='520px', height='fit-children'),
        rule('.js-list.is-pick .js-lts', opacity='0'),
        rule('.js-list.is-pick .js-lg', height='fit-children'),
        rule('.js-list.is-pick .js-lcol-2', visibility='collapse'),
        rule('.js-list.is-pick .js-lc', height='50px'),
        rule('.js-list.is-pick .js-lc-d', visibility='collapse'),
        rule('.js-lc.is-now', background_color='#26262b', border='1px solid #5fd38a'),
        rule('.js-list.is-pick .js-lc:hover', background_color='#3f3f46', border='1px solid text', sound='"UIPanorama.generic_button_rollover"'),
    ]


def element(key, body):
    t = '\t\t\t'
    return he.element_open(key, t) + f'\n{t}\t\t{body}\n' + he.element_close(key, t)


def build_xml(name=NAME):
    skill = panel('js-box js-skill', 'js-skill', panel('js-text', '', label('js-info', 'info')
        + panel('js-head', '', panel('js-ic js-ic-l', 'js-si') + label('js-name', 'name') + panel('js-bans', '', ''.join(panel('js-ban', f'js-b{i}', hidden=True) for i in range(BANS))))
        + panel('js-desc', '', segments('js-sd')) + panel('js-status', '', segments('js-ss'))) + panel('js-strip', '', panel('js-cd')), True)
    curse = panel('js-side', '', ''.join(panel(
        'js-cs', f'js-c{i}', panel('js-cg', '', panel('js-cgs')) + panel('js-box js-card', '', panel('js-ic js-ic-s', f'js-ci{i}') + label('js-card-name', 'name') + label('js-card-info', 'info')), True) for i in range(CURSES)))
    report = panel('js-rep', 'js-rep', ''.join(panel('js-box js-repb', f'js-rb{b}', panel(
        'js-rep-h', '', panel('js-ic js-ic-s', f'js-ri{b}') + label('js-rep-name', 'name') + label('js-rep-sum', 'sum')) + ''.join(panel(
            'js-rr', f'js-r{b}{i}', label('js-rr-n', 'name') + panel('js-rr-k') + label('js-rr-d', 'dmg'), True) for i in range(VICTIMS))
        + label('js-rr-m', 'more', f'js-rm{b}', True), True) for b in range(BLOCKS)), True)
    wedges = ''.join(panel(f'js-wd wd-{i}' + (' wd-alt' if i % 2 else ''), f'js-w{i}', panel('js-wd-f') + panel('js-wd-r') + panel('js-ic js-ic-w', f'js-wi{i}')) for i in range(WEDGES))
    wheel = panel('js-wheel', 'js-wheel', panel('js-spin', 'js-spin', wedges + panel('js-rim') + panel('js-pegs')) + panel('js-hub')
                  + panel('js-wh-text', '', panel('js-vip', '', '<Label hittest="false" class="js-vip-b" text="VIP" />' + label('js-vip-t', 'vip')) + label('js-wh-name', 'name') + label('js-wh-sub', 'sub')) + panel('js-ptr', 'js-ptr'), True)
    menu = panel('js-box js-menu', 'js-menu', panel('js-menu-h', '', panel('js-ic js-ic-m', 'js-mi') + panel('js-menu-ht', '', label('js-menu-title', 'title') + label('js-menu-info', 'info')) + label('js-menu-pos', 'pos')) + ''.join(panel(
        'js-row', f'js-m{i}', label('js-row-text', 'text'), True) for i in range(ROWS)) + panel('js-menu-foot', '', ''.join(panel(f'js-hint js-hint-{i}', f'js-mf{i}', label('js-key', 'key') + label('js-key-t', 'text'), True) for i in range(KEYCAPS))), True)
    body = dict(skill=skill, curse=curse, report=report, wheel=wheel, menu=menu)
    with open(os.path.join(HERE, 'skill_screens.xml'), encoding='utf-8') as f:
        screens = f.read()
    editor = ('\t\t\t<Panel id="js-edit" class="js-edit js-off" hittest="true">\n'
              '\t\t\t\t<Panel class="js-edit-h" hittest="false"><Label hittest="false" class="js-edit-t" text="{s:title}" />'
              '<Button id="he-close" class="js-edit-x"><Panel class="js-edit-xi" hittest="false" /></Button></Panel>\n'
              + he.body_xml(KEYS, '\t\t\t\t') + '\n'
              + f'\t\t\t\t<Panel class="js-edit-f" hittest="false">{he.foot_right("js-edit-ft")}</Panel>\n\t\t\t</Panel>')
    return ('<root>\n\t<styles>\n\t\t<include src="s2r://panorama/styles/csgostyles.vcss_c" />\n'
            f'\t\t<include src="s2r://panorama/styles/custom_game/jrandomskills/{name}.vcss_c" />\n'
            + ''.join(f'\t\t<include src="s2r://panorama/styles/custom_game/jrandomskills/{s}.vcss_c" />\n' for s in SCREEN_STYLES)
            + '\t</styles>\n\n\t<Panel class="js-root" hittest="false">\n' + screens + '\t\t<Panel id="js-scope" class="js-scope" hittest="false">\n'
            + he.grid_xml('\t\t\t') + '\n' + '\n'.join(element(k, body[k]) for k in KEYS) + '\n' + editor
            + '\n\t\t\t' + list_xml() + '\n\t\t</Panel>\n\t</Panel>\n</root>\n')


def spin_css():
    out = []
    for t, turns in enumerate(TURNS):
        for j, jitter in enumerate(JITTER):
            total = turns * 360 + jitter
            frames = ''.join(f'\t{round(i * 100 / SAMPLES)}%\n\t{{\n\t\ttransform: rotateZ( {round(total * spin(i / SAMPLES), 2):g}deg );\n\t}}\n\n' for i in range(SAMPLES + 1))
            out.append(f"@keyframes 'js-spin-{t}{j}'\n{{\n{frames}}}\n\n")
            hits = [spin_time((STEP / 2 + k * STEP) / total) * 100 for k in range(int((total - STEP / 2) // STEP) + 1)]
            keys = {0: 0}
            last = 0
            for i, hit in enumerate(hits):
                gap = (hits[i + 1] if i + 1 < len(hits) else 100) - hit
                at = round(hit, 1)
                if at - last < 0.8:
                    continue
                keys[at] = -24 if gap > 1.2 else -20
                back = round(hit + min(gap * 0.75, 3.5), 1)
                if back < 100 and gap > 1.2:
                    keys[back] = 0
                last = max(at, back if gap > 1.2 else at)
            keys[100] = 0
            frames = ''.join(f'\t{at:g}%\n\t{{\n\t\ttransform: rotateZ( {angle}deg );\n\t}}\n\n' for at, angle in sorted(keys.items()))
            out.append(f"@keyframes 'js-ptr-{t}{j}'\n{{\n{frames}}}\n\n")
            out.append(rule(f'.js-spin.sp-{t}{j}', animation_name=f'js-spin-{t}{j}'))
            out.append(rule(f'.js-ptr.sp-{t}{j}', animation_name=f'js-ptr-{t}{j}'))
    for d in DURATIONS:
        out.append(rule(f'.js-spin.t-{d}, .js-ptr.t-{d}', animation_duration=f'{d / 10:g}s'))
    return ''.join(out)


def image(name):
    return dict(background_image=f'url("{IMAGES}{name}.vsvg")', background_size='100% 100%', background_repeat='no-repeat')


def build_css(found, wedge_w, wedge_h):
    out = [
        f'@define primary: {PRIMARY};\n@define panel-bg: rgba(9, 9, 11, {OPACITY[0]});\n@define raised: rgba(63, 63, 70, 1);\n@define text: #fafafa;\n@define soft: #d4d4d8;\n'
        '@define muted: #a1a1aa;\n@define dim: #85858f;\n@define hair: rgba(250, 250, 250, 0.08);\n@define selected: rgba(250, 250, 250, 0.08);\n\n',
        rule('.js-root, .js-scope', width='100%', height='100%'),
        he.element_css(KEYS, POS, SCALES, scope='.js-scope'),
        rule('.he-e-curse, .he-e-report', margin_left='8px'),
        rule('.js-off', visibility='collapse'),
        rule('.js-box', background_color='panel-bg', border='1px solid hair', border_radius='3px'),
        ''.join(rule(f'.js-scope.op-{o} .js-box', background_color=f'rgba(9, 9, 11, {he.alpha(o / 100)})') for o in (80, 85, 90, 95, 100)),
        ''.join(rule(f'.js-scope .he-e.b-{i} .he-in .js-box', background_color=f'rgba(9, 9, 11, {o})') for i, o in OPACITY.items() if i),
        ''.join(rule(f'.he-e.b-{i} .js-wd-f', opacity=o) + rule(f'.he-e.b-{i} .js-hub', background_color=f'rgba(9, 9, 11, {o})') for i, o in OPACITY.items() if i),
        rule('.js-ic', background_size='100% 100%', background_repeat='no-repeat', wash_color='text'),
        rule('.js-ic-l', width='24px', height='24px', vertical_align='middle', margin_right='9px'),
        rule('.js-ic-s', width='22px', height='22px', vertical_align='middle', margin_right='8px'),
        rule('.js-ic.no-ic', visibility='collapse'),

        rule('.js-skill', width='390px', height='fit-children', flow_children='down', overflow='clip'),
        rule('.js-text', width='100%', height='fit-children', padding='7px 13px 7px 13px', flow_children='down'),
        rule('.js-head', width='100%', height='28px', flow_children='right'),
        rule('.js-info', **text(SIZES['.js-info'], 'soft'), **ONE_LINE),
        rule('.js-name', width='fill-parent-flow( 1.0 )', vertical_align='middle', padding_top='3px', **text(SIZES['.js-name']), white_space='nowrap', text_overflow='shrink'),
        rule('.js-desc, .js-status', width='100%', height='fit-children', flow_children='right-wrap'),
        rule('.js-seg', max_width='360px', **text(SIZES['.js-seg'])),
        rule('.js-skill.is-long .js-seg', font_size=f"{SIZES['.js-skill.is-long .js-seg']}px"),
        rule('.js-status .js-seg', color='text'),
        rule('.js-skill.no-info .js-info, .js-skill.no-desc .js-desc, .js-skill.no-status .js-status', visibility='collapse'),
        rule('.js-bans', width='fit-children', height='26px', vertical_align='middle', margin_left='8px', flow_children='right'),
        rule('.js-ban', width='26px', height='26px', margin_left='6px', background_size='100% 100%', background_repeat='no-repeat', wash_color='#ff6467'),
        rule('.js-strip', width='100%', height='4px', background_color='#3f3f46', visibility='collapse'),
        rule('.js-skill.has-cd .js-strip', visibility='visible'),
        rule('.js-cd', horizontal_align='left', width='100%', height='100%', background_color='#a1a1aa'),
        rule('.js-scope.is-spec.is-other .js-skill', visibility='collapse'),

        rule('.js-side', width='420px', height='fit-children', flow_children='down'),
        rule('.js-cs', width='fit-children', height='fit-children', margin='-20px -20px -14px -20px', transition_property='opacity', transition_duration='0.45s'),
        rule('.js-cs.js-off, .js-cs.is-out', opacity=0),
        "@keyframes 'js-curse-glow'\n{\n" + ''.join(f'\t{at}%\n\t{{\n\t\topacity: {o};\n\t}}\n\n' for at, o in ((0, 0), (14, 1), (42, .35), (60, .8), (100, 0))) + '}\n\n',
        # box-shadow ignores the opacity of its own panel and opacity cuts at the panel edge, so a parent 20px wider than the card fades it
        rule('.js-cg', width='100%', height='100%', opacity=0),
        rule('.js-cgs', width='100%', height='100%', margin='20px', border_radius='3px'),
        rule('.js-cs.is-new .js-cg', animation_name='js-curse-glow', animation_duration='1.8s', animation_timing_function='ease-in-out', animation_iteration_count='1'),
        rule('.js-card', margin='20px', width='fit-children', max_width='420px', height='fit-children', min_height='36px', padding='5px 11px 4px 9px', flow_children='right'),
        rule('.js-card-name', vertical_align='middle', padding_top='2px', **text(SIZES['.js-card-name']), **ONE_LINE),
        rule('.js-card-info', vertical_align='middle', max_width='230px', margin_left='9px', padding_top='2px', **text(SIZES['.js-card-info'])),
        rule('.js-cs.no-info .js-card-info', visibility='collapse'),
        rule('.js-scope.is-rep .js-side', visibility='collapse'),
        rule('.js-scope.ed.is-rep .js-side', visibility='visible'),

        rule('.js-rep', width='300px', height='fit-children', flow_children='down'),
        rule('.js-repb', width='100%', height='fit-children', margin_bottom='6px', padding='6px 11px 7px 9px', flow_children='down'),
        rule('.js-rep-h', width='100%', height='26px', flow_children='right', margin_bottom='2px'),
        rule('.js-rep-name', width='fill-parent-flow( 1.0 )', vertical_align='middle', padding_top='2px', **text(SIZES['.js-rep-name']), **ONE_LINE),
        rule('.js-rep-sum', vertical_align='middle', margin_left='8px', padding_top='2px', **text(SIZES['.js-rep-sum'])),
        rule('.js-rr', width='100%', height='24px', flow_children='right', padding_left='30px'),
        rule('.js-rr-n', width='fill-parent-flow( 1.0 )', vertical_align='middle', padding_top='2px', **text(SIZES['.js-rr-n'], 'soft'), **ONE_LINE),
        rule('.js-rr-k', width='15px', height='15px', vertical_align='middle', margin_right='6px', **image('kill'), wash_color='#ff6467', visibility='collapse'),
        rule('.js-rr.is-kill .js-rr-k', visibility='visible'),
        rule('.js-rr-d', vertical_align='middle', min_width='34px', text_align='right', padding_top='2px', **text(SIZES['.js-rr-d'])),
        rule('.js-rr-m', margin_left='30px', **text(SIZES['.js-rr-m'], 'soft')),

        rule('.js-menu', width='390px', height='fit-children', flow_children='down'),
        rule('.js-menu-h', width='100%', height='fit-children', min_height='46px', padding='6px 14px 5px 14px', margin_bottom='4px', flow_children='right', border_bottom='1px solid hair'),
        rule('.js-ic-m', width='32px', height='32px', vertical_align='middle', margin_right='11px'),
        rule('.js-menu-ht', width='fill-parent-flow( 1.0 )', height='fit-children', vertical_align='middle', flow_children='down'),
        rule('.js-menu-pos', vertical_align='middle', margin_left='10px', **text(SIZES['.js-menu-pos'], 'soft')),
        rule('.js-menu-title', width='100%', **text(SIZES['.js-menu-title']), white_space='nowrap', text_overflow='shrink'),
        rule('.js-menu-info', width='100%', **text(SIZES['.js-menu-info'], 'soft')),
        rule('.js-menu.no-info .js-menu-info', visibility='collapse'),
        rule('.js-row', width='100%', height='30px'),
        rule('.js-row-text', width='100%', vertical_align='middle', padding='2px 14px 0px 14px', **text(SIZES['.js-row-text']), **ONE_LINE),
        rule('.js-row.is-sel', background_color='#e4e4e7'),
        rule('.js-menu-foot', width='100%', height='34px', margin_top='4px', padding='0px 14px', flow_children='right', border_top='1px solid hair'),
        rule('.js-hint', height='100%', margin_right='18px', flow_children='right'),
        rule('.js-key', height='20px', vertical_align='middle', margin_right='6px', padding='2px 6px 0px 6px', border_radius='2px', **text(SIZES['.js-key'], INK)),
        rule('.js-key-t', vertical_align='middle', padding_top='2px', **text(SIZES['.js-key-t'])),
        ''.join(rule(f'.js-hint-{i} .js-key', background_color=c) + rule(f'.js-hint-{i} .js-key-t', color=c) for i, c in enumerate(KEY_COLORS)),

        rule('.js-wheel', width=f'{2 * WHEEL}px', height=f'{WHEEL + TOP}px', overflow='clip'),
        rule('.js-spin', width=f'{2 * WHEEL}px', height=f'{2 * WHEEL}px', horizontal_align='center', margin_top=f'{TOP}px', transform_origin='50% 50%',
             animation_timing_function='linear', animation_fill_mode='forwards', animation_iteration_count='1'),
        rule('.js-rim', width='100%', height='100%', **image('wh_rim'), wash_color='#3f3f46'),
        rule('.js-pegs', width='100%', height='100%', **image('wh_pegs'), wash_color='#d4d4d8'),
        rule('.js-wd', width=f'{wedge_w}px', height=f'{wedge_h}px', horizontal_align='center', margin_top=f'{WHEEL - OUT}px',
             transform_origin=f'50% {round(OUT / wedge_h * 100, 3)}%', transition_property='opacity', transition_duration='0.25s'),
        ''.join(rule(f'.wd-{i}', transform=f'rotateZ( {i * STEP:g}deg )') for i in range(WEDGES)),
        rule('.js-wd-f', width='100%', height='100%', **image('wh_wedge'), wash_color='#18181b'),
        rule('.wd-alt .js-wd-f', wash_color='#26262b'),
        rule('.js-wd-r', width='100%', height='100%', **image('wh_band'), wash_color='#52525b'),
        rule('.js-ic-w', width='58px', height='58px', horizontal_align='center', margin_top='38px'),
        rule('.js-wheel.is-done .js-wd', opacity='0.3'),
        rule('.js-wheel.is-done .js-wd.wd-0, .he-e .js-wheel.is-done .js-wd.wd-0 .js-wd-f', opacity='1'),
        rule('.js-wheel.is-done .js-wd.wd-0 .js-ic-w', wash_color='#09090b'),
        rule('.js-hub', width=f'{2 * HUB}px', height=f'{HUB}px', horizontal_align='center', margin_top=f'{TOP + WHEEL - HUB}px', background_color='rgba(9, 9, 11, 0.96)',
             border='2px solid #3f3f46', border_radius=f'{HUB}px {HUB}px 0px 0px'),
        rule('.js-wh-text', width='250px', height='fit-children', horizontal_align='center', vertical_align='bottom', margin_bottom='16px', flow_children='down'),
        rule('.js-wh-name', width='fit-children', max_width='250px', horizontal_align='center', **text(SIZES['.js-wh-name']), white_space='nowrap', text_overflow='shrink'),
        rule('.js-wh-sub', width='100%', text_align='center', **text(SIZES['.js-wh-sub'], 'soft'), **ONE_LINE),
        rule('.js-vip', width='fit-children', height='22px', horizontal_align='center', margin_bottom='4px', flow_children='right', visibility='collapse'),
        rule('.js-wheel.is-vip .js-vip', visibility='visible'),
        rule('.js-vip-b', height='20px', vertical_align='middle', margin_right='7px', padding='2px 7px 0px 7px', background_color='#ffd900', border_radius='2px', **text(14, INK)),
        rule('.js-vip-t', vertical_align='middle', padding_top='2px', **text(15, '#ffd900')),
        rule('.js-ptr', width='32px', height='44px', horizontal_align='center', **image('wh_pointer'), wash_color='primary', transform_origin='50% 20%',
             animation_timing_function='linear', animation_fill_mode='forwards', animation_iteration_count='1'),
        spin_css(),

        he.grid_css(scope='.js-scope'),
        he.body_css({**he.TOKENS, 'primary': 'primary'}, KEYS, '.js-edit').replace(he.ARROW, IMAGES + 'arrow.vsvg'),
        rule('.js-edit', width='400px', height='fit-children', horizontal_align='right', vertical_align='middle', flow_children='down', border='1px solid hair', border_radius='3px'),
        rule('.js-edit.he-left', horizontal_align='left'),
        rule('.js-edit-h', width='100%', height='38px', flow_children='right', padding='0px 8px 0px 14px', border_bottom='1px solid hair'),
        rule('Label.js-edit-t', width='fill-parent-flow( 1.0 )', vertical_align='middle', padding_top='2px', **text(17)),
        rule('.js-edit-x', width='34px', height='30px', vertical_align='middle', background_color='#4a171b', border='1px solid #a8323a', border_radius='3px', transition_property='background-color', transition_duration='0.1s'),
        rule('.js-edit-x:hover', background_color='#e5383b', sound='"UIPanorama.generic_button_rollover"'),
        rule('.js-edit-xi', width='26px', height='26px', horizontal_align='center', vertical_align='middle', **image('close'), wash_color='#ffb4b6'),
        rule('.js-edit-x:hover .js-edit-xi', wash_color='text'),
        rule('.js-edit-f', width='100%', height='fit-children', flow_children='right', padding='8px 14px', border_top='1px solid hair'),
        rule('Label.js-edit-ft', width='fill-parent-flow( 1.0 )', vertical_align='middle', **text(15, 'soft')),
        *list_css(),
    ]

    base = ''.join(out)
    themed = []
    for m in re.finditer(r'(?:^|\n)([^{}@\n][^{}]*?)\n\{([^{}]*)\}', base):
        decls = [d.strip() for d in m.group(2).split(';') if re.search(r'\bprimary\b', d)]
        if not decls:
            continue
        for name, color in THEMES.items():
            sel = ', '.join(s.strip().replace('.js-scope', f'.js-scope.th-{name}', 1) if '.js-scope' in s else f'.js-scope.th-{name} {s.strip()}' for s in m.group(1).split(','))
            themed.append(f'{sel}\n{{\n' + '\n'.join('\t' + re.sub(r'\bprimary\b', color, d) + ';' for d in decls) + '\n}\n\n')
    out = [base, ''.join(themed)]

    for name in icons.SK:
        out.append(f'.js-ic.sk-{name} {{ background-image: url("{IMAGES}sk_{name}.vsvg"); }}\n')
    for name in icons.RIBBON:
        out.append(f'.js-ban.bn-{name} {{ background-image: url("{IMAGES}ban_{name}.vsvg"); }}\n')
    for name, family in FONTS.items():
        out.append(rule(', '.join(f'.js-scope.ff-{name} {e}' for e in [*SIZES, *LIST_TEXT]), font_family=f'{family}, "Arial Unicode MS"'))
    for size in range(80, 135, 5):
        if size != 100:
            for e, base_size in SIZES.items():
                out.append(f'.js-scope.fs-{size} {e} {{ font-size: {round(base_size * size / 100)}px; }}\n')
    for color in found:
        c = 'sc-' + color[1:]
        out.append(f'.js-skill.{c} .js-name, .js-seg.{c}, .js-status .js-seg.{c}, .js-cs.{c} .js-card-name, .js-menu.{c} .js-menu-title, .js-row.{c} .js-row-text, '
                   f'.js-lt.{c} .js-lt-n, .js-lc.{c} .js-lc-n, .js-repb.{c} .js-rep-name, .js-wheel.{c} .js-wh-name, .js-wheel.{c} .js-wh-sub {{ color: {color}; }}\n'
                   f'.js-ic.{c}, .js-wd.{c} .js-wd-r, .js-wheel.is-done .js-wd.wd-0.{c} .js-wd-f {{ wash-color: {color}; }}\n'
                   f'.js-skill.{c} .js-cd, .js-row.is-sel.{c} {{ background-color: {color}; }}\n'
                   f'.js-skill.{c} {{ border: 1px solid {color}80; }}\n'
                   f'.js-cs.{c} .js-cgs {{ box-shadow: {color} 0px 0px 14px 2px; }}\n'
                   f'.js-lt.is-sel.{c} {{ border-bottom: 2px solid {color}; }}\n')
    out.append(rule('.js-menu .js-row.is-sel .js-row-text', color=INK))
    out.append(rule('.js-scope .he-e .js-row.is-sel .js-row-text, .js-scope .he-e .js-key, .js-scope .he-e .js-vip-b', text_shadow='none'))
    for p in range(101):
        out.append(f'.js-skill.has-cd.cd-{p} .js-cd {{ width: {p}%; }}\n')
    for y in range(51):
        out.append(f'.he-e.yOffset-{y} {{ margin-bottom: {y}%; }}\n')
    for x in range(-100, 101):
        out.append(f'.he-e.xOffset-{x} {{ margin-left: {x}%; }}\n')
    return ''.join(out)


def main():
    w, h = build_images()
    found = colors(SOURCES + sys.argv[1:])
    write(os.path.join(CONTENT, 'layout', 'custom_game', PACK, NAME + '.xml'), build_xml())
    write(os.path.join(CONTENT, 'styles', 'custom_game', PACK, NAME + '.css'), build_css(found, w, h))
    print(f'{len(icons.SK)} icons, {len(found)} colors, wedge {w}x{h}')


if __name__ == '__main__':
    main()
