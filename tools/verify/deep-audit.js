// The finer audit, beside live-audit.js: what a reader notices as "not quite right" even when
// nothing is broken. Runs in the page, at the current width and theme, and reports each finding
// with a selector and the component that drew it, so a fix can find its source:
//   asym        a block in the flow set off both sides, unevenly - neither flush nor centred
//   row-height  cards side by side in one row, of different heights
//   row-align   items in one row meant to line up (top, centre or bottom by the row's own rule),
//               one to four pixels apart
//   flex-uneven siblings that share one flex rule but come out different widths
//   stretched   a picture drawn at another shape than its own (object-fit: fill)
//   upscaled    a picture drawn much larger than the file holds
//   spill       words outside the box (card, panel, chip) that holds them
//   cut         words a clipping box cuts through, half shown
//   vclip       words cut off at the bottom of a box that hides its overflow; any line clamp
//   hit         a control a finger cannot reliably press: under 44px, or under 36px drawn with no
//               44px hit area around it (words inside running text excepted)
//   contrast    words against their ground under 4.5:1 (3:1 at 24px, or 18.7px bold)
//   meta        a mono label off the 11.5-12.5px step, or tracked capitals in Georgian
//   ka-month    a Georgian month name on the Georgian site (dates stay Latin)
//   nav-word    a navigation word translated (they stay English)
//   bang        an exclamation mark in the interface
//   widow       a heading whose last line is one short word
//   img-broken  a picture that did not load; img-alt  a picture without alt
//   name        a button or link with nothing a screen reader can say
//   h1          not exactly one h1; dup-id  an id used twice
window.__deepAudit = (label) => {
  const W = innerWidth, out = [];
  const ka = (document.documentElement.lang || '').startsWith('ka') || /[?&]lang=ka/.test(location.search);
  const SKIP_TAGS = new Set(['svg', 'path', 'use', 'g', 'circle', 'rect', 'line', 'polyline', 'polygon', 'defs', 'symbol', 'script', 'style', 'noscript', 'template', 'br', 'wbr', 'source', 'track', 'option', 'optgroup']);
  const SCROLLERS = 'pre, code, table, .tbl-wrap, [data-scroll], canvas, folio-ring, .ring, .orbit, [class*="orbit"], [class*="carousel"], [class*="marquee"]';
  const cls = el => (typeof el.className === 'string' ? el.className : '').split(/\s+/).filter(Boolean);
  const host = el => { for (let p = el; p; p = p.parentElement) if (p.tagName && p.tagName.includes('-')) return p.tagName.toLowerCase(); return ''; };
  const sel = el => {
    const parts = [];
    for (let p = el; p && p !== document.body && parts.length < 4; p = p.parentElement) {
      let s = p.tagName.toLowerCase();
      if (p.id) { parts.unshift(s + '#' + p.id); break; }
      const c = cls(p).filter(x => !/^ng-|^_ng/.test(x)).slice(0, 2);
      if (c.length) s += '.' + c.join('.');
      parts.unshift(s);
      if (p.tagName.includes('-')) break;
    }
    return parts.join(' > ');
  };
  const words = el => (el.innerText || el.textContent || '').trim().replace(/\s+/g, ' ').slice(0, 40);
  const add = (kind, el, detail) => out.push({ kind, sel: el ? sel(el) : '', host: el ? host(el) : '', text: el ? words(el) : '', detail: detail || '' });
  // Hidden for the eye, kept for a screen reader: the visually-hidden pattern (clip-path inset(50%),
  // clip rect(0 0 0 0), or a 1px box with its overflow cut), on the element or an ancestor.
  const srOnly = el => { for (let e = el; e && e !== document.body; e = e.parentElement) { const s = getComputedStyle(e);
    if (s.clipPath === 'inset(50%)' || /rect\(0(px)?,? 0(px)?,? 0(px)?,? 0(px)?\)/.test(s.clip)) return true;
    const b = e.getBoundingClientRect(); if (b.width <= 1 && b.height <= 1 && s.overflow === 'hidden') return true; } return false; };
  const visible = el => {
    if (!el.getClientRects().length) return false;
    if (srOnly(el)) return false;
    const cs = getComputedStyle(el);
    if (cs.visibility === 'hidden' || cs.opacity === '0' || cs.display === 'contents') return false;
    // Inside a closed <details> only its own summary shows - at every level: a summary is hidden
    // too when the details it opens sits inside another one that is closed.
    for (let d = el.closest('details:not([open])'); d; d = d.parentElement && d.parentElement.closest('details:not([open])')) {
      const own = d.querySelector(':scope > summary');
      if (el !== d && !(own && own.contains(el))) return false;
    }
    if (el.closest('[hidden], [inert], [aria-hidden="true"]')) return false;
    const r = el.getBoundingClientRect();
    return r.width > 0 && r.height > 0;
  };
  const els = [...document.querySelectorAll('body *')].filter(el => !SKIP_TAGS.has(el.tagName.toLowerCase()) && visible(el));
  const ownText = el => [...el.childNodes].some(n => n.nodeType === 3 && n.textContent.trim());
  const px = v => parseFloat(v) || 0;
  const isBox = el => {
    const cs = getComputedStyle(el);
    const bg = cs.backgroundColor, hasBg = bg && bg !== 'transparent' && !/rgba\([^)]*,\s*0\)$/.test(bg) && !/\/\s*0\)$/.test(bg);
    const hasBorder = ['Top', 'Right', 'Bottom', 'Left'].filter(s => px(cs['border' + s + 'Width']) > 0 && cs['border' + s + 'Style'] !== 'none').length >= 3;
    const hasShadow = cs.boxShadow && cs.boxShadow !== 'none';
    return hasBg || hasBorder || hasShadow;
  };

  // ---- asym: a block in the flow, set in from both sides by different amounts
  for (const el of els) {
    if (el.closest(SCROLLERS)) continue;
    const cs = getComputedStyle(el), p = el.parentElement;
    if (!p || cs.position === 'absolute' || cs.position === 'fixed' || cs.float !== 'none') continue;
    if (!/^(block|flex|grid|flow-root|table)$/.test(cs.display)) continue;
    const pcs = getComputedStyle(p);
    if (!/^(block|flow-root|list-item)$/.test(pcs.display)) continue;   // a flex or grid item is placed by its parent's rule
    const r = el.getBoundingClientRect(), pr = p.getBoundingClientRect();
    if (r.width < 120) continue;
    const inL = pr.left + px(pcs.borderLeftWidth) + px(pcs.paddingLeft), inR = pr.right - px(pcs.borderRightWidth) - px(pcs.paddingRight);
    const gl = r.left - inL, gr = inR - r.right;
    if (gl > 1.5 && gr > 1.5 && Math.abs(gl - gr) > 2) add('asym', el, `left ${Math.round(gl)} right ${Math.round(gr)} in ${Math.round(inR - inL)}`);
  }

  // ---- rows: grid and wrapping/non-wrapping flex rows
  for (const c of els) {
    const cs = getComputedStyle(c);
    const isGrid = /grid/.test(cs.display), isRow = /flex/.test(cs.display) && /^row/.test(cs.flexDirection);
    if (!isGrid && !isRow) continue;
    if (c.closest(SCROLLERS)) continue;
    const kids = [...c.children].filter(k => visible(k) && !['absolute', 'fixed'].includes(getComputedStyle(k).position));
    if (kids.length < 2) continue;
    const rects = kids.map(k => ({ k, r: k.getBoundingClientRect() }));
    const rows = [];
    for (const it of rects.sort((a, b) => a.r.top - b.r.top)) {
      const row = rows.find(rw => Math.abs(rw[0].r.top - it.r.top) < Math.min(rw[0].r.height, it.r.height) / 2);
      if (row) row.push(it); else rows.push([it]);
    }
    const align = cs.alignItems;
    for (const row of rows) {
      if (row.length < 2) continue;
      // cards in one row: one height
      const cards = row.filter(it => isBox(it.k) || cls(it.k).some(x => /card|tile|panel|cell/.test(x)) || it.k.tagName.toLowerCase().includes('card'));
      if (cards.length >= 2 && (align === 'normal' || align === 'stretch')) {
        const hs = cards.map(it => it.r.height), d = Math.max(...hs) - Math.min(...hs);
        if (d > 2) add('row-height', c, `${cards.length} cards ${hs.map(Math.round).join('/')}`);
      }
      // near-miss alignment
      const edge = it => align === 'center' ? (it.r.top + it.r.bottom) / 2 : align === 'end' || align === 'flex-end' ? it.r.bottom : align === 'baseline' || align === 'last baseline' ? null : it.r.top;
      const es = row.map(edge).filter(v => v !== null);
      if (es.length >= 2) {
        const d = Math.max(...es) - Math.min(...es);
        if (d > 0.9 && d <= 4) add('row-align', c, `${align || 'normal'} off by ${d.toFixed(1)}px`);
      }
      // the same flex rule, different widths
      if (isRow && (rows.length === 1 || !/wrap/.test(cs.flexWrap))) {
        const rule = it => { const k = getComputedStyle(it.k); return k.flexGrow + '|' + k.flexShrink + '|' + k.flexBasis; };
        const shared = row.filter(it => px(getComputedStyle(it.k).flexGrow) > 0);
        if (shared.length >= 2 && new Set(shared.map(rule)).size === 1 && getComputedStyle(shared[0].k).flexBasis !== 'auto') {
          const ws = shared.map(it => it.r.width), d = Math.max(...ws) - Math.min(...ws);
          if (d > 2) add('flex-uneven', c, ws.map(Math.round).join('/'));
        }
      }
    }
  }

  // ---- pictures
  for (const im of document.querySelectorAll('img, video')) {
    if (!visible(im)) continue;
    const r = im.getBoundingClientRect(), cs = getComputedStyle(im);
    const nw = im.naturalWidth || im.videoWidth, nh = im.naturalHeight || im.videoHeight;
    if (im.tagName === 'IMG') {
      if (!im.hasAttribute('alt')) add('img-alt', im, im.getAttribute('src') || '');
      if (im.complete && !nw && !(im.getAttribute('src') || '').endsWith('.svg')) add('img-broken', im, (im.currentSrc || im.src || '').slice(-60));
    }
    if (!nw || !nh || r.width < 8 || r.height < 8) continue;
    if (cs.objectFit === 'fill' && !(im.getAttribute('src') || '').includes('.svg')) {
      const a = (r.width / r.height) / (nw / nh);
      if (a > 1.015 || a < 0.985) add('stretched', im, `drawn ${Math.round(r.width)}x${Math.round(r.height)} file ${nw}x${nh}`);
    }
    const scale = (cs.objectFit === 'cover' ? Math.max(r.width / nw, r.height / nh) : Math.min(r.width / nw, r.height / nh));
    if (scale * devicePixelRatio > 1.6) add('upscaled', im, `${scale.toFixed(2)}x ${nw}x${nh} into ${Math.round(r.width)}x${Math.round(r.height)}`);
  }

  // ---- words: spill, vclip, contrast, meta, language rules
  // Any CSS colour (oklab, color-mix, hex) to sRGB bytes, through one canvas pixel.
  const cvs = document.createElement('canvas'); cvs.width = cvs.height = 1;
  const cx2 = cvs.getContext('2d', { willReadFrequently: true }), memo = {};
  const rgba = c => { if (memo[c]) return memo[c]; cx2.clearRect(0, 0, 1, 1); cx2.fillStyle = '#000'; cx2.fillStyle = c; cx2.fillRect(0, 0, 1, 1); const d = cx2.getImageData(0, 0, 1, 1).data; return (memo[c] = [d[0], d[1], d[2], d[3] / 255]); };
  const lum = c => { const [r, g, b] = rgba(c).slice(0, 3).map(v => { v = v / 255; return v <= 0.03928 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4); }); return 0.2126 * r + 0.7152 * g + 0.0722 * b; };
  const alpha = c => (c === 'transparent' ? 0 : rgba(c)[3]);
  const ground = el => {
    for (let p = el; p; p = p.parentElement) {
      const cs = getComputedStyle(p);
      if (cs.backgroundImage && cs.backgroundImage !== 'none') return null;
      if (p.tagName === 'VIDEO' || p.tagName === 'IMG') return null;
      const bg = cs.backgroundColor;
      if (bg && bg !== 'transparent' && alpha(bg) >= 0.98) return bg;
      if (bg && alpha(bg) > 0.02) return null;   // a see-through layer: the ground is a mixture, leave it
    }
    return getComputedStyle(document.documentElement).backgroundColor || 'rgb(255,255,255)';
  };
  const MONTHS = /(იანვ|თებერვ|მარტ|აპრილ|მაის|ივნის|ივლის|აგვისტ|სექტემბ|ოქტომბ|ნოემბ|დეკემბ)/;
  let checked = 0;
  for (const el of els) {
    if (!ownText(el) || el.closest(SCROLLERS)) continue;
    const cs = getComputedStyle(el), r = el.getBoundingClientRect();
    const t = [...el.childNodes].filter(n => n.nodeType === 3).map(n => n.textContent).join(' ').trim();
    // spill: the words leave the nearest box that holds them
    for (let p = el.parentElement, i = 0; p && p !== document.body && i < 6; p = p.parentElement, i++) {
      if (!isBox(p)) continue;
      const pr = p.getBoundingClientRect(), pcs = getComputedStyle(p);
      if (pr.width < 1 || pr.height < 1) continue;
      if (pr.width >= W - 2) break;
      const range = document.createRange(); range.selectNodeContents(el); const tr = range.getBoundingClientRect();
      const outside = tr.width && (tr.right > pr.right - px(pcs.borderRightWidth) + 0.5 || tr.left < pr.left + px(pcs.borderLeftWidth) - 0.5 || tr.bottom > pr.bottom + 0.5);
      if (outside) {
        // a box (or one between) that clips its overflow hides what lies past its edge on purpose; words it cuts in half are a finding
        let clipper = null;
        for (let q = el.parentElement; q && q !== p.parentElement; q = q.parentElement) { const qs = getComputedStyle(q); if (qs.overflowX !== 'visible') { clipper = q; break; } }
        if (!clipper) add('spill', el, `text ${Math.round(tr.left)}..${Math.round(tr.right)} box ${Math.round(pr.left)}..${Math.round(pr.right)}`);
        else { const cr = clipper.getBoundingClientRect(); if ((tr.left < cr.right - 1 && tr.right > cr.right + 1) || (tr.left < cr.left - 1 && tr.right > cr.left + 1)) add('cut', el, `text ${Math.round(tr.left)}..${Math.round(tr.right)} clipped at ${Math.round(cr.left)}..${Math.round(cr.right)}`); }
      }
      break;
    }
    // vclip: hidden overflow cutting words
    const srOnly = r.width <= 2 || r.height <= 2 || (cs.clip && cs.clip !== 'auto') || /inset\(50%\)/.test(cs.clipPath);
    if (!srOnly && (cs.overflowY === 'hidden' || cs.overflowY === 'clip' || cs.overflow === 'hidden') && el.scrollHeight > el.clientHeight + 2 && el.clientHeight > 0) add('vclip', el, `${el.scrollHeight}>${el.clientHeight}`);
    if (cs.webkitLineClamp && cs.webkitLineClamp !== 'none') add('vclip', el, 'line-clamp ' + cs.webkitLineClamp);
    // contrast (the first 600 runs of words are enough to find a pattern)
    if (checked++ < 600 && !el.closest('button[disabled], [aria-disabled="true"], input, textarea, select')) {
      const g = ground(el);
      if (g && alpha(cs.color) > 0.98) {
        const a = lum(cs.color), b = lum(g);
        if (a !== null && b !== null) {
          const ratio = (Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05);
          const large = px(cs.fontSize) >= 24 || (px(cs.fontSize) >= 18.66 && +cs.fontWeight >= 700);
          if (ratio < (large ? 3 : 4.5)) add('contrast', el, `${ratio.toFixed(2)}:1 ${cs.color} on ${g} ${cs.fontSize}`);
        }
      }
    }
    // a mono meta label
    if (/mono/i.test(cs.fontFamily) && !el.closest('pre, code, kbd, samp')) {
      const fs = px(cs.fontSize);
      if (/^(meta|eyebrow|label|kicker)/.test(cls(el).join(' ')) || cls(el).some(x => /(^|__|-)meta$|eyebrow|kicker/.test(x))) {
        if (fs < 11.4 || fs > 12.6) add('meta', el, `${fs}px`);
      }
      if (/[Ⴀ-ჿ]/.test(t) && (cs.textTransform === 'uppercase' || px(cs.letterSpacing) > 0.2)) add('meta', el, `Georgian ${cs.textTransform} tracking ${cs.letterSpacing}`);
    }
    if (ka && MONTHS.test(t) && /\d/.test(t)) add('ka-month', el, t.slice(0, 40));
    if (/!(\s|$)/.test(t) && !/!=|<!|!\[/.test(t)) add('bang', el, t.slice(0, 50));
  }

  // ---- navigation words stay English
  if (ka) for (const a of document.querySelectorAll('folio-header a, folio-header button, folio-footer nav a, [class*="menu"] nav a')) {
    if (!visible(a)) continue;
    const t = words(a);
    if (/[\u10A0-\u10FF]/.test(t) && t.length < 16) add('nav-word', a, t);
  }

  // ---- hit areas
  // A point past the window's edge, or past the edge of a list that scrolls in its own box (the
  // admin's rail), lies where nothing is pressed until the list is scrolled: the control is not
  // short of it. A box that merely hides its overflow is not this - a hit area it cuts is lost.
  const scrolls = v => v === 'auto' || v === 'scroll';
  const clipBox = el => { for (let p = el.parentElement; p && p !== document.body; p = p.parentElement) { const cs = getComputedStyle(p); if (scrolls(cs.overflowX) || scrolls(cs.overflowY)) return p.getBoundingClientRect(); } return null; };
  const hitAt = (el, x, y) => {
    if (x < 0 || y < 0 || x >= W || y >= innerHeight) return true;
    const c = clipBox(el);
    if (c && (x < c.left || x >= c.right || y < c.top || y >= c.bottom)) return true;
    return document.elementsFromPoint(x, y).some(e => e === el || el.contains(e) || e.contains(el) && e.matches('label'));
  };
  for (const el of document.querySelectorAll('a[href], button, [role="button"], [role="tab"], [role="switch"], input:not([type="hidden"]), select, textarea, summary')) {
    if (!visible(el) || el.closest(SCROLLERS)) continue;
    const r = el.getBoundingClientRect();
    if (r.top < 0 || r.bottom > innerHeight) continue;                       // measured where it can be pressed
    // A link inside a sentence (WCAG 2.5.8's inline exception), through any wrapper that only sets
    // its weight or slant: "<p>... <b><a>Folio</a></b> ...</p>" is read against the paragraph.
    let p = el.parentElement;
    while (p && /^(B|STRONG|EM|I|SMALL|SPAN)$/.test(p.tagName) && (p.innerText || '').trim() === (el.innerText || '').trim() && p.parentElement) p = p.parentElement;
    const inline = el.tagName === 'A' && p && /^(P|LI|DD|SPAN|EM|STRONG|B|SMALL|FIGCAPTION|BLOCKQUOTE|TD)$/.test(p.tagName) && (p.innerText || '').trim().length > (el.innerText || '').trim().length + 12;
    if (inline) continue;
    const type = (el.getAttribute('type') || '').toLowerCase();
    if ((type === 'checkbox' || type === 'radio') && el.closest('label')) continue;   // the label is the target
    // A control (button, field, a link drawn as a pill or a tile) is 44px, or 36px with a 44px hit
    // area; a link drawn as words is a 24px target (WCAG 2.5.8), as the app's standalone links are.
    const cs = getComputedStyle(el), bgc = cs.backgroundColor;
    const drawn = (bgc && bgc !== 'transparent' && alpha(bgc) > 0.02) || px(cs.borderTopWidth) > 0 || px(cs.paddingLeft) >= 8 || /button|btn|chip|tile|pill/.test(cls(el).join(' '));
    const control = !cls(el).includes('folio-link') && (el.tagName !== 'A' || drawn);
    const need = control ? 43.5 : 23.5, half = need / 2;
    const cx = (r.left + r.right) / 2, cy = (r.top + r.bottom) / 2;
    const okH = r.height >= need || (hitAt(el, cx, cy - half) && hitAt(el, cx, cy + half));
    const okW = r.width >= need || (hitAt(el, cx - half, cy) && hitAt(el, cx + half, cy));
    const small = control && (r.height < 35.5 || r.width < 35.5) && !(okH && okW);
    if (!okH || !okW) add('hit', el, `${control ? 'control' : 'link'} ${Math.round(r.width)}x${Math.round(r.height)}${small ? ' under 36' : ''}`);
  }

  // ---- headings: a lone short word on the last line
  for (const h of document.querySelectorAll('h1, h2, h3')) {
    if (!visible(h)) continue;
    // A heading laid out as a row (a name and its state badge side by side) has items, not lines:
    // a badge that sits lower than the name is not a word left alone on a line.
    if (/flex|grid/.test(getComputedStyle(h).display)) continue;
    const range = document.createRange(); range.selectNodeContents(h);
    // A line is the rects that share its height: a count set smaller beside the name ("The rest of
    // the work <em>4 pieces</em>") has a lower top on the same line, and is not a line of its own.
    const rects = [...range.getClientRects()].filter(x => x.width > 2).sort((a, b) => a.top - b.top);
    const rows = [];
    for (const x of rects) { const row = rows[rows.length - 1]; if (row && x.top < row.bottom - 2) { row.items.push(x); row.bottom = Math.max(row.bottom, x.bottom); } else rows.push({ bottom: x.bottom, items: [x] }); }
    if (rows.length < 2) continue;
    const last = rows[rows.length - 1].items;
    const lw = last.reduce((s, x) => s + x.width, 0), hw = h.getBoundingClientRect().width;
    if (lw < hw * 0.18 && !/\s/.test(words(h).split(/\s+/).slice(-1)[0] || '')) add('widow', h, `last line ${Math.round(lw)} of ${Math.round(hw)}`);
  }

  // ---- names, h1, ids
  for (const el of document.querySelectorAll('a[href], button, [role="button"]')) {
    if (!visible(el)) continue;
    const name = (el.getAttribute('aria-label') || el.getAttribute('title') || el.innerText || '').trim() || [...el.querySelectorAll('img[alt]')].map(i => i.alt).join('').trim()
      || (el.getAttribute('aria-labelledby') || '').split(/\s+/).map(id => (document.getElementById(id) || {}).textContent || '').join('').trim();
    if (!name) add('name', el, el.outerHTML.slice(0, 80));
  }
  const h1s = [...document.querySelectorAll('h1')].filter(visible);
  if (h1s.length !== 1) out.push({ kind: 'h1', sel: '', host: '', text: h1s.map(words).join(' | '), detail: `${h1s.length} h1` });
  const ids = {}; for (const el of document.querySelectorAll('[id]')) ids[el.id] = (ids[el.id] || 0) + 1;
  for (const [id, n] of Object.entries(ids)) if (n > 1) out.push({ kind: 'dup-id', sel: '#' + id, host: '', text: '', detail: `${n} times` });

  // one finding per kind+selector+detail
  const seen = new Set(), uniq = [];
  for (const f of out) { const k = f.kind + '|' + f.sel + '|' + f.detail; if (!seen.has(k)) { seen.add(k); uniq.push(f); } }
  return { label, W, theme: document.documentElement.getAttribute('data-theme') || 'light', path: location.pathname + location.search, n: uniq.length, findings: uniq.slice(0, 150) };
};
'deep audit ready';
