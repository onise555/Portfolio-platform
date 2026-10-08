"""v11 of the design sheet: the refined white and dark palettes (an `edge` for every control), the
key screens drawn a second time in the dark next to the light ones, and two more screens in Georgian
(Work, Contact) with the navigation left in English. Runs on template.html after v10.py."""
import io, os, re
P = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'template.html')
s = io.open(P, encoding='utf-8').read()
assert '· v10' in s and '· v11' not in s, 'v11 needs v10 applied first'

MARK = re.compile(r'\n  </section>\n+  <!-- =+ (\S+) ')

def before_section(num, block):
    global s
    for m in MARK.finditer(s):
        if m.group(1) == num:
            s = s[:m.start()] + '\n' + block + s[m.start():]
            return
    raise AssertionError('section marker missing: ' + num)

def section_span(num):
    marks = [(m.group(1), m.start()) for m in re.finditer(r'<!-- =+ (\S+) ', s)]
    pos = [p for n, p in marks if n == num][0]
    end = [p for n, p in marks if p > pos][0]
    return pos, end

def give_id(num, caption, new_id):
    """The screen under the frame caption gets an id, so a copy can point at it."""
    global s
    pos, end = section_span(num)
    body = s[pos:end]
    i = body.find('<span class="frame__c"><span>' + caption + '</span>')
    assert i > 0, caption
    j = body.find('<div class="screen', i)
    k = body.find('>', j)
    tag = body[j:k]
    assert ' id=' not in tag, tag
    body = body[:j] + tag + ' id="' + new_id + '"' + body[k:]
    s = s[:pos] + body + s[end:]

def whole(start):
    """The screen element that opens at `start`, with its closing tag."""
    depth = 0
    for m in re.finditer(r'<div\b|</div>', s[start:]):
        depth += 1 if m.group(0) == '<div' else -1
        if depth == 0:
            return s[start:start + m.end()]
    raise AssertionError('unbalanced')

def screen_of(el_id):
    i = s.find('id="' + el_id + '"')
    assert i > 0, el_id
    return whole(s.rfind('<div class="screen', 0, i))

def frame(cap, width, inner):
    return ('<div class="frame"><span class="frame__c"><span>' + cap + '</span><span>' + width + '</span></span>' + inner + '</div>')

def twin(cap, width, from_id, phone=False):
    """A copy of a drawn screen, rendered in the dark: the sheet's copy script fills it."""
    cls = 'screen screen--phone s js-copy' if phone else 'screen s js-copy'
    style = '' if phone else ' style="position:relative"'
    new_id = from_id + ('-dark-ph' if phone else '-dark')
    return frame(cap + ' · მუქი', width, '<div class="' + cls + '" id="' + new_id + '" data-from="' + from_id + '" data-theme="dark"' + style + '></div>')

def translated(el_id, new_id, table, phone=False):
    frag = screen_of(el_id)
    def tr(m):
        t = m.group(1); k = t.strip()
        return '>' + t.replace(k, table[k]) + '<' if k in table else m.group(0)
    frag = re.sub(r'>([^<>]*[A-Za-z][^<>]*)<', tr, frag)
    for k, v in table.items():
        frag = frag.replace('placeholder="' + k + '"', 'placeholder="' + v + '"')
    frag = frag.replace('<div class="langs"><a class="on">EN</a><a>KA</a></div>', '<div class="langs"><a>EN</a><a class="on">KA</a></div>')
    open_tag_end = frag.find('>')
    tag = frag[:open_tag_end]
    tag = re.sub(r' id="[^"]*"', ' id="' + new_id + '"', tag)
    if phone:
        tag = tag.replace('class="screen s"', 'class="screen screen--phone s"').replace(' style="position:relative"', '')
    tag += ' lang="ka"'
    return tag + frag[open_tag_end:]

s = s.replace('· v10</span>', '· v11</span>', 1)

# ---- ids for the screens the twins point at -------------------------------------------------
give_id('03', 'ღილაკი · ჩიპი · ველი · აიქონი — ყველა მდგომარეობა', 'states')
give_id('06', 'Work · დესკტოპი', 'work-desk')
give_id('07', 'Work detail · დესკტოპი', 'study-desk')
give_id('10', 'Sign in', 'auth-sign')

# ---- 01 palette: what v11 changed and the materials -----------------------------------------
PAL = (
    '    <div class="note note--plan">'
    '<p><b>v11 · კონტროლის კიდე</b>თეთრზე ღილაკს, ველს, ჩიპს და ბრენდის ფილას ერთი საფეხურით მუქი კიდე აქვს (<code>edge</code> #CDD1D9), ვიდრე ქარდებს შორის ხაზს (<code>border</code> #E2E4E9) — კონტროლი კონტროლად იკითხება მანამ, სანამ კურსორი მიუვა; hover-ზე კიდე <code>control</code> (#858A95, 3.4:1) ხდება, ფოკუსზე კობალტი. მუქში იგივე: ხაზი #272A33, კონტროლის კიდე #363A46, hover #6F7482. მთავარი ღილაკი — მელანი ქაღალდზე, ქვედა 1px ჩრდილით (btnEdge); მუქში ქაღალდი მელანზე, ზედა 1px სინათლით. ველის hover — control კიდე ფოკუსამდე. ტეგები და ჩონჩხები კიდის გარეშე, raised ფონზე.</p>'
    '<p><b>მასალა</b>ქაღალდი (bg) ბრტყელია; პანელი (panel) — ფუტერი, ფილტრის ზოლი, ფაქტების ზოლი, ადმინის გვერდითი სვეტი; ქარდი (surface) ხაზით (border), ჩრდილის გარეშე; ამოწეული (raised) — ჩიპი, ტეგი, ჩონჩხი, hover-ფონი; ჩაძირული (sunk) — კოდის პანელი, ბილიკი. ჩრდილი მხოლოდ იმას, რაც დგას: პორტრეტის ქარდი, კუნძული, ასისტენტი, ტოსტი, ⌘K; მუქში ჩრდილის მაგივრად 1px კიდე. ბლური მხოლოდ წებოვან ჰედერს (14px). ყველა მდგომარეობა ქვემოთ, 03-ში — ღია და მუქი.</p>'
    '</div>'
)
before_section('02', PAL)

# ---- the dark twins ---------------------------------------------------------------------------
before_section('04', '    <div class="row">\n      ' + twin('ღილაკი · ჩიპი · ველი · აიქონი — ყველა მდგომარეობა', '1280', 'states') + '\n    </div>')
before_section('05b', '    <div class="row row--page">\n      ' + twin('Home · დესკტოპი', '1280 · სქროლი', 'home-desk') + '\n      ' + twin('Home · ტელეფონი', '390 · სქროლი', 'home-desk', phone=True) + '\n    </div>')
before_section('07b', '    <div class="row">\n      ' + twin('Work detail · დესკტოპი', '1280 · სქროლი', 'study-desk') + '\n    </div>')
before_section('09', '    <div class="row row--page">\n      ' + twin('About · ტელეფონი', '390 · სქროლი', 'about-desk', phone=True) + '\n    </div>')
before_section('11', '    <div class="row row--page">\n      ' + twin('Sign in', '1280', 'auth-sign') + '\n      ' + twin('Sign in · ტელეფონი', '390', 'auth-sign', phone=True) + '\n    </div>')
before_section('16', '    <div class="row row--page">\n      ' + twin('Overview · დესკტოპი', '1280 · სქროლი', 'adm-over') + '\n      ' + twin('Overview · ტელეფონი', '390', 'adm-over', phone=True) + '\n    </div>')

# ---- Work and Contact in Georgian; the navigation stays in English ----------------------------
WORK_KA = {
    'Onise': 'ონისე', 'Tsotskhalashvili': 'ცოცხალაშვილი',
    '7 pieces': '7 ნამუშევარი', 'Grid': 'ბადე', 'List': 'სია',
    'All': 'ყველა', 'Code': 'კოდი', 'Film': 'ფილმი', 'Game': 'თამაში', 'Design': 'დიზაინი',
    'Client work': 'კლიენტისთვის', 'Open source': 'ღია კოდი', 'Personal': 'პირადი',
    'Code · 2026': 'კოდი · 2026', 'Film · 1:30': 'ფილმი · 1:30', 'Film · 11 min': 'ფილმი · 11 წთ', 'Game · 48 h jam': 'თამაში · 48-საათიანი ჯემი',
    'This site. A multi-tenant portfolio platform whose backend is the proof of the engineering it presents.':
        'ეს საიტი. მრავალმომხმარებლიანი პორტფოლიოს პლატფორმა, რომლის ბექენდი თავად არის იმ ინჟინერიის მტკიცებულება, რასაც აჩვენებს.',
    'One notification gateway for three products behind a single outbox, with the retries written down.':
        'ერთი შეტყობინებების კარიბჭე სამი პროდუქტისთვის, ერთი outbox-ის უკან, ჩაწერილი განმეორებებით.',
    'Double-entry bookkeeping for a studio that had none. Settlement went from three days to one.':
        'ორმაგი ჩანაწერის ბუღალტერია სტუდიოსთვის, რომელსაც ის არ ჰქონდა. ანგარიშსწორება სამი დღიდან ერთამდე დავიდა.',
    'A ninety-second explainer for a port logistics startup. Generated footage, real numbers.':
        'ოთხმოცდაათწამიანი ექსპლეინერი პორტის ლოგისტიკის სტარტაპისთვის. გენერირებული კადრები, ნამდვილი რიცხვები.',
    'A lighthouse keeper stops hearing the shipping forecast.': 'შუქურის მცველი ვეღარ ისმენს გემების ამინდის პროგნოზს.',
    'Carry a lantern through a cave that only exists where the light falls.': 'გაატარე ფარანი გამოქვაბულში, რომელიც მხოლოდ იქ არსებობს, სადაც შუქი ეცემა.',
    'Open to backend roles and to short film commissions from spring 2027.': 'ღიაა ბექენდის როლებისა და მოკლემეტრაჟიანი ფილმის შეკვეთებისთვის 2027 წლის გაზაფხულიდან.',
    'Tbilisi · 14:32 · UTC+4': 'თბილისი · 14:32 · UTC+4', 'How this site is built': 'როგორ არის აწყობილი ეს საიტი',
}
CONTACT_KA = {
    'Onise': 'ონისე', 'Tsotskhalashvili': 'ცოცხალაშვილი',
    'Write about a backend role or a film. I answer within two days, usually sooner.': 'მომწერეთ ბექენდის როლზე ან ფილმზე. ვპასუხობ ორ დღეში, ხშირად უფრო მალე.',
    'Email': 'ელფოსტა', 'Elsewhere': 'სხვაგან', 'Based in': 'ვცხოვრობ', 'Tbilisi · 14:32 now': 'თბილისი · ახლა 14:32',
    'Answers in': 'ვპასუხობ', 'Two days, usually sooner': 'ორ დღეში, ხშირად უფრო მალე', 'Request a copy by email': 'ასლის მოთხოვნა ელფოსტით',
    'Name': 'სახელი', 'What is it about?': 'რას ეხება?', 'A backend role': 'ბექენდის როლი', 'A film commission': 'ფილმის შეკვეთა', 'Something else': 'სხვა რამ',
    'Message': 'შეტყობინება', 'a few lines are enough': 'რამდენიმე ხაზი საკმარისია', 'Verified': 'დადასტურებულია', 'Send message': 'გაგზავნა',
    'No account needed. Nothing is stored beyond this message.': 'ანგარიში არ გჭირდებათ. ამ შეტყობინების გარდა არაფერი ინახება.',
    'Open to backend roles and to short film commissions from spring 2027.': 'ღიაა ბექენდის როლებისა და მოკლემეტრაჟიანი ფილმის შეკვეთებისთვის 2027 წლის გაზაფხულიდან.',
    'Tbilisi · 14:32 · UTC+4': 'თბილისი · 14:32 · UTC+4', 'How this site is built': 'როგორ არის აწყობილი ეს საიტი',
    'Your name': 'თქვენი სახელი', 'What are you building, and when?': 'რას აშენებთ და როდის?',
}
KA_NOTE = (
    '    <div class="note note--plan">'
    '<p><b>ქართულად</b>ნავიგაცია არ ითარგმნება — Work · About · Contact, სახეები, Menu, EN/KA და გვერდის სათაური იგივე სიტყვაა, რაც ბმული; ითარგმნება ყველაფერი, რაც ბექიდან translations-ით მოდის: ფილტრის სახელები (დისციპლინები, ტეგები), მეტა („კოდი · 2026“), აღწერები, ფორმის ლეიბლები და მინიშნებები, ფუტერის ხაზი. რიცხვები, თარიღები და ერთეულები ლათინური რჩება. ლეიბლი რომ გრძელდება — ჩიპი და ღილაკი ფართოვდება, განლაგება არა.</p>'
    '</div>'
)
before_section('07', KA_NOTE + '\n    <div class="row">\n      ' + frame('Work · ქართულად', '1280 · სქროლი', translated('work-desk', 'work-ka', WORK_KA)) + '\n    </div>')
before_section('10', '    <div class="row row--page">\n      ' + frame('Contact · ქართულად · ტელეფონი', '390', translated('contact-desk', 'contact-ka-ph', CONTACT_KA, phone=True)) + '\n    </div>')

# ---- 03: every icon, every card, drawn once with its numbers ----------------------------------
def first_div(open_tag):
    i = s.find(open_tag)
    assert i > 0, open_tag
    return whole(i)

def first_a(open_tag):
    i = s.find(open_tag)
    assert i > 0, open_tag
    return s[i:s.find('</a>', i) + 4]

icons = re.findall(r'<symbol id="(i-[a-z-]+)"', s)
brands = sorted(set(re.findall(r'href="#(b-[a-z-]+)"', s)))
ICONS = (
    '    <div class="note note--plan">'
    '<p><b>აიქონები · ' + str(len(icons)) + '</b>ერთი sprite, 24-ის ბადეზე, stroke 2, round; ზომა 18 ღილაკში და ბმულში, 20 ფილასა და რიგში, 22 ჰედერსა და ფურცელში, 24 ცარიელ მდგომარეობაში. ფერი ყოველთვის currentColor — აიქონს თავისი ფერი არასდროს აქვს; ბრენდის ნიშნებს (' + str(len(brands)) + ') კი აქვს, და GitHub/Unity მელნის ფერს მიჰყვება. ახალი აიქონი იმავე ბადეზე იხატება, სხვა ნაკრებიდან არასდროს ერევა.</p>'
    '</div>\n'
    '    <div class="frame"><span class="frame__c"><span>აიქონები — ყველა, სახელით</span><span>1280</span></span><div class="screen s" id="icons"><div class="wrap" style="padding-block:24px;display:grid;gap:22px">'
    '<div class="icons">' + ''.join('<div class="icon"><svg class="i"><use href="#' + k + '"/></svg><small>' + k[2:] + '</small></div>' for k in icons) + '</div>'
    '<div class="icons icons--b">' + ''.join('<div class="icon"><span class="tile"><svg><use href="#' + k + '"/></svg></span><small>' + k[2:] + '</small></div>' for k in brands) + '</div>'
    '</div></div></div>'
)

def cat(label, html):
    return '<div>' + html + '<small>' + label + '</small></div>'

card = first_a('<a class="card">')
bento = first_div('<div class="bc ')
skill = first_div('<div class="skill">')
rowi = first_div('<div class="row-i">')
kpi = first_div('<div class="kpi">')
ref = first_div('<div class="ref"')
CARDS = (
    '    <div class="frame"><span class="frame__c"><span>ქარდები — ყველა სტილი, ზომებით</span><span>1280</span></span><div class="screen s" id="cards"><div class="wrap" style="padding-block:28px"><div class="cat">'
    + cat('ნამუშევრის ქარდი · ყუთი არა · ყდა 3:2, რადიუსი 12 · მეტა mono 12.5 · სათაური 22/600 · ერთი ხაზი 15 · hover: ყდა 1.03×, სათაური კობალტი', card)
    + cat('ბენტოს ქარდი · surface · 1px ხაზი · რადიუსი 16 · 24px შიგნით (ტელეფონი 14 / 20) · ჩრდილი არა', bento)
    + cat('უნარის ფილა · raised · რადიუსი 12 · 9×10 შიგნით · სახელი 14.5/600 · დონე mono 11', '<div class="skills__grid" style="grid-template-columns:repeat(2,minmax(0,1fr))">' + skill + skill + '</div>')
    + cat('timeline რიგი · ფილა 36 / რადიუსი 9 · თარიღი mono · როლი 16/600 · კომპანია 15 muted · ხაზი რიგებს შორის', rowi)
    + cat('KPI ქარდი (ადმინი) · surface · რადიუსი 14 · 18px შიგნით · რიცხვი 28/600 · დელტა mono · სპარკლაინი 32px', kpi)
    + cat('რეფერენსის ქარდი · surface · რადიუსი 16 · 24px · ციტატა 17/1.5 · ავტორი 14/600 + კონტექსტი muted · პასუხი ქვეშ panel-ზე', ref)
    + '</div></div></div></div>'
)
before_section('04', ICONS + '\n' + CARDS)

# ---- 11: the motion, moving --------------------------------------------------------------------
def mo(label, html, cls):
    return '<div class="mo__t ' + cls + '">' + html + '<small>' + label + '</small></div>'

MOTION = (
    '    <div class="frame"><span class="frame__c"><span>მოძრაობა — ცოცხლად (ლუპში)</span><span>1280</span></span><div class="screen s" id="motion"><div class="wrap" style="padding-block:24px"><div class="mo">'
    + mo('გამოჩენა · 240ms · 8px ზემოთ · cubic(.2,0,0,1)', '<div class="d-rev"><span class="meta">Code · 2026</span><b class="h3">Folio</b><span class="small muted">This site, as the proof.</span></div>', 'd-rev-t')
    + mo('სია · 40ms დაგვიანება შვილებზე, მაქს. 6', '<div class="d-list"><i></i><i></i><i></i><i></i></div>', '')
    + mo('ღილაკი · დაჭერა 1px ქვემოთ 100ms · აშვება 150ms', '<a class="btn btn--primary d-press">See the work <svg class="i"><use href="#i-arrow"/></svg></a>', '')
    + mo('ჩიპი · დაჭერა 0.97× 120ms · არჩევა — ფონი 150ms', '<span class="chip d-chip">Code <small>3</small></span>', '')
    + mo('ისრიანი ბმული · ისარი 3px წინ 150ms', '<a class="lnk d-lnk">Read the case study <svg class="i"><use href="#i-arrow"/></svg></a>', '')
    + mo('ჩონჩხი · shimmer 1.4s linear · იმავე ზომებში', '<span class="sk" style="display:block;height:14px;width:60%"></span><span class="sk" style="display:block;height:14px;width:85%"></span><span class="sk" style="display:block;height:14px;width:40%"></span>', '')
    + mo('busy · სპინერი 0.7s · ტექსტი რჩება, ზომა არა', '<a class="btn btn--busy">Sending</a>', '')
    + mo('ასისტენტი „ფიქრობს“ · სამი წერტილი 1.2s', '<div class="d-dots"><i></i><i></i><i></i></div>', '')
    + mo('ტოსტი · ქვემოდან 200ms · 3 წამი · ქრება 200ms', '<div class="d-toast">Link copied</div>', 'd-toast-t')
    + mo('ფილტრი · წასული ქრება 120ms, დარჩენილი FLIP 240ms', '<div class="d-flip"><i></i><i></i><i></i></div>', '')
    + mo('თემა · აიქონი 180° 450ms · ღამე ქვემოდან 720ms', '<button class="ibtn d-theme" aria-label="Dark"><svg class="i"><use href="#i-moon"/></svg></button>', '')
    + mo('რგოლი · ერთი საფეხური 800ms · 4 წამში ერთხელ', '<div class="d-ring"><i></i><i></i><i></i></div>', '')
    + '</div></div></div></div>'
)
before_section('12', MOTION)

io.open(P, 'w', encoding='utf-8', newline='\n').write(s)
print('v11 applied', round(len(s.encode('utf-8')) / 1024), 'KB')
