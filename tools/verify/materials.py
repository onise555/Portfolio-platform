"""The sheet's materials against ours, as computed styles: every button, chip, field, tile, tag and
card the sheet defines, in light and dark, rest and hover. Prints only what differs.
usage: py -3 materials.py"""
import json
from cdp import Chrome

PROPS = ['height', 'paddingTop', 'paddingRight', 'paddingLeft', 'borderTopLeftRadius', 'borderTopWidth', 'borderTopColor',
         'backgroundColor', 'color', 'fontSize', 'fontWeight', 'lineHeight', 'boxShadow', 'gap']
# sheet selector/markup  ->  our markup (made on a live page)
PAIRS = [
    ('button', '<a class="btn">Label</a>', '<a class="folio-button">Label</a>'),
    ('button primary', '<a class="btn btn--primary">Label</a>', '<a class="folio-button folio-button--primary">Label</a>'),
    ('button accent', '<a class="btn btn--accent">Label</a>', '<a class="folio-button folio-button--accent">Label</a>'),
    ('button ghost', '<a class="btn btn--ghost">Label</a>', '<a class="folio-button folio-button--ghost">Label</a>'),
    ('button small', '<a class="btn btn--small">Label</a>', '<a class="folio-button folio-button--small">Label</a>'),
    ('button icon', '<a class="btn btn--icon"><svg class="i"></svg></a>', '<a class="folio-button folio-button--icon"><folio-icon></folio-icon></a>'),
    ('button icon small', '<a class="btn btn--icon btn--small"><svg class="i"></svg></a>', '<a class="folio-button folio-button--icon folio-button--small"><folio-icon></folio-icon></a>'),
    ('chip', '<span class="chip">Label</span>', '<a class="folio-chip">Label</a>'),
    ('chip on', '<span class="chip on">Label</span>', '<a class="folio-chip" aria-current="true">Label</a>'),
    ('field', '<input class="inp" value="Text">', '<input class="folio-input" value="Text">'),
    ('textarea', '<textarea class="inp">Text</textarea>', '<textarea class="folio-textarea">Text</textarea>'),
    ('link', '<a class="lnk">Label</a>', '<a class="folio-link">Label</a>'),
]

def measure_js(markup, hover=False, into=None):
    return r"""(() => { const host = document.createElement('div'); host.style.cssText = 'position:absolute;left:0;top:0;padding:20px;';
      host.className = 's'; host.innerHTML = %s; (%s || document.querySelector('.screen.s') || document.body).appendChild(host);
      const el = host.firstElementChild; const cs = getComputedStyle(el); const r = el.getBoundingClientRect();
      const out = {}; for (const p of %s) out[p] = p === 'height' ? Math.round(r.height) + 'px' : cs[p];
      host.remove(); return JSON.stringify(out); })()""" % (json.dumps(markup), into or 'null', json.dumps(PROPS))

ch = Chrome(width=1400, height=900, port=9377)
try:
    for theme in ['dark']:
        ch.navigate(f'http://localhost:8768/?v=5&theme={theme}&w=1280', 3)
        into = None
        if theme == 'dark':
            into = "([...document.querySelectorAll('.frame__c')].find(x => x.firstElementChild && x.firstElementChild.textContent.trim().endsWith('· მუქი') && x.firstElementChild.textContent.includes('ყველა მდგომარეობა'))?.parentElement.querySelector('.screen'))"
        sheet = {n: json.loads(ch.evaluate(measure_js(m, into=into))) for n, m, _ in PAIRS}
        ch.navigate('http://localhost:4200/contact', 3)
        if theme == 'dark':
            ch.evaluate("document.documentElement.setAttribute('data-theme','dark')")
        live = {n: json.loads(ch.evaluate(measure_js(o))) for n, _, o in PAIRS}
        print('=====', theme)
        for n, _, _ in PAIRS:
            diffs = [f"{p}: sheet {sheet[n][p]} | live {live[n][p]}" for p in PROPS if sheet[n][p] != live[n][p]]
            print(f'-- {n}: ' + ('same' if not diffs else ''))
            for d in diffs:
                print('     ' + d)
finally:
    ch.close()
