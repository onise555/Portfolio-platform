"""v12 of the design sheet - the user's last list: the portrait card a step down the stair and
refined, pressed states that change colour, one focus ring, icon colour roles, the text hierarchy,
the two auth screens that were missing (a new password, a recovery code), the account's sessions
and erasure. Runs on template.html after v11.py."""
import io, os, re
P = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'template.html')
s = io.open(P, encoding='utf-8').read()
assert '· v11' in s and '· v12' not in s, 'v12 needs v11 applied first'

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

s = s.replace('· v11</span>', '· v12</span>', 1)

# ---- 02: the text hierarchy and what colour an icon takes ---------------------------------------
TYPE = (
    '    <div class="note note--plan">'
    '<p><b>ტექსტის იერარქია</b>პირველადი — სათაური ink 600 (h1 44 / h2 30 / h3 22), ტექსტი text 400 17/1.55; მეორეული — muted 400 15 (ქვესათაური, აღწერა, ქარდის ხაზი); მესამე — faint mono 12.5 uppercase (მეტა, თარიღი, ლეიბლი) ან faint 13 (მინიშნება ველის ქვეშ). ერთ ბლოკში სამზე მეტი დონე არასდროს. ბმული ტექსტში 600 ink, hover კობალტი; ისრიანი ბმული 15/500 კობალტი.</p>'
    '<p><b>აიქონის ფერი</b>ღილაკში და ბმულში — ტექსტის ფერი (currentColor); მეტა-ხაზსა და ფილტრის ლეიბლში — faint; ფილაში — ბრენდის ფერი (GitHub/Unity ink); ცარიელ მდგომარეობაში — muted, 24px; დეკორატიული (გამყოფი, ჩევრონი) — faint 70%. აიქონს საკუთარი ფერი არასდროს აქვს და ტექსტზე დიდი არასდროს არის: 18 ტექსტში, 20 რიგში, 22 ფილაში, 24 ჰედერსა და ცარიელ მდგომარეობაში.</p>'
    '</div>'
)
before_section('03', TYPE)

# ---- 03: pressed and focus, said once ----------------------------------------------------------
PRESS = (
    '    <div class="note note--plan">'
    '<p><b>დაჭერა</b>ყველა კონტროლი დაჭერისას ფერსაც იცვლის, არა მხოლოდ ზომას: მეორეული ღილაკი — 1px ქვემოთ, ჩრდილი ქრება, ფონი raised, კიდე control; მთავარი — 1px ქვემოთ, მელანი 10%-ით ქაღალდისკენ; ჩიპი — 0.97× და კიდე control; აიქონის ღილაკი — 0.94× და raised ფონი; ფილა — 0.94×, კიდე control, raised. ფოკუსის რგოლი ყველგან ერთი: 2px კობალტი, 2px დაშორებით, ელემენტის რადიუსით (პილზე მრგვალი, ბმულზე 6px). კიდე არასდროს არ „ქრება“ დაჭერისას — მხოლოდ მუქდება.</p>'
    '</div>'
)
before_section('04', PRESS)

# ---- 05: the stair and the portrait card ------------------------------------------------------
HERO = (
    '    <div class="note note--plan">'
    '<p><b>კიბე</b>პორტრეტის ქარდი ჰედერიდან 32px-ით ქვემოთ დგას (ტაბლეტზე 24), ტექსტის ქარდი 96-ით — საფეხური 64; ტელეფონზე ერთი ეკრანი, საფეხური არა. ორი ქარდი არასდროს ეფარება ერთმანეთს.</p>'
    '<p><b>პორტრეტის ქარდი</b>surface, 1px ხაზი, რადიუსი 16, შიგნით 8 — სურათის რადიუსი 8 (გარე რადიუსს მინუს შიდა არე), 4:5, შიდა 1px ჰეარლაინი სურათზე (8% მელანი; მუქში 6% თეთრი), რომ ღია ფოტო ქარდში არ „გაითქვიფოს“; წარწერა 12px სურათის ქვეშ — სახელი mono მარცხნივ, ქალაქი · დრო მარჯვნივ; ეს ერთადერთი ქარდია Home-ზე, რომელიც დგას (ჩრდილი). ოთხი ნიშანი ქარდის ქვეშ, 8px, 40px ფილები.</p>'
    '</div>'
)
before_section('05b', HERO)

# ---- 10: the two auth screens that were missing ----------------------------------------------
i = s.find('<div class="screen s" id="auth-sign">')
assert i > 0
sign = whole(i)
NEWPW = ('<form class="auth__card" onsubmit="return false"><span class="mark">F</span>'
         '<div><h1 class="h2">A new password</h1><p class="muted small" style="margin-top:6px">Choose one you use nowhere else. The link worked once; this page is yours for an hour.</p></div>'
         '<div class="fld"><label>New password <span>8+ characters</span></label><div class="inp--wrap"><input class="inp" type="password" style="padding-right:44px"><button class="ibtn" aria-label="Show"><svg class="i"><use href="#i-eye"/></svg></button></div></div>'
         '<div class="fld"><label>Once more</label><input class="inp" type="password"></div>'
         '<button class="btn btn--primary btn--full">Save and sign in</button>'
         '<div class="auth__links"><a>← Back to sign in</a></div></form>')
RECOV = ('<form class="auth__card" onsubmit="return false"><span class="mark">F</span>'
         '<div><h1 class="h2">Use a recovery code</h1><p class="muted small" style="margin-top:6px">One of the ten you saved when two-factor went on. Each works once; the app’s code is still the faster way.</p></div>'
         '<div class="fld"><label>Recovery code</label><input class="inp" placeholder="xxxx-xxxx-xxxx" style="font-family:var(--mono);letter-spacing:.08em"></div>'
         '<button class="btn btn--primary btn--full">Continue</button>'
         '<div class="auth__links"><a>← Back to the code</a><a>Sign in another way</a></div></form>')
def variant(new_id, form):
    out = re.sub(r'<form class="auth__card".*?</form>', lambda m: form, sign, count=1, flags=re.S)
    return out.replace('id="auth-sign"', 'id="' + new_id + '"', 1)
AUTH = (
    '    <div class="note note--plan">'
    '<p><b>ნაკადები</b>აღდგენის ბმული ერთჯერადია და ერთი საათი ცოცხლობს; ახალი პაროლის გვერდი იმავე ქარდია (ფოტო მარცხნივ, 400px ფორმა), შენახვისას პირდაპირ შედის. აღდგენის კოდი — ათიდან ერთი, თითო ერთხელ; გამოყენებული კოდი სიაში „used“-ით ჩანს (Account). Passkey — ერთი ღილაკი, ბრაუზერის დიალოგი, ფორმის გარეშე. ყველა შეცდომა ველის ქვეშ ერთი წინადადებით, რხევით; ლიმიტი — „Too many tries — wait a minute.“ Create account მხოლოდ მოწვევით ან პირველ გაშვებაზე; ვიზიტორს ანგარიში არ სჭირდება.</p>'
    '</div>\n'
    '    <div class="row row--2">\n'
    '      ' + frame('A new password · აღდგენის ბმულიდან', '1280', variant('auth-newpw', NEWPW)) + '\n'
    '      ' + frame('Recovery code · 2FA-ის ნაცვლად', '1280', variant('auth-recovery', RECOV)) + '\n'
    '    </div>'
)
before_section('11', AUTH)

# ---- 18: the account's sessions and the erasure -----------------------------------------------
anchor = '<div class="fset"><div class="fset__h"><b>Sessions</b>'
j = s.find(anchor)
assert j > 0 and s.count(anchor) == 1
sessions = whole(j)
closing = '</div></div>'
assert sessions.endswith(closing)
sessions2 = sessions[:-len(closing)] + '</div><div style="display:flex;justify-content:flex-end;padding-top:4px"><a class="btn btn--small">Sign out everywhere</a></div></div>'
ERASE = ('<div class="fset"><div class="fset__h"><b>Delete this account</b><span>Erasure, not a flag: pieces, media, feedback and the account itself are removed, and the public site goes dark</span></div>'
         '<div class="act"><div><span class="tile"><svg class="i"><use href="#i-trash"/></svg></span><div><b>Two steps, your password in the second</b><span class="sub">A seven-day grace period before the files go; an export is offered first.</span></div><a class="btn btn--small btn--danger">Delete…</a></div></div></div>')
s = s.replace(sessions, sessions2 + ERASE, 1)
ACC = (
    '    <div class="note note--plan">'
    '<p><b>Account</b>სესიები — თითო მოწყობილობა რიგად, მიმდინარე „current“-ით, ცალკე „Sign out“ და ბოლოში „Sign out everywhere“ (POST /auth/sign-out-everywhere, დადასტურებით — მიმდინარე სესიაც იხურება). ანგარიშის წაშლა — ბოლო fieldset, წითელი ღილაკი, ორი ნაბიჯი (დიალოგი → პაროლი), erasure (სტატუსი Deleted), ექსპორტის შეთავაზებით; მფლობელი საიტს „ბნელს“ ხედავს მაშინვე. 2FA — ჩართვისას ათი აღდგენის კოდი ერთხელ ჩანს, „used“ მონიშვნით მერე; გამორთვა პაროლით ან კოდით. Passkeys — სია სახელით და ბოლო გამოყენებით, წაშლა რიგიდან.</p>'
    '</div>'
)
before_section('18b', ACC)

io.open(P, 'w', encoding='utf-8', newline='\n').write(s)
print('v12 applied', round(len(s.encode('utf-8')) / 1024), 'KB')
