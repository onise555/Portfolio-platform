"""What blocks the main thread on a phone: perf.py's throttled phone (412x823, CPU four times
slower, 150 ms round trip, 1.6 Mb/s), a cold load traced through Chrome's own timeline, and every
long task after first paint taken apart - how much of it was script, compiling, style, layout or
paint, which file, and which functions (from the sampling profiler, mapped through the build's
source maps when `--maps DIR` names a folder holding them).

TBT here is Lighthouse's: each main-thread task that starts after first contentful paint counts
its time past 50 ms.

usage: py -3 tbt.py [path ...] [--runs N] [--maps DIR] [--top N]
       FOLIO_APP picks the build (default https://127.0.0.1:8446, the live build) -> printed
       TBT_LINES=1          a source as file:line, not the file alone
       TBT_FOCUS=<file>     the innermost frames of every sample under that file
       TBT_OUTER=n          with TBT_FOCUS, the n outermost frames under the task's entry instead

A build with maps, kept out of the served one: `npx ng build --source-map --output-path <scratch>`,
then `FOLIO_DIST=<scratch> node tools/verify/live.mjs`, and `--maps <scratch>/browser` here.
"""
import base64, bisect, collections, json, os, statistics, sys, time

# Before cdp is imported: it trusts the live build's own certificate only when FOLIO_APP names it,
# and without that every load traced Chrome's certificate error page.
os.environ.setdefault('FOLIO_APP', 'https://127.0.0.1:8446')
from cdp import Chrome

APP = os.environ['FOLIO_APP'].rstrip('/')
ARGS = sys.argv[1:]


def opt(name, default):
    if name in ARGS:
        i = ARGS.index(name)
        value = ARGS[i + 1]
        del ARGS[i:i + 2]
        return value
    return default


RUNS = int(opt('--runs', '3'))
FOCUS = os.environ.get('TBT_FOCUS', '')
MAPS = opt('--maps', '')
TOP = int(opt('--top', '12'))
PATHS = [p for p in ARGS if p.startswith('/')] or ['/', '/work', '/work/folio', '/about', '/cv', '/contact', '/?lang=ka']
PHONE = dict(width=412, height=823, cpu=4, latency=150, down=1.6 * 1024 * 1024 / 8, up=750 * 1024 / 8)
CATEGORIES = ['devtools.timeline', 'disabled-by-default-devtools.timeline', 'disabled-by-default-devtools.timeline.stack',
              'v8.execute', 'v8',
              'disabled-by-default-v8.cpu_profiler', 'blink.user_timing', 'loading', 'toplevel']

# What a timeline event is, in five words a reader can act on.
KIND = {
    'EvaluateScript': 'script', 'FunctionCall': 'script', 'TimerFire': 'script', 'EventDispatch': 'script',
    'FireAnimationFrame': 'script', 'v8.run': 'script', 'V8.Execute': 'script', 'RunMicrotasks': 'script',
    'v8.callFunction': 'script', 'XHRReadyStateChange': 'script', 'FireIdleCallback': 'script',
    'v8.compile': 'compile', 'v8.compileModule': 'compile', 'V8.CompileCode': 'compile', 'v8.parseOnBackground': 'compile',
    'V8.CompileLazy': 'compile', 'v8.produceCache': 'compile', 'CacheScript': 'compile', 'v8.evaluateModule': 'script',
    'UpdateLayoutTree': 'style', 'RecalculateStyles': 'style', 'ParseAuthorStyleSheet': 'style',
    'Layout': 'layout', 'UpdateLayerTree': 'layout', 'HitTest': 'layout', 'IntersectionObserverController::computeIntersections': 'layout',
    'Paint': 'paint', 'PrePaint': 'paint', 'Layerize': 'paint', 'Commit': 'paint', 'CompositeLayers': 'paint',
    'ParseHTML': 'html', 'MajorGC': 'gc', 'MinorGC': 'gc', 'V8.GCScavenger': 'gc', 'V8.GCFinalizeMC': 'gc',
    'BlinkGC.AtomicPhase': 'gc', 'V8.GC_MC_BACKGROUND_MARKING': 'gc', 'ThreadState::performIdleLazySweep': 'gc',
    'Decode Image': 'image', 'ImageDecodeTask': 'image', 'Decode LazyPixelRef': 'image',
}


def record(ch, url):
    ch.call('Network.clearBrowserCache')
    ch.navigate('about:blank', 0.3)
    ch.call('Tracing.start', transferMode='ReturnAsStream',
            traceConfig={'includedCategories': CATEGORIES, 'recordMode': 'recordAsMuchAsPossible'})
    ch.navigate(url, 0.5)
    for _ in range(80):
        if ch.evaluate("document.readyState === 'complete'"):
            break
        time.sleep(0.25)
    time.sleep(3.0)
    # Tracing.end answers, then the stream arrives as an event; `call` would drop the event.
    ch.id += 1
    ch.ws.send(json.dumps({'id': ch.id, 'method': 'Tracing.end', 'params': {}}))
    stream = None
    while stream is None:
        msg = json.loads(ch.ws.recv())
        if msg.get('method') == 'Tracing.tracingComplete':
            stream = msg['params']['stream']
    parts = []
    while True:
        chunk = ch.call('IO.read', handle=stream, size=1 << 20)
        data = chunk.get('data', '')
        parts.append(base64.b64decode(data).decode('utf-8', 'replace') if chunk.get('base64Encoded') else data)
        if chunk.get('eof'):
            break
    ch.call('IO.close', handle=stream)
    raw = json.loads(''.join(parts))
    return raw['traceEvents'] if isinstance(raw, dict) else raw


def main_thread(events):
    """The page's renderer main thread: the CrRendererMain that evaluated this site's scripts."""
    names = {(e['pid'], e['tid']) for e in events if e.get('ph') == 'M' and e.get('name') == 'thread_name'
             and e.get('args', {}).get('name') == 'CrRendererMain'}
    score = collections.Counter((e['pid'], e['tid']) for e in events
                                if (e['pid'], e['tid']) in names and APP in json.dumps(e.get('args', {}))[:4000])
    return score.most_common(1)[0][0] if score else next(iter(names))


def short(url):
    return url.rsplit('/', 1)[-1] if url else '(no file)'


def analyse(events):
    pid, tid = main_thread(events)
    own = [e for e in events if e.get('pid') == pid and e.get('tid') == tid]
    fcp = min((e['ts'] for e in events if e.get('name') == 'firstContentfulPaint' and e.get('pid') == pid), default=None)
    start = min((e['ts'] for e in events if e.get('name') == 'navigationStart' and e.get('pid') == pid
                 and APP in json.dumps(e.get('args', {}))), default=None)
    if start is None:
        start = min((e['ts'] for e in events if e.get('name') == 'navigationStart' and e.get('pid') == pid), default=0)
    complete = sorted((e for e in own if e.get('ph') == 'X' and 'dur' in e), key=lambda e: (e['ts'], -e['dur']))
    tasks = [e for e in complete if e['name'] in ('RunTask', 'ThreadControllerImpl::RunTask') and e['dur'] > 50_000
             and fcp is not None and e['ts'] >= fcp]
    # Nested tasks are the same task named twice: keep the outermost.
    kept = []
    for t in tasks:
        if not kept or t['ts'] >= kept[-1]['ts'] + kept[-1]['dur']:
            kept.append(t)
    tbt = sum((t['dur'] - 50_000) for t in kept) / 1000

    # Self time of every event inside the long tasks, by kind and by file.
    kinds, files, stack = collections.Counter(), collections.Counter(), []
    spans = [(t['ts'], t['ts'] + t['dur']) for t in kept]
    starts = [a for a, _ in spans]

    def task_of(ts):
        i = bisect.bisect_right(starts, ts) - 1
        return i if i >= 0 and ts < spans[i][1] else None

    inside = lambda ts: task_of(ts) is not None
    per_task = [collections.Counter() for _ in kept]
    per_task_funcs = [collections.Counter() for _ in kept]
    per_task_owners = [collections.Counter() for _ in kept]
    selfs = {}
    for e in complete:
        if not inside(e['ts']):
            continue
        while stack and stack[-1]['ts'] + stack[-1]['dur'] <= e['ts']:
            stack.pop()
        if stack:
            selfs[id(stack[-1])] -= e['dur']
        selfs[id(e)] = e['dur']
        stack.append(e)
    for e in complete:
        s = selfs.get(id(e))
        if s is None or s <= 0:
            continue
        kind = KIND.get(e['name'], 'other' if e['name'] not in ('RunTask', 'ThreadControllerImpl::RunTask') else 'task')
        kinds[kind] += s
        data = e.get('args', {}).get('data', {}) or {}
        url = data.get('url') or (data.get('stackTrace') or [{}])[0].get('url', '') if isinstance(data, dict) else ''
        if kind in ('script', 'compile') and url:
            files[short(url)] += s
        if kind != 'task':
            per_task[task_of(e['ts'])][label(e)] += s

    # Functions from the sampling profiler, only the samples that fell inside the long tasks.
    # The profile is one Profile event on the sampled thread, then ProfileChunks with the same id;
    # each chunk's samples carry time deltas from the profile's start, on the trace's own clock.
    funcs, owners, focus = collections.Counter(), collections.Counter(), collections.Counter()
    profiles = {e.get('id'): e.get('args', {}).get('data', {}).get('startTime', e['ts'])
                for e in own if e.get('name') == 'Profile'}
    nodes, parents, samples, clock = {}, {}, [], dict(profiles)
    for e in sorted((e for e in events if e.get('name') == 'ProfileChunk' and e.get('id') in profiles), key=lambda e: e['ts']):
        data = e.get('args', {}).get('data', {})
        cpu = data.get('cpuProfile', {}) or {}
        for n in cpu.get('nodes', []) or []:
            nodes[n['id']] = n.get('callFrame', {})
            parents[n['id']] = n.get('parent')
        t = clock[e['id']]
        for sid, dt in zip(cpu.get('samples', []) or [], data.get('timeDeltas', []) or []):
            t += dt
            samples.append((t, sid))
        clock[e['id']] = t
    samples.sort()
    for i, (t, sid) in enumerate(samples):
        if not inside(t):
            continue
        frame = nodes.get(sid, {})
        name = frame.get('functionName') or '(anonymous)'
        if name in ('(idle)', '(program)', '(garbage collector)', '(root)'):
            continue
        nxt = samples[i + 1][0] if i + 1 < len(samples) else t
        key = (short(frame.get('url', '')), name, frame.get('lineNumber', -1), frame.get('columnNumber', -1))
        funcs[key] += max(0, nxt - t)
        owners[owner(sid, nodes, parents)] += max(0, nxt - t)
        per_task_funcs[task_of(t)][key] += max(0, nxt - t)
        per_task_owners[task_of(t)][owner(sid, nodes, parents)] += max(0, nxt - t)
        if FOCUS and FOCUS in owner(sid, nodes, parents):
            focus[chain(sid, nodes, parents)] += max(0, nxt - t)
    fcp_ms = (fcp - start) / 1000 if fcp is not None else 0
    return dict(tbt=tbt, fcp=fcp_ms, tasks=[((t['ts'] - start) / 1000, t['dur'] / 1000) for t in kept],
                kinds=kinds, files=files, funcs=funcs, owners=owners, per_task=per_task, per_task_funcs=per_task_funcs,
                per_task_owners=per_task_owners, focus=focus)


_owners = {}


def owner(sid, nodes, parents):
    """The innermost source file of the site's own on a sample's stack (with --maps): the component
    whose template or code the framework was busy with, its time inclusive of the framework's."""
    if sid in _owners:
        return _owners[sid]
    found, node, seen = '(framework)', sid, 0
    while node is not None and seen < 200:
        frame = nodes.get(node, {})
        at = where(short(frame.get('url', '')), frame.get('lineNumber', -1), frame.get('columnNumber', -1)) if frame.get('url') else None
        if at and not at.startswith('node_modules/'):
            found = at if os.environ.get('TBT_LINES') else at.split(':')[0]
            break
        node, seen = parents.get(node), seen + 1
    _owners[sid] = found
    return found


def chain(sid, nodes, parents, depth=4):
    """A sample's innermost frames, mapped where a map has them: what TBT_FOCUS shows. With
    TBT_OUTER=n, the n outermost frames under the task's own entry instead."""
    out, node = [], sid
    while node is not None:
        f = nodes.get(node, {})
        name = f.get('functionName') or '(anonymous)'
        if name != '(root)':
            at = where(short(f.get('url', '')), f.get('lineNumber', -1), f.get('columnNumber', -1)) if f.get('url') else None
            out.append(at.split('/')[-1] if at else name)
        node = parents.get(node)
    outer = int(os.environ.get('TBT_OUTER', '0') or 0)
    if outer:
        return ' > '.join(list(reversed(out))[:outer])
    return ' < '.join(out[:depth])


def label(e):
    """An event as a reader can place it: a script by its file and function, a layout or a style
    recalculation by the script that forced it, when one did."""
    args = e.get('args', {}) or {}
    data = args.get('data', {}) if isinstance(args.get('data'), dict) else {}
    name = e['name']
    if name in ('FunctionCall', 'EvaluateScript', 'v8.compile', 'TimerFire', 'FireAnimationFrame'):
        fn = data.get('functionName') or ''
        url = short(data.get('url', ''))
        line = data.get('lineNumber')
        return f'{name} {url}' + (f':{line}:{data.get("columnNumber")}' if line is not None and fn else '') + (f' {fn}' if fn else '')
    if name == 'EventDispatch':
        return f'EventDispatch {data.get("type", "")}'
    trace = (args.get('beginData') or {}).get('stackTrace') or data.get('stackTrace') or []
    if trace:
        top = trace[0]
        return f'{name} forced by {top.get("functionName") or "(anonymous)"} {short(top.get("url", ""))}:{top.get("lineNumber")}:{top.get("columnNumber")}'
    return name


# --- source maps, so a minified position reads as the component it came from ---
B64 = {c: i for i, c in enumerate('ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/')}
_maps = {}


def _vlq(segment):
    out, value, shift = [], 0, 0
    for ch in segment:
        d = B64[ch]
        value += (d & 31) << shift
        if d & 32:
            shift += 5
        else:
            out.append(-(value >> 1) if value & 1 else value >> 1)
            value, shift = 0, 0
    return out


def _load(file):
    if file in _maps:
        return _maps[file]
    path = os.path.join(MAPS, file + '.map')
    if not MAPS or not os.path.exists(path):
        _maps[file] = None
        return None
    m = json.load(open(path, encoding='utf-8'))
    lines, src, sl, sc, nm = [], 0, 0, 0, 0
    for line in m['mappings'].split(';'):
        col, segs = 0, []
        for seg in line.split(',') if line else []:
            v = _vlq(seg)
            col += v[0]
            if len(v) >= 4:
                src += v[1]; sl += v[2]; sc += v[3]
                name = None
                if len(v) == 5:
                    nm += v[4]; name = m['names'][nm]
                segs.append((col, src, sl, name))
        lines.append(segs)
    _maps[file] = (m['sources'], lines)
    return _maps[file]


def where(file, line, col):
    mapped = _load(file)
    if not mapped or line < 0 or line >= len(mapped[1]):
        return None
    sources, lines = mapped
    segs = lines[line]
    i = bisect.bisect_right([s[0] for s in segs], col) - 1
    if i < 0:
        return None
    _, src, sl, name = segs[i]
    path = sources[src].replace('webpack:///', '').replace('\\', '/')
    for cut in ('node_modules/', 'src/app/', 'projects/'):
        if cut in path:
            path = ('' if cut == 'src/app/' else cut) + path.split(cut, 1)[1]
            break
    return f'{path}:{sl + 1}' + (f' {name}' if name else '')


def main():
    ch = Chrome(width=PHONE['width'], height=PHONE['height'], port=9522)
    try:
        ch.call('Network.enable')
        ch.call('Network.setCacheDisabled', cacheDisabled=True)
        ch.set_width(PHONE['width'], PHONE['height'], mobile=True)
        ch.call('Emulation.setCPUThrottlingRate', rate=PHONE['cpu'])
        ch.call('Network.emulateNetworkConditions', offline=False, latency=PHONE['latency'],
                downloadThroughput=PHONE['down'], uploadThroughput=PHONE['up'])
        for path in PATHS:
            runs = [analyse(record(ch, APP + path)) for _ in range(RUNS)]
            tbt = statistics.median(r['tbt'] for r in runs)
            kinds, files, funcs, owners = collections.Counter(), collections.Counter(), collections.Counter(), collections.Counter()
            for r in runs:
                kinds.update(r['kinds']); files.update(r['files']); funcs.update(r['funcs']); owners.update(r['owners'])
            n = len(runs)
            print(f'\n=== {path}  TBT {tbt:.0f} ms (runs: {", ".join(f"{r["tbt"]:.0f}" for r in runs)})  FCP {statistics.median(r["fcp"] for r in runs):.0f} ms')
            mid = sorted(runs, key=lambda r: r['tbt'])[n // 2]
            print('   long tasks: ' + ', '.join(f'{s:.0f}ms+{d:.0f}' for s, d in mid['tasks']))
            total = sum(kinds.values()) or 1
            print('   by kind:   ' + ', '.join(f'{k} {v / n / 1000:.0f}' for k, v in kinds.most_common() if v / n >= 2000))
            print('   by file:   ' + ', '.join(f'{k} {v / n / 1000:.0f}' for k, v in files.most_common(8)))
            print('   functions (self ms, per load):')
            for (file, name, line, col), v in funcs.most_common(TOP):
                print(f'     {v / n / 1000:6.1f}  {name:28.28} {file}:{line + 1}:{col}  {where(file, line, col) or ""}')
            if MAPS:
                print('   by source (ms per load, inclusive of the framework work each file asked for):')
                for src, v in owners.most_common(TOP):
                    if v / n >= 1000:
                        print(f'     {v / n / 1000:6.1f}  {src}')
            if FOCUS:
                agg = collections.Counter()
                for r in runs:
                    agg.update(r['focus'])
                print(f'   inside {FOCUS} (innermost frames first):')
                for c, v in agg.most_common(TOP):
                    print(f'     {v / n / 1000:6.1f}  {c}')
            print('   the median load, task by task:')
            for (s, d), events_, fns, own in zip(mid['tasks'], mid['per_task'], mid['per_task_funcs'], mid['per_task_owners']):
                print(f'     {s:.0f} ms, {d:.0f} ms long')
                for what, v in events_.most_common(6):
                    if v >= 3000:
                        print(f'        {v / 1000:6.1f}  {what}')
                for (file, name, line, col), v in fns.most_common(4):
                    if v >= 3000:
                        print(f'        {v / 1000:6.1f}  fn {name} {file}:{line + 1}:{col}  {where(file, line, col) or ""}')
                if MAPS:
                    print('        by source: ' + ', '.join(f'{src} {v / 1000:.0f}' for src, v in own.most_common(6) if v >= 2000))
    finally:
        ch.close()


if __name__ == '__main__':
    main()
