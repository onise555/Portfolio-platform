"""v5 of the design reference: the cool ink palette, every part of Home a card (the bento), the
compact phone hero, the assistant, About and Contact as cards, no ring on Work, the sheet itself
readable on a phone. Patches template.html in place (template.v4.html keeps the previous one)."""
import io, os, re, shutil

HERE = os.path.dirname(os.path.abspath(__file__))
P = os.path.join(HERE, 'template.html')
if not os.path.exists(os.path.join(HERE, 'template.v4.html')):
    shutil.copy(P, os.path.join(HERE, 'template.v4.html'))
s = io.open(os.path.join(HERE, 'template.v4.html'), encoding='utf-8').read()

def rep(a, b, count=1):
    global s
    assert a in s, 'missing: ' + a[:90]
    s = s.replace(a, b, count)

def rep_re(pattern, b, flags=re.S):
    global s
    new, n = re.subn(pattern, b, s, flags=flags)
    assert n, 'regex missing: ' + pattern[:80]
    s = new

# ---- the site CSS, wholesale -----------------------------------------------------------------
css = io.open(os.path.join(HERE, 'site5.css'), encoding='utf-8').read()
# the sheet's own chrome, readable on a phone: after the sheet rules, so it wins
SHEET = ('.screen--fixed { height: 720px !important; overflow: hidden !important; }\n'
         '::view-transition-old(root), ::view-transition-new(root) { animation-duration: 0s; mix-blend-mode: normal; }\n'
         '.theme-wipe::view-transition-old(root) { animation: none; }\n'
         '.theme-wipe::view-transition-new(root) { animation: dusk 720ms cubic-bezier(.2, 0, 0, 1); }\n'
         '@keyframes dusk { from { clip-path: polygon(0 100%, 100% 100%, 100% 100%, 0 100%); } to { clip-path: polygon(0 -40%, 100% 0, 100% 100%, 0 100%); } }\n'
         '@media (max-width: 600px) { .doc { padding: 28px 16px 96px; gap: 72px; } .bar { padding: 8px 16px; gap: 8px; } .d-sec { gap: 20px; } .d-sec__h { grid-template-columns: 1fr; gap: 4px; } .d-sec__h h2 { font-size: 22px; } .frame { gap: 8px; } .row, .row--2, .row--3 { gap: 20px; } .screen--phone { width: auto; margin-inline: -16px; border: 0; border-block: 1px solid var(--border); border-radius: 0; height: auto; max-height: none; overflow: visible; } .row--page > .frame:has(.screen--phone) { width: auto; justify-self: stretch; } #ph-nav { min-height: 740px; } .el-grid { grid-template-columns: 1fr; } .sw-row { grid-template-columns: repeat(5, minmax(0, 1fr)); } .type-row { grid-template-columns: 1fr; gap: 6px; } .type-row .display { font-size: 34px !important; } .type-row .h1 { font-size: 32px; } .type-row .h2 { font-size: 25px; } .type-row .h3 { font-size: 20px; } .type-row .lead { font-size: 17px; } .pal { padding: 16px; } .note { padding: 14px 16px; } }\n\n')
a = s.index('/* ============ the site ============ */'); b = s.index('</style>')
s = s[:a] + SHEET + css + s[b:]

# ---- the sheet's own chrome: a little wider, so a 1280 window still shows two desktop frames side by side
rep('.doc { max-width: 1360px; margin-inline: auto; padding: 56px 24px 140px; display: grid; gap: 112px; }',
    '.doc { max-width: 1400px; margin-inline: auto; padding: 56px 24px 140px; display: grid; gap: 112px; }')
rep('.row--2 { grid-template-columns: repeat(2, minmax(0, 1fr)); }', '.row--2 { grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 24px; }')

# ---- the viewport: the local page and the headless renders need it; the artifact skeleton adds its own
rep('<meta charset="utf-8">\n', '<meta charset="utf-8">\n<meta name="viewport" content="width=device-width, initial-scale=1, viewport-fit=cover">\n')

# ---- the bar and the intro ----------------------------------------------------------------------
rep('<span class="bar__l">საბოლოო · v3</span>', '<span class="bar__l">საბოლოო · v8</span>')
rep_re(r'<span class="d-k">8 ოქტომბერი 2026 · საბოლოო ვერსია</span>\s*<h1>.*?</h1>\s*<p>.*?</p>',
       '<span class="d-k">8 ოქტომბერი 2026 · საბოლოო ვერსია · v5</span>\n'
       '    <h1>ერთი სისტემა — ნავიგაციიდან ფუტერამდე.</h1>\n'
       '    <p>ყველა ეკრანი ნამდვილი CSS-ია, ნამდვილი ტექსტითა და ყდებით; ზემოთ ღია/მუქი გადაირთვება, ფურცელი ტელეფონზეც იკითხება. რაც შეიცვალა v4-დან: პალიტრა ოდნავ გაცივდა (ნაცრისფრებს კობალტის ელფერი აქვს, მუქში ზედაპირები ერთმანეთისგან ჩანს), Home-ზე ყველაფერს თავისი ზედაპირი აქვს — ბიო, გამოცდილება, უნარები, განათლება, სერტიფიკატები, ენები, რეფერენსი — ერთ „ბენტო“ ბადეში, ხაზებით გაყოფილი გვერდი აღარ არის; ჰირო ტელეფონზე ერთ ეკრანში ეტევა (პორტრეტი სახელის გვერდით, ტექსტი ქაღალდზე); ასისტენტს თავისი ქარდი აქვს; About და Contact იმავე ქარდებზეა; Work-ზე რგოლი აღარ არის — რგოლი მხოლოდ Home-ზეა. რაც აქ დამტკიცდება, ზუსტად ის იწერება კოდში.</p>')
rep('<a href="#p5">05 Home</a>', '<a href="#p5">05 Home</a><a href="#p5b">05b ასისტენტი</a>')

# ---- 01 the palette: the swatches and the numbers come from build.py -------------------------------
rep_re(r'<div class="d-sec__h"><span class="d-n">01</span>.*?</div></div>\s*<div class="row--2 row">.*?</div>\s*</div>\s*<div class="row--2 row" id="pal-strips"></div>',
       '<div class="d-sec__h"><span class="d-n">01</span><div><h2>პალიტრა — მელანი და ერთი აქცენტი, ოდნავ ცივი</h2><p>თეთრი ქაღალდი, შავი მელანი, ხუთი ნეიტრალური — და ყველა ნეიტრალურს კობალტის ოდნავი ელფერი აქვს, რომ ნაცრისფერი „ნაგულისხმევი“ არ ჩანდეს. ფერს სურათები მოაქვს; ერთი აქცენტი <b>კობალტი</b> მხოლოდ იქ, სადაც რაღაც პასუხობს — ბმული, ისრიანი ბმული, ფოკუსის რგოლი, მიმდინარე გვერდის წერტილი. ღილაკი შავი რჩება, არჩეული ჩიპი შავი, „ხელმისაწვდომია“ — მწვანე. ახალია <b>panel</b>: რბილი ფონი ფუტერის, ფილტრების და ფაქტების ზოლისთვის; მუქში ზედაპირები (ქაღალდი → პანელი → ქარდი → ამოწეული) ოთხ საფეხურად იკითხება. ყველა წყვილი გაზომილია (WCAG AA).</p></div></div>\n'
       '    <div class="row--2 row">\n'
       '      <div class="pal"><div class="pal__h"><h3>ღია</h3><p><!--PAL-LIGHT-NAMES--></p></div><div class="sw-row"><!--SW-LIGHT--></div><p class="pal__h" style="display:block"><!--CR-LIGHT--></p></div>\n'
       '      <div class="pal"><div class="pal__h"><h3>მუქი</h3><p><!--PAL-DARK-NAMES--></p></div><div class="sw-row"><!--SW-DARK--></div><p class="pal__h" style="display:block"><!--CR-DARK--></p></div>\n'
       '    </div>\n'
       '    <div class="row--2 row" id="pal-strips"></div>')
rep('<li>არა — ღილაკები (შავი), არჩეული ჩიპი (შავი), სათაურები, ბრენდის ფილები (თავიანთი ფერი), სტატუსის წერტილი (მწვანე).</li>',
    '<li>არა — ღილაკები (შავი), არჩეული ჩიპი (შავი), სათაურები, ბრენდის ფილები (თავიანთი ფერი), სტატუსის წერტილი (მწვანე).</li><li>ზედაპირები: ქაღალდი (bg) გვერდისთვის; panel — ფუტერი, ფილტრების ზოლი, ფაქტების ზოლი, ადმინის გვერდითი სვეტი; surface — ყველა ქარდი; raised — ფენა ქარდის შიგნით (ჩიპი, ბაბლი, ფილა). ქარდი ქარდში არასდროს — ქარდის შიგნით ფილას ქაღალდის ფერი აქვს.</li>')

# ---- 02 the type: the sizes as they are now ----------------------------------------------------------
rep('<span class="k">display · 64 / 40 · 500</span>', '<span class="k">display · 56 · ქარდში 46 / 32 / 30 · 500</span>')
rep('<span class="k">h1 · 44 / 34 · 600</span>', '<span class="k">h1 · 44 / 34 / 28 · 600</span>')
rep('<span class="k">h2 · 32 / 26 · 600</span>', '<span class="k">h2 · 30 / 26 / 22 · 600</span>')
rep('<span class="k">h3 · 24 / 21 · 600</span>', '<span class="k">h3 · 22 / 20 / 18 · 600</span>')
rep('<span class="k">lead · 20 / 18 · 400</span>', '<span class="k">lead · 19 / 17.5 / 16 · 400</span>')
rep('<span class="k">body · 17 · 400 · 1.6</span>', '<span class="k">body · 17 / 17 / 15.5 · 400 · 1.55</span>')
rep('<li>კუთხეები: ღილაკი და ველი 10, ყდა 10–12, ქარდი 14, ჩიპი 999. ჩრდილი მხოლოდ იმას, რაც „დგას“ (პორტრეტის ქარდი, ტოსტი, მენიუ).</li><li>ხაზი (hairline) 1px ერთი ფერით — იქ, სადაც ორი რამ ერთმანეთს ეხება; ყუთი სექციას არასდროს.</li>',
    '<li>კუთხეები: ღილაკი და ველი 10, ყდა 12, ფილა 12, ქარდი 16 (ტელეფონზე 14), ჩიპი 999. ჩრდილი მხოლოდ იმას, რაც „დგას“ (პორტრეტის ქარდი, კუნძული, ასისტენტი, ტოსტი).</li><li>ქარდი: surface ფონი, 1px კიდე, 24–28px შიგნით (ტელეფონზე 20). ხაზი (hairline) ქარდის შიგნით რიგებს შორის; ქარდის გარეთ — მხოლოდ ჰედერის და ფუტერის კიდე.</li>')

# ---- 03 elements: no Orbit anywhere ---------------------------------------------------------------------
rep('<div class="view"><button class="on"><svg class="i"><use href="#i-orbit"/></svg>Orbit</button><button><svg class="i"><use href="#i-grid"/></svg>Grid</button><button><svg class="i"><use href="#i-list"/></svg>List</button></div>',
    '<div class="view"><button class="on"><svg class="i"><use href="#i-grid"/></svg>Grid</button><button><svg class="i"><use href="#i-list"/></svg>List</button></div>')

# ---- the header: the surname goes on the phone ------------------------------------------------------------
s = s.replace('<a class="hd__name">Onise Tsotskhalashvili</a>', '<a class="hd__name">Onise<span class="hd__sur"> Tsotskhalashvili</span></a>')

# ---- the phone menu: pages, the two small links, the faces as one three-cell control, then the email and the
# languages with the time - everything flows from the top, no empty middle
rep_re(r'<div class="sheet open">.*?<span class="meta">Tbilisi · 14:32 · UTC\+4</span></div>\n          </div>',
       '<div class="sheet open">\n'
       '            <div class="sheet__top"><a class="hd__name">Onise<span class="hd__sur"> Tsotskhalashvili</span></a><button class="ibtn js-close" aria-label="Close"><svg class="i"><use href="#i-close"/></svg></button></div>\n'
       '            <div class="sheet__body">\n'
       '              <nav class="sheet__nav"><a class="on">Home</a><a>Work</a><a>About</a><a>Contact</a></nav>\n'
       '              <div class="sheet__more"><a>CV</a><a>How this site is built</a><a>Throughlines</a></div>\n'
       '              <div class="sheet__faces"><span class="meta">Viewing as</span><div class="seg3"><a class="on">Fullstack</a><a>AI filmmaker</a><a>Unity developer</a></div></div>\n'
       '              <div class="sheet__foot"><a class="sheet__mail">onise@example.com <svg class="i"><use href="#i-copy"/></svg></a><div class="sheet__row"><span class="langs langs--s"><a class="on">EN</a><a>KA</a></span><span class="meta">Tbilisi · 14:32 · UTC+4</span></div></div>\n'
       '            </div>\n'
       '          </div>')

# ---- shared pieces -----------------------------------------------------------------------------------------
HD = lambda on: ('<div class="wrap hd"><a class="hd__name">Onise<span class="hd__sur"> Tsotskhalashvili</span></a><nav class="island" aria-label="Site">'
                 + ''.join(f'<a class="island__a{" on" if p == on else ""}">{p}</a>' for p in ('Work', 'About', 'Contact'))
                 + '</nav><div class="hd__tools"><div class="faces"><a class="faces__a on">Fullstack</a><a class="faces__a">AI filmmaker</a><a class="faces__a">Unity developer</a></div><div class="langs"><a class="on">EN</a><a>KA</a></div><button class="ibtn js-theme" aria-label="Dark"><svg class="i"><use href="#i-moon"/></svg></button><button class="hd__menu js-open">Menu</button></div></div>')
SOCIAL = ''.join(f'<a class="tile" aria-label="{n}"><svg><use href="#b-{k}"/></svg></a>' for k, n in (('github', 'GitHub'), ('linkedin', 'LinkedIn'), ('youtube', 'YouTube'), ('telegram', 'Telegram')))
ARROW = '<svg class="i"><use href="#i-arrow"/></svg>'
RING_ITEMS = (('folio', 'Folio', 'Code · 2026 · Backend', 'This site. A multi-tenant portfolio platform whose backend is the proof of the engineering it presents.'),
              ('relay', 'Relay', 'Code · 2026', 'One notification gateway for three products: Telegram, email and push behind a single outbox.'),
              ('ledger', 'Ledger', 'Code · 2026', 'Double-entry bookkeeping for a studio that had none. Settlement went from three days to one.'),
              ('harbour', 'Harbour', 'Film · 1:30', 'A ninety-second explainer for a port logistics startup. Generated footage, real numbers.'),
              ('signal-loss', 'Signal Loss', 'Film · 11 min', 'A lighthouse keeper stops hearing the shipping forecast. Eleven minutes from four hundred generated takes.'),
              ('lantern-run', 'Lantern Run', 'Game · 48 h jam', 'Carry a lantern through a cave that only exists where the light falls.'),
              ('tbilisi-type', 'Tbilisi Type', 'Design · Gallery', 'Three posters, one Georgian letter each, for a type fair.'))
RING = ('<div class="orb"><div class="orb__stage js-orbit" style="--n:7"><div class="orbit__ring">'
        + ''.join(f'<div class="orbit__it" style="--i:{i}" data-t="{t}" data-m="{m}" data-s="{d}"><img src="img/{k}.jpg" alt=""></div>' for i, (k, t, m, d) in enumerate(RING_ITEMS))
        + '</div><div class="orbit__edge"></div></div><div class="orb__cap js-cap"><span class="meta js-m">Code · 2026 · Backend</span><h3 class="h2 js-t">Folio</h3><p class="muted js-s">This site. A multi-tenant portfolio platform whose backend is the proof of the engineering it presents.</p>'
        '<div class="orb__nav"><a class="btn btn--small">Read the case study ' + ARROW + '</a><span class="orb__arrows"><button class="btn btn--icon btn--small js-prev" aria-label="Previous"><svg class="i"><use href="#i-left"/></svg></button><button class="btn btn--icon btn--small js-next" aria-label="Next"><svg class="i"><use href="#i-right"/></svg></button></span><span class="meta js-n">1 / 7</span></div></div></div>')
FILM = '<section class="film band"><img src="img/harbour.jpg" alt=""><div class="wrap film__c"><span class="meta">Film · 1:30</span><h2 class="h1">Harbour</h2><div class="film__btns"><a class="btn btn--primary">Watch the case study ' + ARROW + '</a><button class="film__play" aria-label="Pause"><svg class="i"><use href="#i-pause"/></svg></button></div></div></section>'
STACK = '<div class="stack">' + ''.join(f'<a><span class="tile tile--s"><svg><use href="#b-{k}"/></svg></span>{n}</a>' for k, n in (('dotnet', '.NET'), ('csharp', 'C#'), ('postgresql', 'PostgreSQL'), ('redis', 'Redis'), ('angular', 'Angular'), ('docker', 'Docker'), ('unity', 'Unity'))) + '</div>'
FOOT = ('<div class="ftb"><footer class="wrap ft"><div class="ft__top"><div><p class="ft__note">Open to backend roles and to short film commissions from spring 2027.</p><a class="ft__mail">onise@example.com <svg class="i"><use href="#i-copy"/></svg></a></div>'
        '<div class="ft__side"><div class="ft__social">' + SOCIAL + '</div><span class="meta">Tbilisi · 14:32 · UTC+4</span></div></div>'
        '<div class="ft__bottom"><span>© 2026 Onise Tsotskhalashvili</span><div class="ft__links"><a>CV</a><a>How this site is built</a><span class="langs langs--s"><a class="on">EN</a><a>KA</a></span></div></div></footer></div>')
ASSIST = '<button class="assist" type="button"><i class="dot"></i><svg class="i"><use href="#i-chat"/></svg><span>Ask about my work</span></button>'

HERO = ('<section class="wrap hero">'
        '<div class="hero__l"><div class="pcard"><div class="pcard__img"><img src="img/portrait.jpg" alt="Onise, in silhouette by a window"></div><div class="pcard__cap"><span class="meta"><b>Onise Tsotskhalashvili</b></span><span class="meta">Tbilisi · 14:32</span></div></div>'
        '<div class="hero__id"><p class="meta"><b>Onise Tsotskhalashvili</b></p><p class="small muted">Fullstack · Tbilisi, Georgia</p><p class="hero__free"><i class="dot"></i>Open to work</p></div>'
        '<div class="hero__links">' + SOCIAL + '</div></div>'
        '<div class="hero__r"><div class="tcard"><p class="meta"><b>Fullstack</b><i>·</i>Backend engineer<span class="meta__city"><i>·</i>Tbilisi, Georgia</span></p>'
        '<h1 class="display">Backend engineer. Systems that stay up and say why when they do not.</h1>'
        '<p class="lead">I build backends in .NET that explain themselves: stable error codes, audit trails, guardrails that fail the build before the deploy.</p>'
        '<div class="hero__btns"><a class="btn btn--primary">See the work ' + ARROW + '</a><a class="btn">Get in touch</a></div>'
        '<p class="hero__free"><i class="dot"></i>Open to backend roles and to short film commissions from spring 2027.</p></div>'
        '<div class="hero__faces"><span class="meta">Viewing as</span><div class="chips"><span class="chip on">Fullstack</span><span class="chip">AI filmmaker</span><span class="chip">Unity developer</span></div></div></div>'
        '</section>')

def row(tile, title, co, date):
    return f'<div class="row-i">{tile}<div><b>{title}</b><span class="co">{co}</span></div><span class="meta">{date}</span></div>'
T = lambda k: f'<span class="tile"><svg><use href="#b-{k}"/></svg></span>'
TT = lambda t: f'<span class="tile tile--t">{t}</span>'
BENTO = ('<section class="wrap sec"><div class="sec__h"><h2 class="h2">Profile</h2><a class="lnk">More about me ' + ARROW + '</a></div><div class="bento">'
         '<div class="bc bc--7"><div class="bc__h"><h3 class="h3">Experience</h3><a class="lnk lnk--s">All 3 ' + ARROW + '</a></div><div class="rows">'
         + row(T('dotnet'), 'Backend Engineer', 'Lumen Studio · Full-time · Tbilisi', '2023 — now')
         + row(T('unity'), 'Unity Developer', 'Freelance · Prototypes and jam games', '2021 — 2023')
         + row(T('csharp'), 'Junior Developer', 'Tbilisi Software · Full-time', '2019 — 2021')
         + '</div></div>'
         '<div class="bc bc--5"><div class="bc__h"><h3 class="h3">Works with</h3><a class="lnk lnk--s">Every skill ' + ARROW + '</a></div>' + STACK + '</div>'
         '<div class="bc bc--8"><div class="bc__h"><h3 class="h3">Education, certificates &amp; awards</h3></div><div class="rows">' + row(TT('TSU'), 'BSc Computer Science', 'Tbilisi State University', '2016 — 2020') + row(T('microsoft'), 'Microsoft Certified: Azure Developer Associate', 'Microsoft · AZ-204', 'Mar 2024') + row(TT('TS'), 'Best Short · Tbilisi Shorts', 'Jury award · for Signal Loss', 'Nov 2026') + '</div></div>'
         '<div class="bc bc--4"><div class="bc__h"><h3 class="h3">Languages</h3></div><div class="lang-list"><div>Georgian<span class="meta">Native</span></div><div>English<span class="meta">Professional</span></div><div>Russian<span class="meta">Conversational</span></div></div></div>'
         '<div class="bc bc--quote"><q>Ten days from a whiteboard photo to something our sales team actually plays in meetings.</q><div class="bc__f"><div class="who"><i>DA</i><span><b>Dato A.</b><span>Founder, Harbour Logistics · about Harbour</span></span></div><a class="lnk lnk--s">All 3 references ' + ARROW + '</a></div></div>'
         '</div></section>')
ARCH = ('<section class="wrap sec"><div class="arch"><div class="arch__h"><h2 class="h3">How this site is built</h2><p>Clean Architecture with a hand-rolled CQRS layer. Dependencies point inward only, and every rule below is enforced by a test rather than by convention.</p></div>'
        '<div class="arch__layers"><div><b>Domain</b><span>Aggregates, value objects and the invariants that define them. Depends on nothing.</span></div><div><b>Application</b><span>Use cases, ports and the behaviour chain. Knows interfaces, never implementations.</span></div><div><b>Infrastructure</b><span>EF Core, the outbox, media storage and every outward integration.</span></div><div><b>Api</b><span>Minimal API endpoints, authentication, rate limiting and the response shape.</span></div></div>'
        '<div class="arch__n"><span><b>4,315</b>tests</span><span><b>42</b>guardrails</span><span><b>286</b>endpoints</span><span><b>563</b>error codes</span></div>'
        '<a class="lnk lnk--s">More on how this site is built ' + ARROW + '</a></div></section>')
HOME = ('<div class="screen s" style="position:relative" id="home-desk">' + HD(None) + HERO
        + '<section class="wrap sec"><div class="sec__h"><h2 class="h2">Selected work</h2><a class="lnk">All 7 pieces ' + ARROW + '</a></div>' + RING + '</section>'
        + FILM + BENTO + ARCH + FOOT + ASSIST + '</div>')

# ---- 05 home: one source, three frames ---------------------------------------------------------------------------
rep_re(r'<div class="d-sec__h"><span class="d-n">05</span>.*?(?=\n  </section>\n\n  <!-- =)',
       '<div class="d-sec__h"><span class="d-n">05</span><div><h2>Home</h2><p>კიბე: პორტრეტის ქარდი მარცხნივ (ქვეშ სახელი და ადგილობრივი დრო მონოთი, მერე ოთხი ბმულის ფილა); მარჯვნივ ტექსტის ქარდი ერთი საფეხურით ქვემოთ — სახე, თეზისი, ბიო, ორი ღილაკი, ხელმისაწვდომობა; ქვეშ „Viewing as“ სამი ჩიპით. <b>ტელეფონზე</b> ჰირო ერთ ეკრანშია: პორტრეტი 96px სახელის გვერდით, ტექსტი პირდაპირ ქაღალდზე, ორი ღილაკი ერთ ხაზზე. მერე Selected work — რგოლი (ტექსტი მარცხნივ, ყდები მარჯვნივ, დატრიალებადი); ფილმი კიდიდან კიდემდე; <b>Profile</b> — ბენტო: გამოცდილება, უნარები, განათლება, სერტიფიკატები, ენები, ერთი რეფერენსი — თითოეული თავის ქარდზე, ტელეფონზე ერთ სვეტად; „How this site is built“ ერთ ქარდად; ფუტერი რბილ ფონზე. ასისტენტი — მელნის პილი; ტელეფონზე მრგვალი ღილაკი, რომ არაფერს ფარავდეს.</p></div></div>\n'
       '    <div class="row row--page">\n'
       '      <div class="frame"><span class="frame__c"><span>Home · დესკტოპი</span><span>1280 · სქროლი</span></span>' + HOME + '</div>\n'
       '      <div class="frame" style="max-width:820px"><span class="frame__c"><span>Home · ტაბლეტი</span><span>820</span></span><div class="screen s js-copy" data-from="home-desk" style="position:relative"></div></div>\n'
       '      <div class="frame"><span class="frame__c"><span>Home · ტელეფონი</span><span>390 · სქროლი</span></span><div class="screen screen--phone s js-copy" data-from="home-desk"></div></div>\n'
       '    </div>')

# ---- 05b the assistant ----------------------------------------------------------------------------------------------
CHAT = ('<div class="chat"><div class="chat__h"><img src="img/portrait.jpg" alt=""><div><b>Ask about my work</b><span>Answers from the published portfolio only</span></div><button class="ibtn" aria-label="Close"><svg class="i"><use href="#i-close"/></svg></button></div>'
        '<div class="chat__log"><div class="msg msg--a">Hi — I can answer from what Onise has published here: the work, the roles, the stack, availability. What are you looking for?</div>'
        '<div class="msg msg--u">What did he build at Lumen Studio?</div>'
        '<div class="msg msg--a">Payments, identity and the parts nobody photographs. He cut settlement time from three days to one and replaced a nightly batch with an outbox and a worker.<div class="msg__src"><a><svg class="i" style="width:14px;height:14px"><use href="#i-arrow"/></svg>Ledger</a><a><svg class="i" style="width:14px;height:14px"><use href="#i-arrow"/></svg>Experience</a></div></div>'
        '<div class="chat__sug"><span class="chip">Is he open to work?</span><span class="chip">Show me the films</span><span class="chip">Which stack?</span></div></div>'
        '<div class="chat__in"><div class="chat__row"><input class="inp" placeholder="Ask anything about the work…"><button class="btn btn--primary btn--icon" aria-label="Send"><svg class="i"><use href="#i-arrow"/></svg></button></div><span class="chat__foot">Not a chatbot about the world · nothing is stored</span></div></div>')
ASSIST_SEC = ('\n\n  <!-- ===================================================== 05b assistant -->\n'
              '  <section class="d-sec" id="p5b">\n'
              '    <div class="d-sec__h"><span class="d-n">05b</span><div><h2>ასისტენტი</h2><p>ერთი პილი ქვედა მარჯვენა კუთხეში — მელანი, მწვანე წერტილი, „Ask about my work“; ტელეფონზე მრგვალი 48px ღილაკი აიქონით, რომ ტექსტს და ღილაკებს არ ფარავდეს. გახსნისას: ქარდი 380×560 (ტელეფონზე მთელი ეკრანი) — თავში პორტრეტი და რას პასუხობს, ბაბლები (ასისტენტი ამოწეულ ფონზე, მკითხველი მელანზე), პასუხის ქვეშ წყაროები ფილებად (გვერდი, საიდანაც პასუხია), სამი შემოთავაზებული კითხვა ჩიპებად, ველი და ერთი ღილაკი. ქვეშ მონოთი: არაფერი ინახება.</p></div></div>\n'
              '    <div class="row">\n'
              '      <div class="frame"><span class="frame__c"><span>ასისტენტი ღიაა · დესკტოპი</span><span>1280</span></span><div class="screen s" style="position:relative;height:640px;overflow:hidden">' + HD(None)
              + '<div class="wrap" style="padding-block:24px;display:grid;grid-template-columns:minmax(0,5fr) minmax(0,7fr);gap:56px"><span class="sk" style="display:block;aspect-ratio:4/5;border-radius:16px"></span><div style="display:grid;gap:14px;margin-top:72px;align-content:start"><span class="sk" style="height:12px;width:40%"></span><span class="sk" style="height:46px;width:100%"></span><span class="sk" style="height:46px;width:70%"></span><span class="sk" style="height:44px;width:80%"></span></div></div>' + CHAT + '</div></div>\n'
              '      <div class="frame"><span class="frame__c"><span>ასისტენტი ღიაა · ტელეფონი</span><span>390</span></span><div class="screen screen--phone screen--fixed s">' + HD(None) + CHAT + '</div></div>\n'
              '    </div>\n'
              '  </section>')
rep('\n\n  <!-- ===================================================== 06 work -->', ASSIST_SEC + '\n\n  <!-- ===================================================== 06 work -->')

# ---- 06 work: no ring; grid first; the filters on a soft ground ------------------------------------------------------
rep_re(r'<div class="d-sec__h"><span class="d-n">06</span><div><h2>Work</h2><p>.*?</p></div></div>',
       '<div class="d-sec__h"><span class="d-n">06</span><div><h2>Work</h2><p>სათაური და რაოდენობა, ხედის გადამრთველი Grid · List. ფილტრები ერთ რბილ ზოლში: მარცხნივ ჟანრი რაოდენობით, მარჯვნივ ტეგები. ქარდი: ყდა 3:2 შიდა ჰეარლაინით (ღია ყდა თეთრ ქაღალდზე არ იკარგება), მეტა მონოთი, სათაური, ერთი წინადადება; hover-ზე ყდა 1.03×, სათაური კობალტი. სამი სვეტი, ტაბლეტზე ორი, ტელეფონზე ერთი. რგოლი აქ არ არის — მხოლოდ Home-ზე.</p></div></div>')
s = re.sub(r'\n\s*<div class="wrap orb"><div class="orb__stage js-orbit".*?<span class="meta js-n">1 / 7</span></div></div></div>', '', s, flags=re.S)
s = s.replace('<button class="on"><svg class="i"><use href="#i-orbit"/></svg>Orbit</button><button><svg class="i"><use href="#i-grid"/></svg>Grid</button>', '<button class="on"><svg class="i"><use href="#i-grid"/></svg>Grid</button>')
s = s.replace('<span>1280 · ბრუნავს</span>', '<span>1280</span>')
assert 'i-orbit"/></svg>Orbit' not in s

# ---- 08 about: every part a card; the phone is a copy ------------------------------------------------------------------
EXT = '<svg class="i" style="width:13px;height:13px;display:inline;vertical-align:-1px;margin-left:3px;color:var(--faint)"><use href="#i-ext"/></svg>'
def tl(date, tile, title, co, p='', tags=(), hl=()):
    body = (f'<b>{title}</b><span class="co">{co}</span>' + (f'<p>{p}</p>' if p else '')
            + ('<ul class="hl">' + ''.join(f'<li>{h}</li>' for h in hl) + '</ul>' if hl else '')
            + ('<div class="tags">' + ''.join(f'<span class="tag">{t}</span>' for t in tags) + '</div>' if tags else ''))
    return f'<div class="tl__r"><span class="tl__d">{date}</span>{tile}<div class="tl__b">{body}</div></div>'
def skill(k, name, level):
    return f'<div class="skill"><span class="tile tile--s"><svg><use href="#b-{k}"/></svg></span><div><b>{name}</b><span>{level}</span></div></div>'
ABOUT = ('<div class="screen s" id="about-desk">' + HD('About')
         + '<div class="wrap pg" style="padding-bottom:0"><div class="pg__h"><h1 class="h1">About</h1><a class="btn btn--small">Print CV <svg class="i"><use href="#i-print"/></svg></a></div></div>'
         '<div class="wrap about"><aside class="about__side"><div class="pcard"><div class="pcard__img"><img src="img/portrait.jpg" alt=""></div></div>'
         '<dl class="facts"><div><dt>Based in</dt><dd>Tbilisi, Georgia</dd></div><div><dt>Working since</dt><dd>2019</dd></div><div><dt>Now</dt><dd>Backend Engineer, Lumen Studio</dd></div><div><dt>Status</dt><dd><span class="hero__free" style="color:var(--ink);font-weight:500;font-size:14.5px"><i class="dot"></i>Open to work</span></dd></div></dl></aside>'
         '<div class="about__main">'
         '<p class="about__bio">I build backends in .NET that explain themselves: stable error codes, audit trails, guardrails that fail the build before the deploy. The same habit runs through the films, which are cut from hundreds of generated takes, and the games, which are small enough to finish. Based in Tbilisi.</p>'
         '<section class="asec" id="a-exp"><div class="asec__h"><h2 class="h3">Experience</h2><span class="meta">3 roles · 7 years</span></div><div class="tl">'
         + tl('2023 — now', T('dotnet'), 'Backend Engineer', '<a class="ink">Lumen Studio' + EXT + '</a> · Full-time · Tbilisi', 'Payments, identity and the parts nobody photographs.', ('C#', 'ASP.NET Core', 'PostgreSQL'), hl=('Settlement time from three days to one', 'A nightly batch replaced by an outbox and a worker', 'Identity moved to passkeys; 2FA for the rest'))
         + tl('2021 — 2023', T('unity'), 'Unity Developer', 'Freelance', 'Prototypes and jam games for small studios.')
         + tl('2019 — 2021', T('csharp'), 'Junior Developer', 'Tbilisi Software · Full-time', 'Internal tools in C# and a lot of SQL.')
         + '</div></section>'
         '<section class="asec"><div class="asec__h"><h2 class="h3">Education</h2></div><div class="tl">' + tl('2016 — 2020', TT('TSU'), 'BSc Computer Science', 'Tbilisi State University') + '</div></section>'
         '<section class="asec"><div class="asec__h"><h2 class="h3">Certificates</h2></div><div class="tl">' + tl('Mar 2024', T('microsoft'), 'Microsoft Certified: Azure Developer Associate' + EXT, 'Microsoft · AZ-204 · credential verified') + '</div></section>'
         '<section class="asec"><div class="asec__h"><h2 class="h3">Awards</h2></div><div class="tl">' + tl('Nov 2026', TT('TS'), 'Best Short' + EXT, 'Tbilisi Shorts 2026 · jury award · for <a class="lnk lnk--s">Signal Loss ' + ARROW + '</a>', 'Eleven minutes, four hundred takes, one keeper.') + tl('Jun 2026', TT('LD'), 'Top 5 · Innovation', 'Ludum Dare 58 · for <a class="lnk lnk--s">Lantern Run ' + ARROW + '</a>') + '</div></section>'
         '<section class="asec"><div class="asec__h"><h2 class="h3">Skills</h2><span class="meta">9 · grouped by use</span></div><div class="skills">'
         '<div class="skills__g"><span class="meta">Core</span><div class="skills__grid">' + skill('dotnet', '.NET', 'Expert · Folio, Ledger') + skill('dotnet', 'ASP.NET Core', 'Expert · Folio, Relay') + skill('csharp', 'C#', 'Advanced') + skill('dotnet', 'EF Core', 'Advanced · Folio') + skill('postgresql', 'PostgreSQL', 'Advanced · Ledger') + skill('redis', 'Redis', 'Proficient · Relay') + '</div></div>'
         '<div class="skills__g"><span class="meta">Also</span><div class="skills__grid">' + skill('angular', 'Angular', 'Proficient · Folio') + skill('docker', 'Docker', 'Advanced') + skill('unity', 'Unity', 'Familiar · Lantern Run') + '</div></div></div></section>'
         '<section class="asec"><div class="asec__h"><h2 class="h3">Languages</h2></div><div class="lang-list"><div>Georgian<span class="meta">Native</span></div><div>English<span class="meta">Professional · C1</span></div><div>Russian<span class="meta">Conversational</span></div></div></section>'
         '<section class="asec"><div class="asec__h"><h2 class="h3">References</h2><a class="lnk lnk--s">Leave one ' + ARROW + '</a></div><div class="refs">'
         '<div class="ref"><q>Ten days from a whiteboard photo to something our sales team actually plays in meetings.</q><div class="who"><i>DA</i><span><b>Dato A.</b><span>Founder, Harbour Logistics · about Harbour</span></span></div></div>'
         '<div class="ref"><q>We stopped checking the numbers by hand. That is the whole review.</q><div class="who"><i>MG</i><span><b>Mariam G.</b><span>Finance lead, Lumen Studio · about Ledger</span></span></div></div>'
         '<div class="ref"><q>Writes the boring parts first, so the fun parts work on the last night.</q><div class="who"><i>LT</i><span><b>Levan T.</b><span>Jam teammate</span></span></div></div></div></section>'
         '<section class="asec"><div class="asec__h"><h2 class="h3">Contact</h2></div><div style="display:grid;gap:16px;justify-items:start"><a class="mail-big">onise@example.com</a><div class="ft__social">' + SOCIAL + '</div></div></section>'
         '</div></div>' + FOOT + ASSIST + '</div>')
rep_re(r'<div class="d-sec__h"><span class="d-n">08</span>.*?(?=\n  </section>\n\n  <!-- =)',
       '<div class="d-sec__h"><span class="d-n">08</span><div><h2>About</h2><p>მარცხნივ წებოვანი სვეტი: პორტრეტის ქარდი და ფაქტების ქარდი; მარჯვნივ ბიო ერთი აბზაცით 21-ზე, მერე ყველა ნაწილი თავის ქარდზე — Experience, Education, Certificates დროის ხაზად (თარიღი მონოთი, ფილა, როლი, ტეგები), Skills ფილებით Core/Also, Languages სიად, References სამ ქარდად, Contact. ტელეფონზე: პორტრეტი 88px ფაქტების გვერდით, თარიღი როლის ზემოთ, უნარები ორ სვეტად, რეფერენსები ერთ სვეტად.</p></div></div>\n'
       '    <div class="row row--page">\n'
       '      <div class="frame"><span class="frame__c"><span>About · დესკტოპი</span><span>1280 · სქროლი</span></span>' + ABOUT + '</div>\n'
       '      <div class="frame"><span class="frame__c"><span>About · ტელეფონი</span><span>390 · სქროლი</span></span><div class="screen screen--phone s js-copy" data-from="about-desk"></div></div>\n'
       '    </div>')

# ---- 09 contact: the ways as a card, the form as a card ------------------------------------------------------------------
CONTACT = ('<div class="screen s" id="contact-desk">' + HD('Contact')
           + '<div class="wrap pg" style="padding-bottom:0"><div class="pg__h"><div><h1 class="h1">Contact</h1><p class="lead" style="margin-top:10px">Write about a backend role or a film. I answer within two days, usually sooner.</p></div></div></div>'
           '<div class="wrap contact"><div class="ways"><span class="meta">Email</span><a class="mail-big">onise@example.com <svg class="i" style="width:20px;height:20px;color:var(--muted)"><use href="#i-copy"/></svg></a>'
           '<div><span class="meta" style="display:block;margin-bottom:10px">Elsewhere</span><div class="ft__social">' + SOCIAL + '</div></div>'
           '<dl class="facts"><div><dt>Based in</dt><dd>Tbilisi · 14:32 now</dd></div><div><dt>Answers in</dt><dd>Two days, usually sooner</dd></div><div><dt>CV</dt><dd><a class="lnk lnk--s">Request a copy by email ' + ARROW + '</a></dd></div></dl></div>'
           '<form class="form" onsubmit="return false"><div class="form__row"><div class="fld"><label>Name</label><input class="inp" placeholder="Your name"></div><div class="fld"><label>Email</label><input class="inp" placeholder="you@company.com"></div></div><div class="fld"><label>What is it about?</label><select class="inp sel"><option>A backend role</option><option>A film commission</option><option>Something else</option></select></div><div class="fld"><label>Message <span>a few lines are enough</span></label><textarea class="inp" placeholder="What are you building, and when?"></textarea></div><button class="btn btn--primary btn--full">Send message ' + ARROW + '</button><span class="hint">No account needed. Nothing is stored beyond this message.</span></form></div>'
           + FOOT + '</div>')
rep_re(r'<div class="d-sec__h"><span class="d-n">09</span>.*?(?=\n  </section>\n\n  <!-- =)',
       '<div class="d-sec__h"><span class="d-n">09</span><div><h2>Contact</h2><p>სათაური და ერთი წინადადება; ქვეშ ორი ქარდი: მარცხნივ <b>ways</b> რბილ ფონზე — ელფოსტა დიდად (კოპირება), ბრენდის ფილები, ფაქტები (სად ვარ, რამდენ ხანში ვპასუხობ, CV ბმულად); მარჯვნივ ერთი ფორმა ოთხი ველით და ერთი ღილაკით. ტელეფონზე ერთ სვეტად, ფორმა მეორე. „Reference mode“ არა — რეფერენსის დატოვება Work detail-იდან და About-იდან იწყება.</p></div></div>\n'
       '    <div class="row row--page">\n'
       '      <div class="frame"><span class="frame__c"><span>Contact · დესკტოპი</span><span>1280</span></span>' + CONTACT + '</div>\n'
       '      <div class="frame"><span class="frame__c"><span>Contact · ტელეფონი</span><span>390</span></span><div class="screen screen--phone s js-copy" data-from="contact-desk"></div></div>\n'
       '    </div>')

# ---- 10 auth: the name over the picture, the flip in words -------------------------------------------------------------------
rep('<p>ადმინის კარი იმავე ენაზეა: მარცხნივ ერთი ყდა (ფილმიდან), მარჯვნივ ვიწრო სვეტი 400px — ნიშანი, სათაური, ველები, ერთი შავი ღილაკი, ორი ბმული. Passkey ცალკე ღილაკია ხაზის ქვეშ. ტელეფონზე სურათი ქრება.</p>',
    '<p>ადმინის კარი იმავე ენაზეა: მარცხნივ ერთი ყდა დახრილი მარჯვენა კიდით („/“) და სახელით, მარჯვნივ ვიწრო სვეტი 400px — ნიშანი, სათაური, ველები, ერთი შავი ღილაკი, ორი ბმული. „Forgot your password?“ ქარდს 180°-ით აბრუნებს აღდგენის ფორმაზე და უკან. Passkey ცალკე ღილაკია ხაზის ქვეშ. ტელეფონზე სურათი ქრება.</p>')
s = s.replace('<div class="auth__pic"><img src="img/signal-loss.jpg" alt=""><p>Signal Loss · 2026</p></div>', '<div class="auth__pic"><img src="img/signal-loss.jpg" alt=""><p class="auth__name">Onise Tsotskhalashvili</p><p>Signal Loss · 2026</p></div>')

# ---- 11 states: the loading home follows the new hero ------------------------------------------------------------------------
rep_re(r'<div class="wrap hero" style="padding-bottom:40px"><div class="pcard"><div class="pcard__img sk"></div></div><div class="hero__t">.*?</div></div></div>',
       '<div class="wrap hero" style="padding-bottom:40px"><div class="hero__l"><div class="pcard"><div class="pcard__img sk"></div></div></div><div class="hero__r"><div class="tcard"><span class="sk" style="height:12px;width:40%"></span><span class="sk" style="height:46px;width:100%"></span><span class="sk" style="height:46px;width:70%"></span><span class="sk" style="height:44px;width:80%"></span><div class="hero__btns"><span class="sk" style="height:44px;width:140px;border-radius:10px"></span><span class="sk" style="height:44px;width:120px;border-radius:10px"></span></div></div></div></div>')

# ---- the script: copies before the ring; the palette strips on the new tokens ----------------------------------------------------
rep("""  // the tablet frame: the desktop Home, in an 820px container
  var tab = document.getElementById('tab-home');
  if (tab) { var src = document.querySelector('#p5 .row--page > .frame > .screen'); if (src) tab.innerHTML = src.innerHTML; }
""", '')
rep("""  // the ring: a drag turns it, a press brings a cover to the front, arrows and keys step it
  document.querySelectorAll('.js-orbit')""",
    """  // the tablet and phone frames are the desktop page in a narrower container
  document.querySelectorAll('.js-copy').forEach(function (el) { var src = document.getElementById(el.dataset.from); if (src) el.innerHTML = src.innerHTML; });

  // the ring: a drag turns it, a press brings a cover to the front, arrows and keys step it
  document.querySelectorAll('.js-orbit')""")
rep("""      '<a class="card"><span class="card__cover" style="aspect-ratio:21/9"><img src="img/' + (mode === 'dark' ? 'relay' : 'harbour') + '.jpg" alt=""></span><span class="card__t"><span class="meta">Code · 2026</span><span class="card__title">Relay</span><span class="card__sum ellip">One notification gateway for three products behind a single outbox.</span></span></a>' +""",
    """      '<div class="bento"><div class="bc bc--7" style="padding:18px"><div class="bc__h"><h3 class="h3">Experience</h3><a class="lnk lnk--s">All 3 <svg class="i"><use href="#i-arrow"/></svg></a></div><div class="rows"><div class="row-i"><span class="tile"><svg><use href="#b-dotnet"/></svg></span><div><b>Backend Engineer</b><span class="co">Lumen Studio · Full-time</span></div><span class="meta">2023 — now</span></div><div class="row-i"><span class="tile"><svg><use href="#b-unity"/></svg></span><div><b>Unity Developer</b><span class="co">Freelance</span></div><span class="meta">2021 — 2023</span></div></div></div>' +
      '<div class="bc bc--5" style="padding:18px"><div class="bc__h"><h3 class="h3">Languages</h3></div><div class="lang-list"><div>Georgian<span class="meta">Native</span></div><div>English<span class="meta">Professional</span></div></div></div></div>' +
      '<a class="card"><span class="card__cover" style="aspect-ratio:21/9"><img src="img/' + (mode === 'dark' ? 'relay' : 'harbour') + '.jpg" alt=""></span><span class="card__t"><span class="meta">Code · 2026</span><span class="card__title">Relay</span><span class="card__sum ellip">One notification gateway for three products behind a single outbox.</span></span></a>' +""")
rep("""'<div class="chips"><span class="chip on">All</span><span class="chip">Code</span><span class="chip">Film</span></div>' +""",
    """'<div class="filters" style="padding:10px 12px"><div class="chips"><span class="chip on">All <small>7</small></span><span class="chip">Code <small>3</small></span><span class="chip">Film <small>2</small></span></div></div>' +""")

# ---- 12 everything the backend sends, and where it shows; 13 the pages the sheet had not drawn -------------------------
def cov(where, dtos, fields, shown):
    return f'<tr><td>{where}</td><td><code>{dtos}</code></td><td>{fields}</td><td>{shown}</td></tr>'
COV = ('\n\n  <!-- ===================================================== 12 coverage -->\n'
       '  <section class="d-sec" id="p12">\n'
       '    <div class="d-sec__h"><span class="d-n">12</span><div><h2>ბექიდან ყველაფერი — სად ჩანს</h2><p>საჯარო API-ს ყველა ტიპი (<code>docs/FIELD-COVERAGE.md</code>, 195 სტრიქონი) და ამ ფურცელზე მისი ადგილი. „მექანიკა“ — id-ები, state, cursor — განზრახ არ ჩანს. რაც აქ არ არის, არ არსებობს: ფურცელი ბექის სრული ასახვაა.</p></div></div>\n'
       '    <div class="cov-wrap"><table class="cov"><thead><tr><th>სად</th><th>ტიპი</th><th>ველები</th><th>ფურცელზე</th></tr></thead><tbody>'
       + cov('Home · ჰირო', 'PortfolioPublicDto', 'fullName, headline, location, availability, availabilityNote, bio (პირველი აბზაცი), avatar', '05 — სახელი და ქალაქი ქარდზე, თეზისი, ბიო, მწვანე წერტილი და ტექსტი, პორტრეტი')
       + cov('', 'ProfessionDto', 'title, shortLabel, headline, slug, isDefault, lens', '04/05 — სახეების სეგმენტი და ჩიპები; თეზისი და რიგი სახის მიხედვით; ?as= მისამართი')
       + cov('', 'PublicSiteDto · ContactDto · SocialLinkDto', 'timeZone · email, socials (kind, label, url)', '05 — ადგილობრივი დრო ქარდის ქვეშ; ოთხი ბრენდის ფილა')
       + cov('Home · Selected work', 'SectionDto · WorkFilterDto', 'kind, order, isVisible, title, filter (facets, disciplineIds, tagIds)', '05 — სექციების რიგი და რომელი ნამუშევრები შედის რგოლში')
       + cov('', 'WorkItemSummaryDto · CoverImageDto', 'title, summary, slug, facets, facts, publishedAt, start, end · url, altText, width, height, placeholder, variants', '05/06 — ყდა (srcset, blur-up), მონო მეტა ხაზი facts-იდან, სათაური, ერთი წინადადება')
       + cov('', 'LeadMediaDto', 'kind, media, poster', '05 — ფილმის ბენდი: ვიდეო ხმის გარეშე, პოსტერი ყოველთვის')
       + cov('Home · Profile', 'ExperienceDto · EducationDto · CertificateDto · PortfolioAwardDto', 'role, company, companyUrl, logoId, start, end, type, summary, highlights · institution, program · title, issuer, issuedOn, credentialUrl, imageId · title, issuer, receivedOn, note, url, workTitle', '05 — ბენტოს რიგები (ფილა = logoId/imageId, ბმული = companyUrl/credentialUrl/url); 08 — სრულად')
       + cov('', 'SkillDto · TechnologyDto · LanguageDto', 'technologyName, tier, level, note, evidenceWork · icon, websiteUrl · name, proficiency', '05 — Works with ფილები; 08 — Core/Also ბადე „Expert · Folio, Ledger“; ენების სია')
       + cov('', 'FeedbackPublicDto · OwnerReplyDto', 'kind, authorName, authorContext, rating, body, submittedAt, workItemId · text, at', '05 — ერთი ციტატა „about Harbour“ ბმულით; 08 — სამი ქარდი, პასუხი ქვეშ')
       + cov('', 'ArchitectureDto · LayerDto · EnforcedRuleDto · SuiteResultDto', 'summary, layers, enforcedRules, verification, totalChecks, lastVerifiedAt', '05 — „How this site is built“ ქარდი; Colophon გვერდი სრულად')
       + cov('Work', 'DisciplineDto · TagDto · WorkItemSummaryDtoPage', 'name, slug · name, slug · items, totalCount, hasNext…', '06 — ფილტრების ზოლი რაოდენობით, ტეგები, პეიჯერი')
       + cov('Work detail', 'WorkItemDto · BlockDto · MetricDto · AwardDto · RelatedWorkDto', 'title, summary, start, end, publishedAt, primaryLanguage, tags, cover, facets, blocks · text/media/code/metrics/diagram/embed/comparison + caption · title, issuer, receivedOn · title, slug, summary, reason, coverImage', '07 — სათაური, ფაქტების ზოლი, ბლოკები (გადაწყვეტილება, კოდი, ნაბიჯები, მეტრიკები, გალერეა), ჯილდოები, Related')
       + cov('', 'CodeFacetDto · RepoStatsDto', 'technologyIds, repositoryUrl, liveUrl, packageUrl, myRole · stars, forks, primaryLanguage, lastCommit, testCount, guardrailCount', '07 — Stack ჩიპები, Links, rail „Software“ (ტესტები, guardrails, ბოლო კომიტი)')
       + cov('', 'FilmFacetDto · CreditDto · AspectDto · ToolDto', 'format, role, videoId, posterId, durationSeconds, client, credits · role, name, url · width, height · icon', '07b — პლეერი, კრედიტების ზოლი, rail „Film“ და „Provenance“')
       + cov('', 'GameFacetDto · PlayableDto · StorePageDto · SystemNoteDto', 'engine, engineVersion, renderPipeline, platforms, inputs, systems · status, playableUrl, stores, buildSizeMb · store, url · name, problem, approach, snippet, clip', '07c — Play/Download/Source, engine-ის ზოლი, Systems სია კლიპებით')
       + cov('', 'SequenceFacetDto · PanelDto · GalleryFacetDto · BoardsFacetDto · DesignFacetDto · ProvenanceFacetDto', 'panels, aspect, frameRate · shotNumber, slugline, action, image · items, layout · boards (title, isPublic, items: mediaId, caption) · client, toolIds, deliverables · summary, steps', '07b/07c/07d — სტორიბორდი, გალერეა, დაფები (ტაბები, 4:5 ბადე, მნახველი), დიზაინის მიწოდება, წარმომავლობის ნაბიჯები')
       + cov('About', 'ყველა ზემოთ + FeedbackPublicDtoPage', '—', '08 — ყველა ნაწილი ქარდად, Awards ქარდი, References პეიჯერით, Print CV')
       + cov('Contact', 'ContactDto · FeedbackPolicyDto · PublicSiteDto', 'email, phone, bookingUrl, socials · acceptsFeedback, requiresApproval, allowsAnonymous, requiresRating · cvByEmail', '09 — „ways“ ქარდი (ტელეფონი და booking თუ არის), ფორმის ფორმა პოლიტიკიდან, „Request a copy by email“')
       + cov('ჰედერი · ფუტერი · head', 'PageSummaryDto · SeoDto · PublicSiteDto · language/translations', 'title, slug, showInFooter, showInHeader, order · metaTitle, metaDescription, ogImageId · siteName, defaults, assistantEnabled · lang', '04 — EN/KA; ფუტერის ბმულები (CV, Throughlines, Colophon); head; ასისტენტის პილი მხოლოდ თუ ჩართულია')
       + cov('სხვა გვერდები', 'ThreadDto · ThreadEvidenceDto · ShareLinkOpenedDto · CvDto · CvProjectDto · SearchHitDto · RedirectDto · VocabularyDto', 'title, claim, evidence (work, note, lens) · label, headline, introMessage, highlighted, expiresAt · lens, projects, skills · kind, title, snippet, path · fromPath, toPath · disciplines, technologies, tools, tags', '13 — Throughline, გაზიარების შესავალი, CV ბეჭდვა, ⌘K; 11 — 404 გადამისამართებით; ლექსიკონი ყველა id-ს სახელად აქცევს')
       + cov('ლეიაუთის სპეცი', 'LayoutSpecDto · GridSpecDto · CarouselSpecDto · MotionSpecDto · StyleSpecDto · CardSpecDto · LensSpecDto · ResponsiveOverrideDto', 'primitive, grid, carousel, sticky, responsive · columns, gapPx, spanRules · perspectivePx, autoplayMs · tracks, stagger, reducedMotionFallback · fontStep, paddingStep · shell, slots, aspect, hoverEffect · visibleTo', 'ამ ფურცლის განლაგებები ამ სპეცების <i>ნაგულისხმევი</i> მნიშვნელობებია; მფლობელი ადმინიდან სექციას გადააწყობს და section-host იმას ხატავს')
       + '</tbody></table></div>\n'
       '  </section>')

THREAD = ('<div class="screen s">' + HD(None) + '<div class="wrap pg"><div class="pg__h"><div><span class="meta">Throughline · 1 of 3</span><h1 class="h1" style="margin-top:8px">Systems that explain themselves</h1></div></div>'
          '<p class="lead" style="max-width:60ch">Every piece here keeps a written reason for what it does: stable error codes in the backend, a shot list in the film, a design note in the game. The habit is the throughline.</p>'
          '<div class="grid3" style="margin-top:8px">'
          '<a class="card"><span class="card__cover"><img src="img/folio.jpg" alt=""></span><span class="card__t"><span class="meta">Code <i>·</i> <b>563 error codes</b></span><span class="card__title">Folio</span><span class="card__sum">Every refusal names its rule; the guardrails fail the build before the deploy.</span></span></a>'
          '<a class="card"><span class="card__cover"><img src="img/signal-loss.jpg" alt=""></span><span class="card__t"><span class="meta">Film <i>·</i> <b>the sheet</b></span><span class="card__title">Signal Loss</span><span class="card__sum">The keeper had a character sheet before a single take; drift was thrown out.</span></span></a>'
          '<a class="card"><span class="card__cover"><img src="img/lantern-run.jpg" alt=""></span><span class="card__t"><span class="meta">Game <i>·</i> <b>systems notes</b></span><span class="card__title">Lantern Run</span><span class="card__sum">Each system has a problem and an approach written next to the code.</span></span></a>'
          '</div><div class="pager" style="padding-top:28px"><a><img src="img/ledger.jpg" alt=""><span><span class="meta">Previous</span><b>Small enough to finish</b></span></a><a><img src="img/harbour.jpg" alt=""><span><span class="meta">Next</span><b>Numbers people can check</b></span></a></div></div></div>')
SHARE = ('<div class="screen s">' + HD(None) + '<div class="wrap" style="padding-top:16px"><div class="share"><div class="share__t"><span class="meta">Sent by Onise · for Lumen Studio</span><b>Three pieces are highlighted for you — start there.</b><span class="small muted">The link works for 14 more days. Nothing is tracked beyond a view count.</span></div><a class="btn btn--primary btn--small">Open the highlighted ' + ARROW + '</a></div></div>'
         '<section class="wrap hero" style="padding-top:24px"><div class="hero__l"><div class="pcard"><div class="pcard__img"><img src="img/portrait.jpg" alt=""></div><div class="pcard__cap"><span class="meta"><b>Onise Tsotskhalashvili</b></span><span class="meta">Tbilisi · 14:32</span></div></div><div class="hero__id"><p class="meta"><b>Onise Tsotskhalashvili</b></p><p class="small muted">Fullstack · Tbilisi, Georgia</p></div><div class="hero__links">' + SOCIAL + '</div></div>'
         '<div class="hero__r"><div class="tcard"><p class="meta"><b>For Lumen Studio</b><i>·</i>Backend engineer</p><h1 class="display">Backend engineer. Systems that stay up and say why when they do not.</h1><p class="lead">The pitch written for this link: payments and identity work, with the receipts.</p><div class="hero__btns"><a class="btn btn--primary">See the highlighted ' + ARROW + '</a><a class="btn">Get in touch</a></div></div></div></section></div>')
CMD = ('<div class="screen s" style="position:relative;height:560px;overflow:hidden">' + HD(None) + '<div class="wrap" style="padding-block:24px;display:grid;gap:14px"><span class="sk" style="height:46px;width:60%"></span><span class="sk" style="height:46px;width:40%"></span><span class="sk" style="height:200px;width:100%;border-radius:14px"></span></div>'
       '<div class="cmd__veil"></div><div class="cmd"><div class="cmd__in"><svg class="i"><use href="#i-arrow"/></svg><input class="cmd__q" value="outbox" aria-label="Search"><span class="meta">Esc</span></div>'
       '<div class="cmd__g"><span class="meta">Work</span><a class="cmd__h on"><img src="img/relay.jpg" alt=""><span><b>Relay</b><span>…three products behind a single <mark>outbox</mark>, with the retries written down.</span></span><span class="meta">Code</span></a><a class="cmd__h"><img src="img/folio.jpg" alt=""><span><b>Folio</b><span>…the <mark>outbox</mark> carries the event after the aggregate enforces the invariant.</span></span><span class="meta">Code</span></a></div>'
       '<div class="cmd__g"><span class="meta">About</span><a class="cmd__h"><span class="tile tile--s"><svg><use href="#b-dotnet"/></svg></span><span><b>Backend Engineer · Lumen Studio</b><span>…replaced a nightly batch with an <mark>outbox</mark> and a worker.</span></span><span class="meta">Experience</span></a></div>'
       '<div class="cmd__f"><span class="meta">↑↓ move · ↵ open</span><span class="meta">3 results</span></div></div></div>')
CV = ('<div class="screen s" style="background:var(--panel)"><div class="cv"><header class="cv__h"><div><h1 class="h2">Onise Tsotskhalashvili</h1><p class="muted">Backend engineer · .NET, PostgreSQL, Angular</p></div><div class="cv__c"><span>onise@example.com</span><span>Tbilisi, Georgia</span><span>github.com/onise</span><span>onise.dev</span></div></header>'
      '<section class="cv__s"><h2 class="cv__k">Experience</h2><div class="cv__r"><span class="meta">2023 — now</span><div><b>Backend Engineer · Lumen Studio</b><p>Payments, identity and the parts nobody photographs. Settlement from three days to one; a nightly batch replaced by an outbox and a worker.</p></div></div><div class="cv__r"><span class="meta">2021 — 2023</span><div><b>Unity Developer · Freelance</b><p>Prototypes and jam games for small studios.</p></div></div><div class="cv__r"><span class="meta">2019 — 2021</span><div><b>Junior Developer · Tbilisi Software</b><p>Internal tools in C# and a lot of SQL.</p></div></div></section>'
      '<section class="cv__s"><h2 class="cv__k">Selected projects</h2><div class="cv__r"><span class="meta">2026</span><div><b>Folio</b> — multi-tenant portfolio platform; 286 endpoints, 4,315 tests, 42 guardrails. <span class="muted">C#, ASP.NET Core, Angular</span></div></div><div class="cv__r"><span class="meta">2026</span><div><b>Ledger</b> — double-entry bookkeeping for a studio; settlement 3 days → 1. <span class="muted">C#, PostgreSQL</span></div></div><div class="cv__r"><span class="meta">2026</span><div><b>Relay</b> — one notification gateway for three products. <span class="muted">C#, Redis</span></div></div></section>'
      '<div class="cv__2"><section class="cv__s"><h2 class="cv__k">Education &amp; certificates</h2><div class="cv__r"><span class="meta">2016 — 2020</span><div><b>BSc Computer Science</b> — Tbilisi State University</div></div><div class="cv__r"><span class="meta">2024</span><div><b>Azure Developer Associate</b> — Microsoft</div></div></section>'
      '<section class="cv__s"><h2 class="cv__k">Skills &amp; languages</h2><p>.NET, ASP.NET Core, C#, EF Core, PostgreSQL, Redis · Angular, Docker · Unity</p><p class="muted">Georgian (native) · English (professional) · Russian (conversational)</p></section></div>'
      '<footer class="cv__f"><span class="meta">Generated from onise.dev · 8 October 2026 · Fullstack lens</span><span class="meta">Page 1 / 1</span></footer></div></div>')
OTHER = ('\n\n  <!-- ===================================================== 13 other pages -->\n'
         '  <section class="d-sec" id="p13">\n'
         '    <div class="d-sec__h"><span class="d-n">13</span><div><h2>დანარჩენი გვერდები — იმავე ენაზე</h2><p>ყველაფერი, რასაც ბექი აგზავნის და ფურცელი აქამდე არ ხატავდა: <b>Throughline</b> (თემა, რომელიც სამივე პროფესიას გადაკვეთს — სათაური, თეზისი, მტკიცებულება ქარდებად, წინა/შემდეგი), <b>გაზიარების ბმული</b> (ვისთვის არის, რა არის მონიშნული, როდემდე — ერთი ზოლი Home-ის თავში), <b>CV ბეჭდვა</b> (ქაღალდი, სახის მიხედვით: გამოცდილება, პროექტები, განათლება, უნარები, ენები — Print CV ღილაკიდან), <b>⌘K ძებნა</b> (ერთი ველი, შედეგები ჯგუფებად — Work, About, Pages — ყდით ან ფილით, ნაპოვნი სიტყვა მონიშნული).</p></div></div>\n'
         '    <div class="note note--plan"><p><b>Throughline</b> — ქარდები სამ სვეტად, ტაბლეტზე ორ, ტელეფონზე ერთ; წინა/შემდეგი ქარდებად.</p><p><b>გაზიარება</b> — ზოლი ქაღალდზე, ტელეფონზე ღილაკი ქვემოთ მთელ სიგანეზე.</p><p><b>CV</b> — A4 ქაღალდი 760px, ტელეფონზე მთელ სიგანეზე 20px არით; ბეჭდვისას ჰედერი და ფუტერი არ იბეჭდება.</p><p><b>⌘K</b> — 640px ქარდი ზემოდან 10vh-ზე, ტელეფონზე მთელ სიგანეზე 8px არით.</p></div>\n'
         '    <div class="row row--page">\n'
         '      <div class="frame"><span class="frame__c"><span>Throughline · დესკტოპი</span><span>1280</span></span>' + THREAD + '</div>\n'
         '      <div class="frame"><span class="frame__c"><span>გაზიარების ბმული · Home-ის თავი</span><span>1280</span></span>' + SHARE + '</div>\n'
         '      <div class="frame"><span class="frame__c"><span>⌘K ძებნა</span><span>1280</span></span>' + CMD + '</div>\n'
         '      <div class="frame"><span class="frame__c"><span>CV · ბეჭდვის ხედი</span><span>1280</span></span>' + CV + '</div>\n'
         '    </div>\n'
         '  </section>')
rep('</main>', COV + OTHER + '\n</main>')
rep('<a href="#p11">11 მდგომარეობები</a>', '<a href="#p11">11 მდგომარეობები</a><a href="#p12">12 ბექიდან ყველაფერი</a><a href="#p13">13 დანარჩენი გვერდები</a>')
rep('რაც აქ დამტკიცდება, ზუსტად ის იწერება კოდში.</p>',
    'რაც აქ დამტკიცდება, ზუსტად ის იწერება კოდში. <b>გაზომილია:</b> ფურცლის 26 ეკრანი 15 სიგანეზე (360–1440) სკრიპტმა შეამოწმა — არც ერთი ელემენტი არ გადის ჩარჩოდან, არ იჭრება და არ ეფარება მეორეს (<code>docs/design/audit.js</code>).</p>')

# ---- 14-19 the owner's side -------------------------------------------------------------------------------------------
import admin5
s = admin5.inject(s)

# ---- the plan, section by section: what each width gets, so nothing overlaps, collides or stretches ----------------
PLANS = {
 'p2': ('ბრეიკპოინტები — კონტეინერის სიგანით, არა ფანჯრის: ≤600 ტელეფონი · 601–899 ტაბლეტი · ≥900 დესკტოპი. სამი ზომა თითო როლზე (დესკტოპი / ტაბლეტი / ტელეფონი): display 56 (ქარდში 46) / 32 / 30; h1 44 / 34 / 28; h2 30 / 26 / 22; h3 22 / 20 / 18; lead 19 / 17.5 / 16; body 17 / 17 / 15.5; მონო 12.5 / 12.5 / 11.5; ტელეფონის მენიუ 24. ღილაკი და ველი ყველგან 44px. არც ერთი ჰორიზონტალური სქროლი, არც ერთი „…“ — რაც არ ეტევა, იკეცება.',),
 'p4': ('<b>ტელეფონი ≤600:</b> 56px; მარცხნივ „Onise“ (გვარი იმალება), მარჯვნივ მზე/მთვარე და „Menu“ — სხვა არაფერი, არაფერი არ იკეცება. „Menu“ ხსნის მთელი ეკრანის ფურცელს: გვერდები 32px, CV და Colophon, „Viewing as“ ჩიპები, EN/KA, ელფოსტა, დრო.',
         '<b>ტაბლეტი 601–899:</b> ჩნდება კუნძული (Work · About · Contact) და EN/KA; სახეები ჰედერში არ არის — Home-ის ჩიპებში რჩება.',
         '<b>დესკტოპი ≥900:</b> + სახეების სეგმენტი. სქროლის 24px-ის მერე: ფონი ბლურით და ქვედა ჰეარლაინი; პილი არჩეულ სიტყვაზე 300ms-ში გადაცურდება; მიმდინარე გვერდს კობალტის წერტილი აქვს.'),
 'p5': ('<b>ტელეფონი ≤600:</b> ჰირო ერთ ეკრანში — პორტრეტი 96×120 სახელის, სახის და სტატუსის გვერდით; ოთხი ფილა; თეზისი 30; ბიო 16; ორი ღილაკი 50/50; „Viewing as“ ჩიპები იკეცება (სქროლი არსად). რგოლი: სცენა 230, ყდა 210×140, ტექსტი ქვეშ. ფილმი 16:9. Profile ერთ სვეტად, ქარდი 20px შიგნით, თარიღი როლის ქვეშ; „Works with“ ფილები იკეცება. ფუტერი ერთ სვეტად, ქვემოთ 76px ასისტენტის ღილაკისთვის.',
         '<b>ტაბლეტი 601–899:</b> კიბე რჩება — 5/7, შუალედი 32, საფეხური 64, ტექსტის ქარდი პორტრეტის კიდეზე 24px-ით ადის (ჩრდილით), თეზისი 32, ქარდი 24px, ქალაქი მეტა-ხაზიდან ქრება; რგოლი ტექსტით ქვეშ; Profile ორ სვეტად (6+6); ფუტერი ორ სვეტად.',
         '<b>დესკტოპი ≥900:</b> კიბე 5/7, შუალედი 56, საფეხური 96, ქარდი პორტრეტზე 24px-ით ადის, თეზისი 46; რგოლი — ტექსტი მარცხნივ 5, ყდები მარჯვნივ 7, სცენა 300, ყდა 320×213; Profile: 7+5, 8+4, 12; ფილმი 21:9 (max 620).'),
 'p5b': ('<b>ტელეფონი:</b> მრგვალი 48px ღილაკი კუთხიდან 16px-ზე, მხოლოდ აიქონი; პანელი მთელ ეკრანზე (კუთხეების გარეშე), ველი ქვემოთ, კლავიატურას მიჰყვება.',
         '<b>დესკტოპი:</b> პილი კუთხიდან 24px; ქარდი 380×560, max ეკრანის −48; ფუტერის ქვედა ხაზს 184px მარჯვენა არე აქვს, რომ არ გადაეფაროს.'),
 'p6': ('<b>ტელეფონი ≤600:</b> სათაური და რაოდენობა, ხედის გადამრთველი იმავე ხაზზე (არ იკეცება); ფილტრების ზოლი — ჟანრები ერთ სქროლად ხაზზე, ტეგები მეორეზე; ქარდები ერთ სვეტად, შუალედი 28.',
         '<b>ტაბლეტი 601–899:</b> ქარდები ორ სვეტად; ფილტრები ერთ ზოლში.',
         '<b>დესკტოპი ≥900:</b> სამი სვეტი 24×36; ფილტრები ერთ ზოლში მარცხნივ/მარჯვნივ.'),
 'p7': ('<b>ტელეფონი ≤600:</b> სათაური 36, ყდა 16:9, ფაქტების პანელი ორ სვეტად; ტექსტი 16.5; გვერდითი სვეტი ტექსტის <i>მერე</i> ქარდად; ბორდები ორ სვეტად (ტაბები სქროლად); მეტრიკები 2×2; Related ერთ სვეტად; წინა/შემდეგი ერთმანეთის ქვეშ.',
         '<b>ტაბლეტი 601–899:</b> ტექსტი ერთ სვეტად, გვერდითი ქარდი ქვეშ; ბორდები სამ სვეტად; Related ორ სვეტად.',
         '<b>დესკტოპი ≥900:</b> ტექსტი 66 სიმბოლო + 300px წებოვანი ქარდი; ფაქტები ხუთ სვეტად; მეტრიკები ოთხ ქარდად; Related სამ სვეტად.'),
 'p8': ('<b>ტელეფონი ≤600:</b> პორტრეტი 88px ფაქტების გვერდით (ქარდის გარეშე); ბიო 18; ყველა სექცია ქარდი 20px შიგნით; თარიღი როლის ზემოთ; უნარები ორ სვეტად, ტექსტი იკეცება და არ იჭრება; ენები სიად; რეფერენსები ერთ სვეტად.',
         '<b>ტაბლეტი 601–899:</b> გვერდითი სვეტი ზემოთ ერთ ხაზად (პორტრეტი 176 + ფაქტები); რეფერენსები ორ სვეტად; უნარები სამ სვეტად.',
         '<b>დესკტოპი ≥900:</b> 300px წებოვანი სვეტი, შუალედი 48; ქარდები 26/28 შიგნით; უნარები სამ სვეტად; რეფერენსები სამ ქარდად.'),
 'p9': ('<b>ტელეფონი ≤600:</b> სათაური, ერთი წინადადება, „ways“ ქარდი, მერე ფორმა — ველები ერთ სვეტად, ღილაკი მთელ სიგანეზე.',
        '<b>ტაბლეტი 601–899:</b> ერთ სვეტად, ქარდები 28px შიგნით.',
        '<b>დესკტოპი ≥900:</b> 5/7, შუალედი 24.'),
 'p10': ('<b>ტელეფონი ≤600:</b> სურათი არ არის; ქარდი ზემოდან იწყება 32px-ზე, ღილაკი მთელ სიგანეზე; ტრიალი იგივეა.',
         '<b>დესკტოპი ≥900:</b> 5/7; სურათი დახრილი კიდით („/“, 72px) და სახელით; ქარდი 400px ცენტრში; „Forgot?“ — 180° ტრიალი აღდგენაზე, „Back to sign in“ — უკან.'),
 'p11': ('ჩონჩხი იმავე ზომებშია, რაც შიგთავსი — ტელეფონზეც (პორტრეტი 96, თეზისი ორი ხაზი 34-ზე), ამიტომ არაფერი ხტება; 404 და შეცდომა ტელეფონზე 48px არით და ერთი ღილაკით ქვეშ.',),
}
for sec, lines in PLANS.items():
    head = s.index(f'<section class="d-sec" id="{sec}">')
    end = s.index('</p></div></div>\n', head) + len('</p></div></div>\n')
    note = '    <div class="note note--plan">' + ''.join(f'<p>{l}</p>' for l in lines) + '</div>\n'
    s = s[:end] + note + s[end:]
rep('.note ul { margin: 0; padding-left: 18px; display: grid; gap: 4px; }', '.note ul { margin: 0; padding-left: 18px; display: grid; gap: 4px; }\n.note--plan { grid-template-columns: repeat(auto-fit, minmax(260px, 1fr)); gap: 12px 24px; background: var(--panel); }\n.note--plan p { margin: 0; font-size: 14px; line-height: 1.55; } .note--plan b { display: block; margin-bottom: 2px; }')

# ---- the theme switch: night rises from the bottom with a slanted edge (View Transition), the icon turns -------------
rep("  function setTheme(t) { root.setAttribute('data-theme', t); try { localStorage.setItem('folio-ref-theme', t); } catch (e) {}\n",
    "  function applyTheme(t) { root.setAttribute('data-theme', t); try { localStorage.setItem('folio-ref-theme', t); } catch (e) {}\n")
rep("  document.querySelectorAll('#themes button').forEach(function (b) { b.addEventListener('click', function () { setTheme(b.dataset.theme); }); });\n"
    "  document.querySelectorAll('.js-theme').forEach(function (b) { b.addEventListener('click', function () { setTheme(root.getAttribute('data-theme') === 'dark' ? 'light' : 'dark'); }); });\n",
    "  // dusk and dawn: the new theme is revealed from the bottom, its edge slanted, over the old one\n"
    "  function setTheme(t, animate) {\n"
    "    if (!animate || t === root.getAttribute('data-theme') || !document.startViewTransition || matchMedia('(prefers-reduced-motion: reduce)').matches) { applyTheme(t); return; }\n"
    "    root.classList.add('theme-wipe');\n"
    "    var vt = document.startViewTransition(function () { applyTheme(t); });\n"
    "    vt.ready.catch(function () {}); // a hidden tab aborts the transition; the theme is applied either way\n"
    "    vt.finished.catch(function () {}).finally(function () { root.classList.remove('theme-wipe'); });\n"
    "  }\n"
    "  document.querySelectorAll('#themes button').forEach(function (b) { b.addEventListener('click', function () { setTheme(b.dataset.theme, true); }); });\n"
    "  document.querySelectorAll('.js-theme').forEach(function (b) { b.addEventListener('click', function () { setTheme(root.getAttribute('data-theme') === 'dark' ? 'light' : 'dark', true); }); });\n")
# ---- sign in: the back of the card (forgot password) as its own frame, and the error state --------------------------
FORGOT = ('<div class="frame"><span class="frame__c"><span>აღდგენა · ქარდის ზურგი</span><span>1280</span></span><div class="screen s"><div class="auth"><div class="auth__pic"><img src="img/signal-loss.jpg" alt=""><p class="auth__name">Onise Tsotskhalashvili</p><p>Signal Loss · 2026</p></div>'
          '<div class="auth__panel"><form class="auth__card" onsubmit="return false"><span class="mark">F</span><div><h1 class="h2">Forgot your password?</h1><p class="muted small" style="margin-top:6px">Enter the email you sign in with. If it is an owner here, a link arrives within a minute and works for one hour.</p></div>'
          '<div class="fld"><label>Email</label><input class="inp" value="onise@example.com"></div>'
          '<button class="btn btn--primary btn--full">Send the link <svg class="i"><use href="#i-arrow"/></svg></button>'
          '<div class="auth__links"><a>← Back to sign in</a><a>Use a passkey instead</a></div>'
          '<p class="hint">No email set up on this site? A passkey or a recovery code still gets you in.</p></form></div></div></div></div>\n'
          '      <div class="frame"><span class="frame__c"><span>შეცდომა · ველი რხევით, ერთი წინადადება</span><span>1280</span></span><div class="screen s"><div class="auth"><div class="auth__pic"><img src="img/harbour.jpg" alt=""><p class="auth__name">Onise Tsotskhalashvili</p><p>Harbour · 2026</p></div>'
          '<div class="auth__panel"><form class="auth__card" onsubmit="return false"><span class="mark">F</span><div><h1 class="h2">Sign in</h1><p class="muted small" style="margin-top:6px">The owner\'s side of Folio.</p></div>'
          '<div class="fld"><label>Email</label><input class="inp" value="onise@example.com"></div>'
          '<div class="fld"><label>Password</label><div class="inp--wrap"><input class="inp inp--err" type="password" value="••••••" style="padding-right:44px"><button class="ibtn" aria-label="Show"><svg class="i"><use href="#i-eye"/></svg></button></div><span class="hint hint--err">That email and password do not match. Four tries left.</span></div>'
          '<button class="btn btn--primary btn--full">Sign in</button>'
          '<div class="auth__links"><a>Forgot your password?</a><a>Create an account</a></div></form></div></div></div></div>')
rep('      <div class="frame"><span class="frame__c"><span>Two-factor code</span>', FORGOT + '\n      <div class="frame"><span class="frame__c"><span>Two-factor code</span>')

# ---- motion and materials: one list, every number ----------------------------------------------------------------
rep_re(r'<div class="note"><b>მოძრაობის წესები:</b><ul>.*?</ul></div>',
       '<div class="note"><b>მოძრაობა — ყველა რიცხვი:</b><ul>'
       '<li><b>ნავიგაცია</b> — View Transition 240ms: ძველი გვერდი ქრება (opacity), ახალი ამოდის 8px-ით; ყდა თავის case study-ში „გადადის“ (shared element). კუნძულის პილი არჩეულ სიტყვაზე 300ms cubic(.2,0,0,1); ჰედერს სქროლის 24px-ზე ფონი და ჰეარლაინი 200ms-ში ემატება. ტელეფონის ფურცელი ზემოდან 280ms-ში ჩამოდის, ბმულები 40ms-იანი დაგვიანებით ერთმანეთის მიყოლებით.</li>'
       '<li><b>ღია/მუქი</b> — დაჭერაზე ღამე ქვემოდან ამოდის დახრილი კიდით (View Transition, clip-path 720ms cubic(.2,0,0,1)) და ძველ გვერდს ფარავს; მეორე დაჭერაზე იგივე — განთიადი ქვემოდან. აიქონი 180°-ით ტრიალდება 450ms-ში და მთვარე მზედ იცვლება. <i>ამ ფურცელზე მუშაობს — დააჭირეთ მთვარეს ნებისმიერ ეკრანში.</i></li>'
       '<li><b>ღილაკი</b> — ფონი/კიდე 150ms, დაჭერაზე 1px ქვემოთ (100ms); აიქონის ღილაკი, ბრენდის ფილა, ისრები დაჭერაზე 0.94×, ჩიპი 0.97× (120ms); ისრიანი ბმულის ისარი hover-ზე 3px წინ. ფოკუსი — 2px კობალტის რგოლი 2px დაშორებით, გადასვლის გარეშე.</li>'
       '<li><b>ქარდი</b> — ყდა hover-ზე 1.03× 600ms, სათაური კობალტი 150ms; ქარდი თვითონ არ ინძრევა, ჩრდილი არ იცვლება. ბრენდის ფილა hover-ზე ამოწეულ ფონს იღებს 150ms.</li>'
       '<li><b>რგოლი</b> — 4 წამში ერთხელ ერთი საფეხური, 800ms cubic(.2,0,0,1); hover-ზე, ფოკუსზე და ხელით დატრიალებისას ჩერდება; გათრევა 0.35°/px, გაშვებისას უახლოეს ყდაზე „ჩაჯდება“; წინა ყდას იატაკზე რბილი ჩრდილი აქვს, უკანებს ქაღალდის ფერის ფარდა 55% / 30%. prefers-reduced-motion — სტატიკური ბადე სამ სვეტად.</li>'
       '<li><b>ფილმი</b> — ხმის გარეშე, მხოლოდ ბრაუზერში, მხოლოდ თუ data-saver და reduced-motion არ არის; პოსტერი ყოველთვის; პაუზის ღილაკი ყდაზე.</li>'
       '<li><b>ასისტენტი</b> — პილი → ქარდი 220ms: scale .96→1 და opacity ქვედა მარჯვენა კუთხიდან; ბაბლი 160ms-ში ქვემოდან 6px-ით; „ფიქრობს“ — სამი წერტილი 1.2s.</li>'
       '<li><b>შესვლა</b> — ქარდი 180°-ით ტრიალდება Y ღერძზე 600ms-ში, ზურგი (აღდგენა) ტრიალის შუაში ჩნდება; ველის შეცდომა 3px-იანი ჰორიზონტალური რხევა 240ms.</li>'
       '<li><b>ჩატვირთვა</b> — ჩონჩხი იმავე ზომებში, shimmer 1.4s; შიგთავსი 200ms-ში ჩნდება (opacity), არ ხტება. ტოსტი ქვემოდან 200ms, 3 წამში ქრება.</li>'
       '<li><b>მასალა</b> — ქაღალდი ბრტყელია; ჩრდილი მხოლოდ იმას, რაც დგას: პორტრეტის ქარდი, კუნძული, ასისტენტი, ტოსტი (0 1px 2px 5% + 0 16px 40px −24px 25%); ქარდი ჰეარლაინით, ჩრდილის გარეშე; ბლური მხოლოდ წებოვან ჰედერს (14px). მუქში ჩრდილის მაგივრად 1px კიდე.</li>'
       '</ul></div>')

assert s.count('class="wrap orb"') == 0, 'an old ring survived'
assert s.count('class="orb"') == 1, 'the ring is on Home once'
assert s.count('<section class="d-sec"') == s.count('\n  </section>'), 'a section is not closed once'
assert 'applyTheme' in s and 'note--plan' in s and 'ქარდის ზურგი' in s, 'a late block was lost'
io.open(P, 'w', encoding='utf-8', newline='\n').write(s)
print('template.html patched', len(s) // 1024, 'KB')
