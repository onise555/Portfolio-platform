"""folio-icon against the sheet's "icons - every one, by name": each icon the sheet draws, rendered
at 48px from the sheet's own symbol and from icon.ts's path (and fill), on the sheet's page, and the
two pictures compared pixel by pixel. Prints the icons whose pictures differ and writes a contact
sheet (sheet row above, folio-icon row below) to shots/global-icons.png.
usage: python3 global-icons.py [--port 9502]"""
import base64, io, json, os, re, sys, time
from PIL import Image, ImageChops
from cdp import Chrome

port = 9502
if '--port' in sys.argv:
    port = int(sys.argv[sys.argv.index('--port') + 1])
HERE = os.path.dirname(os.path.abspath(__file__))
src = io.open(os.path.join(HERE, '../../folio-app/projects/design/src/lib/components/icon.ts'), encoding='utf-8').read()
def table(name):
    body = re.search(r'const ' + name + r'[^=]*= \{(.*?)\n\};', src, re.S).group(1)
    return {k.strip("'"): v for k, v in re.findall(r"^\s*('?[\w-]+'?): '([^']*)'", body, re.M)}
PATHS, FILLS = table('PATHS'), table('FILLS')
MAP = {'left': 'chevron-left', 'right': 'chevron-right', 'ext': 'external', 'dots': 'more', 'drag': 'grip', 'globe': 'website'}

ch = Chrome(width=1400, height=900, port=port)
try:
    ch.set_width(2700, 900)
    ch.navigate('http://localhost:8768/?v=5&theme=light&w=1280', 3)
    names = ch.evaluate("[...document.querySelectorAll('symbol[id^=\"i-\"]')].map(s => s.id.slice(2))")
    live = {n: [PATHS.get(MAP.get(n, n)), FILLS.get(MAP.get(n, n), '')] for n in names}
    ch.evaluate(r"""((names, live) => { const box = document.createElement('div'); box.id = 'gi';
      box.style.cssText = 'position:fixed;left:0;top:0;z-index:99999;background:#fff;color:#0B0C0F;display:grid;grid-template-columns:repeat(%d,56px);padding:4px';
      const cell = h => { const d = document.createElement('div'); d.style.cssText = 'width:56px;height:56px;display:grid;place-items:center'; d.innerHTML = h; return d; };
      for (const n of names) box.appendChild(cell('<svg class="i" style="width:48px;height:48px"><use href="#i-' + n + '"/></svg>'));
      for (const n of names) { const [p, f] = live[n]; box.appendChild(cell(p === undefined || p === null ? '<b>?</b>' :
        '<svg viewBox="0 0 24 24" style="width:48px;height:48px" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">' + (p ? '<path d="' + p + '"/>' : '') + (f ? '<path d="' + f + '" fill="currentColor" stroke="none"/>' : '') + '</svg>')); }
      document.body.appendChild(box); return 1; })(%s, %s)""" % (len(names), json.dumps(names), json.dumps(live)))
    time.sleep(0.5)
    shot = ch.call('Page.captureScreenshot', format='png', clip={'x': 0, 'y': 0, 'width': 8 + 56 * len(names), 'height': 8 + 112, 'scale': 1}, captureBeyondViewport=True)
    im = Image.open(io.BytesIO(base64.b64decode(shot['data']))).convert('L')
    os.makedirs(os.path.join(HERE, 'shots'), exist_ok=True)
    im.save(os.path.join(HERE, 'shots', 'global-icons.png'))
    bad = 0
    for i, n in enumerate(names):
        a = im.crop((4 + 56 * i, 4, 60 + 56 * i, 60)); b = im.crop((4 + 56 * i, 60, 60 + 56 * i, 116))
        diff = ImageChops.difference(a, b)
        px = sum(1 for v in diff.tobytes() if v > 64)
        if live[n][0] is None: print(f'{n}: folio-icon has no such icon'); bad += 1
        elif px > 6: print(f'{n} ({MAP.get(n, n)}): {px} pixels differ'); bad += 1
    print(f'{len(names)} icons, {bad} differ')
finally:
    ch.close()
