"""The things a person does here, end to end, in a browser (VERIFY only): sign in and out, a
forgotten password, two-factor with real codes, a passkey on a virtual authenticator, the address
moved and confirmed, a piece made and published and taken away again, the taxonomy, pages, share
links, references, notifications and the audit trail.

usage: py -3 flows.py [name ...]      -> audits/flows.md
Needs the verify API, the app, folio-mail-sink and folio-telegram-stub running.

Every flow makes what it needs and removes it again, so the verify data is as it was; an account
a flow needs is its own, made through the API as the seed owner and deleted at the end.
"""
import email, glob, io, json, os, re, sys, time, traceback
from email import policy
import sweep
from ui import UI, Flop, totp

HERE = os.path.dirname(os.path.abspath(__file__))
BOX = os.path.join(HERE, 'mailbox')
TELEGRAM = os.path.join(HERE, 'telegram')
STAMP = time.strftime('%H%M%S')
PORT = 9430


# --- mail and telegram, as caught by the stubs ------------------------------------------------------

def mails_since(before):
    return sorted(set(glob.glob(os.path.join(BOX, '*.eml'))) - before)


def wait_mail(before, to, subject_part, timeout=60):
    end = time.time() + timeout
    while time.time() < end:
        for path in reversed(mails_since(before)):
            msg = email.message_from_bytes(open(path, 'rb').read(), policy=policy.default)
            if to.lower() in str(msg['X-Sink-To']).lower() and subject_part.lower() in str(msg['Subject']).lower():
                return msg.get_body(preferencelist=('plain',)).get_content(), str(msg['Subject'])
        time.sleep(1.5)
    raise Flop(f'no mail to {to} about "{subject_part}" within {timeout}s')


def link_in(text, path):
    m = re.search(r'https?://\S+' + re.escape(path) + r'\S*', text)
    if not m:
        raise Flop(f'no {path} link in the mail')
    return m.group(0)


def telegram_since(t0, needle, timeout=60):
    end = time.time() + timeout
    while time.time() < end:
        for path in sorted(glob.glob(os.path.join(TELEGRAM, '*sendMessage.json')), reverse=True):
            if os.path.getmtime(path) < t0:
                break
            body = json.load(open(path, encoding='utf-8'))['body']
            if needle in (body.get('text') or ''):
                return body
        time.sleep(1.5)
    raise Flop(f'no Telegram message with "{needle}" within {timeout}s')


# --- accounts ---------------------------------------------------------------------------------------

def owner():
    """A browser signed in as the seed owner, which makes the flows' own accounts."""
    ui = UI(PORT)
    ok = sweep.login(ui.ch)
    if ok is not True:
        ui.close()
        raise Flop(f'the seed owner did not sign in ({ok})')
    return ui


def make_account(admin, role='Owner'):
    addr = f'flow-{STAMP}-{role.lower()}@example.test'
    password = f'flow-password-{STAMP}-x'
    r = admin.api('POST', '/api/v1/users', {'email': addr, 'displayName': f'Flow {role}', 'role': role, 'password': password})
    if r['status'] != 201:
        raise Flop(f'the flow account was not made ({r["status"]} {r["body"]})')
    return r['body'], addr, password


def drop_account(admin, user_id):
    r = admin.api('DELETE', f'/api/v1/users/{user_id}')
    if r['status'] not in (204, 404):
        raise Flop(f'the flow account was not removed ({r["status"]} {r["body"]})')


def fresh(admin, user_id, port):
    """A browser for a flow's own account. If it cannot start, the account goes with it: left
    behind, its address made every later flow of the run fail with "already registered"."""
    try:
        return UI(port)
    except Exception:
        drop_account(admin, user_id)
        raise

# --- the flows --------------------------------------------------------------------------------------

def flow_sign_in(admin, out):
    uid, addr, password = make_account(admin)
    ui = fresh(admin, uid, PORT + 1)
    try:
        ui.go('/admin/work')
        ui.wait('the sign-in page for a protected screen', "location.pathname === '/admin/login'")
        out.append('a protected screen sends a stranger to sign in')
        ui.fill('Email', addr)
        ui.fill('Password', 'not-the-password')
        ui.press('Sign in', 'button[type="submit"]')
        ui.wait('the refusal', "!!document.querySelector('[role=alert]')")
        said = ui.text('[role=alert]')
        if not said.strip() or 'error' in said.lower():
            raise Flop(f'a wrong password said "{said}"')
        out.append(f'a wrong password is refused with a sentence ("{said.strip()[:60]}")')
        ui.fill('Password', password)
        ui.press('Sign in', 'button[type="submit"]')
        ui.wait('the admin', "location.pathname.startsWith('/admin') && location.pathname !== '/admin/login'", 10)
        out.append(f'the right one opens the admin ({ui.path()})')
        me = ui.api('GET', '/api/v1/auth/me')
        if me['status'] != 200 or me['body']['email'] != addr:
            raise Flop(f'/auth/me says {me}')
        sessions = ui.api('GET', '/api/v1/auth/sessions')['body']
        if not any(s['current'] for s in sessions):
            raise Flop('the new sign-in is not among the sessions')
        out.append('and it is a session the account lists, marked current')
        # Sign out from the rail.
        ui.go('/admin')
        ui.press('Sign out', 'button, a')
        ui.wait('the sign-in page after signing out', "location.pathname === '/admin/login'", 8)
        if ui.api('GET', '/api/v1/auth/me')['status'] != 401:
            raise Flop('signed out, /auth/me still answers')
        out.append('signing out ends the session: /auth/me answers 401')
        if ui.errors():
            raise Flop('console: ' + ' | '.join(ui.errors()[:3]))
    finally:
        ui.close()
        drop_account(admin, uid)


def flow_forgotten_password(admin, out):
    uid, addr, password = make_account(admin)
    ui = fresh(admin, uid, PORT + 1)
    try:
        before = set(glob.glob(os.path.join(BOX, '*.eml')))
        ui.go('/admin/login')
        ui.wait_sign_in_form()
        ui.press('Forgot your password?')
        ui.fill('Email', addr, scope='form:has(#forgot-email)')
        ui.press('Send the link', 'button[type="submit"]')
        ui.wait_text('link', timeout=6)
        body, subject = wait_mail(before, addr, 'password')
        link = link_in(body, '/reset-password')
        out.append(f'"Forgot your password?" mails a link ("{subject}")')
        ui.go(link)
        ui.fill('Email', addr)
        new = password + '-new'
        ui.fill('New password', new)
        ui.fill('Once more', new)
        ui.press('Save and sign in', 'button[type="submit"]')
        ui.wait('the admin after the reset', "location.pathname.startsWith('/admin') && location.pathname !== '/admin/login'", 12)
        out.append('the link sets a new password and signs in with it')
        if 'token=' in ui.path():
            raise Flop('the spent token is left in the address bar')
        ui.go(link)
        ui.fill('Email', addr)
        ui.fill('New password', new + '2')
        ui.fill('Once more', new + '2')
        ui.press('Save and sign in', 'button[type="submit"]')
        ui.wait('the spent link refused', "!!document.querySelector('.gate__err, [role=alert]')")
        out.append('the same link a second time is refused: ' + ui.text('.gate__err, [role=alert]').strip()[:70])
    finally:
        ui.close()
        drop_account(admin, uid)


def flow_two_factor(admin, out):
    uid, addr, password = make_account(admin)
    ui = fresh(admin, uid, PORT + 1)
    try:
        ui.sign_in(addr, password)
        ui.go('/admin/account')
        ui.press('Set up an authenticator app')
        key = ui.wait('the key', "(document.querySelector('.tf__value') || {}).textContent")
        secret = re.sub(r'\s+', '', key)
        ui.fill('The code the app shows now', totp(secret))
        ui.press('Check the code and turn on')
        ui.wait('the recovery codes', "!!document.querySelector('.rc__list')", 10)
        codes = ui.js("[...document.querySelectorAll('.rc__list li')].map(li => li.textContent.trim())")
        if len(codes) != 10:
            raise Flop(f'{len(codes)} recovery codes shown, not ten')
        ui.press('I have kept them')
        ui.wait_text('Authenticator app paired', timeout=6)
        out.append('two-factor turns on with a code the app would show, and shows ten recovery codes once')
        out.append('the panel then reads as the sheet does: ' + ' / '.join(l.strip() for l in ui.text('.steps2').split('\n') if l.strip())[:120])

        ui.go('/admin')
        ui.press('Sign out', 'button, a')
        ui.wait('signed out', "location.pathname === '/admin/login'")
        ui.fill('Email', addr)
        ui.fill('Password', password)
        ui.press('Sign in', 'button[type="submit"]')
        ui.wait('the code step', "!!document.querySelector('input[autocomplete=\"one-time-code\"]')")
        out.append('the next sign-in asks for the code')
        time.sleep(1)
        ui.js("document.querySelector('input[autocomplete=\"one-time-code\"]').focus()")
        ui.ch.call('Input.insertText', text='000000' if totp(secret) != '000000' else '111111')
        ui.press('Continue', 'button[type="submit"]')
        ui.wait('a wrong code refused', "!!document.querySelector('[role=alert]')")
        out.append('a wrong code is refused: ' + ui.text('[role=alert]').strip()[:60])
        ui.js("const i = document.querySelector('input[autocomplete=\"one-time-code\"]'); i.value = ''; i.dispatchEvent(new Event('input', {bubbles: true})); i.focus()")
        ui.ch.call('Input.insertText', text=totp(secret))
        ui.press('Continue', 'button[type="submit"]')
        ui.wait('the admin', "location.pathname.startsWith('/admin') && location.pathname !== '/admin/login'", 10)
        out.append('the right code signs in')

        ui.go('/admin/account')
        ui.wait('the two-factor panel', "document.body.innerText.includes('Turn off…')", 10)
        ui.press('Turn off…')
        ui.fill('Your password', password)
        ui.press('Yes, turn it off')
        ui.wait_text('Set up an authenticator app', timeout=8)
        out.append('turning it off asks for the password and the panel is back to "Set up"')
        if ui.errors():
            raise Flop('console: ' + ' | '.join(ui.errors()[:3]))
    finally:
        ui.close()
        drop_account(admin, uid)


def flow_passkey(admin, out):
    uid, addr, password = make_account(admin)
    ui = fresh(admin, uid, PORT + 1)
    try:
        ui.ch.call('WebAuthn.enable')
        auth = ui.ch.call('WebAuthn.addVirtualAuthenticator', options={
            'protocol': 'ctap2', 'transport': 'internal', 'hasResidentKey': True, 'hasUserVerification': True,
            'isUserVerified': True, 'automaticPresenceSimulation': True})['authenticatorId']
        ui.sign_in(addr, password)
        ui.go('/admin/account')
        ui.press('Add a passkey')
        ui.wait('the passkey in the list', "[...document.querySelectorAll('.act__w b')].some(b => /on|passkey/i.test(b.textContent)) && !document.querySelector('[aria-busy=\"true\"]')", 12)
        problem = ui.js("(document.querySelector('#passkeys-title')?.closest('section')?.querySelector('.note--bad') || {}).textContent || ''")
        if problem:
            raise Flop('adding a passkey said: ' + problem)
        names = ui.js("[...document.querySelectorAll('#passkeys-title')].map(t => t.closest('section').innerText)[0]")
        out.append('a passkey is added on a virtual authenticator: ' + ' '.join(names.split())[:90])
        # The sign-in page offers the passkey in the email field's autofill (conditional
        # mediation). A real browser waits for the person to pick it; the virtual authenticator
        # would answer at once and sign straight back in, so it waits for a touch until pressed.
        ui.ch.call('WebAuthn.setAutomaticPresenceSimulation', authenticatorId=auth, enabled=False)
        ui.go('/admin')
        ui.press('Sign out', 'button, a')
        ui.wait('signed out', "location.pathname === '/admin/login'")
        if ui.api('GET', '/api/v1/auth/me')['status'] != 401:
            raise Flop('signed out, /auth/me still answers')
        out.append('signing out ends the session, and the sign-in page offers the passkey')
        ui.ch.call('WebAuthn.setAutomaticPresenceSimulation', authenticatorId=auth, enabled=True)
        ui.press('Use a passkey')
        ui.wait('the admin by passkey', "location.pathname.startsWith('/admin') && location.pathname !== '/admin/login'", 12)
        out.append('and signs in with no password')
        creds = ui.ch.call('WebAuthn.getCredentials', authenticatorId=auth)['credentials']
        out.append(f'(the authenticator holds {len(creds)} credential, signed {creds[0]["signCount"] if creds else 0} time(s))')
    finally:
        ui.close()
        drop_account(admin, uid)


def flow_new_device(admin, out):
    t0 = time.time()
    uid, addr, password = make_account(admin)
    # The account has no portfolio: its new-device notice is mailed to it directly.
    a = fresh(admin, uid, PORT + 1)
    try:
        b = UI(PORT + 2)
    except Exception:
        a.close()
        drop_account(admin, uid)
        raise
    try:
        before = set(glob.glob(os.path.join(BOX, '*.eml')))
        a.sign_in(addr, password)
        b.sign_in(addr, password)
        body, subject = wait_mail(before, addr, 'sign-in', timeout=75)
        out.append(f'a second browser is a new device; the account is told ("{subject}")')
        a.go('/admin/account#sessions')
        rows = a.js("[...document.querySelectorAll('#sessions .act__r')].length")
        if rows < 2:
            raise Flop(f'{rows} session row(s) listed for two browsers')
        a.press('Sign out', 'button', scope='#sessions')
        time.sleep(1.5)
        if b.api('GET', '/api/v1/auth/me')['status'] != 401:
            raise Flop('the other browser was signed out from the list and still answers')
        out.append('signing the other browser out from the list ends it at its next request')
    finally:
        a.close(); b.close()
        drop_account(admin, uid)


# --- content ----------------------------------------------------------------------------------------

def set_value(ui, selector, value):
    """A value an input does not take from typed keys (a date): set the way Angular hears it."""
    ok = ui.js(f"""(() => {{ const el = document.querySelector({json.dumps(selector)}); if (!el) return false;
      Object.getOwnPropertyDescriptor(Object.getPrototypeOf(el), 'value').set.call(el, {json.dumps(value)});
      el.dispatchEvent(new Event('input', {{ bubbles: true }})); el.dispatchEvent(new Event('change', {{ bubbles: true }})); return true; }})()""")
    if not ok:
        raise Flop(f'no {selector}')


def answer_dialog(ui, yes):
    """The admin's yes-or-no dialog: waits for it and presses the answer that names the act."""
    ui.wait('the confirmation dialog', "!!document.querySelector('.dlg__c')", 6)
    ui.press(yes, 'button', scope='.dlg__c', exact=True)


def note(ui):
    return ui.js("[...document.querySelectorAll('.note--bad, .note--ok')].map(n => n.textContent.trim()).filter(Boolean).join(' | ')")


def flow_piece(admin, out):
    """A piece from nothing to the site and away again, as the owner does it in the editor."""
    ui = admin
    title = f'Flow piece {STAMP}'
    slug = f'flow-piece-{STAMP}'
    ui.go('/admin/work/new')
    ui.fill('Title', title)
    ui.fill('Summary', 'Made by the flows tool, published, taken down and deleted again.')
    ui.fill('Address', slug)
    set_value(ui, 'input[type="date"][formcontrolname="start"]', '2026-01-15')
    ui.js("(document.querySelector('.picks input[type=checkbox]') || { click() {} }).click()")
    ui.press('Create the piece', 'button[type="submit"]')
    ui.wait('the editor of the new piece', r"/^\/admin\/work\/[0-9a-f-]{36}$/.test(location.pathname)", 10)
    piece_id = ui.path().split('/')[-1]
    out.append(f'"Create the piece" makes a draft and opens its editor')
    try:
        ui.wait('the editor', "!!document.querySelector('.ed__bar')", 8)
        ui.press('Publish', 'button', scope='.ed__acts', exact=True)
        refusal = ui.wait('a refusal to publish', "(document.querySelector('.note--bad') || {}).textContent", 8)
        out.append(f'publishing with no cover and no content is refused: "{refusal.strip()[:100]}"')

        ui.press('Choose', 'button', scope='folio-media-picker', exact=True)
        ui.wait('the library', "!!document.querySelector('.picker__item')", 10)
        at = ui.js("(() => { const b = document.querySelector('.picker__item'); b.scrollIntoView({block: 'center'}); const r = b.getBoundingClientRect(); return [r.left + r.width / 2, r.top + r.height / 2]; })()")
        ui.ch.click(at[0], at[1])
        ui.wait('the cover set', "!!document.querySelector('img.cover')", 10)
        out.append('a cover is chosen from the library: ' + (note(ui) or 'no note')[:60])

        ui.press('Add block', 'button')
        ui.js("document.querySelector('folio-block-editor textarea').focus()")
        ui.ch.call('Input.insertText', text='A paragraph the flows tool wrote, with a **bold** word in it.')
        time.sleep(0.4)
        ui.press('Save the content', 'button', exact=True)
        ui.wait('the content saved', "!document.body.innerText.includes('Unsaved changes to the content')", 8)
        out.append('a text block is added and saved')

        rail = ui.text('.ed__rail')
        if 'its kind of work' not in rail:
            raise Flop('the rail does not say the piece still needs its kind: ' + rail[:120])
        ui.press('Publish', 'button', scope='.ed__acts', exact=True)
        ui.wait('the refusal for a piece of no kind', "!!document.querySelector('.note--bad')", 8)
        if ui.js("!document.querySelector('folio-facets-editor').closest('.ed__part').hidden") is not True:
            raise Flop('refused for want of a kind, the editor did not open Facets')
        out.append('without a kind it is refused, and the editor opens Facets: ' + note(ui)[:80])

        ui.choose('Kind of work to add', 'Design')
        ui.press('Add', 'button', scope='folio-facets-editor', exact=True)
        ui.choose('Practice', 'a', scope='folio-facets-editor')  # the first practice with an "a" in its name
        ui.press('Save design', 'button', scope='folio-facets-editor', exact=True)
        ui.wait('the design kind saved', "[...document.querySelectorAll('folio-facets-editor .state')].some(s => s.textContent.trim() === 'Saved')", 8)
        out.append('a kind (Design, with its practice) is added and saved')

        ui.press('Publish', 'button', scope='.ed__acts', exact=True)
        ui.wait('the piece live, or a reason', "/Live/.test((document.querySelector('.rail__h .state') || {}).textContent || '') || !!document.querySelector('.note--bad')", 10)
        if ui.js("!!document.querySelector('.note--bad')"):
            raise Flop('with a cover and a block, Publish said: ' + note(ui))
        out.append('with a cover and a block it publishes: ' + (note(ui) or '')[:60])

        pub = UI(PORT + 3)
        try:
            pub.go(f'/work/{slug}', 3.5)
            h1 = pub.text('h1')
            if title not in h1:
                raise Flop(f'the public page shows "{h1[:60]}" instead of the piece')
            if 'bold' not in pub.text('main'):
                raise Flop('the public page does not show the block')
            out.append(f'a visitor reads it at /work/{slug}, its block included')
            pub.go('/work', 3)
            if title not in pub.text('main'):
                raise Flop('the published piece is not in the public work index')
            out.append('and finds it in the work index')
        finally:
            pub.close()

        ui.press('Take down', 'button', scope='.ed__rail')
        ui.wait('the piece off the site', "!/Live/.test((document.querySelector('.rail__h .state') || {}).textContent || '')", 10)
        gone = UI(PORT + 3)
        try:
            gone.go(f'/work/{slug}', 3.5)
            if not gone.js("!!document.querySelector('folio-not-found')"):
                raise Flop('taken down, the piece still answers at its address')
        finally:
            gone.close()
        out.append('taken down, a visitor at its address gets the not-found page')

        ui.press('Move to the bin', 'button', scope='.ed__rail')
        answer_dialog(ui, 'Move to bin')
        ui.wait('the bin', "location.pathname === '/admin/work/bin'", 10)
        ui.wait_text(title, timeout=8)
        out.append('"Move to the bin" asks first, then the piece is listed in the bin')

        at = ui.js(f"""(() => {{ const rows = [...document.querySelectorAll('li, tr, article')].filter(r => r.textContent.includes({json.dumps(title)}) && [...r.querySelectorAll('button')].some(b => /Delete for good/.test(b.textContent)));
          const row = rows[rows.length - 1]; if (!row) return null;
          const b = [...row.querySelectorAll('button')].find(b => /Delete for good/.test(b.textContent)); b.scrollIntoView({{block: 'center'}});
          const r = b.getBoundingClientRect(); return [r.left + r.width / 2, r.top + r.height / 2]; }})()""")
        if not at:
            raise Flop('no "Delete for good" beside the piece in the bin')
        ui.ch.click(at[0], at[1])
        answer_dialog(ui, 'Delete for good')
        # The note that says so names it; the rows must not.
        ui.wait('the piece gone from the bin', f"![...document.querySelectorAll('li, tr, article')].some(r => r.textContent.includes({json.dumps(title)}) && [...r.querySelectorAll('button')].some(b => /Delete for good/.test(b.textContent)))", 10)
        out.append('the bin says: ' + note(ui)[:80])
        if ui.api('GET', f'/api/v1/work/{piece_id}')['status'] != 404:
            raise Flop('deleted for good, the API still has it')
        out.append('"Delete for good" asks again, and then the API no longer knows it')
        piece_id = None
        if ui.errors():
            raise Flop('console: ' + ' | '.join(ui.errors()[:3]))
    finally:
        if piece_id:
            # Left behind by a step that failed: taken away through the API so the next run starts clean.
            ui.api('POST', f'/api/v1/work/{piece_id}/unpublish')
            ui.api('DELETE', f'/api/v1/work/{piece_id}')
            ui.api('DELETE', f'/api/v1/work/{piece_id}')


def http_status(url):
    """The status and headers a plain request gets - what a crawler or a link preview would see."""
    import urllib.request, urllib.error
    try:
        with urllib.request.urlopen(url, timeout=30) as r:
            return r.status, dict(r.headers)
    except urllib.error.HTTPError as e:
        return e.code, dict(e.headers)


def flow_share_link(admin, out):
    """A private link made for one reader, opened by them, told to the owner, then stopped."""
    ui = admin
    label = f'Flow reader {STAMP}'
    t0 = time.time()
    ui.go('/admin/share-links')
    ui.wait('the list and its "New link"', "[...document.querySelectorAll('button')].some(b => b.innerText.trim() === 'New link')", 15)
    ui.press('New link', 'button')
    ui.fill('For', label)
    if not ui.js("document.querySelector('input[type=datetime-local]').value"):
        set_value(ui, 'input[type=datetime-local]', time.strftime('%Y-%m-%dT12:00', time.localtime(time.time() + 7 * 86400)))
    ui.press('Create the link', 'button[type="submit"]')
    url = ui.wait('the address, shown once', "(document.querySelector('.issued__url') || {}).value", 10)
    path = '/' + url.split('/', 3)[3]
    out.append(f'"Create the link" shows the address once ({path[:12]}…)')
    link_id = None
    try:
        rows = ui.api('GET', '/api/v1/portfolios/' + portfolio_id(ui) + '/share-links')['body']
        rows = rows['items'] if isinstance(rows, dict) else rows
        link_id = next(l['id'] for l in rows if l['label'] == label)

        code, headers = http_status(sweep.APP + path)
        robots = headers.get('X-Robots-Tag') or headers.get('x-robots-tag') or ''
        if code != 200 or 'noindex' not in robots:
            raise Flop(f'the link answers {code} with X-Robots-Tag "{robots}"')
        reader = UI(PORT + 3)
        try:
            reader.go(path, 4)
            if reader.js("!!document.querySelector('folio-not-found')"):
                raise Flop('the reader gets the not-found page')
            heading = reader.text('h1')
            if not heading.strip():
                raise Flop('the reader sees no heading')
            out.append(f'the reader opens it and reads the portfolio ("{heading.strip()[:40]}"), and it asks not to be indexed')
            if reader.errors():
                raise Flop('reader console: ' + ' | '.join(reader.errors()[:3]))
        finally:
            reader.close()

        try:
            note = telegram_since(t0, label, timeout=45)
            out.append('the owner is told on Telegram: ' + ' '.join(note['text'].split())[:90])
        except Flop:
            out.append('(no Telegram notice within 45s - the owner\'s settings decide whether this kind goes there)')

        ui.go(f'/admin/share-links/{link_id}')
        ui.wait('the link page', f"document.body.innerText.includes({json.dumps(label)})", 8)
        ui.press('Revoke', 'button', exact=True)
        answer_dialog(ui, 'Revoke')
        ui.wait('the link revoked', "/revoked/i.test(document.body.innerText)", 8)
        code, _ = http_status(sweep.APP + path)
        if code != 410:
            raise Flop(f'revoked, the link answers {code} rather than 410 Gone')
        out.append('"Revoke" asks first; the address then answers 410 Gone')

        ui.press('Delete', 'button', exact=True)
        answer_dialog(ui, 'Delete')
        ui.wait('back at the list', "location.pathname === '/admin/share-links'", 8)
        if label in ui.text('main, .screen'):
            raise Flop('deleted, the link is still listed')
        out.append('and "Delete" takes it out of the list')
        link_id = None
        if ui.errors():
            raise Flop('console: ' + ' | '.join(ui.errors()[:3]))
    finally:
        if link_id:
            ui.api('POST', f'/api/v1/share-links/{link_id}/revoke')
            ui.api('DELETE', f'/api/v1/share-links/{link_id}')


def portfolio_id(ui):
    r = ui.api('GET', '/api/v1/portfolios')
    return r['body'][0]['id']


def flow_reference(admin, out):
    """A visitor writes a reference on the contact page; the owner is told, publishes it, and
    it is on the site - then it is deleted again."""
    name = f'Flow Referee {STAMP}'
    body = 'Worked with Onise on a release that had to land on a Friday. It landed, and nobody stayed late.'
    t0 = time.time()
    visitor = UI(PORT + 3)
    feedback_id = None
    try:
        # A reference is written about a piece, from the piece's own page.
        visitor.go('/work/relay', 3.5)
        visitor.press('Say something about this piece', 'a')
        visitor.wait('the contact form, as a reference', "location.pathname === '/contact' && /about=relay/.test(location.search) && document.body.innerText.includes('Your reference')", 10)
        visitor.fill('Your name', name)
        visitor.fill('Your role, company', 'Release manager, Flow Ltd')
        visitor.fill('Email', f'flow-ref-{STAMP}@example.test')
        visitor.fill('Your reference', body)
        visitor.press('4', 'label.rating__mark', exact=True)
        consent = visitor.js("(() => { const c = document.querySelector('input[formcontrolname=consentsToPublication]'); if (c && !c.checked) c.click(); return !!(c && c.checked); })()")
        if not consent:
            raise Flop('no consent box to tick on a reference')
        visitor.press('Send the reference', 'button[type="submit"]')
        done = visitor.wait('the thank-you', "(document.querySelector('.done') || {}).innerText", 10)
        out.append('a visitor sends a reference with a rating and their yes: "' + ' '.join(done.split())[:80] + '"')
        if visitor.errors():
            raise Flop('visitor console: ' + ' | '.join(visitor.errors()[:3]))
    finally:
        visitor.close()

    ui = admin
    pid = portfolio_id(ui)
    rows = ui.api('GET', f'/api/v1/portfolios/{pid}/feedback?status=Pending&size=50')['body']
    items = rows.get('items', []) if isinstance(rows, dict) else rows
    mine = [f for f in items if f['content']['authorName'] == name]
    if not mine:
        raise Flop('the reference is not in the inbox')
    feedback_id = mine[0]['content']['id']
    try:
        out.append(f'it waits in the inbox as a {mine[0]["content"]["kind"]}, consent {"recorded" if mine[0].get("consentedAt") else "missing"}')
        try:
            note = telegram_since(t0, name, timeout=45)
            out.append('the owner is told on Telegram: ' + ' '.join(note['text'].split())[:90])
        except Flop:
            out.append('(no Telegram notice within 45s - the owner\'s settings decide whether this kind goes there)')

        ui.go(f'/admin/feedback/{feedback_id}')
        ui.wait('its page', f"document.body.innerText.includes({json.dumps(name)})", 8)
        ui.press('Approve and publish', 'button', exact=True)
        ui.wait('published', "/Published|On the site/i.test((document.querySelector('.state') || {}).textContent || '') || !!document.querySelector('.note--bad')", 8)
        if ui.js("!!document.querySelector('.note--bad')"):
            raise Flop('publishing said: ' + note_of(ui))
        public = ui.api('GET', '/api/v1/public/portfolios/onise/feedback?size=50')['body']
        if not any(f.get('authorName') == name for f in public.get('items', [])):
            raise Flop('published, the reference is not in the public list')
        out.append('"Approve and publish" puts it in the public references')

        ui.press('Delete', 'button', exact=True)
        answer_dialog(ui, 'Delete')
        ui.wait('gone', f"!location.pathname.endsWith({json.dumps(feedback_id)}) || /deleted/i.test(document.body.innerText)", 8)
        if ui.api('GET', f'/api/v1/feedback/{feedback_id}')['status'] != 404:
            raise Flop('deleted, the API still has it')
        public = ui.api('GET', '/api/v1/public/portfolios/onise/feedback?size=50')['body']
        if any(f.get('authorName') == name for f in public.get('items', [])):
            raise Flop('deleted, the site still shows it')
        out.append('"Delete" asks first, and it leaves the site and the inbox')
        feedback_id = None
        if ui.errors():
            raise Flop('console: ' + ' | '.join(ui.errors()[:3]))
    finally:
        if feedback_id:
            ui.api('DELETE', f'/api/v1/feedback/{feedback_id}')


def note_of(ui):
    return ui.js("[...document.querySelectorAll('.note--bad, .note--ok')].map(n => n.textContent.trim()).filter(Boolean).join(' | ')") or ''


def flow_cv_request(admin, out):
    """A visitor asks for the CV by email: a private link arrives, opens the CV, and the owner
    is told. The link is then taken away again."""
    name = f'Flow Recruiter {STAMP}'
    addr = f'flow-cv-{STAMP}@example.com'  # a domain that resolves; the mail goes to the sink either way
    t0 = time.time()
    before = set(glob.glob(os.path.join(BOX, '*.eml')))
    visitor = UI(PORT + 3)
    try:
        visitor.go('/contact', 3.5)
        visitor.press('Request a copy by email', 'button')
        visitor.wait('the CV form', "!!document.querySelector('#contact-cv input[type=email]')", 6)
        visitor.fill('Email', addr, scope='#contact-cv')
        visitor.fill('Your name', name, scope='#contact-cv')
        visitor.fill('What is it for?', 'A backend role, to read before a call', scope='#contact-cv')
        visitor.press('Request the CV', 'button[type="submit"]', scope='#contact-cv')
        said = visitor.wait('the answer', "(() => { const c = document.querySelector('#contact-cv'); const d = c && c.querySelector('.done, [role=alert]'); return d && d.innerText; })()", 12)
        if visitor.js("!!document.querySelector('#contact-cv [role=alert]')"):
            raise Flop('the CV request was refused: ' + ' '.join(said.split()))
        out.append('"Request the CV" answers: "' + ' '.join(said.split())[:80] + '"')
    finally:
        visitor.close()

    text, subject = wait_mail(before, addr, '', timeout=60)
    url = link_in(text, '/s/')
    path = '/' + url.split('/', 3)[3]
    out.append(f'a mail arrives ("{subject}") with a private link to the CV')
    reader = UI(PORT + 3)
    try:
        reader.go(path, 4)
        if reader.js("!!document.querySelector('folio-not-found')"):
            raise Flop('the CV link opens the not-found page')
        out.append(f'the link opens: "{reader.text("h1").strip()[:50]}" ({reader.path()[:30]}…)')
        if reader.errors():
            raise Flop('reader console: ' + ' | '.join(reader.errors()[:3]))
    finally:
        reader.close()
    try:
        note = telegram_since(t0, name, timeout=45)
        out.append('the owner is told on Telegram: ' + ' '.join(note['text'].split())[:90])
    except Flop:
        out.append('(no Telegram notice within 45s - the owner\'s settings decide whether this kind goes there)')

    rows = admin.api('GET', '/api/v1/portfolios/' + portfolio_id(admin) + '/share-links')['body']
    rows = rows['items'] if isinstance(rows, dict) else rows
    mine = [l for l in rows if name in l['label']]
    out.append(f'the owner\'s Share links list it as "{mine[0]["label"]}"' if mine else '(the link is not in the Share links list)')
    for l in mine:
        admin.api('POST', f'/api/v1/share-links/{l["id"]}/revoke')
        admin.api('DELETE', f'/api/v1/share-links/{l["id"]}')


def row_menu(ui, who, item):
    """Opens the row menu of the account named `who` and picks `item`."""
    ui.press(f'Actions for {who}', 'button[aria-haspopup="menu"]', exact=True)
    ui.press(item, '[role="menuitem"]')


def flow_users(admin, out):
    """An administrator makes an account, changes its role, suspends it - and it cannot sign in -
    lets it back, and deletes it."""
    ui = admin
    name = f'Flow Person {STAMP}'
    addr = f'flow-person-{STAMP}@example.test'
    password = f'flow-person-password-{STAMP}'
    uid = None
    ui.go('/admin/account/users')
    ui.wait('the accounts', "!!document.querySelector('table')", 8)
    try:
        ui.fill('Email', addr, scope='form.panel')
        ui.fill('Display name', name, scope='form.panel')
        ui.choose('Role', 'Collaborator', scope='form.panel')
        ui.fill('Password', password, scope='form.panel')
        ui.press('Create the account', 'button[type="submit"]')
        ui.wait('the new row', f"[...document.querySelectorAll('tbody tr')].some(r => r.innerText.includes({json.dumps(addr)}))", 8)
        users = ui.api('GET', '/api/v1/users?size=100')['body']
        users = users['items'] if isinstance(users, dict) else users
        uid = next(u['id'] for u in users if u['email'] == addr)
        row = ui.js(f"[...document.querySelectorAll('tbody tr')].find(r => r.innerText.includes({json.dumps(addr)})).innerText")
        out.append('"Create the account" adds a row: ' + ' '.join(row.split())[:90])

        probe = UI(PORT + 1)
        try:
            probe.sign_in(addr, password)
            out.append(f'the new account signs in with the password it was given ({probe.path()})')
        finally:
            probe.close()

        row_menu(ui, name, 'Suspend')
        ui.fill('Reason', 'Flow: a suspension the test undoes')
        ui.press('Yes, suspend', 'button', exact=True)
        ui.wait('suspended', f"[...document.querySelectorAll('tbody tr')].some(r => r.innerText.includes({json.dumps(addr)}) && /Suspended/.test(r.innerText))", 8)
        probe = UI(PORT + 1)
        try:
            probe.go('/admin/login')
            probe.fill('Email', addr)
            probe.fill('Password', password)
            probe.press('Sign in', 'button[type="submit"]')
            said = probe.wait('a refusal', "(document.querySelector('[role=alert]') || {}).textContent", 8)
            if probe.js("location.pathname") != '/admin/login':
                raise Flop('a suspended account signed in')
            if 'suspended' not in said:
                raise Flop(f'with the right password, a suspended account is told "{said.strip()}"')
            out.append(f'suspended (with its reason in the list), the right password hears: "{said.strip()[:80]}"')
        finally:
            probe.close()

        row_menu(ui, name, 'Reactivate')
        answer_dialog(ui, 'Reactivate')
        ui.wait('active again', f"[...document.querySelectorAll('tbody tr')].some(r => r.innerText.includes({json.dumps(addr)}) && /Active/.test(r.innerText))", 8)
        probe = UI(PORT + 1)
        try:
            probe.sign_in(addr, password)
        finally:
            probe.close()
        out.append('"Reactivate" asks first, and the account signs in again')

        # Deleting is offered only for a suspended account: a pause first, then the end.
        row_menu(ui, name, 'Suspend')
        ui.press('Yes, suspend', 'button', exact=True)
        ui.wait('suspended again', f"[...document.querySelectorAll('tbody tr')].some(r => r.innerText.includes({json.dumps(addr)}) && /Suspended/.test(r.innerText))", 8)
        row_menu(ui, name, 'Delete this account')
        ui.fill('Type', addr)
        ui.press('Yes, delete', 'button', exact=True)
        ui.wait('the row gone', f"![...document.querySelectorAll('tbody tr')].some(r => r.innerText.includes({json.dumps(addr)}))", 8)
        out.append('"Delete this account" asks for the address typed out, and the row goes')
        uid = None
        audit = ui.api('GET', '/api/v1/audit?size=50')
        if audit['status'] == 200:
            entries = audit['body'].get('items', []) if isinstance(audit['body'], dict) else audit['body']
            kinds = [e.get('action') or e.get('kind') or e.get('summary') for e in entries[:12]]
            out.append('the audit trail has the steps: ' + ', '.join(str(k) for k in kinds[:6]))
        if ui.errors():
            raise Flop('console: ' + ' | '.join(ui.errors()[:3]))
    finally:
        if uid:
            drop_account(ui, uid)


def flow_notify_test(admin, out):
    """Every channel the owner has set up takes a test from the Notifications screen, and the test
    arrives where it should: the chat (the Telegram stub) and the inbox (the mail sink)."""
    ui = admin
    ui.go('/admin/notifications')
    ui.wait('the channels', "document.querySelectorAll('.ch__row').length > 0", 10)
    rows = ui.js("[...document.querySelectorAll('.ch__row')].map(r => ({ name: r.querySelector('b').textContent.trim(), test: !![...r.querySelectorAll('button')].find(b => /Send a test/.test(b.textContent)) }))")
    out.append('channels: ' + ', '.join(f'{r["name"]} ({"set up" if r["test"] else "not set up"})' for r in rows))
    tested = 0
    for r in rows:
        if not r['test']:
            continue
        t0 = time.time()
        before = set(glob.glob(os.path.join(BOX, '*.eml')))
        at = ui.js(f"""(() => {{ const row = [...document.querySelectorAll('.ch__row')].find(x => x.querySelector('b').textContent.trim() === {json.dumps(r['name'])});
          const b = [...row.querySelectorAll('button')].find(b => /Send a test/.test(b.textContent)); b.scrollIntoView({{block: 'center'}});
          const k = b.getBoundingClientRect(); return [k.left + k.width / 2, k.top + k.height / 2]; }})()""")
        ui.ch.click(at[0], at[1])
        said = ui.wait(f'the {r["name"]} answer', f"""(() => {{ const row = [...document.querySelectorAll('.ch__row')].find(x => x.querySelector('b').textContent.trim() === {json.dumps(r['name'])});
          const n = row.querySelector('.note'); return n && !/Sending/.test(row.innerText) && n.textContent.trim(); }})()""", 20)
        where = ''
        if r['name'] == 'Telegram':
            msg = telegram_since(t0, '', timeout=20)
            where = ' - the chat got: ' + ' '.join(msg['text'].split())[:60]
        elif r['name'] == 'Email':
            body, subject = wait_mail(before, '', '', timeout=30)
            where = f' - the inbox got "{subject}"'
        out.append(f'{r["name"]}: "{said}"{where}')
        tested += 1
    if not tested:
        raise Flop('no channel is set up to take a test')
    if ui.errors():
        raise Flop('console: ' + ' | '.join(ui.errors()[:3]))


def flow_jump(admin, out):
    """Ctrl K opens "Jump to", typing narrows the screens, Enter goes there, Escape closes it."""
    ui = admin
    ui.go('/admin')
    ui.ch.call('Input.dispatchKeyEvent', type='keyDown', key='k', code='KeyK', modifiers=2, windowsVirtualKeyCode=75)
    ui.ch.call('Input.dispatchKeyEvent', type='keyUp', key='k', code='KeyK', modifiers=2, windowsVirtualKeyCode=75)
    ui.wait('the jump box', "!!document.querySelector('.jump__input')", 4)
    if not ui.js("document.activeElement === document.querySelector('.jump__input')"):
        raise Flop('Ctrl K opened the box without putting the cursor in it')
    ui.ch.call('Input.insertText', text='share')
    time.sleep(0.4)
    hits = ui.js("[...document.querySelectorAll('.jump__box a')].map(a => a.textContent.trim().replace(/\\s+/g, ' '))")
    if not hits:
        raise Flop('typing "share" found no screen')
    ui.key('Enter')
    ui.wait('the screen', "location.pathname === '/admin/share-links'", 6)
    out.append(f'Ctrl K opens "Jump to" with the cursor in it; "share" finds {hits[:3]}; Enter goes to /admin/share-links')
    ui.ch.call('Input.dispatchKeyEvent', type='keyDown', key='k', code='KeyK', modifiers=2, windowsVirtualKeyCode=75)
    ui.ch.call('Input.dispatchKeyEvent', type='keyUp', key='k', code='KeyK', modifiers=2, windowsVirtualKeyCode=75)
    ui.wait('the jump box again', "!!document.querySelector('.jump__input')", 4)
    ui.key('Escape')
    ui.wait('the box closed', "!document.querySelector('.jump__input')", 4)
    out.append('Escape closes it')


def tag_row(ui, name):
    return ui.js(f"[...document.querySelectorAll('tbody tr')].some(r => (r.querySelector('.tx__name') || {{}}).textContent === {json.dumps(name)})")


def flow_taxonomy(admin, out):
    """Two tags made, one renamed, merged into the other, and the survivor deleted."""
    ui = admin
    first, second = f'Flow tag A {STAMP}', f'Flow tag B {STAMP}'
    renamed = f'Flow tag A2 {STAMP}'
    made = []
    ui.go('/admin/taxonomy?tab=tags')
    ui.wait('the tags', "!!document.querySelector('folio-taxonomy-table tbody tr')", 10)
    try:
        for name in (first, second):
            ui.press('Add a tag', 'button')
            ui.fill('Name', name, scope='folio-taxonomy-form')
            ui.press('Add', 'button[type="submit"]', scope='folio-taxonomy-form', exact=True)
            ui.wait(f'"{name}" in the list', f"[...document.querySelectorAll('.tx__name')].some(b => b.textContent === {json.dumps(name)})", 8)
            made.append(name)
        out.append('"Add a tag" adds two rows, each with its address made from its name')

        row_menu(ui, first, 'Edit')
        ui.wait('the edit form', "!!document.querySelector('folio-taxonomy-form')", 6)
        ui.fill('Name', renamed, scope='folio-taxonomy-form')
        ui.press('Save', 'button[type="submit"]', scope='folio-taxonomy-form', exact=True)
        ui.wait('renamed', f"[...document.querySelectorAll('.tx__name')].some(b => b.textContent === {json.dumps(renamed)})", 8)
        made[0] = renamed
        out.append('"Edit" renames one in place')

        row_menu(ui, renamed, 'Merge into another')
        ui.choose('Merge into', second)
        ui.press('Yes, merge into', 'button')
        ui.wait('merged', f"![...document.querySelectorAll('.tx__name')].some(b => b.textContent === {json.dumps(renamed)})", 8)
        made.remove(renamed)
        out.append(f'"Merge into another" folds it into "{second}" and it leaves the list')

        row_menu(ui, second, 'Delete')
        answer_dialog(ui, 'Delete')
        ui.wait('deleted', f"![...document.querySelectorAll('.tx__name')].some(b => b.textContent === {json.dumps(second)})", 8)
        made.remove(second)
        tags = ui.api('GET', '/api/v1/tags')['body']
        tags = tags['items'] if isinstance(tags, dict) else tags
        if any(t['name'] in (first, second, renamed) for t in tags):
            raise Flop('the API still holds a tag the screen removed')
        out.append('"Delete" asks first, and the API agrees nothing is left')
        if ui.errors():
            raise Flop('console: ' + ' | '.join(ui.errors()[:3]))
    finally:
        if made:
            tags = ui.api('GET', '/api/v1/tags')['body']
            tags = tags['items'] if isinstance(tags, dict) else tags
            for t in tags:
                if t['name'] in made:
                    ui.api('DELETE', f'/api/v1/tags/{t["id"]}')


def flow_page(admin, out):
    """An owner's page from nothing to the site and away again."""
    ui = admin
    title = f'Flow page {STAMP}'
    slug = f'flow-page-{STAMP}'
    page_id = None
    ui.go('/admin/pages/new')
    try:
        ui.fill('Title', title)
        ui.fill('Address', slug)
        ui.press('Create the page', 'button[type="submit"]')
        ui.wait('its editor', r"/^\/admin\/pages\/[0-9a-f-]{36}$/.test(location.pathname)", 10)
        page_id = ui.path().split('/')[-1]
        out.append('"Create the page" makes it and opens its editor')

        ui.press('Publish', 'button', exact=True)
        refusal = ui.wait('a refusal', "(document.querySelector('.note--bad') || {}).textContent", 8)
        out.append(f'an empty page is refused: "{refusal.strip()[:80]}"')

        ui.press('Add block', 'button')
        ui.js("document.querySelector('folio-block-editor textarea').focus()")
        ui.ch.call('Input.insertText', text='A page the flows tool wrote, published and taken away again.')
        time.sleep(0.3)
        ui.press('Save the content', 'button', exact=True)
        ui.wait('saved', "!document.body.innerText.includes('Unsaved changes to the content')", 8)
        ui.press('Publish', 'button', exact=True)
        ui.wait('published', "[...document.querySelectorAll('button')].some(b => b.textContent.trim() === 'Take down')", 8)
        out.append('with a block it publishes: ' + note_of(ui)[:60])

        visitor = UI(PORT + 3)
        try:
            visitor.go(f'/{slug}', 3.5)
            if visitor.js("!!document.querySelector('folio-not-found')"):
                raise Flop(f'published, /{slug} is the not-found page')
            if 'flows tool wrote' not in visitor.text('main'):
                raise Flop('the page does not show its block')
            out.append(f'a visitor reads it at /{slug}')
        finally:
            visitor.close()

        ui.press('Take down', 'button', exact=True)
        ui.wait('down', "[...document.querySelectorAll('button')].some(b => b.textContent.trim() === 'Publish')", 8)
        visitor = UI(PORT + 3)
        try:
            visitor.go(f'/{slug}', 3.5)
            if not visitor.js("!!document.querySelector('folio-not-found')"):
                raise Flop('taken down, the page still answers')
        finally:
            visitor.close()
        out.append('taken down, its address is the not-found page')

        ui.press('Delete', 'button', exact=True)
        answer_dialog(ui, 'Delete')
        ui.wait('the list', "location.pathname === '/admin/pages'", 8)
        if ui.api('GET', f'/api/v1/pages/{page_id}')['status'] != 404:
            raise Flop('deleted, the API still has it')
        out.append('"Delete" asks first and the page is gone')
        page_id = None
        if ui.errors():
            raise Flop('console: ' + ' | '.join(ui.errors()[:3]))
    finally:
        if page_id:
            ui.api('POST', f'/api/v1/pages/{page_id}/unpublish')
            ui.api('DELETE', f'/api/v1/pages/{page_id}')


def flow_media(admin, out):
    """A real photograph uploaded with its alt text, its sizes made, the alt text corrected, and
    the file deleted again."""
    import shutil, tempfile
    ui = admin
    name = f'flow-photo-{STAMP}.jpg'
    source = os.path.normpath(os.path.join(HERE, '..', '..', 'docs', 'design', 'img', 'harbour.jpg'))
    folder = tempfile.mkdtemp(prefix='folio-flow-')
    path = os.path.join(folder, name)
    shutil.copyfile(source, path)
    media_id = None
    try:
        ui.go('/admin/media')
        ui.wait('the library', "document.querySelectorAll('.tile').length > 0", 10)
        ui.upload('input[type="file"][multiple]', path)
        ui.wait('the file waiting for its alt text', "!!document.querySelector('.pending__thumb')", 6)
        ui.js("document.querySelector('.pending input.input').focus()")
        ui.ch.call('Input.insertText', text='A harbour at dusk, boats tied along a stone quay')
        time.sleep(0.3)
        ui.press('Upload 1', 'button')
        ui.wait('the tile', f"[...document.querySelectorAll('.tile__name')].some(b => b.textContent.includes({json.dumps(name[:-4])}))", 30)
        found = ui.api('GET', '/api/v1/media?size=100')
        items = found['body'].get('items', []) if isinstance(found['body'], dict) else found['body']
        mine = [m for m in items if (m.get('fileName') or m.get('title') or '').startswith(name[:-4]) or name[:-4] in str(m)]
        if mine:
            media_id = mine[0]['id']
        out.append(f'a photo goes up with its alt text and shows in the library ({"id " + media_id[:8] if media_id else "not found by the API"})')

        at = ui.js(f"""(() => {{ const t = [...document.querySelectorAll('.tile')].find(x => x.innerText.includes({json.dumps(name[:-4])}));
          t.scrollIntoView({{block: 'center'}}); const r = t.getBoundingClientRect(); return [r.left + r.width / 2, r.top + r.height / 2]; }})()""")
        ui.ch.click(at[0], at[1])
        ui.wait('its details', "!!document.querySelector('#detail-alt')", 6)
        size = ui.wait('the picture drawn', "(() => { const i = document.querySelector('.detail__media'); return i && i.complete && i.naturalWidth; })()", 10)
        ui.fill('Alt text', 'A harbour at dusk: fishing boats tied along a stone quay, lights coming on')
        ui.press('Save', 'button', scope='aside:has(#detail-alt)', exact=True)
        ui.wait('the alt text saved', "/saved/i.test(document.body.innerText) || [...document.querySelectorAll('aside button')].some(b => b.textContent.trim() === 'Save' && b.disabled)", 8)
        if media_id:
            stored = ui.api('GET', f'/api/v1/media/{media_id}')['body']
            if 'lights coming on' not in (stored.get('altText') or ''):
                raise Flop('the corrected alt text did not reach the API')
        out.append(f'its details draw it ({size}px wide) and the corrected alt text is saved')

        ui.press('Delete', 'button', scope='aside:has(#detail-alt)', exact=True)
        answer_dialog(ui, 'Delete it')
        ui.wait('the tile gone', f"![...document.querySelectorAll('.tile__name')].some(b => b.textContent.includes({json.dumps(name[:-4])}))", 8)
        if media_id and ui.api('GET', f'/api/v1/media/{media_id}')['status'] != 404:
            raise Flop('deleted, the API still has it')
        out.append('"Delete" asks first, and the file is gone')
        media_id = None
        if ui.errors():
            raise Flop('console: ' + ' | '.join(ui.errors()[:3]))
    finally:
        if media_id:
            ui.api('DELETE', f'/api/v1/media/{media_id}')
        shutil.rmtree(folder, ignore_errors=True)


FLOWS = {
    'sign-in': flow_sign_in,
    'forgotten-password': flow_forgotten_password,
    'two-factor': flow_two_factor,
    'passkey': flow_passkey,
    'new-device': flow_new_device,
    'piece': flow_piece,
    'share-link': flow_share_link,
    'reference': flow_reference,
    'cv-request': flow_cv_request,
    'users': flow_users,
    'notify-test': flow_notify_test,
    'jump': flow_jump,
    'taxonomy': flow_taxonomy,
    'page': flow_page,
    'media': flow_media,
}


def main():
    want = sys.argv[1:] or list(FLOWS)
    report = ['# The things a person does, end to end (verify)', '']
    failed = 0
    admin = owner()
    try:
        for name in want:
            out = []
            t = time.time()
            try:
                FLOWS[name](admin, out)
                status = 'ok'
            except Exception as e:  # noqa: BLE001 - a flow that breaks is the finding
                failed += 1
                status = 'FAILED: ' + (str(e) if isinstance(e, Flop) else traceback.format_exc(limit=2).strip().splitlines()[-1])
            report.append(f'## {name} - {status} ({time.time() - t:.0f}s)')
            report += [f'- {line}' for line in out] + ['']
            print(f'{name}: {status}', flush=True)
    finally:
        admin.close()
    report.append(f'{len(want)} flow(s), {failed} failed')
    io.open(os.path.join(HERE, 'audits', 'flows.md'), 'w', encoding='utf-8').write('\n'.join(report) + '\n')
    print('\n'.join(report))


if __name__ == '__main__':
    main()
