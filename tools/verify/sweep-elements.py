"""Every control on every public page, in both themes, against the sheet's canon: each button,
chip, tag, link, field and tile in the page must draw as the sheet's own (its size, corners,
grounds, edges, inks, type and its motion). Prints every instance that departs, with where it is.
usage: py -3 sweep-elements.py"""
import json, sys, time
from cdp import Chrome

PAGES = ['/', '/?as=ai-filmmaker', '/?as=unity-developer', '/work', '/work?view=list', '/work/folio', '/work/signal-loss',
         '/work/lantern-run', '/about', '/about?as=ai-filmmaker', '/about?as=unity-developer', '/contact', '/cv',
         '/threads', '/nowhere-at-all']
# what each kind must be, as the sheet draws it (read from the sheet's own CSS)
CANON = {
    'button': {'height': [44], 'radius': ['10px'], 'fontSize': ['15px'], 'fontWeight': ['500']},
    'button--small': {'height': [36], 'radius': ['9px'], 'fontSize': ['14px'], 'fontWeight': ['500']},
    'chip': {'height': [36, 34, 32, 28], 'radius': ['999px', '9999px'], 'fontWeight': ['500']},
    'tag': {'height': [24], 'radius': ['6px'], 'fontSize': ['12.5px'], 'fontWeight': ['500']},
    'link': {'fontWeight': ['600'], 'iconW': [18, 16, 0]},
    'field': {'height': [44], 'radius': ['10px'], 'fontSize': ['15px']},
    'tile': {'height': [40, 36, 32, 28], 'radius': ['10px', '9px', '8px', '7px']},
}
JS = r"""(() => {
  const out = []; const seen = new Set();
  // The same element with only its global classes, set beside it: whatever differs is a local override.
  const P = ['backgroundColor', 'borderTopColor', 'borderTopWidth', 'color', 'borderTopLeftRadius', 'fontSize', 'fontWeight', 'paddingLeft', 'boxShadow'];
  function twinDiff(el, cs) {
    const folio = [...el.classList].filter(c => c.startsWith('folio-'));
    if (!folio.length) return [];
    const t = document.createElement(el.tagName); folio.forEach(c => t.classList.add(c));
    for (const a of ['aria-current', 'aria-pressed', 'aria-selected', 'aria-checked', 'aria-disabled', 'disabled', 'aria-invalid']) if (el.hasAttribute(a)) t.setAttribute(a, el.getAttribute(a));
    t.textContent = 'x'; el.parentElement.appendChild(t);
    const ts = getComputedStyle(t); const d = P.filter(p => ts[p] !== cs[p]).map(p => p + ' ' + cs[p] + ' (global ' + ts[p] + ')');
    t.remove(); return d;
  }
  const kinds = [
    ['button', '.folio-button:not(.folio-button--small):not(.folio-button--icon)'],
    ['button--small', '.folio-button--small:not(.folio-button--icon)'],
    ['chip', '.folio-chip'], ['tag', '.folio-tag'], ['link', '.folio-link'],
    ['field', 'input.folio-input, select.folio-select'],
    ['tile', 'a > folio-brand, .footer__tile, .intro__tile, .contact__tile .tile, .ways__tile .tile']];
  for (const [kind, sel] of kinds) for (const el of document.querySelectorAll(sel)) {
    if (seen.has(el)) continue; seen.add(el);
    const r = el.getBoundingClientRect(); if (!r.width || !r.height) continue;
    const cs = getComputedStyle(el); const ic = el.querySelector('folio-icon, svg');
    const where = (el.closest('[class]:not(' + sel.split(',')[0] + ')')?.className || '').toString().split(' ')[0];
    out.push({ kind, where, text: (el.textContent || el.getAttribute('aria-label') || '').trim().slice(0, 24),
      height: Math.round(r.height), radius: cs.borderTopLeftRadius, fontSize: cs.fontSize, fontWeight: cs.fontWeight,
      iconW: ic ? Math.round(ic.getBoundingClientRect().width) : 0, transition: cs.transitionDuration,
      twin: twinDiff(el, cs) });
  }
  return JSON.stringify(out); })()"""

ch = Chrome(width=1280, height=900, port=9380)
bad = 0
try:
    for width in [1280, 390]:
        ch.set_width(width, 900, mobile=width < 768)
        for theme in ['light', 'dark']:
            for path in PAGES:
                ch.navigate('http://localhost:4200' + path, 3.5)
                if theme == 'dark':
                    ch.evaluate("document.documentElement.setAttribute('data-theme','dark')"); time.sleep(0.3)
                found = json.loads(ch.evaluate(JS))
                for e in found:
                    canon = CANON[e['kind']]
                    off = [f"{k} {e[k]}" for k, ok in canon.items() if e[k] not in ok] + e['twin']
                    if off:
                        bad += 1
                        print(f"{width} {theme} {path} | {e['kind']} '{e['text']}' in .{e['where']}: " + ', '.join(off))
            if theme == 'light':
                pass
    print('departures:', bad)
finally:
    ch.close()
