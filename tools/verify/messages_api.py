"""The verify API as the owner (or anonymous), for the messages area's scripts: a cookie jar, the
XSRF echo the browser does, and JSON in and out. Stdlib only.

    from messages_api import Api
    api = Api(); api.login()
    api.get('/api/v1/portfolios/...')
"""
import http.cookiejar, json, os, urllib.error, urllib.request

API = os.environ.get('FOLIO_API', 'http://localhost:5133')
EMAIL = os.environ.get('FOLIO_SEED_EMAIL', 'onise@example.com')
PASSWORD = os.environ.get('FOLIO_SEED_PASSWORD', 'correct horse battery staple')


class ApiError(Exception):
    def __init__(self, status, data):
        super().__init__(f'{status} {data}')
        self.status, self.data = status, data


class Api:
    def __init__(self, base=API, headers=None):
        self.base = base
        self.jar = http.cookiejar.CookieJar()
        self.opener = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(self.jar))
        self.headers = headers or {}

    def cookie(self, name):
        return next((c.value for c in self.jar if c.name == name), None)

    def call(self, method, path, body=None, headers=None, raw=None, expect=None):
        h = {'Accept': 'application/json', **self.headers, **(headers or {})}
        xsrf = self.cookie('XSRF-TOKEN')
        if xsrf: h['X-XSRF-TOKEN'] = xsrf
        data = raw
        if body is not None:
            data = json.dumps(body).encode()
            h['Content-Type'] = 'application/json'
        req = urllib.request.Request(self.base + path, data=data, method=method, headers=h)
        try:
            with self.opener.open(req, timeout=60) as r:
                status, text = r.status, r.read().decode('utf-8', 'replace')
        except urllib.error.HTTPError as e:
            status, text = e.code, e.read().decode('utf-8', 'replace')
        try:
            out = json.loads(text) if text else None
        except ValueError:
            out = text
        ok = status in expect if expect else 200 <= status < 300
        if not ok: raise ApiError(status, out)
        return out

    def get(self, path, **k): return self.call('GET', path, **k)
    def post(self, path, body=None, **k): return self.call('POST', path, body, **k)
    def put(self, path, body=None, **k): return self.call('PUT', path, body, **k)
    def delete(self, path, **k): return self.call('DELETE', path, **k)

    def login(self, email=EMAIL, password=PASSWORD):
        self.get('/api/v1/auth/me', expect=[200, 401, 404])  # the antiforgery cookie
        self.post('/api/v1/auth/login', {'email': email, 'password': password, 'rememberMe': False})
        return self

    def portfolio(self, slug='onise'):
        mine = self.get('/api/v1/portfolios')
        items = mine['items'] if isinstance(mine, dict) and 'items' in mine else mine
        return next(p for p in items if p.get('slug') == slug)
