"""The v13 sheet as docs/design/build.py makes it, built on Linux for the folio-mock server: the
tokens, swatches and contrast numbers from build.py itself, the brand sprite from the last built
docs/design/reference.html (build.py reads two of its marks from the owner's Windows path). Served
raw, template.html has no tokens: every colour on the sheet is black on nothing, and every
comparison against it is wrong.
usage: python3 global-build-sheet.py [out.html]   (default: data/mock/index.html)"""
import importlib.util, io, os, re, sys
HERE = os.path.dirname(os.path.abspath(__file__))
D = os.path.join(HERE, '..', '..', 'docs', 'design')
spec = importlib.util.spec_from_file_location('build', os.path.join(D, 'build.py'))
b = importlib.util.module_from_spec(spec); spec.loader.exec_module(b)
t = io.open(os.path.join(D, 'template.html'), encoding='utf-8').read()
r = io.open(os.path.join(D, 'reference.html'), encoding='utf-8').read()
sprite = next(s for s in re.findall(r'<svg width="0" height="0" style="position:absolute" aria-hidden="true">.*?</svg>', r, re.S) if '<symbol id="b-' in s)
out = (t.replace('/*TOKENS*/', b.tokens_css()).replace('<!--BRANDS-->', sprite)
        .replace('<!--SW-LIGHT-->', b.swatches(b.LIGHT)).replace('<!--SW-DARK-->', b.swatches(b.DARK))
        .replace('<!--CR-LIGHT-->', b.numbers(b.LIGHT, 'light')).replace('<!--CR-DARK-->', b.numbers(b.DARK, 'dark'))
        .replace('<!--PAL-LIGHT-NAMES-->', b.palette_names(b.LIGHT, 'light')).replace('<!--PAL-DARK-NAMES-->', b.palette_names(b.DARK, 'dark')))
dst = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, 'data', 'mock', 'index.html')
tmp = dst + '.tmp'
io.open(tmp, 'w', encoding='utf-8', newline='\n').write(out)
os.replace(tmp, dst)
print(dst, len(out.encode('utf-8')) // 1024, 'KB')
