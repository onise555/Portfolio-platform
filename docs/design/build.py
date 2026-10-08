"""Build the design reference: tokens for three palettes (light and dark, measured), the brand
sprite, and the template, into index.html."""
import io, json, os, re

HERE = os.path.dirname(os.path.abspath(__file__))

def lum(h):
    h = h.lstrip('#'); c = [int(h[i:i+2], 16) / 255 for i in (0, 2, 4)]
    c = [x / 12.92 if x <= 0.03928 else ((x + 0.055) / 1.055) ** 2.4 for x in c]
    return 0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2]

def cr(a, b):
    a, b = lum(a), lum(b); return (max(a, b) + 0.05) / (min(a, b) + 0.05)

NEUTRAL_L = dict(bg='#FFFFFF', surface='#FFFFFF', raised='#F4F4F4', sunk='#EBEBEB', border='#E4E4E4', control='#8A8A8A',
                 ink='#0A0A0A', text='#262626', muted='#5F5F5F', faint='#6E6E6E', error='#C62828', signal='#1B9C5B',
                 shadow='0 1px 2px rgb(0 0 0 / .05), 0 16px 40px -24px rgb(0 0 0 / .25)')
NEUTRAL_D = dict(bg='#0A0A0A', surface='#111111', raised='#1A1A1A', sunk='#000000', border='#242424', control='#6E6E6E',
                 ink='#F5F5F5', text='#D6D6D6', muted='#A3A3A3', faint='#8A8A8A', error='#FF6B6B', signal='#3FD58A',
                 shadow='0 0 0 1px #242424')

PALETTES = {
    'ink': {
        'light': dict(NEUTRAL_L, faint='#6E6E6E', accent='#1A4FD6', accentSoft='#EAF0FF', onAccent='#FFFFFF'),
        'dark': dict(NEUTRAL_D, accent='#7FA6FF', accentSoft='#15233F', onAccent='#0A0A0A'),
    },
    'cobalt': {
        'light': dict(NEUTRAL_L, accent='#1A4FD6', accentSoft='#EAF0FF', onAccent='#FFFFFF'),
        'dark': dict(NEUTRAL_D, accent='#7FA6FF', accentSoft='#15233F', onAccent='#0A0A0A'),
    },
    'ivory': {
        'light': dict(bg='#F6F5F1', surface='#FFFFFF', raised='#EDEBE5', sunk='#E4E2DB', border='#E1DFD8', control='#8B8882',
                      ink='#141412', text='#2B2A27', muted='#5F5D57', faint='#6B6962', error='#B3261E', signal='#2E8B57',
                      shadow='0 1px 2px rgb(20 20 18 / .05), 0 16px 40px -24px rgb(20 20 18 / .25)',
                      accent='#141412', accentSoft='#ECEAE3', onAccent='#FFFFFF'),
        'dark': dict(bg='#121211', surface='#1A1A18', raised='#22221F', sunk='#0B0B0A', border='#2D2D2A', control='#747069',
                     ink='#F4F2EC', text='#D7D4CC', muted='#A6A39A', faint='#8C8982', error='#FF7B72', signal='#4CCB86',
                     shadow='0 0 0 1px #2D2D2A', accent='#F4F2EC', accentSoft='#262622', onAccent='#121211'),
    },
}

def block(t):
    return ''.join(f'--{k}:{v};' for k, v in t.items())

def measure():
    rows = []
    for name, p in PALETTES.items():
        for mode, t in p.items():
            pairs = {'ink': cr(t['ink'], t['bg']), 'text': cr(t['text'], t['bg']), 'muted': cr(t['muted'], t['bg']),
                     'faint': cr(t['faint'], t['bg']), 'faint/raised': cr(t['faint'], t['raised']),
                     'control': cr(t['control'], t['surface']), 'accent': cr(t['accent'], t['bg']),
                     'onAccent': cr(t['onAccent'], t['accent']), 'error': cr(t['error'], t['bg']), 'signal': cr(t['signal'], t['bg'])}
            rows.append((name, mode, {k: round(v, 2) for k, v in pairs.items()}))
    return rows

def tokens_css():
    css = []
    ink_l, ink_d = PALETTES['ink']['light'], PALETTES['ink']['dark']
    css.append(f':root{{{block(ink_l)}}}')
    css.append(f'@media (prefers-color-scheme: dark){{:root:not([data-theme="light"]){{{block(ink_d)}color-scheme:dark}}}}')
    for name, p in PALETTES.items():
        css.append(f'[data-palette="{name}"]{{{block(p["light"])}color-scheme:light}}')
        css.append(f'[data-palette="{name}"][data-theme="dark"]{{{block(p["dark"])}color-scheme:dark}}')
        # the dark band: the palette's night, wherever the band is
        css.append(f'[data-palette="{name}"] .band{{{block(p["dark"])}color-scheme:dark}}')
    return '\n'.join(css)

def sprite():
    brands = json.load(io.open(os.path.join(HERE, 'brands.json'), encoding='utf-8'))
    mono = {'github', 'angular', 'unity'}  # near-black or white marks follow the ink
    parts = []
    for key, b in brands.items():
        if not b: continue
        fill = 'currentColor' if key in mono else '#' + b['hex']
        parts.append(f'<symbol id="b-{key}" viewBox="0 0 24 24"><path fill="{fill}" d="{b["path"]}"/></symbol>')
    for key in ('csharp', 'linkedin'):
        svg = io.open(os.path.join(HERE, '..', '..', '..', '..', '..', '..', '..', 'Desktop', 'folio-platform', 'folio-app', 'public', 'brands', key + '.svg'), encoding='utf-8').read() \
            if False else io.open(f'C:/Users/tsots/Desktop/folio-platform/folio-app/public/brands/{key}.svg', encoding='utf-8').read()
        inner = re.sub(r'^<svg[^>]*>|</svg>\s*$', '', svg.strip())
        parts.append(f'<symbol id="b-{key}" viewBox="0 0 128 128">{inner}</symbol>')
    parts.append('<symbol id="b-microsoft" viewBox="0 0 24 24"><rect x="2" y="2" width="9.5" height="9.5" fill="#F25022"/><rect x="12.5" y="2" width="9.5" height="9.5" fill="#7FBA00"/><rect x="2" y="12.5" width="9.5" height="9.5" fill="#00A4EF"/><rect x="12.5" y="12.5" width="9.5" height="9.5" fill="#FFB900"/></symbol>')
    return '<svg width="0" height="0" style="position:absolute" aria-hidden="true">' + ''.join(parts) + '</svg>'

if __name__ == '__main__':
    for name, mode, pairs in measure():
        bad = [k for k, v in pairs.items() if (v < 3 if k in ('control',) else v < 4.5)]
        print(name, mode, pairs, 'LOW:' + ','.join(bad) if bad else 'ok')
    t = io.open(os.path.join(HERE, 'template.html'), encoding='utf-8').read()
    out = t.replace('/*TOKENS*/', tokens_css()).replace('<!--BRANDS-->', sprite())
    io.open(os.path.join(HERE, 'index.html'), 'w', encoding='utf-8', newline='\n').write(out)
    print('index.html', len(out) // 1024, 'KB')
