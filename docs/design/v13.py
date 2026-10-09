"""v13 of the design sheet - what the build added after v12, drawn on the same tokens, and the
messages the site sends, in every channel: the first-run setup, a new owner's first steps, a
face's own short name, audience and About (and their translation), and a new section 20 for the
email (the real HTML the server sends, light and dark, desktop and phone), the Telegram notice,
the SMS and the web push. Two notes corrected to what the backend does. Runs on template.html
after v12.py; reads the email samples from mail/."""
import html as htmllib
import io, os, re

HERE = os.path.dirname(os.path.abspath(__file__))
P = os.path.join(HERE, 'template.html')
s = io.open(P, encoding='utf-8').read()
assert '· v12' in s and '· v13' not in s, 'v13 needs v12 applied first'

MARK = re.compile(r'\n  </section>\n+  <!-- =+ (\S+) ')

def before_section(num, block):
    global s
    for m in MARK.finditer(s):
        if m.group(1) == num:
            s = s[:m.start()] + '\n' + block + s[m.start():]
            return
    raise AssertionError('section marker missing: ' + num)

def whole(start):
    depth = 0
    for m in re.finditer(r'<div\b|</div>', s[start:]):
        depth += 1 if m.group(0) == '<div' else -1
        if depth == 0:
            return s[start:start + m.end()]
    raise AssertionError('unbalanced')

def frame(cap, width, inner):
    return '<div class="frame"><span class="frame__c"><span>' + cap + '</span><span>' + width + '</span></span>' + inner + '</div>'

def twin(cap, width, from_id, phone=False, dark=True):
    cls = 'screen screen--phone s js-copy' if phone else 'screen s js-copy'
    style = '' if phone else ' style="position:relative"'
    new_id = from_id + ('-dark' if dark else '') + ('-ph' if phone else '')
    theme = ' data-theme="dark"' if dark else ''
    return frame(cap + (' · მუქი' if dark else ''), width,
                 '<div class="' + cls + '" id="' + new_id + '" data-from="' + from_id + '"' + theme + style + '></div>')

s = s.replace('· v12</span>', '· v13</span>', 1)

# ---- the styles the new parts need, on the sheet's own tokens --------------------------------------
CSS = """
/* v13 - first steps, translation pairs, the messages the site sends */
.banner { display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 8px 12px; padding: 12px 16px; border: 1px solid var(--border); border-radius: 14px; background: var(--surface); font-size: 15px; color: var(--text); }
.first { list-style: none; margin: 0; padding: 0; display: grid; }
.first li { display: grid; grid-template-columns: 28px minmax(0, 1fr) auto; gap: 2px 12px; align-items: center; padding: 14px 0; border-bottom: 1px solid var(--border); }
.first li:last-child { border-bottom: 0; }
.first .n { grid-row: span 2; width: 28px; height: 28px; display: grid; place-items: center; border: 1px solid var(--edge); border-radius: 999px; font: 500 12.5px var(--mono); color: var(--muted); }
.first b { color: var(--ink); font-weight: 600; font-size: 15px; }
.first .sub { grid-column: 2; color: var(--muted); font-size: 13.5px; line-height: 1.45; }
.first .btn { grid-column: 3; grid-row: 1 / span 2; }
@container screen (max-width: 560px) { .first li { grid-template-columns: 28px minmax(0, 1fr); } .first .btn { grid-column: 2; grid-row: auto; justify-self: start; margin-top: 8px; } }
.pair { display: grid; grid-template-columns: minmax(0, 1fr) minmax(0, 1fr); gap: 16px; align-items: start; padding: 14px 0; border-top: 1px solid var(--border); }
.pair__o { display: grid; gap: 4px; color: var(--muted); font-size: 14px; line-height: 1.5; min-width: 0; }
.pair__o b { color: var(--faint); font: 500 12px var(--mono); letter-spacing: .04em; text-transform: uppercase; }
@container screen (max-width: 720px) { .pair { grid-template-columns: minmax(0, 1fr); } }
.inp--area { height: auto; min-height: 96px; padding: 10px 14px; line-height: 1.5; resize: vertical; }
.mailf { display: block; width: 100%; border: 0; background: #F5F6F8; }
.mailf--dark { background: #0B0C10; }
.tg { display: grid; align-content: end; gap: 8px; min-height: 460px; padding: 16px; background: var(--panel); }
.tg__head { display: flex; align-items: center; gap: 10px; margin: -16px -16px 8px; padding: 10px 16px; border-bottom: 1px solid var(--border); background: var(--surface); align-self: start; }
.tg__head .mark { width: 34px; height: 34px; border-radius: 999px; }
.tg__head b { display: block; color: var(--ink); font-size: 15px; }
.tg__head span { color: var(--faint); font-size: 12.5px; }
.tg__day { justify-self: center; padding: 3px 10px; border-radius: 999px; background: var(--raised); color: var(--muted); font: 500 12px var(--font); }
.tg__msg { justify-self: start; max-width: 380px; padding: 10px 12px 6px; border: 1px solid var(--border); border-radius: 14px 14px 14px 4px; background: var(--surface); color: var(--text); font: 400 15px/1.45 var(--font); overflow-wrap: anywhere; }
.tg__msg b { color: var(--ink); font-weight: 600; }
.tg__msg p { margin: 0 0 8px; }
.tg__time { display: block; text-align: right; color: var(--faint); font: 400 11.5px var(--font); }
.tg__kb { display: grid; gap: 4px; max-width: 380px; }
.tg__row { display: grid; grid-auto-flow: column; grid-auto-columns: minmax(0, 1fr); gap: 4px; }
.tg__b { display: inline-flex; align-items: center; justify-content: center; gap: 6px; height: 38px; padding: 0 10px; border: 1px solid var(--border); border-radius: 10px; background: var(--surface); color: var(--ink); font: 500 14px var(--font); }
.tg__b .i { width: 14px; height: 14px; color: var(--faint); }
.sms { display: grid; align-content: start; gap: 8px; padding: 20px 14px; background: var(--bg); min-height: 100%; }
.sms__from { justify-self: center; color: var(--ink); font: 600 13px var(--font); }
.sms__day { justify-self: center; color: var(--faint); font: 400 12px var(--font); }
.sms__msg { justify-self: start; max-width: 290px; padding: 9px 12px; border-radius: 18px 18px 18px 6px; background: var(--raised); color: var(--ink); font: 400 15px/1.4 var(--font); overflow-wrap: anywhere; }
.sms__msg a { color: var(--accent); }
.sms__n { justify-self: start; color: var(--faint); font: 400 12px var(--mono); }
.pushes { display: grid; gap: 12px; justify-items: center; align-content: start; padding: 24px 16px; background: var(--panel); min-height: 300px; }
.push { display: grid; grid-template-columns: 36px minmax(0, 1fr) auto; gap: 2px 12px; align-items: start; width: 100%; max-width: 380px; padding: 12px 14px; border: 1px solid var(--border); border-radius: 16px; background: var(--surface); box-shadow: var(--shadow); }
.push__app { grid-row: span 3; display: grid; place-items: center; width: 36px; height: 36px; border-radius: 9px; background: var(--ink); color: var(--bg); font: 600 15px var(--font); }
.push__t { color: var(--ink); font: 600 14px/1.3 var(--font); }
.push__when { color: var(--faint); font: 400 12px var(--font); }
.push__b { grid-column: 2 / -1; color: var(--text); font: 400 13.5px/1.4 var(--font); }
.push__host { grid-column: 2 / -1; color: var(--faint); font: 400 12px var(--mono); }
/* About on a phone: one identity card - the portrait beside now and status, where and since under them */
@container screen (max-width: 600px) {
  .about__side { display: grid; grid-template-columns: 104px minmax(0, calc(50% - 125px)) minmax(0, 1fr); grid-template-areas: 'pic now now' 'pic st st' 'where where since'; gap: 10px 14px; padding: 14px; border: 1px solid var(--border); border-radius: 16px; background: var(--surface); align-items: start; }
  .about__side .pcard { grid-area: pic; width: auto; max-width: none; padding: 0; border: 0; border-radius: 0; background: none; box-shadow: none; }
  .about__side .pcard__img { border-radius: 10px; }
  .about__side .facts { display: contents; }
  .about__side .facts > div:nth-child(1) { grid-area: where; padding-top: 6px; }
  .about__side .facts > div:nth-child(2) { grid-area: since; padding-top: 6px; }
  .about__side .facts > div:nth-child(3) { grid-area: now; }
  .about__side .facts > div:nth-child(4) { grid-area: st; }
  .about__side::after { content: ''; grid-area: 3 / 1 / 4 / -1; border-top: 1px solid var(--border); margin-top: -5px; pointer-events: none; }
}
"""
k = s.find('</style>')
assert k > 0
s = s[:k] + CSS + s[k:]

# ---- the admin frame, as section 18 draws it ------------------------------------------------------
lay = s.find('<div class="screen s" id="adm-layout">')
assert lay > 0
body_at = s.find('<div class="ad__body">', lay)
PREFIX = s[lay:body_at + len('<div class="ad__body">')]

def adm(new_id, active, crumb, body):
    head = PREFIX.replace('id="adm-layout"', 'id="' + new_id + '"', 1)
    head = head.replace('<a class="ad__a on">', '<a class="ad__a">', 1)
    m = re.search(r'<a class="ad__a">(<svg class="i"><use href="#i-[a-z-]+"/></svg><span>' + re.escape(active) + r'</span>)', head)
    assert m, active
    head = head[:m.start()] + '<a class="ad__a on">' + m.group(1) + head[m.end():]
    head = re.sub(r'<div class="ad__crumb">.*?</div>', '<div class="ad__crumb"><b>' + crumb + '</b></div>', head, count=1, flags=re.S)
    return head + body + '</div></div></div></div>'

def ph(title, lead, actions=''):
    return ('<div class="ph"><div class="ph__r"><div class="ph__t"><h1 class="h2">' + title + '</h1><p>' + lead + '</p></div>'
            + ('<div class="ph__a">' + actions + '</div>' if actions else '') + '</div></div>')

def fld(label, hint, control):
    return '<div class="fld"><label>' + label + (' <span>' + hint + '</span>' if hint else '') + '</label>' + control + '</div>'

# ---- 10: first-run setup, in place of the sign-in form --------------------------------------------
i = s.find('<div class="screen s" id="auth-sign">')
assert i > 0
sign = whole(i)
SETUP = ('<form class="auth__card" onsubmit="return false"><span class="mark">F</span>'
         '<div><h1 class="h2">Set up this site</h1><p class="muted small" style="margin-top:6px">There is no account yet. The first one runs the site.</p></div>'
         + fld('Your name', 'as the admin addresses you', '<input class="inp" value="Onise Tsotskhalashvili">')
         + fld('Email', 'you sign in with it', '<input class="inp" value="onise@onise.dev">')
         + fld('Password', 'at least 12 characters', '<input class="inp" type="password" value="xxxxxxxxxxxxxx">')
         + fld('Password, again', '', '<input class="inp" type="password" value="xxxxxxxxxxxxxx">')
         + '<button class="btn btn--primary btn--full">Create the account</button></form>')
setup = re.sub(r'<form class="auth__card".*?</form>', lambda m: SETUP, sign, count=1, flags=re.S).replace('id="auth-sign"', 'id="auth-setup"', 1)
FIRST = (
    '    <div class="note note--plan">'
    '<p><b>პირველი გაშვება</b>როცა ბაზაში ანგარიში ჯერ არ არის (GET /auth/setup → open), შესვლის ფორმის ადგილას ეს ფორმა დგას: სახელი, ელფოსტა, პაროლი ორჯერ (მინ. 12). პირველი ანგარიში ადმინისტრატორი ხდება, რასაც არ უნდა ითხოვდეს; შექმნისთანავე შედის და ადმინში გადადის. თუ სხვამ უკვე შექმნა, ფორმა შესვლის ფორმას აბრუნებს. Recovery კოდი შესვლის მეორე ნაბიჯზე „Lost the phone? Use a recovery code“ ბმულით ჩნდება, abcde-fghjk ფორმით (ასოთა ზომა, ჰიფენი, სივრცე პატიებულია).</p>'
    '</div>\n'
    '    <div class="row row--2">\n'
    '      ' + frame('Set up this site · პირველი გაშვება', '1280', setup) + '\n'
    '      ' + twin('Set up this site', '1280', 'auth-setup') + '\n'
    '    </div>'
)
before_section('11', FIRST)

# ---- 15: a new owner's Overview -------------------------------------------------------------------
STEPS = ('<ol class="first">'
         '<li><span class="n">1</span><b>Create your portfolio</b><span class="sub">Its address and your name. Everything else hangs on it.</span><a class="btn btn--small btn--primary">Create it</a></li>'
         '<li><span class="n">2</span><b>Say who you are</b><span class="sub">A headline, your About, a portrait, and the faces you show: “Backend engineer”, “Filmmaker”.</span></li>'
         '<li><span class="n">3</span><b>Add your first piece of work</b><span class="sub">A title, a cover and its story; publish it when it reads well.</span></li>'
         '<li><span class="n">4</span><b>Choose who hears about visits</b><span class="sub">Email, Telegram, SMS or this browser, for feedback, CV requests and the rest.</span></li></ol>')
NEW_OWNER = adm('adm-first', 'Overview', 'Overview',
                '<p class="banner"><span>This account has no portfolio yet. Make it first; every other screen fills it in.</span><a class="btn btn--small btn--primary">Create your portfolio</a></p>'
                + ph('Overview', 'What needs you, and what happened in the last thirty days.')
                + '<div class="box"><div class="box__h"><h3>Your first steps</h3></div>' + STEPS + '</div>')
OVERVIEW = (
    '    <div class="note note--plan">'
    '<p><b>ახალი მფლობელი</b>სანამ პორტფოლიო არ არსებობს, Overview არაფერს ითვლის — ჩონჩხი სამუდამოდ ელოდებოდა იმას, რაც არ მოვა. ზემოთ ერთი წინადადება და ერთი ღილაკი (ბანერი: 12/16 შიგნით, 14 რადიუსი); ქვემოთ ოთხი დანომრილი ნაბიჯი (28px წრე mono 12.5, სათაური 15/600, ქვეხაზი 13.5 muted, რიგებს შორის 1px ხაზი, 14px ზემოთ-ქვემოთ). 560-ზე ვიწრო ეკრანზე ღილაკი ტექსტის ქვეშ ჩადის.</p>'
    '</div>\n'
    '    <div class="row row--page">\n'
    '      ' + frame('Overview · ახალი მფლობელი, პორტფოლიოს გარეშე', '1280', NEW_OWNER) + '\n'
    '    </div>\n'
    '    <div class="row row--2">\n'
    '      ' + twin('Overview · ახალი მფლობელი', '390', 'adm-first', phone=True, dark=False) + '\n'
    '      ' + twin('Overview · ახალი მფლობელი', '390', 'adm-first', phone=True) + '\n'
    '    </div>'
)
before_section('16', OVERVIEW)

# ---- 18b: a face's own words, and their translation ------------------------------------------------
FACE = ('<div class="box"><div class="box__h"><h3>AI filmmaker</h3><span class="pill">Home opens on Fullstack</span></div>'
        '<div class="row--2" style="display:grid;gap:16px">'
        + fld('Title', '“Fullstack developer”', '<input class="inp" value="AI filmmaker">')
        + fld('Link name', 'from the title until you change it', '<input class="inp" style="font-family:var(--mono)" value="ai-filmmaker">')
        + '</div>'
        + fld('Headline', 'under your name when this face is shown', '<input class="inp" value="Short films made with generative tools and a cutting room.">')
        + '<div class="row--2" style="display:grid;gap:16px">'
        + fld('Short name', 'in the face switch when the title does not fit, up to 16', '<input class="inp" value="Film">')
        + fld('Speaks to', 'orders the CV and the work for this reader', '<select class="inp"><option>A client</option></select>')
        + '</div>'
        + fld('About, for this face', 'what About says when this face is shown; empty keeps your profile’s bio',
              '<textarea class="inp inp--area">I make short films with generative tools and a cutting room: the model draws, the edit decides.</textarea>')
        + '<div class="fld"><label>Practices <span>the work this face shows, the first leading</span></label><div class="chips"><span class="chip on">Film</span><span class="chip">Motion</span><span class="chip">+ Sound</span></div></div>'
        + '</div>')
FACES = adm('adm-faces', 'Profile & history', 'Profile · Faces',
            ph('Faces', 'One portfolio, a version per reader. Each face has its title, its line, its short name, its reader and its own About.',
               '<a class="btn">Add a face</a><a class="btn btn--primary">Save the faces</a>') + FACE)
PAIRS = ('<div class="box"><div class="box__h"><h3>Profile</h3><span class="pill pill--pub">Translated</span></div>'
         '<div class="pair"><div class="pair__o"><b>AI filmmaker · headline</b>Short films made with generative tools and a cutting room.</div>'
         + fld('Its headline', 'empty keeps the original', '<input class="inp" lang="ka" value="მოკლე ფილმები გენერაციული ინსტრუმენტებით და სამონტაჟოთი.">') + '</div>'
         '<div class="pair"><div class="pair__o"><b>AI filmmaker · About</b>I make short films with generative tools and a cutting room: the model draws, the edit decides.</div>'
         + fld('Its About', 'empty keeps the original', '<textarea class="inp inp--area" lang="ka">ვქმნი მოკლე ფილმებს გენერაციული ინსტრუმენტებით: მოდელი ხატავს, მონტაჟი წყვეტს.</textarea>') + '</div>'
         '<div class="pair"><div class="pair__o"><b>Fullstack · About</b>The profile’s bio</div>'
         + fld('Its About', 'empty keeps the original', '<textarea class="inp inp--area" lang="ka"></textarea>') + '</div>'
         '</div>'
         '<div class="box"><div class="box__h"><h3>Signal Loss · the story</h3><span class="meta">8 blocks in Georgian</span></div>'
         '<p class="small muted">Starts from a copy of the original’s blocks, to be rewritten in Georgian. Pictures and films stay the same; saved on its own, under the translated title.</p>'
         '<div class="ph__a"><a class="btn btn--small btn--primary">Save the story</a><a class="btn btn--small">Remove the translated story</a></div></div>')
TRANSL = adm('adm-transl', 'Pages', 'Pages · Translations',
             ph('Translations', 'Everything the site says, in Georgian: the profile and each face, the pages, the throughlines, and each piece with its story.',
                '<select class="inp" style="width:auto"><option>Georgian (ქართული)</option></select>') + PAIRS)
FACE_NOTE = (
    '    <div class="note note--plan">'
    '<p><b>სახეები</b>თითო სახეს ახლა ექვსი რამ აქვს: სათაური, მისამართი (?as=), ხაზი, მოკლე სახელი (≤16, გადამრთველში, როცა სათაური არ ეტევა), მკითხველი (Recruiter · Engineer · Client · ყველა — CV-სა და ნამუშევრების რიგს წყვეტს) და საკუთარი About (≤2000; ცარიელი — პროფილის ბიო). About, Home-ის ლიდი და ჰიროუ ამ About-ს კითხულობენ, როცა ეს სახე არჩეულია; share link-ზე და ?as=all-ზე პროფილის ბიო რჩება.</p>'
    '<p><b>თარგმანი</b>პროფილის თარგმანი თითო სახის ხაზსა და About-საც მოიცავს (slug-ით); ცარიელი ველი ორიგინალს ტოვებს, ველი-ველ. ნამუშევრის ისტორია ბლოკებად ითარგმნება — ორიგინალის ასლიდან, ცალკე ინახება და ცალკე იშლება. ორი სვეტი: მარცხნივ ორიგინალი (mono ლეიბლი 12, ტექსტი 14 muted), მარჯვნივ ველი; 720-ზე ვიწროზე ერთი სვეტი.</p>'
    '</div>\n'
    '    <div class="row row--page">\n'
    '      ' + frame('Faces · ერთი სახე ყველა ველით', '1280', FACES) + '\n'
    '    </div>\n'
    '    <div class="row row--page">\n'
    '      ' + frame('Translations · სახის ხაზი და About ქართულად, ისტორია', '1280', TRANSL) + '\n'
    '    </div>'
)
before_section('19', FACE_NOTE)

# ---- two notes, said as the backend does it --------------------------------------------------------
old_about = 'პორტრეტი 88px ფაქტების გვერდით (ქარდის გარეშე)'
assert s.count(old_about) == 1, 'about note'
s = s.replace(old_about, 'ერთი იდენტობის ქარდი: პორტრეტი 104 (4:5, რადიუსი 10) „Now“-სა და „Status“-ის გვერდით, ქვემოთ ერთი ხაზი და „Based in“ · „Working since“ ორ სვეტად — ერთი კიდე, ერთი რადიუსი 16, არცერთი ნაწილი მეორეზე მაღალი არ არის', 1)
old = 'სახელი და ელფოსტა (ცვლილება ახალი მისამართიდან დასტურდება)'
assert s.count(old) == 1, 'account note'
s = s.replace(old, 'სახელი და ელფოსტა (ორივე აქვე იცვლება; ელფოსტას მიმდინარე პაროლი ადასტურებს, სხვა ბრაუზერები გამოდიან, ძველი აღდგენის ბმული კვდება — დასტურის წერილი არ იგზავნება)', 1)
NOTIFY = (
    '    <div class="note note--plan">'
    '<p><b>Telegram ხელით</b>„Connect by chat id instead“ — დაკეცილი, QR ნაკადის ქვეშ: საჭიროა, როცა საიტი ჯერ საჯაროდ არ ჩანს და Telegram-ის webhook ვერ აღწევს (Start არ მოდის). ციფრები, ჯგუფისა -100-ით იწყება. „Send a test“ თითო არხზე აქვე, პასუხით „Sent to 1 chat. Check it arrived.“ ან არხის საკუთარი უარით.</p>'
    '</div>'
)
before_section('18b', NOTIFY)

# ---- 20: the messages the site sends ---------------------------------------------------------------
def sample(name):
    return io.open(os.path.join(HERE, 'mail', name + '.html'), encoding='utf-8').read()

def scheme(doc, dark):
    block = re.search(r'@media \(prefers-color-scheme:dark\)\{.*?\}\}', doc, flags=re.S)
    assert block, 'the dark block'
    if dark:
        return doc.replace('@media (prefers-color-scheme:dark){', '@media all{', 1)
    return doc[:block.start()] + doc[block.end():]

HEIGHTS = {'reset': (717, 850), 'notice': (468, 492), 'reply': (503, 599), 'cv': (402, 444)}

def mail(name, dark=False, phone=False):
    doc = scheme(sample(name), dark)
    # On a phone the mail's own paper fills the screen (788 inside the 6px bezel), as a mail app shows it.
    h = max(HEIGHTS[name][1] + 24, 788) if phone else HEIGHTS[name][0] + 24
    cls = 'mailf mailf--dark' if dark else 'mailf'
    iframe = ('<iframe class="' + cls + '" title="' + name + '" scrolling="no" style="height:' + str(h) + 'px" srcdoc="'
              + htmllib.escape(doc, quote=True) + '"></iframe>')
    if phone:
        return '<div class="screen screen--phone s" style="padding:0">' + iframe + '</div>'
    return '<div class="screen s" style="padding:0">' + iframe + '</div>'

TG = ('<div class="screen s" id="msg-tg"><div class="tg">'
      '<div class="tg__head"><span class="mark">F</span><div><b>Folio</b><span>bot</span></div></div>'
      '<span class="tg__day">Today</span>'
      '<div class="tg__msg"><p><b>New feedback</b></p><p>Tamar B. (Art director) · private note<br>Contact: tamar.b@example.com</p>'
      '<p>Loved the storyboard for Signal Loss. Could we talk about a series of three for spring?</p><span class="tg__time">09:41</span></div>'
      '<div class="tg__kb"><div class="tg__row"><span class="tg__b">Reply</span></div>'
      '<div class="tg__row"><span class="tg__b">Open it in the admin <svg class="i"><use href="#i-ext"/></svg></span></div></div>'
      '<div class="tg__msg"><p><b>New feedback</b></p><p>Dato A. (Founder, Harbour Logistics) · testimonial · ★★★★★</p><p>Ten days from a whiteboard photo to something our sales team actually uses.</p><span class="tg__time">10:02</span></div>'
      '<div class="tg__kb"><div class="tg__row"><span class="tg__b">Approve</span><span class="tg__b">Reject</span><span class="tg__b">Reply</span></div>'
      '<div class="tg__row"><span class="tg__b">Open it in the admin <svg class="i"><use href="#i-ext"/></svg></span></div></div>'
      '</div></div>')
SMS = ('<div class="screen screen--phone s"><div class="sms"><span class="sms__from">+1 500 555 0006</span><span class="sms__day">Today 09:41</span>'
       '<div class="sms__msg">New feedback: Ana G. (Studio lead) - private note Contact: ana.g@example.com Your U... <a>https://onise.dev/admin/feedback/239c69b2-f3f9-40b0-a3df-968ba6b076b7</a></div>'
       '<span class="sms__n">160 / 160 · GSM-7 · 1 message</span>'
       '<div class="sms__msg" lang="ka">ახალი გამოხმაურება: თამარ ბ. - პირადი შენიშვნა მომეწონა… <a>https://onise.dev/admin/feedback/1</a></div>'
       '<span class="sms__n">70 / 70 · UCS-2 · 1 message</span></div></div>')
PUSH = ('<div class="screen s"><div class="pushes">'
        '<div class="push"><span class="push__app">F</span><span class="push__t">New feedback</span><span class="push__when">now</span>'
        '<span class="push__b">Tamar B. (Art director) · private note. Loved the storyboard for Signal Loss.</span><span class="push__host">onise.dev</span></div>'
        '<div class="push"><span class="push__app">F</span><span class="push__t">Somebody asked for your CV</span><span class="push__when">2m</span>'
        '<span class="push__b">Lena R. requested your CV and has been sent a link to it.</span><span class="push__host">onise.dev</span></div>'
        '</div></div>')

MESSAGES = '''  <!-- ===================================================== 20 -->
  <section class="d-sec" id="p20">
    <div class="d-sec__h"><span class="d-n">20</span><div><h2>შეტყობინებები — ელფოსტა · Telegram · SMS · push</h2><p>ყველაფერი, რასაც საიტი აგზავნის, ერთი ტექსტიდან: ელფოსტის HTML ნაწილი ხატავს იმავე სიტყვებს, რაც უბრალო ტექსტს აქვს (MailLayout), ამიტომ ორი ვერსია ერთმანეთს ვერ შეეწინააღმდეგება. ქვემოთ — ის, რაც verify-სერვერმა მართლა გაგზავნა: აღდგენა (EN + KA), შეტყობინება ღილაკით, პასუხი ციტატით, CV.</p></div></div>
    <div class="note note--plan"><p><b>ელფოსტა</b>ქაღალდი #F5F6F8, ერთი ქარდი 560-მდე (თეთრი, 1px #E2E4E9, რადიუსი 16, შიგნით 32; ტელეფონზე 24/20); ზემოთ ბრენდის ფილა 28px (რადიუსი 8, მელანი, თეთრი ასო 13/600) და სახელი 15/600; სათაური 22/1.3 600 (ტელეფონზე 20), ტექსტი 15/1.6, ღილაკი მელანი 12×20 შიგნით, რადიუსი 10, 15/600, ქვეშ „Or copy this address“ 12.5 faint; ციტატა raised ფონზე, მარცხნივ 3px ხაზით; ენებს შორის 1px ხაზი 28px დაშორებით, ქართული ნაწილი lang="ka"; ფუტერი 12.5 faint — „Folio · sent to …“. მუქში (კლიენტები, რომლებიც prefers-color-scheme-ს პატივს სცემენ): ქაღალდი #0B0C10, ქარდი #15171E, ღილაკი შებრუნებული. გარედან არაფერი იტვირთება — არც სურათი, არც ფონტი, არც პიქსელი.</p><p><b>წესები ტექსტიდან</b>„---“ ხაზი — ენების გამყოფი; „Label: https://…“ ცალკე აბზაცად — ღილაკი ამ წარწერით; მარტო მისამართი — ღილაკი, წარწერა გზიდან (/reset-password → „Set a new password“, /admin → „Open the admin“, /s/ → „Open the link“); „&gt; “ ხაზები — ციტატა; სხვა მისამართი წინადადებაში — ბმული. ბმული ყოველთვის აბსოლუტურია: canonical host, თუ არა — frontend-ის კონფიგურირებული მისამართი; Host header არასდროს.</p></div>
    <div class="row row--2">
      ''' + frame('აღდგენა · დესკტოპი', '600', mail('reset')) + '''
      ''' + frame('აღდგენა · დესკტოპი · მუქი', '600', mail('reset', dark=True)) + '''
    </div>
    <div class="row row--2">
      ''' + frame('შეტყობინება ღილაკით · დესკტოპი', '600', mail('notice')) + '''
      ''' + frame('პასუხი ციტატით · დესკტოპი', '600', mail('reply')) + '''
    </div>
    <div class="row row--2">
      ''' + frame('CV · ტელეფონი', '375', mail('cv', phone=True)) + '''
      ''' + frame('შეტყობინება · ტელეფონი · მუქი', '375', mail('notice', dark=True, phone=True)) + '''
    </div>
    <div class="note note--plan"><p><b>Telegram</b>HTML parse mode: სათაური მუქად, ცარიელი ხაზი, ტექსტი; feedback-ზე პასუხის ღილაკები ერთ რიგად (Approve · Reject · Reply — პირად შენიშვნას მხოლოდ Reply), ქვემოთ ცალკე რიგად „Open it in the admin“ URL-ღილაკი — მხოლოდ https საჯარო მისამართზე (localhost-ზე ბმული ტექსტში რჩება, რომ Telegram-მა უარი არ თქვას). ღილაკი 38px, რადიუსი 10. Telegram ჩავარდა — იგივე შეტყობინება ელფოსტით მიდის იმავე გავლაში.</p><p><b>SMS</b>სათაური: სიტყვები ერთ ხაზად, ბოლოს ბმული მთლიანად. GSM-7-ში 160, ქართული ასოთი (ან ·, —, „“) UCS-2 — 70; ·/—/„“ SMS-ში -/"-ით იწერება, რომ ინგლისური 160-ში დარჩეს; ორი შეტყობინება (153/67) მხოლოდ მაშინ, როცა ბმული სხვაგვარად არ ეტევა.</p><p><b>Web push</b>სათაური ≤ 40, ტექსტი ორ ხაზად, ჰოსტი mono; დაჭერა ადმინს ხსნის. მისამართი ტექსტში არ იწერება — push თავად ხსნის.</p></div>
    <div class="row row--2">
      ''' + frame('Telegram · ბოტის შეტყობინებები', '420', TG) + '''
      ''' + twin('Telegram · ბოტის შეტყობინებები', '420', 'msg-tg') + '''
    </div>
    <div class="row row--2">
      ''' + frame('SMS · ინგლისური და ქართული', '390', SMS) + '''
      ''' + frame('Web push · ბრაუზერი', '420', PUSH) + '''
    </div>
  </section>
'''
end19 = s.find('</section>', s.find('<section class="d-sec" id="p19"'))
assert end19 > 0
s = s[:end19 + len('</section>')] + '\n\n' + MESSAGES.rstrip('\n') + s[end19 + len('</section>'):]

toc = '<a href="#p19">19 ბექის ოპერაციები</a>'
assert s.count(toc) == 1
s = s.replace(toc, toc + '<a href="#p20">20 შეტყობინებები</a>', 1)

io.open(P, 'w', encoding='utf-8', newline='\n').write(s)
print('v13 applied', round(len(s.encode('utf-8')) / 1024), 'KB')
