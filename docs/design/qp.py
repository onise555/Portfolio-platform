"""The sheet takes ?theme=dark and ?only=<section id> on the URL, so a headless browser can render
one section in one mode at one width."""
import io, os
P = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'template.html')
s = io.open(P, encoding='utf-8').read()
old = "  var p = 'ink', t = 'light';\n  try { t = localStorage.getItem('folio-ref-theme') || t; } catch (e) {}\n"
new = ("  var p = 'ink', t = 'light';\n  try { t = localStorage.getItem('folio-ref-theme') || t; } catch (e) {}\n"
       "  var q = new URLSearchParams(location.search);\n"
       "  if (q.get('theme')) t = q.get('theme');\n"
       "  if (q.get('w')) { document.body.style.width = q.get('w') + 'px'; document.body.style.overflowX = 'hidden'; }\n"
       "  if (q.get('only')) { var st = document.createElement('style'); st.textContent = '.bar, .d-head, .doc > .d-sec:not(#' + q.get('only') + ') { display: none !important; } .doc { padding-top: 16px; }'; document.head.appendChild(st); }\n"
       "  if (q.get('frame')) { var sf = document.createElement('style'); sf.textContent = '.doc .frame:not(:has(#' + q.get('frame') + ')), .doc .note, .doc .d-sec__h { display: none !important; }'; document.head.appendChild(sf); }\n")
if old in s:
    s = s.replace(old, new, 1)
    io.open(P, 'w', encoding='utf-8', newline='\n').write(s)
    print('patched')
else:
    print('already' if "q.get('only')" in s else 'MISSING')
