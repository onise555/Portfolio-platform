"""The emails the verify instance sent, rendered the way a mail client draws them, beside the sheet's
message frames: each .eml's HTML at 604 and 390 wide, light and prefers-color-scheme dark.

    python3 messages_mailshots.py out_dir --port 9570 [--pair "<caption>=<file.html>:<width>:<theme>[:name]" ...] [files.html ...]

Every file given is shot at 604 and 390 in both schemes (<stem>-<w>-<theme>.png); each --pair puts
the sheet's frame (left) beside the live render (right) as <caption-slug>.jpg, with -sheet.png and
-live.png at 1:1 for measuring."""
import base64, io, json, os, re, sys, time
from PIL import Image
from cdp import Chrome


def shoot(ch, clip=None):
    params = {'format': 'png', 'captureBeyondViewport': True}
    if clip: params['clip'] = dict(clip, scale=1)
    data = ch.call('Page.captureScreenshot', **params)['data']
    return Image.open(io.BytesIO(base64.b64decode(data))).convert('RGB')


def render(ch, path, width, theme):
    ch.call('Emulation.setEmulatedMedia', media='screen',
            features=[{'name': 'prefers-color-scheme', 'value': theme}])
    ch.call('Emulation.setDeviceMetricsOverride', width=width, height=900, deviceScaleFactor=1, mobile=width < 600)
    ch.navigate('file://' + os.path.abspath(path), 0.8)
    h = ch.evaluate('document.documentElement.scrollHeight')
    ch.call('Emulation.setDeviceMetricsOverride', width=width, height=int(h), deviceScaleFactor=1, mobile=width < 600)
    time.sleep(0.3)
    facts = ch.evaluate("""(() => {
      const out = {scrollW: document.documentElement.scrollWidth, innerW: innerWidth};
      const card = document.querySelector('.card'); if (card) { const b = card.getBoundingClientRect(); out.card = [Math.round(b.left), Math.round(b.width), Math.round(innerWidth - b.right)]; }
      out.buttons = [...document.querySelectorAll('.btn a')].map(a => { const b = a.getBoundingClientRect(); return [a.textContent, Math.round(b.width), Math.round(b.height)]; });
      out.overflow = [...document.querySelectorAll('body *')].filter(e => e.getBoundingClientRect().right > innerWidth + 0.5).map(e => e.tagName + '.' + e.className).slice(0, 5);
      return out; })()""")
    return shoot(ch), facts


def slug(s):
    return re.sub(r'[^a-z0-9]+', '-', s.lower()).strip('-') or 'frame'


def main():
    a = sys.argv[1:]
    out = a.pop(0); os.makedirs(out, exist_ok=True)
    port = 9570
    if '--port' in a:
        k = a.index('--port'); port = int(a[k + 1]); del a[k:k + 2]
    pairs = []
    while '--pair' in a:
        k = a.index('--pair'); pairs.append(a[k + 1]); del a[k:k + 2]
    files = a
    ch = Chrome(width=1280, height=900, port=port)
    report = {}
    try:
        for f in files:
            stem = os.path.splitext(os.path.basename(f))[0]
            for w in (604, 390):
                for theme in ('light', 'dark'):
                    img, facts = render(ch, f, w, theme)
                    img.save(os.path.join(out, f'{stem}-{w}-{theme}.png'))
                    report[f'{stem}-{w}-{theme}'] = facts
        if pairs:
            ch.call('Emulation.clearDeviceMetricsOverride')
            ch.call('Emulation.setEmulatedMedia', media='screen', features=[])
            ch.set_width(1500, 1000)
            ch.navigate('http://localhost:8768/?v=5&theme=light&w=1280', 3.5)
            for p in pairs:
                cap, rest = p.rsplit('=', 1)
                path, w, theme, *nm = rest.split(':')
                r = ch.evaluate("(() => { const c = [...document.querySelectorAll('.frame__c')].find(x => x.firstElementChild && x.firstElementChild.textContent.trim() === " + json.dumps(cap) + "); if (!c) return null; const s = c.parentElement.querySelector('.screen'); s.scrollIntoView(); scrollBy(0, -300); const b = s.getBoundingClientRect(); return [b.left + scrollX, b.top + scrollY, b.width, b.height]; })()")
                if not r:
                    print('no frame', cap); continue
                time.sleep(0.5)
                x, y, fw, fh = r
                sheet = shoot(ch, {'x': x, 'y': y, 'width': fw, 'height': fh})
                ch.set_width(1500, 1000)
                live, facts = render(ch, path, int(w), theme)
                report[nm[0] if nm else slug(cap)] = facts
                ch.call('Emulation.setEmulatedMedia', media='screen', features=[])
                ch.call('Emulation.setDeviceMetricsOverride', width=1500, height=1000, deviceScaleFactor=1, mobile=False)
                ch.navigate('http://localhost:8768/?v=5&theme=light&w=1280', 3.0)
                name = nm[0] if nm else slug(cap)
                sheet.save(os.path.join(out, name + '-sheet.png'))
                live.save(os.path.join(out, name + '-live.png'))
                H = max(sheet.height, live.height)
                both = Image.new('RGB', (sheet.width + live.width + 24, H), (255, 0, 255))
                both.paste(sheet, (0, 0)); both.paste(live, (sheet.width + 24, 0))
                both.save(os.path.join(out, name + '.jpg'), quality=85)
                print('pair', name, sheet.size, live.size)
    finally:
        ch.close()
    json.dump(report, open(os.path.join(out, 'facts.json'), 'w'), indent=1)
    for k, v in report.items():
        print(k, json.dumps(v, ensure_ascii=False))


if __name__ == '__main__':
    main()
