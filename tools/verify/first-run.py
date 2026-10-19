"""The very first visit to a new site, in a browser: nobody has an account yet, so the sign-in page
offers to set the site up; the first account is made, it is signed in, it is told it has no
portfolio, it makes one, and the API agrees on every step.

EMPTY INSTANCE ONLY: run against the `folio-api-empty` launch configuration (its database is
tools/verify/data-empty/empty.db, git-ignored; delete it to start from nothing again). Against the
verify instance this refuses to start - that one has accounts, and the setup page must not show.

usage: py -3 first-run.py                -> audits/first-run.md
"""
import io, os
from ui import UI, Flop

HERE = os.path.dirname(os.path.abspath(__file__))


class Said(list):
    """The report's lines, each printed as it is said, so a run that stops shows where."""
    def append(self, line):
        print('-', line, flush=True)
        super().append(line)


def main():
    out, status = Said(), 'ok'
    ui = UI(9440)
    try:
        ui.go('/admin/login', 3)
        setup = ui.wait('the first-run page or the sign-in form',
                        "document.body.innerText.includes('Set up this site') ? 'setup' : (document.querySelector('input[type=password]') ? 'login' : '')", 15)
        if setup != 'setup':
            raise SystemExit('this instance already has an account: start folio-api-empty (and delete data-empty/empty.db) first')
        out.append('a site with no account offers "Set up this site" where the sign-in form would be')

        password = 'first run on an empty instance'  # a local test account in a git-ignored database
        ui.fill('Your name', 'First Owner')
        ui.fill('Email', 'first-owner@example.test')
        ui.fill('Password', password)
        ui.fill('Password, again', password + 'x')
        mismatch = ui.js("[...document.querySelectorAll('button[type=submit]')].find(b => /Create the account/.test(b.textContent)).disabled")
        if not mismatch:
            raise Flop('two passwords that differ leave "Create the account" open')
        out.append('two passwords that differ keep "Create the account" closed')
        ui.fill('Password, again', password)
        ui.press('Create the account', 'button[type="submit"]')
        ui.wait('the admin', "location.pathname.startsWith('/admin') && location.pathname !== '/admin/login'", 15)
        me = ui.api('GET', '/api/v1/auth/me')
        if me['status'] != 200:
            raise Flop(f'after setup /auth/me answers {me["status"]}')
        out.append(f'"Create the account" makes it and signs it in ({me["body"].get("email")}), and the admin opens')

        ui.wait('the no-portfolio line', "document.body.innerText.includes('no portfolio yet')", 10)
        out.append('the admin says the account has no portfolio yet, and how to make one')
        # Pressed the moment the admin appears, as a person in a hurry would: while a page's view
        # transition runs the browser gives every press to the document, and this one was once lost.
        under = ui.js("(() => { const a = [...document.querySelectorAll('a')].find(e => /Create your portfolio/.test(e.innerText)); a.scrollIntoView({block: 'center'}); const r = a.getBoundingClientRect(); const top = document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2); return top && a.contains(top) ? '' : (top ? top.tagName + '.' + String(top.className).slice(0, 40) : 'nothing'); })()")
        if under:
            raise Flop(f'the moment the admin appears, a press on "Create your portfolio" lands on {under}')
        ui.press('Create your portfolio', 'a, button')
        ui.wait('the portfolio form', "location.pathname === '/admin/portfolio/new' && !!document.querySelector('form')", 10)
        out.append('"Create your portfolio", pressed the moment it appears, opens the portfolio form')
        ui.fill('Your name', 'First Owner')
        ui.fill('Address', 'first-owner')
        ui.fill('Headline', 'A portfolio made on the first visit')
        ui.fill('Email', 'first-owner@example.test')
        ui.press('Create the portfolio', 'button[type="submit"]')
        ui.wait('the portfolio made', "document.body.innerText.includes('Your portfolio is ready')", 12)
        mine = ui.api('GET', '/api/v1/portfolios')['body']
        if not any(p.get('slug') == 'first-owner' for p in mine):
            raise Flop('the API does not list the new portfolio')
        out.append('"Create the portfolio" makes it, the screen says it is ready, and the API lists it')

        ui.go('/admin/login', 3)
        if ui.js("document.body.innerText.includes('Set up this site')"):
            raise Flop('with an account made, the sign-in page still offers setup')
        out.append('and the setup page is gone for good: the next visit to sign-in is the sign-in form')
        if ui.errors():
            raise Flop('console: ' + ' | '.join(ui.errors()[:3]))
    except Flop as e:
        status = f'FAILED: {e}'
    finally:
        ui.close()
    report = ['# First run, on an empty instance', '', f'## first-run - {status}'] + [f'- {line}' for line in out]
    io.open(os.path.join(HERE, 'audits', 'first-run.md'), 'w', encoding='utf-8').write('\n'.join(report) + '\n')
    print('\n'.join(report))


if __name__ == '__main__':
    main()
