"""Shoot one sheet frame by its caption: py -3 frameshot.py "<caption>" out.jpg [theme]"""
import base64, io, sys, time
from PIL import Image
from cdp import Chrome
cap, out = sys.argv[1], sys.argv[2]
theme = sys.argv[3] if len(sys.argv) > 3 else 'light'
ch = Chrome(width=1500, height=1000, port=9365)
try:
    ch.set_width(1500, 1000)
    ch.navigate(f'http://localhost:8768/?v=5&theme={theme}&w=1280', 3)
    ch.evaluate("(() => { const b = document.querySelector('.bar__t')?.closest('header, .bar, div'); if (b) b.style.display = 'none'; })()")
    r = ch.evaluate("(() => { const c = [...document.querySelectorAll('.frame__c')].find(x => x.firstElementChild && x.firstElementChild.textContent.trim() === " + repr(cap).replace("'", '"') + "); const s = c.parentElement.querySelector('.screen'); s.scrollIntoView(); const b = s.getBoundingClientRect(); return [b.left + scrollX, b.top + scrollY, b.width, b.height]; })()")
    time.sleep(0.8)
    x, y, w, h = r
    shot = ch.call('Page.captureScreenshot', format='png', captureBeyondViewport=True, clip={'x': x, 'y': y, 'width': w, 'height': h, 'scale': 1})
    im = Image.open(io.BytesIO(base64.b64decode(shot['data']))).convert('RGB')
    if im.width > 1000: im = im.resize((1000, round(im.height * 1000 / im.width)))
    im.save(out, quality=82)
    print(out, im.size)
finally:
    ch.close()
