"""v10 of the design sheet - the last pass before the code: Georgian type and font loading with the
Home hero drawn in Georgian, every state of a button / chip / field / icon button, icons, touch and
hover, scroll and landscape and wide screens, Turnstile and the contact form's states, every empty
state, privacy, accessibility. Runs on template.html after v9.py."""
import io, os, re
P = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'template.html')
s = io.open(P, encoding='utf-8').read()
assert '· v9' in s and '· v10' not in s, 'v10 needs v9 applied first'

MARK = re.compile(r'\n  </section>\n+  <!-- =+ (\S+) ')

def before_section(num, block):
    """Inserts a block at the end of the section that precedes the marker of section `num`."""
    global s
    for m in MARK.finditer(s):
        if m.group(1) == num:
            s = s[:m.start()] + '\n' + block + s[m.start():]
            return
    raise AssertionError('section marker missing: ' + num)

s = s.replace('· v9</span>', '· v10</span>', 1)

# Georgian glyphs inside a mono meta line come from Noto Sans Georgian, not from a system monospace.
s = s.replace('--mono: "Geist Mono", ui-monospace, Menlo, Consolas, monospace;',
              '--mono: "Geist Mono", ui-monospace, Menlo, Consolas, "Noto Sans Georgian", monospace;', 1)

# ---- 02 type: Georgian and font loading -------------------------------------------------------
TYPE = (
    '    <div class="note note--plan">'
    '<p><b>ქართული</b>Noto Sans Georgian მხოლოდ ქართული ასოებისთვის (unicode-range), იმავე ზომით, მონო მეტაშიც (ციფრები და ლათინური მონოდ რჩება). ქართულს 0.1-ით მეტი ხაზთაშორისი სჭირდება: body 1.65, lead 1.55, display 1.12. <code>:lang(ka)</code>: uppercase არა (text-transform: none — თორემ მთავრული გამოდის), მონო მეტაზე letter-spacing .02em, სათაურის −0.04em → −0.02em, ჰიფენაცია არა. ქართული სიტყვა ~25%-ით გრძელია — ჩიპი და ღილაკი იკეცება, ზომა იგივე რჩება; ენის გადართვაზე განლაგება არ იცვლება (ქვემოთ, 05-ში, იგივე ჰირო ქართულად). ციფრები tabular-nums მეტასა და ცხრილებში.</p>'
    '<p><b>შრიფტის ჩატვირთვა</b>Geist და Geist Mono საკუთარი სერვერიდან, woff2, ორი ფაილი preload-ით (400/500); <code>font-display: swap</code> + ზომა-შესწორებული სათადარიგო (<code>size-adjust</code>, <code>ascent-override</code>, <code>line-gap-override</code> Arial-ზე) — ხაზები იმავე ადგილას რჩება, როცა შრიფტი მოვა, ტექსტი არ ხტება. Noto Sans Georgian ლოკალურიდან თუ არის, თორემ ფაილით — მხოლოდ ქართულ გვერდზე.</p>'
    '</div>'
)
before_section('03', TYPE)

# ---- 03 elements: touch, icons, every state ---------------------------------------------------
TOUCH = (
    '    <div class="note note--plan">'
    '<p><b>Touch</b>hover-ის ეფექტები (ყდა 1.03×, კიდის ფერი, სათაურის კობალტი, ფილის ამოწეული ფონი) მხოლოდ <code>@media (hover: hover) and (pointer: fine)</code>-ში; სენსორულზე მხოლოდ დაჭერა (0.97× / 1px) და ფოკუსი — შეხების მერე არაფერი „არ რჩება“ ანთებული. tap-highlight გამორთული, press მაინც ჩანს. დასაჭერი არე ტელეფონზე ≥44px: ჩიპი 34 ვიზუალურად, არე 44 (::before), აიქონის ღილაკი 44, ბმულები ტექსტში ხაზის სიმაღლით ≥24; ორ დასაჭერს შორის ≥8px.</p>'
    '<p><b>აიქონები</b>ერთი sprite (<code>#i-*</code>), stroke 2px, round caps და joins, currentColor; ზომა 20 ღილაკში, 22 ფილაში, 24 ჰედერსა და ფურცელში — ტექსტთან ერთად არ იზრდება; <code>aria-hidden</code>; მხოლოდ-აიქონის ღილაკს <code>aria-label</code>. ბრენდის ნიშნები (<code>#b-*</code>) ცალკე, ნამდვილი ფერებით, GitHub/Unity მელნის ფერში თემის მიხედვით; მფლობელის ატვირთული ნიშანი (mark) &lt;img&gt;-ით 22px contain; ვერ ჩატვირთული — ფილა raised ფონით და პირველი ასო mono 12px. ყველა აიქონი ფილაში და ღილაკში ზუსტად შუაშია (აუდიტი ზომავს).</p>'
    '<p><b>ღილაკის ქცევა</b>დაჭერა — 1px ქვემოთ, ჩრდილი ქრება (100ms); აშვება — უკან 150ms; ბმულის ღილაკი ნავიგაციას დაჭერისთანავე იწყებს, ანიმაციას არ ელოდება; ფორმის ღილაკი busy-ში სპინერს აჩვენებს მინიმუმ 300ms (რომ არ „აციმციმდეს“) და ზომას არ იცვლის (ტექსტი რჩება, სპინერი წინ); disabled 45% და not-allowed, ტოოლთიპის გარეშე — მიზეზი ფორმის ქვეშ წერია; Enter/Space ორივე მუშაობს; ორმაგი დაჭერა ორჯერ არ აგზავნის (busy-ში გამორთულია).</p>'
    '</div>'
)
before_section('04', TOUCH)

def cell(label, html):
    return '<div class="st">' + html + '<small>' + label + '</small></div>'

ARROW = '<svg class="i"><use href="#i-arrow"/></svg>'
MOON = '<svg class="i"><use href="#i-moon"/></svg>'
STATES = (
    '    <div class="frame"><span class="frame__c"><span>ღილაკი · ჩიპი · ველი · აიქონი — ყველა მდგომარეობა</span><span>1280</span></span>'
    '<div class="screen s"><div class="wrap" style="padding-block:28px;display:grid;gap:26px">'
    '<div class="st-row"><span class="meta">ღილაკი</span><div class="st-cells">'
    + cell('default', '<a class="btn btn--primary">See the work ' + ARROW + '</a>')
    + cell('hover', '<a class="btn btn--primary is-hover">See the work ' + ARROW + '</a>')
    + cell('pressed', '<a class="btn btn--primary is-active">See the work ' + ARROW + '</a>')
    + cell('focus-visible', '<a class="btn btn--primary is-focus">See the work ' + ARROW + '</a>')
    + cell('busy ≥300ms', '<a class="btn btn--primary btn--busy">Sending</a>')
    + cell('disabled 45%', '<a class="btn btn--primary" disabled>Send message</a>')
    + '</div></div>'
    '<div class="st-row"><span class="meta">მეორეული</span><div class="st-cells">'
    + cell('default', '<a class="btn">Get in touch</a>')
    + cell('hover', '<a class="btn is-hover">Get in touch</a>')
    + cell('pressed', '<a class="btn is-active">Get in touch</a>')
    + cell('focus-visible', '<a class="btn is-focus">Get in touch</a>')
    + cell('small 36', '<a class="btn btn--small">Cancel</a>')
    + cell('disabled', '<a class="btn" disabled>Get in touch</a>')
    + '</div></div>'
    '<div class="st-row"><span class="meta">ჩიპი</span><div class="st-cells">'
    + cell('default', '<span class="chip">Code <small>3</small></span>')
    + cell('hover', '<span class="chip is-hover">Code <small>3</small></span>')
    + cell('selected', '<span class="chip on">Code <small>3</small></span>')
    + cell('focus-visible', '<span class="chip is-focus">Code <small>3</small></span>')
    + cell('disabled (0 pieces)', '<span class="chip" disabled>Design <small>0</small></span>')
    + '</div></div>'
    '<div class="st-row"><span class="meta">ველი</span><div class="st-cells">'
    + cell('default', '<input class="inp" placeholder="you@company.com">')
    + cell('focus', '<input class="inp is-focus" value="onise@example.com">')
    + cell('error + ხაზი ქვეშ', '<div><input class="inp inp--err" value="onise@"><span class="hint hint--err" style="display:block;margin-top:6px">That does not look like an email address.</span></div>')
    + cell('disabled', '<input class="inp" value="onise@example.com" disabled>')
    + '</div></div>'
    '<div class="st-row"><span class="meta">აიქონის ღილაკი · ფილა</span><div class="st-cells">'
    + cell('default', '<button class="ibtn" aria-label="Dark">' + MOON + '</button>')
    + cell('hover', '<button class="ibtn is-hover" aria-label="Dark">' + MOON + '</button>')
    + cell('pressed 0.94×', '<button class="ibtn is-active" aria-label="Dark">' + MOON + '</button>')
    + cell('focus-visible', '<button class="ibtn is-focus" aria-label="Dark">' + MOON + '</button>')
    + cell('ფილა default', '<a class="tile" aria-label="GitHub"><svg><use href="#b-github"/></svg></a>')
    + cell('ფილა hover', '<a class="tile is-hover" aria-label="GitHub"><svg><use href="#b-github"/></svg></a>')
    + cell('ფილა pressed', '<a class="tile is-active" aria-label="GitHub"><svg><use href="#b-github"/></svg></a>')
    + '</div></div>'
    '<div class="st-row"><span class="meta">ბმული</span><div class="st-cells">'
    + cell('default', '<a class="lnk">Read the case study ' + ARROW + '</a>')
    + cell('hover — ისარი 3px', '<a class="lnk is-hover">Read the case study ' + ARROW + '</a>')
    + cell('focus-visible', '<a class="lnk is-focus">Read the case study ' + ARROW + '</a>')
    + '</div></div>'
    '</div></div></div>'
)
before_section('04', STATES)

# ---- 04 navigation: scroll, landscape, wide ---------------------------------------------------
NAV = (
    '    <div class="note note--plan">'
    '<p><b>სქროლი</b>უკან/წინ — პოზიცია აღდგება (scrollPositionRestoration: enabled); ახალი გვერდი თავიდან იწყება; ფილტრის ცვლილება და ენის გადართვა ადგილზე რჩება; ანკერი ჰედერს არ ეფარება (scroll-margin-top 88); ჰედერი sticky-ა და ფოკუსირებულ ელემენტს არასდროს ფარავს.</p>'
    '<p><b>სახეების კონტროლი</b>1024–1199 — <code>shortLabel</code> (ProfessionDto), ორივე ენაზე („AI ფილმი“, „Unity“); ≥1200 სრული სათაური; ტელეფონის ფურცელში ყოველთვის სრული. ჰედერი არასდროს იკეცება ორ ხაზად და არასდროს სქროლავს — რაც არ ეტევა, მოკლდება ამ წესით, არა ელიფსისით.</p>'
    '<p><b>Landscape ტელეფონი (სიმაღლე ≤500)</b>ჰედერი 48; ჰირო „ერთი ეკრანი“ აღარ არის — უბრალოდ იკეცება; მენიუს ფურცელი, ასისტენტი და ⌘K შიგნით სქროლავს 8px არით; ტოსტი ზემოთ. safe-area: ფურცელი, ასისტენტი, ტოსტი და ფუტერი env(safe-area-inset-*)-ს ითვალისწინებს.</p>'
    '<p><b>ფართო ეკრანი (1600 · 1920 · 2560)</b>კონტეინერი 1200 ცენტრში, ქაღალდი ბოლომდე; არაფერი არ იზრდება — ზომები ფიქსირებულია; ფილმის ბენდი max-height 620 და მთელ სიგანეზე; რგოლის სცენა იგივე; ასისტენტი 24px კუთხიდან. აუდიტი 19 სიგანეზე: 320 … 1920 — ყველაფერი ნული.</p>'
    '</div>'
)
before_section('05', NAV)

# ---- 05 home: the hero in Georgian ------------------------------------------------------------
KA = {
    'Onise': 'ონისე', 'Tsotskhalashvili': 'ცოცხალაშვილი', 'Onise Tsotskhalashvili': 'ონისე ცოცხალაშვილი',
    'Work': 'ნამუშევრები', 'About': 'შესახებ', 'Contact': 'კონტაქტი', 'Menu': 'მენიუ',
    'Fullstack': 'ფულსტეკი', 'AI filmmaker': 'AI ფილმმეიკერი', 'Unity developer': 'Unity დეველოპერი',
    'Tbilisi · 14:32': 'თბილისი · 14:32', 'Fullstack · Tbilisi, Georgia': 'ფულსტეკი · თბილისი, საქართველო',
    'Open to work': 'ღიაა სამუშაოსთვის', 'Backend engineer': 'ბექენდ ინჟინერი', 'Tbilisi, Georgia': 'თბილისი, საქართველო',
    'Backend engineer. Systems that stay up and say why when they do not.': 'ბექენდ ინჟინერი. სისტემები, რომლებიც დგას და ამბობს, რატომ — როცა არა.',
    'I build backends in .NET that explain themselves: stable error codes, audit trails, guardrails that fail the build before the deploy.':
        'ვაშენებ .NET ბექენდებს, რომლებიც თავად ხსნიან საკუთარ თავს: სტაბილური შეცდომის კოდები, აუდიტის კვალი და guardrail-ები, რომლებიც ბილდს დეპლოიმდე აჩერებენ.',
    'See the work': 'ნამუშევრების ნახვა', 'Get in touch': 'დამიკავშირდით',
    'Open to backend roles and to short film commissions from spring 2027.': 'ღიაა ბექენდის როლებისა და მოკლემეტრაჟიანი ფილმის შეკვეთებისთვის 2027 წლის გაზაფხულიდან.',
    'Viewing as': 'ვუყურებ როგორც',
}
start = s.find('<div class="screen s" style="position:relative" id="home-desk">')
assert start > 0
end = s.find('</section>', s.find('<section class="wrap hero">', start)) + len('</section>')
frag = s[start:end]

def translate(m):
    t = m.group(1); k = t.strip()
    return '>' + t.replace(k, KA[k]) + '<' if k in KA else m.group(0)

frag = re.sub(r'>([^<>]*[A-Za-z][^<>]*)<', translate, frag)
frag = frag.replace('alt="Onise, in silhouette by a window"', 'alt="ონისე, სილუეტი ფანჯარასთან"')
frag = frag.replace('<div class="langs"><a class="on">EN</a><a>KA</a></div>', '<div class="langs"><a>EN</a><a class="on">KA</a></div>')
assert 'class="on">KA' in frag, 'language switch not found'
# 1024-1199: the faces control shows ProfessionDto.shortLabel, in both languages; the sheet draws it for Georgian.
SHORT = {'ფულსტეკი': 'ფულსტეკი', 'AI ფილმმეიკერი': 'AI ფილმი', 'Unity დეველოპერი': 'Unity'}
frag, n = re.subn(r'(<a class="faces__a[^"]*">)(ფულსტეკი|AI ფილმმეიკერი|Unity დეველოპერი)(</a>)',
                  lambda m: m.group(1) + '<span class="l">' + m.group(2) + '</span><span class="sh">' + SHORT[m.group(2)] + '</span>' + m.group(3), frag)
assert n == 3, n
desk = frag.replace('<div class="screen s" style="position:relative" id="home-desk">', '<div class="screen s" style="position:relative" id="home-ka" lang="ka">', 1) + '</div>'
phone = frag.replace('<div class="screen s" style="position:relative" id="home-desk">', '<div class="screen screen--phone s" id="home-ka-ph" lang="ka">', 1) + '</div>'
HOME_KA = (
    '    <div class="note note--plan">'
    '<p><b>ქართული ენა</b>იგივე განლაგება, იგივე ზომები — მხოლოდ ტექსტი იცვლება. სიტყვები გრძელია, ამიტომ ტელეფონზე ჰიროს ორი ღილაკი ერთმანეთის ქვეშ დგას სრული სიგანით (50/50-ში ლეიბლი ორ ხაზად იკეცებოდა და ორი ღილაკი სხვადასხვა სიმაღლის გამოდიოდა), დესკტოპზე ღილაკი უბრალოდ უფრო განიერია; ჩიპები ერთი რიგით მეტს იკავებს; მონო მეტა მთავრულის გარეშე; ენის გადართვა გვერდს ადგილზე ტოვებს (იგივე URL, html lang=ka), თარგმანი ბექიდან (translations), რაც ნათარგმნი არ არის — ინგლისური რჩება, ნარევი ხაზი დასაშვებია. აუდიტი ამ ორ ფრეიმსაც ზომავს.</p>'
    '</div>\n'
    '    <div class="row row--page">\n'
    '      <div class="frame"><span class="frame__c"><span>Home · ქართულად</span><span>1280</span></span>' + desk + '</div>\n'
    '      <div class="frame"><span class="frame__c"><span>Home · ქართულად · ტელეფონი</span><span>390</span></span>' + phone + '</div>\n'
    '    </div>'
)
before_section('05b', HOME_KA)

# ---- 09 contact: Turnstile and the form's states ----------------------------------------------
TSL = ('<div class="tsl"><i></i><span><b>Verified</b><small>Cloudflare Turnstile · მხოლოდ გასაღებებით</small></span></div>')
anchor = 'placeholder="What are you building, and when?"></textarea></div>'
assert s.count(anchor) == 1, s.count(anchor)
s = s.replace(anchor, anchor + TSL, 1)

CONTACT = (
    '    <div class="note note--plan">'
    '<p><b>Turnstile</b>მხოლოდ თუ ორივე გასაღებია (<code>Turnstile:SiteKey</code> + <code>SecretKey</code>): managed ვიჯეტი შეტყობინების ქვეშ, 300×65, თემა data-theme-ს მიჰყვება, ენა გვერდის; ადგილი წინასწარ დატოვებული — არაფერი ხტება; გასაღებების გარეშე ეს რიგი არ არსებობს. ვერ დაადასტურა — „We could not confirm you are a person. Try again.“ ფორმის ქვეშ, ღილაკი აქტიური რჩება.</p>'
    '<p><b>ფორმის მდგომარეობები</b>გაგზავნა — ღილაკი „Sending“ busy ≥300ms, ველები დაბლოკილი; წარმატება — ქარდის შიგთავსი 200ms-ში იცვლება: „Thanks — I read everything myself.“ + „Send another“, სქროლი ადგილზე, სიმაღლე იგივე; შეცდომა — ერთი წინადადება ფორმის ქვეშ, ველები რჩება; ლიმიტი (429) — „Too many messages from here — try again in an hour.“; ოფლაინი — „You are offline. The message is kept in the form.“ ველის შეცდომა ბლურზე ჩნდება, არა ყოველ ასოზე; გაგზავნისას ყველა ერთად და ფოკუსი პირველზე. ყველა ფორმა (Contact, შესვლა, აღდგენა, ადმინის ყველა რედაქტორი) ამ ერთ წესს მიჰყვება.</p>'
    '</div>'
)
before_section('10', CONTACT)

# ---- 11 states: the empty ones, privacy, access ----------------------------------------------
STATES_NOTE = (
    '    <div class="note note--plan">'
    '<p><b>ცარიელი მდგომარეობები</b>Work ნამუშევრის გარეშე — „Nothing published yet.“ ერთი ხაზი, ფილტრების გარეშე; ფილტრი ვერაფერს პოულობს — „No pieces match these filters.“ + „Clear filters“ ჩიპი ბადის ადგილას (სიმაღლე 200, ქარდები FLIP-ით ქრება); ⌘K — „No results for ‘x’“ + „Try a technology or a title“; About — ცარიელი სექცია (awards, references, certificates, languages) უბრალოდ არ ჩანს, ადგილის დამჭერი არასდროს; CV — სახეზე პროექტები რომ არ არის, სექცია იშლება; გაზიარების ბმული ვადაგასული — „This link has expired.“ + „See the work“ ზოლის ადგილას (404 არა), გაუქმებული — 404; ასისტენტი გამორთული — პილი არ არსებობს; ფიდბექი გამორთული — Contact-ზე ფორმის მაგივრად მხოლოდ ელფოსტა და „ways“ ქარდი.</p>'
    '<p><b>პრივატულობა</b>ქუქის ბანერი არ არის, რადგან ქუქი არ არის: თემა და ენა localStorage-ში, ვიზიტები ანონიმური (დღის გასაღები, IP არ ინახება), ასისტენტი არაფერს ინახავს, Turnstile მხოლოდ ფორმაზე. ერთი წინადადება Colophon-ზე; ფუტერში არაფერი ემატება.</p>'
    '<p><b>წვდომა</b>ფოკუსის რიგი = ვიზუალური; Esc ხურავს ფურცელს, ასისტენტს, ⌘K-ს და დიალოგს და ფოკუსს გამხსნელს უბრუნებს; ფოკუსის ხაფანგი ოთხივეში; ტოსტი და ჩატის პასუხი aria-live=polite; რგოლი — role=listbox, ისრები, Home/End; ფილტრის ჩიპი — aria-pressed; სურათს ალტ-ტექსტი ბექიდან (altText), დეკორატიულს ცარიელი; <code>prefers-contrast: more</code> — კიდეები control ფერით, faint → muted; <code>forced-colors</code> — სისტემის ფერები, ჩრდილის და ბლურის გარეშე. ზუმი 200% = 640px განლაგება — აუდიტში უკვე არის.</p>'
    '</div>'
)
before_section('12', STATES_NOTE)

io.open(P, 'w', encoding='utf-8', newline='\n').write(s)
print('v10 applied', round(len(s.encode('utf-8')) / 1024), 'KB')
