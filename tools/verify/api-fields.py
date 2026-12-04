"""Every field the API answers with, against the front that should show or edit it.

For each schema a route answers with (through arrays, nested objects and allOf), every property
name is looked for in folio-app/src/app as something the code reads - `.name`, `name:` in a
template object, `['name']`, or `name` in a template expression. A property found nowhere is one
the API computes and sends that no screen uses: either a screen is missing a field, or the API
sends what nobody needs. Request bodies are the other direction: a property the API accepts that
no screen ever sends.

The match is by name, so it can only say "never mentioned", which is the useful half: a name the
front mentions elsewhere may still be missing from the screen that owns it.

usage: python3 api-fields.py [swagger.json]   -> audits/api-fields.md
"""
import json, os, re, sys, urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
APP = os.path.normpath(os.path.join(HERE, '..', '..', 'folio-app', 'src', 'app'))


def load():
    if len(sys.argv) > 1:
        return json.load(open(sys.argv[1]))
    with urllib.request.urlopen('http://localhost:5133/swagger/v1/swagger.json') as r:
        return json.load(r)


def front_text():
    parts = []
    for root, dirs, files in os.walk(APP):
        for f in files:
            if f.endswith(('.ts', '.html')) and f != 'schema.ts':
                parts.append(open(os.path.join(root, f), encoding='utf-8').read())
    return '\n'.join(parts)


def main():
    doc = load()
    schemas = doc['components']['schemas']
    text = front_text()

    def refs(s, seen):
        if not isinstance(s, dict):
            return
        if '$ref' in s:
            name = s['$ref'].split('/')[-1]
            if name not in seen:
                seen.add(name)
                refs(schemas[name], seen)
            return
        for k in ('items', 'additionalProperties'):
            if isinstance(s.get(k), dict):
                refs(s[k], seen)
        for x in s.get('allOf', []) + s.get('oneOf', []) + s.get('anyOf', []):
            refs(x, seen)
        for v in s.get('properties', {}).values():
            refs(v, seen)

    answered, accepted = {}, {}
    for path, verbs in doc['paths'].items():
        for verb, op in verbs.items():
            where = f'{verb.upper()} {path}'
            for code, resp in op.get('responses', {}).items():
                if code.startswith('2'):
                    for media in resp.get('content', {}).values():
                        seen = set()
                        refs(media.get('schema', {}), seen)
                        for n in seen:
                            answered.setdefault(n, set()).add(where)
            for media in op.get('requestBody', {}).get('content', {}).values():
                seen = set()
                refs(media.get('schema', {}), seen)
                for n in seen:
                    accepted.setdefault(n, set()).add(where)

    def mentioned(prop):
        return re.search(r'(?:\.|\?\.|\b)' + re.escape(prop) + r'\b', text) is not None

    lines = ['# Fields front to back', '']
    for title, table in (('Answered and never read by the front', answered),
                         ('Accepted and never sent by the front', accepted)):
        lines += [f'## {title}', '']
        total = 0
        for name in sorted(table):
            props = schemas[name].get('properties', {})
            missing = [p for p in props if not mentioned(p)]
            if missing:
                total += len(missing)
                routes = sorted(table[name])
                lines.append(f'- `{name}` ({len(routes)} route{"s" if len(routes) > 1 else ""}, '
                             f'e.g. {routes[0]}): ' + ', '.join(f'`{p}`' for p in missing))
        lines += ['', f'{total} properties.', '']
    out = os.path.join(HERE, 'audits', 'api-fields.md')
    os.makedirs(os.path.dirname(out), exist_ok=True)
    open(out, 'w', encoding='utf-8').write('\n'.join(lines))
    print('\n'.join(lines))


if __name__ == '__main__':
    main()
