"""The finer sweep: every route of sweep.py, plus the lenses and the Georgian site, at each width
and in both themes, measured by live-audit.js (broken) and deep-audit.js (not quite right).
usage: python3 deep-sweep.py [--widths 375,820,1280] [--themes light,dark] [--groups public,ka,lens,faces,auth,admin,detail]
                             [--paths /a,/b?lang=ka | --paths @list.json] [--tag name] [--port N]
Writes audits/<tag>-<theme>-<width>.json (tag "deep" by default) and audits/<tag>-summary.md"""
import argparse, io, json, os, sys, time
from cdp import Chrome
import sweep

HERE = os.path.dirname(os.path.abspath(__file__))
DEEP = io.open(os.path.join(HERE, 'deep-audit.js'), encoding='utf-8').read()

PUBLIC = [p for p in sweep.PUBLIC if 'lang=ka' not in p]
KA = ['/?lang=ka', '/work?lang=ka', '/work/folio?lang=ka', '/work/signal-loss?lang=ka', '/work/lantern-run?lang=ka',
      '/work/tbilisi-type?lang=ka', '/about?lang=ka', '/contact?lang=ka', '/threads?lang=ka', '/threads/say-why?lang=ka',
      '/cv?lang=ka', '/architecture?lang=ka', '/does-not-exist?lang=ka']
LENS = [f'{p}?lens={l}' for l in ('recruiter', 'engineer', 'client') for p in ('/', '/about', '/work', '/cv')]
FACES = [f'{p}?as={f}' for f in ('ai-filmmaker', 'unity-developer') for p in ('/', '/about', '/work', '/cv')]

RUN = """window.__deepRun = async (paths, ms) => { const out = {}; for (const p of paths) { await __go(p, ms);
  for (let i = 0; i < 8 && document.querySelector('[aria-busy="true"], .skeleton, [class*="skeleton"]'); i++) await new Promise(r => setTimeout(r, 500));
  await document.fonts.ready;
  const a = __folioAudit(p), d = __deepAudit(p);
  out[p] = { h1: (document.querySelector('h1') || {}).textContent, broken: a.issues, deep: d.findings, nd: d.n }; } return out; }; 'ok'"""


def set_theme(ch, theme):
    ch.evaluate(f"""(() => {{ try {{ localStorage.setItem('folio-theme', '{theme}'); }} catch (e) {{}}
      if ('{theme}' === 'dark') document.documentElement.setAttribute('data-theme', 'dark'); else document.documentElement.removeAttribute('data-theme'); return 1; }})()""")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--widths', default='375,820,1280')
    ap.add_argument('--themes', default='light,dark')
    ap.add_argument('--groups', default='public,ka,lens,auth,admin,detail')
    ap.add_argument('--port', type=int, default=9396)
    ap.add_argument('--paths', default='')
    ap.add_argument('--tag', default='deep')
    a = ap.parse_args()
    widths = [int(w) for w in a.widths.split(',')]
    themes = a.themes.split(',')
    groups = a.groups.split(',')
    out_dir = os.path.join(HERE, 'audits'); os.makedirs(out_dir, exist_ok=True)
    ch = Chrome(width=1280, height=900, port=a.port)
    try:
        print('login', sweep.login(ch), flush=True)
        ch.navigate(sweep.APP + '/?sweep', 3)
        sweep.inject(ch); ch.evaluate(DEEP); ch.evaluate(RUN)
        details = []
        if 'detail' in groups and not a.paths:
            for lst, prefix, nots in sweep.DETAILS:
                ch.evaluate(f"__go('{lst}', 2200)")
                many = 8 if prefix == '/admin/work/' else 2
                details += ch.evaluate(f"__allHrefs('{prefix}', {json.dumps(nots)}, {many})") or []
        sets = {'public': PUBLIC, 'ka': KA, 'lens': LENS, 'faces': FACES, 'auth': sweep.AUTH, 'admin': sweep.ADMIN, 'detail': details}
        if a.paths:
            own = json.load(io.open(a.paths[1:], encoding='utf-8')) if a.paths.startswith('@') else a.paths.split(',')
            sets['paths'] = own; groups = ['paths']
        for theme in themes:
            set_theme(ch, theme)
            for w in widths:
                ch.set_width(w, 900 if w > 600 else 812, mobile=w < 768)
                res = {}
                for g in groups:
                    paths = sets[g]
                    for i in range(0, len(paths), 8):
                        res.update(ch.evaluate(f"__deepRun({json.dumps(paths[i:i + 8])}, 1800)", timeout=600))
                        set_theme(ch, theme)
                io.open(os.path.join(out_dir, f'{a.tag}-{theme}-{w}.json'), 'w', encoding='utf-8').write(json.dumps(res, ensure_ascii=False, indent=1))
                nb = sum(len(r['broken']) for r in res.values()); nd = sum(r['nd'] for r in res.values())
                print(theme, w, 'routes', len(res), 'broken', nb, 'deep', nd, flush=True)
        summarise(out_dir, themes, widths, a.tag)
    finally:
        ch.close()


def summarise(out_dir, themes, widths, tag='deep'):
    from collections import Counter
    lines = ['# Deep sweep', '', '| theme | width | routes | broken | deep |', '|---|---|---|---|---|']
    kinds = Counter()
    for t in themes:
        for w in widths:
            f = os.path.join(out_dir, f'{tag}-{t}-{w}.json')
            if not os.path.exists(f): continue
            res = json.load(io.open(f, encoding='utf-8'))
            lines.append(f"| {t} | {w} | {len(res)} | {sum(len(r['broken']) for r in res.values())} | {sum(r['nd'] for r in res.values())} |")
            for r in res.values():
                kinds.update(x['kind'] for x in r['deep'])
    lines += ['', '## By kind', ''] + [f'- {k}: {n}' for k, n in kinds.most_common()]
    io.open(os.path.join(out_dir, f'{tag}-summary.md'), 'w', encoding='utf-8').write('\n'.join(lines) + '\n')


if __name__ == '__main__':
    main()
