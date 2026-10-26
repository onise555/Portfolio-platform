// The design sheet's audit, pointed at the live app. Runs in the page (dev server on :4200), walks
// routes through the Angular router (pushState + popstate, so one page load serves every route)
// and reports what a reader would see as broken at the current viewport width: the page scrolling
// sideways, anything poking out of the viewport, a nowrap label cut by its own box, two separate
// pieces lying on top of each other, text flush against the edge, an icon off-centre in its tile,
// text under 11px, a control under 24px tall.
window.__folioAudit = (label) => {
  const W = innerWidth, issues = [];
  const root = document.documentElement;
  if (root.scrollWidth > W + 1) issues.push('page scrolls sideways ' + root.scrollWidth + '>' + W);
  const SCROLLERS = 'pre, code, table, .tbl-wrap, [data-scroll], canvas, folio-ring, .ring, .orbit, [class*="orbit"], [class*="carousel"]';
  const OVERLAY = '[role="dialog"], dialog, .sheet, .folio-sheet, [class*="menu"], [class*="dialog"], [class*="toast"], folio-assistant-launcher, [class*="assistant"], [class*="launcher"]';
  const txt = el => (el.textContent || '').trim().replace(/\s+/g, ' ').slice(0, 24);
  const cls = el => (typeof el.className === 'string' ? el.className : '').split(' ').filter(Boolean).slice(0, 2).join('.');
  const name = el => el.tagName.toLowerCase() + (cls(el) ? '.' + cls(el) : '') + (txt(el) ? '"' + txt(el) + '"' : '');
  // Hidden for the eye, kept for a screen reader: the visually-hidden pattern (clip-path inset(50%),
  // clip rect(0 0 0 0), or a 1px box with its overflow cut), on the element or an ancestor.
  const srOnly = el => { for (let e = el; e && e !== document.body; e = e.parentElement) { const s = getComputedStyle(e);
    if (s.clipPath === 'inset(50%)' || /rect\(0(px)?,? 0(px)?,? 0(px)?,? 0(px)?\)/.test(s.clip)) return true;
    const b = e.getBoundingClientRect(); if (b.width <= 1 && b.height <= 1 && s.overflow === 'hidden') return true; } return false; };
  const visible = el => {
    const cs = getComputedStyle(el);
    if (!el.getClientRects().length || cs.visibility === 'hidden' || cs.opacity === '0') return false;
    if (srOnly(el)) return false;
    // Inside a closed <details> only its own summary shows - at every level: a summary is hidden
    // too when the details it opens sits inside another one that is closed.
    for (let d = el.closest('details:not([open])'); d; d = d.parentElement && d.parentElement.closest('details:not([open])')) {
      const own = d.querySelector(':scope > summary');
      if (el !== d && !(own && own.contains(el))) return false;
    }
    const r = el.getBoundingClientRect();
    return !(r.right < -500 || r.left > innerWidth + 500 || r.bottom < -500);
  };
  const all = [...document.querySelectorAll('body *')].filter(el => !['svg', 'path', 'use', 'g', 'circle', 'rect', 'line', 'polyline', 'defs', 'symbol', 'script', 'style'].includes(el.tagName.toLowerCase()) && visible(el));
  for (const el of all) {
    if (el.closest(SCROLLERS) || el.closest(OVERLAY)) continue;
    const r = el.getBoundingClientRect(); if (r.width === 0) continue;
    if (r.right > W + 1 || r.left < -1) issues.push('overflow ' + name(el) + ' ' + Math.round(r.left) + '..' + Math.round(r.right) + '/' + W);
  }
  for (const el of all) {
    if (el.closest(SCROLLERS) || !el.childNodes.length) continue;
    const cs = getComputedStyle(el);
    if (cs.whiteSpace === 'nowrap' && el.clientWidth > 0 && el.scrollWidth > el.clientWidth + 1 && cs.textOverflow !== 'clip') issues.push('clipped ' + name(el) + ' ' + el.scrollWidth + '>' + el.clientWidth);
    if (cs.textOverflow === 'ellipsis' && el.scrollWidth > el.clientWidth + 1) issues.push('ellipsis ' + name(el));
  }
  const FULLBLEED = 'header, footer, [class*="band"], [class*="film"], [class*="hero__visual"], [class*="cover"], [class*="player"], [class*="poster"], .admin-shell__rail, [class*="rail"], [class*="topbar"], [class*="top-bar"]';
  for (const el of document.querySelectorAll('h1, h2, h3, p, label, .folio-button, .folio-chip, li, dt, dd, figcaption, input, textarea, select')) {
    if (!visible(el) || el.closest(FULLBLEED) || el.closest(SCROLLERS) || el.closest(OVERLAY)) continue;
    const r = el.getBoundingClientRect(); if (r.width < 4) continue;
    const cs = getComputedStyle(el);  // the words start after the element's own padding
    const left = r.left + parseFloat(cs.paddingLeft), right = r.right - parseFloat(cs.paddingRight);
    if (left < 10 && left > -1) issues.push('flush ' + name(el) + ' left ' + Math.round(left));
    if (W - right < 10 && W - right > -1 && cs.textAlign !== 'right') issues.push('flush ' + name(el) + ' right ' + Math.round(W - right));
  }
  for (const el of document.querySelectorAll('.folio-button--icon, folio-brand .tile, folio-brand a, [class*="tile"], [class*="__icon-button"], [class*="icon-button"]')) {
    const svg = el.querySelector('svg, img'); if (!svg || !visible(el) || el.closest(OVERLAY)) continue;
    const a = el.getBoundingClientRect(), b = svg.getBoundingClientRect();
    const dx = (a.left + a.right) / 2 - (b.left + b.right) / 2, dy = (a.top + a.bottom) / 2 - (b.top + b.bottom) / 2;
    if (Math.abs(dx) > 2 || Math.abs(dy) > 2) issues.push('off-centre ' + name(el) + ' ' + Math.round(dx) + ',' + Math.round(dy));
  }
  for (const el of all) {
    if (el.closest(OVERLAY)) continue;
    const hasText = [...el.childNodes].some(n => n.nodeType === 3 && n.textContent.trim());
    if (!hasText) continue;
    const fs = parseFloat(getComputedStyle(el).fontSize);
    if (fs < 11) issues.push('tiny ' + name(el) + ' ' + fs + 'px');
  }
  for (const el of document.querySelectorAll('a[href], button, [role="button"], input:not([type="hidden"]), select, textarea')) {
    if (!visible(el) || el.closest(OVERLAY)) continue;
    const r = el.getBoundingClientRect(); if (r.width === 0 || r.height === 0) continue;
    if (r.height < 24) issues.push('small target ' + name(el) + ' ' + Math.round(r.width) + 'x' + Math.round(r.height));
  }
  // overlaps: atoms sorted by top, compared only while their vertical ranges meet
  // a bar stuck to the bottom of the viewport (a save bar) lies over whatever scrolls under it by design
  const stickyBar = el => { for (let p = el; p && p !== document.body; p = p.parentElement) { const cs = getComputedStyle(p); if (cs.position === 'sticky' && cs.insetBlockEnd === '0px') return true; } return false; };
  const atomSel = 'a, button, h1, h2, h3, h4, p, img, video, input, select, textarea, label, li, dt, dd, figcaption, blockquote, .folio-chip, .folio-tag, folio-brand';
  // The part of an element a reader can see: its box cut by every ancestor that clips (a list that
  // scrolls inside its own box - the admin's rail - hides what lies past its edge, and that part
  // lies over nothing). Null when nothing of it is left.
  const shown = el => {
    let r = el.getBoundingClientRect(), left = r.left, top = r.top, right = r.right, bottom = r.bottom;
    for (let p = el.parentElement; p && p !== document.body; p = p.parentElement) {
      const cs = getComputedStyle(p);
      if (cs.overflowX === 'visible' && cs.overflowY === 'visible') continue;
      const c = p.getBoundingClientRect();
      left = Math.max(left, c.left); top = Math.max(top, c.top); right = Math.min(right, c.right); bottom = Math.min(bottom, c.bottom);
      if (right <= left || bottom <= top) return null;
    }
    return { left, top, right, bottom, width: right - left, height: bottom - top };
  };
  const atoms = [...document.querySelectorAll(atomSel + ', span')]
    .filter(el => visible(el) && (el.tagName !== 'SPAN' || [...el.childNodes].some(n => n.nodeType === 3 && n.textContent.trim())) && !el.closest(SCROLLERS) && !el.closest(OVERLAY) && !stickyBar(el))
    .map(el => ({ el, r: shown(el) })).filter(a => a.r && a.r.width > 2 && a.r.height > 2).sort((a, b) => a.r.top - b.r.top).slice(0, 1200);
  const inside = (a, b) => a.left >= b.left - 1 && a.right <= b.right + 1 && a.top >= b.top - 1 && a.bottom <= b.bottom + 1;
  let overlaps = 0;
  for (let i = 0; i < atoms.length; i++) {
    for (let j = i + 1; j < atoms.length; j++) {
      const a = atoms[i], b = atoms[j];
      if (b.r.top >= a.r.bottom - 4) break;
      if (a.el.contains(b.el) || b.el.contains(a.el)) continue;
      const x = Math.min(a.r.right, b.r.right) - Math.max(a.r.left, b.r.left), y = Math.min(a.r.bottom, b.r.bottom) - Math.max(a.r.top, b.r.top);
      if (x > 4 && y > 4 && !inside(a.r, b.r) && !inside(b.r, a.r)) { if (overlaps++ < 8) issues.push('overlap ' + name(a.el) + ' x ' + name(b.el) + ' ' + Math.round(x) + 'x' + Math.round(y)); }
    }
  }
  // a fixed thing (the assistant pill, a toast) lying on the footer's links once the page is scrolled to its end
  const fixed = all.filter(el => getComputedStyle(el).position === 'fixed' && el.getBoundingClientRect().width > 20);
  if (fixed.length) {
    const y0 = scrollY; scrollTo(0, document.documentElement.scrollHeight);
    for (const f of fixed) {
      const a = f.getBoundingClientRect();
      for (const el of document.querySelectorAll('footer a, footer button, footer p, footer span')) {
        if (!el.getClientRects().length || f.contains(el)) continue;
        const b = el.getBoundingClientRect();
        const x = Math.min(a.right, b.right) - Math.max(a.left, b.left), y = Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top);
        if (x > 4 && y > 4) { issues.push('fixed-over-footer ' + name(f) + ' x ' + name(el) + ' ' + Math.round(x) + 'x' + Math.round(y)); break; }
      }
    }
    scrollTo(0, y0);
  }
  return { label, W, n: issues.length, issues: issues.slice(0, 30), title: document.title };
};
window.__go = (path, ms) => new Promise(res => {
  history.pushState({}, '', path); dispatchEvent(new PopStateEvent('popstate'));
  setTimeout(res, ms || 1600);
});
window.__sweep = async (paths, ms) => {
  const out = {};
  for (const p of paths) {
    await __go(p, ms);
    for (let i = 0; i < 6 && document.querySelector('[aria-busy="true"], .skeleton, [class*="skeleton"]'); i++) await new Promise(r => setTimeout(r, 500));
    const r = __folioAudit(p);
    out[p] = r.n ? { title: r.title, issues: r.issues, n: r.n } : 'ok ' + r.title;
  }
  return out;
};
window.__firstHref = (prefix, not) => {
  const a = [...document.querySelectorAll('a[href^="' + prefix + '"]')].find(a => !(not || []).some(n => a.getAttribute('href').endsWith(n)));
  return a ? a.getAttribute('href') : null;
};
window.__allHrefs = (prefix, not, max) => [...new Set([...document.querySelectorAll('a[href^="' + prefix + '"]')].map(a => a.getAttribute('href')).filter(h => !(not || []).some(n => h.endsWith(n))))].slice(0, max || 8);
'harness ready';
