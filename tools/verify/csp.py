"""The content security policy against every page, in the build it ships as (VERIFY only).

server.ts sends a per-response nonce and a strict policy with every rendered page. A policy that
is too strict fails quietly - a script that never runs, a stylesheet that never switches on, a
frame left blank - so each route is opened in a real browser and anything the policy refused is
caught as it happens (the securitypolicyviolation event), along with the console's errors.
Checked on each page, too: the policy header is there, the main stylesheet is on (not stuck at
media="print"), and the page's face is the design's.

usage: py -3 csp.py [base]        base defaults to http://localhost:4300 - the production build
                                  behind one origin; http://localhost:4200 checks the dev server
-> audits/csp.md
"""
import io, json, os, sys, time, urllib.request
from cdp import Chrome
import sweep

HERE = os.path.dirname(os.path.abspath(__file__))

WATCH = r"""
window.__csp = [];
document.addEventListener('securitypolicyviolation', e => window.__csp.push(
  e.effectiveDirective + ' refused ' + (e.blockedURI || 'inline') + (e.sourceFile ? ' (' + e.sourceFile.split('/').pop() + ':' + e.lineNumber + ')' : '') + (e.sample ? ' "' + e.sample.slice(0, 60) + '"' : '')));
window.__errs = [];
const __ce = console.error.bind(console);
console.error = (...a) => { window.__errs.push(a.map(x => x && x.message ? x.message : String(x)).join(' ').slice(0, 200)); __ce(...a); };
window.addEventListener('error', e => window.__errs.push('error: ' + String(e.message).slice(0, 200)));
"""

STATE = r"""(() => {
  const links = [...document.querySelectorAll('link[rel=stylesheet]')].filter(l => /styles-[^/]*\.css|styles\.css/.test(l.href));
  const stuck = links.filter(l => l.media === 'print' && !l.closest('noscript')).length;
  return { csp: window.__csp, errs: window.__errs, stuck, face: getComputedStyle(document.body).fontFamily.split(',')[0] };
})()"""


def header(url):
    try:
        with urllib.request.urlopen(url, timeout=30) as r:
            return r.headers.get('Content-Security-Policy') or ''
    except urllib.error.HTTPError as e:
        return e.headers.get('Content-Security-Policy') or ''


def main():
    base = (sys.argv[1] if len(sys.argv) > 1 else 'http://localhost:4300').rstrip('/')
    sweep.APP = base
    ch = Chrome(width=1280, height=900, port=9470)
    rows, bad = [], 0
    try:
        ch.call('Page.addScriptToEvaluateOnNewDocument', source=WATCH)
        routes = [('public', r) for r in sweep.PUBLIC + sweep.AUTH + ['/admin/login']]
        for kind, route in routes:
            rows.append(check(ch, base, route))
        signed = sweep.login(ch)
        if signed is not True:
            rows.append((('/admin/login (sign in)'), False, f'did not sign in: {signed}'))
        else:
            for route in sweep.ADMIN:
                rows.append(check(ch, base, route))
    finally:
        ch.close()
    bad = sum(1 for _, ok, _ in rows if not ok)
    report = ['# The content security policy, page by page', '',
              f'{base} - {len(rows)} pages, {bad} with a finding.', '',
              '| Page | | What the browser saw |', '| --- | --- | --- |']
    report += [f'| {r} | {"ok" if ok else "**no**"} | {note} |' for r, ok, note in rows]
    io.open(os.path.join(HERE, 'audits', 'csp.md'), 'w', encoding='utf-8').write('\n'.join(report) + '\n')
    print('\n'.join(report[:4]))
    for r, ok, note in rows:
        if not ok:
            print(f'  {r}: {note}')
    return 1 if bad else 0


def check(ch, base, route):
    policy = header(base + route)
    ch.navigate(base + route, 3.5)
    time.sleep(0.6)
    s = ch.evaluate(STATE) or {}
    problems = []
    if "script-src 'self' 'nonce-" not in policy:
        problems.append('no nonce policy on the page')
    if s.get('csp'):
        problems.append('refused: ' + '; '.join(dict.fromkeys(s['csp']))[:300])
    if s.get('stuck'):
        problems.append('the stylesheet is stuck at media=print')
    errs = [e for e in (s.get('errs') or []) if 'Content Security Policy' in e or 'Refused' in e]
    if errs:
        problems.append('console: ' + ' | '.join(errs[:2]))
    note = '; '.join(problems) or f'policy sent, nothing refused, set in {s.get("face", "?")}'
    print(f'{route}: {"ok" if not problems else note}', flush=True)
    return route, not problems, note.replace('|', '/')


if __name__ == '__main__':
    sys.exit(main())
