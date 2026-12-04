"""Run one piece of JavaScript on live pages and print what it returns, as JSON.
   python3 global-probe.py --port 9501 --paths /about,/contact --widths 375,1280 --themes light,dark
                           [--login] [--reduced] [--lang ka] --js probe.js|"expression"
The script is evaluated after the page settles; it may return any JSON value."""
import argparse, json, os, sys, time
from cdp import Chrome
import sweep

APP = sweep.APP


def set_theme(ch, theme):
    ch.evaluate(f"""(() => {{ try {{ localStorage.setItem('folio-theme', '{theme}'); }} catch (e) {{}}
      if ('{theme}' === 'dark') document.documentElement.setAttribute('data-theme', 'dark'); else document.documentElement.removeAttribute('data-theme'); return 1; }})()""")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--port', type=int, default=9501)
    ap.add_argument('--paths', default='/')
    ap.add_argument('--widths', default='1280')
    ap.add_argument('--themes', default='light')
    ap.add_argument('--login', action='store_true')
    ap.add_argument('--reduced', action='store_true')
    ap.add_argument('--lang', default='', help='force <html lang> to this before the script runs')
    ap.add_argument('--settle', type=float, default=2.5)
    ap.add_argument('--js', required=True)
    a = ap.parse_args()
    src = open(a.js, encoding='utf-8').read() if os.path.exists(a.js) else a.js
    ch = Chrome(width=1280, height=900, port=a.port)
    out = {}
    try:
        if a.login:
            sweep.login(ch)
        if a.reduced:
            ch.call('Emulation.setEmulatedMedia', features=[{'name': 'prefers-reduced-motion', 'value': 'reduce'}])
        for theme in a.themes.split(','):
            for w in [int(x) for x in a.widths.split(',')]:
                ch.set_width(w, 900 if w > 600 else 812, mobile=w < 768)
                for p in a.paths.split(','):
                    ch.navigate(APP + p, a.settle)
                    set_theme(ch, theme)
                    time.sleep(0.4)
                    if a.lang:
                        ch.evaluate(f"document.documentElement.setAttribute('lang', {json.dumps(a.lang)})")
                        time.sleep(0.2)
                    out[f'{p} {w} {theme}'] = ch.evaluate(src)
    finally:
        ch.close()
    print(json.dumps(out, ensure_ascii=False, indent=1))


if __name__ == '__main__':
    main()
