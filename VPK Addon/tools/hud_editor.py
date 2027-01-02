GX, GY = 32, 18
FX, FY = GX * 2, GY * 2
ROW_PX = 30
LEFT_MAX, CENTER_MAX = 21, 42
BG = {7: 0, 2: 0.35, 4: 0.65, 0: 0.9}
SHADOW = '1px 1px 0px 1.0 rgba(0, 0, 0, 0.9)'
LOW = [i for i, o in BG.items() if o <= 0.5]
WIN_BG = 'rgba(17, 17, 19, 1)'
SIZE_LABELS = 4
MAX_SELECTORS = 32
ARROW = 's2r://panorama/images/custom_game/runaway/st_arrow.vsvg'
ANCHOR_X = {'l': '0%', 'c': '50%', 'r': '100%'}
ANCHOR_Y = {'t': '0%', 'b': '100%'}
TOKENS = dict(primary='primary', bg='window-bg', top='top-bg', raised='raised', hair='hair', text='text', soft='soft', muted='muted', dim='dim',
              field='rgba(18, 18, 21, 1)', track='rgba(63, 63, 70, 1)', row='rgba(28, 28, 32, 1)')
SIZE_ROWS = [('zs', range(SIZE_LABELS)), ('bg', BG)]


def rule(sel, props):
    body = '\n'.join(f'\t{k.replace("_", "-")}: {v};' for k, v in props.items())
    parts = [s.strip() for s in sel.split(',')]
    chunks = [', '.join(parts[i:i + MAX_SELECTORS]) for i in range(0, len(parts), MAX_SELECTORS)]
    return ''.join(f'{c}\n{{\n{body}\n}}\n\n' for c in chunks)


def alpha(opacity, world=0.7, ink=0.035):
    linear = lambda c: c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4
    seen = world * (1 - opacity) + ink * opacity
    return round((linear(world) - linear(seen)) / (linear(world) - linear(ink)), 3)


def pct(v):
    return f'{round(v, 4):g}%'


def xpos(x):
    if x <= LEFT_MAX:
        return dict(horizontal_align='left', margin_left=pct(x * 100 / FX), margin_right='0px')
    if x <= CENTER_MAX:
        d = x * 100 / FX - 50
        return dict(horizontal_align='center', margin_left=pct(2 * d) if d > 0 else '0px', margin_right=pct(-2 * d) if d < 0 else '0px')
    return dict(horizontal_align='right', margin_left='0px', margin_right=pct((FX - 1 - x) * 100 / FX))


def ypos(y):
    if y < FY // 2:
        return dict(vertical_align='top', margin_top=f'{y * ROW_PX}px', margin_bottom='0px')
    return dict(vertical_align='bottom', margin_top='0px', margin_bottom=f'{(FY - 1 - y) * ROW_PX}px')


def zone(pos):
    x, y = pos
    return ('t' if y < FY // 2 else 'b') + ('l' if x <= LEFT_MAX else 'c' if x <= CENTER_MAX else 'r')


def grid_xml(indent='\t\t\t'):
    rows = []
    for r in range(GY):
        cells = ''.join(f'<Button id="tg-c-{c}-{r}" class="tg-c"><Panel class="tg-gh" hittest="false" /></Button>' for c in range(GX))
        rows.append(f'{indent}\t<Panel class="tg-r" hittest="false">{cells}</Panel>')
    return f'{indent}<Panel id="he-grid" class="tg" hittest="false">\n' + '\n'.join(rows) + f'\n{indent}</Panel>'


def element_open(key, indent=''):
    return (f'{indent}<Panel id="he-e-{key}" class="he-e he-e-{key}" hittest="false">\n'
            f'{indent}\t<Panel class="he-in he-in-{key}" hittest="false">')


def element_close(key, indent=''):
    return (f'{indent}\t</Panel>\n'
            f'{indent}</Panel>')


def options(row, items):
    return '<Panel class="he-opts" hittest="false">' + ''.join(
        f'<Button id="he-o-{row}-{i}" class="he-o he-o-{row}-{i}"><Label hittest="false" class="he-ot" text="{{s:{row}_o{i}}}" /></Button>' for i in items) + '</Panel>'


def option_row(row, items):
    return f'<Panel class="he-row" hittest="false"><Label hittest="false" class="he-n" text="{{s:{row}_n}}" />{options(row, items)}</Panel>'


def button(bid, var):
    return f'<Button id="{bid}" class="he-btn"><Label hittest="false" class="he-btn-t" text="{{s:{var}}}" /></Button>'


def body_xml(keys, indent='\t\t\t\t'):
    t = indent
    items = ''.join(
        f'<Button id="he-s-{k}" class="he-it he-it-{k}"><Button id="he-v-{k}" class="he-cb he-cb-{k}"><Panel hittest="false" class="he-cbi" /></Button>'
        f'<Label hittest="false" class="he-itn" text="{{s:it_{k}}}" /></Button>' for k in keys)
    move = ('<Panel class="he-row" hittest="false"><Label hittest="false" class="he-n" text="{s:mv_n}" /><Panel class="he-opts" hittest="false">'
            + ''.join(f'<Button id="he-m-{d}" class="he-o he-o-arw"><Panel hittest="false" class="he-arw he-arw-{d}" /></Button>' for d in ('l', 'u', 'd', 'r'))
            + '<Button id="he-m-mid" class="he-o"><Label hittest="false" class="he-ot" text="{s:mv_mid}" /></Button>'
            + '<Button id="he-m-def" class="he-o"><Label hittest="false" class="he-ot" text="{s:mv_def}" /></Button></Panel></Panel>')
    lines = [
        f'{t}<Panel class="he-body" hittest="false">',
        f'{t}\t<Label hittest="false" class="he-hint" text="{{s:he_hint}}" />',
        f'{t}\t<Panel class="he-list" hittest="false">{items}</Panel>',
        f'{t}\t<Panel class="he-line" hittest="false" />',
    ]
    lines += [f'{t}\t{option_row(row, items)}' for row, items in SIZE_ROWS]
    lines.append(f'{t}\t{move}')
    lines.append(f'{t}\t<Panel class="he-row" hittest="false"><Label hittest="false" class="he-n" text="{{s:all_n}}" />{button("he-all", "he_all")}</Panel>')
    lines.append(f'{t}</Panel>')
    return '\n'.join(lines)


def foot_right(foot_class='ra-foot-text'):
    return f'{button("he-side", "he_side")}<Label hittest="false" class="{foot_class}" text="" />{button("he-reset", "he_reset")}'


def grid_css(tok=TOKENS, scope='.ra-scope'):
    r = []
    a = lambda sel, **p: r.append(rule(sel, p))
    a('.tg', width='100%', height='100%', flow_children='down', visibility='collapse')
    a(f'{scope}.ed .tg', visibility='visible')
    a('.tg-r', width='100%', height=f'{1080 // GY}px', flow_children='right')
    a('.tg-c', width=f'{100 / GX:g}%', height='100%', border='1px solid rgba(250, 250, 250, 0.06)')
    a('.tg-gh', width='100%', height='100%', visibility='collapse')
    a('.tg-c:hover .tg-gh', visibility='visible')
    a('.tg-c:hover', background_color='rgba(250, 250, 250, 0.08)', border='1px solid rgba(250, 250, 250, 0.7)')
    cur = ', '.join(f'.tg.gc-{c}.gr-{r} #tg-c-{c}-{r}' for r in range(GY) for c in range(GX))
    a(cur, background_color='rgba(250, 250, 250, 0.12)', border='1px solid rgba(250, 250, 250, 0.9)')
    return ''.join(r)


def element_css(keys, default_pos, scales, tok=TOKENS, scope='.ra-scope'):
    r = []
    a = lambda sel, **p: r.append(rule(sel, p))
    a('.he-e', width='fit-children', height='fit-children', overflow='noclip')
    a('.he-in', width='fit-children', height='fit-children', transform_origin='50% 50%', overflow='noclip')
    for k in keys:
        a(f'.he-e-{k}', **xpos(default_pos[k][0]), **ypos(default_pos[k][1]))
        zn = zone(default_pos[k])
        a(f'.he-e-{k} .he-in', transform_origin=f'{ANCHOR_X[zn[1]]} {ANCHOR_Y[zn[0]]}')
    for x in range(FX):
        a(f'.he-e.x-{x}', **xpos(x))
    for y in range(FY):
        a(f'.he-e.y-{y}', **ypos(y))
    for i, scale in enumerate(scales):
        a(f'.he-e.z-{i} .he-in', pre_transform_scale2d=f'{scale:g}')
    for z in ('tl', 'tc', 'tr', 'bl', 'bc', 'br'):
        a(f'.he-e.a-{z} .he-in', transform_origin=f'{ANCHOR_X[z[1]]} {ANCHOR_Y[z[0]]}')
    a(', '.join(f'.he-e.b-{i} Label' for i in LOW), text_shadow=SHADOW)
    a('.he-e.hid', visibility='collapse')
    a(f'{scope}.ed .he-e', min_width='60px', min_height='24px')
    a(f'{scope}.ed .he-in', border='1px solid rgba(250, 250, 250, 0.3)')
    a(f'{scope}.ed .he-e.sel .he-in', border=f'1px solid {tok["primary"]}')
    a(f'{scope}.ed .he-e.hid', visibility='visible', opacity='0.35')
    a(f'{scope}.ed .he-e.js-off', visibility='collapse')
    return ''.join(r)


def body_css(tok=TOKENS, keys=(), win='.ra-hudset', rows=SIZE_ROWS):
    r = []
    a = lambda sel, **p: r.append(rule(sel, p))
    text = dict(font_family='Stratum2, "Arial Unicode MS"', font_weight='bold')
    fade = dict(transition_property='background-color', transition_duration='0.1s')
    hover = dict(background_color=tok['raised'], sound='"UIPanorama.generic_button_rollover"')
    a(win, margin_right='230px', background_color=WIN_BG)
    a(f'{win}.he-left', margin_left='230px', margin_right='0px')
    a('.he-body', width='100%', flow_children='down', padding='2px 0px 7px 0px')
    a('.he-line', width='100%', height='1px', margin='6px 0px 6px 0px', background_color=tok['hair'])
    a('.he-row', width='100%', height='31px', flow_children='right', padding='0px 14px')
    a('Label.he-n', width='fill-parent-flow(1.0)', vertical_align='middle', padding_top='2px', **text, font_size='14px', color=tok['soft'], white_space='nowrap')
    a('.he-opts', height='25px', vertical_align='middle', flow_children='right', padding='1px 0px 1px 1px', background_color=tok['track'], border_radius='3px')
    a('.he-o', height='100%', min_width='34px', padding='0px 8px', margin_right='1px', background_color=tok['field'], **fade)
    a('.he-o:hover', **hover)
    a('Label.he-ot', horizontal_align='center', vertical_align='middle', padding_top='2px', **text, font_size='13px', color=tok['soft'], white_space='nowrap')
    a('.he-o.he-o-arw', width='30px', min_width='30px', padding='0px 4px')
    a('.he-arw', width='22px', height='22px', horizontal_align='center', vertical_align='middle', background_image=f'url("{ARROW}")', background_size='100% 100%', background_repeat='no-repeat', wash_color=tok['soft'])
    a('.he-o:hover .he-arw', wash_color=tok['text'])
    a('.he-arw-l', transform='rotateZ( 0deg )')
    a('.he-arw-u', transform='rotateZ( 90deg )')
    a('.he-arw-d', transform='rotateZ( -90deg )')
    a('.he-arw-r', transform='rotateZ( 180deg )')
    a('.he-o:hover Label.he-ot', color=tok['text'])
    a('.he-list', width='100%', flow_children='down', padding='0px 6px')
    a('.he-it', width='100%', height='27px', flow_children='right', padding='0px 6px', border_left='2px solid rgba(0, 0, 0, 0)', **fade)
    a('.he-it:hover', background_color=tok['row'], sound='"UIPanorama.generic_button_rollover"')
    a('.he-cb', width='16px', height='16px', vertical_align='middle', margin_right='9px', border=f'2px solid {tok["dim"]}', border_radius='3px')
    a('.he-cb:hover', border=f'2px solid {tok["text"]}')
    a('.he-cbi', width='6px', height='6px', horizontal_align='center', vertical_align='middle', visibility='collapse')
    a('Label.he-itn', vertical_align='middle', padding_top='2px', **text, font_size='14px', color=tok['soft'])
    a('.he-btn', height='25px', vertical_align='middle', padding='0px 11px', background_color=tok['field'], border=f'1px solid {tok["track"]}', border_radius='3px', **fade)
    a('.he-btn:hover', **hover)
    a('Label.he-btn-t', vertical_align='middle', padding_top='2px', **text, font_size='13px', color=tok['soft'], white_space='nowrap')
    a('Label.he-hint', margin='6px 14px 6px 14px', **text, font_size='13px', color=tok['soft'])
    for k in keys:
        a(f'{win}.es-{k} .he-it-{k}', background_color=tok['raised'], border_left=f'2px solid {tok["primary"]}')
        a(f'{win}.es-{k} .he-it-{k} Label.he-itn', color=tok['text'])
        a(f'{win}.vis-{k} .he-cb-{k}', border=f'2px solid {tok["primary"]}')
        a(f'{win}.vis-{k} .he-cb-{k} .he-cbi', visibility='visible', background_color=tok['primary'])
    a(', '.join(f'{win}.sel-{row}-{i} .he-o-{row}-{i}' for row, items in rows for i in items), background_color=tok['primary'])
    a(', '.join(f'{win}.sel-{row}-{i} .he-o-{row}-{i} Label.he-ot' for row, items in rows for i in items), color='#ffffff')
    return ''.join(r)
