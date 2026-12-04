"""The admin's service worker, driven in Chromium: registered at /admin/ the way the notifications
screen registers it, a push delivered through DevTools (the decrypted JSON the server sends), and the
notification it shows read back - title, body, icon, badge, tag, lang and where a click goes.

    python3 messages_sw.py [--port 9572]
"""
import json, sys, time
from cdp import Chrome

APP = 'http://localhost:4200'
port = int(sys.argv[sys.argv.index('--port') + 1]) if '--port' in sys.argv else 9572

NOTICES = [
    {'title': 'New feedback', 'body': 'Tamar B. (Art director) · private note. Loved the storyboard for Signal Loss.',
     'url': f'{APP}/admin/feedback/7a1b'},
    {'title': 'New feedback', 'body': 'Dato A. · testimonial · ★★★★★. Ten days from a whiteboard photo.',
     'url': f'{APP}/admin/feedback/9c2d'},
    {'title': 'A build failed', 'body': 'The "verify" workflow failed.', 'url': 'https://github.com/onise/folio/actions/runs/42'},
    {'title': 'ვიზიტორი მაღალ ინტერესს იჩენს', 'body': 'მაღალი ინტერესი — DE, 8 min, 3 ქეისი', 'url': f'{APP}/admin/visits'},
]

ch = Chrome(width=1280, height=900, port=port)
try:
    ch.call('Browser.grantPermissions', origin=APP, permissions=['notifications'])
    ch.navigate(APP + '/admin/login', 3)
    reg = ch.evaluate("""(async () => {
      const r = await navigator.serviceWorker.register('/sw.js', { scope: '/admin/' });
      for (let i = 0; i < 40 && !r.active; i++) await new Promise(f => setTimeout(f, 250));
      return { scope: r.scope, active: !!r.active, permission: Notification.permission };
    })()""")
    print('registered', reg)
    ch.call('ServiceWorker.enable')
    time.sleep(1)
    # The registration id DevTools knows the worker by.
    regs = []
    deadline = time.time() + 10
    while time.time() < deadline and not regs:
        msg = json.loads(ch.ws.recv())
        if msg.get('method') == 'ServiceWorker.workerRegistrationUpdated':
            regs = [r for r in msg['params']['registrations'] if r['scopeURL'].endswith('/admin/') and not r['isDeleted']]
    rid = regs[0]['registrationId'] if regs else None
    print('registration id', rid)
    for n in NOTICES:
        ch.call('ServiceWorker.deliverPushMessage', origin=APP + '/', registrationId=rid, data=json.dumps(n, ensure_ascii=False))
        time.sleep(0.8)
    shown = ch.evaluate("""(async () => {
      const r = await navigator.serviceWorker.getRegistration('/admin/');
      const list = await r.getNotifications();
      return list.map(n => ({ title: n.title, body: n.body, icon: n.icon, badge: n.badge, tag: n.tag, lang: n.lang, renotify: n.renotify, url: n.data && n.data.url }));
    })()""")
    for s in shown: print(json.dumps(s, ensure_ascii=False))
    print(len(shown), 'notifications showing for', len(NOTICES), 'pushes')
    for img in ('/sw-icon.png', '/sw-badge.png'):
        print(img, ch.evaluate(f"fetch('{img}').then(r => r.status + ' ' + r.headers.get('content-type'))"))
    ch.evaluate("navigator.serviceWorker.getRegistration('/admin/').then(r => r && r.unregister())")
finally:
    ch.close()
