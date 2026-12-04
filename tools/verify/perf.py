"""Core Web Vitals of the production build, page by page, measured in Chrome the way Lighthouse's
defaults load a page: a phone (412x823, CPU four times slower, 150 ms round trip, 1.6 Mb/s down)
and a desktop (1350x940, no throttling). Every load is cold - cache cleared - and measured three
times; the median is reported.

TTFB, FCP and LCP from the page's own timing entries, CLS from layout shifts without recent input,
TBT as the sum of every long task's time past 50 ms after first paint, and what was transferred
(all, and the scripts). Google's "good" lines: LCP 2.5 s, CLS 0.1, TBT 200 ms (Lighthouse), FCP 1.8 s.

usage: py -3 perf.py [path ...]       FOLIO_APP picks the site (the live or rehearsal build, not
                                      the dev server, whose bundles are unminified) -> audits/perf.md
"""
import io, json, os, statistics, sys, time

# Before cdp is imported: it trusts the live build's own certificate only when FOLIO_APP names it.
os.environ.setdefault('FOLIO_APP', 'https://127.0.0.1:8446')
from cdp import Chrome

HERE = os.path.dirname(os.path.abspath(__file__))
APP = os.environ['FOLIO_APP'].rstrip('/')
PATHS = [p for p in sys.argv[1:] if p.startswith('/')] or ['/', '/work', '/work/folio', '/about', '/cv', '/contact', '/?lang=ka']
RUNS = 3
PROFILES = {
    'phone': dict(width=412, height=823, mobile=True, cpu=4, latency=150, down=1.6 * 1024 * 1024 / 8, up=750 * 1024 / 8),
    'desktop': dict(width=1350, height=940, mobile=False, cpu=1, latency=0, down=-1, up=-1),
}
GOOD = {'lcp': 2500, 'fcp': 1800, 'tbt': 200, 'cls': 0.1}

OBSERVE = r"""
window.__perf = { lcp: 0, cls: 0, long: [] };
new PerformanceObserver(l => { for (const e of l.getEntries()) window.__perf.lcp = e.renderTime || e.loadTime || e.startTime; }).observe({ type: 'largest-contentful-paint', buffered: true });
new PerformanceObserver(l => { for (const e of l.getEntries()) if (!e.hadRecentInput) window.__perf.cls += e.value; }).observe({ type: 'layout-shift', buffered: true });
new PerformanceObserver(l => { for (const e of l.getEntries()) window.__perf.long.push([e.startTime, e.duration]); }).observe({ type: 'longtask', buffered: true });
"""
READ = r"""(() => {
  const nav = performance.getEntriesByType('navigation')[0] || {};
  const fcp = (performance.getEntriesByName('first-contentful-paint')[0] || {}).startTime || 0;
  const res = performance.getEntriesByType('resource');
  const tbt = window.__perf.long.filter(([s]) => s >= fcp).reduce((t, [, d]) => t + Math.max(0, d - 50), 0);
  const bytes = (nav.transferSize || 0) + res.reduce((t, r) => t + (r.transferSize || 0), 0);
  const js = res.filter(r => /\.m?js(\?|$)/.test(r.name)).reduce((t, r) => t + (r.transferSize || 0), 0);
  return { ttfb: nav.responseStart || 0, fcp, lcp: window.__perf.lcp, cls: window.__perf.cls, tbt,
           load: nav.loadEventEnd || 0, bytes, js, requests: res.length + 1 };
})()"""


def measure(ch, url):
    ch.call('Network.clearBrowserCache')
    ch.navigate('about:blank', 0.3)
    ch.navigate(url, 0.5)
    for _ in range(60):  # the load event, then quiet for the late paints and tasks to land
        if ch.evaluate("document.readyState === 'complete'"):
            break
        time.sleep(0.25)
    time.sleep(3.0)
    return ch.evaluate(READ)


def main():
    rows = []
    for name, p in PROFILES.items():
        ch = Chrome(width=p['width'], height=p['height'], port=9520)
        try:
            ch.call('Network.enable')
            ch.call('Network.setCacheDisabled', cacheDisabled=True)
            ch.call('Page.addScriptToEvaluateOnNewDocument', source=OBSERVE)
            ch.set_width(p['width'], p['height'], mobile=p['mobile'])
            ch.call('Emulation.setCPUThrottlingRate', rate=p['cpu'])
            ch.call('Network.emulateNetworkConditions', offline=False, latency=p['latency'], downloadThroughput=p['down'], uploadThroughput=p['up'])
            for path in PATHS:
                runs = [measure(ch, APP + path) for _ in range(RUNS)]
                med = {k: statistics.median(r[k] for r in runs) for k in runs[0]}
                rows.append((name, path, med))
                print(f"{name:8} {path:16} TTFB {med['ttfb']:6.0f}  FCP {med['fcp']:6.0f}  LCP {med['lcp']:6.0f}  TBT {med['tbt']:5.0f}  CLS {med['cls']:.3f}  "
                      f"{med['bytes'] / 1024:7.0f} KB ({med['js'] / 1024:5.0f} KB JS, {med['requests']:.0f} req)", flush=True)
        finally:
            ch.close()
    flag = lambda m: ' '.join(k.upper() for k, line in GOOD.items() if m[k] > line) or 'good'
    lines = ['# Core Web Vitals', '', f'{APP}, cold loads, median of {RUNS}. Good: LCP < 2.5 s, FCP < 1.8 s, TBT < 200 ms, CLS < 0.1.', '',
             '| device | page | TTFB ms | FCP ms | LCP ms | TBT ms | CLS | KB (JS) | requests | verdict |', '|---|---|---|---|---|---|---|---|---|---|']
    for name, path, m in rows:
        lines.append(f"| {name} | `{path}` | {m['ttfb']:.0f} | {m['fcp']:.0f} | {m['lcp']:.0f} | {m['tbt']:.0f} | {m['cls']:.3f} | {m['bytes'] / 1024:.0f} ({m['js'] / 1024:.0f}) | {m['requests']:.0f} | {flag(m)} |")
    io.open(os.path.join(HERE, 'audits', 'perf.md'), 'w', encoding='utf-8').write('\n'.join(lines) + '\n')


if __name__ == '__main__':
    main()
