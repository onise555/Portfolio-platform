"""Makes the verify instance send each kind of message, the way the app does it: the public forms
and beacon as a visitor, the owner API as the owner. Throwaway records only.

    python3 messages_trigger.py feedback-note feedback-testimonial feedback-question cv share handoff visits
                                newdevice forgot confirm answer welcome emailchange
"""
import datetime, json, os, sys, time, uuid
from messages_api import Api, ApiError

SLUG = 'onise'
UA_ANDROID = 'Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/129.0.0.0 Mobile Safari/537.36'


def now(offset=0):
    return (datetime.datetime.now(datetime.timezone.utc) + datetime.timedelta(seconds=offset)).isoformat()


def owner():
    return Api().login()


def visitor(country='DE', referer='https://www.linkedin.com/feed/'):
    return Api(headers={'CF-IPCountry': country, 'Referer': referer})


def pid(api):
    return api.portfolio()['id']


def work(api, slug):
    items = api.get(f'/api/v1/public/portfolios/{SLUG}/work?size=50')
    items = items['items'] if isinstance(items, dict) else items
    return next(w for w in items if w['slug'] == slug)


def feedback(kind, body, name, email=None, context=None, rating=None, work_slug=None, face=None, country='DE',
             referer='https://www.linkedin.com/feed/'):
    o = owner()
    p = pid(o)
    v = visitor(country, referer)
    wid = work(v, work_slug)['id'] if work_slug else None
    fid = v.post(f'/api/v1/public/portfolios/{p}/feedback', {
        'workItemId': wid, 'kind': kind, 'authorName': name, 'authorEmail': email, 'authorContext': context,
        'rating': rating, 'body': body, 'consentsToPublication': kind == 'Testimonial',
        'formOpenedAt': now(-30), 'face': face})
    print('feedback', kind, fid)
    return fid


def run(what):
    if what == 'feedback-note':
        return feedback('PrivateNote', 'Your Unity jam game made our team laugh. Could you do a short talk for our studio in January?',
                        'Ana G.', 'ana.g@example.com', 'Studio lead', face=None)
    if what == 'feedback-testimonial':
        return feedback('Testimonial', 'Ten days from a whiteboard photo to something our sales team actually uses.',
                        'Dato A.', 'dato.a@example.com', 'Founder, Harbour Logistics', rating=5, work_slug='harbour')
    if what == 'feedback-question':
        return feedback('Question', 'How did you keep the game server and the web backend on one deploy?',
                        'Giorgi M.', 'giorgi.m@example.com', None, work_slug='lantern-run', country='GE',
                        referer='http://localhost:4200/work/lantern-run')
    if what == 'feedback-ka':
        return feedback('PrivateNote', 'მომეწონა სტორიბორდი. შეგვიძლია გაზაფხულზე სამი ფილმის სერიაზე ვისაუბროთ?',
                        'თამარ ბ.', 'tamar.b@example.com', 'არტ-დირექტორი')
    if what == 'cv':
        v = visitor('GB', 'https://www.google.com/')
        r = v.post(f'/api/v1/public/portfolios/{SLUG}/cv/request', {
            'email': 'lena.r@example.com', 'name': 'Lena R.', 'context': 'We are hiring a Unity gameplay programmer.',
            'formOpenedAt': now(-30)}, expect=[200, 202, 204])
        print('cv', r)
        return r
    if what == 'share':
        o = owner()
        p = pid(o)
        link = o.post(f'/api/v1/portfolios/{p}/share-links', {
            'label': 'Studio X - Unity gameplay programmer', 'expiresAt': now(7 * 86400), 'highlightedWorkItems': [],
            'introMessage': None, 'lens': 'None'})
        print('share link', json.dumps(link)[:300])
        token = link.get('token') or link.get('url', '').rstrip('/').split('/')[-1]
        v = visitor('NL', 'https://mail.google.com/')
        print('open', v.get(f'/api/v1/public/share/{token}') is not None)
        return link
    if what == 'handoff':
        v = visitor('US', 'https://www.google.com/')
        key = uuid.uuid4().hex
        c = v.post('/api/v1/assistant/conversations', {'portfolioSlug': SLUG, 'sessionKey': key})
        r = v.post(f"/api/v1/assistant/conversations/{c['id']}/handoff", {
            'sessionKey': key, 'message': 'Could we talk about a short film for our product launch in March?',
            'name': 'Mira K.', 'email': 'mira.k@example.com'})
        print('handoff', json.dumps(r)[:200])
        return r
    if what == 'visits':
        v = visitor('DE', 'https://www.linkedin.com/feed/')
        sid = uuid.uuid4().hex
        started = now(-9 * 60)
        pages = [{'path': '/', 'dwellMs': 60000, 'maxScroll': 80},
                 {'path': '/work/relay', 'dwellMs': 150000, 'maxScroll': 100},
                 {'path': '/work/signal-loss', 'dwellMs': 140000, 'maxScroll': 100},
                 {'path': '/work/lantern-run', 'dwellMs': 130000, 'maxScroll': 90}]
        events = [{'kind': 'WorkOpened', 'subject': 'relay'}, {'kind': 'WorkOpened', 'subject': 'signal-loss'},
                  {'kind': 'WorkOpened', 'subject': 'lantern-run'}, {'kind': 'CvDownloaded'}]
        v.post(f'/api/v1/public/portfolios/{SLUG}/visits', {
            'sessionId': sid, 'startedAt': started, 'device': 'Desktop', 'viewportWidth': 1440,
            'pages': pages, 'events': events}, expect=[204])
        print('visits', sid)
        return sid
    if what == 'newdevice':
        a = Api(headers={'User-Agent': 'Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Mobile/15E148 Safari/604.1',
                         'CF-IPCountry': 'GE', 'CF-IPCity': 'Tbilisi'}).login()
        print('signed in, device cookie', [c.name for c in a.jar])
        return a
    if what == 'forgot':
        a = Api()
        a.get('/api/v1/auth/me', expect=[200, 401, 404])
        a.post('/api/v1/auth/forgot-password', {'email': 'onise@example.com'}, expect=[200, 202, 204])
        print('forgot asked')
        return True
    if what == 'confirm':
        o = owner()
        r = o.post('/api/v1/users/me/email/confirmation', expect=[200, 202, 204])
        print('confirmation asked', r)
        return r
    if what == 'answer':
        fid = run('feedback-question')
        o = owner()
        r = o.post(f'/api/v1/feedback/{fid}/answer', {
            'body': 'Giorgi, yes - one deploy. The match server is a separate process behind the same reverse proxy, so the web backend never waits on a match.'},
            expect=[200, 202, 204])
        print('answered', r)
        return r
    if what == 'helper':
        # A throwaway account with no portfolio: the welcome, its first sign-in (new device, by
        # email, since it has no settings), an address change and the note to the old address.
        o = owner()
        tag = datetime.datetime.now().strftime('%H%M%S')
        email, pw = f'msg-helper-{tag}@example.com', 'a long throwaway passphrase 42'
        uid = o.post('/api/v1/users', {'email': email, 'displayName': 'Nino K.', 'password': pw, 'role': 'Collaborator'})
        print('helper', uid, email)
        h = Api(headers={'User-Agent': UA_ANDROID, 'CF-IPCountry': 'GE'}).login(email, pw)
        h.put('/api/v1/users/me/email', {'email': f'msg-helper-{tag}-new@example.com', 'password': pw}, expect=[204])
        open(os.path.join(os.path.dirname(__file__), 'mailbox', '.helper'), 'w').write(json.dumps({'id': uid, 'email': email, 'pw': pw, 'tag': tag}))
        return uid
    if what == 'helper-confirm':
        st = json.load(open(os.path.join(os.path.dirname(__file__), 'mailbox', '.helper')))
        import messages_catch, re
        mail = [m for m in messages_catch.mails() if m['to'] == f"msg-helper-{st['tag']}-new@example.com"][-1]
        token = re.search(r'token=([\w-]+)', mail['text']).group(1)
        h = Api().login(st['email'], st['pw'])
        h.post('/api/v1/auth/confirm-email', {'token': token}, expect=[200, 204])
        print('moved to the new address')
        return True
    if what == 'helper-delete':
        st = json.load(open(os.path.join(os.path.dirname(__file__), 'mailbox', '.helper')))
        owner().delete(f"/api/v1/users/{st['id']}", expect=[204, 404])
        print('helper erased')
        return True
    if what in ('locale-ka', 'locale-en'):
        o = owner()
        me = o.get('/api/v1/users/me')
        o.put('/api/v1/users/me/preferences', {'timeZone': me['timeZone'], 'locale': what[-2:], 'avatarId': None}, expect=[204])
        print('owner locale', what[-2:])
        return True
    if what in ('build', 'build-unsigned', 'build-green'):
        import hashlib, hmac
        wf = {'action': 'completed', 'workflow_run': {'name': 'verify', 'conclusion': 'success' if what == 'build-green' else 'failure',
               'html_url': 'https://github.com/onise/folio/actions/runs/11400420042'}}
        raw = json.dumps(wf).encode()
        sig = 'sha256=' + hmac.new(b'verify-ops-secret', raw, hashlib.sha256).hexdigest()
        headers = {'Content-Type': 'application/json'} | ({} if what == 'build-unsigned' else {'X-Hub-Signature-256': sig})
        r = Api().call('POST', '/api/v1/ops/build-failed', raw=raw, headers=headers, expect=[200, 202, 204, 401, 404])
        print(what, r)
        return r
    if what.startswith('tg:'):
        # A Telegram update, the way Telegram posts one, with the stub's secret: tg:start:<code>,
        # tg:press:<data>:<message_id>:<text file>, tg:reply:<prompt text file>:<words>, tg:say:<words>
        _, kind, *rest = what.split(':', 2)
        chat = int(os.environ.get('TG_CHAT', '424242'))
        if kind == 'start':
            update = {'update_id': 1, 'message': {'message_id': 1, 'date': 0, 'chat': {'id': chat, 'type': 'private'}, 'text': f'/start {rest[0] if rest else ""}'.strip()}}
        elif kind == 'press':
            data, mid, text = rest[0].split('|', 2)
            update = {'update_id': 2, 'callback_query': {'id': uuid.uuid4().hex[:10], 'from': {'id': chat}, 'chat_instance': 'x', 'data': data,
                      'message': {'message_id': int(mid), 'date': 0, 'chat': {'id': chat, 'type': 'private'}, 'text': text}}}
        elif kind == 'reply':
            prompt, words = rest[0].split('|', 1)
            update = {'update_id': 3, 'message': {'message_id': 9, 'date': 0, 'chat': {'id': chat, 'type': 'private'}, 'text': words,
                      'reply_to_message': {'message_id': 8, 'text': prompt}}}
        else:
            update = {'update_id': 4, 'message': {'message_id': 10, 'date': 0, 'chat': {'id': chat, 'type': 'private'}, 'text': rest[0]}}
        secret = os.environ.get('TG_SECRET', 'verify-webhook-secret')
        r = Api().call('POST', '/api/v1/telegram/webhook', update, headers={'X-Telegram-Bot-Api-Secret-Token': secret}, expect=[200, 401, 404])
        print(what[:60], r)
        return r
    raise SystemExit(f'unknown: {what}')


if __name__ == '__main__':
    for w in sys.argv[1:]:
        try:
            run(w)
        except ApiError as e:
            print(w, 'ERR', e.status, json.dumps(e.data, ensure_ascii=False)[:400])
