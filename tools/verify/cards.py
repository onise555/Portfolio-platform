"""The sheet's "cards, every style" frame against the live cards, part by part, by computed style.
usage: py -3 cards.py [light|dark]"""
import json, sys, time
from cdp import Chrome

theme = sys.argv[1] if len(sys.argv) > 1 else 'light'
PROPS = ['width', 'height', 'borderTopLeftRadius', 'paddingTop', 'paddingRight', 'paddingBottom', 'paddingLeft',
         'backgroundColor', 'borderTopWidth', 'borderTopColor', 'boxShadow', 'color', 'fontFamily', 'fontSize',
         'fontWeight', 'lineHeight', 'letterSpacing', 'textTransform', 'gap', 'aspectRatio']
M = """(el) => { if (!el) return null; const cs = getComputedStyle(el); const r = el.getBoundingClientRect(); const o = {};
  for (const p of %s) o[p] = p === 'width' ? Math.round(r.width) + 'px' : p === 'height' ? Math.round(r.height) + 'px'
    : p === 'aspectRatio' ? (r.height ? (r.width / r.height).toFixed(2) : '-') : p === 'fontFamily' ? cs.fontFamily.split(',')[0] : cs[p];
  return o; }""" % json.dumps(PROPS)
# part, sheet selector inside #cards, live page, live selector, props to compare (None = the type props)
TYPE = ['color', 'fontFamily', 'fontSize', 'fontWeight', 'lineHeight', 'letterSpacing', 'textTransform']
BOX = ['borderTopLeftRadius', 'paddingTop', 'paddingRight', 'paddingBottom', 'paddingLeft', 'backgroundColor', 'borderTopWidth', 'borderTopColor', 'boxShadow']
PAIRS = [
    ('work card · cover', '.card__cover', '/work', '.row__cover', ['borderTopLeftRadius', 'aspectRatio', 'backgroundColor']),
    ('work card · meta', '.card .meta', '/work', '.row__meta', TYPE),
    ('work card · title', '.card__title', '/work', '.row__title', TYPE),
    ('work card · line', '.card__sum', '/work', '.row__summary', TYPE),
    ('bento card', '.bc', '/', '.bc', BOX),
    ('bento · title', '.bc .h3', '/', '.bc__h h2, .bc__h h3, .bc__h .h3', TYPE),
    ('bento · link', '.bc .lnk', '/', '.bc .lnk', TYPE),
    ('row · tile', '.bc .row-i .tile', '/', '.row-i .tile, .row-i folio-brand', ['width', 'height', 'borderTopLeftRadius', 'backgroundColor', 'borderTopWidth', 'borderTopColor']),
    ('row · role', '.bc .row-i b', '/', '.row-i b', TYPE),
    ('row · company', '.bc .row-i .co', '/', '.row-i .co', TYPE),
    ('row · date', '.bc .row-i .meta', '/', '.row-i .meta', TYPE),
    ('skill tile', '.skill', '/about', '.skill', BOX),
    ('skill · mark', '.skill .tile', '/about', '.skill folio-brand', ['width', 'height', 'borderTopLeftRadius', 'backgroundColor', 'borderTopWidth']),
    ('skill · name', '.skill b', '/about', '.skill b', TYPE),
    ('skill · level', '.skill div > span', '/about', '.skill__meta', TYPE),
    ('reference card', '.ref', '/about', '.ref', BOX),
    ('reference · quote', '.ref q', '/about', '.ref blockquote p', TYPE),
    ('reference · avatar', '.ref .who i', '/about', '.who__avatar', ['width', 'height', 'borderTopLeftRadius', 'backgroundColor', 'color', 'fontSize', 'fontWeight']),
    ('reference · name', '.ref .who b', '/about', '.who__name b', TYPE),
    ('reference · context', '.ref .who span span', '/about', '.who__name > span', TYPE),
]
ch = Chrome(width=1400, height=900, port=9379)
try:
    ch.navigate(f'http://localhost:8768/?v=5&theme={theme}&w=1280', 3)
    root = "document.querySelector('#cards')" if theme == 'light' else "(document.querySelector('#cards-dark') || document.querySelector('#cards'))"
    sheet = {n: json.loads(ch.evaluate("JSON.stringify((%s)(%s.querySelector(%s)))" % (M, root, json.dumps(s)))) for n, s, _, _, _ in PAIRS}
    page = None
    for n, _, path, sel, props in PAIRS:
        if path != page:
            ch.set_width(1280, 900)
            ch.navigate('http://localhost:4200' + path, 4)
            if theme == 'dark':
                ch.evaluate("document.documentElement.setAttribute('data-theme','dark')"); time.sleep(0.6)
            page = path
        live = json.loads(ch.evaluate("JSON.stringify((%s)([...document.querySelectorAll(%s)].find(e => e.getBoundingClientRect().width > 0)))" % (M, json.dumps(sel))))
        want = sheet[n]
        if not want or not live:
            print(f'-- {n}: missing (sheet {bool(want)}, live {bool(live)})'); continue
        diffs = [f'{p}: sheet {want[p]} | live {live[p]}' for p in props if want[p] != live[p]]
        print(f'-- {n}: ' + ('same' if not diffs else ''))
        for d in diffs:
            print('     ' + d)
finally:
    ch.close()
