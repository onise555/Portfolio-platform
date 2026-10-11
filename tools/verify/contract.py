"""Does the front read what the API answers? Every typed call in folio-app (this.http.get<T>,
post<T>, put<T>, patch<T>, delete<T>) against the success response its route declares in the
generated schema (core/api/schema.ts, from the API's OpenAPI document).

The checks are the ones a type cannot make by itself, because a call's type is whatever the screen
wrote down:
- a route that answers a bare id (201 with a GUID string) read as an object - the screen then
  reads `.id` off a string and gets undefined (the way "Create the piece" broke);
- a route that answers nothing (204) read as a value;
- a route the schema does not know at all (a typo in the path, or a route that was removed);
- the method a route does not take.

usage: py -3 contract.py          -> audits/contract.md, and the findings printed
"""
import io, os, re, sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, '..', '..'))
APP = os.path.join(ROOT, 'folio-app', 'src', 'app')
SCHEMA = os.path.join(APP, 'core', 'api', 'schema.ts')

CALL = re.compile(r'this\.http\.(get|post|put|patch|delete)(?:<([^>(]*(?:<[^>]*>[^>(]*)*)>)?\(\s*`([^`]+)`', re.S)
BASE = re.compile(r'(?:readonly|const|let)\s+(\w+)\s*=\s*`([^`]+)`')


def schema_routes():
    """{(METHOD, template): {code: 'string'|'none'|'object'|'array'|'number'|'boolean'}}"""
    s = io.open(SCHEMA, encoding='utf-8').read()
    paths = s[s.index('export interface paths {'):s.index('export interface components')]
    ops = s[s.index('export interface operations {'):]
    routes = {}
    for m in re.finditer(r'\n    "(/api/v1/[^"]+)": \{(.*?)\n    \};', paths, re.S):
        path, body = m.group(1), m.group(2)
        for verb, op in re.findall(r'\n        (get|put|post|delete|patch): operations\["([^"]+)"\];', body):
            om = re.search(r'\n    ' + re.escape(op) + r': \{(.*?)\n    \};', ops, re.S)
            text = om.group(1) if om else ''
            resp = text[text.index('responses: {'):] if 'responses: {' in text else ''
            ok = {}
            for code, block in re.findall(r'\n            (2\d\d): \{(.*?)\n            \};', resp, re.S):
                cm = re.search(r'"application/json": ([^;]+);', block)
                if not cm:
                    # Another media type (application/schema+json, a file) is a body this script does not judge.
                    ok[code] = 'other' if 'content: {' in block else 'none'
                    continue
                t = cm.group(1).strip()
                ok[code] = t if t in ('string', 'number', 'boolean') else 'array' if t.endswith('[]') else 'object'
            routes[(verb.upper(), path)] = ok
    return routes


def segs(path):
    return [x for x in path.split('/') if x]


def fits(concrete, template, open_prefix):
    """Segment by segment: equal words, or a placeholder on either side. With an open prefix (a
    path built on a variable this script cannot read) only the end of the template has to fit."""
    c, t = segs(concrete), segs(template)
    if open_prefix:
        if len(c) > len(t):
            return False
        t = t[len(t) - len(c):]
    elif len(c) != len(t):
        return False
    return all(a == b or a == 'X' or b.startswith('{') for a, b in zip(c, t))


def normalise(url, bases):
    """`${this.base}/work/${id}/blocks?x=1` -> ('/api/v1/work/X/blocks', False); a path that starts
    with a variable this script cannot read -> (the rest, True). `bases` holds the template strings
    the file names (`base`, or a `const url = ...` above the call)."""
    url = url.split('?')[0]
    for _ in range(3):
        url = re.sub(r'^\$\{(?:this\.)?(\w+)\}', lambda m: bases.get(m.group(1), m.group(0)), url)
    # Whatever origin stands before /api/v1 is the server's; the route is the rest.
    if '/api/v1/' in url:
        url = url[url.index('/api/v1/'):]
    open_prefix = url.startswith('${')
    if open_prefix:
        url = re.sub(r'^\$\{[^}]*\}', '', url)
    url = re.sub(r'\$\{[^}]*\}', 'X', url)
    return url, open_prefix


def kind_of(ts_type):
    t = (ts_type or '').strip()
    if not t:
        return 'unknown'
    if t in ('void', 'unknown', 'null', 'undefined'):
        return 'none'
    if t in ('string', 'number', 'boolean'):
        return t
    if t.endswith('[]') or t.startswith(('Array<', 'ReadonlyArray<', 'readonly ')):
        return 'array'
    if '|' in t:
        return 'unknown'
    return 'object'


def main():
    routes = schema_routes()
    findings, seen = [], 0
    for dirpath, _, files in os.walk(APP):
        for f in files:
            if not f.endswith('.ts') or f.endswith('.spec.ts') or f == 'schema.ts':
                continue
            path = os.path.join(dirpath, f)
            src = io.open(path, encoding='utf-8').read()
            names = [(d.start(), d.group(1), d.group(2)) for d in BASE.finditer(src)]
            for m in CALL.finditer(src):
                verb, ts_type, url = m.group(1).upper(), m.group(2), m.group(3)
                # Each name as it was last given before this call.
                bases = {}
                for at, name, value in names:
                    if at < m.start() or name in ('base', 'root', 'apiBase'):
                        bases[name] = value
                concrete, open_prefix = normalise(url, bases)
                if not open_prefix and not concrete.startswith('/api/v1/'):
                    continue
                seen += 1
                line = src[:m.start()].count('\n') + 1
                where = (os.path.relpath(path, ROOT) + ':' + str(line)).replace(os.sep, '/')
                hits = [(v, tpl, ok) for (v, tpl), ok in routes.items() if fits(concrete, tpl, open_prefix)]
                if not hits:
                    findings.append((where, f'{verb} {concrete}', 'no such route in the API'))
                    continue
                same = [h for h in hits if h[0] == verb]
                if not same:
                    findings.append((where, f'{verb} {concrete}', 'the route takes ' + ', '.join(sorted({h[0] for h in hits})) + f', not {verb}'))
                    continue
                # The template that fits best: a word where the call has a word, a placeholder
                # where it has a variable (/work/bin for 'bin', /work/{id} for ${id}).
                def score(h):
                    c, t = segs(concrete), segs(h[1])
                    t = t[len(t) - len(c):] if open_prefix else t
                    return sum((a == 'X') == b.startswith('{') for a, b in zip(c, t))
                _, tpl, ok = max(same, key=score)
                answers = set(ok.values()) or {'none'}
                want = kind_of(ts_type)
                if want == 'unknown':
                    continue
                if want == 'none' or 'other' in answers:
                    continue
                if answers == {'none'}:
                    findings.append((where, f'{verb} {tpl}', f'answers nothing ({"/".join(ok) or "no 2xx"}) but is read as <{ts_type}>'))
                elif want not in answers:
                    findings.append((where, f'{verb} {tpl}', f'answers {"/".join(sorted(answers))} but is read as <{ts_type}>'))
    report = ['# The front against the API contract', '',
              f'{seen} typed calls to /api/v1 checked against {len(routes)} routes in core/api/schema.ts.', '']
    if findings:
        report += ['| Where | Call | Finding |', '| --- | --- | --- |'] + [f'| {w} | `{c}` | {x} |' for w, c, x in findings]
    else:
        report.append('Every call reads what its route answers.')
    io.open(os.path.join(HERE, 'audits', 'contract.md'), 'w', encoding='utf-8').write('\n'.join(report) + '\n')
    print('\n'.join(report))
    return 1 if findings else 0


if __name__ == '__main__':
    sys.exit(main())
