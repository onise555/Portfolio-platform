"""A minimal Chrome DevTools Protocol client over a hand-rolled WebSocket (standard library only),
so the sweep can drive the installed Chrome headless without any package to install."""
import base64, json, os, socket, struct, subprocess, tempfile, time, urllib.request

def _find_chrome():
    """FOLIO_CHROME if set, else the first browser that exists: the owner's Chrome on Windows, then
    the usual Linux places (a cloud container keeps Playwright's Chromium under /opt/pw-browsers)."""
    named = os.environ.get('FOLIO_CHROME')
    if named:
        return named
    for path in (r'C:\Program Files\Google\Chrome\Application\chrome.exe',
                 '/opt/pw-browsers/chromium', '/usr/bin/google-chrome', '/usr/bin/chromium',
                 '/usr/bin/chromium-browser'):
        if os.path.exists(path):
            return path
    return r'C:\Program Files\Google\Chrome\Application\chrome.exe'


CHROME = _find_chrome()
# Chromium refuses to start its sandbox as root, which is how a container runs it.
_ROOT_FLAGS = ['--no-sandbox'] if os.name != 'nt' and hasattr(os, 'geteuid') and os.geteuid() == 0 else []
# The production rehearsal's certificate is its own (rehearsal.mjs): accepted for that address only.
if os.environ.get('FOLIO_APP', '').startswith('https://127.0.0.1'):
    _ROOT_FLAGS = _ROOT_FLAGS + ['--ignore-certificate-errors']


class WebSocket:
    def __init__(self, url):
        host, port, path = self._parse(url)
        self.sock = socket.create_connection((host, port), timeout=120)
        key = base64.b64encode(os.urandom(16)).decode()
        req = (f'GET {path} HTTP/1.1\r\nHost: {host}:{port}\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n'
               f'Sec-WebSocket-Key: {key}\r\nSec-WebSocket-Version: 13\r\n\r\n')
        self.sock.sendall(req.encode())
        resp = b''
        while b'\r\n\r\n' not in resp:
            resp += self.sock.recv(4096)
        if b' 101 ' not in resp.split(b'\r\n')[0]:
            raise RuntimeError('websocket handshake failed: ' + resp[:200].decode(errors='replace'))
        self.buf = b''

    @staticmethod
    def _parse(url):
        rest = url.split('://', 1)[1]
        hostport, path = rest.split('/', 1)
        host, port = hostport.split(':')
        return host, int(port), '/' + path

    def _read(self, n):
        while len(self.buf) < n:
            chunk = self.sock.recv(65536)
            if not chunk:
                raise ConnectionError('socket closed')
            self.buf += chunk
        out, self.buf = self.buf[:n], self.buf[n:]
        return out

    def send(self, text):
        data = text.encode()
        head = bytearray([0x81])
        n = len(data)
        if n < 126:
            head.append(0x80 | n)
        elif n < 65536:
            head.append(0x80 | 126); head += struct.pack('>H', n)
        else:
            head.append(0x80 | 127); head += struct.pack('>Q', n)
        mask = os.urandom(4)
        head += mask
        masked = bytes(b ^ mask[i % 4] for i, b in enumerate(data))
        self.sock.sendall(bytes(head) + masked)

    def recv(self):
        message = b''
        while True:
            b1, b2 = self._read(2)
            fin, opcode = b1 & 0x80, b1 & 0x0F
            n = b2 & 0x7F
            if n == 126:
                n = struct.unpack('>H', self._read(2))[0]
            elif n == 127:
                n = struct.unpack('>Q', self._read(8))[0]
            payload = self._read(n)
            if opcode == 0x9:  # ping -> pong
                self.sock.sendall(bytes([0x8A, 0x80]) + os.urandom(4))
                continue
            if opcode == 0x8:
                raise ConnectionError('closed by peer')
            message += payload
            if fin:
                return message.decode()


def _wait_free(port, wait=20.0):
    """Until nothing holds the port on 127.0.0.1. A Chrome closed a moment ago can still hold it,
    and a Chrome that finds it taken listens on [::1] instead, where nothing here looks: a flow
    then failed with "chrome did not start" while its Chrome sat there, started."""
    end = time.time() + wait
    while True:
        probe = socket.socket()
        try:
            probe.bind(('127.0.0.1', port))
            return
        except OSError:
            if time.time() > end:
                raise RuntimeError(f'127.0.0.1:{port} is still taken after {wait:.0f}s - a Chrome left running?')
            time.sleep(0.25)
        finally:
            probe.close()


class Chrome:
    """One headless Chrome with one page tab; `evaluate` runs JS and returns the value."""

    def __init__(self, port=9333, width=1280, height=900, profile=None):
        self.port = port
        self.profile = profile or tempfile.mkdtemp(prefix='folio-sweep-')
        _wait_free(port)
        self.proc = subprocess.Popen([CHROME, *_ROOT_FLAGS, '--headless=new', '--disable-gpu', '--no-first-run', '--hide-scrollbars',
                                      f'--remote-debugging-port={port}', f'--user-data-dir={self.profile}',
                                      f'--window-size={width},{height}', 'about:blank'],
                                     stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        for _ in range(120):
            try:
                targets = json.load(urllib.request.urlopen(f'http://127.0.0.1:{port}/json/list', timeout=5))
                page = next(t for t in targets if t['type'] == 'page')
                break
            except Exception:
                time.sleep(0.5)
        else:
            # Not left running: it would hold the port, and the next Chrome on it would fail too.
            self.proc.kill()
            raise RuntimeError(f'chrome did not start (nothing answered on 127.0.0.1:{port})')
        self.ws = WebSocket(page['webSocketDebuggerUrl'])
        self.id = 0
        self.call('Page.enable')
        self.call('Runtime.enable')

    def call(self, method, **params):
        self.id += 1
        self.ws.send(json.dumps({'id': self.id, 'method': method, 'params': params}))
        while True:
            msg = json.loads(self.ws.recv())
            if msg.get('id') == self.id:
                if 'error' in msg:
                    raise RuntimeError(f'{method}: {msg["error"]}')
                return msg.get('result', {})

    def evaluate(self, expression, timeout=120):
        self.ws.sock.settimeout(timeout)
        r = self.call('Runtime.evaluate', expression=expression, awaitPromise=True, returnByValue=True)
        if 'exceptionDetails' in r:
            ex = r['exceptionDetails']
            raise RuntimeError('JS: ' + str(ex.get('exception', {}).get('description', ex.get('text'))))
        return r.get('result', {}).get('value')

    def navigate(self, url, settle=2.5):
        self.call('Page.navigate', url=url)
        time.sleep(settle)

    def set_width(self, width, height=900, mobile=False):
        self.call('Emulation.setDeviceMetricsOverride', width=width, height=height, deviceScaleFactor=1, mobile=mobile)
        time.sleep(0.4)

    def screenshot(self, path, full=True):
        if full:
            h = self.evaluate('Math.min(document.documentElement.scrollHeight, 12000)')
            w = self.evaluate('innerWidth')
            self.call('Emulation.setDeviceMetricsOverride', width=int(w), height=int(h), deviceScaleFactor=1, mobile=False)
            time.sleep(0.4)
        data = self.call('Page.captureScreenshot', format='jpeg', quality=82)['data']
        with open(path, 'wb') as f:
            f.write(base64.b64decode(data))

    def click(self, x, y):
        for t in ('mousePressed', 'mouseReleased'):
            self.call('Input.dispatchMouseEvent', type=t, x=x, y=y, button='left', clickCount=1)

    def close(self):
        try:
            self.call('Browser.close')
        except Exception:
            pass
        try:
            self.proc.wait(timeout=3)
        except Exception:
            # Chrome 155 on Windows outlives Browser.close and a TerminateProcess on its first
            # process by over a minute, holding its port all that time; the tree goes at once.
            if os.name == 'nt':
                subprocess.run(['taskkill', '/PID', str(self.proc.pid), '/T', '/F'], capture_output=True)
            else:
                self.proc.kill()
            try:
                # The next Chrome on this port must not find this one still holding it.
                self.proc.wait(timeout=10)
            except Exception:
                pass
