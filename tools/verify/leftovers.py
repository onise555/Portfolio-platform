"""What the verify tools left behind on the verify instance, found by the names they give things,
and taken away again (VERIFY only).

A flow removes what it made, but one that dies part-way - the machine stopped, a step failed before
its own `finally` - can leave a piece on the front page or an account in the list. Every name a
tool gives starts with its own marker (Flow ..., flow-..., Dbg ..., api-sweep ...), so they can be
found without touching anything the seed made.

usage: py -3 leftovers.py          lists them
       py -3 leftovers.py --remove takes them away and lists what is left
"""
import sys
import flows

MARKS = ('flow piece', 'flow-piece', 'flow page', 'flow-page', 'flow tag', 'flow-photo', 'flow reader', 'flow referee',
         'cv for flow', 'flow person', 'flow-person', 'flow-', 'dbg piece', 'dbg api piece', 'api-sweep', 'probe-')


def marked(*texts):
    return any(m in (t or '').lower() for t in texts for m in MARKS)


def items(body):
    return body.get('items', []) if isinstance(body, dict) else (body or [])


def survey(ui, pid):
    found = []
    for w in items(ui.api('GET', f'/api/v1/portfolios/{pid}/work?size=200&sort=updated')['body']):
        if marked(w.get('title'), w.get('slug')):
            found.append(('piece', w['id'], f"{w['title']} ({w['state']})"))
    for w in items(ui.api('GET', f'/api/v1/portfolios/{pid}/work/bin')['body']):
        if marked(w.get('title'), w.get('slug')):
            found.append(('piece in the bin', w['id'], w['title']))
    for p in items(ui.api('GET', f'/api/v1/portfolios/{pid}/pages')['body']):
        if marked(p.get('title'), p.get('slug')):
            found.append(('page', p['id'], p['title']))
    for t in items(ui.api('GET', '/api/v1/tags')['body']):
        if marked(t.get('name')):
            found.append(('tag', t['id'], t['name']))
    for m in items(ui.api('GET', '/api/v1/media?size=200')['body']):
        if marked(m.get('title'), m.get('altText'), m.get('storageKey'), m.get('fileName')):
            found.append(('media', m['id'], m.get('altText') or m['storageKey']))
    for l in items(ui.api('GET', f'/api/v1/portfolios/{pid}/share-links')['body']):
        if marked(l.get('label')):
            found.append(('share link', l['id'], l['label']))
    for u in items(ui.api('GET', '/api/v1/users?size=200')['body']):
        if marked(u.get('email'), u.get('displayName')) and u.get('status') != 'Deleted':
            found.append(('account', u['id'], f"{u['email']} ({u['status']})"))
    return found


def remove(ui, kind, id_):
    if kind == 'piece':
        ui.api('POST', f'/api/v1/work/{id_}/unpublish')
        ui.api('DELETE', f'/api/v1/work/{id_}')
        return ui.api('DELETE', f'/api/v1/work/{id_}')['status']
    if kind == 'piece in the bin':
        return ui.api('DELETE', f'/api/v1/work/{id_}')['status']
    if kind == 'page':
        ui.api('POST', f'/api/v1/pages/{id_}/unpublish')
        return ui.api('DELETE', f'/api/v1/pages/{id_}')['status']
    if kind == 'tag':
        return ui.api('DELETE', f'/api/v1/tags/{id_}')['status']
    if kind == 'media':
        return ui.api('DELETE', f'/api/v1/media/{id_}')['status']
    if kind == 'share link':
        ui.api('POST', f'/api/v1/share-links/{id_}/revoke')
        return ui.api('DELETE', f'/api/v1/share-links/{id_}')['status']
    if kind == 'account':
        ui.api('POST', f'/api/v1/users/{id_}/suspend', {'reason': 'left behind by a verify tool'})
        return ui.api('DELETE', f'/api/v1/users/{id_}')['status']


def main():
    admin = flows.owner()
    try:
        admin.go('/admin')
        pid = flows.portfolio_id(admin)
        found = survey(admin, pid)
        print(f'{len(found)} left behind' + (':' if found else '.'))
        for kind, id_, name in found:
            print(f'  {kind}: {name}')
        if '--remove' in sys.argv and found:
            for kind, id_, name in found:
                print(f'  removing {kind} "{name}": {remove(admin, kind, id_)}')
            left = survey(admin, pid)
            print(f'{len(left)} left after removing' + ('' if not left else ': ' + ', '.join(n for _, _, n in left)))
    finally:
        admin.close()


if __name__ == '__main__':
    main()
