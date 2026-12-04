"""The deep sweep's findings, grouped: one line per kind of problem and the element it is on,
with how many pages and which widths and themes show it, worst first. What to fix, in the order
it pays off - a rule on one component that fails on fifty pages is one fix.

usage: py -3 deep-groups.py [tag ...]      (default: deep-light deep-dark)  -> audits/deep-groups.md
"""
import collections, glob, io, json, os, re, sys

HERE = os.path.dirname(os.path.abspath(__file__))


def tail(sel, n=3):
    parts = [p.strip() for p in sel.split('>')]
    return ' > '.join(parts[-n:])


def shape(detail):
    """'control 36x36' and 'control 43x44' are one finding; numbers vary by page."""
    return re.sub(r'\d+(\.\d+)?', '#', detail or '')


def main():
    tags = sys.argv[1:] or ['deep-light', 'deep-dark']
    groups = collections.defaultdict(lambda: {'n': 0, 'pages': set(), 'where': set(), 'eg': None})
    for tag in tags:
        for f in glob.glob(os.path.join(HERE, 'audits', f'{tag}-*-*.json')):
            m = re.search(r'-(light|dark)-(\d+)\.json$', f)
            theme, width = m.group(1), m.group(2)
            for path, r in json.load(io.open(f, encoding='utf-8')).items():
                for x in r.get('deep') or []:
                    key = (x['kind'], tail(x.get('sel', '')), shape(x.get('detail', '')))
                    g = groups[key]
                    g['n'] += 1; g['pages'].add(path); g['where'].add(f'{width}{theme[0]}')
                    g['eg'] = g['eg'] or (path, x.get('detail', ''), x.get('text', ''))
    rows = sorted(groups.items(), key=lambda kv: (-len(kv[1]['pages']), -kv[1]['n']))
    out = ['# Deep sweep, grouped', '', f'{sum(g["n"] for g in groups.values())} findings in {len(groups)} groups.', '',
           '| Kind | Element | Detail | Pages | Where | Example |', '| --- | --- | --- | --- | --- | --- |']
    for (kind, el, detail), g in rows:
        eg = g['eg']
        out.append(f'| {kind} | `{el}` | {detail} | {len(g["pages"])} | {" ".join(sorted(g["where"]))} | {eg[0]} {eg[1]} {str(eg[2])[:30]} |')
    io.open(os.path.join(HERE, 'audits', 'deep-groups.md'), 'w', encoding='utf-8').write('\n'.join(out) + '\n')
    print('\n'.join(out[:2] + out[2:3]))
    for (kind, el, detail), g in rows[:70]:
        print(f'{len(g["pages"]):3}p {g["n"]:4} {kind:9} {el[-75:]:75} {detail[:28]:28} {" ".join(sorted(g["where"]))}')


if __name__ == '__main__':
    main()
