"""Regenerates folio/src/Folio.Application/Common/ErrorCatalogue.cs from source.

Reads every error code the way DocumentationRules.DistinctErrorCodes does - an inline
`new Error("code", ...)`, a declared `Error X = new("code", ...)`, a code handed to an enum or id
parser (`Mapping.ToEnum<T>(value, "code")`, `Enums<T>`, `Guids`), a local `Fail("code", ...)` and
`InUse("code", ...)` - and the message sent with it, with each interpolation hole shown as {value}.
A code the catalogue already has keeps its message - several were written by hand to cover every
place that raises the code - unless that message is broken (cut short, an unread expression, a
stray backslash) or the code is named after --reword; a new code takes the first message found.

usage: python3 api-catalogue.py [--check] [--reword code,code]   (--check writes nothing)
"""
import os, re, sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, '..', '..'))
SRC = os.path.join(ROOT, 'folio', 'src')
TARGET = os.path.join(SRC, 'Folio.Application', 'Common', 'ErrorCatalogue.cs')
CODE = r'([a-z][a-z0-9_]*\.[a-z][a-z0-9_]*)'

INLINE = re.compile(r'new Error\(\s*"' + CODE + r'"\s*,')
DECLARED = re.compile(r'\bError\s+\w+\s*=\s*new\(\s*"' + CODE + r'"\s*,')
PARSED = re.compile(r'\b(ToEnum|ToOptionalEnum|Enums)<([\w.]+)>\([^;]*?,\s*"' + CODE + r'"\s*\)')
IDS = re.compile(r'\bGuids\([^;]*?,\s*"' + CODE + r'"\s*\)')
FAIL = re.compile(r'\bFail\(\s*"' + CODE + r'"\s*,')
IN_USE = re.compile(r'\bInUse\(\s*"' + CODE + r'"\s*,')


def literal_at(text, i):
    """The C# string expression starting at i (literals joined by +), as the catalogue writes it."""
    out, n = [], len(text)
    while i < n:
        while i < n and text[i] in ' \t\r\n':
            i += 1
        interpolated = verbatim = False
        while i < n and text[i] in '$@':
            interpolated |= text[i] == '$'
            verbatim |= text[i] == '@'
            i += 1
        if i >= n or text[i] != '"':
            break
        i += 1
        part, depth = [], 0
        while i < n:
            ch = text[i]
            if interpolated and ch == '{':
                if text[i + 1:i + 2] == '{' and depth == 0:
                    part.append('{'); i += 2; continue
                depth += 1
                if depth == 1:
                    part.append('{value}')
                i += 1; continue
            if interpolated and ch == '}' and depth:
                depth -= 1; i += 1; continue
            if depth:
                if ch == '"':        # a string inside a hole
                    j = i + 1
                    while j < n and text[j] != '"':
                        j += 2 if text[j] == '\\' else 1
                    i = j + 1; continue
                i += 1; continue
            if ch == '\\' and not verbatim:
                nxt = text[i + 1]
                part.append({'n': '\n', 't': '\t', '"': '"', '\\': '\\'}.get(nxt, nxt)); i += 2; continue
            if ch == '"':
                if verbatim and text[i + 1:i + 2] == '"':
                    part.append('"'); i += 2; continue
                i += 1; break
            if interpolated and ch == '}' and text[i + 1:i + 2] == '}':
                part.append('}'); i += 2; continue
            part.append(ch); i += 1
        out.append(''.join(part))
        j = i
        while j < n and text[j] in ' \t\r\n':
            j += 1
        if j < n and text[j] == '+':
            i = j + 1
            continue
        break
    return ''.join(out) if out else None


def found():
    places = {}
    for root, dirs, files in os.walk(SRC):
        dirs[:] = [d for d in dirs if d not in ('bin', 'obj')]
        for name in files:
            if not name.endswith('.cs') or name == 'ErrorCatalogue.cs':
                continue
            text = open(os.path.join(root, name), encoding='utf-8').read()
            for rx in (INLINE, DECLARED, FAIL):
                for m in rx.finditer(text):
                    message = literal_at(text, m.end())
                    if message is None:
                        # A message chosen by a switch: the first of its arms speaks for it.
                        q = text.index('"', m.end())
                        message = literal_at(text, q - 1 if text[q - 1] in '$@' else q)
                    places.setdefault(m.group(1), []).append(message)
            for m in IN_USE.finditer(text):
                noun = m.group(1).split('.')[0]
                places.setdefault(m.group(1), []).append(
                    f'This {noun} is still used in {{value}} place(s); take it out of them first, then delete it.')
            for m in PARSED.finditer(text):
                enum = m.group(2).split('.')[-1]
                places.setdefault(m.group(3), []).append(f"'{{value}}' is not one of the {enum} values; send one of {{value}}.")
            for m in IDS.finditer(text):
                places.setdefault(m.group(1), []).append("'{value}' is not an id; send ids as GUIDs, separated by commas.")
    return places


def current():
    text = open(TARGET, encoding='utf-8').read()
    return {m.group(1): literal_at(text, m.end()) for m in re.finditer(r'new\("' + CODE + r'"\s*,', text)}, text


REWORD = set(sys.argv[sys.argv.index('--reword') + 1].split(',')) if '--reword' in sys.argv else set()


def main():
    places = found()
    had, text = current()
    entries = {}
    for code, messages in places.items():
        messages = [m for m in messages if m]
        if not messages:
            raise SystemExit(f'{code}: no message could be read at any of its places')
        kept = had.get(code)
        broken = kept is not None and ('{string.' in kept or '\\' in kept or not kept.rstrip().endswith(('.', '?')))
        entries[code] = kept if kept is not None and not broken and code not in REWORD else messages[0]
    added = sorted(set(entries) - set(had))
    gone = sorted(set(had) - set(entries))
    changed = sorted(c for c in entries if c in had and had[c] != entries[c])
    print(f'{len(entries)} codes: {len(added)} added, {len(gone)} gone, {len(changed)} reworded')
    for c in added:
        print('  +', c, '|', entries[c])
    for c in gone:
        print('  -', c)
    for c in changed:
        print('  ~', c, '|', had[c], '->', entries[c])
    if '--check' in sys.argv:
        return
    esc = lambda s: s.replace('\\', '\\\\').replace('"', '\\"')
    body = ''.join(f'        new("{c}", "{esc(entries[c])}"),\n' for c in sorted(entries))
    start = text.index('    public static readonly IReadOnlyList<Entry> All = new Entry[]\n    {\n') + \
        len('    public static readonly IReadOnlyList<Entry> All = new Entry[]\n    {\n')
    end = text.index('    };\n}', start)
    open(TARGET, 'w', encoding='utf-8', newline='\n').write(text[:start] + body + text[end:])


if __name__ == '__main__':
    main()
