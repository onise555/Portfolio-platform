"""Build the design reference: the ink palette (light and dark, measured), the swatch rows, the
brand sprite, and the template, into index.html."""
import io, json, os, re

HERE = os.path.dirname(os.path.abspath(__file__))

def lum(h):
    h = h.lstrip('#'); c = [int(h[i:i+2], 16) / 255 for i in (0, 2, 4)]
    c = [x / 12.92 if x <= 0.03928 else ((x + 0.055) / 1.055) ** 2.4 for x in c]
    return 0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2]

def cr(a, b):
    a, b = lum(a), lum(b); return (max(a, b) + 0.05) / (min(a, b) + 0.05)

# v5: the neutrals carry a trace of the cobalt, so the greys read as chosen rather than default;
# four surfaces in the dark (bg, panel, surface, raised) that can be told apart.
# v11: `edge` is the edge of a thing you can press - a button, a field, a chip, a brand tile - a
# step darker than the hairline between things, so a control reads as a control on pure white
# (and, in the dark, lifts off the surface) before the pointer reaches it; `control` stays the
# hover edge.
LIGHT = dict(bg='#FFFFFF', panel='#F5F6F8', surface='#FFFFFF', raised='#EEF0F3', sunk='#E4E7EB', border='#E2E4E9', edge='#CDD1D9', control='#858A95',
             ink='#0B0C0F', text='#23252B', muted='#575C68', faint='#646974', accent='#1D4ED8', accentSoft='#E8EEFF', onAccent='#FFFFFF',
             signal='#15803D', error='#C62828',
             shadow='0 1px 2px rgb(11 12 15 / .05), 0 16px 40px -24px rgb(11 12 15 / .25)',
             shadowLg='0 2px 6px rgb(11 12 15 / .06), 0 32px 80px -32px rgb(11 12 15 / .4)',
             shadowBtn='0 1px 2px rgb(11 12 15 / .05)', btnEdge='inset 0 -1px 0 rgb(0 0 0 / .14)')
DARK = dict(bg='#0B0C10', panel='#0F1116', surface='#15171E', raised='#1E2129', sunk='#06070A', border='#272A33', edge='#363A46', control='#6F7482',
            ink='#F4F5F8', text='#D2D5DC', muted='#A0A5B1', faint='#878D9A', accent='#8AB0FF', accentSoft='#172644', onAccent='#0B0C10',
            signal='#3DD68C', error='#FF6B6B',
            shadow='0 0 0 1px #272A33', shadowLg='0 0 0 1px #272A33, 0 32px 80px -32px rgb(0 0 0 / .8)',
            shadowBtn='none', btnEdge='inset 0 1px 0 rgb(255 255 255 / .08)')
PALETTES = {'ink': {'light': LIGHT, 'dark': DARK}}
SWATCHES = ('bg', 'panel', 'raised', 'border', 'edge', 'control', 'faint', 'muted', 'text', 'ink', 'accent')

def block(t):
    return ''.join(f'--{k}:{v};' for k, v in t.items())

def measure(t):
    return {'ink': cr(t['ink'], t['bg']), 'text': cr(t['text'], t['bg']), 'muted': cr(t['muted'], t['bg']),
            'faint': cr(t['faint'], t['bg']), 'faint/raised': cr(t['faint'], t['raised']), 'faint/panel': cr(t['faint'], t['panel']),
            'control': cr(t['control'], t['surface']), 'accent': cr(t['accent'], t['bg']), 'accent/surface': cr(t['accent'], t['surface']),
            'onAccent': cr(t['onAccent'], t['accent']), 'error': cr(t['error'], t['bg']), 'signal': cr(t['signal'], t['bg']),
            'bg/panel': cr(t['bg'], t['panel']), 'surface/bg': cr(t['surface'], t['bg']), 'raised/surface': cr(t['raised'], t['surface'])}

def tokens_css():
    css = [f':root{{{block(LIGHT)}}}',
           f'@media (prefers-color-scheme: dark){{:root:not([data-theme="light"]){{{block(DARK)}color-scheme:dark}}}}',
           f'[data-theme="light"]{{{block(LIGHT)}color-scheme:light}}',
           f'[data-theme="dark"]{{{block(DARK)}color-scheme:dark}}',
           f'.band{{{block(DARK)}color-scheme:dark}}']
    return '\n'.join(css)

def swatches(t):
    return ''.join(f'<div><i style="background:{t[k]}"></i>{k}</div>' for k in SWATCHES)

def numbers(t, mode):
    m = measure(t)
    names = {'ink': 'მელანი', 'text': 'ტექსტი', 'muted': 'მეორეხარისხოვანი', 'faint': 'მკრთალი', 'accent': 'კობალტი', 'error': 'შეცდომა', 'signal': 'მწვანე'}
    return ' · '.join(f'{names[k]} {m[k]:.1f}:1' for k in ('ink', 'text', 'muted', 'faint', 'accent', 'error', 'signal')) + f' · მკრთალი პანელზე {m["faint/panel"]:.1f}:1'

def palette_names(t, mode):
    return (f'ქაღალდი {t["bg"]} · პანელი {t["panel"]} · ქარდი {t["surface"]} · ამოწეული {t["raised"]} · ხაზი {t["border"]} · კონტროლის კიდე {t["edge"]} · hover-კიდე {t["control"]} · აქცენტი {t["accent"]}')

def sprite():
    brands = json.load(io.open(os.path.join(HERE, 'brands.json'), encoding='utf-8'))
    mono = {'github', 'unity'}  # near-black or white marks follow the ink
    parts = []
    for key, b in brands.items():
        if not b: continue
        fill = 'currentColor' if key in mono else '#' + ('DD0031' if key == 'angular' else b['hex'])
        parts.append(f'<symbol id="b-{key}" viewBox="0 0 24 24"><path fill="{fill}" d="{b["path"]}"/></symbol>')
    for key in ('csharp', 'linkedin'):
        svg = io.open(f'C:/Users/tsots/Desktop/folio-platform/folio-app/public/brands/{key}.svg', encoding='utf-8').read()
        inner = re.sub(r'^<svg[^>]*>|</svg>\s*$', '', svg.strip())
        parts.append(f'<symbol id="b-{key}" viewBox="0 0 128 128">{inner}</symbol>')
    parts.append('<symbol id="b-microsoft" viewBox="0 0 24 24"><rect x="2" y="2" width="9.5" height="9.5" fill="#F25022"/><rect x="12.5" y="2" width="9.5" height="9.5" fill="#7FBA00"/><rect x="2" y="12.5" width="9.5" height="9.5" fill="#00A4EF"/><rect x="12.5" y="12.5" width="9.5" height="9.5" fill="#FFB900"/></symbol>')
    return '<svg width="0" height="0" style="position:absolute" aria-hidden="true">' + ''.join(parts) + '</svg>'

if __name__ == '__main__':
    for mode, t in (('light', LIGHT), ('dark', DARK)):
        m = measure(t)
        bad = [k for k, v in m.items() if k in ('ink', 'text', 'muted', 'faint', 'faint/raised', 'faint/panel', 'accent', 'accent/surface', 'onAccent', 'error') and v < 4.5]
        print(mode, {k: round(v, 2) for k, v in m.items()}, 'LOW:' + ','.join(bad) if bad else 'ok')
    t = io.open(os.path.join(HERE, 'template.html'), encoding='utf-8').read()
    out = (t.replace('/*TOKENS*/', tokens_css()).replace('<!--BRANDS-->', sprite())
            .replace('<!--SW-LIGHT-->', swatches(LIGHT)).replace('<!--SW-DARK-->', swatches(DARK))
            .replace('<!--CR-LIGHT-->', numbers(LIGHT, 'light')).replace('<!--CR-DARK-->', numbers(DARK, 'dark'))
            .replace('<!--PAL-LIGHT-NAMES-->', palette_names(LIGHT, 'light')).replace('<!--PAL-DARK-NAMES-->', palette_names(DARK, 'dark')))
    io.open(os.path.join(HERE, 'index.html'), 'w', encoding='utf-8', newline='\n').write(out)
    # the artifact gets its viewport meta from the publish skeleton
    io.open(os.path.join(HERE, 'artifact.html'), 'w', encoding='utf-8', newline='\n').write(
        out.replace('<meta name="viewport" content="width=device-width, initial-scale=1, viewport-fit=cover">\n', '', 1))
    print('index.html', len(out) // 1024, 'KB')
