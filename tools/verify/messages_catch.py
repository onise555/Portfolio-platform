"""What the verify instance sent: the mail sink's .eml files and the Telegram/SMS stub's calls,
read back as plain records. Stdlib only.

    python3 messages_catch.py [--since 20261011-150000] [--html outdir]   # list, and save each email's HTML
"""
import email, glob, json, os, sys, urllib.parse
from email import policy

HERE = os.path.dirname(os.path.abspath(__file__))
MAIL = os.path.join(HERE, 'mailbox')
TG = os.path.join(HERE, 'telegram')


def stamp(path):
    return os.path.basename(path)[:15]


def mails(since=''):
    out = []
    for f in sorted(glob.glob(os.path.join(MAIL, '*.eml'))):
        if stamp(f) < since: continue
        m = email.message_from_bytes(open(f, 'rb').read(), policy=policy.default)
        rec = {'file': os.path.basename(f), 'subject': m['Subject'], 'to': m['To'], 'from': m['From'], 'text': None, 'html': None}
        for part in m.walk():
            if part.get_content_type() == 'text/plain' and rec['text'] is None: rec['text'] = part.get_content()
            if part.get_content_type() == 'text/html': rec['html'] = part.get_content()
        out.append(rec)
    return out


def calls(since=''):
    out = []
    for f in sorted(glob.glob(os.path.join(TG, '*.json'))):
        if stamp(f) < since: continue
        d = json.load(open(f, encoding='utf-8'))
        if d['method'] in ('getWebhookInfo', 'getMe', 'push'): continue
        body = d['body']
        if d['method'] == 'Messages.json' and 'raw' in body:
            body = {k: v[0] for k, v in urllib.parse.parse_qs(body['raw']).items()}
            d = {'method': 'sms', 'body': body}
        d['file'] = os.path.basename(f)
        out.append(d)
    return out


def latest():
    files = glob.glob(os.path.join(MAIL, '*.eml')) + glob.glob(os.path.join(TG, '*.json'))
    return max((stamp(f) for f in files), default='')


if __name__ == '__main__':
    a = sys.argv[1:]
    since = a[a.index('--since') + 1] if '--since' in a else ''
    outdir = a[a.index('--html') + 1] if '--html' in a else None
    for m in mails(since):
        print(f"== EMAIL {m['file']}  to {m['to']}  subject: {m['subject']}")
        print(m['text'])
        if outdir and m['html']:
            os.makedirs(outdir, exist_ok=True)
            open(os.path.join(outdir, m['file'].replace('.eml', '.html')), 'w', encoding='utf-8').write(m['html'])
    for c in calls(since):
        b = c['body'] if isinstance(c['body'], dict) else {'text': str(c['body'])}
        if c['method'] == 'sms':
            t = b.get('Body', '')
            print(f"== SMS {c['file']} to {b.get('To')} ({len(t)} chars)\n{t}")
        else:
            print(f"== TG {c['file']} {c['method']} chat {b.get('chat_id')}")
            print(b.get('text') or json.dumps(b, ensure_ascii=False))
            if b.get('reply_markup'): print('   markup:', json.dumps(b['reply_markup'], ensure_ascii=False))
