"""What moves, and what paints last: the layout shifts behind a page's CLS and its largest
contentful paint, on a phone the way perf.py loads one (412x823, CPU four times slower, 150 ms
round trip, 1.6 Mb/s down, cache cleared). perf.py says how much; this says which element.

Per page: every shift with its score and time, and each element it moved - tag, classes, the
first words it holds - from where to where; then the LCP element, when it painted and what it is.

usage: py -3 shifts.py [path ...]      FOLIO_APP picks the site (the production build, not the
                                       dev server) -> printed
"""
import json, os, sys, time
from cdp import Chrome

APP = os.environ.get('FOLIO_APP', 'http://localhost:4300').rstrip('/')
PATHS = [p for p in sys.argv[1:] if p.startswith('/')] or ['/', '/work', '/cv', '/?lang=ka', '/contact']

OBSERVE = r"""
window.__shifts = []; window.__lcp = [];
const name = n => {
  if (!n || !n.tagName) return n && n.nodeType === 3 ? 'text "' + n.textContent.trim().slice(0, 40) + '"' : String(n && n.nodeName);
  const cls = typeof n.className === 'string' && n.className.trim() ? '.' + n.className.trim().split(/\s+/).slice(0, 3).join('.') : '';
  const words = (n.innerText || n.alt || '').trim().replace(/\s+/g, ' ').slice(0, 40);
  let up = n.parentElement, path = [];
  for (let i = 0; up && i < 3; i++, up = up.parentElement) path.unshift(up.tagName.toLowerCase() + (typeof up.className === 'string' && up.className.trim() ? '.' + up.className.trim().split(/\s+/)[0] : ''));
  return path.join(' > ') + ' > ' + n.tagName.toLowerCase() + cls + (words ? ' "' + words + '"' : '');
};
const rect = r => r ? `${Math.round(r.x)},${Math.round(r.y)} ${Math.round(r.width)}x${Math.round(r.height)}` : '-';
new PerformanceObserver(l => { for (const e of l.getEntries()) if (!e.hadRecentInput) window.__shifts.push({
  t: Math.round(e.startTime), v: e.value,
  src: (e.sources || []).map(s => ({ node: name(s.node), from: rect(s.previousRect), to: rect(s.currentRect) })) }); })
  .observe({ type: 'layout-shift', buffered: true });
new PerformanceObserver(l => { for (const e of l.getEntries()) window.__lcp.push({
  t: Math.round(e.renderTime || e.loadTime || e.startTime), size: e.size, node: name(e.element), url: (e.url || '').split('/').slice(-2).join('/') }); })
  .observe({ type: 'largest-contentful-paint', buffered: true });
"""


def main():
    ch = Chrome(width=412, height=823, port=9521)
    try:
        ch.call('Network.enable')
        ch.call('Network.setCacheDisabled', cacheDisabled=True)
        ch.call('Page.addScriptToEvaluateOnNewDocument', source=OBSERVE)
        ch.set_width(412, 823, mobile=True)
        ch.call('Emulation.setCPUThrottlingRate', rate=4)
        ch.call('Network.emulateNetworkConditions', offline=False, latency=150, downloadThroughput=1.6 * 1024 * 1024 / 8, uploadThroughput=750 * 1024 / 8)
        for path in PATHS:
            ch.call('Network.clearBrowserCache')
            ch.navigate('about:blank', 0.3)
            ch.navigate(APP + path, 0.5)
            for _ in range(80):
                if ch.evaluate("document.readyState === 'complete'"):
                    break
                time.sleep(0.25)
            time.sleep(3.5)
            shifts = ch.evaluate('window.__shifts')
            lcp = ch.evaluate('window.__lcp')
            print(f"\n=== {path}  CLS {sum(s['v'] for s in shifts):.3f}")
            for s in shifts:
                print(f"  {s['t']:5d} ms  {s['v']:.4f}")
                for src in s['src']:
                    print(f"           {src['node']}\n             {src['from']} -> {src['to']}")
            if lcp:
                last = lcp[-1]
                print(f"  LCP {last['t']} ms: {last['node']} {last['url']} (size {last['size']})")
                for e in lcp[:-1]:
                    print(f"      earlier {e['t']} ms: {e['node']}")
    finally:
        ch.close()


if __name__ == '__main__':
    main()
