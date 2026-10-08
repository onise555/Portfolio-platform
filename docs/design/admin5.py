"""The owner's side on the design sheet: the shell, the overview, lists, the editor, media, the inbox,
share links, layout, notifications and delivery, account and security - on the same tokens, phone
to desktop. `inject(s)` returns the sheet with sections 14-20 and their CSS and icons added."""

ICONS = ''.join(f'<symbol id="i-{k}" viewBox="0 0 24 24">{p}</symbol>' for k, p in {
    'menu': '<path d="M4 7h16M4 12h16M4 17h16"/>',
    'search': '<circle cx="11" cy="11" r="7"/><path d="M20 20l-3.5-3.5"/>',
    'plus': '<path d="M12 5v14M5 12h14"/>',
    'dots': '<circle cx="5" cy="12" r="1.6" fill="currentColor" stroke="none"/><circle cx="12" cy="12" r="1.6" fill="currentColor" stroke="none"/><circle cx="19" cy="12" r="1.6" fill="currentColor" stroke="none"/>',
    'trash': '<path d="M4 7h16M10 11v6M14 11v6M6 7l1 13h10l1-13M9 7V4h6v3"/>',
    'upload': '<path d="M12 16V4M6 10l6-6 6 6M4 20h16"/>',
    'bell': '<path d="M6 16V11a6 6 0 0 1 12 0v5l2 2H4zM10 20a2 2 0 0 0 4 0"/>',
    'shield': '<path d="M12 3l8 3v6c0 5-3.5 8-8 9-4.5-1-8-4-8-9V6z"/>',
    'image': '<rect x="3" y="4" width="18" height="16" rx="2"/><circle cx="9" cy="10" r="2"/><path d="M21 16l-5-5-8 9"/>',
    'user': '<circle cx="12" cy="8" r="4"/><path d="M4 21a8 8 0 0 1 16 0"/>',
    'tag': '<path d="M3 12V4h8l10 10-8 8z"/><circle cx="7.5" cy="8.5" r="1.3" fill="currentColor" stroke="none"/>',
    'share': '<circle cx="18" cy="5" r="3"/><circle cx="6" cy="12" r="3"/><circle cx="18" cy="19" r="3"/><path d="M8.6 13.5l6.8 4M15.4 6.5l-6.8 4"/>',
    'chart': '<path d="M4 20V10M10 20V4M16 20v-8M22 20H2"/>',
    'layout': '<rect x="3" y="3" width="18" height="18" rx="2"/><path d="M3 10h18M10 10v11"/>',
    'palette': '<path d="M12 3a9 9 0 0 0 0 18c1.5 0 2-1 2-2s-1-2 0-3 3 0 4-1 2-2 2-3a9 9 0 0 0-8-9z"/><circle cx="8" cy="10" r="1.2" fill="currentColor" stroke="none"/><circle cx="12" cy="7" r="1.2" fill="currentColor" stroke="none"/><circle cx="16" cy="10" r="1.2" fill="currentColor" stroke="none"/>',
    'server': '<rect x="3" y="4" width="18" height="6" rx="1.5"/><rect x="3" y="14" width="18" height="6" rx="1.5"/><path d="M7 7h.01M7 17h.01"/>',
    'inbox': '<path d="M4 13l2-8h12l2 8v6H4zM4 13h5l1 2h4l1-2h5"/>',
    'page': '<path d="M6 3h8l4 4v14H6zM14 3v4h4M9 12h6M9 16h6"/>',
    'sparkles': '<path d="M12 3l1.8 4.7L18 9.5l-4.2 1.8L12 16l-1.8-4.7L6 9.5l4.2-1.8zM5 17l.8 2 2 .8-2 .8L5 22l-.8-2-2-.8 2-.8z"/>',
    'drag': '<circle cx="9" cy="6" r="1.4" fill="currentColor" stroke="none"/><circle cx="15" cy="6" r="1.4" fill="currentColor" stroke="none"/><circle cx="9" cy="12" r="1.4" fill="currentColor" stroke="none"/><circle cx="15" cy="12" r="1.4" fill="currentColor" stroke="none"/><circle cx="9" cy="18" r="1.4" fill="currentColor" stroke="none"/><circle cx="15" cy="18" r="1.4" fill="currentColor" stroke="none"/>',
    'dashboard': '<rect x="3" y="3" width="8" height="8" rx="1.5"/><rect x="13" y="3" width="8" height="5" rx="1.5"/><rect x="13" y="10" width="8" height="11" rx="1.5"/><rect x="3" y="13" width="8" height="8" rx="1.5"/>',
    'folder': '<path d="M3 6h6l2 2h10v11H3z"/>',
    'settings': '<circle cx="12" cy="12" r="3"/><path d="M12 2v3M12 19v3M2 12h3M19 12h3M4.9 4.9l2.1 2.1M17 17l2.1 2.1M4.9 19.1L7 17M17 7l2.1-2.1"/>',
    'video': '<rect x="3" y="6" width="13" height="12" rx="2"/><path d="M16 10l5-3v10l-5-3z"/>',
    'key': '<circle cx="8" cy="14" r="4"/><path d="M11 11l9-9M16 6l2 2M19 3l2 2"/>',
    'refresh': '<path d="M20 12a8 8 0 1 1-2.3-5.7M20 4v5h-5"/>',
    'mail': '<rect x="3" y="5" width="18" height="14" rx="2"/><path d="M3 7l9 6 9-6"/>',
    'phone': '<rect x="7" y="2" width="10" height="20" rx="2"/><path d="M11 18h2"/>',
    'globe': '<circle cx="12" cy="12" r="9"/><path d="M3 12h18M12 3a14 14 0 0 1 0 18M12 3a14 14 0 0 0 0 18"/>',
}.items())

CSS = r'''
/* ============ the owner's side ============ */
.ad { display: grid; grid-template-columns: 240px minmax(0, 1fr); min-height: 720px; background: var(--bg); position: relative; }
.ad__rail { display: grid; grid-template-rows: auto minmax(0, 1fr) auto; gap: 10px; padding: 12px; border-right: 1px solid var(--border); background: var(--panel); min-width: 0; }
.ad__brand { display: flex; align-items: center; gap: 10px; height: 44px; padding: 0 8px; font-weight: 600; font-size: 14.5px; color: var(--ink); white-space: nowrap; }
.ad__brand .mark { width: 28px; height: 28px; border-radius: 7px; font-size: 13px; flex: none; }
.ad__nav { display: grid; align-content: start; gap: 12px; overflow: auto; scrollbar-width: none; }
.ad__g { display: grid; gap: 2px; } .ad__g > .meta { padding: 6px 10px 4px; font-size: 11px; }
.ad__a { display: flex; align-items: center; gap: 10px; height: 38px; padding: 0 10px; border: 1px solid transparent; border-radius: 9px; color: var(--muted); font-size: 14px; font-weight: 500; white-space: nowrap; }
.ad__a svg.i { width: 18px; height: 18px; color: var(--faint); flex: none; }
.ad__a:hover { background: var(--raised); color: var(--ink); }
.ad__a.on { background: var(--surface); color: var(--ink); border-color: var(--border); box-shadow: 0 1px 2px rgb(0 0 0 / .05); } .ad__a.on svg.i { color: var(--ink); }
.ad__a small { margin-left: auto; font: 500 11.5px var(--mono); color: var(--faint); }
.ad__foot { display: grid; gap: 4px; padding-top: 10px; border-top: 1px solid var(--border); }
.ad__site { display: flex; align-items: center; gap: 10px; height: 36px; padding: 0 10px; border-radius: 9px; font-size: 13.5px; font-weight: 500; color: var(--muted); white-space: nowrap; } .ad__site svg.i { width: 16px; height: 16px; flex: none; }
.ad__who { display: flex; align-items: center; gap: 10px; padding: 6px 8px; font-size: 13.5px; color: var(--ink); white-space: nowrap; } .ad__who i { display: inline-grid; place-items: center; width: 28px; height: 28px; border-radius: 50%; background: var(--raised); border: 1px solid var(--border); font: 600 11px var(--font); font-style: normal; flex: none; }
.ad__main { display: grid; grid-template-rows: auto minmax(0, 1fr); min-width: 0; }
.ad__top { display: flex; align-items: center; gap: 12px; height: 56px; padding: 0 24px; border-bottom: 1px solid var(--border); background: color-mix(in oklab, var(--bg) 90%, transparent); backdrop-filter: blur(12px); position: sticky; top: 0; z-index: 3; }
.ad__menu { display: none; }
.ad__crumb { display: flex; align-items: center; gap: 8px; font-size: 14px; color: var(--muted); min-width: 0; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; } .ad__crumb b { color: var(--ink); font-weight: 600; }
.ad__search { margin-left: auto; display: flex; align-items: center; gap: 8px; height: 36px; padding: 0 10px; border: 1px solid var(--border); border-radius: 9px; background: var(--surface); color: var(--faint); font-size: 13.5px; width: 220px; flex: none; } .ad__search svg.i { width: 16px; height: 16px; } .ad__search .meta { margin-left: auto; font-size: 11px; }
.ad__body { padding: 24px 24px 48px; display: grid; gap: 20px; align-content: start; max-width: 1120px; width: 100%; min-width: 0; }
.ph { display: grid; gap: 12px; } .ph__r { display: flex; align-items: center; justify-content: space-between; gap: 16px; flex-wrap: wrap; }
.ph__t { display: grid; gap: 4px; min-width: 0; } .ph__t p { color: var(--muted); font-size: 14.5px; max-width: 60ch; }
.ph__a { display: flex; gap: 8px; flex-wrap: wrap; }
.tabs { display: flex; flex-wrap: wrap; gap: 2px; border-bottom: 1px solid var(--border); }
.tabs a { position: relative; display: inline-flex; align-items: center; gap: 6px; height: 40px; padding: 0 12px; color: var(--muted); font-size: 14px; font-weight: 500; white-space: nowrap; }
.tabs a.on { color: var(--ink); } .tabs a.on::after { content: ''; position: absolute; left: 10px; right: 10px; bottom: -1px; height: 2px; background: var(--ink); border-radius: 2px; }
.tabs a small { font: 500 11px var(--mono); color: var(--faint); }
.pill { display: inline-flex; align-items: center; gap: 6px; height: 24px; padding: 0 9px; border-radius: 999px; font: 500 12.5px var(--font); background: var(--raised); color: var(--muted); white-space: nowrap; }
.pill::before { content: ''; width: 6px; height: 6px; border-radius: 50%; background: currentColor; opacity: .75; }
.pill--pub { background: color-mix(in oklab, var(--signal) 14%, transparent); color: var(--signal); }
.pill--sch { background: var(--accentSoft); color: var(--accent); }
.pill--bad { background: color-mix(in oklab, var(--error) 12%, transparent); color: var(--error); }
.pill--arch { opacity: .7; }
.kpis { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 12px; }
.kpi { display: grid; gap: 6px; padding: 18px 20px; border: 1px solid var(--border); border-radius: 14px; background: var(--surface); min-width: 0; align-content: start; }
.kpi .meta { font-size: 11.5px; } .kpi b { font-size: 30px; font-weight: 500; letter-spacing: -0.03em; color: var(--ink); line-height: 1; font-variant-numeric: tabular-nums; }
.kpi .d { font-size: 13px; color: var(--muted); } .kpi .d i { font-style: normal; color: var(--signal); font-weight: 500; } .kpi .d i.bad { color: var(--error); }
.kpi svg.sp { width: 100%; height: 28px; margin-top: 2px; overflow: visible; } .kpi svg.sp path { fill: none; stroke: var(--accent); stroke-width: 1.5; stroke-linejoin: round; } .kpi svg.sp .a { fill: var(--accentSoft); stroke: none; }
.two { display: grid; grid-template-columns: minmax(0, 7fr) minmax(0, 5fr); gap: 16px; align-items: start; }
.two--eq { grid-template-columns: repeat(2, minmax(0, 1fr)); }
.box { display: grid; gap: 14px; padding: 20px; border: 1px solid var(--border); border-radius: 14px; background: var(--surface); min-width: 0; align-content: start; }
.box__h { display: flex; align-items: baseline; justify-content: space-between; gap: 12px; } .box__h h3 { font-size: 16px; }
.act { display: grid; } .act > div { display: grid; grid-template-columns: 32px minmax(0, 1fr) auto; gap: 12px; align-items: center; padding-block: 10px; border-top: 1px solid var(--border); font-size: 14px; } .act > div:first-child { border-top: 0; padding-top: 0; } .act > div:last-child { padding-bottom: 0; }
.act .tile { width: 32px; height: 32px; border-radius: 8px; } .act .tile svg.i { width: 16px; height: 16px; }
.act b { display: block; color: var(--ink); font-weight: 600; font-size: 14px; } .act .sub { display: block; color: var(--muted); font-size: 13px; }
.act .meta { white-space: nowrap; }
.tbl-wrap { border: 1px solid var(--border); border-radius: 14px; background: var(--surface); padding: 6px 16px; overflow-x: auto; }
.tbl { width: 100%; border-collapse: collapse; font-size: 14px; }
.tbl th { text-align: left; padding: 10px 12px; font-family: var(--mono); font-size: 11.5px; letter-spacing: .06em; text-transform: uppercase; color: var(--faint); font-weight: 500; border-bottom: 1px solid var(--border); white-space: nowrap; }
.tbl td { padding: 10px 12px; border-bottom: 1px solid var(--border); vertical-align: middle; color: var(--text); }
.tbl tr:last-child td { border-bottom: 0; }
.tbl td:first-child, .tbl th:first-child { padding-left: 0; } .tbl td:last-child, .tbl th:last-child { padding-right: 0; text-align: right; }
.tbl .t { display: flex; align-items: center; gap: 12px; min-width: 0; } .tbl .t img { width: 56px; aspect-ratio: 3 / 2; object-fit: cover; border-radius: 6px; flex: none; background: var(--raised); }
.tbl .t > div { min-width: 0; overflow-wrap: anywhere; } .tbl .t > div > b { display: block; font-weight: 600; color: var(--ink); } .tbl .t > div > span { display: block; font-size: 12.5px; color: var(--faint); }
.tbl .t .tile { flex: none; }
.tbl .num { font-family: var(--mono); font-size: 12.5px; color: var(--muted); white-space: nowrap; }
.tbl .ibtn { width: 32px; height: 32px; }
.bar { display: flex; align-items: center; gap: 10px; flex-wrap: wrap; } .bar .inp { width: 260px; height: 38px; } .bar .sel { height: 38px; width: auto; min-width: 150px; } .bar .meta { margin-left: auto; }
.chk { width: 16px; height: 16px; border: 1px solid var(--control); border-radius: 4px; display: inline-block; vertical-align: middle; background: var(--surface); } .chk.on { background: var(--ink); border-color: var(--ink); }
.ed { display: grid; grid-template-columns: minmax(0, 1fr) 300px; gap: 20px; align-items: start; }
.ed__m { display: grid; gap: 16px; min-width: 0; }
.ed__bar { position: sticky; top: 56px; z-index: 2; display: flex; align-items: center; gap: 12px; flex-wrap: wrap; padding-block: 12px; margin-top: -8px; background: var(--bg); border-bottom: 1px solid var(--border); }
.ed__bar .h3 { font-size: 20px; margin-right: 2px; } .ed__bar .ph__a { margin-left: auto; }
.fset { display: grid; gap: 14px; padding: 20px; border: 1px solid var(--border); border-radius: 14px; background: var(--surface); min-width: 0; }
.fset__h { display: flex; justify-content: space-between; align-items: baseline; gap: 12px; flex-wrap: wrap; } .fset__h b { font-size: 15px; color: var(--ink); } .fset__h span { font-size: 13px; color: var(--muted); }
.frow { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 14px; }
.rail2 { display: grid; gap: 12px; position: sticky; top: 76px; min-width: 0; }
.rail2 .box { padding: 16px; gap: 10px; } .rail2 .box__h h3 { font-size: 14.5px; }
.rail2 .btn { justify-content: flex-start; }
.pick { display: flex; align-items: center; gap: 10px; min-height: 48px; padding: 5px 6px 5px 5px; border: 1px solid var(--border); border-radius: 10px; background: var(--bg); min-width: 0; } .pick img { width: 54px; aspect-ratio: 3 / 2; object-fit: cover; border-radius: 6px; flex: none; } .pick > div { flex: 1; min-width: 0; } .pick b { display: block; font-size: 14px; line-height: 1.3; color: var(--ink); overflow-wrap: anywhere; } .pick span { display: block; font-size: 12px; color: var(--faint); } .pick .btn--small { height: 30px; padding: 0 10px; flex: none; }
.sw { display: inline-flex; align-items: center; gap: 10px; font-size: 14.5px; color: var(--ink); cursor: pointer; } .sw i { width: 36px; height: 22px; border-radius: 999px; background: var(--control); position: relative; flex: none; transition: background .15s; } .sw i::after { content: ''; position: absolute; top: 3px; left: 3px; width: 16px; height: 16px; border-radius: 50%; background: #fff; transition: left .15s; } .sw i.on { background: var(--signal); } .sw i.on::after { left: 17px; }
.mgrid { display: grid; grid-template-columns: repeat(5, minmax(0, 1fr)); gap: 12px; }
.mitem { display: grid; gap: 6px; min-width: 0; align-content: start; } .mitem img { width: 100%; aspect-ratio: 1; object-fit: cover; border-radius: 10px; background: var(--raised); } .mitem b { font-size: 13px; line-height: 1.3; color: var(--ink); overflow-wrap: anywhere; } .mitem span { font: 500 11px var(--mono); color: var(--faint); text-transform: uppercase; letter-spacing: .05em; }
.mitem.is-sel img { outline: 2px solid var(--accent); outline-offset: 2px; }
.mitem.unused span { color: var(--error); }
.msg2 { display: grid; gap: 6px; padding: 14px 16px; border-radius: 12px; background: var(--panel); font-size: 14.5px; color: var(--text); line-height: 1.5; } .msg2 .meta { font-size: 11px; }
.msg2--mine { background: var(--accentSoft); }
.stars { color: var(--ink); letter-spacing: 2px; font-size: 13px; }
.dlg { position: absolute; inset: 0; z-index: 6; display: grid; place-items: center; padding: 16px; background: color-mix(in oklab, var(--ink) 40%, transparent); }
.dlg__c { width: min(440px, 100%); display: grid; gap: 14px; padding: 24px; border: 1px solid var(--border); border-radius: 16px; background: var(--surface); box-shadow: var(--shadowLg); }
.dlg__c h3 { font-size: 18px; } .dlg__c p { color: var(--muted); font-size: 14.5px; } .dlg__a { display: flex; justify-content: flex-end; gap: 8px; flex-wrap: wrap; }
.btn--danger { background: var(--error); color: #fff; border-color: var(--error); }
.steps2 { display: grid; gap: 10px; } .step2 { display: grid; grid-template-columns: 28px minmax(0, 1fr); gap: 12px; align-items: start; font-size: 14px; color: var(--text); } .step2 i { display: grid; place-items: center; width: 28px; height: 28px; border-radius: 50%; background: var(--raised); color: var(--ink); font: 500 12px var(--mono); font-style: normal; } .step2 i.ok { background: var(--signal); color: #fff; }
.code2 { font: 500 13px/1.4 var(--mono); padding: 10px 12px; border-radius: 8px; background: var(--panel); border: 1px solid var(--border); color: var(--ink); display: flex; justify-content: space-between; gap: 12px; align-items: center; min-width: 0; } .code2 span { min-width: 0; overflow-wrap: anywhere; }
.sec-row { display: grid; grid-template-columns: 20px 36px minmax(0, 1fr) auto auto; gap: 12px; align-items: center; padding-block: 10px; border-top: 1px solid var(--border); } .sec-row:first-child { border-top: 0; padding-top: 0; } .sec-row:last-child { padding-bottom: 0; }
.sec-row b { display: block; font-size: 14.5px; color: var(--ink); } .sec-row .sub { display: block; font-size: 12.5px; color: var(--faint); } .sec-row .drag { color: var(--faint); cursor: grab; } .sec-row .drag svg.i { width: 16px; height: 16px; }
.sec-row .tile { width: 36px; height: 36px; border-radius: 9px; } .sec-row .tile svg.i { width: 16px; height: 16px; }
.chan { display: grid; grid-template-columns: 36px minmax(0, 1fr) auto; gap: 12px; align-items: center; padding-block: 12px; border-top: 1px solid var(--border); } .chan:first-child { border-top: 0; padding-top: 0; } .chan:last-child { padding-bottom: 0; }
.chan b { display: block; font-size: 14.5px; color: var(--ink); } .chan .sub { display: block; font-size: 13px; color: var(--muted); } .chan .tile { width: 36px; height: 36px; border-radius: 9px; } .chan .tile svg.i { width: 16px; height: 16px; }
.chan .ph__a { flex-wrap: nowrap; }
.ad__sheet { position: absolute; inset: 0; z-index: 7; background: var(--bg); display: grid; grid-template-rows: auto minmax(0, 1fr); padding: 0 16px 20px; }
.ad__sheet .ad__nav { padding-top: 8px; } .ad__sheet .ad__a { height: 44px; font-size: 15.5px; }
.toast2 { position: absolute; left: 50%; bottom: 20px; translate: -50% 0; z-index: 8; }
.skel-rows { display: grid; gap: 10px; } .skel-rows .sk { height: 44px; border-radius: 8px; }
.empty { display: grid; gap: 10px; justify-items: center; text-align: center; padding: 40px 20px; border: 1px dashed var(--control); border-radius: 14px; color: var(--muted); font-size: 14.5px; } .empty b { color: var(--ink); font-size: 16px; }
.ad .lnk { font-size: 14px; }
.swcs { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 10px; }
.swc { display: grid; grid-template-columns: 36px minmax(0, 1fr) auto; gap: 10px; align-items: center; padding: 8px; border: 1px solid var(--border); border-radius: 10px; background: var(--bg); min-width: 0; }
.swc i { width: 36px; height: 36px; border-radius: 8px; border: 1px solid rgb(0 0 0 / .08); } .swc b { display: block; font-size: 13.5px; color: var(--ink); } .swc span { display: block; font: 500 11.5px var(--mono); color: var(--faint); }
.swc .btn--small { height: 28px; padding: 0 9px; font-size: 12.5px; }
.prev { display: grid; gap: 8px; padding: 12px; border: 1px solid var(--border); border-radius: 10px; background: var(--bg); }
.prev__hd { display: flex; justify-content: space-between; align-items: center; font-size: 11px; font-weight: 600; color: var(--ink); } .prev__pill { font-weight: 500; color: var(--muted); padding: 2px 8px; border: 1px solid var(--border); border-radius: 999px; }
.prev__card { display: grid; gap: 6px; padding: 10px; border: 1px solid var(--border); border-radius: 8px; background: var(--surface); } .prev__btn { display: block; width: 56px; height: 14px; border-radius: 4px; background: var(--ink); margin-top: 2px; }
.prev__row { display: flex; gap: 6px; } .prev__row i { flex: 1; height: 28px; border-radius: 4px; background: var(--raised); }
.prev--paper { background: #fff; border-color: #E2E4E9; aspect-ratio: 210 / 297; align-content: start; gap: 5px; padding: 14px; } .prev--paper .sk { animation: none; background: #EEF0F3; }
@container screen (max-width: 1023px) { .swcs { grid-template-columns: repeat(3, minmax(0, 1fr)); } }
@container screen (max-width: 600px) { .swcs { grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 8px; } .swc { grid-template-columns: 30px minmax(0, 1fr); } .swc i { width: 30px; height: 30px; } .swc .btn--small { grid-column: 2; justify-self: start; } }
@container screen (max-width: 1023px) {
  .ad { grid-template-columns: 64px minmax(0, 1fr); } .ad__rail { padding: 12px 10px; }
  .ad__rail .ad__brand span, .ad__rail .ad__g > .meta, .ad__rail .ad__a span, .ad__rail .ad__a small, .ad__rail .ad__site span, .ad__rail .ad__who span { display: none; }
  .ad__rail .ad__a { justify-content: center; padding: 0; } .ad__rail .ad__who { justify-content: center; padding-block: 6px; } .ad__rail .ad__site { justify-content: center; padding: 0; }
  .kpis { grid-template-columns: repeat(2, minmax(0, 1fr)); } .two, .two--eq { grid-template-columns: 1fr; } .ed { grid-template-columns: 1fr; } .rail2 { position: static; }
  .mgrid { grid-template-columns: repeat(4, minmax(0, 1fr)); } .ad__search { width: 180px; }
}
@container screen (max-width: 600px) {
  .ad { grid-template-columns: 1fr; min-height: 0; } .ad__rail { display: none; }
  .ad__top { padding: 0 16px; gap: 8px; } .ad__menu { display: inline-grid; } .ad__crumb { font-size: 14.5px; }
  .ad__search { width: 36px; padding: 0; justify-content: center; } .ad__search span, .ad__search .meta { display: none; }
  .ad__body { padding: 16px 16px 40px; gap: 16px; } .ad__body .h2 { font-size: 24px; } .ed__bar .h3 { font-size: 18px; } .ph__t p { font-size: 14px; } .tabs a { height: 36px; padding: 0 10px; font-size: 13.5px; }
  .kpis { grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 8px; } .kpi { padding: 14px; } .kpi b { font-size: 24px; }
  .frow { grid-template-columns: 1fr; } .mgrid { grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 10px; }
  .bar .inp, .bar .sel { width: 100%; } .bar .meta { margin-left: 0; }
  .tbl-wrap { padding: 4px 14px; }
  .tbl--cards thead { display: none; } .tbl--cards, .tbl--cards tbody { display: block; } .tbl--cards tr { display: grid; grid-template-columns: minmax(0, 1fr) auto; gap: 6px 12px; align-items: center; padding-block: 12px; border-bottom: 1px solid var(--border); } .tbl--cards tr:last-child { border-bottom: 0; }
  .tbl--cards td { display: block; min-width: 0; padding: 0 !important; border: 0; text-align: left !important; } .tbl--cards td.full { grid-column: 1; grid-row: 1; } .tbl--cards td:last-child { grid-column: 2; grid-row: 1; justify-self: end; align-self: start; } .tbl--cards td.hide { display: none; }
  .tbl--cards td:last-child .ph__a { flex-direction: column; align-items: stretch; gap: 6px; }
  .act > div > :nth-child(3) { grid-column: 2; justify-self: start; }
  .ph__r .ph__a { width: 100%; } .ph__r .ph__a .btn { flex: 1; }
  .ed__bar { position: static; } .ed__bar .ph__a { margin-left: 0; width: 100%; } .ed__bar .ph__a .btn { flex: 1; }
  .sec-row { grid-template-columns: 20px 36px minmax(0, 1fr); } .sec-row > :nth-child(n+4) { grid-column: 3; justify-self: start; }
  .chan { grid-template-columns: 36px minmax(0, 1fr); } .chan .ph__a { grid-column: 2; }
  .act > div { grid-template-columns: 32px minmax(0, 1fr); } .act .meta { grid-column: 2; }
  .box { padding: 16px; } .fset { padding: 16px; }
}
'''

I = lambda k, extra='': f'<svg class="i"{extra}><use href="#i-{k}"/></svg>'
ARROW = I('arrow')

NAV = [
    ('', [('overview', 'Overview', 'dashboard', None)]),
    ('Content', [('work', 'Work', 'folder', '9'), ('media', 'Media', 'image', '142'), ('profile', 'Profile & history', 'user', None), ('pages', 'Pages', 'page', '3'), ('taxonomy', 'Tags & categories', 'tag', None)]),
    ('Audience', [('inbox', 'Inbox', 'inbox', '3'), ('visits', 'Visits', 'chart', None), ('share', 'Share links', 'share', '4'), ('assistant', 'Conversations', 'chat', None)]),
    ('Site', [('site', 'Site settings', 'settings', None), ('layout', 'Layout', 'layout', None), ('look', 'Look', 'palette', None)]),
    ('You', [('copilot', 'Insights', 'sparkles', None), ('notifications', 'Notifications', 'bell', '1'), ('account', 'Account & security', 'shield', None), ('advanced', 'Advanced', 'server', None)]),
]
def nav(active):
    out = []
    for title, items in NAV:
        g = (f'<span class="meta">{title}</span>' if title else '')
        for key, label, icon, n in items:
            g += f'<a class="ad__a{" on" if key == active else ""}">{I(icon)}<span>{label}</span>' + (f'<small>{n}</small>' if n else '') + '</a>'
        out.append(f'<div class="ad__g">{g}</div>')
    return ''.join(out)
def rail(active):
    return ('<aside class="ad__rail"><a class="ad__brand"><span class="mark">F</span><span>Folio</span></a><nav class="ad__nav">' + nav(active) + '</nav>'
            '<div class="ad__foot"><a class="ad__site">' + I('globe') + '<span>View the site</span></a><div class="ad__who"><i>OT</i><span>Onise · owner</span></div></div></aside>')
def top(crumb):
    return ('<div class="ad__top"><button class="ibtn ad__menu js-adm-open" aria-label="Menu">' + I('menu') + '</button><div class="ad__crumb">' + crumb + '</div>'
            '<div class="ad__search">' + I('search') + '<span>Jump to…</span><span class="meta">⌘K</span></div><button class="ibtn" aria-label="Notifications">' + I('bell') + '</button></div>')
def screen(fid, active, crumb, body, extra='', style=''):
    return (f'<div class="screen s" id="{fid}"{(" style=" + chr(34) + style + chr(34)) if style else ""}><div class="ad">' + rail(active) + '<div class="ad__main">' + top(crumb) + '<div class="ad__body">' + body + '</div></div>' + extra + '</div></div>')
def pill(kind, text):
    return f'<span class="pill pill--{kind}">{text}</span>' if kind else f'<span class="pill">{text}</span>'
def spark(points, w=200, h=28):
    xs = [round(i * w / (len(points) - 1), 1) for i in range(len(points))]
    ys = [round(h - p * (h - 4) - 2, 1) for p in points]
    line = 'M' + ' L'.join(f'{x} {y}' for x, y in zip(xs, ys))
    area = line + f' L{w} {h} L0 {h} Z'
    return f'<svg class="sp" viewBox="0 0 {w} {h}" preserveAspectRatio="none"><path class="a" d="{area}"/><path d="{line}"/></svg>'
def kpi(label, value, delta, pts=None):
    return f'<div class="kpi"><span class="meta">{label}</span><b>{value}</b><span class="d">{delta}</span>' + (spark(pts) if pts else '') + '</div>'
def act(icon, title, sub, right):
    return f'<div><span class="tile">{I(icon)}</span><div><b>{title}</b><span class="sub">{sub}</span></div>{right}</div>'

# ---- 14 overview -------------------------------------------------------------------------------------------------
OVER = screen('adm-over', 'overview', '<b>Overview</b>',
    '<div class="ph"><div class="ph__r"><div class="ph__t"><h1 class="h2">Good afternoon, Onise</h1><p>7 pieces published · 2 drafts · 1 scheduled for Friday 10:00 · the site was last changed 2 hours ago.</p></div><div class="ph__a"><a class="btn btn--primary">' + I('plus') + 'New piece</a><a class="btn">View the site ' + I('ext') + '</a></div></div></div>'
    '<div class="kpis">' + kpi('Views · 30 days', '1,284', '<i>▲ 12%</i> vs the month before', [.2, .35, .3, .5, .45, .6, .55, .8, .7, .9, .85, 1]) + kpi('Feedback', '3 new', '2 awaiting a decision') + kpi('Share links', '4 active', '126 opens · 1 expires tomorrow') + kpi('Delivery', '1 parked', '<i class="bad">Telegram</i> · retry at 15:00') + '</div>'
    '<div class="two"><div class="box"><div class="box__h"><h3>Needs you</h3><a class="lnk">Inbox ' + ARROW + '</a></div><div class="act">'
    + act('inbox', 'A reference from Dato A. about Harbour', 'Awaiting your decision · 2 hours ago', '<a class="btn btn--small">Decide</a>')
    + act('mail', 'A CV request from mariam@lumen.studio', 'Fullstack lens · the PDF is ready to send', '<a class="btn btn--small">Send</a>')
    + act('bell', 'Telegram delivery parked', 'The bot token was refused twice · next attempt 15:00', '<a class="btn btn--small">Retry</a>')
    + act('folder', 'Ledger is scheduled', 'Publishes Friday 10:00 · cover and one block are in', '<span class="meta">Fri 10:00</span>')
    + '</div></div><div class="box"><div class="box__h"><h3>Recent activity</h3><a class="lnk">All ' + ARROW + '</a></div><div class="act">'
    + act('image', 'Signal Loss · boards', 'Added 4 pictures to “Style frames”', '<span class="meta">2 h</span>')
    + act('share', 'Share link for Lumen Studio', 'Opened 3 times today', '<span class="meta">4 h</span>')
    + act('page', 'Colophon', 'Published a new version', '<span class="meta">1 d</span>')
    + act('palette', 'Theme “Ink”', 'Revision 14 · accent #1D4ED8', '<span class="meta">2 d</span>')
    + '</div></div></div>'
    '<div class="box"><div class="box__h"><h3>Publish state</h3><span class="meta">By piece</span></div><div class="tbl-wrap" style="border:0;padding:0;background:transparent"><table class="tbl tbl--cards"><thead><tr><th>Piece</th><th>Face</th><th>State</th><th>Updated</th><th>Views · 30 d</th><th></th></tr></thead><tbody>'
    '<tr><td class="full"><div class="t"><img src="img/folio.jpg" alt=""><div><b>Folio</b><span>/work/folio</span></div></div></td><td class="hide">Fullstack</td><td>' + pill('pub', 'Published') + '</td><td class="num hide">3 Oct</td><td class="num">412</td><td><button class="ibtn">' + I('dots') + '</button></td></tr>'
    '<tr><td class="full"><div class="t"><img src="img/ledger.jpg" alt=""><div><b>Ledger</b><span>/work/ledger</span></div></div></td><td class="hide">Fullstack</td><td>' + pill('sch', 'Scheduled · Fri 10:00') + '</td><td class="num hide">today</td><td class="num">—</td><td><button class="ibtn">' + I('dots') + '</button></td></tr>'
    '<tr><td class="full"><div class="t"><img src="img/tbilisi-type.jpg" alt=""><div><b>Tbilisi Type</b><span>/work/tbilisi-type</span></div></div></td><td class="hide">Design</td><td>' + pill('', 'Draft') + '</td><td class="num hide">yesterday</td><td class="num">—</td><td><button class="ibtn">' + I('dots') + '</button></td></tr>'
    '</tbody></table></div></div>')

# ---- 15 work: the list and the editor -------------------------------------------------------------------------------
def wrow(img, title, slug, face, state, updated, views, chk=False):
    return (f'<tr><td class="hide"><span class="chk{" on" if chk else ""}"></span></td><td class="full"><div class="t"><img src="img/{img}.jpg" alt=""><div><b>{title}</b><span>/work/{slug}</span></div></div></td><td class="hide">{face}</td><td>{state}</td><td class="num hide">{updated}</td><td class="num">{views}</td><td><button class="ibtn" aria-label="More">' + I('dots') + '</button></td></tr>')
WORK = screen('adm-work', 'work', '<b>Work</b>',
    '<div class="ph"><div class="ph__r"><div class="ph__t"><h1 class="h2">Work</h1></div><div class="ph__a"><a class="btn">From a repository</a><a class="btn btn--primary">' + I('plus') + 'New piece</a></div></div>'
    '<div class="tabs"><a class="on">All work <small>9</small></a><a>From a repository</a><a>Bin <small>1</small></a></div></div>'
    '<div class="bar"><input class="inp" placeholder="Search by title or slug"><select class="inp sel"><option>Every face</option></select><select class="inp sel"><option>Any state</option></select><select class="inp sel"><option>Every discipline</option></select><span class="meta">9 pieces · sorted by updated</span></div>'
    '<div class="tbl-wrap"><table class="tbl tbl--cards"><thead><tr><th><span class="chk"></span></th><th>Piece</th><th>Face</th><th>State</th><th>Updated</th><th>Views · 30 d</th><th></th></tr></thead><tbody>'
    + wrow('signal-loss', 'Signal Loss', 'signal-loss', 'AI filmmaker', pill('pub', 'Published'), '2 h ago', '318')
    + wrow('folio', 'Folio', 'folio', 'Fullstack', pill('pub', 'Published'), '3 Oct', '412')
    + wrow('ledger', 'Ledger', 'ledger', 'Fullstack', pill('sch', 'Scheduled'), 'today', '—')
    + wrow('harbour', 'Harbour', 'harbour', 'AI filmmaker', pill('pub', 'Published'), '28 Sep', '206')
    + wrow('lantern-run', 'Lantern Run', 'lantern-run', 'Unity developer', pill('pub', 'Published'), '21 Sep', '97')
    + wrow('tbilisi-type', 'Tbilisi Type', 'tbilisi-type', 'Design', pill('', 'Draft'), 'yesterday', '—')
    + wrow('relay', 'Relay', 'relay', 'Fullstack', pill('arch', 'Archived'), '2 Aug', '31')
    + '</tbody></table></div>'
    '<div class="bar"><span class="meta">1–7 of 9</span><span class="ph__a" style="margin-left:auto"><a class="btn btn--small btn--icon" aria-label="Previous">' + I('left') + '</a><a class="btn btn--small btn--icon" aria-label="Next">' + I('right') + '</a></span></div>')

EDIT = screen('adm-edit', 'work', 'Work <span>/</span> <b>Signal Loss</b>',
    '<div class="ed__bar"><h2 class="h3">Signal Loss</h2>' + pill('pub', 'Published') + '<span class="meta">Saved 2 min ago</span><div class="ph__a"><a class="btn">Preview</a><a class="btn">Save</a><a class="btn btn--primary">Publish changes</a></div></div>'
    '<div class="tabs"><a>Content</a><a class="on">Facets <small>2</small></a><a>Boards <small>4</small></a><a>Media <small>18</small></a><a>SEO</a><a>Translations <small>KA</small></a><a>History <small>12</small></a></div>'
    '<div class="ed"><div class="ed__m">'
    '<div class="fset"><div class="fset__h"><b>Film</b><span>What the piece is, as a film</span></div><div class="frow"><div class="fld"><label>Format</label><select class="inp sel"><option>Short</option><option>Feature</option><option>Explainer</option></select></div><div class="fld"><label>Your role</label><input class="inp" value="Writer, director, editor"></div></div><div class="frow"><div class="fld"><label>Duration</label><input class="inp" value="11:00"></div><div class="fld"><label>Client <span>optional</span></label><input class="inp" placeholder="Who it was made for"></div></div></div>'
    '<div class="fset"><div class="fset__h"><b>Video &amp; poster</b><span>Picked from the library — never typed</span></div><div class="pick"><img src="img/signal-loss.jpg" alt=""><div><b>signal-loss-master.mp4</b><span>Video · 11:00 · 2.39:1 · 412 MB</span></div><a class="btn btn--small">Replace</a></div><div class="pick"><img src="img/signal-loss.jpg" alt=""><div><b>signal-loss-poster.jpg</b><span>Image · 2048×857</span></div><a class="btn btn--small">Change</a></div><span class="hint">A caption file (.vtt) can be added once uploaded with the video.</span></div>'
    '<div class="fset"><div class="fset__h"><b>Credits</b><span>In the order they are shown</span></div><div class="act"><div><span class="tile">' + I('user') + '</span><div><b>Levan T.</b><span class="sub">Music</span></div><span class="ph__a"><button class="ibtn" aria-label="Edit">' + I('settings') + '</button><button class="ibtn" aria-label="Remove">' + I('trash') + '</button></span></div><div><span class="tile">' + I('user') + '</span><div><b>Nino K.</b><span class="sub">Voice · the forecast</span></div><span class="ph__a"><button class="ibtn" aria-label="Edit">' + I('settings') + '</button><button class="ibtn" aria-label="Remove">' + I('trash') + '</button></span></div></div><a class="btn btn--small" style="justify-self:start">' + I('plus') + 'Add a credit</a></div>'
    '<div class="fset"><div class="fset__h"><b>Boards</b><span>Folders of pictures the public page shows as tabs</span></div><div class="chips"><span class="chip">Characters <small>6</small></span><span class="chip">Locations <small>9</small></span><span class="chip">Style frames <small>12</small></span><span class="chip">Private notes <small>3 · private</small></span></div><a class="lnk">Open the boards ' + ARROW + '</a></div>'
    '</div><aside class="rail2">'
    '<div class="box"><div class="box__h"><h3>Publish</h3>' + pill('pub', 'Live') + '</div><span class="small muted">Published 3 October · 318 views in 30 days</span><a class="btn btn--small">Schedule a change…</a><a class="btn btn--small">Unpublish</a></div>'
    '<div class="box"><div class="box__h"><h3>Address</h3></div><div class="code2"><span>/work/signal-loss</span><button class="ibtn" aria-label="Copy">' + I('copy') + '</button></div><span class="small muted">2 old addresses redirect here.</span></div>'
    '<div class="box"><div class="box__h"><h3>Preview &amp; copies</h3></div><a class="btn btn--small">Preview link · 1 hour</a><a class="btn btn--small">Duplicate</a><a class="btn btn--small" style="color:var(--error)">' + I('trash') + 'Move to bin</a></div>'
    '</aside></div>')

# ---- 16 media, inbox, share links ------------------------------------------------------------------------------------------
def mitem(img, name, used, sel=False):
    cls = 'mitem' + (' is-sel' if sel else '') + (' unused' if used == 'unused' else '')
    return f'<div class="{cls}"><img src="img/{img}.jpg" alt=""><b>{name}</b><span>{used}</span></div>'
MEDIA = screen('adm-media', 'media', '<b>Media</b>',
    '<div class="ph"><div class="ph__r"><div class="ph__t"><h1 class="h2">Media</h1></div><div class="ph__a"><a class="btn btn--primary">' + I('upload') + 'Upload</a></div></div><div class="tabs"><a class="on">Library <small>142</small></a><a>Collections <small>5</small></a></div></div>'
    '<div class="bar"><input class="inp" placeholder="Search by name or alt text"><div class="chips"><span class="chip on">All <small>142</small></span><span class="chip">Images <small>121</small></span><span class="chip">Video <small>9</small></span><span class="chip">Unused <small>11</small></span></div><span class="meta">2.1 GB of 10 GB</span></div>'
    '<div class="two"><div class="mgrid">' + mitem('signal-loss', 'signal-loss-poster.jpg', 'used in 3', True) + mitem('harbour', 'harbour-cover.jpg', 'used in 2') + mitem('folio', 'folio-cover.jpg', 'used in 1') + mitem('relay', 'relay-rack.jpg', 'used in 2') + mitem('ledger', 'ledger-notebook.jpg', 'unused') + mitem('lantern-run', 'lantern-01.jpg', 'used in 1') + mitem('tbilisi-type', 'tbilisi-poster-a.jpg', 'used in 1') + mitem('portrait', 'portrait.jpg', 'used in 2') + mitem('harbour', 'harbour-still-04.jpg', 'unused') + mitem('signal-loss', 'keeper-sheet.jpg', 'used in 1') + '</div>'
    '<div class="box"><img src="img/signal-loss.jpg" alt="" style="width:100%;aspect-ratio:16/9;object-fit:cover;border-radius:10px"><div><b class="ink">signal-loss-poster.jpg</b><p class="small muted">Image · JPEG · 2048×857 · 412 KB · uploaded 28 Sep</p></div><div class="fld"><label>Alt text</label><input class="inp" value="A radio mast at dusk, two red lights on"></div><div><span class="meta">Used in</span><div class="act" style="margin-top:6px"><div><span class="tile">' + I('video') + '</span><div><b>Signal Loss</b><span class="sub">Poster · cover</span></div><a class="lnk lnk--s">Open ' + ARROW + '</a></div><div><span class="tile">' + I('folder') + '</span><div><b>Boards › Style frames</b><span class="sub">Signal Loss</span></div><a class="lnk lnk--s">Open ' + ARROW + '</a></div></div></div><div class="ph__a"><a class="btn btn--small">Replace the file</a><a class="btn btn--small">Download</a><a class="btn btn--small" disabled>Delete</a></div><span class="hint">Deleting is offered once nothing uses it.</span></div></div>')

INBOX = screen('adm-inbox', 'inbox', '<b>Inbox</b>',
    '<div class="ph"><div class="ph__r"><div class="ph__t"><h1 class="h2">Inbox</h1><p>References people left, private notes, CV requests — in one list.</p></div><div class="ph__a"><a class="btn">Import</a><a class="btn">Their data…</a></div></div><div class="tabs"><a class="on">New <small>3</small></a><a>Awaiting a decision <small>2</small></a><a>Published <small>3</small></a><a>Handled <small>14</small></a></div></div>'
    '<div class="two"><div class="box" style="padding:8px 16px"><div class="act">'
    '<div style="grid-template-columns:minmax(0,1fr) auto"><div><span class="ph__a" style="gap:6px;margin-bottom:4px">' + pill('sch', 'Reference') + '<span class="meta">about Harbour</span></span><b>Dato A. · Founder, Harbour Logistics</b><span class="sub">“Ten days from a whiteboard photo to something our sales team actually plays…”</span></div><span class="meta">2 h</span></div>'
    '<div style="grid-template-columns:minmax(0,1fr) auto"><div><span class="ph__a" style="gap:6px;margin-bottom:4px">' + pill('', 'Private note') + '</span><b>anonymous</b><span class="sub">“Is the Ledger write-up coming? We are choosing a vendor this month.”</span></div><span class="meta">5 h</span></div>'
    '<div style="grid-template-columns:minmax(0,1fr) auto"><div><span class="ph__a" style="gap:6px;margin-bottom:4px">' + pill('pub', 'CV request') + '<span class="meta">Fullstack</span></span><b>mariam@lumen.studio</b><span class="sub">The PDF is ready · not sent yet</span></div><span class="meta">1 d</span></div>'
    '</div></div>'
    '<div class="box"><div class="box__h"><h3>Reference · about Harbour</h3>' + pill('sch', 'Awaiting a decision') + '</div><div class="msg2"><span class="meta">Dato A. · Founder, Harbour Logistics · 2 h ago · <span class="stars">★★★★★</span></span>Ten days from a whiteboard photo to something our sales team actually plays in meetings. The numbers in the film are ours, not placeholders.</div>'
    '<div class="ph__a"><a class="btn btn--primary btn--small">Publish on the site</a><a class="btn btn--small">Decline with a note</a><a class="btn btn--small">Mark handled</a></div>'
    '<div class="fld"><label>Your answer <span>goes by email · kept here</span></label><textarea class="inp" style="min-height:96px">Thank you, Dato — and for letting me use the real numbers.</textarea></div><div class="ph__a"><a class="btn btn--small">' + I('mail') + 'Send the answer</a><span class="meta" style="align-self:center">Sent once · 28 Sep 14:02</span></div>'
    '<div class="act" style="padding-top:8px;border-top:1px solid var(--border)"><div><span class="tile">' + I('user') + '</span><div><b>dato@harbour.ge</b><span class="sub">2 items · export or delete their data</span></div><a class="lnk lnk--s">Their data ' + ARROW + '</a></div></div></div></div>')

SHARE = screen('adm-share', 'share', '<b>Share links</b>',
    '<div class="ph"><div class="ph__r"><div class="ph__t"><h1 class="h2">Share links</h1><p>A private address for one reader: a pitch, a lens, the pieces to start with. The token is shown once.</p></div><div class="ph__a"><a class="btn btn--primary">' + I('plus') + 'New link</a></div></div></div>'
    '<div class="tbl-wrap"><table class="tbl tbl--cards"><thead><tr><th>Label</th><th>Lens</th><th>Highlighted</th><th>Opens</th><th>Expires</th><th>Status</th><th></th></tr></thead><tbody>'
    '<tr><td class="full"><div class="t"><div><b>Lumen Studio</b><span>Backend role · created 1 Oct</span></div></div></td><td class="hide">Engineer</td><td class="num hide">3 pieces</td><td class="num">42 opens</td><td class="num hide">in 14 d</td><td>' + pill('pub', 'Active') + '</td><td><button class="ibtn" aria-label="More">' + I('dots') + '</button></td></tr>'
    '<tr><td class="full"><div class="t"><div><b>Tbilisi Shorts jury</b><span>Film programme · created 20 Sep</span></div></div></td><td class="hide">Film</td><td class="num hide">2 pieces</td><td class="num">61 opens</td><td class="num hide">tomorrow</td><td>' + pill('sch', 'Expires soon') + '</td><td><button class="ibtn" aria-label="More">' + I('dots') + '</button></td></tr>'
    '<tr><td class="full"><div class="t"><div><b>Ludum Dare team</b><span>Game · created 2 Jul</span></div></div></td><td class="hide">Game</td><td class="num hide">1 piece</td><td class="num">23 opens</td><td class="num hide">—</td><td>' + pill('arch', 'Expired') + '</td><td><button class="ibtn" aria-label="More">' + I('dots') + '</button></td></tr>'
    '</tbody></table></div>'
    '<div class="two"><div class="fset"><div class="fset__h"><b>New link</b><span>For one reader</span></div><div class="frow"><div class="fld"><label>Label <span>only you see it</span></label><input class="inp" value="Lumen Studio"></div><div class="fld"><label>Lens</label><select class="inp sel"><option>Engineer</option><option>Film</option><option>Game</option></select></div></div><div class="fld"><label>Headline</label><input class="inp" value="Payments and identity work, with the receipts"></div><div class="fld"><label>Intro message <span>shown above Home</span></label><textarea class="inp" style="min-height:80px">Three pieces are highlighted for you — start there.</textarea></div><div class="fld"><label>Highlighted pieces <span>pick, never type</span></label><div class="chips"><span class="chip on">Ledger</span><span class="chip on">Folio</span><span class="chip on">Relay</span><span class="chip">' + I('plus', ' style="width:14px;height:14px"') + 'Add</span></div></div><div class="frow"><div class="fld"><label>Expires</label><select class="inp sel"><option>In 14 days</option><option>In 30 days</option><option>Never</option></select></div><div class="fld"><label>Access</label><select class="inp sel"><option>Anyone with the link</option></select></div></div><a class="btn btn--primary" style="justify-self:start">Create the link</a></div>'
    '<div class="box"><div class="box__h"><h3>Created</h3>' + pill('pub', 'Active') + '</div><p class="small muted">Copy it now — the token is not shown again.</p><div class="code2"><span>https://onise.dev/s/7Hq2…kL9</span><button class="ibtn" aria-label="Copy">' + I('copy') + '</button></div><div class="ph__a"><a class="btn btn--small">Open as the recipient ' + I('ext') + '</a><a class="btn btn--small">Deactivate</a></div><div class="act" style="padding-top:12px;border-top:1px solid var(--border)"><div><span class="tile">' + I('chart') + '</span><div><b>0 opens</b><span class="sub">Counted, nothing else is tracked</span></div><span class="meta">just now</span></div></div></div></div>')

# ---- 17 layout, notifications and delivery, account ---------------------------------------------------------------------------
def secrow(icon, title, sub, on=True):
    return f'<div class="sec-row"><span class="drag">{I("drag")}</span><span class="tile">{I(icon)}</span><div><b>{title}</b><span class="sub">{sub}</span></div><label class="sw"><i class="{"on" if on else ""}"></i></label><a class="btn btn--small">Edit</a></div>'
LAYOUT = screen('adm-layout', 'layout', '<b>Layout</b>',
    '<div class="ph"><div class="ph__r"><div class="ph__t"><h1 class="h2">Layout</h1><p>The order of Home, what each section shows and how. Drag to reorder; the preview is the live renderer.</p></div><div class="ph__a"><a class="btn">Preview as a visitor</a><a class="btn btn--primary">Save order</a></div></div><div class="tabs"><a class="on">Sections</a><a>Pinned work</a><a>Saved styles <small>4</small></a></div></div>'
    '<div class="two"><div class="box"><div class="box__h"><h3>Home · Fullstack</h3><span class="meta">8 sections</span></div><div>'
    + secrow('user', 'Hero', 'Stair · portrait left, words right') + secrow('folder', 'Selected work', 'Ring · 7 pieces · auto-turn 4 s') + secrow('video', 'Film', 'Full bleed · the first film with a clip') + secrow('chart', 'Profile', 'Bento · experience, skills, education, languages, one reference') + secrow('server', 'How this site is built', 'Card · engineers only', True) + secrow('page', 'Throughlines', 'Hidden on Home · still in the footer', False)
    + '</div><a class="btn btn--small" style="justify-self:start">' + I('plus') + 'Add a section</a></div>'
    '<div class="fset"><div class="fset__h"><b>Selected work</b><span>Ring · this face</span></div><div class="frow"><div class="fld"><label>Layout</label><select class="inp sel"><option>Ring (3D)</option><option>Grid</option><option>List</option></select></div><div class="fld"><label>Pieces</label><select class="inp sel"><option>Published · this face · 7</option></select></div></div><div class="frow"><div class="fld"><label>Auto-turn</label><select class="inp sel"><option>Every 4 s</option><option>Off</option></select></div><div class="fld"><label>Caption</label><select class="inp sel"><option>Left (desktop) · below (phone)</option></select></div></div><label class="sw"><i class="on"></i>Honour reduced motion (static grid)</label><div class="fld"><label>Phone</label><select class="inp sel"><option>Stage 230 · covers 210×140</option></select></div><div class="ph__a"><a class="btn btn--small btn--primary">Apply</a><a class="btn btn--small">Reset to the default</a></div></div></div>')

NOTIF = screen('adm-notif', 'notifications', '<b>Notifications</b>',
    '<div class="ph"><div class="ph__r"><div class="ph__t"><h1 class="h2">Notifications</h1><p>Where the site reaches you, and what it has sent.</p></div></div></div>'
    '<div class="two two--eq"><div class="box"><div class="box__h"><h3>Channels</h3></div><div>'
    '<div class="chan"><span class="tile">' + I('chat') + '</span><div><b>Telegram</b><span class="sub">Connected · @onise_folio_bot · last message 14:02</span></div><div class="ph__a"><a class="btn btn--small">Send a test</a><a class="btn btn--small">Reconnect</a></div></div>'
    '<div class="chan"><span class="tile">' + I('mail') + '</span><div><b>Email</b><span class="sub">SMTP · smtp.fastmail.com · verified</span></div><div class="ph__a"><a class="btn btn--small">Send a test</a></div></div>'
    '<div class="chan"><span class="tile">' + I('phone') + '</span><div><b>SMS</b><span class="sub">Not set up · +995 ··· 558</span></div><div class="ph__a"><a class="btn btn--small">Set up</a></div></div>'
    '<div class="chan"><span class="tile">' + I('bell') + '</span><div><b>Web push</b><span class="sub">2 devices · this laptop, the phone</span></div><div class="ph__a"><a class="btn btn--small">Send a test</a></div></div>'
    '</div></div>'
    '<div class="box"><div class="box__h"><h3>What you get told about</h3></div><label class="sw"><i class="on"></i>New feedback and references</label><label class="sw"><i class="on"></i>CV requests</label><label class="sw"><i class="on"></i>A share link opened for the first time</label><label class="sw"><i></i>Every visit summary · weekly</label><label class="sw"><i class="on"></i>Delivery problems</label><label class="sw"><i class="on"></i>Sign-ins from a new device</label></div></div>'
    '<div class="box"><div class="box__h"><h3>Delivery</h3><span class="meta">Outbox · last 24 h</span></div><div class="tbl-wrap" style="border:0;padding:0;background:transparent"><table class="tbl tbl--cards"><thead><tr><th>When</th><th>Channel</th><th>To</th><th>What</th><th>Status</th><th></th></tr></thead><tbody>'
    '<tr><td class="num hide">14:02</td><td class="hide">Telegram</td><td class="full"><div class="t"><div><b>New reference from Dato A.</b><span>Telegram · @onise</span></div></div></td><td class="hide">—</td><td>' + pill('pub', 'Sent') + '</td><td></td></tr>'
    '<tr><td class="num hide">13:40</td><td class="hide">Telegram</td><td class="full"><div class="t"><div><b>CV request from mariam@lumen.studio</b><span>Telegram · @onise</span></div></div></td><td class="hide">—</td><td>' + pill('bad', 'Parked · bot token refused') + '</td><td><a class="btn btn--small">' + I('refresh') + 'Retry</a></td></tr>'
    '<tr><td class="num hide">09:15</td><td class="hide">Email</td><td class="full"><div class="t"><div><b>Weekly visits</b><span>Email · onise@example.com</span></div></div></td><td class="hide">—</td><td>' + pill('pub', 'Sent') + '</td><td></td></tr>'
    '</tbody></table></div><span class="hint">Parked items retry at 15:00, then every hour, five times. Addresses the site no longer emails: 2 · <a class="lnk lnk--s">manage</a></span></div>')

ACCOUNT = screen('adm-account', 'account', '<b>Account &amp; security</b>',
    '<div class="ph"><div class="ph__r"><div class="ph__t"><h1 class="h2">Account &amp; security</h1></div></div><div class="tabs"><a class="on">Account &amp; security</a><a>Users <small>2</small></a></div></div>'
    '<div class="two two--eq">'
    '<div class="fset"><div class="fset__h"><b>Your name &amp; email</b></div><div class="fld"><label>Name</label><input class="inp" value="Onise Tsotskhalashvili"></div><div class="fld"><label>Email <span>a change is confirmed from the new address</span></label><div class="pick" style="padding:5px 6px 5px 14px"><div><b>onise@example.com</b><span>Verified</span></div><a class="btn btn--small">Change…</a></div></div><a class="btn btn--small" style="justify-self:start">Save</a></div>'
    '<div class="fset"><div class="fset__h"><b>Password</b><span>Changed 3 months ago</span></div><div class="fld"><label>Current password</label><input class="inp" type="password" value="••••••••••"></div><div class="fld"><label>New password <span>12+ characters</span></label><input class="inp" type="password"></div><a class="btn btn--small" style="justify-self:start">Change the password</a></div>'
    '<div class="fset"><div class="fset__h"><b>Two-factor</b>' + pill('pub', 'On') + '</div><p class="small muted">A code from your authenticator on every new device. Recovery codes get you in if the phone is gone.</p><div class="steps2"><div class="step2"><i class="ok">✓</i><span>Authenticator app paired · 12 Aug</span></div><div class="step2"><i class="ok">✓</i><span>Recovery codes downloaded · 8 of 10 unused</span></div><div class="step2"><i>3</i><span>Keep them somewhere that is not this laptop</span></div></div><div class="ph__a"><a class="btn btn--small">Download new recovery codes</a><a class="btn btn--small">Turn off…</a></div><span class="hint">Turning off asks for a code or your password.</span></div>'
    '<div class="fset"><div class="fset__h"><b>Passkeys</b><span>Sign in without a password</span></div><div class="act"><div><span class="tile">' + I('key') + '</span><div><b>MacBook · Touch ID</b><span class="sub">Added 2 Sep · last used today</span></div><span class="ph__a"><button class="ibtn" aria-label="Rename">' + I('settings') + '</button><button class="ibtn" aria-label="Remove">' + I('trash') + '</button></span></div><div><span class="tile">' + I('key') + '</span><div><b>iPhone</b><span class="sub">Added 2 Sep · last used 3 days ago</span></div><span class="ph__a"><button class="ibtn" aria-label="Rename">' + I('settings') + '</button><button class="ibtn" aria-label="Remove">' + I('trash') + '</button></span></div></div><a class="btn btn--small" style="justify-self:start">' + I('plus') + 'Add a passkey</a></div>'
    '<div class="fset"><div class="fset__h"><b>Sessions</b><span>Where you are signed in</span></div><div class="act"><div><span class="tile">' + I('server') + '</span><div><b>This laptop · Chrome</b><span class="sub">Tbilisi · now</span></div><span class="meta">current</span></div><div><span class="tile">' + I('phone') + '</span><div><b>iPhone · Safari</b><span class="sub">Tbilisi · 3 days ago</span></div><a class="btn btn--small">Sign out</a></div></div></div>'
    '<div class="fset"><div class="fset__h"><b>Users</b><span>Who can sign in here</span></div><div class="act"><div><span class="tile">OT</span><div><b>Onise</b><span class="sub">onise@example.com · owner</span></div><select class="inp sel" style="height:34px;width:auto"><option>Admin</option></select></div><div><span class="tile">NK</span><div><b>Nino K.</b><span class="sub">nino@example.com · invited 1 Oct</span></div><select class="inp sel" style="height:34px;width:auto"><option>Editor</option><option>Admin</option></select></div></div><span class="hint">The last admin cannot be demoted or removed — the site would have no owner.</span></div>'
    '</div>')

# ---- look (the theme studio), taxonomy, the cv builder -------------------------------------------------------------------------
def swatch(name, hexv, light=True):
    return f'<div class="swc"><i style="background:{hexv}"></i><div><b>{name}</b><span>{hexv}</span></div><a class="btn btn--small">Pick</a></div>'
LOOK = screen('adm-look', 'look', 'Look <span>/</span> <b>Ink</b>',
    '<div class="ed__bar"><h2 class="h3">Ink</h2>' + pill('pub', 'Live theme') + '<span class="meta">Revision 14 · saved 2 d ago</span><div class="ph__a"><a class="btn">Preview</a><a class="btn">Save a revision</a><a class="btn btn--primary">Apply to the site</a></div></div>'
    '<div class="tabs"><a class="on">Colours</a><a>Type</a><a>Shape &amp; space</a><a>Motion</a><a>Version history <small>14</small></a></div>'
    '<div class="ed"><div class="ed__m">'
    '<div class="fset"><div class="fset__h"><b>Light</b><span>Every pair is measured as you pick · AA or the field goes red</span></div><div class="swcs">' + swatch('Paper', '#FFFFFF') + swatch('Panel', '#F5F6F8') + swatch('Card', '#FFFFFF') + swatch('Raised', '#EEF0F3') + swatch('Border', '#E2E4E9') + swatch('Ink', '#0B0C0F') + swatch('Text', '#23252B') + swatch('Muted', '#575C68') + swatch('Faint', '#646974') + swatch('Accent', '#1D4ED8') + swatch('Available', '#15803D') + swatch('Error', '#C62828') + '</div><span class="hint">Faint on raised 4.8:1 · accent on paper 6.7:1 · everything above 4.5:1.</span></div>'
    '<div class="fset"><div class="fset__h"><b>Dark</b><span>Four surfaces that read apart</span></div><div class="swcs">' + swatch('Night', '#0B0C10') + swatch('Panel', '#0F1116') + swatch('Card', '#15171E') + swatch('Raised', '#1E2129') + swatch('Border', '#272A33') + swatch('Ink', '#F4F5F8') + swatch('Accent', '#8AB0FF') + swatch('Available', '#3DD68C') + '</div></div>'
    '<div class="fset"><div class="fset__h"><b>Motion</b><span>Durations and easing the whole site uses</span></div><div class="frow"><div class="fld"><label>Small <span>buttons, chips, links</span></label><select class="inp sel"><option>150 ms · ease-out</option></select></div><div class="fld"><label>Medium <span>cards, pill, menu</span></label><select class="inp sel"><option>300 ms · cubic(.2,0,0,1)</option></select></div></div><div class="frow"><div class="fld"><label>Large <span>page, ring, theme switch</span></label><select class="inp sel"><option>720 ms · cubic(.2,0,0,1)</option></select></div><div class="fld"><label>Theme switch</label><select class="inp sel"><option>Night rises from the bottom</option><option>Crossfade</option><option>None</option></select></div></div><label class="sw"><i class="on"></i>Respect “reduce motion” — static grid, no auto-turn, crossfades only</label></div>'
    '</div><aside class="rail2">'
    '<div class="box"><div class="box__h"><h3>Preview</h3><span class="meta">live</span></div><div class="prev"><div class="prev__hd"><b>Onise</b><span class="prev__pill">Work · About</span></div><div class="prev__card"><span class="sk" style="width:40%;height:10px"></span><span class="sk" style="width:90%;height:22px"></span><span class="sk" style="width:70%;height:22px"></span><span class="prev__btn"></span></div><div class="prev__row"><i></i><i></i><i></i></div></div><div class="ph__a"><a class="btn btn--small">Light</a><a class="btn btn--small">Dark</a><a class="btn btn--small">Phone</a></div></div>'
    '<div class="box"><div class="box__h"><h3>Version history</h3></div><div class="act"><div><span class="tile">14</span><div><b>Accent #1D4ED8</b><span class="sub">2 d ago · live</span></div><span class="meta">now</span></div><div><span class="tile">13</span><div><b>Panel added</b><span class="sub">3 d ago</span></div><a class="btn btn--small">Restore</a></div><div><span class="tile">12</span><div><b>Geist for everything</b><span class="sub">1 w ago</span></div><a class="btn btn--small">Restore</a></div></div><div class="fld"><label>Label this revision</label><input class="inp" placeholder="What changed, in a few words"></div></div>'
    '</aside></div>')

TAX = screen('adm-tax', 'taxonomy', '<b>Tags &amp; categories</b>',
    '<div class="ph"><div class="ph__r"><div class="ph__t"><h1 class="h2">Tags &amp; categories</h1><p>The words everything else points at. Nothing is deleted while it is used — merge it into another instead.</p></div><div class="ph__a"><a class="btn btn--primary">' + I('plus') + 'New</a></div></div><div class="tabs"><a>Disciplines <small>4</small></a><a class="on">Technologies <small>18</small></a><a>Tools <small>7</small></a><a>Tags <small>12</small></a></div></div>'
    '<div class="bar"><input class="inp" placeholder="Search"><select class="inp sel"><option>Every category</option></select><span class="meta">18 technologies · 2 unused</span></div>'
    '<div class="tbl-wrap"><table class="tbl tbl--cards"><thead><tr><th>Name</th><th>Category</th><th>Mark</th><th>Used in</th><th>Order</th><th></th></tr></thead><tbody>'
    '<tr><td class="full"><div class="t"><span class="tile tile--s"><svg><use href="#b-dotnet"/></svg></span><div><b>.NET</b><span>dotnet · dotnet.microsoft.com</span></div></div></td><td class="hide">Runtime</td><td class="hide">simple-icons</td><td class="num">6 places</td><td class="hide"><span class="ph__a"><button class="ibtn">' + I('left') + '</button><button class="ibtn">' + I('right') + '</button></span></td><td><span class="ph__a" style="justify-content:flex-end"><a class="btn btn--small">Used in…</a><a class="btn btn--small">Merge…</a></span></td></tr>'
    '<tr><td class="full"><div class="t"><span class="tile tile--s"><svg><use href="#b-angular"/></svg></span><div><b>Angular</b><span>angular · angular.dev</span></div></div></td><td class="hide">Framework</td><td class="hide">simple-icons · #DD0031</td><td class="num">2 places</td><td class="hide"><span class="ph__a"><button class="ibtn">' + I('left') + '</button><button class="ibtn">' + I('right') + '</button></span></td><td><span class="ph__a" style="justify-content:flex-end"><a class="btn btn--small">Used in…</a><a class="btn btn--small">Merge…</a></span></td></tr>'
    '<tr><td class="full"><div class="t"><span class="tile tile--s">Ef</span><div><b>EF Core</b><span>ef-core · learn.microsoft.com</span></div></div></td><td class="hide">Library</td><td class="hide">text mark</td><td class="num">1 place</td><td class="hide"><span class="ph__a"><button class="ibtn">' + I('left') + '</button><button class="ibtn">' + I('right') + '</button></span></td><td><span class="ph__a" style="justify-content:flex-end"><a class="btn btn--small">Used in…</a><a class="btn btn--small">Merge…</a></span></td></tr>'
    '<tr><td class="full"><div class="t"><span class="tile tile--s">Nx</span><div><b>NHibernate</b><span>nhibernate · unused</span></div></div></td><td class="hide">Library</td><td class="hide">text mark</td><td class="num">' + pill('', 'unused') + '</td><td class="hide"></td><td><span class="ph__a" style="justify-content:flex-end"><a class="btn btn--small">Merge…</a><a class="btn btn--small" style="color:var(--error)">Delete</a></span></td></tr>'
    '</tbody></table></div>'
    '<div class="two"><div class="box"><div class="box__h"><h3>“EF Core” is used in</h3><span class="meta">1 place</span></div><div class="act"><div><span class="tile">' + I('user') + '</span><div><b>Skills · EF Core</b><span class="sub">Advanced · evidence: Folio</span></div><a class="lnk lnk--s">Open ' + ARROW + '</a></div></div></div>'
    '<div class="fset"><div class="fset__h"><b>Merge “NHibernate” into…</b><span>Every reference moves; the old one is removed</span></div><div class="fld"><label>Technology</label><select class="inp sel"><option>Choose a technology…</option><option>EF Core</option></select></div><div class="ph__a"><a class="btn btn--danger btn--small">Yes, merge into “EF Core”</a><a class="btn btn--small">Cancel</a></div></div></div>')

CVB = screen('adm-cv', 'profile', 'Profile &amp; history <span>/</span> <b>CV</b>',
    '<div class="ph"><div class="ph__r"><div class="ph__t"><h1 class="h2">CV</h1><p>One CV per face, built from the same records as the site. Print it, send it by email, or let a reader request it.</p></div><div class="ph__a"><a class="btn">Preview</a><a class="btn">Download PDF</a><a class="btn btn--primary">Save</a></div></div><div class="tabs"><a>Profile</a><a>Experience <small>3</small></a><a>Education <small>1</small></a><a>Certificates <small>1</small></a><a>Skills <small>9</small></a><a>Languages <small>3</small></a><a>Awards <small>2</small></a><a class="on">CV</a><a>Fill from a CV</a></div></div>'
    '<div class="ed"><div class="ed__m">'
    '<div class="fset"><div class="fset__h"><b>Which CV</b><span>A lens picks the wording and the order</span></div><div class="frow"><div class="fld"><label>Lens</label><select class="inp sel"><option>Fullstack · engineer</option><option>AI filmmaker</option><option>Unity developer</option></select></div><div class="fld"><label>Language</label><select class="inp sel"><option>English</option><option>ქართული</option></select></div></div><div class="fld"><label>Headline for this CV</label><input class="inp" value="Backend engineer · .NET, PostgreSQL, Angular"></div></div>'
    '<div class="fset"><div class="fset__h"><b>Sections and order</b><span>Drag; switch off what this reader does not need</span></div><div>'
    + secrow('user', 'Experience', '3 roles · summaries and highlights') + secrow('folder', 'Selected projects', '3 of 7 · chosen below') + secrow('page', 'Education & certificates', '2 rows') + secrow('tag', 'Skills & languages', 'Core first, then Also') + secrow('sparkles', 'Awards', '2 rows', False)
    + '</div></div>'
    '<div class="fset"><div class="fset__h"><b>Projects on this CV</b><span>Pick from the published work</span></div><div class="chips"><span class="chip on">Folio</span><span class="chip on">Ledger</span><span class="chip on">Relay</span><span class="chip">Harbour</span><span class="chip">Signal Loss</span><span class="chip">Lantern Run</span></div></div>'
    '<div class="fset"><div class="fset__h"><b>Requests</b><span>What a reader gets from the Contact page</span></div><label class="sw"><i class="on"></i>Readers can request this CV by email</label><label class="sw"><i></i>Attach the PDF to the first answer automatically</label><span class="hint">Requests land in the Inbox as “CV request”; 2 so far this month.</span></div>'
    '</div><aside class="rail2"><div class="box"><div class="box__h"><h3>Preview</h3><span class="meta">A4 · 1 page</span></div><div class="prev prev--paper"><span class="sk" style="width:60%;height:14px"></span><span class="sk" style="width:40%;height:8px"></span><span class="sk" style="width:100%;height:1px;margin-top:6px"></span><span class="sk" style="width:30%;height:6px"></span><span class="sk" style="width:90%;height:8px"></span><span class="sk" style="width:85%;height:8px"></span><span class="sk" style="width:30%;height:6px;margin-top:6px"></span><span class="sk" style="width:80%;height:8px"></span></div><div class="ph__a"><a class="btn btn--small">Open the print view ' + I('ext') + '</a></div></div>'
    '<div class="box"><div class="box__h"><h3>Fill from a CV</h3></div><p class="small muted">Upload a PDF or paste text; the records are proposed, never written until you confirm each one.</p><a class="btn btn--small">' + I('upload') + 'Upload a CV…</a></div></aside></div>')

# ---- states: the confirm dialog, the phone menu, the skeleton, the empty list --------------------------------------------------
DLG = ('<div class="screen s" style="position:relative;height:420px;overflow:hidden"><div class="ad" style="min-height:0;height:100%">' + rail('work') + '<div class="ad__main">' + top('Work <span>/</span> <b>Relay</b>') + '<div class="ad__body"><div class="skel-rows"><span class="sk"></span><span class="sk" style="width:70%"></span><span class="sk" style="width:85%"></span></div></div></div>'
       '<div class="dlg"><div class="dlg__c"><h3>Move “Relay” to the bin?</h3><p>It leaves the site now. Old addresses answer 410 Gone, and the piece can be restored from the bin for 30 days.</p><div class="dlg__a"><a class="btn">Keep it</a><a class="btn btn--danger">Move to bin</a></div></div></div></div></div>')
PHMENU = ('<div class="screen screen--phone screen--fixed s"><div class="ad"><div class="ad__main">' + top('<b>Work</b>') + '<div class="ad__body"><div class="skel-rows"><span class="sk"></span><span class="sk" style="width:70%"></span></div></div></div></div>'
          '<div class="ad__sheet"><div class="sheet__top"><a class="ad__brand"><span class="mark">F</span><span>Folio</span></a><button class="ibtn" aria-label="Close">' + I('close') + '</button></div><nav class="ad__nav">' + nav('work') + '<div class="ad__foot"><a class="ad__site">' + I('globe') + '<span>View the site</span></a><div class="ad__who"><i>OT</i><span>Onise · owner</span></div></div></nav></div></div>')
STATES = ('<div class="screen s"><div class="ad"><div class="ad__main" style="grid-column:1/-1">' + top('<b>Share links</b>') + '<div class="ad__body"><div class="ph"><div class="ph__r"><div class="ph__t"><h1 class="h2">Share links</h1></div><div class="ph__a"><a class="btn btn--primary">' + I('plus') + 'New link</a></div></div></div>'
          '<div class="empty"><b>No share links yet</b>A share link is a private address for one reader: a pitch, a lens, the pieces to start with.<a class="btn btn--small">Create the first one</a></div>'
          '<div class="skel-rows"><span class="sk"></span><span class="sk" style="width:80%"></span></div>'
          '<span class="toast"><svg class="i"><use href="#i-check"/></svg>Saved · 2 s ago</span></div></div></div></div>')

def plan(*lines):
    return '<div class="note note--plan">' + ''.join(f'<p>{l}</p>' for l in lines) + '</div>'
def frame(label, w, html, phone_copy=None):
    out = f'<div class="frame"><span class="frame__c"><span>{label}</span><span>{w}</span></span>{html}</div>\n'
    if phone_copy:
        out += f'      <div class="frame"><span class="frame__c"><span>{label} · ტელეფონი</span><span>390</span></span><div class="screen screen--phone s js-copy" data-from="{phone_copy}"></div></div>\n'
    return out
def section(sid, n, title, desc, planlines, frames):
    return (f'\n\n  <!-- ===================================================== {n} -->\n  <section class="d-sec" id="{sid}">\n'
            f'    <div class="d-sec__h"><span class="d-n">{n}</span><div><h2>{title}</h2><p>{desc}</p></div></div>\n'
            f'    {plan(*planlines)}\n    <div class="row row--page">\n      ' + ''.join(frames) + '    </div>\n  </section>')

API = [('Site', 41, 'Site settings · Layout · Look · Pages · Redirects · Search piece by piece'), ('Work', 40, 'Work list · editor · facets · boards · bin · from a repository'),
       ('Portfolio', 29, 'Profile & history: profile, experience, education, certificates, skills, languages, awards'), ('Taxonomy', 24, 'Tags & categories: disciplines, technologies, tools, tags — usages, merge, order'),
       ('Feedback', 18, 'Inbox: decide, answer, handle, import, authors’ data'), ('Auth', 17, 'Sign in · 2FA · recovery codes · passkeys · forgot/reset · setup'), ('Users', 12, 'Account & security · Users (roles, last-admin guard)'),
       ('ShareLink', 12, 'Share links: create, highlight, lens, expiry, status, open as recipient'), ('Media', 13, 'Media: upload, replace, usages, collections, register a stored file'), ('Thread', 10, 'Pages › Throughlines'),
       ('Seo', 10, 'Site settings › Search, piece by piece'), ('Assistant', 10, 'Conversations · the public assistant'), ('Admin', 10, 'Overview · Activity · Delivery (outbox, retry)'), ('ContentSnapshot', 9, 'Look › Version history'),
       ('CvRequest', 6, 'Inbox › CV requests'), ('Theme', 5, 'Look › Themes'), ('Integration', 5, 'Advanced › Integrations'), ('Visit', 4, 'Visits'), ('Copilot', 2, 'Insights'), ('Telegram · Search · Schema · Ops · ErrorCatalogue', 5, 'Notifications › Telegram · ⌘K · Advanced › Composition schema, Error codes, Architecture')]
APITBL = ('<div class="cov-wrap"><table class="cov"><thead><tr><th>API ფაილი</th><th>ენდპოინტი</th><th>ადმინის ეკრანი</th></tr></thead><tbody>'
          + ''.join(f'<tr><td>{a}</td><td><code>{n}</code></td><td>{w}</td></tr>' for a, n, w in API)
          + f'<tr><td>სულ</td><td><code>{sum(n for _, n, _ in API)}</code></td><td>Folio.Api/Endpoints — დათვლილია <code>Map*</code> გამოძახებებით; BACKEND-MAP ამბობს 286</td></tr></tbody></table></div>')

ROUTES = [
 ('/admin/login · /forgot', 'შესვლა · აღდგენა', '10', 'ელფოსტა, პაროლი, passkey, 2FA კოდი, აღდგენის კოდი; rate-limit „wait N minutes“; setup პირველ გაშვებაზე'),
 ('/admin', 'Overview', '15', 'KPI (ნახვები, უკუკავშირი, ბმულები, მიწოდება), Needs you, ბოლო მოქმედებები, გამოქვეყნების მდგომარეობა'),
 ('/admin/work', 'Work · სია', '16', 'ძებნა, სახე/მდგომარეობა/დისციპლინა, ცხრილი, ჯგუფური ქმედება, პეიჯერი'),
 ('/admin/work/new · /:id', 'Work · რედაქტორი', '16', 'Content (სათაური, slug, ბლოკები), Facets (Code/Film/Game/Design/Sequence/Gallery/Provenance), Boards, Media, SEO, Translations, History; Publish/Schedule/Unpublish, Preview token, Duplicate, Bin'),
 ('/admin/work/bin', 'Work · Bin', 'სია', 'წაშლილი ნამუშევრები 30 დღე: Restore, Delete for good'),
 ('/admin/work/from-repository', 'Work · From a repository', 'ფორმა', 'GitHub მისამართი → წინადადება (სათაური, სტეკი, README-დან რეზიუმე, სტატისტიკა) → დადასტურებით იქმნება'),
 ('/admin/media · /:id', 'Media · ბიბლიოთეკა · დეტალი', '17', 'ატვირთვა (ვიდეო ნაწილებად), alt, გამოყენება, Replace, Download, Delete (უსარგებლო მხოლოდ)'),
 ('/admin/media/collections', 'Media · კოლექციები', 'სია+ფორმა', 'სახელი, რიგი, საჯარო/არა, ფაილების არჩევა'),
 ('/admin/system/media-register', 'Register a stored file', 'ფორმა', 'უკვე ატვირთული ფაილის რეგისტრაცია ბიბლიოთეკაში (ადმინი)'),
 ('/admin/profile', 'Profile', 'ფორმა', 'სახელი, სათაური, ბიო (ka/en), ლოკაცია, დროის სარტყელი, ხელმისაწვდომობა + ტექსტი, პორტრეტი (პიკერი), სოციალური ბმულები, უკუკავშირის პოლიტიკა, ენები'),
 ('/admin/portfolio/new', 'ახალი პორტფოლიო', 'ფორმა', 'slug, სახელი, ენა — პირველი გაშვება'),
 ('/admin/history/experience', 'Experience', 'სია+ფორმა', 'როლი, კომპანია (+url, ლოგო პიკერით), ტიპი, თარიღები, რეზიუმე, highlights, დისციპლინები, რიგი'),
 ('/admin/history/education', 'Education', 'სია+ფორმა', 'დაწესებულება, პროგრამა, თარიღები, აღწერა, ლოგო, რიგი'),
 ('/admin/history/certificates', 'Certificates', 'სია+ფორმა', 'სათაური, გამცემი, თარიღი, credential url, სურათი, დისციპლინები'),
 ('/admin/history/skills', 'Skills', 'სია+ფორმა', 'ტექნოლოგია (პიკერი), დონე, ჯგუფი (Core/Also), შენიშვნა, მტკიცებულება (ნამუშევრის პიკერი), რიგი'),
 ('/admin/history/languages', 'Languages', 'სია+ფორმა', 'ენა, დონე, რიგი'),
 ('/admin/history/awards', 'Awards', 'სია+ფორმა', 'სათაური, გამცემი, თარიღი, შენიშვნა, url, ნამუშევარი (პიკერი)'),
 ('/admin/studio/cv-import', 'Fill from a CV', '18b', 'PDF/ტექსტი → შემოთავაზებული ჩანაწერები → თითოეული დასტურით'),
 ('/admin/pages · /:id', 'Pages', 'სია+რედაქტორი', 'სათაური, slug, kind (Colophon…), ბლოკები, SEO, ენა/თარგმანი, ფუტერში/ჰედერში, რიგი, გამოქვეყნება'),
 ('/admin/threads · /:id', 'Throughlines', 'სია+რედაქტორი', 'სათაური, თეზისი, მტკიცებულება (ნამუშევარი + ლინზა + შენიშვნა + ბლოკის ანკერი), რიგი'),
 ('/admin/translations', 'Translations', 'სია', 'რა არის ნათარგმნი (ka/en) ნამუშევრებზე, გვერდებზე, ბლოკებზე; ბმული რედაქტორში'),
 ('/admin/taxonomy', 'Tags & categories', '18b', 'დისციპლინები, ტექნოლოგიები, ხელსაწყოები, ტეგები: სახელი, slug, კატეგორია, ნიშანი/url, გამოყენება, რიგი, შერწყმა'),
 ('/admin/feedback · /:id · /import', 'Inbox', '17', 'რეფერენსი/შენიშვნა/CV: გადაწყვეტა, პასუხი ელფოსტით, handled, იმპორტი, ავტორის მონაცემები (ექსპორტი/წაშლა)'),
 ('/admin/visits', 'Visits', 'დეტალი', 'ნახვები დროში, გვერდები, წყაროები, გაზიარების ბმულები, ასისტენტთან საუბრები — ბმულებით'),
 ('/admin/share-links · /:id', 'Share links', '17', 'ლეიბლი, სათაური, შესავალი, მონიშნული, ლინზა, ვადა, სტატუსი, გახსნები, ტოკენი ერთხელ, Open as recipient, Deactivate'),
 ('/admin/studio/assistant', 'Conversations', 'სია+დეტალი', 'ასისტენტის საუბრები: კითხვა, პასუხი, წყაროები, ვიზიტი; ჩართვა/გამორთვა, რას პასუხობს'),
 ('/admin/site', 'Site settings', 'ფორმა', 'საიტის სახელი, SEO ნაგულისხმევი, og სურათი, ასისტენტი ჩართული, CV ელფოსტით, დროის სარტყელი, ენები'),
 ('/admin/site/work-seo', 'Search, piece by piece', 'სია+ფორმა', 'ყოველი ნამუშევრის meta title/description/og, Google snippet-ის პრევიუ'),
 ('/admin/site/redirects', 'Redirects', 'სია+ფორმა', 'from → to, კოდი, hit count; slug-ის ცვლილებიდან ავტომატურები'),
 ('/admin/site/sections', 'Layout · Sections', '18', 'სექციების რიგი, ხილვადობა, ლეიაუთი/მოძრაობა/სტილი/ქარდი თითო სექციაზე, ლინზა, პრევიუ'),
 ('/admin/site/showcase', 'Pinned work', 'სია', 'Home-ზე რომელი ნამუშევრები და რა რიგით'),
 ('/admin/site/presets', 'Saved styles', 'სია+ფორმა', 'შენახული ლეიაუთ/მოძრაობის პრესეტები, გამოყენება სექციაზე'),
 ('/admin/studio/themes · /:id', 'Look · Themes', '18b', 'ფერები (ორივე რეჟიმი, გაზომვით), შრიფტი, ფორმა, მოძრაობა, პრევიუ, Apply'),
 ('/admin/studio/revisions', 'Look · Version history', '18b', 'რევიზიები ლეიბლით, Restore, შედარება'),
 ('/admin/studio/copilot', 'Insights', 'დეტალი', 'რეკომენდაციები შიგთავსზე/SEO-ზე, ერთი ღილაკით გამოყენება'),
 ('/admin/notifications', 'Notifications', '18', 'არხები (Telegram, Email, SMS, Push) + Send a test, რაზე, Delivery/outbox, Retry, suppressions'),
 ('/admin/account', 'Account & security', '18', 'სახელი/ელფოსტა (ცვლილება დასტურით), პაროლი, 2FA + აღდგენის კოდები, passkeys, სესიები'),
 ('/admin/account/users', 'Users', '18', 'მომხმარებლები, როლები, მოწვევა, წაშლა; ბოლო ადმინის დაცვა'),
 ('/admin/system/integrations', 'Integrations', 'ფორმა', 'GitHub, Telegram, SMTP, SMS, Push (VAPID) — გასაღებები, სტატუსი, ტესტი'),
 ('/admin/system/audit', 'Activity', 'სია', 'ვინ რა შეცვალა როდის; ფილტრი ტიპით'),
 ('/admin/system/outbox', 'Delivery', '18', 'outbox: parked/failed/sent, nextAttemptAt, Retry'),
 ('/admin/system/errors', 'Error codes', 'სია', '563 კოდი ტექსტით — რას ნიშნავს თითოეული'),
 ('/admin/system/schema', 'Composition schema', 'დეტალი', 'ლეიაუთ/მოძრაობა/სტილის სპეცის სქემა'),
 ('/admin/system/architecture', 'Architecture', 'დეტალი', 'ფენები, წესები, ტესტები — იგივე, რასაც Colophon აჩვენებს'),
]
ROUTETBL = ('<div class="cov-wrap"><table class="cov"><thead><tr><th>მისამართი</th><th>ეკრანი</th><th>ფურცელზე / შაბლონი</th><th>რას ატარებს</th></tr></thead><tbody>'
            + ''.join(f'<tr><td><code>{p}</code></td><td>{n}</td><td>{t}</td><td>{w}</td></tr>' for p, n, t, w in ROUTES) + '</tbody></table></div>')

SECTIONS = (
    section('p14', '14', 'ადმინი — სისტემა', 'მფლობელის მხარე იმავე ტოკენებზეა: <b>რეილი</b> 240px რბილ ფონზე (ჯგუფები Content · Audience · Site · You, აქტიური ქარდზე), <b>ზედა ზოლი</b> 56px (გზა, ⌘K, ზარი), შიგთავსი max 1120. გვერდის თავი: სათაური, ქვეტაბები ხაზით, ქმედებები მარჯვნივ. ყველა სია ქარდში ცხრილია; ყველა ფორმა — <b>fieldset</b> ქარდი სათაურით და ერთი წინადადებით; არჩევა ყველგან პიკერით (ყდა, ნამუშევარი, ტექნოლოგია) — id არასდროს იწერება. მდგომარეობის პილები: Draft · Scheduled · Published · Archived · Parked/Failed.',
            ('<b>ტელეფონი ≤600:</b> რეილი ქრება — „Menu“ ხსნის მთელი ეკრანის სიას იმავე ჯგუფებით; ⌘K აიქონად; ცხრილები ქარდებად (სათაური + მდგომარეობა + ერთი რიცხვი, დანარჩენი ქრება); ფორმის ორი სვეტი ერთად; ქმედებების ღილაკები მთელ სიგანეზე; KPI 2×2.',
             '<b>ტაბლეტი 601–1023:</b> რეილი 64px მხოლოდ აიქონებით (სახელი hover-ზე); ორი სვეტი ერთად; რედაქტორის გვერდითი ქარდი ტექსტის ქვეშ.',
             '<b>ლეპტოპი/დესკტოპი ≥1024:</b> რეილი 240 · შიგთავსი 1120 · რედაქტორი 1fr + 300px წებოვანი; მედიის ბადე 5 სვეტად; KPI 4.'),
            [frame('ადმინი · ტელეფონის მენიუ', '390', PHMENU), frame('დადასტურება · ბინაში გადატანა', '1280', DLG), frame('მდგომარეობები · ცარიელი, ჩონჩხი, ტოსტი', '1280', STATES)]),
    section('p15', '15', 'ადმინი — Overview', 'პირველი ეკრანი პასუხობს „რა მჭირდება ახლა“: მისალმება და გამოქვეყნების მდგომარეობა ერთ წინადადებად; ოთხი რიცხვი (ნახვები 30 დღეში სპარკლაინით, უკუკავშირი, გაზიარების ბმულები, მიწოდება); <b>Needs you</b> — გადაუწყვეტელი რეფერენსი, CV-ის მოთხოვნა, გაჩერებული მიწოდება, დაგეგმილი გამოქვეყნება — თითოეულს ღილაკი; ბოლო მოქმედებები; ნამუშევრების მდგომარეობა ცხრილად.',
            ('<b>ტელეფონი:</b> KPI 2×2 (24px რიცხვი), ქარდები ერთ სვეტად, ცხრილი ქარდებად.', '<b>ტაბლეტი:</b> KPI 2×2, ქარდები ერთ სვეტად.', '<b>დესკტოპი:</b> KPI 4, 7/5 ქარდები.'),
            [frame('Overview · დესკტოპი', '1280 · სქროლი', OVER, 'adm-over')]),
    section('p16', '16', 'ადმინი — Work: სია და რედაქტორი', 'სია: ძებნა, სამი ფილტრი, ცხრილი (ყდა + სათაური + მისამართი, სახე, მდგომარეობა, განახლება, ნახვები, მეტი), მონიშვნა ჯგუფური ქმედებისთვის, პეიჯერი. რედაქტორი: <b>წებოვანი ზოლი</b> სათაურით, პილით, „Saved 2 min ago“ და სამი ღილაკით (Preview · Save · Publish changes); ტაბები Content · Facets · Boards · Media · SEO · Translations · History; მარცხნივ fieldset-ები (ფილმი: ფორმატი, როლი, ხანგრძლივობა; ვიდეო და პოსტერი პიკერით და „Replace“; კრედიტები; დაფები), მარჯვნივ წებოვანი სვეტი: Publish (Schedule, Unpublish), Address (slug კოპირებით, გადამისამართებები), Preview link (ტოკენი 1 საათი), Duplicate, Move to bin.',
            ('<b>ტელეფონი:</b> სია ქარდებად (ყდა, სათაური, მისამართი, პილი, ნახვები); რედაქტორის ზოლი არაწებოვანი, ღილაკები მთელ სიგანეზე; ტაბები სქროლად; გვერდითი ქარდები ფორმის ქვეშ.', '<b>ტაბლეტი:</b> ცხრილი სრულად (სქროლი ქარდში); რედაქტორი ერთ სვეტად.', '<b>დესკტოპი:</b> ცხრილი 7 სვეტად; რედაქტორი 1fr + 300.'),
            [frame('Work · სია', '1280', WORK, 'adm-work'), frame('Work · რედაქტორი · Facets', '1280 · სქროლი', EDIT, 'adm-edit')]),
    section('p17', '17', 'ადმინი — Media · Inbox · Share links', '<b>Media:</b> ბადე (კვადრატი, სახელი, „used in N“ / „unused“ წითლად), ფილტრები All · Images · Video · Unused, ატვირთვა; მარჯვნივ არჩეული ფაილი — alt ტექსტი, სად გამოიყენება (ბმულებით), Replace the file, Download, Delete (მხოლოდ თუ არსად არ არის). <b>Inbox:</b> ერთი სია სამი სახის ჩანაწერით (რეფერენსი, პირადი შენიშვნა, CV-ის მოთხოვნა), მარჯვნივ გადაწყვეტილება (Publish · Decline with a note · Mark handled), პასუხი ელფოსტით და ჩანაწერი „sent once“, ავტორის მონაცემები (ექსპორტი/წაშლა). <b>Share links:</b> ცხრილი (ლეიბლი, ლინზა, მონიშნული, გახსნები, ვადა, სტატუსი), ახალი ბმულის ფორმა (მონიშნული ნამუშევრები ჩიპებით — პიკერი), შექმნის მერე ტოკენი ერთხელ და „Open as the recipient“.',
            ('<b>ტელეფონი:</b> მედიის ბადე 3 სვეტად, დეტალი ბადის ქვეშ; Inbox სია და დეტალი ერთმანეთის ქვეშ; ბმულების ცხრილი ქარდებად, ფორმა ერთ სვეტად.', '<b>ტაბლეტი:</b> მედია 4 სვეტად; ორი სვეტი ერთად.', '<b>დესკტოპი:</b> მედია 5 სვეტად + დეტალი 5/12; Inbox 7/5; ბმულები ფორმა + შედეგი.'),
            [frame('Media · ბიბლიოთეკა', '1280', MEDIA, 'adm-media'), frame('Inbox · რეფერენსის გადაწყვეტა', '1280', INBOX, 'adm-inbox'), frame('Share links', '1280', SHARE, 'adm-share')]),
    section('p18', '18', 'ადმინი — Layout · Notifications · Account', '<b>Layout:</b> Home-ის სექციები რიგებად (გადათრევა, აიქონი, სათაური და როგორ ჩანს, ხილვადობის გადამრთველი, Edit), მარჯვნივ არჩეული სექციის ფორმა (ლეიაუთი, რამდენი ნამუშევარი, ავტო-ტრიალი, ტექსტის ადგილი, reduced-motion, ტელეფონის ზომები) — ეს ფურცლის ნაგულისხმევი მნიშვნელობებია. <b>Notifications:</b> არხები (Telegram, Email, SMS, Web push) სტატუსით და „Send a test“; რაზე გეუბნება; Delivery — outbox ცხრილი, გაჩერებული რიგები Retry ღილაკით, „addresses the site no longer emails“. <b>Account &amp; security:</b> სახელი და ელფოსტა (ცვლილება ახალი მისამართიდან დასტურდება), პაროლი, 2FA ნაბიჯებით და აღდგენის კოდების ჩამოტვირთვით (გამორთვას კოდი სჭირდება), passkeys (გადარქმევა, წაშლა), სესიები, მომხმარებლები როლებით (ბოლო ადმინი არ იწევს).',
            ('<b>ტელეფონი:</b> სექციის რიგი სამ ხაზად (გადამრთველი და Edit სათაურის ქვეშ); არხები ორ ხაზად; ფორმები ერთ სვეტად.', '<b>ტაბლეტი:</b> ერთ სვეტად.', '<b>დესკტოპი:</b> ორი სვეტი 7/5 ან 1/1.'),
            [frame('Layout · სექციები', '1280', LAYOUT, 'adm-layout'), frame('Notifications · Delivery', '1280', NOTIF, 'adm-notif'), frame('Account & security', '1280 · სქროლი', ACCOUNT, 'adm-account')]),
    section('p18b', '18b', 'ადმინი — Look · Tags & categories · CV', '<b>Look</b> — თემის სტუდია: ფერები ორივე რეჟიმისთვის პიკერით (ყოველი წყვილი იზომება არჩევისას — AA-ს ქვემოთ ველი წითლდება), შრიფტი, ფორმა და დაშორებები, მოძრაობა (სამი ხანგრძლივობა, თემის გადართვის ეფექტი, reduced-motion), ცოცხალი პრევიუ ღია/მუქი/ტელეფონი, ვერსიების ისტორია Restore-ით და ლეიბლით. ამ ფურცლის პალიტრა და მოძრაობა ზუსტად ის ნაგულისხმევი მნიშვნელობებია, რასაც სტუდია აჩვენებს. <b>Tags &amp; categories</b> — დისციპლინები, ტექნოლოგიები, ხელსაწყოები, ტეგები: სად გამოიყენება, რიგი, შერწყმა (არაფერი იშლება, სანამ გამოიყენება). <b>CV</b> — ერთი CV თითო სახეზე იმავე ჩანაწერებიდან: ლინზა, ენა, სათაური, სექციები და რიგი გადათრევით, რომელი პროექტები, მოთხოვნა Contact-იდან, PDF; „Fill from a CV“ — ატვირთული CV-დან ჩანაწერები მხოლოდ დადასტურებით იწერება.',
            ('<b>ტელეფონი:</b> ფერების ბადე 2 სვეტად, პრევიუ ფორმის ქვეშ; ტაქსონომიის ცხრილი ქარდებად (სახელი, „used in“, ორი ღილაკი); CV-ის სექციები სამ ხაზად.', '<b>ტაბლეტი:</b> ფერები 3 სვეტად, ერთი სვეტი.', '<b>დესკტოპი:</b> ფერები 4 სვეტად, რედაქტორი 1fr + 300.'),
            [frame('Look · თემის სტუდია', '1280 · სქროლი', LOOK, 'adm-look'), frame('Tags & categories', '1280', TAX, 'adm-tax'), frame('CV · ამწყობი', '1280', CVB, 'adm-cv')]),
    section('p19', '19', 'ადმინი — ბექის ყველა ოპერაცია, ეკრანების მიხედვით', 'Folio.Api-ს ყველა ენდპოინტის ფაილი და რომელ ეკრანზე მუშაობს. რაც ფურცელზე ფრეიმად არ არის (Profile & history, Pages, Throughlines, Translations, Tags & categories, Visits, Conversations, Site settings, Look, Insights, Advanced) — იმავე სამი შაბლონით იშლება: სია ქარდში, fieldset-ების ფორმა, ორი სვეტი დეტალით. არც ერთი ოპერაცია არ რჩება ღილაკის გარეშე.',
            ('<b>სია</b> — ყველა „GET …/list“: ძებნა, ფილტრები, ცხრილი/ქარდები, პეიჯერი, მონიშვნა.', '<b>ფორმა</b> — ყველა POST/PUT: fieldset-ები, პიკერები, Save, ვალიდაცია ველის ქვეშ ერთი წინადადებით (563 კოდი → ტექსტი).', '<b>დეტალი</b> — ყველა „…/{id}“: ორი სვეტი, გვერდითი ქარდი მდგომარეობით და საშიში ქმედებებით ბოლოს, დასტურის დიალოგით.'),
            [APITBL + '\n      <div class="d-sec__h" style="margin-top:12px"><span class="d-n"></span><div><h2 style="font-size:20px">ადმინის ყველა მისამართი — ' + str(len(ROUTES)) + ' ეკრანი</h2><p>რაც ფრეიმად არ არის დახატული, შაბლონითაა ნათქვამი (სია · ფორმა · დეტალი · სია+ფორმა) და რას ატარებს — რომ არც ერთი ენდპოინტი ღილაკის გარეშე არ დარჩეს.</p></div></div>\n      ' + ROUTETBL]),
)

TOC = '<a href="#p14">14 ადმინი · სისტემა</a><a href="#p15">15 Overview</a><a href="#p16">16 Work</a><a href="#p17">17 Media · Inbox · Share</a><a href="#p18">18 Layout · Notifications · Account</a><a href="#p19">19 ბექის ოპერაციები</a>'

def inject(s):
    assert '</main>' in s and '<!--BRANDS-->' in s or '<svg width="0" height="0"' in s
    s = s.replace('</main>', ''.join(SECTIONS) + '\n</main>', 1)
    s = s.replace('<a href="#p13">13 დანარჩენი გვერდები</a>', '<a href="#p13">13 დანარჩენი გვერდები</a>' + TOC, 1)
    s = s.replace('<symbol id="i-orbit"', ICONS + '<symbol id="i-orbit"', 1)
    s = s.replace('/* 404 and states */', CSS + '\n/* 404 and states */', 1)
    assert s.count('id="adm-over"') == 1 and ICONS[:30] in s and '.ad__rail {' in s
    return s
