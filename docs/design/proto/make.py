"""A separate prototype for two sections only - the stair hero and the ring - with live controls, so
they can be tuned without touching the main sheet. Writes proto/hero-ring.html."""
import io, os, re, sys
HERE = os.path.dirname(os.path.abspath(__file__))
MOCK = os.path.join(HERE, '..', 'mock')
sys.path.insert(0, MOCK)
import build  # noqa: E402  (tokens, measured)

def block(t): return ''.join(f'--{k}:{v};' for k, v in t.items())
tokens = (f':root{{{block(build.LIGHT)}}}'
          f'@media (prefers-color-scheme: dark){{:root:not([data-theme="light"]){{{block(build.DARK)}color-scheme:dark}}}}'
          f'[data-theme="light"]{{{block(build.LIGHT)}color-scheme:light}}'
          f'[data-theme="dark"]{{{block(build.DARK)}color-scheme:dark}}')
site = io.open(os.path.join(MOCK, 'site5.css'), encoding='utf-8').read()
index = io.open(os.path.join(MOCK, 'index.html'), encoding='utf-8').read()
symbols = ''.join(re.findall(r'<symbol id="(?:b-github|b-linkedin|b-youtube|b-telegram|i-arrow|i-left|i-right|i-moon|i-sun|i-pause|i-play)".*?</symbol>', index, flags=re.S))

TEMPLATE = io.open(os.path.join(HERE, 'template.html'), encoding='utf-8').read()
out = TEMPLATE.replace('/*TOKENS*/', tokens).replace('/*SITE*/', site).replace('<!--SPRITE-->', f'<svg width="0" height="0" style="position:absolute" aria-hidden="true">{symbols}</svg>')
io.open(os.path.join(MOCK, 'hero-ring.html'), 'w', encoding='utf-8', newline='\n').write(out)
print('hero-ring.html', len(out) // 1024, 'KB')
