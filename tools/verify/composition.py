"""The composition engine, end to end: what the owner composes for a section is what a visitor sees.

Each case gives one section a design - a layout primitive with its options, a card shell, a style,
a motion, a responsive change, a narrower set of pieces - through the owner API, exactly as the
admin's Layout screen saves it; then a visitor's browser opens the page the section is drawn on, at
375, 820 and 1280, and measures what the engine drew: the grid's columns, the carousel's controls
and snap, the marquee's drift and its pause, the scene's depth, the sticky items, the card's frame
and its slots, the style's box, the motion's animations (and their reduced-motion fallback), and on
every page and width that nothing spills sideways, no item collapses to nothing and the console is
quiet. One case drives the admin's own form instead: Layout -> Edit -> Design -> Layout -> Grid,
"Save order", and the page shows it; "None", "Save order", and it is gone.

The sections are read before the first change and written to audits/composition-backup.json; every
case takes its design off again, and the end puts the list back as it was. A run that died part-way
is put right with --restore.

usage: py -3 composition.py [case ...]       -> audits/composition.md, audits/composition/*.jpg
       py -3 composition.py --restore         -> the sections as the backup holds them
"""
import base64, io, json, os, sys, time
from ui import UI, Flop
import sweep

HERE = os.path.dirname(os.path.abspath(__file__))
AUDITS = os.path.join(HERE, 'audits')
SHOTS = os.path.join(AUDITS, 'composition')
BACKUP = os.path.join(AUDITS, 'composition-backup.json')
WIDTHS = (375, 820, 1280)
PARTS = ('layout', 'motion', 'style', 'card')
KEEP = ('kind', 'key', 'order', 'isVisible', 'title', 'filter', 'lens', 'faces')

# --- specs, as the admin's forms write them ---------------------------------------------------

def grid(columns=3, gap=24, auto_fit=True, dense=False, spans=()):
    return {'columns': columns, 'gapPx': gap, 'autoFit': auto_fit, 'flowDense': dense, 'spanRules': list(spans)}


def span(index, columns=2, rows=1, aspect=None):
    return {'index': index, 'columnSpan': columns, 'rowSpan': rows, 'aspect': aspect}


CAROUSEL = {'axis': 'Horizontal', 'loop': False, 'snapAlign': 'Start', 'perspectivePx': 0, 'depth': 0, 'autoplayMs': None,
            'dragInertia': 0.5, 'tiltDeg': 0, 'wheel': 'ScrollPage', 'reflection': False, 'floorShadow': True, 'dimBack': 0.55, 'frontScale': 1}
SCENE = {'fov': 50, 'parallaxDepth': 0.4, 'layerCount': 3, 'cameraDistance': 600, 'lights': []}


def layout(primitive, grid_=None, carousel=None, scene=None, sticky=None, responsive=()):
    return {'primitive': primitive, 'grid': grid_, 'carousel': carousel, 'scene': scene, 'sticky': sticky, 'responsive': list(responsive)}


def track(prop, start, end, ms=400, delay=0):
    return {'property': prop, 'durationMs': ms, 'delayMs': delay,
            'keyframes': [{'at': 0, 'value': start, 'easing': {'kind': 'Standard', 'bezier': None, 'spring': None}}, {'at': 1, 'value': end, 'easing': None}]}


def motion(trigger, tracks, fallback=None, stagger=None, scroll=None):
    return {'trigger': trigger, 'tracks': tracks, 'stagger': stagger, 'scroll': scroll, 'reducedMotionFallback': fallback}


def fade(trigger='OnInView', ms=400):
    return motion(trigger, [track('Opacity', 0, 1, ms)])


def rise(trigger='OnInView', ms=400):
    """A fade with a lift: it moves, so the domain asks for the fade alone under reduced motion."""
    return motion(trigger, [track('Opacity', 0, 1, ms), track('TranslateY', 16, 0, ms)], fallback=fade(trigger, ms),
                  stagger={'stepMs': 60, 'from': 'First', 'order': 'Sequential'})


def style(**set_):
    s = {'tag': 'Div', 'fontStep': None, 'textRole': None, 'backgroundRole': None, 'paddingStep': None, 'marginStep': None,
         'radiusStep': None, 'shadowStep': None, 'maxWidthPx': None, 'align': None}
    s.update(set_)
    return s


def card(shell, slots=('Media', 'Title', 'Summary', 'Tags', 'Meta', 'Actions'), aspect=(4, 3), fit='Cover', sizing=(240, 480), **more):
    c = {'shell': shell, 'aspect': {'width': aspect[0], 'height': aspect[1]} if aspect else None, 'mediaFit': fit, 'slots': list(slots),
         'sizing': {'minPx': sizing[0], 'maxPx': sizing[1]} if sizing else None, 'enter': None, 'hover': None, 'press': None, 'titleFontStep': None}
    c.update(more)
    return c

# --- what the page drew -------------------------------------------------------------------------

MEASURE = r"""(async (key) => {
  const head = key === '@bio' ? null : document.getElementById('section-' + key);
  const host = key === '@bio' ? document.querySelector('.bio') : head ? head.closest('[role]') : null;
  if (!host) return { missing: true, overflow: document.documentElement.scrollWidth - innerWidth };
  host.scrollIntoView({ block: 'start' });
  // What enters with the scroll has its moment to arrive, as it would for a reader.
  await new Promise(r => setTimeout(r, 1200));
  const cs = getComputedStyle(host);
  const hr = host.getBoundingClientRect();
  const lists = key === '@bio' ? [host] : [...host.querySelectorAll('.spec-items')];
  const items = lists[0] || null;
  const ics = items && getComputedStyle(items);
  const kids = lists.flatMap(l => [...l.children]).filter(k => !k.classList.contains('section__empty'));
  const k0 = kids[0], kcs = k0 && getComputedStyle(k0);
  const frame = k0 && (k0.tagName === 'FOLIO-WORK-CARD' ? k0.querySelector('.card') : k0);
  const fcs = frame && getComputedStyle(frame);
  const cols = v => (!v || v === 'none') ? 0 : v.split(' ').filter(Boolean).length;
  const scrolls = items && (/(auto|scroll)/.test(ics.overflowX) || /(auto|scroll)/.test(ics.overflowY) || ics.animationName !== 'none');
  const shown = el => { const r = el.getBoundingClientRect(); return r.width > 0 && r.height > 0 && getComputedStyle(el).display !== 'none'; };
  const slot = sel => { const el = host.querySelector(sel); return el ? shown(el) : null; };
  const ctl = host.querySelector('.flay__controls');
  return {
    tag: host.tagName.toLowerCase(), role: host.getAttribute('role'), spec: [...host.classList].find(c => c.startsWith('fspec-')) || null,
    host: { bg: cs.backgroundColor, bgImage: cs.backgroundImage !== 'none', padding: cs.paddingTop, radius: cs.borderTopLeftRadius,
            shadow: cs.boxShadow !== 'none', align: cs.textAlign, maxWidth: cs.maxWidth, fontSize: cs.fontSize, width: Math.round(hr.width),
            position: cs.position, top: cs.top },
    items: !items ? null : { display: ics.display, cols: cols(ics.gridTemplateColumns), flow: ics.gridAutoFlow, direction: ics.flexDirection,
            columnCount: ics.columnCount, columnWidth: ics.columnWidth, overflowX: ics.overflowX, overflowY: ics.overflowY, snap: ics.scrollSnapType,
            animation: ics.animationName, playState: ics.animationPlayState, perspective: ics.perspective, scrollable: items.scrollWidth - items.clientWidth,
            n: kids.length, colWidth: k0 ? Math.round(k0.getBoundingClientRect().width) : 0, width: items.clientWidth },
    // null, not undefined, when no item is drawn yet: the key stays, and the check says what is wrong.
    first: !k0 ? null : { position: kcs.position, top: kcs.top, transform: kcs.transform !== 'none', columnEnd: kcs.gridColumnEnd, snapAlign: kcs.scrollSnapAlign,
            animations: k0.getAnimations().length, opacity: kcs.opacity,
            moves: [...new Set(k0.getAnimations().flatMap(a => a.effect ? a.effect.getKeyframes().flatMap(f => Object.keys(f)) : []))]
                     .filter(k => !['offset', 'easing', 'composite', 'computedOffset'].includes(k)),
            frame: fcs && { border: fcs.borderTopWidth, shadow: fcs.boxShadow !== 'none', backdrop: fcs.backdropFilter !== 'none', bg: fcs.backgroundColor, padding: fcs.paddingTop } },
    slots: { summary: slot('.card__summary, [data-slot=summary], .row__text, .quote__body, .skills__note'),
             media: slot('.card__media, [data-slot=media], .row__logo, .skills__mark'),
             actions: slot('.card__more, [data-slot=actions], .row__external'),
             metaLine: slot('.card__meta') },
    ring: !!host.querySelector('folio-ring'),
    controls: ctl && { hidden: ctl.hidden, buttons: [...ctl.querySelectorAll('button')].map(b => (b.getAttribute('aria-label') || '?') + (b.disabled ? ' (off)' : '')),
            status: (ctl.querySelector('.flay__status') || {}).textContent || '' },
    spill: scrolls ? 0 : kids.filter(k => { const r = k.getBoundingClientRect(); return r.width > 0 && (r.right > hr.right + 1.5 || r.left < hr.left - 1.5); }).length,
    collapsed: kids.filter(k => { const r = k.getBoundingClientRect(); return getComputedStyle(k).display !== 'none' && (r.width < 1 || r.height < 1); }).length,
    narrowest: kids.length ? Math.round(Math.min(...kids.map(k => k.getBoundingClientRect().width).filter(w => w > 0))) : 0,
    overflow: document.documentElement.scrollWidth - innerWidth,
    rect: { x: Math.max(0, hr.left + scrollX), y: Math.max(0, hr.top + scrollY), w: hr.width, h: Math.min(hr.height, 2400) }
  };
})"""


class Run:
    def __init__(self):
        self.out, self.problems = [], []
        self.admin = UI(9470)
        ok = sweep.login(self.admin.ch)
        if ok is not True:
            raise Flop(f'the seed owner did not sign in ({ok})')
        mine = self.admin.api('GET', '/api/v1/portfolios')['body']
        mine = mine.get('items', mine) if isinstance(mine, dict) else mine
        self.pid = next(p['id'] for p in mine if p.get('slug') == 'onise')
        self.visitor = UI(9471)

    def close(self):
        self.admin.close()
        self.visitor.close()

    # --- the sections, through the owner API --------------------------------------------------

    def sections(self):
        r = self.admin.api('GET', f'/api/v1/portfolios/{self.pid}')
        if r['status'] != 200:
            raise Flop(f'the portfolio could not be read ({r["status"]})')
        return sorted(r['body']['content']['sections'], key=lambda s: s['order'])

    def put(self, sections, design=None, extra=()):
        """The whole list, as the Layout screen saves it: a design for some keys; every other section with its own."""
        design = design or {}
        body = []
        for s in list(sections) + list(extra):
            x = {k: s.get(k) for k in KEEP}
            for part in PARTS:
                x[part] = design[s['key']].get(part) if s['key'] in design else s.get(part)
            if 'filter' in design.get(s['key'], {}):
                x['filter'] = design[s['key']]['filter']
            body.append(x)
        for i, x in enumerate(body):
            x['order'] = i
        r = self.admin.api('PUT', f'/api/v1/portfolios/{self.pid}/sections', {'sections': body})
        return r

    def first_facet(self):
        """A kind of work the published pieces have: what a narrowed band is narrowed to."""
        r = self.admin.api('GET', '/api/v1/public/portfolios/onise/work?page=1&size=24')
        items = r['body'].get('items', []) if isinstance(r['body'], dict) else []
        facets = [f for i in items for f in (i.get('facets') or [])]
        if not facets:
            raise Flop('no published piece has a kind to narrow a band to')
        return max(set(facets), key=facets.count)

    def reset(self, before):
        """The list as it was, part for part: a part the API reads as "keep" when absent is taken off by its own request."""
        r = self.put(before)
        if r['status'] != 204:
            raise Flop(f'the sections could not be put back: {r["status"]} {r["body"]}')
        # Only the parts a case left on: every request is an event the outbox has to deliver, and
        # a reset that asked for every part of every section raised hundreds for nothing.
        now = {s['key']: s for s in self.sections()}
        for s in before:
            for part in PARTS:
                if not s.get(part) and now.get(s['key'], {}).get(part):
                    d = self.admin.api('DELETE', f'/api/v1/portfolios/{self.pid}/sections/{s["key"]}/{part}')
                    if d['status'] not in (204, 404):
                        raise Flop(f'taking the {part} off "{s["key"]}" answered {d["status"]} {d["body"]}')

    # --- the visitor --------------------------------------------------------------------------

    def look(self, page, key, width, reduced=False, dark=False, settle=3.0):
        v = self.visitor
        v.ch.call('Emulation.setEmulatedMedia', features=[{'name': 'prefers-reduced-motion', 'value': 'reduce' if reduced else 'no-preference'},
                                                          {'name': 'prefers-color-scheme', 'value': 'dark' if dark else 'light'}])
        v.ch.set_width(width, 900)
        v.js('window.__errs = []')
        v.go(page, settle)
        # The night is the reader's choice, kept in the browser (ThemeModeStore): chosen as a reader does.
        if v.js("document.documentElement.getAttribute('data-theme') === 'dark'") != dark:
            choose = "localStorage.setItem('folio-theme', 'dark')" if dark else "localStorage.removeItem('folio-theme')"
            v.js(f'(() => {{ try {{ {choose}; }} catch {{}} return 1; }})()')
            v.go(page, settle)
        # A page compiled for the first time, or slow to read, is waited for - up to its section.
        sel = '.bio' if key == '@bio' else f'#section-{key}'
        try:
            v.wait(f'the section {key}', f"!!document.querySelector({json.dumps(sel)})", 20)
        except Flop:
            pass  # measured as missing, and said so
        m = v.js(f'({MEASURE})({json.dumps(key)})')
        time.sleep(0.6)
        m['errors'] = [e for e in v.errors() if 'favicon' not in e]
        return m

    def shot(self, name, m):
        if not m or m.get('missing'):
            return
        r = m['rect']
        try:
            data = self.visitor.ch.call('Page.captureScreenshot', format='jpeg', quality=80, captureBeyondViewport=True,
                                        clip={'x': r['x'], 'y': r['y'], 'width': max(r['w'], 1), 'height': max(r['h'], 1), 'scale': 1})['data']
            with open(os.path.join(SHOTS, name + '.jpg'), 'wb') as f:
                f.write(base64.b64decode(data))
        except Exception as e:  # a picture is a convenience; the measurements are the verdict
            self.out.append(f'  (no picture of {name}: {e})')

    def flag(self, case, width, text):
        self.problems.append(f'{case} @{width}: {text}')

# --- the cases ------------------------------------------------------------------------------------
# Each: the page, the section's key, its kind when the case adds the section, the design, and what
# must be true of the measurements at each width (a list of failures, empty when it holds).

def common(m, width, designed=True):
    bad = []
    if m.get('missing'):
        return ['the section is not on the page']
    if m['overflow'] > 1:
        bad.append(f'the page scrolls sideways by {m["overflow"]}px')
    if m['spill']:
        bad.append(f'{m["spill"]} item(s) reach outside the section')
    if m['collapsed']:
        bad.append(f'{m["collapsed"]} item(s) drawn with no size')
    if designed and not m.get('spec') and m.get('tag') != 'div':
        bad.append('the section carries no composed class: its design was not applied')
    if m['errors']:
        bad.append('console: ' + ' | '.join(m['errors'][:2]))
    return bad


def legible(m, width, least=140):
    """No item squeezed below a readable width (a phone's column is 335 wide)."""
    n = m['narrowest']
    return [f'items squeezed to {n}px'] if n and n < min(least, width - 60) else []


def check_grid(cols, gap=16, adapts=True, least=192):
    """A grid of `cols`; one that adapts has as many as fit at `least` wide each, never fewer, never more."""
    def check(m, width):
        bad = legible(m, width) if adapts else []
        it = m['items'] or {}
        if it.get('display') != 'grid':
            bad.append(f'the items are {it.get("display")}, not a grid')
            return bad
        want = cols if not adapts else max(1, min(cols, (it.get('width', 0) + gap) // (least + gap)))
        if it.get('cols') != want:
            bad.append(f'{it.get("cols")} columns in {it.get("width")}px, not {want}')
        return bad
    return check


def check_masonry(m, width):
    it = m['items'] or {}
    bad = legible(m, width)
    if it.get('columnCount') in (None, 'auto') and it.get('columnWidth') in (None, 'auto'):
        bad.append('no columns: not a masonry')
    return bad


def check_split(m, width):
    it = m['items'] or {}
    bad = legible(m, width)
    if width >= 1280 and it.get('cols') != 2:
        bad.append(f'{it.get("cols")} columns, not the split\'s two')
    if width <= 375 and it.get('cols', 0) > 1:
        bad.append(f'{it.get("cols")} columns on a phone')
    return bad


def check_stack(m, width):
    it = m['items'] or {}
    return [] if it.get('display') == 'flex' and it.get('direction') == 'column' else [f'the items are {it.get("display")} {it.get("direction")}, not a stack']


def check_carousel(m, width):
    it, c = m['items'] or {}, m['controls']
    bad = []
    if it.get('overflowX') not in ('auto', 'scroll') or 'x' not in (it.get('snap') or ''):
        bad.append(f'not a scroll-snapped strip (overflow {it.get("overflowX")}, snap {it.get("snap")})')
    if it.get('scrollable', 0) > 1:
        if not c or c['hidden']:
            bad.append('a strip that scrolls has no controls')
        elif not any('Next' in b for b in c['buttons']) or not any('Previous' in b for b in c['buttons']):
            bad.append(f'controls without Previous and Next: {c["buttons"]}')
        elif ' of ' not in c['status']:
            bad.append(f'no position ("1 of N"): "{c["status"]}"')
    return bad


def check_marquee(reduced):
    def check(m, width):
        it, c = m['items'] or {}, m['controls']
        if reduced:
            return [] if it.get('animation') == 'none' else ['still drifting under reduced motion']
        bad = []
        if it.get('animation') in (None, 'none'):
            bad.append('the strip does not move')
        if not c or not any('Pause' in b for b in c['buttons']):
            bad.append('no pause button for a strip that moves on its own (WCAG 2.2.2)')
        return bad
    return check


def check_scene(m, width):
    it = m['items'] or {}
    bad = legible(m, width)
    if it.get('perspective') in (None, 'none'):
        bad.append('no perspective: not a scene')
    return bad


def check_sticky(m, width):
    f = m['first'] or {}
    return [] if f.get('position') == 'sticky' else [f'the items are {f.get("position")}, not sticky']


def check_responsive(m, width):
    it = m['items'] or {}
    if width < 1024:
        return [] if it.get('display') == 'flex' else [f'below 1024 the base stack should hold, got {it.get("display")}']
    return [] if it.get('display') == 'grid' and it.get('cols') == 3 else [f'from 1024 a grid of three, got {it.get("display")} x{it.get("cols")}']


def check_card(shell, summary_shown=True):
    def check(m, width):
        f = (m['first'] or {}).get('frame') or {}
        bad = []
        framed = shell in ('Flat', 'Elevated', 'Outlined', 'Glass')
        if shell == 'Outlined' and f.get('border') in (None, '0px'):
            bad.append('Outlined without an outline')
        if shell == 'Elevated' and not f.get('shadow'):
            bad.append('Elevated without a shadow')
        if shell == 'Glass' and not f.get('backdrop'):
            bad.append('Glass without the blur behind it')
        if shell == 'Bare' and (f.get('shadow') or f.get('border') not in (None, '0px')):
            bad.append('Bare with a frame')
        if framed and shell != 'Outlined' and f.get('padding') in (None, '0px') and f.get('bg') not in (None, 'rgba(0, 0, 0, 0)'):
            bad.append(f'a {shell} card with its words against the frame (padding 0)')
        if framed and shell == 'Outlined' and f.get('padding') in (None, '0px'):
            bad.append('an Outlined card with its words against the line (padding 0)')
        s = m['slots']['summary']
        if summary_shown is False:
            if s:
                bad.append('the summary is shown though the card keeps only Media and Title')
            if m['slots'].get('actions'):
                bad.append('"Read the case study" is shown though the card keeps no Actions')
            if m['slots'].get('metaLine'):
                bad.append('the meta line keeps its room though the card keeps no Meta')
        return bad
    return check


def check_style(m, width):
    h = m['host']
    bad = []
    if h['bg'] in ('rgba(0, 0, 0, 0)', 'transparent'):
        bad.append('no background: backgroundRole Surface not applied')
    if h['padding'] in ('0px',):
        bad.append('no padding: paddingStep not applied')
    if h['radius'] in ('0px',):
        bad.append('no radius: radiusStep not applied')
    if m['role'] != 'complementary':
        bad.append(f'role {m["role"]}, not the Aside tag\'s complementary')
    return bad


def check_motion(reduced):
    def check(m, width):
        f = m['first'] or {}
        bad = []
        if f.get('opacity') not in ('1', None):
            bad.append(f'the first item rests at opacity {f.get("opacity")} after it came into view')
        moves = set(f.get('moves') or [])
        if not f.get('animations'):
            bad.append('no animation on the items')
        elif reduced and moves - {'opacity', 'filter'}:
            bad.append(f'under reduced motion it still moves {sorted(moves)}, not the fallback\'s fade')
        elif not reduced and 'transform' not in moves:
            bad.append(f'the lift is not played ({sorted(moves)})')
        return bad
    return check


def check_ring(m, width):
    return [] if m.get('ring') else ['Orbit is not drawn as the ring']


def check_bio(m, width):
    h = m['host']
    bad = []
    if h['align'] != 'center':
        bad.append(f'the bio is aligned {h["align"]}, not centred')
    if not m.get('spec'):
        bad.append('the bio carries no composed class')
    return bad


CASES = [
    # name, page, key, kind (None: the section exists), design, check, widths
    ('grid', '/about', 'skills', None, {'layout': layout('Grid', grid(4, 16))}, check_grid(4), WIDTHS),
    ('grid-fixed', '/about', 'skills', None, {'layout': layout('Grid', grid(3, 16, auto_fit=False))}, check_grid(3, adapts=False), (820, 1280)),
    ('masonry', '/about', 'skills', None, {'layout': layout('Masonry', grid(3, 16, auto_fit=False))}, check_masonry, WIDTHS),
    ('stack', '/about', 'skills', None, {'layout': layout('Stack')}, check_stack, (375, 1280)),
    ('split', '/about', 'composition-exp', 'Experience', {'layout': layout('Split')}, check_split, WIDTHS),
    ('carousel', '/about', 'composition-exp', 'Experience', {'layout': layout('Carousel', carousel=dict(CAROUSEL, loop=True, autoplayMs=6000))}, check_carousel, WIDTHS),
    ('scene', '/about', 'composition-exp', 'Experience', {'layout': layout('Scene3D', scene=SCENE)}, check_scene, WIDTHS),
    ('marquee', '/about', 'composition-exp', 'Experience', {'layout': layout('Marquee')}, check_marquee(False), (375, 1280)),
    ('sticky', '/about', 'composition-exp', 'Experience', {'layout': layout('Sticky', sticky={'topOffsetPx': 80})}, check_sticky, (1280,)),
    ('orbit', '/about', 'composition-exp', 'Experience', {'layout': layout('Orbit')}, lambda m, w: legible(m, w), WIDTHS),
    ('responsive', '/about', 'composition-exp', 'Experience',
     {'layout': layout('Stack', responsive=[{'breakpoint': 'Lg', 'layout': layout('Grid', grid(3, 16))}])}, check_responsive, WIDTHS),
    ('style', '/about', 'composition-exp', 'Experience',
     {'style': style(tag='Aside', backgroundRole='Surface', paddingStep=4, radiusStep=3, shadowStep=1)}, check_style, (375, 1280)),
    ('work-grid', '/', 'work', None, {'layout': layout('Grid', grid(3, 24, spans=[span(0, 2)])), 'card': card('Flat')}, check_grid(3, 24, least=240), WIDTHS),
    ('work-orbit', '/', 'work', None, {'layout': layout('Orbit')}, check_ring, (375, 1280)),
    ('work-card-only', '/', 'work', None, {'card': card('Elevated')}, check_card('Elevated'), (375, 1280)),
    ('work-filter', '/', 'work', None, {'filter': 'FIRST-FACET'}, lambda m, w: ['the narrowed band is drawn as the ring'] if m.get('ring') else [], (375, 1280)),
    ('work-carousel', '/', 'work', None, {'layout': layout('Carousel', carousel=CAROUSEL), 'card': card('Elevated')}, check_carousel, WIDTHS),
    *[(f'card-{s.lower()}', '/', 'work', None, {'layout': layout('Grid', grid(3, 24)), 'card': card(s)}, check_card(s), (375, 1280))
      for s in ('Flat', 'Elevated', 'Outlined', 'Glass', 'Bare')],
    ('card-slots', '/', 'work', None, {'layout': layout('Grid', grid(3, 24)), 'card': card('Outlined', slots=('Media', 'Title'))},
     check_card('Outlined', summary_shown=False), (1280,)),
    *[(f'card-{s.lower()}-dark', '/', 'work', None, {'layout': layout('Grid', grid(3, 24)), 'card': card(s)}, check_card(s), (375, 1280))
      for s in ('Elevated', 'Outlined', 'Glass')],
    ('style-dark', '/about', 'composition-exp', 'Experience',
     {'style': style(tag='Aside', backgroundRole='Surface', paddingStep=4, radiusStep=3, shadowStep=1)}, check_style, (1280,)),
    ('motion', '/about', 'composition-exp', 'Experience', {'motion': rise('OnScrollEnter')}, check_motion(False), (1280,)),
    ('motion-reduced', '/about', 'composition-exp', 'Experience', {'motion': rise('OnScrollEnter')}, check_motion(True), (1280,)),
    ('about-style', '/about', '@bio', None, {'style': style(align='Center', maxWidthPx=640), 'motion': rise('OnLoad')}, check_bio, (375, 1280)),
]


def form_case(r, before):
    """Layout -> Edit (Skills) -> Design -> Layout -> "Give it a layout" -> Grid, 4 columns -> "Save order";
    the API holds it and About draws it. Then "None" -> "Save order", and About draws the sheet's card again."""
    a = r.admin
    out = r.out  # said as it goes, so a step that fails shows where

    def open_skills_layout():
        a.go('/admin/site/sections', 3)
        a.wait('the list of sections', "!!document.querySelector('.lay__row')", 15)
        ok = a.js("""(() => { const row = [...document.querySelectorAll('.lay__row')].find(x => /^Skills$/.test((x.querySelector('.lay__w b') || {}).textContent || ''));
          if (!row) return false; [...row.querySelectorAll('button')].find(b => b.textContent.trim() === 'Edit').click(); return true; })()""")
        if not ok:
            raise Flop('the Layout screen has no Skills row to edit')
        time.sleep(0.6)
        a.press('Design', 'summary', scope='.sec')
        # The part's own summary: once a layout is set, the Design summary says "layout" too.
        if not a.js("""(() => { const s = [...document.querySelectorAll('.sec__part > summary')].find(x => (x.firstChild || {}).textContent.trim() === 'Layout');
          if (!s) return false; s.scrollIntoView({ block: 'center' }); s.click(); return true; })()"""):
            raise Flop('the Design panel has no Layout part')
        time.sleep(0.5)

    open_skills_layout()
    a.press('Give it a layout', 'button', scope='.sec__design')
    a.choose('Arrangement', 'Grid', scope='.sec__design')
    a.fill('Columns', '4', scope='.sec__design')
    a.key('Tab')
    time.sleep(0.4)
    a.press('Save order', 'button', scope='.screen__head')
    a.wait('the saved note', "/The sections are saved/.test(document.body.innerText)", 12)
    held = next((s.get('layout') for s in r.sections() if s['key'] == 'skills'), None)
    if not held or held.get('primitive') != 'Grid' or (held.get('grid') or {}).get('columns') != 4:
        raise Flop(f'"Save order" did not keep the grid of four: the API holds {held}')
    out.append('Layout -> Skills -> Design -> Layout -> Grid, 4 columns -> "Save order": "The sections are saved." and the API holds Grid x4')
    m = r.look('/about', 'skills', 1280)
    if not m.get('spec') or (m['items'] or {}).get('display') != 'grid':
        raise Flop(f'About does not draw the grid the form saved ({(m.get("items") or {}).get("display")})')
    out.append(f'and About draws it: a grid of {(m["items"] or {}).get("cols")} in {(m["items"] or {}).get("width")}px')

    open_skills_layout()
    a.press('None', 'button', scope='.sec__design', exact=True)
    a.press('Save order', 'button', scope='.screen__head')
    a.wait('the saved note', "/The sections are saved/.test(document.body.innerText)", 12)
    held = next((s.get('layout') for s in r.sections() if s['key'] == 'skills'), 'missing')
    if held:
        raise Flop(f'"None" and "Save order" left the layout on: {held}')
    m = r.look('/about', 'skills', 1280)
    composed = r.visitor.js("!!document.querySelector('#skills.sec--composed, .sec--composed #section-skills')")
    if composed:
        raise Flop('the layout is gone from the API but About still draws Skills as composed')
    out.append('"None" -> "Save order": the API holds no layout, and About draws Skills the sheet\'s way again')


def run(names):
    os.makedirs(SHOTS, exist_ok=True)
    r = Run()
    status = 'ok'
    try:
        # A backup still here is a run that did not finish: what it left on the sections is not the
        # owner's, and taking it as "before" would make it so. The backup goes back on first.
        if os.path.exists(BACKUP):
            r.reset(json.load(io.open(BACKUP, encoding='utf-8')))
            r.out.append('a run that did not finish had left its design on: put back from the backup first')
        before = r.sections()
        io.open(BACKUP, 'w', encoding='utf-8').write(json.dumps(before, indent=1))
        r.out.append(f'{len(before)} sections before the run; the backup is {os.path.relpath(BACKUP, HERE)}')
        if not names or 'form' in names:
            try:
                form_case(r, before)
            except Flop as e:
                r.problems.append(f'form: {e}')
            r.reset(before)
        for name, page, key, kind, design, check, widths in CASES:
            if names and name not in names:
                continue
            extra = [] if kind is None else [{'kind': kind, 'key': key, 'order': 0, 'isVisible': True, 'title': None,
                                             'filter': {'facets': [], 'disciplineIds': [], 'tagIds': []}, 'lens': {'visibleTo': []}, 'faces': []}]
            target = 'about' if key == '@bio' else key
            if design.get('filter') == 'FIRST-FACET':
                facet = r.first_facet()
                design = {'filter': {'facets': [facet], 'disciplineIds': [], 'tagIds': []}}
            res = r.put(before, {target: design}, extra)
            if res['status'] != 204:
                r.flag(name, '-', f'the owner API refused the design: {res["status"]} {json.dumps(res["body"])[:200]}')
                continue
            line = []
            try:
                for w in widths:
                    m = r.look(page, key, w, reduced=name.endswith('-reduced'), dark=name.endswith('-dark'))
                    if name.endswith('-dark') and r.visitor.js("document.documentElement.getAttribute('data-theme')") != 'dark':
                        r.flag(name, w, 'the page is not dark though the reader chose the night')
                    designed = any(design.get(p) for p in ('layout', 'style', 'card'))
                    bad = common(m, w, designed) + ([] if m.get('missing') else check(m, w))
                    for b in bad:
                        r.flag(name, w, b)
                    r.shot(f'{name}-{w}', m)
                    it = (m.get('items') or {})
                    line.append(f'{w}: {it.get("display")}' + (f' x{it.get("cols")}' if it.get('cols') else '') + f', {it.get("n")} items, narrowest {m.get("narrowest")}px'
                                + (' - ' + '; '.join(bad) if bad else ''))
            except Exception as e:  # a measurement that broke is this case's finding, not the run's end
                r.flag(name, '-', f'the case broke: {type(e).__name__}: {e}')
            finally:
                # Back as it was before the next case, whatever happened: the added section goes,
                # the design comes off - a case that stopped halfway once left its card on Home.
                r.reset(before)
            r.out.append(f'**{name}** ({page} #{key}): ' + ' | '.join(line))
        after = r.sections()
        if [(s['key'], s['kind']) + tuple(bool(s.get(p)) for p in PARTS) for s in after] != [(s['key'], s['kind']) + tuple(bool(s.get(p)) for p in PARTS) for s in before]:
            r.problems.append('the sections are not as they were before the run')
        else:
            os.remove(BACKUP)
            r.out.append('the sections are back as they were')
    except Flop as e:
        status = f'FAILED: {e}'
    finally:
        r.close()
    if r.problems and status == 'ok':
        status = f'{len(r.problems)} problem(s)'
    report = ['# The composition engine, end to end', '', f'## composition - {status}', ''] + [f'- {p}' for p in r.problems] + [''] + [f'- {l}' for l in r.out]
    io.open(os.path.join(AUDITS, 'composition.md'), 'w', encoding='utf-8').write('\n'.join(report) + '\n')
    print('\n'.join(report))


def restore():
    if not os.path.exists(BACKUP):
        print('no backup: nothing to put back')
        return
    before = json.load(io.open(BACKUP, encoding='utf-8'))
    r = Run()
    try:
        r.reset(before)
        os.remove(BACKUP)
        print(f'{len(before)} sections put back')
    finally:
        r.close()


if __name__ == '__main__':
    if '--restore' in sys.argv:
        restore()
    else:
        run([a for a in sys.argv[1:] if not a.startswith('-')])
