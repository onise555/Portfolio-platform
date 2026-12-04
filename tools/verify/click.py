"""Does every click do what it should? Every route, every visible control - buttons, links, cards,
tabs, switches, the Orbit and the menus - pressed with a real mouse in a headless Chrome of our own,
signed in as the seed owner (VERIFY only).

usage: py -3 click.py [--shard i/n] [--width 1280] [--only /path,/path]  -> audits/click-<shard>.md

Per press it asks what a person would notice:
  - an error in the console, or an exception nothing caught
  - a request that came back 4xx or 5xx
  - the not-found page, or an empty page, at the end of a link
  - nothing happening at all: no navigation, no change on the page, no dialog, no focus moved
  - the control covered by something else, so the press lands on another element
  - a dialog that Escape does not close

Presses that change or lose data are not made here - deleting, signing out, sending, publishing,
saving, uploading (DANGER below); their behaviour is the four suites' job and the targeted flows'.
A dialog that a press opens is closed again with Escape. window.print and window.open are recorded
rather than run, and the clipboard is granted, so a Copy button is pressed like any other.
"""
import io, json, os, re, sys, time
from cdp import Chrome
import sweep

HERE = os.path.dirname(os.path.abspath(__file__))
APP = sweep.APP

DANGER = re.compile(
    r'sign ?out|log ?out|delete|remove|erase|revoke|suspend|unlock|take (it )?down|archive|move to (the )?bin|bin it|empty the|purge|'
    r'disconnect|turn (it )?off|reset|unpublish|publish|schedule|send|resend|retry|approve|reject|import|restore|regenerate|'
    r'new recovery|download|export|backup|everywhere|merge|replace|apply|save|create|add\b|upload|choose|set (it )?up|connect|register|'
    r'make |hand (it )?over|mark (it )?ready|undo|discard|duplicate|clear|forget|let them help|^yes|confirm|submit|request|'
    r'ask (for|about)|check the code|^sign in|use a passkey|passkey|print|start|stop|end |close the|leave|log in|refresh the token|rotate|'
    r'drop|keep |cancel the|not me|accept|decline|install|enable|disable|lift|block|test|run |generate|rebuild|reindex|scan|fix|'
    r'გაგზავნ|წაშლ|გასვლ|შენახ|გამოქვეყნ|ატვირთ', re.I)

HARNESS = r"""
window.__errs = [];
// A view transition skipped because the page is hidden (a headless window counts as hidden) is
// logged by Angular in dev mode only (router: transition.ready.catch -> ngDevMode console.error);
// a production build says nothing and the navigation completes. It is the harness, not the site.
const __env = /Transition was aborted because of invalid state\. Document hidden/;
const __keep = (kind, msg) => { if (!__env.test(String(msg))) window.__errs.push(kind + ': ' + String(msg).slice(0, 220)); };
const __ce = console.error.bind(console);
console.error = (...a) => { __keep('console', a.map(x => x && x.message ? x.message : x).join(' ')); __ce(...a); };
window.addEventListener('error', e => __keep('error', e.message));
window.addEventListener('unhandledrejection', e => __keep('rejection', e.reason && e.reason.message ? e.reason.message : e.reason));
document.addEventListener('securitypolicyviolation', e => __keep('csp', e.effectiveDirective + ' refused ' + (e.blockedURI || 'inline')));
window.print = () => { window.__printed = (window.__printed || 0) + 1; };
window.open = (u) => { window.__opened = String(u); return null; };
window.__mut = 0;
new MutationObserver(m => { window.__mut += m.length; }).observe(document, { subtree: true, childList: true, attributes: true, characterData: true });
"""

LIST = r"""(() => {
  const sel = 'button, a[href], [role="button"], [role="tab"], [role="switch"], [role="menuitem"], [role="option"], summary, label.sw, input[type="checkbox"], input[type="radio"]';
  const seen = new Set(); const out = [];
  const chrome = el => !!el.closest('.ad__rail, aside.rail, .rail, folio-header, header, footer, folio-footer, nav[aria-label], .top');
  const words = el => (el.getAttribute('aria-label') || el.textContent || el.getAttribute('title') || el.value || '').replace(/\s+/g, ' ').trim().slice(0, 70);
  const cs = el => getComputedStyle(el);
  for (const el of document.querySelectorAll(sel)) {
    const r = el.getBoundingClientRect();
    if (r.width < 2 || r.height < 2) continue;
    if (el.disabled || el.getAttribute('aria-disabled') === 'true') continue;
    if (cs(el).visibility === 'hidden' || cs(el).pointerEvents === 'none') continue;
    if (el.closest('[hidden], [inert], dialog:not([open])')) continue;
    // Inside a closed <details> only its summary is on screen; Chrome still lays the rest out
    // (content-visibility), so it has a box but nobody can press it.
    let shut = false;
    for (let d = el.closest('details:not([open])'); d; d = d.parentElement && d.parentElement.closest('details:not([open])')) {
      const own = d.querySelector(':scope > summary'); if (el !== d && !(own && own.contains(el))) { shut = true; break; }
    }
    if (shut) continue;
    // Off the side of the page - a carousel's far card turned away - where no scroll reaches:
    // the page never scrolls sideways, so nobody can press it there.
    if (r.left + r.width / 2 < 0 || r.left + r.width / 2 > innerWidth) continue;
    const href = el.getAttribute('href') || '';
    if (/^(mailto|tel):|^https?:\/\/(?!localhost)/.test(href)) continue;
    // A skip link is there for the keyboard and shows only when focused; a button that has just
    // done its job ("Email copied") is the same button a moment after it was pressed.
    if (/(^|\s)(skip|folio-skip)/.test(el.className || '') || /^skip to/i.test(words(el)) || /copied$|დაკოპირდა$/i.test(words(el))) continue;
    const w = words(el);
    const tag = el.tagName.toLowerCase();
    let sig = tag + '|' + (el.getAttribute('role') || '') + '|' + w + '|' + href + '|' + (el.name || '') + '|' + (el.type || '');
    let k = 1; while (seen.has(sig + '#' + k)) k++; sig += '#' + k; seen.add(sig);
    const toggle = el.matches('input[type="checkbox"], input[type="radio"], [role="switch"], label.sw');
    out.push({ sig, tag, words: w, href, chrome: chrome(el), type: el.type || '', toggle, blank: el.getAttribute('target') === '_blank' });
  }
  return out;
})()"""

FIND = r"""(sig) => {
  const sel = 'button, a[href], [role="button"], [role="tab"], [role="switch"], [role="menuitem"], [role="option"], summary, label.sw, input[type="checkbox"], input[type="radio"]';
  const words = el => (el.getAttribute('aria-label') || el.textContent || el.getAttribute('title') || el.value || '').replace(/\s+/g, ' ').trim().slice(0, 70);
  const seen = new Set();
  for (const el of document.querySelectorAll(sel)) {
    const r = el.getBoundingClientRect();
    if (r.width < 2 || r.height < 2) continue;
    if (el.disabled || el.getAttribute('aria-disabled') === 'true') continue;
    if (getComputedStyle(el).visibility === 'hidden' || getComputedStyle(el).pointerEvents === 'none') continue;
    if (el.closest('[hidden], [inert], dialog:not([open])')) continue;
    // Inside a closed <details> only its summary is on screen; Chrome still lays the rest out
    // (content-visibility), so it has a box but nobody can press it.
    let shut = false;
    for (let d = el.closest('details:not([open])'); d; d = d.parentElement && d.parentElement.closest('details:not([open])')) {
      const own = d.querySelector(':scope > summary'); if (el !== d && !(own && own.contains(el))) { shut = true; break; }
    }
    if (shut) continue;
    const href = el.getAttribute('href') || '';
    if (/^(mailto|tel):|^https?:\/\/(?!localhost)/.test(href)) continue;
    let s = el.tagName.toLowerCase() + '|' + (el.getAttribute('role') || '') + '|' + words(el) + '|' + href + '|' + (el.name || '') + '|' + (el.type || '');
    let k = 1; while (seen.has(s + '#' + k)) k++; s += '#' + k; seen.add(s);
    if (s !== sig) continue;
    el.scrollIntoView({ block: 'center', inline: 'center' });
    const b = el.getBoundingClientRect();
    const x = b.left + b.width / 2, y = b.top + Math.min(b.height / 2, 20);
    const hit = document.elementFromPoint(x, y);
    const covered = !(hit && (hit === el || el.contains(hit) || hit.contains(el) || (el.tagName === 'INPUT' && el.labels && [...el.labels].some(l => l.contains(hit)))));
    const by = covered && hit ? (hit.tagName.toLowerCase() + (hit.className && typeof hit.className === 'string' ? '.' + hit.className.split(' ').slice(0, 2).join('.') : '') + ' "' + words(hit).slice(0, 30) + '"') : '';
    return { x, y, covered, by };
  }
  return null;
}"""

STATE = r"""(() => {
  const bad = performance.getEntriesByType('resource').filter(e => e.responseStatus >= 400).map(e => e.responseStatus + ' ' + e.name.replace(location.origin, '').replace('http://localhost:5133', 'API'));
  const dlg = !!document.querySelector('dialog[open], [role="dialog"]:not([hidden]), [aria-modal="true"]');
  return JSON.stringify({ url: location.pathname + location.search + location.hash, errs: (window.__errs || []).length, errList: window.__errs || [],
    bad, mut: window.__mut || 0, dlg, focus: document.activeElement ? document.activeElement.tagName + '.' + (document.activeElement.className || '') : '',
    notFound: !!document.querySelector('folio-not-found, .admin-not-found, [data-not-found]'), main: (document.querySelector('main, .screen, h1') ? 1 : 0),
    printed: window.__printed || 0, opened: window.__opened || '', expanded: [...document.querySelectorAll('[aria-expanded="true"]')].length });
})()"""


def settle(ch, extra=0.0):
    for _ in range(10):
        if not ch.evaluate("!!document.querySelector('[aria-busy=\"true\"], .skeleton')"):
            break
        time.sleep(0.4)
    time.sleep(extra)


def escape(ch):
    for t in ('keyDown', 'keyUp'):
        ch.call('Input.dispatchKeyEvent', type=t, key='Escape', code='Escape', windowsVirtualKeyCode=27)


def main():
    args = sys.argv[1:]
    shard, shards, width, only = 0, 1, 1280, None
    if '--shard' in args:
        k = args.index('--shard'); shard, shards = map(int, args[k + 1].split('/')); shard -= 1
    if '--width' in args:
        width = int(args[args.index('--width') + 1])
    if '--only' in args:
        only = args[args.index('--only') + 1].split(',')
    port = 9400 + shard + (50 if width < 768 else 0)
    if '--port' in args:
        port = int(args[args.index('--port') + 1])

    ch = Chrome(width=width, height=900, port=port)
    report, problems, pressed = [], 0, 0
    try:
        ch.set_width(width, 900, mobile=width < 768)
        ch.call('Page.addScriptToEvaluateOnNewDocument', source=HARNESS)
        # A form the sweep typed into asks "Leave site?" on the next address, and a headless page
        # waits on that dialog for ever. The question is the screens' own (flows.py checks it); here
        # it is answered before it is asked: the first listener on the page stops the others.
        ch.call('Page.addScriptToEvaluateOnNewDocument',
                source="window.addEventListener('beforeunload', e => e.stopImmediatePropagation(), true);")
        ch.call('Browser.grantPermissions', permissions=['clipboardReadWrite', 'clipboardSanitizedWrite'], origin=APP)
        print('login', sweep.login(ch), flush=True)
        if only:
            routes = only
        else:
            ch.navigate(APP + '/', 3)
            sweep.inject(ch)
            details = []
            for lst, prefix, nots in sweep.DETAILS:
                ch.evaluate(f"__go('{lst}', 2200)")
                details += ch.evaluate(f"__allHrefs('{prefix}', {json.dumps(nots)}, 2)")
            routes = sweep.PUBLIC + sweep.ADMIN + details
            routes = [r for i, r in enumerate(routes) if i % shards == shard]
        chrome_done = set()
        hrefs_done = set()
        for route in routes:
            ch.navigate(APP + route, 3.2)
            settle(ch)
            done, issues, skipped = set(), [], []
            for _ in range(160):
                items = ch.evaluate(LIST) or []
                todo = None
                for it in items:
                    if it['sig'] in done:
                        continue
                    if it['chrome'] and it['sig'] in chrome_done:
                        done.add(it['sig']); continue
                    # An address pressed once is pressed: where every link leads is func.py's check,
                    # and the press itself - the router taking it - does not change with the page it is on.
                    if it['href'] and not it['href'].startswith('#') and it['href'] in hrefs_done:
                        done.add(it['sig']); continue
                    if (DANGER.search(it['words']) and not it['href']) or 'logout' in it['href'] or it['type'] == 'radio':
                        done.add(it['sig']); skipped.append(it['words']); continue
                    todo = it
                    break
                if not todo:
                    break
                done.add(todo['sig'])
                if todo['chrome']:
                    chrome_done.add(todo['sig'])
                if todo['href']:
                    hrefs_done.add(todo['href'])
                before = json.loads(ch.evaluate(STATE))
                at = ch.evaluate('(' + FIND + ')(' + json.dumps(todo['sig']) + ')')
                if not at:
                    continue
                time.sleep(0.25)
                at = ch.evaluate('(' + FIND + ')(' + json.dumps(todo['sig']) + ')') or at
                label = f"{todo['tag']} \"{todo['words'] or todo['href']}\""
                if at['covered']:
                    issues.append(f'{label}: covered by {at["by"]} - the press lands elsewhere')
                    continue
                ch.click(at['x'], at['y'])
                pressed += 1
                time.sleep(0.9)
                settle(ch)
                if todo['toggle']:
                    # A switch saves as it flips: flipped back at once, so the data is left as it was,
                    # and both directions are pressed.
                    if json.loads(ch.evaluate(STATE))['dlg']:
                        escape(ch); time.sleep(0.5)
                    again = ch.evaluate('(' + FIND + ')(' + json.dumps(todo['sig']) + ')')
                    if again and not again['covered']:
                        ch.click(again['x'], again['y']); time.sleep(0.9); settle(ch)
                        if json.loads(ch.evaluate(STATE))['dlg']:
                            escape(ch); time.sleep(0.5)
                after = json.loads(ch.evaluate(STATE))
                new_errs = after['errList'][before['errs']:] if after['url'] == before['url'] else after['errList']
                new_bad = [b for b in after['bad'] if b not in before['bad']] if after['url'] == before['url'] else after['bad']
                new_bad = [b for b in new_bad if not b.startswith('404 API/api/v1/public/share/') and 'not-a-token' not in b]
                if new_errs:
                    issues.append(f'{label}: errors - ' + ' | '.join(new_errs[:3]))
                if new_bad:
                    issues.append(f'{label}: failed requests - ' + ' | '.join(new_bad[:4]))
                moved = after['url'] != before['url']
                if moved and after['notFound'] and '/does-not-exist' not in after['url'] and 'not-a-token' not in after['url']:
                    issues.append(f'{label}: leads to the not-found page ({after["url"]})')
                if moved and not after['main']:
                    issues.append(f'{label}: leads to an empty page ({after["url"]})')
                happened = moved or after['mut'] > before['mut'] or after['dlg'] != before['dlg'] or after['focus'] != before['focus'] \
                    or after['printed'] > before['printed'] or after['opened'] != before['opened'] or after['expanded'] != before['expanded']
                if not happened and not todo['toggle'] and not todo['blank']:
                    issues.append(f'{label}: nothing happened')
                if after['dlg']:
                    escape(ch); time.sleep(0.6)
                    if json.loads(ch.evaluate(STATE))['dlg']:
                        issues.append(f'{label}: the dialog it opens does not close with Escape')
                        ch.navigate(APP + route, 3.0); settle(ch)
                        continue
                if moved:
                    ch.navigate(APP + route, 3.0)
                    settle(ch)
                elif after['expanded'] > before['expanded']:
                    escape(ch); time.sleep(0.3)
            status = 'ok' if not issues else f'{len(issues)} issue(s)'
            print(f'{route} [{len(done)} controls, {len(skipped)} left alone] {status}', flush=True)
            if issues:
                problems += len(issues)
                report += [f'- `{route}`'] + [f'  - {i}' for i in issues]
    finally:
        ch.close()
    name = f'click-{width}-{shard + 1}of{shards}.md'
    head = [f'# Every press, width {width}, shard {shard + 1} of {shards}', '', f'presses {pressed}, issues {problems}', '']
    io.open(os.path.join(HERE, 'audits', name), 'w', encoding='utf-8').write('\n'.join(head + report) + '\n')
    print('\n'.join(head + report[-60:]))


if __name__ == '__main__':
    main()
