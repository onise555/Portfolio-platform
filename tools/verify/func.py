"""Does everything work? Every route - public, sign-in, admin and the admin's detail pages - loaded
whole, signed in as the seed owner (VERIFY only). Per route: console errors and uncaught
exceptions, requests that came back 4xx/5xx, buttons that nothing listens to (no click handler, not
a form's submit), and every internal link that leads to the not-found page.
usage: py -3 func.py   -> audits/func.md"""
import io, json, os, time
from cdp import Chrome
import sweep

HERE = os.path.dirname(os.path.abspath(__file__))
APP = sweep.APP
CATCH = r"""
window.__errs = [];
const keep = (kind, msg) => window.__errs.push(kind + ': ' + String(msg).slice(0, 220));
const ce = console.error.bind(console);
console.error = (...a) => { keep('console', a.map(x => x && x.message ? x.message : x).join(' ')); ce(...a); };
window.addEventListener('error', e => keep('error', e.message));
window.addEventListener('unhandledrejection', e => keep('rejection', e.reason && e.reason.message ? e.reason.message : e.reason));
"""
STATE = r"""(() => {
  const bad = performance.getEntriesByType('resource').filter(e => e.responseStatus >= 400)
    .map(e => e.responseStatus + ' ' + e.name.replace(location.origin, '').replace('http://localhost:5133', 'API'));
  const links = [...new Set([...document.querySelectorAll('a[href]')].map(a => a.getAttribute('href'))
    .filter(h => h.startsWith('/') && !h.startsWith('//') && !h.startsWith('/api/') && !h.startsWith('/media/')))];
  const notFound = !!document.querySelector('folio-not-found');
  return JSON.stringify({ errs: window.__errs || [], bad, links, notFound, h1: (document.querySelector('h1') || {}).textContent || '' });
})()"""


def dead_buttons(ch):
    """Buttons on the page that nothing listens to: no click (or pointer) listener on the button
    and none on its nearest few ancestors, and not a form's submit or reset."""
    res = ch.call('Runtime.evaluate', expression="""[...document.querySelectorAll('button')].filter(b => {
        const r = b.getBoundingClientRect(); if (!r.width || !r.height || b.disabled) return false;
        const t = (b.getAttribute('type') || (b.form ? 'submit' : 'button')).toLowerCase();
        return t === 'button'; })""", returnByValue=False)
    arr = res['result'].get('objectId')
    if not arr:
        return []
    props = ch.call('Runtime.getProperties', objectId=arr, ownProperties=True)['result']
    dead = []
    for p in props:
        if not p['name'].isdigit():
            continue
        oid = p['value']['objectId']
        heard = False
        node = oid
        for depth in range(4):
            ls = ch.call('DOMDebugger.getEventListeners', objectId=node)['listeners']
            if any(l['type'] in ('click', 'pointerdown', 'mousedown', 'pointerup', 'keydown') for l in ls):
                heard = True; break
            up = ch.call('Runtime.callFunctionOn', objectId=node, functionDeclaration='function () { return this.parentElement; }', returnByValue=False)
            node = up['result'].get('objectId')
            if not node:
                break
        if not heard:
            label = ch.call('Runtime.callFunctionOn', objectId=oid, returnByValue=True,
                            functionDeclaration="function () { return (this.getAttribute('aria-label') || this.textContent || '').trim().slice(0, 40) + ' <' + (this.className || '') + '>'; }")
            dead.append(label['result']['value'])
    return dead


def main():
    out = ['# Does everything work - every route, signed in (verify)', '']
    ch = Chrome(width=1280, height=900, port=9381)
    try:
        ch.call('Page.addScriptToEvaluateOnNewDocument', source=CATCH)
        ch.call('DOM.enable')
        print('login', sweep.login(ch))
        ch.navigate(APP + '/', 3)
        sweep.inject(ch)
        details = []
        for lst, prefix, nots in sweep.DETAILS:
            ch.evaluate(f"__go('{lst}', 2200)")
            details += ch.evaluate(f"__allHrefs('{prefix}', {json.dumps(nots)}, {3 if prefix == '/admin/work/' else 2})")
        routes = sweep.PUBLIC + sweep.ADMIN + details + ['/?as=ai-filmmaker', '/?as=unity-developer', '/about?as=ai-filmmaker',
                                                        '/about?as=unity-developer', '/cv?as=ai-filmmaker', '/work?as=unity-developer']
        links = set()
        problems = 0
        for path in routes:
            ch.navigate(APP + path, 3.2)
            for _ in range(8):
                if not ch.evaluate("!!document.querySelector('[aria-busy=\"true\"]')"):
                    break
                time.sleep(0.5)
            st = json.loads(ch.evaluate(STATE))
            dead = dead_buttons(ch)
            links |= set(st['links'])
            expected_missing = path in ('/does-not-exist', '/s/not-a-token') or path.startswith('/reset-password')
            lines = []
            if st['errs']: lines += ['  - errors: ' + ' | '.join(st['errs'][:6])]
            bad = [b for b in st['bad'] if not (expected_missing and b.startswith('404'))]
            if bad: lines += ['  - failed requests: ' + ' | '.join(bad[:8])]
            if dead: lines += ['  - buttons nothing hears: ' + ' | '.join(dead[:8])]
            if st['notFound'] and not expected_missing: lines += ['  - the page is the not-found page']
            if lines:
                problems += 1
                out += [f'- `{path}` ({st["h1"].strip()[:40]})'] + lines
            print(path, 'ok' if not lines else 'PROBLEMS')
        # every internal link anywhere, once: where does it lead?
        out += ['', '## Internal links that lead nowhere', '']
        checked = 0
        for href in sorted(links):
            if href in routes or href.startswith('/admin/logout'):
                continue
            ch.navigate(APP + href, 2.4)
            checked += 1
            st = json.loads(ch.evaluate(STATE))
            if st['notFound'] or st['errs']:
                problems += 1
                out.append(f'- `{href}`: ' + ('not found' if st['notFound'] else '') + (' errors: ' + ' | '.join(st['errs'][:3]) if st['errs'] else ''))
        out += ['', f'routes {len(routes)}, extra links checked {checked}, with problems {problems}']
    finally:
        ch.close()
    io.open(os.path.join(HERE, 'audits', 'func.md'), 'w', encoding='utf-8').write('\n'.join(out))
    print('\n'.join(out[-40:]))


if __name__ == '__main__':
    main()
