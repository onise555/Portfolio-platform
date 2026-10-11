"""Many sheet frames beside their live pages in one run (pair.py, batched): one Chrome on the sheet,
one on the app, signed in once if any pair needs it.
usage: python3 pairs.py frames.json out_dir [--port 9400]
frames.json: [{"cap": "<caption>", "path": "/route", "w": 1280, "theme": "light", "login": false,
               "js": "<run after load>", "h": <live height, default the frame's>, "name": "file-stem"}]
Writes <out_dir>/<name>.jpg (sheet left, live right) and <out_dir>/<name>-sheet.png / -live.png at 1:1."""
import base64, io, json, os, sys, time
from PIL import Image, ImageDraw
from cdp import Chrome
import sweep


def shoot(ch, clip):
    shot = ch.call('Page.captureScreenshot', format='png', captureBeyondViewport=True, clip=dict(clip, scale=1))
    return Image.open(io.BytesIO(base64.b64decode(shot['data']))).convert('RGB')


def main():
    args = sys.argv[1:]
    port = 9400
    if '--port' in args:
        k = args.index('--port'); port = int(args[k + 1]); del args[k:k + 2]
    frames = json.load(io.open(args[0], encoding='utf-8'))
    out_dir = args[1]; os.makedirs(out_dir, exist_ok=True)
    sheet = Chrome(width=1500, height=1000, port=port)
    live = Chrome(width=1280, height=900, port=port + 1)
    signed = False
    try:
        sheet.set_width(1500, 1000)
        for theme in sorted({f.get('theme', 'light') for f in frames}):
            sheet.navigate(f'http://localhost:8768/?v=5&theme={theme}&w=1280', 3.5)
            for f in [f for f in frames if f.get('theme', 'light') == theme]:
                name = f.get('name') or f['cap']
                r = sheet.evaluate("(() => { const c = [...document.querySelectorAll('.frame__c')].find(x => x.firstElementChild && x.firstElementChild.textContent.trim() === " + json.dumps(f['cap']) + "); if (!c) return null; const s = c.parentElement.querySelector('.screen'); s.scrollIntoView(); const b = s.getBoundingClientRect(); return [b.left + scrollX, b.top + scrollY, b.width, b.height]; })()")
                if not r:
                    print('no frame', f['cap'], flush=True); continue
                time.sleep(0.6)
                x, y, w, h = r
                a = shoot(sheet, {'x': x, 'y': y, 'width': w, 'height': h})
                W = int(f.get('w', 1280))
                H = int(f.get('h') or h * W / w)
                if f.get('login') and not signed:
                    live.set_width(1280, 900)
                    print('login', sweep.login(live), flush=True); signed = True
                live.set_width(W, max(H, 700) if f.get('full') is None else 900, mobile=W < 768)
                live.navigate('http://localhost:4200' + f['path'], 3.5)
                live.evaluate(f"""(() => {{ try {{ localStorage.setItem('folio-theme', '{theme}'); }} catch (e) {{}}
                  if ('{theme}' === 'dark') document.documentElement.setAttribute('data-theme', 'dark'); else document.documentElement.removeAttribute('data-theme'); }})()""")
                if f.get('js'):
                    try:
                        live.evaluate(f['js'])
                    except Exception as e:
                        print('js failed', name, e, flush=True)
                    time.sleep(1.5)
                time.sleep(0.8)
                b = shoot(live, {'x': 0, 'y': 0, 'width': W, 'height': H})
                a1 = a.resize((W, int(a.height * W / a.width)))
                a1.save(os.path.join(out_dir, name + '-sheet.png')); b.save(os.path.join(out_dir, name + '-live.png'))
                scale = min(1.0, 1300 / W)
                A = a1.resize((int(a1.width * scale), int(a1.height * scale)))
                B = b.resize((int(b.width * scale), int(b.height * scale)))
                im = Image.new('RGB', (A.width + B.width + 30, max(A.height, B.height) + 28), '#8a8a8a')
                d = ImageDraw.Draw(im)
                im.paste(A, (10, 24)); im.paste(B, (A.width + 20, 24))
                d.text((10, 6), 'SHEET: ' + name, fill='black'); d.text((A.width + 20, 6), 'LIVE: ' + f['path'] + f' {W} {theme}', fill='black')
                im.save(os.path.join(out_dir, name + '.jpg'), quality=84)
                print('ok', name, im.size, flush=True)
    finally:
        sheet.close(); live.close()


if __name__ == '__main__':
    main()
