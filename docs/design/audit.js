// Measures every desktop frame of the design sheet at a list of widths and reports what a reader
// would see as broken: anything poking out of the frame, text clipped by its own box, and two
// separate pieces (buttons, words, pictures) lying on top of each other. Runs in the page.
(() => {
  const widths = [320, 344, 360, 375, 390, 430, 540, 600, 640, 768, 820, 900, 1024, 1100, 1200, 1280, 1440, 1600, 1920];
  const frames = [...document.querySelectorAll('.doc .screen')].filter(f => !f.classList.contains('js-copy') && f.closest('.d-sec'));
  const SCROLLERS = '.stack, .filters .chips, .hero__faces .chips, .boards__tabs, .orb__stage, pre, .chat__log, .otp, .tabs, .ad__nav, .tbl-wrap';
  const atomSel = 'a, button, h1, h2, h3, p, img, input, select, textarea, .tile, .chip, .tag, .meta, b, q, dt, dd, li, figcaption, label, .dot';
  const report = {};
  const txt = el => (el.textContent || '').trim().replace(/\s+/g, ' ').slice(0, 26);
  const cls = el => (typeof el.className === 'string' ? el.className : '').split(' ').filter(Boolean).slice(0, 2).join('.');
  const name = el => el.tagName.toLowerCase() + (cls(el) ? '.' + cls(el) : '') + (txt(el) ? '“' + txt(el) + '”' : '');
  const inside = (a, b) => a.left >= b.left - 1 && a.right <= b.right + 1 && a.top >= b.top - 1 && a.bottom <= b.bottom + 1;
  const saved = new Map();
  for (const f of frames) {
    const frame = f.closest('.frame');
    saved.set(f, f.style.cssText); saved.set(frame, frame.style.cssText);
    frame.style.gridColumn = '1 / -1'; frame.style.maxWidth = 'none'; frame.style.width = 'auto'; frame.style.justifySelf = 'start';
  }
  for (const W of widths) {
    for (const f of frames) { f.style.width = W + 'px'; f.style.maxWidth = 'none'; f.style.marginInline = '0'; }
    void document.body.offsetHeight;
    for (const f of frames) {
      if (f.classList.contains('screen--phone') && W > 430) continue;
      const sec = f.closest('.d-sec').id;
      const fid = f.id || (f.closest('.frame').querySelector('.frame__c span') || {}).textContent || sec;
      const fr = f.getBoundingClientRect();
      const issues = [];
      const all = [...f.querySelectorAll('*')].filter(el => el.getClientRects().length && getComputedStyle(el).visibility !== 'hidden');
      for (const el of all) {
        if (el.closest(SCROLLERS) || el.tagName === 'use' || el.tagName === 'path') continue;
        const r = el.getBoundingClientRect(); if (r.width === 0) continue;
        if (r.right > fr.right + 1 || r.left < fr.left - 1) issues.push('overflow ' + name(el) + ' ' + Math.round(r.left - fr.left) + '..' + Math.round(r.right - fr.left) + '/' + W);
      }
      for (const el of all) {
        if (el.closest(SCROLLERS) || !el.childNodes.length) continue;
        const cs = getComputedStyle(el);
        // a label cut by its own box: ellipsis or plain overflow:hidden, both are a word the reader never sees
        // (a nowrap label wider than its box pokes out of a visible box just the same)
        if (cs.whiteSpace === 'nowrap' && el.scrollWidth > el.clientWidth + 1 && el.clientWidth > 0) issues.push('clipped ' + name(el) + ' ' + el.scrollWidth + '>' + el.clientWidth);
      }
      // 2b. text flush against the frame's edge: the page gutter was lost somewhere
      const FULLBLEED = '.film, .ftb, .ad__rail, .ad__top, .orb__stage, .cv, .cmd, .sheet, .ad__sheet, .dlg, .auth__pic, .chat, .tbl-wrap, .mgrid';
      for (const el of f.querySelectorAll('h1, h2, h3, p, .btn, .card__title, .meta, b, label, input, .tile, .chip')) {
        if (el.closest(FULLBLEED) || el.closest(SCROLLERS) || !el.getClientRects().length) continue;
        const r = el.getBoundingClientRect(); if (r.width < 4) continue;
        if (r.left - fr.left < 10) issues.push('flush ' + name(el) + ' left ' + Math.round(r.left - fr.left));
        if (fr.right - r.right < 10 && getComputedStyle(el).textAlign !== 'right') issues.push('flush ' + name(el) + ' right ' + Math.round(fr.right - r.right));
      }
      // 2c. a mark that is not in the middle of its tile or button
      for (const el of f.querySelectorAll('.tile, .ibtn, .btn--icon, .who i, .mark, .film__play, .player__play')) {
        const svg = el.querySelector('svg'); if (!svg || !el.getClientRects().length) continue;
        const a = el.getBoundingClientRect(), b = svg.getBoundingClientRect();
        const dx = (a.left + a.right) / 2 - (b.left + b.right) / 2, dy = (a.top + a.bottom) / 2 - (b.top + b.bottom) / 2;
        if (Math.abs(dx) > 2 || Math.abs(dy) > 2) issues.push('off-centre ' + name(el) + ' ' + Math.round(dx) + ',' + Math.round(dy));
      }
      const hasText = el => [...el.childNodes].some(n => n.nodeType === 3 && n.textContent.trim());
      const atoms = [...f.querySelectorAll(atomSel + ', span')]
        .filter(el => (el.tagName !== 'SPAN' || hasText(el)) && !el.closest(SCROLLERS + ', .chat, .orbit__it, .assist, .sheet__top, .cmd, .cmd__veil, .dlg, .ad__sheet, .toast2') && el.getClientRects().length)
        .map(el => ({ el, r: el.getBoundingClientRect() })).filter(a => a.r.width > 2 && a.r.height > 2);
      for (let i = 0; i < atoms.length; i++) for (let j = i + 1; j < atoms.length; j++) {
        const a = atoms[i], b = atoms[j];
        if (a.el.contains(b.el) || b.el.contains(a.el)) continue;
        // the stair: the words card lies over the portrait card's edge on purpose
        if ((a.el.closest('.tcard') && b.el.closest('.pcard')) || (b.el.closest('.tcard') && a.el.closest('.pcard'))) continue;
        const x = Math.min(a.r.right, b.r.right) - Math.max(a.r.left, b.r.left), y = Math.min(a.r.bottom, b.r.bottom) - Math.max(a.r.top, b.r.top);
        if (x > 4 && y > 4 && !inside(a.r, b.r) && !inside(b.r, a.r)) issues.push('overlap ' + name(a.el) + ' × ' + name(b.el) + ' ' + Math.round(x) + 'x' + Math.round(y));
      }
      if (issues.length) (report[sec + ' · ' + fid] = report[sec + ' · ' + fid] || {})[W] = issues.slice(0, 6).concat(issues.length > 6 ? ['+' + (issues.length - 6) + ' more'] : []);
    }
  }
  for (const [el, css] of saved) el.style.cssText = css;
  return JSON.stringify({ frames: frames.length, widths: widths.length, report });
})()
