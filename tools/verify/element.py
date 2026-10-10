"""One element of the live app as a picture, signed in or not:
py -3 element.py <path> "<css selector>" out.png [width] [--login] [--theme dark] [--pad N] [--js "..."]

The admin is read the way the sheet's frames are compared - at the frame's width, in the theme asked
for - but cropped to the one element under review, so a panel can be checked without the page
around it. Everything runs in this tool's own headless Chrome, never in a browser somebody is using.
"""
import base64, io, json, sys, time
from PIL import Image
from cdp import Chrome

args = sys.argv[1:]


def opt(name, default=None):
    if name in args:
        k = args.index(name); v = args[k + 1]; del args[k:k + 2]; return v
    return default


theme = opt('--theme', 'light'); pad = int(opt('--pad', '16')); js = opt('--js')
signed = '--login' in args
if signed: args.remove('--login')
path, selector, out = args[0], args[1], args[2]
W = int(args[3]) if len(args) > 3 else 1280

ch = Chrome(width=W, height=1000, port=9377)
try:
    ch.set_width(W, 1000, mobile=W < 768)
    if theme == 'dark':
        ch.call('Emulation.setEmulatedMedia', features=[{'name': 'prefers-color-scheme', 'value': 'dark'}])
    if signed:
        from sweep import login as sweep_login
        print('login', sweep_login(ch))
    ch.navigate('http://localhost:4200' + path, 3.5)
    if js:
        ch.evaluate(js); time.sleep(1.2)
    box = ch.evaluate("(() => { const e = document.querySelector(" + json.dumps(selector) + "); if (!e) return null; "
                      "e.scrollIntoView({block: 'center'}); const b = e.getBoundingClientRect(); "
                      "return [b.left + scrollX, b.top + scrollY, b.width, b.height]; })()")
    if not box:
        print('no element', selector); sys.exit(1)
    time.sleep(0.6)
    x, y, w, h = box
    shot = ch.call('Page.captureScreenshot', format='png', captureBeyondViewport=True,
                   clip={'x': max(0, x - pad), 'y': max(0, y - pad), 'width': w + 2 * pad, 'height': h + 2 * pad, 'scale': 1})
    Image.open(io.BytesIO(base64.b64decode(shot['data']))).save(out)
    print(out, int(w), 'x', int(h))
finally:
    ch.close()
