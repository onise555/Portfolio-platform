"""Summarise a deep-sweep tag: each finding once, with where it was seen.
   python3 global-summ.py <tag> [kind,kind]"""
import json, glob, sys, collections, os
tag = sys.argv[1]
kinds = set(sys.argv[2].split(',')) if len(sys.argv) > 2 else None
here = os.path.dirname(os.path.abspath(__file__))
seen = collections.OrderedDict()
broken = collections.OrderedDict()
for f in sorted(glob.glob(os.path.join(here, 'audits', f'{tag}-*-*.json'))):
    theme, width = os.path.basename(f)[len(tag) + 1:-5].split('-')
    for route, rec in json.load(open(f)).items():
        if not isinstance(rec, dict): continue
        for b in rec.get('broken', []):
            broken.setdefault(b, []).append(f'{route} {width} {theme}')
        for x in rec.get('deep', []):
            if kinds and x['kind'] not in kinds: continue
            k = (x['kind'], x['host'], x['sel'].split(' > ')[-1], x['text'][:30], x['detail'])
            seen.setdefault(k, []).append(f'{route} {width} {theme}')
by = collections.Counter(k[0] for k in seen)
print('deep kinds:', dict(by), ' broken:', len(broken))
for k, w in seen.items():
    print(' | '.join(k), '|', len(w), '|', ', '.join(sorted(set(w)))[:160])
if not kinds or 'broken' in kinds:
    for b, w in broken.items():
        print('BROKEN', b, '|', len(w), '|', ', '.join(sorted(set(w)))[:160])
