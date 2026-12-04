"""The live sweep: every route of the app at every width, measured by live-audit.js in a headless
Chrome of our own (no pane, no interference). Signs in as the seed owner for the admin.
usage: py -3 sweep.py [widths...]   e.g.  py -3 sweep.py 375 820 1280
Writes audits/sweep-<width>.json and audits/sweep-summary.md"""
import io, json, os, sys, time
from cdp import Chrome

HERE = os.path.dirname(os.path.abspath(__file__))
APP = os.environ.get('FOLIO_APP', 'http://localhost:4200').rstrip('/')  # as ui.py: the dev server, or the rehearsal or live site
HARNESS = io.open(os.path.join(HERE, 'live-audit.js'), encoding='utf-8').read()
FILTER = """
if (!window.__rawAudit) window.__rawAudit = window.__folioAudit;
window.__folioAudit = (label) => { const r = window.__rawAudit(label);
  r.issues = r.issues.filter(i => !(i.startsWith('off-centre') && /"/.test(i)) && !/^small target input[^ ]* (checkbox|radio)/.test(i) && !/ -\\d{4,}\\.\\./.test(i));
  r.n = r.issues.length; return r; };
window.__sweep = async (paths, ms) => { const out = {}; for (const p of paths) { await __go(p, ms);
  for (let i = 0; i < 8 && document.querySelector('[aria-busy="true"], .skeleton, [class*="skeleton"]'); i++) await new Promise(r => setTimeout(r, 500));
  const r = __folioAudit(p); out[p] = { W: r.W, h1: r.h1, path: r.path, n: r.n, issues: r.issues.slice(0, 20) }; } return out; };
'ok'
"""
PUBLIC = ['/', '/work', '/work/folio', '/work/relay', '/work/ledger', '/work/signal-loss', '/work/harbour', '/work/lantern-run', '/work/tbilisi-type', '/about', '/contact', '/threads',
          '/threads/say-why', '/cv', '/architecture', '/does-not-exist', '/s/not-a-token']
_token_file = os.path.join(HERE, 'audits', 'share-token.txt')
if os.path.exists(_token_file):
    PUBLIC.append('/s/' + io.open(_token_file, encoding='utf-8').read().split()[0])
PUBLIC += ['/?lang=ka', '/work?lang=ka', '/work/signal-loss?lang=ka', '/about?lang=ka', '/contact?lang=ka']
AUTH = ['/admin/forgot', '/reset-password?token=x']
ADMIN = ['/admin', '/admin/work', '/admin/work/new', '/admin/work/bin', '/admin/work/from-repository', '/admin/media',
         '/admin/media/collections', '/admin/system/media-register', '/admin/profile', '/admin/portfolio/new',
         '/admin/feedback', '/admin/feedback/import', '/admin/notifications', '/admin/taxonomy', '/admin/share-links',
         '/admin/visits', '/admin/site', '/admin/site/sections', '/admin/site/showcase', '/admin/site/redirects',
         '/admin/site/presets', '/admin/site/work-seo', '/admin/history/experience', '/admin/history/education',
         '/admin/history/certificates', '/admin/history/languages', '/admin/history/skills', '/admin/history/awards',
         '/admin/history/cv', '/admin/pages', '/admin/threads', '/admin/translations', '/admin/account',
         '/admin/account/users', '/admin/studio/themes', '/admin/studio/revisions', '/admin/studio/assistant',
         '/admin/studio/copilot', '/admin/studio/cv-import', '/admin/system/integrations', '/admin/system/audit',
         '/admin/system/outbox', '/admin/system/errors', '/admin/system/schema', '/admin/system/architecture']
DETAILS = [('/admin/work', '/admin/work/', ['/new', '/bin', '/from-repository']), ('/admin/media', '/admin/media/', ['/collections']),
           ('/admin/feedback', '/admin/feedback/', ['/import']), ('/admin/share-links', '/admin/share-links/', []),
           ('/admin/pages', '/admin/pages/', []), ('/admin/threads', '/admin/threads/', []), ('/admin/studio/themes', '/admin/studio/themes/', [])]


def inject(ch):
    ch.evaluate(HARNESS)
    ch.evaluate(FILTER)


def login(ch):
    ch.navigate(APP + '/admin/login', 3)
    # The form, not a fixed wait: a cold or rebuilding dev server can take longer than the settle.
    for _ in range(30):
        if ch.evaluate("!!document.querySelector('input[type=\"email\"]') && !!document.querySelector('input[type=\"password\"]')"):
            break
        time.sleep(0.5)
    inject(ch)
    ch.evaluate("""(() => { const set = (sel, v) => { const el = document.querySelector(sel); const d = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value').set; d.call(el, v); el.dispatchEvent(new Event('input', { bubbles: true })); el.dispatchEvent(new Event('change', { bubbles: true })); };
      set('input[type="email"]', 'onise@example.com'); set('input[type="password"]', 'correct horse battery staple'); return 'filled'; })()""")
    time.sleep(0.5)
    box = ch.evaluate("(() => { const b = [...document.querySelectorAll('button[type=submit]')].find(b => /sign in/i.test(b.textContent)); const r = b.getBoundingClientRect(); return [r.left + r.width / 2, r.top + r.height / 2]; })()")
    ch.click(box[0], box[1])
    for _ in range(20):
        time.sleep(0.5)
        if ch.evaluate('location.pathname') == '/admin':
            return True
    return ch.evaluate('location.pathname + " " + (document.querySelector("[role=alert]")||{}).textContent')


def summarise(out_dir, widths):
    summary = {}
    lines = ['# Live sweep summary', '']
    for w in widths:
        res = json.load(io.open(os.path.join(out_dir, f'sweep-{w}.json'), encoding='utf-8'))
        bad = {p: r for p, r in res.items() if r['n']}
        summary[w] = (len(res), len(bad), sum(r['n'] for r in bad.values()))
    lines += ['| width | routes | with issues | issues |', '|---|---|---|---|']
    lines += [f'| {w} | {a} | {b} | {c} |' for w, (a, b, c) in summary.items()]
    for w in widths:
        res = json.load(io.open(os.path.join(out_dir, f'sweep-{w}.json'), encoding='utf-8'))
        lines += ['', f'## {w}']
        for p, r in res.items():
            issues = [i for i in r['issues'] if 'onise@example.com' not in i]  # the rail foot: one finding, not 65
            if issues:
                lines.append(f'- `{p}` ({r.get("h1")}) {len(issues)}: ' + ' | '.join(issues[:10]))
    io.open(os.path.join(out_dir, f'sweep-summary-{"-".join(map(str, widths))}.md'), 'w', encoding='utf-8').write('\n'.join(lines))
    return summary


def main():
    out_dir = os.path.join(HERE, 'audits'); os.makedirs(out_dir, exist_ok=True)
    if sys.argv[1:2] == ['--summary']:
        print(summarise(out_dir, [int(a) for a in sys.argv[2:]])); return
    widths = [int(a) for a in sys.argv[1:]] or [375, 820, 1280]
    ch = Chrome(width=1280, height=900)
    try:
        ok = login(ch)
        print('login', ok)
        ch.navigate(APP + '/?sweep', 3)
        inject(ch)
        # resolve the detail routes once
        details = []
        for lst, prefix, nots in DETAILS:
            ch.evaluate(f"__go('{lst}', 2200)")
            many = 8 if prefix == '/admin/work/' else 2
            details += ch.evaluate(f"__allHrefs('{prefix}', {json.dumps(nots)}, {many})")
        print('details', details)
        summary = {}
        for w in widths:
            ch.set_width(w, 900 if w > 600 else 812, mobile=w < 768)
            res = {}
            for group, paths in (('public', PUBLIC), ('auth', AUTH), ('admin', ADMIN), ('detail', details)):
                for i in range(0, len(paths), 12):
                    chunk = paths[i:i + 12]
                    res.update(ch.evaluate(f"__sweep({json.dumps(chunk)}, 1700)", timeout=300))
            io.open(os.path.join(out_dir, f'sweep-{w}.json'), 'w', encoding='utf-8').write(json.dumps(res, ensure_ascii=False, indent=1))
            bad = {p: r for p, r in res.items() if r['n']}
            summary[w] = (len(res), len(bad), sum(r['n'] for r in bad.values()))
            print(w, 'routes', len(res), 'with issues', len(bad), 'issues', summary[w][2])
        summarise(out_dir, widths)
    finally:
        ch.close()


if __name__ == '__main__':
    main()
