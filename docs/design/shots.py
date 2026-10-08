"""Render sections of the design sheet headless (Chrome) and cut them into readable tiles.
usage: py -3 shots.py p5:light:1280 p5:dark:1280 p5:light:375 ..."""
import os, subprocess, sys
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, 'shots')
os.makedirs(OUT, exist_ok=True)
CHROME = r'C:\Program Files\Google\Chrome\Application\chrome.exe'
TILE = 1150

def shoot(sec, theme, width, height=14000, frame=None):
    png = os.path.join(OUT, f'{sec}-{theme}-{width}.png')
    url = f'http://localhost:8768/?v=5&only={sec}&theme={theme}&w={width}'
    if frame:
        url += f'&frame={frame}'; png = os.path.join(OUT, f'{frame}-{theme}-{width}.png')
    subprocess.run([CHROME, '--headless=new', '--disable-gpu', '--hide-scrollbars', '--no-first-run',
                    f'--window-size={max(width, 520)},{height}', f'--screenshot={png}', url],
                   stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=90)
    im = Image.open(png).convert('RGB').crop((0, 0, width, Image.open(png).height))
    # trim the empty tail: the last row that differs from the page background
    bg = im.getpixel((width - 1, im.height - 1))
    last = im.height
    for y in range(im.height - 1, 0, -40):
        row = im.crop((0, y, width, y + 1)).tobytes()
        if row != bytes(bg * width):
            last = min(im.height, y + 60); break
    im = im.crop((0, 0, width, last))
    tiles = []
    for i, y in enumerate(range(0, im.height, TILE)):
        t = im.crop((0, y, width, min(im.height, y + TILE)))
        if width > 1000: t = t.resize((1000, round(t.height * 1000 / width)), Image.LANCZOS)
        p = os.path.join(OUT, f'{frame or sec}-{theme}-{width}-{i}.jpg'); t.save(p, quality=82); tiles.append(p)
    print(frame or sec, theme, width, 'height', im.height, 'tiles', len(tiles))
    return tiles

if __name__ == '__main__':
    for a in sys.argv[1:]:
        parts = a.split(':')
        shoot(parts[0], parts[1], int(parts[2]), frame=(parts[3] if len(parts) > 3 else None))
