"""Every route in the API's OpenAPI document, called the way a client could call it - anonymous,
as the instance's administrator (the seed owner), as a throwaway Owner on a throwaway portfolio,
as a Collaborator on that portfolio, and as a stranger to it - with a valid body where one can be
built, then with the bodies a careless or hostile client sends (unknown members, not JSON, the
wrong shape, nulls in lists, ids that do not exist, ids that are not ids).

What it holds every answer to:
- nothing answers 5xx (or hangs);
- every refusal carries a `code` the published catalogue (/api/v1/errors) lists, and the status
  that code's suffix promises;
- every refusal's `detail` is one sentence: present, ending in a full stop, no exclamation mark,
  no unfilled {placeholder}, no framework or exception text;
- an anonymous caller is refused on every route that is not public, with auth.required;
- a stranger (the administrator, on a portfolio somebody else owns) is refused on every
  portfolio-scoped route;
- a Collaborator succeeds only where docs/ROLES.md lets them.

VERIFY ONLY (localhost:5133). Destructive calls run on a throwaway portfolio owned by a throwaway
account, both made here and removed at the end; the seed portfolio `onise` is only read. Passwords
are generated and kept in audits/api-sweep-accounts.json, never printed.

usage: python3 api-sweep.py [--only text] [--keep]   -> audits/api-sweep.md, audits/api-sweep.json
"""
import base64, hashlib, hmac, http.client, json, os, re, secrets, struct, sys, time, uuid, zlib
from datetime import datetime, timedelta, timezone

HOST, PORT = 'localhost', 5133
HERE = os.path.dirname(os.path.abspath(__file__))
AUDITS = os.path.join(HERE, 'audits')
ACCOUNTS = os.path.join(AUDITS, 'api-sweep-accounts.json')
SEED_EMAIL, SEED_PASSWORD = 'onise@example.com', 'correct horse battery staple'
ONLY = sys.argv[sys.argv.index('--only') + 1] if '--only' in sys.argv else None
KEEP = '--keep' in sys.argv

NOW = datetime.now(timezone.utc)
FUTURE = (NOW + timedelta(days=30)).strftime('%Y-%m-%dT%H:%M:%SZ')
SOON = (NOW + timedelta(days=2)).strftime('%Y-%m-%dT%H:%M:%SZ')
GHOST = '00000000-0000-4000-8000-00000000dead'
CV_ADDRESS = f'api-sweep.visitor-{secrets.token_hex(3)}@example.com'

CALLS = []          # every call made, as a record
FINDINGS = []       # what broke a rule


# ---------------------------------------------------------------------------------------------
# The wire

class Resp:
    def __init__(self, status, headers, text, ms):
        self.status, self.headers, self.text, self.ms = status, headers, text, ms
        self.data = None
        if text:
            try:
                self.data = json.loads(text)
            except ValueError:
                pass

    @property
    def code(self):
        return self.data.get('code') if isinstance(self.data, dict) else None

    @property
    def detail(self):
        return self.data.get('detail') if isinstance(self.data, dict) else None


class Client:
    def __init__(self, label):
        self.label, self.jar = label, {}

    def call(self, method, path, body=None, *, raw=None, ctype='application/json', headers=None, timeout=30):
        h = {'Accept': 'application/json'}
        if self.jar:
            h['Cookie'] = '; '.join(f'{k}={v}' for k, v in self.jar.items())
        if 'XSRF-TOKEN' in self.jar:
            h['X-XSRF-TOKEN'] = self.jar['XSRF-TOKEN']
        data = None
        if raw is not None:
            data = raw if isinstance(raw, bytes) else raw.encode()
            h['Content-Type'] = ctype
        elif body is not None:
            data = json.dumps(body).encode()
            h['Content-Type'] = 'application/json'
        if headers:
            h.update(headers)
        t0 = time.time()
        conn = http.client.HTTPConnection(HOST, PORT, timeout=timeout)
        try:
            conn.request(method, path, body=data, headers=h)
            r = conn.getresponse()
            hdrs = {}
            for k, v in r.getheaders():
                if k.lower() == 'set-cookie':
                    self._remember(v)
                hdrs[k.lower()] = v
            if 'text/event-stream' in hdrs.get('content-type', ''):
                text = ''          # a stream: its status and headers are the answer
            else:
                text = r.read().decode('utf-8', 'replace')
            return Resp(r.status, hdrs, text, int((time.time() - t0) * 1000))
        except Exception as e:  # a hang or a dropped connection is a finding, not a crash
            return Resp(0, {}, json.dumps({'error': f'{type(e).__name__}: {e}'}), int((time.time() - t0) * 1000))
        finally:
            conn.close()

    def _remember(self, line):
        pair = line.split(';')[0]
        name, _, value = pair.partition('=')
        name = name.strip()
        if 'expires=thu, 01 jan 1970' in line.lower() or value.strip() == '':
            self.jar.pop(name, None)
        else:
            self.jar[name] = value.strip()

    def sign_in(self, email, password, code=None):
        body = {'email': email, 'password': password, 'rememberMe': False}
        if code:
            body['code'] = code
        r = self.call('POST', '/api/v1/auth/login', body)
        if r.status != 200:
            raise SystemExit(f'sign-in as {self.label} answered {r.status} {r.code}')
        return r


def totp(secret, at=None):
    key = base64.b32decode(secret.upper() + '=' * (-len(secret) % 8))
    counter = int((at or time.time()) // 30)
    mac = hmac.new(key, struct.pack('>Q', counter), hashlib.sha1).digest()
    o = mac[-1] & 0x0F
    return str((struct.unpack('>I', mac[o:o + 4])[0] & 0x7FFFFFFF) % 1_000_000).zfill(6)


def png(width=64, height=40, rgb=(29, 78, 216)):
    raw = b''.join(b'\x00' + bytes(rgb) * width for _ in range(height))
    def chunk(kind, data):
        return struct.pack('>I', len(data)) + kind + data + struct.pack('>I', zlib.crc32(kind + data) & 0xffffffff)
    return (b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', width, height, 8, 2, 0, 0, 0))
            + chunk(b'IDAT', zlib.compress(raw)) + chunk(b'IEND', b''))


def text_pdf(lines):
    """A one-page PDF whose lines are real text, so an importer that reads text can read it."""
    stream = 'BT /F1 12 Tf 72 720 Td 16 TL ' + ' '.join(f'({x}) Tj T*' for x in lines) + ' ET'
    objects = ['<< /Type /Catalog /Pages 2 0 R >>', '<< /Type /Pages /Kids [3 0 R] /Count 1 >>',
               '<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>',
               f'<< /Length {len(stream)} >>\nstream\n{stream}\nendstream',
               '<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>']
    out, offsets = '%PDF-1.4\n', []
    for i, body in enumerate(objects, 1):
        offsets.append(len(out))
        out += f'{i} 0 obj\n{body}\nendobj\n'
    xref = len(out)
    out += f'xref\n0 {len(objects) + 1}\n0000000000 65535 f \n' + ''.join(f'{o:010d} 00000 n \n' for o in offsets)
    out += f'trailer\n<< /Size {len(objects) + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n'
    return out.encode('latin-1')


def multipart(fields, files):
    boundary = 'apisweep' + secrets.token_hex(8)
    out = b''
    for k, v in fields.items():
        out += f'--{boundary}\r\nContent-Disposition: form-data; name="{k}"\r\n\r\n{v}\r\n'.encode()
    for k, (name, ctype, data) in files.items():
        out += (f'--{boundary}\r\nContent-Disposition: form-data; name="{k}"; filename="{name}"\r\n'
                f'Content-Type: {ctype}\r\n\r\n').encode() + data + b'\r\n'
    out += f'--{boundary}--\r\n'.encode()
    return out, f'multipart/form-data; boundary={boundary}'


# ---------------------------------------------------------------------------------------------
# The contract

def load_contract():
    anon = Client('anonymous')
    swagger = anon.call('GET', '/swagger/v1/swagger.json').data
    catalogue = {e['code']: e for e in anon.call('GET', '/api/v1/errors').data}
    enums = anon.call('GET', '/api/v1/public/enums').data['enums']
    ops = []
    for path, verbs in swagger['paths'].items():
        for verb, op in verbs.items():
            content = op.get('requestBody', {}).get('content', {})
            schema = next(iter(content.values()), {}).get('schema') if content else None
            ops.append({'method': verb.upper(), 'path': path, 'op': op, 'ctype': next(iter(content), None),
                        'schema': schema, 'query': [p for p in op.get('parameters', []) if p['in'] == 'query']})
    return swagger, catalogue, enums, ops


def guid_params():
    """Which route values are constrained to a GUID: the OpenAPI document drops the constraint,
    the source keeps it."""
    found = set()
    root = os.path.normpath(os.path.join(HERE, '..', '..', 'folio', 'src', 'Folio.Api', 'Endpoints'))
    for name in os.listdir(root):
        found.update(re.findall(r'\{(\w+):guid\}', open(os.path.join(root, name), encoding='utf-8').read()))
    return found


# ---------------------------------------------------------------------------------------------
# Bodies

ENUM_FOR = {
    ('PageRequest', 'kind'): 'Custom', ('SubmitFeedbackRequest', 'kind'): 'Question',
    ('MediaCollectionRequest', 'kind'): 'Loose', ('SpecPresetRequest', 'kind'): 'Layout',
    ('SocialLinkDto', 'kind'): 'GitHub', ('SectionDto', 'kind'): 'About', ('CreateMediaRequest', 'kind'): 'Image',
    ('InteractionEventDto', 'kind'): 'WorkOpened', ('GenerationStepDto', 'kind'): 'Still',
    ('SceneLightDto', 'kind'): 'Ambient', ('EasingDto', 'kind'): 'Standard',
    ('CreateShareLinkRequest', 'lens'): 'Recruiter', ('UpdateShareLinkRequest', 'lens'): 'Recruiter',
    ('ProfessionDto', 'lens'): 'Engineer', ('RegisterUserRequest', 'role'): 'Collaborator',
    ('UpdateUserRequest', 'role'): 'Collaborator', ('FilmFacetDto', 'role'): 'Director', ('CreditDto', 'role'): 'Music',
    ('FilmFacetDto', 'format'): 'ShortFilm', ('MediaVariantDto', 'format'): 'WebP',
    ('ExperienceDto', 'type'): 'FullTime', ('BlockDto', 'type'): 'RichText', ('FacetDto', 'type'): 'Code',
    ('UpdateProfileRequest', 'availability'): 'OpenToWork', ('TestNotificationRequest', 'channel'): 'Email',
    ('LanguageDto', 'proficiency'): 'Fluent', ('SkillDto', 'tier'): 'Primary', ('CvSkillDraftDto', 'tier'): 'Primary',
    ('GameFacetDto', 'status'): 'Released', ('StorePageDto', 'store'): 'Itch', ('VisitBatchRequest', 'device'): 'Desktop',
    ('VisitBatchRequest', 'connection'): 'Fast', ('MotionTokensDto', 'easing'): 'Standard',
    ('MotionTokensDto', 'intensity'): 'Standard', ('FontDto', 'fallback'): 'Sans', ('LayoutSpecDto', 'primitive'): 'Stack',
    ('BlockStyleDto', 'variant'): 'Default', ('BlockStyleDto', 'emphasis'): 'Normal', ('StyleSpecDto', 'tag'): 'Section',
    ('CardSpecDto', 'shell'): 'Flat', ('CardSpecDto', 'mediaFit'): 'Cover', ('MotionSpecDto', 'trigger'): 'OnLoad',
    ('MotionTrackDto', 'property'): 'Opacity', ('StaggerDto', 'from'): 'First', ('StaggerDto', 'order'): 'Sequential',
    ('CarouselSpecDto', 'axis'): 'Horizontal', ('CarouselSpecDto', 'snapAlign'): 'Center',
    ('CarouselSpecDto', 'wheel'): 'ScrollPage', ('ResponsiveOverrideDto', 'breakpoint'): 'Md',
    ('CvSectionSettingDto', 'section'): 'Summary', ('SuppressionRequest', 'reason'): 'Manual',
}


class Bodies:
    def __init__(self, swagger):
        self.schemas = swagger['components']['schemas']

    def resolve(self, s):
        while s and '$ref' in s:
            s = self.schemas[s['$ref'].split('/')[-1]]
        if s and 'allOf' in s:
            return self.resolve(s['allOf'][0])
        return s or {}

    def name_of(self, s):
        if s and '$ref' in s:
            return s['$ref'].split('/')[-1]
        if s and 'allOf' in s:
            return self.name_of(s['allOf'][0])
        return None

    def make(self, s, ctx, owner=None, prop='', depth=0):
        name = self.name_of(s) or owner
        r = self.resolve(s)
        t = r.get('type')
        if t == 'object' or 'properties' in r:
            props, req = r.get('properties', {}), set(r.get('required', []))
            return {k: self.make(v, ctx, name, k, depth + 1) for k, v in props.items() if k in req and depth < 6}
        if t == 'array':
            return []
        if t == 'boolean':
            return False
        if t == 'integer':
            return {'order': 0, 'statusCode': 301, 'viewportWidth': 1280, 'totalBytes': 1024, 'rating': 5}.get(prop, 1)
        if t == 'number':
            return 0.5
        fmt = r.get('format')
        if fmt == 'uuid':
            return ctx.get(prop) or ctx.get(prop.replace('Id', '') + 'Id') or GHOST
        if fmt == 'date':
            return '2024-01-01'
        if fmt == 'date-time':
            return FUTURE
        if (owner, prop) in ENUM_FOR:
            return ENUM_FOR[(owner, prop)]
        return {'email': 'api-sweep@example.test', 'slug': 'api-sweep-thing', 'url': 'https://example.com/',
                'language': 'ka', 'locale': 'en', 'password': 'api sweep password 1', 'sessionKey': ctx.get('sessionKey', 'x' * 32),
                'portfolioSlug': ctx.get('slug', 'onise'), 'token': 'not-a-token', 'chatId': '123456789',
                'phoneNumber': '+995555123456', 'endpoint': 'https://push.example.com/api-sweep', 'fromPath': '/api-sweep-from',
                'toPath': '/work', 'spec': '{}', 'secret': 'JBSWY3DPEHPK3PXP', 'repositoryUrl': 'https://github.com/example/api-sweep',
                'responseJson': '{}', 'storageKey': 'api-sweep/key.png', 'quietFrom': '22:00', 'quietTo': '07:00',
                'timeZone': 'Asia/Tbilisi', 'address': 'api-sweep.suppressed@example.test'}.get(prop, 'API sweep')


# ---------------------------------------------------------------------------------------------
# Ids

def items(data):
    if isinstance(data, list):
        return data
    if isinstance(data, dict):
        for k in ('items', 'entries', 'results', 'sessions', 'conversations', 'users', 'data'):
            if isinstance(data.get(k), list):
                return data[k]
    return []


def first(data, key='id'):
    for x in items(data):
        if isinstance(x, dict) and x.get(key):
            return x[key]
    return None


def fill(template, ctx):
    """The route's placeholders from a context of ids."""
    def value(m):
        n = m.group(1)
        if n == 'id':
            return ctx.get('portfolioId', GHOST)
        if n in ('slug', 'portfolioSlug'):
            return ctx.get('slug', 'no-such-portfolio')
        if n == 'kind':
            return 'NewFeedback' if '/notifications/' in template else 'Code'
        if n == 'language':
            return 'ka'
        if n == 'lens':
            return 'Recruiter'
        if n == 'key':
            return ctx.get('sectionKey', 'about')
        if n == 'part':
            return 'motion'
        if n == 'index':
            return '0'
        if n == 'workSlug' and template.endswith(('/play', '/systems')) and ctx.get('gameSlug'):
            return ctx['gameSlug']
        if n == 'workSlug' and template.endswith('/panels') and ctx.get('boardSlug'):
            return ctx['boardSlug']
        if n == 'snapshotId':
            for k in ('work', 'theme', 'portfolio'):
                if f'/{k}' in template.replace('themes', 'theme').replace('portfolios', 'portfolio'):
                    return ctx.get(f'{k}SnapshotId', GHOST)
        return str(ctx.get(n, GHOST))
    return re.sub(r'\{(\w+)\}', value, template)


def query_for(op, ctx):
    q = []
    for p in op['query']:
        n = p['name']
        if n in ('sessionKey',) and ctx.get('sessionKey'):
            q.append(f'sessionKey={ctx["sessionKey"]}')
        elif n == 'technologyId' and ctx.get('technologyId'):
            q.append(f'technologyId={ctx["technologyId"]}')
        elif n == 'from':
            q.append('from=' + ctx.get('redirectFrom', '/old-address'))
        elif n == 'q' and '/search' in op['path']:
            q.append('q=film')
        elif n == 'from' or (p.get('required') and n not in ('page', 'size')):
            q.append(f'{n}=x')
    return ('?' + '&'.join(q)) if q else ''


# ---------------------------------------------------------------------------------------------
# The rules an answer is held to

PUBLIC = ('/api/v1/public/', '/s/', '/api/v1/errors', '/api/v1/auth/login', '/api/v1/auth/logout', '/api/v1/auth/me',
          '/api/v1/auth/forgot-password', '/api/v1/auth/reset-password', '/api/v1/auth/confirm-email',
          '/api/v1/auth/setup', '/api/v1/assistant/', '/api/v1/auth/passkeys/login/', '/api/v1/telegram/webhook',
          '/api/v1/ops/build-failed')


def is_public(method, path):
    if path == '/api/v1/users' and method == 'POST':
        return True        # first-run registration answers anonymous callers itself
    if method == 'GET' and re.fullmatch(r'/api/v1/themes/\{themeId\}', path):
        return True
    return path.startswith(PUBLIC)


ADMIN = ('/api/v1/users', '/api/v1/technologies', '/api/v1/tools', '/api/v1/tags', '/api/v1/disciplines',
         '/api/v1/outbox', '/api/v1/audit', '/api/v1/suppressions', '/api/v1/integrations', '/api/v1/schemas')

COLLABORATOR_MAY = {
    'GET /api/v1/portfolios', 'GET /api/v1/portfolios/{id}', 'GET /api/v1/portfolios/{portfolioId}/work',
    'GET /api/v1/work/{workItemId}', 'GET /api/v1/work/{workItemId}/translations',
    'POST /api/v1/portfolios/{portfolioId}/work', 'POST /api/v1/portfolios/{portfolioId}/work/from-repository',
    'POST /api/v1/portfolios/{portfolioId}/work/from-repository/confirm', 'POST /api/v1/work/{workItemId}/duplicate',
    'PUT /api/v1/work/{workItemId}', 'PUT /api/v1/work/{workItemId}/seo', 'PUT /api/v1/work/{workItemId}/cover',
    'PUT /api/v1/work/{workItemId}/tags', 'PUT /api/v1/work/{workItemId}/disciplines', 'PUT /api/v1/work/{workItemId}/slug',
    'PUT /api/v1/work/{workItemId}/facets', 'DELETE /api/v1/work/{workItemId}/facets/{kind}',
    'POST /api/v1/work/{workItemId}/blocks', 'DELETE /api/v1/work/{workItemId}/blocks/{blockId}',
    'PUT /api/v1/work/{workItemId}/blocks', 'PUT /api/v1/work/{workItemId}/layout',
    'PUT /api/v1/work/{workItemId}/translations/{language}/blocks', 'DELETE /api/v1/work/{workItemId}/translations/{language}/blocks',
    'PUT /api/v1/work/{workItemId}/translations/{language}', 'DELETE /api/v1/work/{workItemId}/translations/{language}',
    'PUT /api/v1/work/{workItemId}/awards', 'POST /api/v1/work/{workItemId}/preview', 'POST /api/v1/work/{workItemId}/ready',
    'DELETE /api/v1/work/{workItemId}/ready', 'GET /api/v1/media', 'GET /api/v1/media/summary', 'GET /api/v1/media/{mediaId}',
    'GET /api/v1/media/{mediaId}/usages', 'POST /api/v1/media/upload', 'POST /api/v1/media/uploads',
    'GET /api/v1/media/uploads/{uploadId}', 'PUT /api/v1/media/uploads/{uploadId}/parts/{index}',
    'POST /api/v1/media/uploads/{uploadId}/complete', 'DELETE /api/v1/media/uploads/{uploadId}',
    'PUT /api/v1/media/{mediaId}', 'POST /api/v1/media/{mediaId}/captions', 'DELETE /api/v1/media/{mediaId}/captions/{language}',
    'PUT /api/v1/media/{mediaId}/poster', 'GET /api/v1/media/{mediaId}/alt-text/suggestion',
    # Reading the shared vocabulary the editor's pickers draw from: not a portfolio's data.
    'GET /api/v1/technologies', 'GET /api/v1/tools', 'GET /api/v1/tags', 'GET /api/v1/disciplines',
    'GET /api/v1/technologies/{technologyId}', 'GET /api/v1/tools/{toolId}', 'GET /api/v1/tags/{tagId}',
    'GET /api/v1/disciplines/{disciplineId}',
    'GET /api/v1/schemas/composition',
}
SELF = ('/api/v1/auth/', '/api/v1/users/me')

CATALOGUE = {}
MALFORMED_STATUSES = {400, 404, 405, 411, 413, 415, 431}
RAW = re.compile(r'(System\.|Microsoft\.|Folio\.[A-Z]|Exception|   at |null reference|Object reference|JSON value could not|'
                 r'Path: \$|LineNumber|BytePositionInLine|could not be converted to|\.NET|Failed to read parameter)')


def record(phase, actor, op, path, r, note=''):
    rec = {'phase': phase, 'actor': actor, 'method': op['method'], 'route': op['path'], 'path': path,
           'status': r.status, 'code': r.code, 'detail': r.detail, 'ms': r.ms, 'note': note}
    CALLS.append(rec)
    key = f"{op['method']} {op['path']}"

    def find(kind, words):
        FINDINGS.append({'kind': kind, 'phase': phase, 'actor': actor, 'route': key, 'path': path, 'status': r.status,
                         'code': r.code, 'detail': (r.detail or r.text or '')[:300], 'note': note, 'words': words})

    if r.status == 0:
        find('no-answer', 'the call did not finish: ' + (r.text or '')[:200])
        return rec
    if r.status >= 500 and not (r.status == 503 and r.code and r.code.endswith('unavailable')):
        find('5xx', f'answered {r.status}')    # a coded 503 is a service this instance is not configured for
    if 400 <= r.status < 600:
        if not r.code:
            find('no-code', f'{r.status} without a stable code')
        elif r.code not in CATALOGUE:
            find('uncatalogued', f'{r.code} is not in /api/v1/errors')
        elif CATALOGUE[r.code]['status'] != r.status and not (r.code == 'request.malformed' and r.status in MALFORMED_STATUSES):
            find('status', f'{r.code} answered {r.status}; the catalogue says {CATALOGUE[r.code]["status"]}')
        d = r.detail or ''
        if r.code and (not d.strip() or not d.rstrip().endswith(('.', '?')) or '!' in d or re.search(r'\{\w*\}', d)):
            find('sentence', f'detail is not one finished sentence: {d[:160]!r}')
        if r.code and RAW.search(d):
            find('raw', f'framework words in the detail: {d[:160]!r}')
    return rec


# ---------------------------------------------------------------------------------------------
# Context: what exists, read without changing anything

def discover(c, portfolio_id, slug):
    ctx = {'portfolioId': portfolio_id, 'slug': slug, 'portfolioSlug': slug}
    g = lambda p: c.call('GET', p).data
    p = g(f'/api/v1/portfolios/{portfolio_id}') or {}
    sections = p.get('sections') or []
    if sections:
        ctx['sectionKey'] = sections[0].get('key')
    work = g(f'/api/v1/portfolios/{portfolio_id}/work?size=50')
    for w in items(work):
        ctx.setdefault('workItemId', w['id'])
        ctx.setdefault('workSlug', w['slug'])
        if 'Game' in (w.get('facets') or []) and w.get('state') == 'Published':
            ctx.setdefault('gameSlug', w['slug'])
        if 'Sequence' in (w.get('facets') or []) and w.get('state') == 'Published':
            ctx.setdefault('boardSlug', w['slug'])
    redirects = items(g(f'/api/v1/portfolios/{portfolio_id}/redirects'))
    if redirects:
        ctx['redirectFrom'] = redirects[0].get('fromPath')
    if ctx.get('workItemId'):
        wi = g(f'/api/v1/work/{ctx["workItemId"]}') or {}
        for b in wi.get('blocks') or []:
            if b.get('id'):
                ctx['blockId'] = b['id']
                break
        ctx['workSnapshotId'] = first(g(f'/api/v1/work/{ctx["workItemId"]}/revisions'))
    for key, url, field in [
        ('pageId', f'/api/v1/portfolios/{portfolio_id}/pages', 'id'),
        ('threadId', f'/api/v1/portfolios/{portfolio_id}/threads', 'id'),
        ('shareLinkId', f'/api/v1/portfolios/{portfolio_id}/share-links', 'id'),
        ('redirectId', f'/api/v1/portfolios/{portfolio_id}/redirects', 'id'),
        ('presetId', f'/api/v1/portfolios/{portfolio_id}/presets', 'id'),
        ('themeId', f'/api/v1/portfolios/{portfolio_id}/themes', 'id'),
        ('feedbackId', f'/api/v1/portfolios/{portfolio_id}/feedback?size=5', 'id'),
        ('conversationId', f'/api/v1/portfolios/{portfolio_id}/assistant/conversations', 'id'),
        ('portfolioSnapshotId', f'/api/v1/portfolios/{portfolio_id}/revisions', 'id'),
        ('mediaId', '/api/v1/media?size=5', 'id'),
        ('collectionId', '/api/v1/media/collections', 'id'),
    ]:
        v = first(g(url), field)
        if v:
            ctx[key] = v
    pages = items(g(f'/api/v1/portfolios/{portfolio_id}/pages'))
    if pages:
        ctx['pageSlug'] = pages[0].get('slug')
    threads = items(g(f'/api/v1/portfolios/{portfolio_id}/threads'))
    if threads:
        ctx['threadSlug'] = threads[0].get('slug')
    links = items(g(f'/api/v1/portfolios/{portfolio_id}/share-links'))
    for l in links:
        if l.get('token'):
            ctx['token'] = l['token']
            break
    if ctx.get('themeId'):
        ctx['themeSnapshotId'] = first(g(f'/api/v1/themes/{ctx["themeId"]}/revisions'))
    authors = items(g(f'/api/v1/portfolios/{portfolio_id}/feedback/authors'))
    if authors:
        ctx['email'] = authors[0].get('email')
    for key, url in [('technologyId', '/api/v1/technologies'), ('toolId', '/api/v1/tools'),
                     ('tagId', '/api/v1/tags'), ('disciplineId', '/api/v1/disciplines')]:
        v = first(g(url))
        if v:
            ctx[key] = v
    return {k: v for k, v in ctx.items() if v}


# ---------------------------------------------------------------------------------------------
# Valid bodies, written for the routes a schema alone cannot satisfy

def valid_body(op, ctx, bodies):
    m, p = op['method'], op['path']
    k = f'{m} {p}'
    stamp = ctx.get('stamp', 'x')
    rich = {'type': 'RichText', 'markdown': 'A paragraph written by the API sweep.', 'scrollReveal': False, 'interactive': False}
    palette = {'background': '#FFFFFF', 'surface': '#F5F6F8', 'text': '#23252B', 'mutedText': '#4B5060',
               'accent': '#1D4ED8', 'border': '#CDD1D9'}
    theme = {'light': palette, 'heading': {'name': 'Geist', 'fallback': 'Sans'}, 'body': {'name': 'Geist', 'fallback': 'Sans'},
             'typeScale': [12, 14, 16, 20, 25, 31, 39], 'spacing': [4, 8, 12, 16, 24, 32, 48], 'radius': [0, 4, 8, 12],
             'motion': {'smallMs': 120, 'mediumMs': 200, 'largeMs': 320, 'easing': 'Standard', 'intensity': 'Standard'}}
    evidence = [{'workItemId': ctx.get('workItemId', GHOST), 'disciplineId': ctx.get('disciplineId', GHOST), 'note': 'Proof one.'},
                {'workItemId': ctx.get('draftId', GHOST), 'disciplineId': ctx.get('disciplineId2', GHOST), 'note': 'Proof two.'}]
    table = {
        'POST /api/v1/portfolios/{portfolioId}/work': {'title': 'API sweep piece', 'summary': 'Made by the API sweep and removed by it.',
                                                       'slug': f'api-sweep-{stamp}', 'start': '2024-01-01',
                                                       'disciplineIds': [ctx['disciplineId']] if ctx.get('disciplineId') else []},
        'POST /api/v1/portfolios/{portfolioId}/work/from-repository/confirm': {
            'draft': {'title': 'Sweep repository', 'slug': f'sweep-repo-{stamp}', 'summary': 'A draft read from a repository.',
                      'start': '2024-01-01', 'repositoryUrl': 'https://github.com/example/api-sweep', 'technologies': ['C#'],
                      'stars': 0, 'forks': 0, 'warnings': []},
            'disciplineIds': [ctx['disciplineId']] if ctx.get('disciplineId') else []},
        'PUT /api/v1/work/{workItemId}': {'title': 'API sweep piece', 'summary': 'Edited by the API sweep.', 'start': '2024-01-01'},
        'PUT /api/v1/work/{workItemId}/slug': {'slug': f'api-sweep-moved-{stamp}'},
        'PUT /api/v1/work/{workItemId}/seo': {'metaTitle': 'API sweep', 'metaDescription': 'A piece made by the API sweep.'},
        'PUT /api/v1/work/{workItemId}/cover': {'mediaId': ctx.get('mediaId', GHOST)},
        'PUT /api/v1/work/{workItemId}/blocks': {'blocks': [rich]},
        'POST /api/v1/work/{workItemId}/blocks': {'block': rich},
        'PUT /api/v1/work/{workItemId}/layout': {'layout': {'primitive': 'Stack'}},
        'PUT /api/v1/work/{workItemId}/tags': {'tagIds': [ctx['tagId']] if ctx.get('tagId') else []},
        'PUT /api/v1/work/{workItemId}/facets': {'type': 'Code', 'code': {'technologyIds': [ctx['technologyId']] if ctx.get('technologyId') else [],
                                                                          'repositoryUrl': 'https://github.com/example/api-sweep'}},
        'PUT /api/v1/work/{workItemId}/translations/{language}': {'title': 'API sweep', 'summary': 'API sweep summary in Georgian.'},
        'PUT /api/v1/work/{workItemId}/translations/{language}/blocks': {'blocks': [rich]},
        'PUT /api/v1/work/{workItemId}/awards': {'awards': [{'title': 'API sweep award', 'issuer': 'The sweep', 'receivedOn': '2024-02-01'}]},
        'PUT /api/v1/work/{workItemId}/disciplines': {'disciplineIds': [ctx['disciplineId']] if ctx.get('disciplineId') else []},
        'PUT /api/v1/work/{workItemId}/schedule': {'at': FUTURE},
        'POST /api/v1/portfolios': {'slug': f'api-sweep-extra-{stamp}', 'fullName': 'API Sweep Extra', 'email': ctx.get('ownEmail', 'api-sweep@example.test')},
        'PUT /api/v1/portfolios/{id}/profile': {'fullName': 'API Sweep', 'headline': 'A throwaway portfolio', 'bio': 'Made and removed by the API sweep.',
                                                'availability': 'OpenToWork', 'location': 'Tbilisi'},
        'PUT /api/v1/portfolios/{id}/contact': {'email': 'api-sweep.owner@example.test', 'socials': [{'kind': 'GitHub', 'url': 'https://github.com/example'}]},
        'PUT /api/v1/portfolios/{id}/slug': {'slug': ctx.get('slug', 'api-sweep')},
        'PUT /api/v1/portfolios/{id}/showcase': {'workItemIds': []},
        'PUT /api/v1/portfolios/{id}/experience': {'entries': [{'role': 'Engineer', 'company': 'Sweep Ltd', 'start': '2020-01-01', 'type': 'FullTime',
                                                                'highlights': ['Built the sweep.'], 'location': 'Tbilisi'}]},
        'PUT /api/v1/portfolios/{id}/education': {'entries': [{'institution': 'Sweep University', 'program': 'Testing', 'start': '2015-09-01', 'end': '2019-06-30'}]},
        'PUT /api/v1/portfolios/{id}/certificates': {'entries': [{'title': 'Sweep certificate', 'issuer': 'Sweep Board', 'issuedOn': '2021-05-01', 'credentialId': 'SW-1'}]},
        'PUT /api/v1/portfolios/{id}/awards': {'awards': [{'title': 'Sweep award', 'issuer': 'Sweep Board', 'receivedOn': '2022-05-01'}]},
        'PUT /api/v1/portfolios/{id}/languages': {'entries': [{'name': 'Georgian', 'proficiency': 'Native'}, {'name': 'English', 'proficiency': 'Fluent'}]},
        'PUT /api/v1/portfolios/{id}/seo': {'metaTitle': 'API sweep', 'metaDescription': 'A throwaway portfolio.'},
        'PUT /api/v1/portfolios/{id}/skills': {'entries': [{'technologyId': ctx['technologyId'], 'tier': 'Secondary', 'level': 'Familiar'}]} if ctx.get('technologyId') else {'entries': []},
        'PUT /api/v1/portfolios/{id}/feedback-policy': {'acceptsFeedback': True, 'requiresApproval': True, 'allowsAnonymous': False, 'requiresRating': False},
        'PUT /api/v1/portfolios/{id}/cv-settings/{lens}': {'headline': 'Sweep', 'attachPdfToFirstAnswer': False},
        'PUT /api/v1/portfolios/{id}/theme': {'themeId': ctx.get('themeId')},
        'PUT /api/v1/portfolios/{id}/translations/{language}': {'headline': 'სატესტო', 'bio': 'სატესტო ბიო.'},
        'PUT /api/v1/portfolios/{id}/locale': {'locale': 'en'},
        'PUT /api/v1/portfolios/{id}/professions': {'entries': [{'slug': 'engineer', 'title': 'Engineer', 'disciplineIds': [ctx['disciplineId']] if ctx.get('disciplineId') else [], 'isDefault': True}]},
        'PUT /api/v1/portfolios/{id}/sections': {'sections': [{'kind': 'About', 'key': 'about', 'order': 0, 'isVisible': True},
                                                              {'kind': 'Work', 'key': 'work', 'order': 1, 'isVisible': True}]},
        'POST /api/v1/portfolios/{id}/sections/{key}/preset': {'presetId': ctx.get('presetId', GHOST)},
        'POST /api/v1/portfolios/{id}/collaborators': {'email': ctx.get('helperEmail', 'nobody@example.test')},
        'POST /api/v1/portfolios/{portfolioId}/pages': {'kind': 'Custom', 'slug': f'sweep-{stamp}', 'title': 'Sweep page', 'showInFooter': False,
                                                        'order': 0, 'showInHeader': False},
        'PUT /api/v1/pages/{pageId}': {'title': 'Sweep page', 'slug': f'sweep-{stamp}', 'order': 0, 'showInFooter': True, 'showInHeader': False},
        'PUT /api/v1/pages/{pageId}/blocks': {'blocks': [rich]},
        'PUT /api/v1/pages/{pageId}/translations/{language}': {'title': 'გვერდი', 'blocks': [rich]},
        'POST /api/v1/portfolios/{portfolioId}/threads': {'slug': f'sweep-{stamp}', 'title': 'Sweep thread', 'claim': 'The sweep reaches every route.',
                                                          'order': 0, 'evidence': evidence},
        'PUT /api/v1/threads/{threadId}': {'slug': f'sweep-{stamp}', 'title': 'Sweep thread', 'claim': 'The sweep still reaches every route.',
                                           'order': 0, 'evidence': evidence},
        'PUT /api/v1/threads/{threadId}/translations/{language}': {'title': 'ძაფი', 'claim': 'სატესტო.'},
        'POST /api/v1/portfolios/{portfolioId}/share-links': {'label': 'Sweep link', 'expiresAt': FUTURE, 'lens': 'Recruiter', 'includesDrafts': False},
        'PUT /api/v1/share-links/{shareLinkId}': {'label': 'Sweep link renamed', 'expiresAt': FUTURE, 'lens': 'Engineer'},
        'POST /api/v1/portfolios/{portfolioId}/redirects': {'fromPath': f'/sweep-{stamp}', 'toPath': '/work', 'statusCode': 301},
        'PUT /api/v1/redirects/{redirectId}': {'fromPath': f'/sweep-{stamp}', 'toPath': '/about', 'statusCode': 302},
        'POST /api/v1/portfolios/{portfolioId}/presets': {'name': f'Sweep {stamp}', 'kind': 'Layout', 'spec': json.dumps({'primitive': 'Stack'})},
        'PUT /api/v1/presets/{presetId}': {'name': f'Sweep {stamp} renamed', 'kind': 'Layout', 'spec': json.dumps({'primitive': 'Grid', 'grid': {'columns': 2, 'gapPx': 16, 'autoFit': False, 'flowDense': False}})},
        'POST /api/v1/portfolios/{portfolioId}/themes': {'name': f'Sweep {stamp}', 'theme': theme},
        'PUT /api/v1/themes/{themeId}': {'name': f'Sweep {stamp} renamed', 'theme': theme},
        'PUT /api/v1/portfolios/{portfolioId}/site': {'siteName': 'API Sweep', 'indexingEnabled': False, 'timeZone': 'Asia/Tbilisi'},
        'POST /api/v1/portfolios/{portfolioId}/feedback/import': {'authorName': 'Sweep Author', 'body': 'An imported reference written by the API sweep.', 'rating': 5},
        'POST /api/v1/feedback/{feedbackId}/moderate': {'approve': True},
        'POST /api/v1/feedback/{feedbackId}/reply': {'text': 'Thank you for writing.'},
        'POST /api/v1/feedback/{feedbackId}/answer': {'body': 'Thank you for the question.'},
        'POST /api/v1/feedback/{feedbackId}/withdraw': {'reason': 'Withdrawn by the API sweep.'},
        'PUT /api/v1/portfolios/{portfolioId}/notifications/{kind}': {'channels': ['Email'], 'minimumUrgency': 'Normal'},
        'POST /api/v1/portfolios/{portfolioId}/notifications/test': {'channel': 'Email'},
        'PUT /api/v1/portfolios/{portfolioId}/notifications/telegram': {'chatId': '777000111'},
        'PUT /api/v1/portfolios/{portfolioId}/notifications/phone': {'phoneNumber': '+995555123456'},
        'POST /api/v1/portfolios/{portfolioId}/notifications/push-subscriptions': {
            'endpoint': f'https://push.example.com/api-sweep/{stamp}',
            'p256dh': 'BEl62iUYgUivxIkv69yViEuiBIa-Ib9-SkvMeAtA3LFgDzkrxZJjSgSnfckjBJuBkr3qBUYIHBQFLXYp5Nksh8U',
            'auth': 'tBHItJI5svbpez7KI4CCXg'},
        'POST /api/v1/media/collections': {'name': f'Sweep {stamp}', 'kind': 'Loose'},
        'PUT /api/v1/media/collections/{collectionId}': {'name': f'Sweep {stamp} renamed', 'kind': 'Gallery'},
        'PUT /api/v1/media/collections/{collectionId}/items': {'mediaIds': [ctx['mediaId']] if ctx.get('mediaId') else []},
        'PUT /api/v1/media/{mediaId}': {'altText': 'A blue field drawn by the API sweep.'},
        'PUT /api/v1/media/{mediaId}/framing': {'focalX': 0.5, 'focalY': 0.4},
        'PUT /api/v1/media/{mediaId}/library': {'title': 'Sweep picture', 'license': 'CC0'},
        'PUT /api/v1/media/{mediaId}/poster': {'posterId': ctx.get('posterId')},
        'POST /api/v1/media/uploads': {'fileName': 'sweep.png', 'totalBytes': len(png())},
        'POST /api/v1/media/uploads/{uploadId}/complete': {'altText': 'A blue field sent in parts by the API sweep.'},
        'POST /api/v1/media': {'kind': 'Image', 'storageKey': f'api-sweep/{stamp}.png', 'altText': 'A record without a file.', 'width': 10, 'height': 10},
        'PUT /api/v1/users/me': {'displayName': ctx.get('displayName', 'API sweep')},
        'PUT /api/v1/users/me/preferences': {'timeZone': 'Asia/Tbilisi', 'locale': 'en'},
        'PUT /api/v1/users/me/email': {'email': f'api-sweep.moved-{stamp}@example.test', 'password': ctx.get('password', 'x')},
        'POST /api/v1/auth/password': {'newPassword': ctx.get('password', 'x'), 'currentPassword': 'not the password at all'},
        'POST /api/v1/auth/two-factor': {'secret': ctx.get('totpSecret', 'JBSWY3DPEHPK3PXPJBSWY3DP'), 'code': totp(ctx.get('totpSecret', 'JBSWY3DPEHPK3PXPJBSWY3DP'))},
        'DELETE /api/v1/auth/two-factor': {'password': ctx.get('password', 'x')},
        'POST /api/v1/auth/two-factor/recovery-codes': {'password': ctx.get('password', 'x')},
        'POST /api/v1/auth/forgot-password': {'email': ctx.get('ownEmail', 'api-sweep@example.test')},
        'POST /api/v1/auth/reset-password': {'email': ctx.get('ownEmail', 'api-sweep@example.test'), 'token': 'not-a-token', 'newPassword': 'a new password 12345'},
        'POST /api/v1/auth/confirm-email': {'token': 'not-a-token'},
        'POST /api/v1/assistant/conversations': {'portfolioSlug': ctx.get('slug', 'onise'), 'sessionKey': ctx.get('sessionKey', secrets.token_hex(16))},
        'POST /api/v1/assistant/conversations/{conversationId}/messages': {'sessionKey': ctx.get('sessionKey', 'x'), 'text': 'What did you build with Unity?'},
        'POST /api/v1/assistant/conversations/{conversationId}/messages/stream': {'sessionKey': ctx.get('sessionKey', 'x'), 'text': 'Show me a film.'},
        'POST /api/v1/assistant/conversations/{conversationId}/handoff': {'sessionKey': ctx.get('sessionKey', 'x'), 'message': 'Please write to me about a project.', 'email': 'api-sweep.visitor@example.com'},
        'POST /api/v1/public/portfolios/{slug}/cv/request': {'email': CV_ADDRESS, 'name': 'Sweep Visitor'},
        'POST /api/v1/public/portfolios/{slug}/visits': {'sessionId': secrets.token_hex(8), 'startedAt': NOW.strftime('%Y-%m-%dT%H:%M:%SZ'), 'device': 'Desktop',
                                                         'viewportWidth': 1280, 'returning': False, 'pages': [{'path': '/', 'dwellMs': 4000, 'maxScroll': 50}]},
        'POST /api/v1/public/portfolios/{portfolioId}/feedback': {'kind': 'Question', 'authorName': 'Sweep Visitor', 'authorEmail': 'api-sweep.visitor@example.com',
                                                                  'body': 'A question sent by the API sweep.', 'consentsToPublication': False},
        'POST /api/v1/portfolios/{portfolioId}/copilot/interview-prep': {'jobText': 'An API sweep piece: we need someone who sweeps APIs.', 'create': False},
        'POST /api/v1/portfolios/{portfolioId}/work/from-repository': {'repositoryUrl': 'https://github.com/example/api-sweep'},
        'POST /api/v1/portfolios/{portfolioId}/cv/import/confirm': {
            'draft': ctx.get('cvDraft') or {'fullName': 'Sweep Person', 'headline': 'Backend engineer', 'experience': [], 'education': [],
                                             'skills': [], 'readBy': 'sweep', 'warnings': []},
            'profile': True, 'experience': False, 'education': False, 'skills': False},
        'PUT /api/v1/technologies/{technologyId}': {'name': f'Sweep tech {stamp}', 'slug': f'sweep-tech-{stamp}', 'category': 'Other'},
        'POST /api/v1/technologies': {'name': f'Sweep tech {stamp}', 'slug': f'sweep-tech-{stamp}', 'category': 'Other'},
        'POST /api/v1/tools': {'name': f'Sweep tool {stamp}', 'slug': f'sweep-tool-{stamp}', 'category': 'Other'},
        'PUT /api/v1/tools/{toolId}': {'name': f'Sweep tool {stamp}', 'slug': f'sweep-tool-{stamp}', 'category': 'Other'},
        'POST /api/v1/tags': {'name': f'Sweep tag {stamp}', 'slug': f'sweep-tag-{stamp}'},
        'PUT /api/v1/tags/{tagId}': {'name': f'Sweep tag {stamp}', 'slug': f'sweep-tag-{stamp}'},
        'POST /api/v1/disciplines': {'name': f'Sweep practice {stamp}', 'slug': f'sweep-practice-{stamp}', 'order': 99},
        'PUT /api/v1/disciplines/{disciplineId}': {'name': f'Sweep practice {stamp}', 'slug': f'sweep-practice-{stamp}', 'order': 99},
        'PUT /api/v1/technologies/{technologyId}/presentation': {'websiteUrl': 'https://example.com/'},
        'PUT /api/v1/tools/{toolId}/presentation': {'websiteUrl': 'https://example.com/'},
        'POST /api/v1/suppressions': {'address': f'api-sweep.suppressed-{stamp}@example.test', 'reason': 'Manual'},
        'PUT /api/v1/users/{userId}': {'displayName': 'API sweep helper', 'role': 'Collaborator'},
        'POST /api/v1/users/{userId}/suspend': {'reason': 'Suspended by the API sweep.'},
        'PUT /api/v1/work/{workItemId}/revisions/{snapshotId}/label': {'label': 'Sweep label'},
        'PUT /api/v1/themes/{themeId}/revisions/{snapshotId}/label': {'label': 'Sweep label'},
        'PUT /api/v1/portfolios/{portfolioId}/revisions/{snapshotId}/label': {'label': 'Sweep label'},
        'PUT /api/v1/auth/passkeys/{credentialId}': {'name': 'Sweep key'},
    }
    if k in table:
        return table[k]
    if op['schema'] is not None and op['ctype'] == 'application/json':
        return bodies.make(op['schema'], ctx)
    return None


# ---------------------------------------------------------------------------------------------
# The phases

BUDGET = {'feedback': 3, 'visits': 4, 'assistant': 14, 'cv': 3}


def limiter(route):
    if route.endswith('/handoff') or route == '/api/v1/public/portfolios/{portfolioId}/feedback':
        return 'feedback'
    if route.endswith('/visits') and '/public/' in route:
        return 'visits'
    if route.startswith('/api/v1/assistant/'):
        return 'assistant'
    if route.endswith('/cv/request'):
        return 'cv'
    return None


def spend(route):
    name = limiter(route)
    if not name:
        return True
    if BUDGET[name] <= 0:
        return False
    BUDGET[name] -= 1
    return True


def selected(op):
    return not ONLY or ONLY in f"{op['method']} {op['path']}"


NEVER = {
    # The seed account's own session and everybody else's: other agents are signed in as it.
    'POST /api/v1/auth/logout', 'POST /api/v1/auth/sign-out-everywhere',
    # The messages area's live integration: registering the webhook changes what Telegram calls.
    'PUT /api/v1/integrations/telegram/webhook',
}


def send(c, op, path, body, extra=None, files=None):
    headers = {'If-Match': '*'} if op['method'] in ('PUT', 'POST', 'DELETE') else {}
    if op['path'].endswith('/cv/request'):
        headers['X-Cv-Address'] = CV_ADDRESS   # its own window, not this machine's
    headers.update(extra or {})
    if op['ctype'] and op['ctype'].startswith('multipart'):
        if files is None:
            files = ({'altText': 'A blue field drawn by the API sweep.', 'language': 'ka'},
                     {'file': ('sweep.png', 'image/png', png())})
        if '/captions' in op['path']:
            files = ({'language': 'ka', 'label': 'ქართული'}, {'file': ('sweep.vtt', 'text/vtt', b'WEBVTT\n\n00:00.000 --> 00:01.000\nSweep\n')})
        if '/cv/import' in op['path']:
            files = ({}, {'file': ('cv.pdf', 'application/pdf', text_pdf(['Sweep Person', 'Backend engineer, Tbilisi',
                                                                           'Experience', 'Engineer, Sweep Ltd, 2020 - 2024']))})
        raw, ctype = multipart(*files)
        return c.call(op['method'], path, raw=raw, ctype=ctype, headers=headers, timeout=20)
    if '/parts/' in op['path']:
        return c.call(op['method'], path, raw=png(), ctype='application/octet-stream', headers=headers, timeout=20)
    return c.call(op['method'], path, body, headers=headers, timeout=12 if op['path'].endswith('/stream') else 30)


def phase_anonymous(ops, seed, throw):
    anon = Client('anonymous')
    for op in ops:
        key = f"{op['method']} {op['path']}"
        if not selected(op) or key in NEVER or (limiter(op['path']) and op['method'] != 'GET') or not spend(op['path']):
            continue
        ctx = seed if op['method'] == 'GET' else throw
        path = fill(op['path'], ctx) + query_for(op, ctx)
        r = send(anon, op, path, valid_body(op, ctx, BODIES))
        record('anonymous', 'anonymous', op, path, r)
        if not is_public(op['method'], op['path']) and not (r.status == 401 and r.code == 'auth.required'):
            FINDINGS.append({'kind': 'anonymous', 'phase': 'anonymous', 'actor': 'anonymous', 'route': key, 'path': path,
                             'status': r.status, 'code': r.code, 'detail': (r.detail or '')[:200], 'note': '',
                             'words': f'an owner route answered an anonymous caller {r.status} {r.code}'})


def phase_seed_reads(ops, admin, seed):
    for op in ops:
        if op['method'] != 'GET' or not selected(op):
            continue
        path = fill(op['path'], seed) + query_for(op, seed)
        r = send(admin, op, path, None)
        record('seed-read', 'administrator', op, path, r)
        if r.status >= 400 and r.status != 404:
            pass  # recorded; the rules above judge it


def phase_ghost(ops, admin, seed, guids):
    """Ids that do not exist, and ids that are not ids. Nothing here can change anything: a GUID
    nobody has is refused before a handler writes."""
    for op in ops:
        key = f"{op['method']} {op['path']}"
        names = re.findall(r'\{(\w+)\}', op['path'])
        if (not names or not selected(op) or key in NEVER or limiter(op['path']) in ('feedback', 'visits')
                or not spend(op['path'])):
            continue
        ghost = {k: v for k, v in seed.items()}
        for n in names:
            if n in guids or n == 'id':
                ghost['portfolioId' if n == 'id' else n] = GHOST
        for n in ('slug', 'portfolioSlug', 'workSlug', 'pageSlug', 'threadSlug', 'token', 'email', 'address', 'credentialId'):
            if n in names:
                ghost[n] = 'no-such-' + n.lower()
                if n in ('slug', 'portfolioSlug'):
                    ghost['slug'] = 'no-such-portfolio'
        if ghost == seed and op['method'] != 'GET':
            continue                         # nothing in the path is a ghost: a write would land
        if op['method'] != 'GET' and not any(ghost.get(k) != seed.get(k) for k in ghost):
            continue
        path = fill(op['path'], ghost) + query_for(op, ghost)
        r = send(admin, op, path, valid_body(op, ghost, BODIES))
        record('ghost', 'administrator', op, path, r)
        if 200 <= r.status < 300 and op['method'] != 'GET':
            FINDINGS.append({'kind': 'ghost-write', 'phase': 'ghost', 'actor': 'administrator', 'route': key, 'path': path,
                             'status': r.status, 'code': r.code, 'detail': '', 'note': '',
                             'words': 'a write to an id that does not exist answered success'})
        # and an id that is not a GUID where the route wants one: the route does not match
        guid_names = [n for n in names if n in guids or n == 'id']
        if guid_names and op['method'] == 'GET':
            bad = re.sub(r'\{(' + '|'.join(guid_names) + r')\}', 'not-a-guid', op['path'])
            bad = fill(bad, ghost)
            r = send(admin, op, bad, None)
            record('ghost', 'administrator', op, bad, r, note='not a GUID')


NULL_SAFE = {'POST /api/v1/portfolios', 'POST /api/v1/users', 'POST /api/v1/media', 'POST /api/v1/technologies',
             'POST /api/v1/tools', 'POST /api/v1/tags', 'POST /api/v1/disciplines', 'POST /api/v1/suppressions',
             'POST /api/v1/media/collections', 'POST /api/v1/media/uploads', 'POST /api/v1/auth/login',
             'POST /api/v1/auth/forgot-password', 'POST /api/v1/auth/reset-password', 'POST /api/v1/auth/confirm-email',
             'POST /api/v1/assistant/conversations', 'POST /api/v1/auth/passkeys/login/complete'}


def phase_malformed(ops, admin, seed, guids):
    """Bodies a careless or hostile client sends. Path ids are ghosts wherever the route has one,
    so a body that slips through cannot change anything real."""
    for op in ops:
        key = f"{op['method']} {op['path']}"
        if op['ctype'] != 'application/json' or not selected(op) or key in NEVER:
            continue
        names = re.findall(r'\{(\w+)\}', op['path'])
        ghost = dict(seed)
        for n in names:
            if n in guids or n == 'id':
                ghost['portfolioId' if n == 'id' else n] = GHOST
            elif n in ('slug', 'portfolioSlug'):
                ghost['slug'] = 'no-such-portfolio'
        path = fill(op['path'], ghost) + query_for(op, ghost)
        good = valid_body(op, ghost, BODIES)
        variants = [('unknown member', None, json.dumps({**(good if isinstance(good, dict) else {}), 'notAMember': 1})),
                    ('not JSON', None, '{"title": '),
                    ('a list where an object goes', None, '[]'),
                    ('null', None, 'null'),
                    ('empty object', {}, None)]
        if isinstance(good, dict):
            for k, v in good.items():
                if isinstance(v, str):
                    variants.append((f'{k} as a number', {**good, k: 12345}, None))
                    break
            for k, v in good.items():
                if isinstance(v, list):
                    variants.append((f'{k} with a null entry', {**good, k: [None]}, None))
                    variants.append((f'{k} as a string', {**good, k: 'x'}, None))
                    break
            for k, v in good.items():
                if isinstance(v, dict):
                    variants.append((f'{k} as null', {**good, k: None}, None))
                    break
            variants.append(('every member null', {k: None for k in good}, None))
        limited = limiter(op['path'])
        if limited == 'feedback':
            continue            # five a window for everybody on this machine: kept for the valid calls
        if limited:
            variants = variants[:1]
        for label, body, raw in variants:
            if not spend(op['path']):
                break
            if not names and label in ('empty object', 'every member null', 'null') and key not in NULL_SAFE:
                # No ghost id stops a body that binds: a write whose members are all optional would
                # land on the seed account. Only routes whose required members refuse nulls try it.
                continue
            headers = {'If-Match': '*'}
            if op['path'].endswith('/cv/request'):
                headers['X-Cv-Address'] = CV_ADDRESS
            if raw is not None:
                r = admin.call(op['method'], path, raw=raw, headers=headers)
            else:
                r = admin.call(op['method'], path, body, headers=headers)
            record('malformed', 'administrator', op, path, r, note=label)
            # forgot-password answers 204 to anything, by design: no address is confirmed or denied.
            if 200 <= r.status < 300 and label != 'empty object' and key != 'POST /api/v1/auth/forgot-password':
                FINDINGS.append({'kind': 'malformed-accepted', 'phase': 'malformed', 'actor': 'administrator', 'route': key,
                                 'path': path, 'status': r.status, 'code': r.code, 'detail': '', 'note': label,
                                 'words': f'{label} was accepted'})


# ---------------------------------------------------------------------------------------------
# The throwaway owner, their helper, and the administrator as a stranger to them

def idof(r):
    d = r.data
    if isinstance(d, str) and re.fullmatch(r'[0-9a-fA-F-]{36}', d):
        return d
    if isinstance(d, dict):
        for k in ('id', 'shareLinkId', 'conversationId', 'workItemId'):
            if d.get(k):
                return d[k]
    tail = r.headers.get('location', '').rstrip('/').split('/')[-1]
    return tail if re.fullmatch(r'[0-9a-fA-F-]{36}', tail) else None


def load_people():
    if os.path.exists(ACCOUNTS):
        return json.load(open(ACCOUNTS, encoding='utf-8'))
    stamp = secrets.token_hex(3)
    return {'stamp': stamp,
            # An administrator of its own, so a stored file can be registered into a library the
            # sweep removes - never the seed account's.
            'owner': {'email': f'api-sweep.owner-{stamp}@example.test', 'displayName': 'API sweep owner', 'role': 'Administrator',
                      'password': secrets.token_urlsafe(18)},
            'helper': {'email': f'api-sweep.helper-{stamp}@example.test', 'displayName': 'API sweep helper', 'role': 'Collaborator',
                       'password': secrets.token_urlsafe(18)}}


def save_people(people):
    with open(ACCOUNTS, 'w', encoding='utf-8') as f:
        json.dump({k: v for k, v in people.items() if not k.startswith('_')}, f, indent=1)


def sign(c, a):
    r = c.call('POST', '/api/v1/auth/login', {'email': a['email'], 'password': a['password'], 'rememberMe': False})
    if r.status != 200 and a.get('totpSecret'):
        r = c.call('POST', '/api/v1/auth/login', {'email': a['email'], 'password': a['password'], 'rememberMe': False,
                                                  'code': totp(a['totpSecret'])})
    record('setup', c.label, {'method': 'POST', 'path': '/api/v1/auth/login'}, '/api/v1/auth/login', r)
    if r.status != 200:
        raise SystemExit(f'sign-in as {c.label} answered {r.status} {r.code}')


TAXONOMY = {'technologies': 'technologyId', 'tools': 'toolId', 'tags': 'tagId', 'disciplines': 'disciplineId'}


def setup(admin, seed):
    people = load_people()
    stamp = people['stamp']
    users = items(admin.call('GET', '/api/v1/users').data)
    for who in ('owner', 'helper'):
        a = people[who]
        u = next((u for u in users if u.get('email') == a['email']), None)
        if u:
            a['id'] = u['id']
        else:
            r = admin.call('POST', '/api/v1/users', {k: a[k] for k in ('email', 'displayName', 'password', 'role')})
            record('setup', 'administrator', {'method': 'POST', 'path': '/api/v1/users'}, '/api/v1/users', r, note=who)
            if r.status != 201:
                raise SystemExit(f'could not make the {who} account: {r.status} {r.code} {r.detail}')
            a['id'] = idof(r) or next(u['id'] for u in items(admin.call('GET', '/api/v1/users').data) if u.get('email') == a['email'])
    save_people(people)
    owner, helper = Client('owner'), Client('helper')
    sign(owner, people['owner'])
    sign(helper, people['helper'])
    slug = f'api-sweep-{stamp}'
    mine = items(owner.call('GET', '/api/v1/portfolios').data)
    p = next((p for p in mine if p.get('slug') == slug), None)
    if p:
        pid = p['id']
    else:
        r = owner.call('POST', '/api/v1/portfolios', {'slug': slug, 'fullName': 'API Sweep', 'email': people['owner']['email']})
        if r.status != 201:
            raise SystemExit(f'could not make the throwaway portfolio: {r.status} {r.code} {r.detail}')
        pid = idof(r)
    people['portfolioId'] = pid
    save_people(people)
    owner.call('POST', f'/api/v1/portfolios/{pid}/collaborators', {'email': people['helper']['email']}, headers={'If-Match': '*'})
    throw = {'portfolioId': pid, 'slug': slug, 'portfolioSlug': slug, 'stamp': stamp, 'helperEmail': people['helper']['email'],
             'ownEmail': people['owner']['email'], 'password': people['owner']['password'], 'displayName': 'API sweep owner',
             'userId': people['helper']['id'], 'messageId': GHOST, 'credentialId': 'no-such-credential',
             'email': 'api-sweep.visitor@example.com', 'address': f'api-sweep.suppressed-{stamp}@example.test'}
    # The vocabulary is the instance's: the sweep makes two of each kind and works on those only.
    for kind, key in TAXONOMY.items():
        for n in (1, 2):
            name = f'Sweep {kind[:-1]} {stamp} {n}'
            body = {'name': name, 'slug': f'sweep-{kind[:4]}-{stamp}-{n}'}
            if kind == 'disciplines':
                body['order'] = 90 + n
            elif kind != 'tags':
                body['category'] = 'Other'
            r = admin.call('POST', f'/api/v1/{kind}', body)
            record('setup', 'administrator', {'method': 'POST', 'path': f'/api/v1/{kind}'}, f'/api/v1/{kind}', r)
            existing = idof(r) or first([t for t in items(admin.call('GET', f'/api/v1/{kind}').data) if t.get('name') == name])
            throw[key if n == 1 else key + '2'] = existing
    people.update({'_owner': owner, '_helper': helper})
    return throw, people


def rank(op):
    return {'GET': 1, 'PUT': 2, 'POST': 3, 'DELETE': 4}.get(op['method'], 5)


CREATES = [
    'POST /api/v1/media/upload', 'POST /api/v1/media', 'POST /api/v1/media/uploads', 'POST /api/v1/media/collections',
    'POST /api/v1/portfolios/{portfolioId}/themes', 'POST /api/v1/portfolios/{portfolioId}/work',
    'POST /api/v1/portfolios/{portfolioId}/presets', 'POST /api/v1/portfolios/{portfolioId}/pages',
    'POST /api/v1/portfolios/{portfolioId}/threads', 'POST /api/v1/portfolios/{portfolioId}/share-links',
    'POST /api/v1/portfolios/{portfolioId}/redirects', 'POST /api/v1/portfolios/{portfolioId}/feedback/import',
    'POST /api/v1/portfolios/{portfolioId}/notifications/push-subscriptions', 'POST /api/v1/work/{workItemId}/duplicate',
    'PUT /api/v1/media/uploads/{uploadId}/parts/{index}', 'POST /api/v1/media/uploads/{uploadId}/complete',
]
LATER = {'POST /api/v1/portfolios/{id}/unpublish', 'DELETE /api/v1/portfolios/{id}', 'POST /api/v1/auth/logout',
         'POST /api/v1/auth/sign-out-everywhere', 'DELETE /api/v1/users/me/email/pending',
         'POST /api/v1/work/{workItemId}/unpublish', 'POST /api/v1/work/{workItemId}/archive',
         'POST /api/v1/work/{workItemId}/restore', 'DELETE /api/v1/auth/two-factor',
         'POST /api/v1/auth/two-factor/recovery-codes', 'POST /api/v1/portfolios/{id}/collaborators',
         'DELETE /api/v1/portfolios/{id}/collaborators/{userId}'}


def refresh(c, ctx):
    """Ids that only exist once something has been written: revisions, blocks, the link's token."""
    g = lambda p: c.call('GET', p).data
    if ctx.get('workItemId'):
        wi = g(f'/api/v1/work/{ctx["workItemId"]}') or {}
        ctx['workSlug'] = wi.get('slug', ctx.get('workSlug'))
        blocks = [b for b in (wi.get('blocks') or []) if b.get('id')]
        if blocks:
            ctx['blockId'] = blocks[-1]['id']
        v = first(g(f'/api/v1/work/{ctx["workItemId"]}/revisions'))
        if v:
            ctx['workSnapshotId'] = v
    if ctx.get('themeId'):
        v = first(g(f'/api/v1/themes/{ctx["themeId"]}/revisions'))
        if v:
            ctx['themeSnapshotId'] = v
    v = first(g(f'/api/v1/portfolios/{ctx["portfolioId"]}/revisions'))
    if v:
        ctx['portfolioSnapshotId'] = v
    for l in items(g(f'/api/v1/portfolios/{ctx["portfolioId"]}/share-links')):
        if l.get('token'):
            ctx['token'] = l['token']
    p = g(f'/api/v1/portfolios/{ctx["portfolioId"]}') or {}
    if p.get('sections'):
        ctx['sectionKey'] = p['sections'][0].get('key')


def names_something(path):
    """A route whose path names a record somebody owns - the only kind a stranger can be refused on."""
    return any(n not in ('language', 'kind', 'lens', 'key', 'part', 'index') for n in re.findall(r'\{(\w+)\}', path))


def tiny_video():
    """A one-second clip drawn by ffmpeg, so a video's poster and captions can be tried for real."""
    out = os.path.join(AUDITS, 'api-sweep-clip.mp4')
    if not os.path.exists(out):
        os.system(f'ffmpeg -loglevel error -y -f lavfi -i color=c=0x1D4ED8:s=64x36:d=1 -c:v libx264 -pix_fmt yuv420p "{out}"')
    return open(out, 'rb').read() if os.path.exists(out) else None


def deeper_first(op):
    """Removals of a part before the whole it is part of."""
    return -op['path'].count('/')


def phase_owner(ops, admin, seed, throw, people):
    owner, helper = people['_owner'], people['_helper']
    opmap = {f"{o['method']} {o['path']}": o for o in ops}
    done = set()

    def do(phase, actor, c, key, ctx, body=Ellipsis, note='', extra=None, files=None):
        op = opmap[key]
        if not selected(op):
            return Resp(0, {}, '', 0)
        path = fill(op['path'], ctx) + query_for(op, ctx)
        b = valid_body(op, ctx, BODIES) if body is Ellipsis else body
        r = send(c, op, path, b, extra, files)
        if r.status == 429 and phase == 'visitor':
            wait = int(r.headers.get('retry-after', '0') or 0)
            if 0 < wait <= 150:
                time.sleep(wait + 1)
                r = send(c, op, path, b, extra, files)
        record(phase, actor, op, path, r, note)
        done.add((actor, key))
        if phase == 'stranger' and 200 <= r.status < 300:
            FINDINGS.append({'kind': 'stranger', 'phase': phase, 'actor': actor, 'route': key, 'path': path, 'status': r.status,
                             'code': r.code, 'detail': '', 'note': note,
                             'words': "the administrator reached a portfolio they do not own"})
        if phase == 'helper' and 200 <= r.status < 300 and key not in COLLABORATOR_MAY and not op['path'].startswith(SELF):
            FINDINGS.append({'kind': 'helper', 'phase': phase, 'actor': actor, 'route': key, 'path': path, 'status': r.status,
                             'code': r.code, 'detail': '', 'note': note,
                             'words': 'a Collaborator succeeded where docs/ROLES.md does not let them'})
        if phase == 'helper' and r.status == 401:
            FINDINGS.append({'kind': 'helper-401', 'phase': phase, 'actor': actor, 'route': key, 'path': path, 'status': r.status,
                             'code': r.code, 'detail': '', 'note': note, 'words': 'a signed-in Collaborator was told to sign in'})
        return r

    t = throw
    o = lambda key, ctx=None, **kw: do('owner', 'owner', owner, key, ctx or t, **kw)
    # ---- what the owner makes first
    t['mediaId'] = idof(o('POST /api/v1/media/upload')) or GHOST
    t['spareMediaId'] = idof(o('POST /api/v1/media/upload', note='a second file, to be deleted'))
    clip = tiny_video()
    if clip:
        t['videoId'] = idof(o('POST /api/v1/media/upload', note='a one-second clip',
                              files=({'altText': 'A blue second of video.'}, {'file': ('sweep.mp4', 'video/mp4', clip)})))
    t['recordMediaId'] = idof(o('POST /api/v1/media', note='a stored file registered'))
    t['uploadId'] = idof(o('POST /api/v1/media/uploads')) or GHOST
    o('PUT /api/v1/media/uploads/{uploadId}/parts/{index}')
    o('GET /api/v1/media/uploads/{uploadId}')
    t['partsMediaId'] = idof(o('POST /api/v1/media/uploads/{uploadId}/complete'))
    t['uploadId'] = idof(o('POST /api/v1/media/uploads', note='begun to be cancelled')) or GHOST
    for key, name in [('POST /api/v1/media/collections', 'collectionId'), ('POST /api/v1/portfolios/{portfolioId}/themes', 'themeId'),
                      ('POST /api/v1/portfolios/{portfolioId}/work', 'workItemId'), ('POST /api/v1/portfolios/{portfolioId}/presets', 'presetId'),
                      ('POST /api/v1/portfolios/{portfolioId}/pages', 'pageId'),
                      ('POST /api/v1/portfolios/{portfolioId}/redirects', 'redirectId'),
                      ('POST /api/v1/portfolios/{portfolioId}/feedback/import', 'feedbackId'),
                      ('POST /api/v1/portfolios/{portfolioId}/notifications/push-subscriptions', 'subscriptionId')]:
        t[name] = idof(o(key)) or GHOST
    link = o('POST /api/v1/portfolios/{portfolioId}/share-links')
    t['shareLinkId'] = idof(link) or GHOST
    if isinstance(link.data, dict) and link.data.get('token'):
        t['token'] = link.data['token']
    t['workSlug'] = f'api-sweep-{t["stamp"]}'
    t['pageSlug'] = f'sweep-{t["stamp"]}'
    t['threadSlug'] = f'sweep-{t["stamp"]}'
    t['redirectFrom'] = f'/sweep-{t["stamp"]}'
    t['draftId'] = idof(o('POST /api/v1/work/{workItemId}/duplicate')) or GHOST
    # A throughline needs two pieces read in two practices.
    o('PUT /api/v1/work/{workItemId}/disciplines', {**t, 'workItemId': t['draftId'], 'disciplineId': t.get('disciplineId2')},
      note='the copy filed under the second practice')
    t['threadId'] = idof(o('POST /api/v1/portfolios/{portfolioId}/threads')) or GHOST
    second = Client('owner, second device')
    sign(second, people['owner'])
    sessions = items(owner.call('GET', '/api/v1/auth/sessions').data)
    t['sessionId'] = next((x['id'] for x in sessions if not x.get('current') and not x.get('isCurrent')), GHOST)
    # Publishing needs a cover and a block.
    o('PUT /api/v1/work/{workItemId}/cover')
    o('PUT /api/v1/work/{workItemId}/blocks')
    if t.get('videoId'):
        o('PUT /api/v1/media/{mediaId}/poster', {**t, 'mediaId': t['videoId'], 'posterId': t['mediaId']}, note='a video takes a picture as its poster')
        o('POST /api/v1/media/{mediaId}/captions', {**t, 'mediaId': t['videoId']}, note='Georgian captions on the clip')
    refresh(owner, t)

    explicit = {'POST /api/v1/feedback/{feedbackId}/withdraw', 'POST /api/v1/feedback/{feedbackId}/moderate',
                'POST /api/v1/feedback/{feedbackId}/screen', 'POST /api/v1/feedback/{feedbackId}/handled',
                'POST /api/v1/feedback/{feedbackId}/reopen', 'POST /api/v1/feedback/{feedbackId}/answer',
                'POST /api/v1/portfolios/{id}/publish', 'POST /api/v1/work/{workItemId}/ready',
                'DELETE /api/v1/work/{workItemId}/ready', 'DELETE /api/v1/media/{mediaId}/captions/{language}'}
    mine = [x for x in ops if not is_public(x['method'], x['path'])
            and (not x['path'].startswith(ADMIN) or x['path'].startswith(SELF))
            and f"{x['method']} {x['path']}" not in LATER | explicit and ('owner', f"{x['method']} {x['path']}") not in done]

    def owner_pass(methods):
        for x in sorted([x for x in mine if x['method'] in methods], key=rank):
            key = f"{x['method']} {x['path']}"
            if ('owner', key) in done:
                continue
            if key == 'POST /api/v1/auth/two-factor':
                people['owner']['totpSecret'] = base64.b32encode(secrets.token_bytes(20)).decode().rstrip('=')
                save_people(people)
                t['totpSecret'] = people['owner']['totpSecret']
            r = o(key)
            if key.endswith('/cv/import') and isinstance(r.data, dict):
                t['cvDraft'] = r.data.get('draft', r.data)
            if key in ('PUT /api/v1/work/{workItemId}/slug', 'PUT /api/v1/work/{workItemId}/blocks', 'POST /api/v1/work/{workItemId}/blocks',
                       'PUT /api/v1/portfolios/{id}/sections'):
                refresh(owner, t)

    owner_pass({'GET', 'PUT'})
    refresh(owner, t)
    o('POST /api/v1/work/{workItemId}/publish')
    o('POST /api/v1/portfolios/{id}/publish')
    for _ in range(10):  # the revisions are written by the outbox, a moment after the publish
        time.sleep(2)
        refresh(owner, t)
        if t.get('workSnapshotId') and t.get('portfolioSnapshotId'):
            break
    for key in ('PUT /api/v1/work/{workItemId}/revisions/{snapshotId}/label', 'PUT /api/v1/themes/{themeId}/revisions/{snapshotId}/label',
                'PUT /api/v1/portfolios/{portfolioId}/revisions/{snapshotId}/label'):
        o(key, note='after the publish wrote a revision')
    o('POST /api/v1/work/{workItemId}/ready', {**t, 'workItemId': t['draftId']}, note='the copy, a draft, handed over')
    o('DELETE /api/v1/work/{workItemId}/ready', {**t, 'workItemId': t['draftId']}, note='and sent back')

    # ---- a visitor on the throwaway site, now that it is published
    visitor = Client('visitor')
    v = lambda key, ctx=None, **kw: do('visitor', 'visitor', visitor, key, ctx or t, **kw)
    question = v('POST /api/v1/public/portfolios/{portfolioId}/feedback')
    t['questionId'] = idof(question)
    reference = v('POST /api/v1/public/portfolios/{portfolioId}/feedback', body={
        'kind': 'Testimonial', 'authorName': 'Sweep Client', 'authorEmail': 'api-sweep.client@example.com',
        'body': 'Working with the sweep was calm and exact.', 'rating': 5, 'consentsToPublication': True}, note='a reference')
    t['referenceId'] = idof(reference)
    v('POST /api/v1/public/portfolios/{slug}/cv/request', extra={'X-Cv-Address': CV_ADDRESS})
    v('POST /api/v1/public/portfolios/{slug}/visits')
    t['sessionKey'] = secrets.token_hex(16)
    t['conversationId'] = idof(v('POST /api/v1/assistant/conversations')) or GHOST
    for key in ('POST /api/v1/assistant/conversations/{conversationId}/messages',
                'POST /api/v1/assistant/conversations/{conversationId}/messages/stream',
                'POST /api/v1/assistant/conversations/{conversationId}/confirm',
                'POST /api/v1/assistant/conversations/{conversationId}/reject',
                'POST /api/v1/assistant/conversations/{conversationId}/handoff',
                'GET /api/v1/assistant/conversations/{conversationId}'):
        v(key)
    o('GET /api/v1/portfolios/{portfolioId}/assistant/conversations/{conversationId}', note='the owner reads it')
    v('DELETE /api/v1/assistant/conversations/{conversationId}')
    for x in ops:
        if (is_public(x['method'], x['path']) and x['method'] != 'GET'
                and x['path'].startswith(('/api/v1/users', '/api/v1/telegram', '/api/v1/ops'))):
            v(f"{x['method']} {x['path']}")
    for x in ops:
        if is_public(x['method'], x['path']) and x['method'] == 'GET' and not x['path'].startswith('/api/v1/assistant/'):
            v(f"{x['method']} {x['path']}", note='the throwaway site')

    # ---- the owner answers what came in
    if t.get('referenceId'):
        o('POST /api/v1/feedback/{feedbackId}/screen', {**t, 'feedbackId': t['referenceId']}, note='a pending reference')
        o('POST /api/v1/feedback/{feedbackId}/moderate', {**t, 'feedbackId': t['referenceId']}, note='approved')
    if t.get('questionId'):
        q = {**t, 'feedbackId': t['questionId']}
        o('POST /api/v1/feedback/{feedbackId}/answer', q, note='a question answered')
        o('POST /api/v1/feedback/{feedbackId}/handled', q, note='and set aside')
        o('POST /api/v1/feedback/{feedbackId}/reopen', q, note='and opened again')
    owner_pass({'POST'})

    # ---- the helper: the throwaway's pieces, as a Collaborator
    h = dict(t)
    h.update({'ownEmail': people['helper']['email'], 'password': people['helper']['password'], 'displayName': 'API sweep helper'})
    r = do('helper', 'helper', helper, 'POST /api/v1/portfolios/{portfolioId}/work', h, body={
        'title': 'Helper draft', 'summary': 'A draft a Collaborator made.', 'slug': f'helper-{t["stamp"]}', 'start': '2024-01-01',
        'disciplineIds': [t['disciplineId']] if t.get('disciplineId') else []})
    h['workItemId'] = idof(r) or t['draftId']
    r = do('helper', 'helper', helper, 'POST /api/v1/media/upload', h)
    h['mediaId'] = idof(r) or t['mediaId']
    refresh(owner, h)
    theirs = [x for x in ops if not is_public(x['method'], x['path'])
              and f"{x['method']} {x['path']}" not in ('POST /api/v1/auth/logout', 'POST /api/v1/auth/sign-out-everywhere',
                                                        'POST /api/v1/auth/two-factor', 'PUT /api/v1/users/me/email')]
    for x in sorted(theirs, key=lambda x: (rank(x), deeper_first(x))):
        key = f"{x['method']} {x['path']}"
        if ('helper', key) in done:
            continue
        do('helper', 'helper', helper, key, h)
        if key in ('PUT /api/v1/work/{workItemId}/slug', 'PUT /api/v1/work/{workItemId}/blocks'):
            refresh(owner, h)
    do('helper', 'helper', helper, 'POST /api/v1/auth/sign-out-everywhere', h)
    do('helper', 'helper', helper, 'POST /api/v1/auth/logout', h)

    # ---- the administrator, a stranger to the throwaway portfolio
    for x in sorted(ops, key=lambda x: (rank(x), deeper_first(x))):
        key = f"{x['method']} {x['path']}"
        if (is_public(x['method'], x['path']) or x['path'].startswith(ADMIN) or x['path'].startswith(SELF)
                or key in NEVER or not names_something(x['path'])):
            continue
        do('stranger', 'administrator', admin, key, t)

    # ---- the administrator's own: accounts and the vocabulary (on what the sweep made). The
    # administrator is the seed account: its own account routes (/users/me) are never called here.
    for x in sorted([x for x in ops if x['path'].startswith(ADMIN) and not x['path'].startswith(SELF)
                     and f"{x['method']} {x['path']}" not in NEVER], key=rank):
        key = f"{x['method']} {x['path']}"
        if x['method'] == 'DELETE' or key.endswith('/merge') or key == 'POST /api/v1/users' or key.endswith('/suspend'):
            continue
        if key in ('POST /api/v1/technologies', 'POST /api/v1/tools', 'POST /api/v1/tags', 'POST /api/v1/disciplines',
                   'POST /api/v1/media'):
            continue    # made in setup, or above
        if key == 'POST /api/v1/suppressions':
            continue    # a suppression is lifted, never removed: it would stay on the seed's screen as history
        body = Ellipsis
        if key.endswith('/order'):
            kind = x['path'].split('/')[3]
            body = {'ids': [y['id'] for y in items(admin.call('GET', f'/api/v1/{kind}').data)]}
        do('administrator', 'administrator', admin, key, t, body=body)
    do('administrator', 'administrator', admin, 'POST /api/v1/users/{userId}/suspend', t)
    do('administrator', 'administrator', admin, 'POST /api/v1/users/{userId}/reactivate', t, note='after the suspension')
    do('administrator', 'administrator', admin, 'DELETE /api/v1/suppressions/{address}', t)

    # ---- the owner takes it all down again
    o('DELETE /api/v1/media/{mediaId}/captions/{language}', {**t, 'mediaId': t.get('videoId') or GHOST})
    o('POST /api/v1/feedback/{feedbackId}/withdraw')
    for key in ('POST /api/v1/work/{workItemId}/archive', 'POST /api/v1/work/{workItemId}/restore', 'POST /api/v1/work/{workItemId}/unpublish',
                'POST /api/v1/portfolios/{id}/unpublish'):
        o(key)
    o('DELETE /api/v1/media/{mediaId}', {**t, 'mediaId': t.get('spareMediaId') or GHOST}, note='an unused file')
    for x in sorted([x for x in ops if x['method'] == 'DELETE'], key=deeper_first):
        key = f"{x['method']} {x['path']}"
        if (not is_public(x['method'], x['path']) and not x['path'].startswith(ADMIN)
                and key not in ('DELETE /api/v1/portfolios/{id}', 'DELETE /api/v1/users/me/email/pending', 'DELETE /api/v1/auth/two-factor')
                and key not in explicit):
            o(key)
    o('POST /api/v1/work/{workItemId}/restore', note='out of the bin')
    for key in ('POST /api/v1/auth/two-factor/recovery-codes', 'DELETE /api/v1/auth/two-factor'):
        r = o(key)
        if key.startswith('DELETE') and 200 <= r.status < 300:
            people['owner'].pop('totpSecret', None)
            save_people(people)
    o('DELETE /api/v1/users/me/email/pending')
    o('DELETE /api/v1/portfolios/{id}/collaborators/{userId}')
    o('POST /api/v1/portfolios/{id}/collaborators')
    for kind, key in TAXONOMY.items():
        do('administrator', 'administrator', admin, f'POST /api/v1/{kind}/{{{key}}}/merge', t, body={'intoId': t[key + '2']})

    # Last, because it ends the owner's other sessions: a real change of password, and in again.
    fresh = people['owner']['password'] + '-2'
    r = o('POST /api/v1/auth/password', body={'newPassword': fresh, 'currentPassword': people['owner']['password']})
    # 2xx only: a call --only skipped answers 0, and the old password is still the one.
    if 200 <= r.status < 300:
        people['owner']['password'] = fresh
        save_people(people)
    owner.jar.clear()
    sign(owner, people['owner'])


def cleanup(admin, throw, people):
    owner = people.get('_owner')
    pid = people.get('portfolioId')
    if owner and pid:
        for p in items(owner.call('GET', '/api/v1/portfolios').data):
            if not str(p.get('slug', '')).startswith('api-sweep'):
                continue
            r = owner.call('DELETE', f'/api/v1/portfolios/{p["id"]}', headers={'If-Match': '*'})
            record('cleanup', 'owner', {'method': 'DELETE', 'path': '/api/v1/portfolios/{id}'}, f'/api/v1/portfolios/{p["id"]}', r)
        for m in items(owner.call('GET', '/api/v1/media?size=100').data):
            owner.call('DELETE', f'/api/v1/media/{m["id"]}', headers={'If-Match': '*'})
    for kind, key in TAXONOMY.items():
        for x in items(admin.call('GET', f'/api/v1/{kind}').data):
            if str(x.get('slug', '')).startswith('sweep-'):
                r = admin.call('DELETE', f'/api/v1/{kind}/{x["id"]}', headers={'If-Match': '*'})
                record('cleanup', 'administrator', {'method': 'DELETE', 'path': f'/api/v1/{kind}/{{{key}}}'}, f'/api/v1/{kind}/{x["id"]}', r)
    for x in items(admin.call('GET', '/api/v1/suppressions').data):
        a = x.get('address') if isinstance(x, dict) else None
        if a and a.startswith('api-sweep'):
            admin.call('DELETE', f'/api/v1/suppressions/{a}', headers={'If-Match': '*'})
    gone = True
    for who in ('owner', 'helper'):
        a = people.get(who, {})
        if a.get('id'):
            r = admin.call('DELETE', f'/api/v1/users/{a["id"]}', headers={'If-Match': '*'})
            record('cleanup', 'administrator', {'method': 'DELETE', 'path': '/api/v1/users/{userId}'}, f'/api/v1/users/{a["id"]}', r)
            gone = gone and r.status in (204, 404)
    if gone and os.path.exists(ACCOUNTS):
        os.remove(ACCOUNTS)


# ---------------------------------------------------------------------------------------------

def main():
    global CATALOGUE, BODIES
    os.makedirs(AUDITS, exist_ok=True)
    swagger, CATALOGUE, enums, ops = load_contract()
    BODIES = Bodies(swagger)
    guids = guid_params()
    print(f'{len(ops)} operations, {len(CATALOGUE)} codes in the catalogue')

    admin = Client('administrator')
    admin.sign_in(SEED_EMAIL, SEED_PASSWORD)
    portfolios = items(admin.call('GET', '/api/v1/portfolios').data)
    seed_portfolio = next(p for p in portfolios if p.get('slug') == 'onise')
    seed = discover(admin, seed_portfolio['id'], 'onise')
    me = admin.call('GET', '/api/v1/users/me').data or {}
    seed['userId'] = me.get('id')
    seed['sessionId'] = first(admin.call('GET', '/api/v1/auth/sessions').data)
    seed['messageId'] = first(admin.call('GET', '/api/v1/outbox?size=5').data)
    print('seed ids:', ', '.join(sorted(seed)))

    throw, people = setup(admin, seed)

    try:
        phase_anonymous(ops, seed, throw)
        print('anonymous done', len(CALLS))
        phase_seed_reads(ops, admin, seed)
        print('seed reads done', len(CALLS))
        phase_ghost(ops, admin, seed, guids)
        print('ghosts done', len(CALLS))
        phase_malformed(ops, admin, seed, guids)
        print('malformed done', len(CALLS))
        phase_owner(ops, admin, seed, throw, people)
        print('owner, helper and stranger done', len(CALLS))
    finally:
        if not KEEP:
            cleanup(admin, throw, people)
        report(ops)


def report(ops):
    with open(os.path.join(AUDITS, 'api-sweep.json'), 'w', encoding='utf-8') as f:
        json.dump({'calls': CALLS, 'findings': FINDINGS}, f, indent=1, ensure_ascii=False)
    by_kind = {}
    for x in FINDINGS:
        by_kind.setdefault(x['kind'], []).append(x)
    reached = {(c['method'], c['route']) for c in CALLS}
    ok = {(c['method'], c['route']) for c in CALLS if 200 <= c['status'] < 300}
    lines = ['# API sweep', '', f'{len(CALLS)} calls over {len(reached)} of {len(ops)} operations; '
             f'{len(ok)} answered success at least once. Findings: {len(FINDINGS)}.', '']
    statuses = {}
    for c in CALLS:
        statuses[c['status']] = statuses.get(c['status'], 0) + 1
    lines.append('Statuses: ' + ', '.join(f'{k}: {v}' for k, v in sorted(statuses.items())))
    lines.append('')
    never_ok = sorted(f'{m} {r}' for m, r in {(o['method'], o['path']) for o in ops} - ok)
    lines += ['## Operations that never answered success', ''] + [f'- {x}' for x in never_ok] + ['']
    for kind, xs in sorted(by_kind.items()):
        lines += [f'## {kind} ({len(xs)})', '']
        seen = set()
        for x in xs:
            sig = (x['route'], x['code'], x['words'][:80], x['note'])
            if sig in seen:
                continue
            seen.add(sig)
            lines.append(f"- `{x['route']}` [{x['phase']}/{x['actor']}{'/' + x['note'] if x['note'] else ''}] "
                         f"{x['status']} {x['code'] or ''}: {x['words']}")
        lines.append('')
    words = {}
    for c in CALLS:
        if c['code'] and c['status'] >= 400:
            words.setdefault((c['code'], c['detail']), 0)
            words[(c['code'], c['detail'])] += 1
    lines += ['## Every refusal seen, by code and sentence', '']
    for (code, detail), n in sorted(words.items(), key=lambda kv: kv[0][0]):
        lines.append(f'- `{code}` x{n}: {(detail or "")[:220]}')
    with open(os.path.join(AUDITS, 'api-sweep.md'), 'w', encoding='utf-8') as f:
        f.write('\n'.join(lines) + '\n')
    print(f'{len(CALLS)} calls, {len(FINDINGS)} findings -> audits/api-sweep.md')
    for kind, xs in sorted(by_kind.items()):
        print(f'  {kind}: {len(xs)}')


if __name__ == '__main__':
    sys.path.insert(0, HERE)
    main()
