"""Signed-out auth screens in their states: the code step, the recovery step, a refused password,
the card turned to "Forgot", plus /reset-password and /admin/forgot. Dev mode exposes ng.getComponent."""
import os, sys, time
from PIL import Image
from cdp import Chrome
APP = 'http://localhost:4200'
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, 'shots', 'live')
os.makedirs(OUT, exist_ok=True)
STATES = {
  'code': "c.form.controls.email.setValue('onise@example.com'); c.form.controls.password.setValue('x'); c.askForCode(true); c.form.controls.code.setValue('482');",
  'recovery': "c.form.controls.email.setValue('onise@example.com'); c.form.controls.password.setValue('x'); c.useRecovery(true);",
  'refused': "c.form.controls.email.setValue('onise@example.com'); c.form.controls.password.setValue('wrong'); c.misses.set(2); c.refused.set(true); c.problem.set('That email and password do not match.');",
  'forgot': "c.form.controls.email.setValue('onise@example.com'); c.forgot.set(true);",
}
ch = Chrome(width=1280, height=900, port=9338)
try:
    for arg in sys.argv[1:]:
        state, width, theme = arg.split(':')
        width = int(width)
        ch.set_width(width, 900 if width > 600 else 844, mobile=width < 768)
        route = '/admin/login'
        if state == 'reset': route = '/reset-password?token=abc'
        if state == 'forgotpage': route = '/admin/forgot'
        ch.navigate(APP + route, 3)
        if state in STATES:
            js = "(() => { const el = document.querySelector('folio-admin-login'); const c = ng.getComponent(el); " + STATES[state] + " ng.applyChanges(el); return 'ok'; })()"
            print(state, ch.evaluate(js))
            time.sleep(1.0)
        ch.evaluate(f"document.documentElement.dataset.theme = '{theme}'; 'ok'")
        time.sleep(0.8)
        p = os.path.join(OUT, f'auth-{state}-{width}-{theme}.png')
        ch.screenshot(p, full=False)
        im = Image.open(p).convert('RGB')
        if im.width > 1000: im = im.resize((1000, round(im.height * 1000 / im.width)), Image.LANCZOS)
        im.save(p[:-4] + '.jpg', quality=82)
        print(arg, 'scrollWidth', ch.evaluate('document.documentElement.scrollWidth'))
finally:
    ch.close()
