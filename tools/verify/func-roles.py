"""The admin walked in each role (VERIFY only): signed in as the test Owner and the test
Collaborator from audits/role-accounts.json, every admin route is opened and judged - where it
ends up, what the rail offers, console errors, requests refused (403 means the screen asked for
something the role may not have - it should not have offered it), buttons nothing hears.
usage: py -3 func-roles.py   -> audits/roles.md"""
import io, json, os, time
from cdp import Chrome
import sweep
import func

HERE = os.path.dirname(os.path.abspath(__file__))
APP = sweep.APP
ACCOUNTS = json.load(io.open(os.path.join(HERE, 'audits', 'role-accounts.json'), encoding='utf-8'))
NAV = r"""JSON.stringify([...document.querySelectorAll('nav a, .rail a')].map(a => a.textContent.trim().replace(/\s+\d+$/, '')).filter(Boolean))"""


def login(ch, email, password):
    ch.navigate(APP + '/admin/login', 3)
    for _ in range(20):
        if ch.evaluate("!!document.querySelector('input[type=\"email\"]')"):
            break
        time.sleep(0.5)
    ch.evaluate("""(() => { const set = (sel, v) => { const el = document.querySelector(sel); const d = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value').set; d.call(el, v); el.dispatchEvent(new Event('input', { bubbles: true })); el.dispatchEvent(new Event('change', { bubbles: true })); };
      set('input[type="email"]', %s); set('input[type="password"]', %s); return 'filled'; })()""" % (json.dumps(email), json.dumps(password)))
    time.sleep(0.4)
    box = ch.evaluate("(() => { const b = [...document.querySelectorAll('button[type=submit]')].find(b => /sign in/i.test(b.textContent)); const r = b.getBoundingClientRect(); return [r.left + r.width / 2, r.top + r.height / 2]; })()")
    ch.click(box[0], box[1])
    for _ in range(20):
        time.sleep(0.5)
        p = ch.evaluate('location.pathname')
        if p.startswith('/admin') and p != '/admin/login':
            return p
    return 'stuck at ' + ch.evaluate('location.pathname + " " + ((document.querySelector("[role=alert]")||{}).textContent||"")')


def main():
    out = ['# The admin in each role (verify)', '']
    for acc in ACCOUNTS:
        ch = Chrome(width=1280, height=900, port=9382)
        try:
            ch.call('Page.addScriptToEvaluateOnNewDocument', source=func.CATCH)
            ch.call('DOM.enable')
            landed = login(ch, acc['email'], acc['password'])
            out += [f"## {acc['role']} ({acc['email']})", '', f'- signs in and lands on `{landed}`']
            nav = json.loads(ch.evaluate(NAV)) if landed.startswith('/admin') else []
            out.append('- the rail offers: ' + ', '.join(nav))
            for path in sweep.ADMIN:
                ch.navigate(APP + path, 3.0)
                for _ in range(6):
                    if not ch.evaluate("!!document.querySelector('[aria-busy=\"true\"]')"):
                        break
                    time.sleep(0.5)
                st = json.loads(ch.evaluate(func.STATE))
                where = ch.evaluate('location.pathname')
                dead = func.dead_buttons(ch)
                notes = []
                if where != path.split('?')[0]: notes.append(f'went to `{where}`')
                if st['errs']: notes.append('errors: ' + ' | '.join(st['errs'][:3]))
                if st['bad']: notes.append('refused: ' + ' | '.join(st['bad'][:5]))
                if dead: notes.append('buttons nothing hears: ' + ' | '.join(dead[:4]))
                text = ch.evaluate("(document.querySelector('main') || document.body).innerText.slice(0, 160).replace(/\\s+/g, ' ')")
                out.append(f'- `{path}` ({st["h1"].strip()[:30]}): ' + ('; '.join(notes) if notes else 'ok') + f' — "{text[:90]}"')
                print(acc['role'], path, 'ok' if not notes else 'NOTES')
            out.append('')
        finally:
            ch.close()
    io.open(os.path.join(HERE, 'audits', 'roles.md'), 'w', encoding='utf-8').write('\n'.join(out))
    print('\n'.join(out))


if __name__ == '__main__':
    main()
