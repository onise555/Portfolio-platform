"""The keyboard walk: Tab through a page from the top, the way a keyboard reader does, and at each
stop check that the focus can be seen - an outline (or a ring drawn as a box-shadow) at least 2px,
at 3:1 or better against the ground behind it - and that the stop is on screen and not hidden.
Prints the stops that fail, and the order of stops for the first route of each run so the order
can be read against the page.
usage: python3 global-focus.py [--port 9503] [--themes light,dark] [--width 1280] /route ..."""
import json, sys, time
from cdp import Chrome

args = sys.argv[1:]
def opt(name, default):
    if name in args:
        k = args.index(name); v = args[k + 1]; del args[k:k + 2]; return v
    return default
port = int(opt('--port', '9503'))
themes = opt('--themes', 'light,dark').split(',')
width = int(opt('--width', '1280'))
routes = args or ['/', '/work', '/about', '/contact']

PROBE = r"""(() => {
  const el = document.activeElement; if (!el || el === document.body) return null;
  const cvs = document.createElement('canvas'); cvs.width = cvs.height = 1; const cx = cvs.getContext('2d', { willReadFrequently: true });
  const rgba = c => { cx.clearRect(0, 0, 1, 1); cx.fillStyle = '#000'; cx.fillStyle = c; cx.fillRect(0, 0, 1, 1); const d = cx.getImageData(0, 0, 1, 1).data; return [d[0], d[1], d[2], d[3] / 255]; };
  const lum = c => { const [r, g, b] = rgba(c).slice(0, 3).map(v => { v /= 255; return v <= 0.03928 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4); }); return 0.2126 * r + 0.7152 * g + 0.0722 * b; };
  const ground = n => { for (let p = n.parentElement; p; p = p.parentElement) { const bg = getComputedStyle(p).backgroundColor; if (bg && rgba(bg)[3] > 0.9) return bg; } return getComputedStyle(document.body).backgroundColor; };
  const cs = getComputedStyle(el); const r = el.getBoundingClientRect();
  let ring = null;
  // The ring may be drawn on the element, on its ::after or ::before (a link stretched over a card),
  // or on the part it stands for (a wheel draws it around its stage).
  const drawn = [cs, getComputedStyle(el, '::after'), getComputedStyle(el, '::before'), ...[...el.querySelectorAll('[class*="stage"]')].slice(0, 1).map(x => getComputedStyle(x))];
  for (const d of drawn) if (!ring && d.outlineStyle !== 'none' && parseFloat(d.outlineWidth) >= 2) ring = d.outlineColor;
  else { const m = /(rgba?\([^)]*\)|oklab\([^)]*\)|#[0-9a-f]+)\s+0px\s+0px\s+0px\s+([2-9]|\d\d)px/i.exec(cs.boxShadow || ''); if (m) ring = m[1]; }
  const g = ground(el);
  const cr = ring ? ((a, b) => (Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05))(lum(ring), lum(g)) : 0;
  const host = (() => { for (let x = el; x; x = x.parentElement) if (x.tagName.includes('-')) return x.tagName.toLowerCase(); return ''; })();
  const name = el.tagName.toLowerCase() + ([...el.classList].slice(0, 2).map(c => '.' + c).join(''));
  const words = (el.getAttribute('aria-label') || el.innerText || el.value || '').trim().replace(/\s+/g, ' ').slice(0, 28);
  const hidden = r.width < 1 || r.height < 1 || cs.visibility === 'hidden' || !!el.closest('[inert], [aria-hidden="true"]');
  return { host, name, words, ring, cr: Math.round(cr * 100) / 100, hidden, top: Math.round(r.top), left: Math.round(r.left), h: Math.round(r.height) };
})()"""

ch = Chrome(width=width, height=900, port=port)
try:
    ch.set_width(width, 900 if width > 600 else 812, mobile=width < 768)
    first = True
    for theme in themes:
        for route in routes:
            ch.navigate('http://localhost:4200/?focus-walk', 2)
            ch.evaluate(f"(() => {{ try {{ localStorage.setItem('folio-theme', '{theme}'); }} catch (e) {{}} return 1; }})()")
            ch.navigate('http://localhost:4200' + route, 4)
            ch.evaluate("document.activeElement && document.activeElement.blur && document.activeElement.blur(), window.scrollTo(0, 0), 1")
            stops, bad, seen = [], [], set()
            for i in range(160):
                for t in ('keyDown', 'keyUp'):
                    ch.call('Input.dispatchKeyEvent', type=t, key='Tab', code='Tab', windowsVirtualKeyCode=9)
                time.sleep(0.12)
                s = ch.evaluate(PROBE)
                if not s: continue
                key = (s['host'], s['name'], s['words'], s['top'] + ch.evaluate('scrollY'), s['left'])
                if key in seen: break
                seen.add(key)
                stops.append(s)
                if s['hidden'] or not s['ring'] or s['cr'] < 3: bad.append(s)
            print(f'== {route} {theme} {width}: {len(stops)} stops, {len(bad)} without a visible ring')
            for s in bad:
                print(f"   {s['host']} {s['name']} '{s['words']}' ring={s['ring']} {s['cr']}:1{' HIDDEN' if s['hidden'] else ''}")
            if first:
                print('   order: ' + ' | '.join(f"{s['words'] or s['name']}" for s in stops))
                first = False
finally:
    ch.close()
