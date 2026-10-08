"""v9 of the design sheet: every size of a chip, a tag and a tile on every screen; the order in
which a page loads and which skeleton stands where; how things appear, how they are added and
taken away - with every number. Runs on template.html after final5.py and qp.py."""
import io, os, re
P = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'template.html')
s = io.open(P, encoding='utf-8').read()
assert '· v9' not in s, 'v9 already applied'

MARK = re.compile(r'\n  </section>\n+  <!-- =+ (\S+) ')

def before_section(num, block):
    """Inserts a block at the end of the section that precedes the marker of section `num`."""
    global s
    for m in MARK.finditer(s):
        if m.group(1) == num:
            s = s[:m.start()] + '\n' + block + s[m.start():]
            return
    raise AssertionError('section marker missing: ' + num)

ROW = '<div style="display:flex;flex-wrap:wrap;gap:10px;align-items:center">'

# ---- the key --------------------------------------------------------------------------------
s = s.replace('<span class="d-k">8 ოქტომბერი 2026 · საბოლოო ვერსია · v5</span>',
              '<span class="d-k">8 ოქტომბერი 2026 · საბოლოო ვერსია · v9</span>', 1)
assert '· v9' in s

# ---- 03 elements: the sizes, per screen ------------------------------------------------------
SIZES = (
    '    <div class="note note--plan">'
    '<p><b>ჩიპი (ფილტრი, „Viewing as“, ასისტენტის შეთავაზება)</b>დესკტოპი 36px სიმაღლე · 0 14px · 14px/500; ტაბლეტი და ტელეფონი 34px · 0 12px · 13.5px; ასისტენტის შეთავაზება 32px · 13px. რადიუსი 999, 1px კიდე, surface; არჩეული = მელანი ფონზე ქაღალდის ასო. რიცხვი ჩიპში მონო 11px, 70%. ჩიპები ყოველთვის იკეცება (gap 8), არასდროს სქროლავს.</p>'
    '<p><b>ტეგი (ქარდის მეტა, timeline, case study)</b>24px სიმაღლე · 0 9px · 12.5px/500 · რადიუსი 6 · raised ფონზე muted ასო; ტელეფონზე 22px · 0 8px · 12px. ქარდზე მაქსიმუმ 3 ტეგი, დანარჩენი ერთ „+n“ ტეგად (ელიფსისი არასდროს); timeline-ზე ყველა, იკეცება gap 6.</p>'
    '<p><b>მონო მეტა</b>12.5px uppercase .06em (ტელეფონი 11.5); წერტილის გამყოფი 8px დაშორებით; ქალაქი ≤900 იმალება.</p>'
    '<p><b>ბრენდის ფილა</b>40px / 10px რადიუსი / აიქონი 22; რიგში (experience, education) 36 / 9 / 20; სტეკში 28 / 7 / 16 კიდის გარეშე raised ფონზე; ტელეფონზე იგივე ზომები — ფილა არ მცირდება, რიგი იკეცება.</p>'
    '<p><b>ღილაკი</b>44px · 0 18px · 15px/500 · რადიუსი 10; პატარა 36 · 0 14 · 14px · რადიუსი 9; აიქონის 44×44 / 36×36; ჰიროზე ტელეფონზე ორი ღილაკი 50/50 სრული სიგანით, სამი — ერთმანეთის ქვეშ.</p>'
    '<p><b>უნარის ფილა</b>padding 9px 10px · რადიუსი 12 · სახელი 14.5/600 · დონე მონო 11px; დესკტოპი 3 სვეტი, ქარდში 2, ტელეფონზე 2 (სახელი იკეცება, არ იჭრება).</p>'
    '<p><b>ველი</b>44px · 0 12px · 15px · რადიუსი 10; შეცდომა: წითელი კიდე + ერთი წინადადება ქვეშ 13px, ადგილი (20px) წინასწარ დატოვებული, რომ არაფერი ხტებოდეს.</p>'
    '</div>\n'
    '    <div class="row--2 row">\n'
    '      <div class="frame"><span class="frame__c"><span>ჩიპი · ტეგი · ფილა · დესკტოპი</span><span>1280</span></span><div class="screen s"><div class="wrap" style="padding-block:28px;display:grid;gap:18px">'
    '<div class="chips"><a class="chip on">All <small>7</small></a><a class="chip">Code <small>3</small></a><a class="chip">Film <small>2</small></a><a class="chip">Game</a><a class="chip">Design</a><a class="chip">Open source</a><a class="chip">Client work</a></div>'
    '<div class="tl__b"><div class="tags"><span class="tag">.NET 8</span><span class="tag">Angular</span><span class="tag">PostgreSQL</span><span class="tag">+2</span></div></div>'
    + ROW + '<span class="tile"><svg class="i"><use href="#b-dotnet"/></svg></span><span class="tile"><svg class="i"><use href="#b-angular"/></svg></span><span class="tile tile--s"><svg class="i"><use href="#b-github"/></svg></span><span class="meta">Backend <i>·</i> 2024 <i>·</i> Lumen Studio</span></div>'
    '</div></div></div>\n'
    '      <div class="frame"><span class="frame__c"><span>ჩიპი · ტეგი · ფილა · ტელეფონი</span><span>390</span></span><div class="screen screen--phone s"><div class="wrap" style="padding-block:20px;display:grid;gap:16px">'
    '<div class="chips"><a class="chip on">All <small>7</small></a><a class="chip">Code <small>3</small></a><a class="chip">Film <small>2</small></a><a class="chip">Game</a><a class="chip">Design</a><a class="chip">Open source</a></div>'
    '<div class="tl__b"><div class="tags"><span class="tag">.NET 8</span><span class="tag">Angular</span><span class="tag">PostgreSQL</span><span class="tag">+2</span></div></div>'
    + ROW + '<span class="tile"><svg class="i"><use href="#b-dotnet"/></svg></span><span class="tile"><svg class="i"><use href="#b-angular"/></svg></span><span class="tile tile--s"><svg class="i"><use href="#b-github"/></svg></span><span class="meta">Backend <i>·</i> 2024</span></div>'
    '</div></div></div>\n'
    '    </div>'
)
before_section('04', SIZES)

# ---- 04 navigation: what the backend decides --------------------------------------------------
NAV = (
    '    <div class="note note--plan">'
    '<p><b>სახელი</b>ჰედერში <code>siteName</code>, თუ მფლობელმა დაწერა; სხვაგვარად <code>fullName</code>. ტელეფონზე მხოლოდ სახელი.</p>'
    '<p><b>კუნძული</b>Work · About · Contact, პლუს <code>showInHeader</code> გვერდებიდან მაქსიმუმ ორი (რიგით); დანარჩენი ტელეფონის ფურცელშია და ფუტერში. ბმულები იკეცება არასდროს — ზედმეტი ფურცელში მიდის.</p>'
    '<p><b>სახეები</b>მხოლოდ თუ ერთზე მეტია (<code>professions</code>); ერთი სახე = კონტროლის გარეშე. ენები მხოლოდ თუ <code>translations</code> ცარიელი არ არის.</p>'
    '<p><b>ძებნა ⌘K</b>დესკტოპზე კუნძულის მარჯვნივ „/“-ით იხსნება (ღილაკი არ არის); ტელეფონის ფურცელში „Search“ რიგი ზედა ბმულების ქვეშ.</p>'
    '<p><b>Skip link</b>„Skip to content“ — პირველი ფოკუსირებადი ელემენტი, ჩანს მხოლოდ ფოკუსზე, 44px, მელნის ფონზე.</p>'
    '<p><b>მფლობელი შესულია</b>ფუტერის ქვედა ხაზზე „Admin“ ბმული და ტელეფონის ფურცლის ბოლოში; კუნძულში არასდროს. „Throughlines“ ფუტერში მხოლოდ თუ ≥1 არსებობს; „CV“ ყოველთვის.</p>'
    '</div>'
)
before_section('05', NAV)

# ---- 05b assistant: the actions a visitor confirms ---------------------------------------------
ASSIST = (
    '    <div class="note note--plan">'
    '<p><b>შეთავაზებული მოქმედება</b>როცა ასისტენტი რამეს სთავაზობს (CV-ის გაგზავნა, ზარის დაჯავშნა), ბაბლის ქვეშ ქარდი: სათაური 15/600, ერთი ხაზი რას იზამს, ორი პატარა ღილაკი — „Confirm“ (მელანი) და „Not now“ (ghost). Confirm-ზე ქარდი ✓-ით იკეტება, 160ms; Reject-ზე ქრება 120ms. ბექი: <code>POST /conversations/{id}/confirm</code> · <code>/reject</code>.</p>'
    '<p><b>ადამიანთან გადაცემა</b>სამ შეკითხვაზე პასუხის გარეშე ან „talk to Onise“-ზე: რიგი „Leave your email — Onise answers“ ველით და ღილაკით; გაგზავნის მერე ბაბლი „Handed off ✓, usually within a day“. ბექი: <code>POST /conversations/{id}/handoff</code>; მფლობელი Conversations-ში ხედავს.</p>'
    '<p><b>საწყისი კითხვები</b>ცარიელ ჩატში 3–4 ჩიპი <code>GET …/assistant/suggestions</code>-დან (უახლესი როლი, უახლესი ნამუშევარი, ხელმისაწვდომობა, მეორე სახე); დაჭერა კითხვას აგზავნის.</p>'
    '</div>'
)
before_section('06', ASSIST)

# ---- 11 states & motion: load order, appearance, adding and taking away -----------------------
LOAD = (
    '    <div class="note note--plan">'
    '<p><b>პირველი ჩატვირთვა — SSR</b>ყოველი საჯარო გვერდი სერვერიდან მზად მოდის: ჰედერი, ტექსტი, ბადე, ფუტერი ერთ HTML-ში; ჩონჩხი არ ჩანს, ჰიდრაცია არ ციმციმებს. ზედა სურათი eager + fetchpriority high; დანარჩენი lazy. ვიდეო — პოსტერი ჯერ, ფაილი მხოლოდ ეკრანში და ნებართვით.</p>'
    '<p><b>სურათი</b>ჯერ blur-up (placeholder, საშუალო ფერი), ფაილი ჩატვირთვისას 200ms-ში ზემოდან ჩნდება; ქარდი ზომას წინასწარ იცის (width/height, aspect), ამიტომ არაფერი ხტება. ვერ ჩატვირთული სურათი — raised ფონი და ალტ-ტექსტი 13px, კიდის გარეშე.</p>'
    '<p><b>კლიენტური ნავიგაცია</b>View Transition 240ms; ახალი გვერდი თავისი ჩონჩხით, იმავე ზომებში; ერთი მოთხოვნა — ერთი ჩონჩხი; მონაცემი რომ მოვა, შიგთავსი 200ms-ში (opacity), გადაადგილების გარეშე.</p>'
    '<p><b>ჩონჩხი სექციებით</b>Home ჰირო: პორტრეტი 4:5 ბლოკი + სამი ხაზი (46/46/19) + ორი 44px ბლოკი; რგოლი: სცენა 300 + წარწერის ორი ხაზი; ბენტოს ქარდი: ჩარჩო + სამი ხაზი. Work: ყდა 3:2 + ორი ხაზი × 6. Case study: ყდა 16:9 + რელსის ხუთი ხაზი. About: რიგი = ფილა 36 + ორი ხაზი × 4. Admin სია: 5 რიგი 48px.</p>'
    '<p><b>რიგი</b>ჰედერი და ფუტერი არასდროს ელოდება (ბექიდან ერთხელ, cache); მერე გვერდის ტექსტი, მერე მედია; „How this site is built“ და testimonials ბოლოს. 2 წამზე მეტი — ჩონჩხი რჩება, 8 წამზე — „The work could not be read just now“ + Try again.</p>'
    '</div>\n'
    '    <div class="note note--plan">'
    '<p><b>გამოჩენა სქროლზე</b>ეკრანის ქვემოთ სექცია 12%-ზე ჩნდება: opacity 0→1 და 8px ზემოთ, 240ms cubic(.2,0,0,1), ერთხელ. სიაში (ქარდები, რიგები, ფილები) შვილები 40ms-იანი დაგვიანებით, მაქსიმუმ 6 — დანარჩენი ერთად. ჰირო და ზედა ნახევარი არასდროს — უკვე ჩანს. ინტერაქცია ანიმაციას არ ელოდება.</p>'
    '<p><b>reduced-motion</b>ტრანსფორმი არა, opacity 120ms; რგოლი სტატიკური ბადე; ფილმი პოსტერით; ღამე ქვემოდან არ ამოდის — უბრალოდ იცვლება.</p>'
    '<p><b>ფილტრი Work-ზე</b>ჩიპზე დაჭერა: წასული ქარდები 120ms-ში ქრება და იკეცება, დარჩენილი ახალ ადგილზე FLIP-ით 240ms გადადის, ახალი 200ms-ში 4px ქვემოდან ჩნდება; რიცხვი ჩიპში მაშინვე იცვლება; URL ?discipline= იწერება.</p>'
    '<p><b>„Load more“ და გვერდები</b>დამატებული ქარდები 40ms-იანი დაგვიანებით ქვემოთ ემატება; ღილაკი 300ms „busy“-ს აჩვენებს; სქროლი არ ინძრევა.</p>'
    '<p><b>ჩატი და ტოსტი</b>ახალი ბაბლი 6px ქვემოდან 160ms; „ფიქრობს“ სამი წერტილი 1.2s; ტოსტი ქვემოდან 200ms, 3 წამში ქრება; „Link copied“ ღილაკის ტექსტი 1.5 წამით იცვლება.</p>'
    '<p><b>ადმინი — დამატება / წაშლა</b>ახალი რიგი 6px-ით ზემოდან 160ms და raised ფონი 600ms-ში surface-ზე ბრუნდება; წაშლილი რიგი 200ms-ში იკეცება; შენახვის შენიშვნა 150ms-ში ჩნდება, 3 წამში ქრება; „Unsaved“ წერტილი მაშინვე; შეცდომა ველის ქვეშ ადგილზე, გადაადგილების გარეშე; გადაადგილება Up/Down — რიგები FLIP 240ms.</p>'
    '</div>\n'
    '    <div class="cov-wrap"><table class="cov"><thead><tr><th>ms</th><th>რა</th><th>მრუდი</th></tr></thead><tbody>'
    '<tr><td>100</td><td>ღილაკზე დაჭერა (1px ქვემოთ)</td><td>linear</td></tr>'
    '<tr><td>120</td><td>ჩიპზე დაჭერა 0.97×; ქარდის/რიგის გაქრობა; reduced-motion opacity</td><td>ease-out</td></tr>'
    '<tr><td>150</td><td>ფერი და კიდე hover-ზე; შენიშვნის გამოჩენა</td><td>ease-out</td></tr>'
    '<tr><td>160</td><td>ბაბლი; ადმინის ახალი რიგი; ქარდის დახურვა ✓-ით</td><td>cubic(.2,0,0,1)</td></tr>'
    '<tr><td>200</td><td>შიგთავსი ჩონჩხის ადგილას; სურათი blur-up-ის მერე; ტოსტი; ახალი ქარდი ფილტრის მერე</td><td>ease-out</td></tr>'
    '<tr><td>240</td><td>გვერდის გადასვლა; გამოჩენა სქროლზე; FLIP გადაადგილება; ველის რხევა</td><td>cubic(.2,0,0,1)</td></tr>'
    '<tr><td>280 · 300</td><td>ტელეფონის ფურცელი ზემოდან · კუნძულის პილი</td><td>cubic(.2,0,0,1)</td></tr>'
    '<tr><td>450</td><td>თემის აიქონის 180° ბრუნვა</td><td>cubic(.2,0,0,1)</td></tr>'
    '<tr><td>600</td><td>ყდა hover-ზე 1.03×; შესვლის ქარდის ტრიალი; ახალი რიგის ფონის დაბრუნება</td><td>cubic(.2,0,0,1)</td></tr>'
    '<tr><td>720</td><td>ღამე ქვემოდან დახრილი კიდით</td><td>cubic(.2,0,0,1)</td></tr>'
    '<tr><td>800</td><td>რგოლის ერთი საფეხური</td><td>cubic(.2,0,0,1)</td></tr>'
    '<tr><td>1400</td><td>ჩონჩხის shimmer (უწყვეტი)</td><td>linear</td></tr>'
    '</tbody></table></div>'
)
before_section('12', LOAD)

# ---- 16 admin media: the three video things and the alt-text sentence ---------------------------
MEDIA = (
    '    <div class="note note--plan">'
    '<p><b>Media · ვიდეო</b>დეტალების ეკრანზე ვიდეოს სამი რამ აქვს: პოსტერი (ბიბლიოთეკიდან ან „Make this frame the poster“ — პაუზაზე გაჩერებული კადრი ბრაუზერში იხატება და ატვირთულ სურათად ინახება), სუბტიტრები (WebVTT, ენაზე ერთი, სია Open/Remove-ით, ფორმა: ენა · ლეიბლი · ფაილი) და „Runs for“. ბექი: <code>PUT /media/{id}/poster</code>, <code>POST/DELETE /media/{id}/captions</code>.</p>'
    '<p><b>ატვირთვა 200 MB-მდე</b>20 MB-ზე დიდი ფაილი ნაწილებად მიდის (8 MB); ღილაკი „Uploading 3 of 12“-ს წერს; წყვეტაზე იგივე ფაილის ხელახლა არჩევა იქიდან აგრძელებს, სადაც გაჩერდა; ბექი: <code>POST /media/uploads</code> → <code>PUT …/parts/{i}</code> → <code>POST …/complete</code>.</p>'
    '<p><b>ალტ-ტექსტი</b>„Suggest a sentence“ ღილაკი (<code>GET /media/{id}/alt-text/suggestion</code>) წინადადებას ველში სვამს, მფლობელი ასწორებს და ინახავს; სურათი ალტ-ტექსტის გარეშე არ ინახება — ეს ბექის წესია და ფორმაც ასე ამბობს.</p>'
    '</div>'
)
before_section('17', MEDIA)

assert s.count('<section class="d-sec"') == s.count('\n  </section>'), 'a section is not closed once'
io.open(P, 'w', encoding='utf-8', newline='\n').write(s)
print('v9 applied', len(s) // 1024, 'KB')
