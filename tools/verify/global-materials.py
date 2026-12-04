"""The sheet's controls against the global classes, state by state, in both themes: every button
variant, the chip (rest, hover, pressed, chosen, focus), field, select, textarea, link, tag and the
brand tile, as computed styles - and each one's hit area measured the way a finger meets it
(elementsFromPoint across the control's middle), which the sheet does not draw but the owner's rule
does: 44px for a control, 24 for a text link.
usage: python3 global-materials.py [--port 9501] [light|dark ...]"""
import json, sys, time
from cdp import Chrome

args = sys.argv[1:]
port = 9501
if '--port' in args:
    k = args.index('--port'); port = int(args[k + 1]); del args[k:k + 2]
themes = args or ['light', 'dark']

PROPS = ['height', 'width', 'paddingLeft', 'borderTopLeftRadius', 'borderTopWidth', 'borderTopColor', 'backgroundColor', 'backgroundImage',
         'color', 'fontSize', 'fontWeight', 'lineHeight', 'letterSpacing', 'boxShadow', 'gap', 'outline', 'scale', 'translate', 'transform']
# name, sheet markup, live markup, states the sheet draws with is-* classes (live: forced pseudo-classes)
PAIRS = [
    ('button primary', '<a class="btn btn--primary">See the work</a>', '<a class="folio-button folio-button--primary" href="#">See the work</a>', ['hover', 'active', 'focus']),
    ('button', '<a class="btn">Get in touch</a>', '<a class="folio-button" href="#">Get in touch</a>', ['hover', 'active', 'focus']),
    ('button accent', '<a class="btn btn--accent">Send</a>', '<a class="folio-button folio-button--accent" href="#">Send</a>', ['hover']),
    ('button ghost', '<a class="btn btn--ghost">Cancel</a>', '<a class="folio-button folio-button--ghost" href="#">Cancel</a>', ['hover']),
    ('button small', '<a class="btn btn--small">Cancel</a>', '<a class="folio-button folio-button--small" href="#">Cancel</a>', ['hover']),
    ('button icon small', '<a class="btn btn--icon btn--small"><svg class="i"></svg></a>', '<a class="folio-button folio-button--icon folio-button--small" href="#" aria-label="x"><folio-icon></folio-icon></a>', []),
    ('chip', '<span class="chip">Code <small>3</small></span>', '<a class="folio-chip" href="#">Code <small>3</small></a>', ['hover', 'active', 'focus']),
    ('chip on', '<span class="chip on">Code <small>3</small></span>', '<a class="folio-chip" href="#" aria-current="true">Code <small>3</small></a>', []),
    ('field', '<input class="inp" value="onise@example.com">', '<input class="folio-input" value="onise@example.com">', ['focus']),
    ('field error', '<input class="inp inp--err" value="onise@">', '<input class="folio-input" aria-invalid="true" value="onise@">', []),
    ('select', '<select class="inp sel"><option>Fullstack</option></select>', '<select class="folio-select"><option>Fullstack</option></select>', []),
    ('textarea', '<textarea class="inp">Text</textarea>', '<textarea class="folio-textarea">Text</textarea>', []),
    ('link', '<a class="lnk">Read the case study</a>', '<a class="folio-link" href="#">Read the case study</a>', ['hover', 'focus']),
    ('tag', '<span class="tag">Angular</span>', '<span class="folio-tag">Angular</span>', []),
    ('icon button', '<button class="ibtn" aria-label="Dark"><svg class="i"></svg></button>', '<button class="folio-icon-button" aria-label="Dark"><folio-icon></folio-icon></button>', ['hover', 'active', 'focus']),
]
SHEET_STATE = {'hover': 'is-hover', 'active': 'is-active', 'focus': 'is-focus'}
LIVE_STATE = {'hover': ['hover'], 'active': ['hover', 'active'], 'focus': ['focus', 'focus-visible']}

MEASURE = r"""(el) => { const cs = getComputedStyle(el); const r = el.getBoundingClientRect(); const o = {};
  for (const p of %s) o[p] = p === 'height' ? Math.round(r.height) + 'px' : p === 'width' ? '-' : p === 'outline' ? (cs.outlineStyle === 'none' ? 'none' : cs.outlineWidth + ' ' + cs.outlineColor + ' +' + cs.outlineOffset) : cs[p];
  return o; }""" % json.dumps(PROPS)

HIT = r"""(el) => { const r = el.getBoundingClientRect(); const cx = (r.left + r.right) / 2, cy = (r.top + r.bottom) / 2;
  const hits = (x, y) => document.elementsFromPoint(x, y).some(e => e === el || el.contains(e));
  let up = 0, down = 0; while (up < 40 && hits(cx, cy - up - 0.5)) up++; while (down < 40 && hits(cx, cy + down + 0.5)) down++;
  return Math.round(up + down + 1); }"""


def place(ch, markup, into):
    return ch.evaluate(r"""(() => { document.querySelectorAll('[data-gm]').forEach(e => e.remove());
      const host = document.createElement('div'); host.setAttribute('data-gm', '1');
      host.style.cssText = 'position:fixed;left:40px;top:120px;padding:40px;z-index:99999;background:var(--folio-bg, var(--bg))';
      host.className = 's'; host.innerHTML = %s; (%s || document.body).appendChild(host); return 1; })()""" % (json.dumps(markup), into or 'null'))


ch = Chrome(width=1400, height=900, port=port)
try:
    for theme in themes:
        ch.navigate(f'http://localhost:8768/?v=5&theme={theme}&w=1280', 3)
        into = None
        if theme == 'dark':
            into = "([...document.querySelectorAll('.frame__c')].find(x => x.firstElementChild && x.firstElementChild.textContent.trim().endsWith('· მუქი') && x.firstElementChild.textContent.includes('ყველა მდგომარეობა'))?.parentElement.querySelector('.screen'))"
        sheet = {}
        for name, sm, _, states in PAIRS:
            for st in [None] + states:
                m = sm.replace('class="', f'class="{SHEET_STATE[st]} ', 1) if st else sm
                place(ch, m, into)
                sheet[(name, st)] = ch.evaluate("(%s)(document.querySelector('[data-gm]').firstElementChild)" % MEASURE)
        ch.navigate('http://localhost:4200/contact', 3.5)
        if theme == 'dark':
            ch.evaluate("document.documentElement.setAttribute('data-theme','dark')")
        time.sleep(0.5)
        ch.call('DOM.enable'); ch.call('CSS.enable')
        print('=====', theme)
        for name, _, lm, states in PAIRS:
            for st in [None] + states:
                place(ch, lm, None)
                time.sleep(0.05)
                doc = ch.call('DOM.getDocument', depth=0)
                node = ch.call('DOM.querySelector', nodeId=doc['root']['nodeId'], selector='[data-gm] > *')['nodeId']
                if st:
                    ch.call('CSS.forcePseudoState', nodeId=node, forcedPseudoClasses=LIVE_STATE[st])
                time.sleep(0.4)
                got = ch.evaluate("(%s)(document.querySelector('[data-gm]').firstElementChild)" % MEASURE)
                hit = ch.evaluate("(%s)(document.querySelector('[data-gm]').firstElementChild)" % HIT) if not st else None
                if st:
                    ch.call('CSS.forcePseudoState', nodeId=node, forcedPseudoClasses=[])
                want = sheet[(name, st)]
                diffs = [f'{p}: sheet {want[p]} | live {got[p]}' for p in PROPS if want[p] != got[p]]
                label = f'{name}' + (f' / {st}' if st else '') + (f' (hit {hit}px)' if hit else '')
                print(f'-- {label}: ' + ('same' if not diffs else ''))
                for d in diffs:
                    print('     ' + d)
finally:
    ch.close()
