"""The address confirmation, walked in a browser (VERIFY only): Account & security asks for a link,
the local mail sink catches it, the link is opened, and the account says "Verified".
usage: py -3 email-flow.py

Needs folio-mail-sink on :2525 (mail lands in mailbox/). Asks for a link to the seed owner's own
address, so nothing moves and the other verify tools still sign in.
"""
import email, glob, os, re, sys, time
from email import policy
from cdp import Chrome
from sweep import login

HERE = os.path.dirname(os.path.abspath(__file__))
BOX = os.path.join(HERE, 'mailbox')
before = set(glob.glob(os.path.join(BOX, '*.eml')))

ch = Chrome(width=1280, height=900, port=9392)
try:
    print('login', login(ch))
    ch.navigate('http://localhost:4200/admin/account', 4)
    print('pick before:', ch.evaluate("document.querySelector('.pick')?.innerText"))
    at = ch.evaluate("""(() => { const b = [...document.querySelectorAll('button')].find(x => ['Send a confirmation link', 'Send it again'].includes(x.textContent.trim()));
        if (!b) return null; b.scrollIntoView({block: 'center'}); const r = b.getBoundingClientRect(); return [r.left + r.width / 2, r.top + r.height / 2]; })()""")
    if not at:
        print('no "Send a confirmation link" - the address is confirmed already'); sys.exit(0)
    ch.click(at[0], at[1]); time.sleep(2)
    print('note:', ch.evaluate("[...document.querySelectorAll('[role=status]')].map(x => x.textContent.trim()).filter(Boolean).join(' | ')"))

    new = []
    for _ in range(40):
        new = sorted(set(glob.glob(os.path.join(BOX, '*.eml'))) - before)
        if new: break
        time.sleep(2)
    if not new:
        print('no mail arrived'); sys.exit(1)
    msg = email.message_from_bytes(open(new[-1], 'rb').read(), policy=policy.default)
    print('mail to', msg['X-Sink-To'], '| subject:', msg['Subject'])
    text = msg.get_body(preferencelist=('plain',)).get_content()
    link = re.search(r'https?://\S+/confirm-email\?token=\S+', text).group(0)

    ch.navigate(link, 4)
    print('page:', ' '.join((ch.evaluate("document.querySelector('.gate__form')?.innerText") or '').split()))
    print('address bar:', ch.evaluate('location.pathname + location.search'))
    ch.navigate(link, 4)
    print('the same link again:', ' '.join((ch.evaluate("document.querySelector('.gate__form')?.innerText") or '').split()))

    ch.navigate('http://localhost:4200/admin/account', 4)
    print('pick after:', ch.evaluate("document.querySelector('.pick')?.innerText"))
finally:
    ch.close()
