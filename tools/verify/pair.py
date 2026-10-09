"""The sheet's frame beside the live page, one image: py -3 pair.py "<caption>" <path> out.jpg [width] [--js "..."] [--theme dark] [--h N]
The live page is shot at the frame's own width (1280 or 390), its first N pixels (default the frame's height)."""
import base64, io, json, sys, time
from PIL import Image, ImageDraw
from cdp import Chrome

args = sys.argv[1:]
def opt(name, default=None):
    if name in args:
        k = args.index(name); v = args[k + 1]; del args[k:k + 2]; return v
    return default
js = opt('--js'); theme = opt('--theme', 'light'); hmax = opt('--h')
signed = '--login' in args
if signed: args.remove('--login')
cap, path, out = args[0], args[1], args[2]
W = int(args[3]) if len(args) > 3 else 1280
ch = Chrome(width=1500, height=1000, port=9376)
try:
    ch.set_width(1500, 1000)
    ch.navigate(f'http://localhost:8768/?v=5&theme={theme}&w=1280', 3)
    r = ch.evaluate("(() => { const c = [...document.querySelectorAll('.frame__c')].find(x => x.firstElementChild && x.firstElementChild.textContent.trim() === " + json.dumps(cap) + "); if (!c) return null; const s = c.parentElement.querySelector('.screen'); s.scrollIntoView(); const b = s.getBoundingClientRect(); return [b.left + scrollX, b.top + scrollY, b.width, b.height]; })()")
    if not r:
        print('no frame', cap); sys.exit(1)
    time.sleep(0.8)
    x, y, w, h = r
    shot = ch.call('Page.captureScreenshot', format='png', captureBeyondViewport=True, clip={'x': x, 'y': y, 'width': w, 'height': h, 'scale': 1})
    sheet = Image.open(io.BytesIO(base64.b64decode(shot['data']))).convert('RGB')
    H = int(hmax) if hmax else int(h * W / w)
    ch.set_width(W, max(H, 700), mobile=W < 768)
    if signed:
        from sweep import login as sweep_login
        print('login', sweep_login(ch))
    ch.navigate('http://localhost:4200' + path, 3.5)
    if theme == 'dark':
        ch.evaluate("document.documentElement.setAttribute('data-theme','dark')")
    if js:
        ch.evaluate(js); time.sleep(1.5)
    shot = ch.call('Page.captureScreenshot', format='png', captureBeyondViewport=True, clip={'x': 0, 'y': 0, 'width': W, 'height': H, 'scale': 1})
    live = Image.open(io.BytesIO(base64.b64decode(shot['data']))).convert('RGB')
finally:
    ch.close()
sheet = sheet.resize((W, int(sheet.height * W / sheet.width)))
scale = min(1.0, 1300 / W)
a = sheet.resize((int(sheet.width * scale), int(sheet.height * scale)))
b = live.resize((int(live.width * scale), int(live.height * scale)))
out_im = Image.new('RGB', (a.width + b.width + 30, max(a.height, b.height) + 28), '#8a8a8a')
d = ImageDraw.Draw(out_im)
out_im.paste(a, (10, 24)); out_im.paste(b, (a.width + 20, 24))
d.text((10, 6), 'SHEET: ' + cap.encode('ascii', 'replace').decode(), fill='black'); d.text((a.width + 20, 6), 'LIVE: ' + path, fill='black')
out_im.save(out, quality=84)
print(out, out_im.size)
