"""The admin's Notifications screen used the way the owner uses it: every "Send a test" pressed, each
answer read back, the Telegram link asked for, and a screenshot of the channels after.

    python3 messages_screen.py out_dir [--port 9574] [--width 1280] [--theme light]
"""
import json, os, sys, time
from cdp import Chrome
import sweep

a = sys.argv[1:]
out = a[0]; os.makedirs(out, exist_ok=True)
port = int(a[a.index('--port') + 1]) if '--port' in a else 9574
width = int(a[a.index('--width') + 1]) if '--width' in a else 1280
theme = a[a.index('--theme') + 1] if '--theme' in a else 'light'

ch = Chrome(width=width, height=900, port=port)
try:
    ch.call('Browser.grantPermissions', origin='http://localhost:4200', permissions=['notifications'])
    print('login', sweep.login(ch))
    ch.set_width(width, 900, mobile=width < 768)
    ch.navigate('http://localhost:4200/admin/notifications', 4)
    ch.evaluate(f"(() => {{ if ('{theme}' === 'dark') document.documentElement.setAttribute('data-theme', 'dark'); return 1; }})()")
    rows = ch.evaluate("""[...document.querySelectorAll('.ch__row')].map(r => r.innerText.replace(/\\s+/g, ' ').trim())""")
    print('channels:', json.dumps(rows, ensure_ascii=False, indent=1))
    n = ch.evaluate("[...document.querySelectorAll('button')].filter(b => /Send a test/.test(b.textContent)).length")
    for i in range(n):
        ch.evaluate(f"[...document.querySelectorAll('button')].filter(b => /Send a test/.test(b.textContent))[{i}].click()")
        time.sleep(2.5)
        said = ch.evaluate("""[...document.querySelectorAll('[role=status], [role=alert], .ch__note, .ch__msg, .note--ok, .note--error, output')].map(e => e.innerText.trim()).filter(Boolean)""")
        print('test', i, json.dumps(said, ensure_ascii=False))
    setup = ch.evaluate("[...document.querySelectorAll('button')].filter(b => /Set it up/.test(b.textContent)).map(b => b.closest('.ch__row')?.innerText.split('\\n')[0])")
    print('set it up offered for', setup)
    ch.screenshot(os.path.join(out, f'notifications-{width}-{theme}.jpg'))
    errors = ch.evaluate("(window.__errors || []).length")
    print('done')
finally:
    ch.close()
