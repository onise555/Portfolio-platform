"""The sheet's "every state" frame against the live controls, state by state, by computed style.
The sheet draws its states with .is-hover/.is-active/.is-focus; the live page gets the same states
forced through CSS.forcePseudoState on its real elements. Prints only what differs.
usage: py -3 elements.py [light|dark]"""
import json, sys, time
from cdp import Chrome

theme = sys.argv[1] if len(sys.argv) > 1 else 'light'
MEASURE = r"""(el) => { const cs = getComputedStyle(el); const r = el.getBoundingClientRect();
  const ic = el.querySelector('svg, folio-icon'); const icr = ic ? ic.getBoundingClientRect() : null;
  const m = new DOMMatrix(cs.transform === 'none' ? undefined : cs.transform);
  const sc = (cs.scale && cs.scale !== 'none' ? parseFloat(cs.scale) : 1) * m.a;
  const ty = (cs.translate && cs.translate !== 'none' ? parseFloat(cs.translate.split(' ')[1] || 0) : 0) + m.f;
  return { h: Math.round(r.height / sc) + 'px', padX: cs.paddingLeft + ' ' + cs.paddingRight, radius: cs.borderTopLeftRadius,
    border: cs.borderTopWidth + ' ' + cs.borderTopColor, bg: cs.backgroundColor, color: cs.color,
    font: cs.fontSize + ' ' + cs.fontWeight, shadow: cs.boxShadow,
    outline: cs.outlineStyle === 'none' ? 'none' : cs.outlineWidth + ' ' + cs.outlineStyle + ' ' + cs.outlineColor + ' +' + cs.outlineOffset,
    scale: sc.toFixed(2), ty: ty.toFixed(1), opacity: cs.opacity, icon: icr ? Math.round(icr.width / sc) + 'px' : '-' }; }"""

TILE_PAGE = sys.argv[2] if len(sys.argv) > 2 else '/contact'
TILE_SEL = sys.argv[3] if len(sys.argv) > 3 else 'a.ways__tile'
ROWS = ['button', 'secondary', 'chip', 'field', 'icon button', 'link']
STATE_OF = {'default': [], 'hover': ['hover'], 'pressed': ['hover', 'active'], 'pressed 0.94×': ['hover', 'active'],
            'focus-visible': ['focus', 'focus-visible'], 'focus': ['focus', 'focus-visible'], 'selected': [],
            'ფილა default': [], 'ფილა hover': ['hover'], 'ფილა pressed': ['hover', 'active'],
            'hover — ისარი 3px': ['hover']}

# where each row's real element lives, and how a state the page cannot force is set
LIVE = {
    'button': ('/', '.folio-button--primary'),
    'secondary': ('/', '.folio-button:not(.folio-button--primary):not(.folio-button--ghost):not(.folio-button--icon):not(.folio-button--accent)'),
    'chip': ('/work', '.index__bar .folio-chip:not([aria-current])'),
    'field': ('/contact', 'input.folio-input'),
    'icon button': ('/', '.header__theme'),
    'tile': (TILE_PAGE, TILE_SEL),
    'link': ('/', '.folio-link'),
}
ATTR = {'busy ≥300ms': "el.setAttribute('aria-busy','true')", 'disabled 45%': "el.setAttribute('aria-disabled','true')",
        'disabled': "el.setAttribute('aria-disabled','true'); el.disabled = true",
        'disabled (0 pieces)': "el.setAttribute('aria-disabled','true')",
        'selected': "el.setAttribute('aria-current','true')", 'small 36': "el.classList.add('folio-button--small')",
        'error + ხაზი ქვეშ': "el.setAttribute('aria-invalid','true')"}

ch = Chrome(width=1400, height=900, port=9378)
try:
    ch.navigate(f'http://localhost:8768/?v=5&theme={theme}&w=1280', 3)
    frame = '#states-dark' if theme == 'dark' else '#states'
    sheet = json.loads(ch.evaluate("""(() => { const M = %s; const out = [];
      document.querySelectorAll('%s .st-row').forEach((row, i) => { row.querySelectorAll('.st').forEach(st => {
        let el = st.firstElementChild; if (el.tagName === 'DIV') el = el.firstElementChild;
        out.push([i, st.lastElementChild.textContent.trim(), M(el)]); }); });
      return JSON.stringify(out); })()""" % (MEASURE, frame)))
    page = None
    ch.call('DOM.enable'); ch.call('CSS.enable')
    for i, label, want in sheet:
        row = 'tile' if label.startswith('ფილა') else ROWS[i]
        path, sel = LIVE[row]
        if path != page:
            ch.navigate('http://localhost:4200' + path, 3.5)
            if theme == 'dark':
                ch.evaluate("document.documentElement.setAttribute('data-theme','dark')"); time.sleep(0.6)
            ch.call('DOM.enable'); ch.call('CSS.enable')
            page = path
        found = ch.evaluate("""(() => { document.querySelectorAll('[data-m]').forEach(e => e.removeAttribute('data-m'));
          const el = [...document.querySelectorAll(%s)].find(e => e.getBoundingClientRect().width > 0); if (!el) return false;
          const c = el.cloneNode(true); c.setAttribute('data-m', '1'); c.removeAttribute('id'); el.after(c); return true; })()""" % json.dumps(sel))
        if not found:
            print(f'-- {row} / {label}: no live element ({sel})'); continue
        if label in ATTR:
            ch.evaluate("(() => { const el = document.querySelector('[data-m]'); %s; })()" % ATTR[label])
        doc = ch.call('DOM.getDocument', depth=0)
        node = ch.call('DOM.querySelector', nodeId=doc['root']['nodeId'], selector='[data-m]')['nodeId']
        forced = STATE_OF.get(label, [])
        if forced:
            ch.call('CSS.forcePseudoState', nodeId=node, forcedPseudoClasses=forced)
        time.sleep(0.45)
        target = "(e => row === 'tile' ? (e.querySelector('folio-brand, .tile, .footer__tile, .intro__tile') || e) : e)(document.querySelector('[data-m]'))".replace('row', json.dumps(row))
        got = json.loads(ch.evaluate("JSON.stringify((%s)(%s))" % (MEASURE, target)))
        if forced:
            ch.call('CSS.forcePseudoState', nodeId=node, forcedPseudoClasses=[])
        ch.evaluate("document.querySelector('[data-m]').remove()")
        diffs = [f'{k}: sheet {want[k]} | live {got[k]}' for k in want if want[k] != got[k]]
        print(f'-- {row} / {label}: ' + ('same' if not diffs else ''))
        for d in diffs:
            print('     ' + d)
finally:
    ch.close()
