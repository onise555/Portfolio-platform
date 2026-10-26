"""A small vocabulary for driving the app the way a person does, on top of cdp.Chrome: find a
control by its words, fill a field by its label, press, wait for something to be true, and ask the
API what is stored - from inside the page, so the session cookie and the XSRF token go with it.

Used by flows.py. Every helper raises Flop with a sentence when the page does not do what a
person would expect, so a flow reads as the steps it takes.
"""
import base64, hashlib, hmac, json, os, struct, time
from cdp import Chrome

# The site the flows drive: the dev server, or FOLIO_APP - the production rehearsal at
# https://127.0.0.1:8444 (rehearsal.mjs) is driven by the same flows.
APP = os.environ.get('FOLIO_APP', 'http://localhost:4200').rstrip('/')


class Flop(Exception):
    pass


HARNESS = r"""
window.__errs = [];
const __keep = (kind, msg) => window.__errs.push(kind + ': ' + String(msg).slice(0, 240));
const __ce = console.error.bind(console);
console.error = (...a) => { __keep('console', a.map(x => x && x.message ? x.message : x).join(' ')); __ce(...a); };
window.addEventListener('error', e => __keep('error', e.message));
window.addEventListener('unhandledrejection', e => __keep('rejection', e.reason && e.reason.message ? e.reason.message : e.reason));
document.addEventListener('securitypolicyviolation', e => __keep('csp', e.effectiveDirective + ' refused ' + (e.blockedURI || 'inline')));
window.print = () => { window.__printed = (window.__printed || 0) + 1; };
window.__api = async (method, path, body) => {
  const xsrf = (document.cookie.match(/(?:^|; )XSRF-TOKEN=([^;]*)/) || [])[1];
  const r = await fetch(path, { method, credentials: 'include', headers: Object.assign({ 'Content-Type': 'application/json' }, xsrf ? { 'X-XSRF-TOKEN': decodeURIComponent(xsrf) } : {}), body: body === undefined ? undefined : JSON.stringify(body) });
  const text = await r.text();
  let json = null; try { json = text ? JSON.parse(text) : null; } catch { json = text; }
  return { status: r.status, body: json };
};
"""

# Find a visible element whose own words match, inside an optional scope.
FIND = r"""((sel, text, scope, exact) => {
  const root = scope ? document.querySelector(scope) : document;
  if (!root) return null;
  const norm = s => (s || '').replace(/\s+/g, ' ').trim();
  const words = el => norm(el.getAttribute('aria-label') || el.innerText || el.value || el.getAttribute('title') || '');
  const all = [...root.querySelectorAll(sel)].filter(el => { const r = el.getBoundingClientRect(); return r.width > 1 && r.height > 1 && getComputedStyle(el).visibility !== 'hidden'; });
  const hit = all.find(el => exact ? words(el) === text : words(el).toLowerCase().includes(text.toLowerCase()));
  if (!hit) return null;
  hit.scrollIntoView({ block: 'center' });
  const b = hit.getBoundingClientRect();
  return { x: b.left + b.width / 2, y: b.top + b.height / 2, disabled: !!hit.disabled || hit.getAttribute('aria-disabled') === 'true', words: words(hit) };
})"""

# The input a label names: by the label's text, then its control.
FIELD = r"""((label, scope) => {
  const root = scope ? document.querySelector(scope) : document;
  const norm = s => (s || '').replace(/\s+/g, ' ').trim().toLowerCase();
  const want = label.toLowerCase();
  // Only what a person can see: a form kept on the page under a closed tab does not count.
  const seen = el => { const r = el.getBoundingClientRect(); return r.width > 0 && r.height > 0; };
  for (const l of root.querySelectorAll('label, .field')) {
    if (!seen(l)) continue;
    const lab = l.querySelector('.field__label, legend') || l;
    const own = norm([...lab.childNodes].filter(n => n.nodeType === 3 || (n.nodeType === 1 && n.tagName !== 'EM')).map(n => n.textContent).join(' '));
    if (!own.startsWith(want)) continue;
    const input = l.querySelector('input:not([type="hidden"]), textarea, select') || (l.htmlFor && document.getElementById(l.htmlFor));
    if (input) { input.setAttribute('data-ui-field', '1'); return true; }
  }
  const aria = [...root.querySelectorAll(`[aria-label="${label}"], [placeholder="${label}"]`)].find(seen);
  if (aria) { aria.setAttribute('data-ui-field', '1'); return true; }
  return false;
})"""


class UI:
    def __init__(self, port, width=1280, mobile=False):
        self.ch = Chrome(width=width, height=900, port=port)
        self.ch.set_width(width, 900, mobile=mobile)
        self.ch.call('Page.addScriptToEvaluateOnNewDocument', source=HARNESS)
        self.ch.call('Browser.grantPermissions', permissions=['clipboardReadWrite', 'clipboardSanitizedWrite'], origin=APP)
        self.log = []

    def close(self):
        self.ch.close()

    # --- the page --------------------------------------------------------------------------------

    def go(self, path, settle=2.5):
        self.ch.navigate(APP + path if path.startswith('/') else path, settle)
        self.idle()

    def idle(self, rounds=12):
        for _ in range(rounds):
            if not self.js("!!document.querySelector('[aria-busy=\"true\"], .skeleton')"):
                return
            time.sleep(0.35)

    def js(self, expr):
        return self.ch.evaluate(expr)

    def path(self):
        return self.js('location.pathname + location.search')

    def text(self, scope='body'):
        return self.js(f"(document.querySelector({json.dumps(scope)}) || {{}}).innerText || ''")

    def errors(self):
        return self.js('window.__errs || []')

    def wait(self, what, check, timeout=8.0):
        end = time.time() + timeout
        while time.time() < end:
            v = self.js(check)
            if v:
                return v
            time.sleep(0.3)
        raise Flop(f'waited {timeout:.0f}s for {what}')

    def wait_text(self, text, scope='body', timeout=8.0):
        return self.wait(f'"{text}" on the page', f"((document.querySelector({json.dumps(scope)}) || {{}}).innerText || '').includes({json.dumps(text)})", timeout)

    # --- pressing and typing -----------------------------------------------------------------------

    def find(self, text, sel='button, a, [role="button"], [role="tab"], [role="switch"], [role="menuitem"], summary, label', scope=None, exact=False):
        return self.js(f'{FIND}({json.dumps(sel)}, {json.dumps(text)}, {json.dumps(scope)}, {json.dumps(exact)})')

    def press(self, text, sel='button, a, [role="button"], [role="tab"], [role="switch"], [role="menuitem"], summary, label', scope=None, exact=False, settle=0.8):
        at = self.find(text, sel, scope, exact)
        if not at:
            raise Flop(f'no "{text}" to press' + (f' in {scope}' if scope else ''))
        if at['disabled']:
            raise Flop(f'"{text}" is there but disabled')
        self.ch.click(at['x'], at['y'])
        time.sleep(settle)
        self.idle()
        return at['words']

    def has(self, text, sel='button, a, [role="button"]', scope=None, exact=False):
        return self.find(text, sel, scope, exact) is not None

    def fill(self, label, value, scope=None):
        if not self.js(f'{FIELD}({json.dumps(label)}, {json.dumps(scope)})'):
            raise Flop(f'no field labelled "{label}"')
        self.js("""(() => { const el = document.querySelector('[data-ui-field="1"]'); el.removeAttribute('data-ui-field');
          el.scrollIntoView({ block: 'center' }); el.focus(); return true; })()""")
        # Select what is there and type over it, the way a person replaces a value.
        self.ch.call('Input.dispatchKeyEvent', type='keyDown', key='a', code='KeyA', modifiers=2, windowsVirtualKeyCode=65)
        self.ch.call('Input.dispatchKeyEvent', type='keyUp', key='a', code='KeyA', modifiers=2, windowsVirtualKeyCode=65)
        self.key('Delete')
        if value:
            self.ch.call('Input.insertText', text=value)
        time.sleep(0.2)

    def choose(self, label, option_text, scope=None):
        if not self.js(f'{FIELD}({json.dumps(label)}, {json.dumps(scope)})'):
            raise Flop(f'no select labelled "{label}"')
        ok = self.js(f"""(() => {{ const el = document.querySelector('[data-ui-field="1"]'); el.removeAttribute('data-ui-field');
          const o = [...el.options].find(o => o.textContent.trim().toLowerCase().includes({json.dumps(option_text.lower())}));
          if (!o) return false; el.value = o.value; el.dispatchEvent(new Event('change', {{ bubbles: true }})); el.dispatchEvent(new Event('input', {{ bubbles: true }})); return true; }})()""")
        if not ok:
            raise Flop(f'"{label}" has no option "{option_text}"')
        time.sleep(0.3)

    def key(self, name):
        codes = {'Enter': 13, 'Escape': 27, 'Delete': 46, 'Tab': 9, 'Backspace': 8}
        for t in ('keyDown', 'keyUp'):
            self.ch.call('Input.dispatchKeyEvent', type=t, key=name, code=name, windowsVirtualKeyCode=codes.get(name, 0))

    def upload(self, selector, path):
        doc = self.ch.call('DOM.getDocument', depth=1)
        node = self.ch.call('DOM.querySelector', nodeId=doc['root']['nodeId'], selector=selector)
        if not node.get('nodeId'):
            raise Flop(f'no file input {selector}')
        self.ch.call('DOM.setFileInputFiles', nodeId=node['nodeId'], files=[path])
        time.sleep(1.0)

    # --- the API, as this browser ------------------------------------------------------------------

    def api(self, method, path, body=None):
        arg = 'undefined' if body is None else json.dumps(body)
        return self.js(f'window.__api({json.dumps(method)}, {json.dumps(path)}, {arg})')

    def wait_sign_in_form(self, timeout=30):
        """The sign-in form itself, not a fixed settle: a busy machine or a page compiled for the first
        time takes longer than one, and a flow that pressed into an empty page failed for no fault of the app."""
        self.wait('the sign-in form', "!!document.querySelector('input[type=\"email\"]') && !!document.querySelector('input[type=\"password\"]')", timeout)

    def sign_in(self, email, password, code=None):
        self.go('/admin/login')
        self.wait_sign_in_form()
        self.fill('Email', email)
        self.fill('Password', password)
        self.press('Sign in', 'button[type="submit"]')
        if code:
            self.wait('the code step', "!!document.querySelector('input[autocomplete=\"one-time-code\"]')")
            self.js("document.querySelector('input[autocomplete=\"one-time-code\"]').focus()")
            self.ch.call('Input.insertText', text=code)
            self.press('Sign in', 'button[type="submit"]')
        self.wait('the admin', "location.pathname.startsWith('/admin') && !location.pathname.startsWith('/admin/login')", 10)


def totp(secret_b32, at=None, step=30, digits=6):
    """The six digits an authenticator app shows for this secret now (RFC 6238, SHA-1)."""
    key = base64.b32decode(secret_b32.replace(' ', '').upper() + '=' * (-len(secret_b32.replace(' ', '')) % 8))
    counter = int((at or time.time()) // step)
    mac = hmac.new(key, struct.pack('>Q', counter), hashlib.sha1).digest()
    o = mac[-1] & 0x0F
    n = (struct.unpack('>I', mac[o:o + 4])[0] & 0x7FFFFFFF) % (10 ** digits)
    return str(n).zfill(digits)
