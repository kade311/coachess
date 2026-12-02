"""Builds Coachess seed content (seed.json) and renders all seed images/documents.

Usage: python build_seed_assets.py <output-seed-data-folder>
"""
import json
import os
import random
import sys

from PIL import Image, ImageDraw, ImageFont

PALETTE = ["#2E5E4E", "#3B6EA5", "#8C4A2F", "#5B4B8A", "#2F7F86", "#7A5C2E", "#4A6B2F", "#8A3B5B", "#35506B", "#6B3E26"]

COUNTRIES = [
    ("Bosna i Hercegovina", "BA"), ("Hrvatska", "HR"), ("Srbija", "RS"), ("Crna Gora", "ME"), ("Slovenija", "SI"),
    ("Sjeverna Makedonija", "MK"), ("Njemačka", "DE"), ("Austrija", "AT"), ("Švicarska", "CH"), ("Norveška", "NO"),
    ("Indija", "IN"), ("Sjedinjene Američke Države", "US")
]

FIDE_TITLES = [
    ("Grandmaster", "GM"), ("International Master", "IM"), ("FIDE Master", "FM"), ("Candidate Master", "CM"),
    ("Woman Grandmaster", "WGM"), ("Woman International Master", "WIM"), ("Woman FIDE Master", "WFM"), ("National Master", "NM")
]

SPECIALIZATIONS = ["Otvaranja", "Srednja igra", "Završnice", "Taktika", "Poziciona igra"]

THEMES = [
    ("MateIn1", "Mat u 1", "Pronađi potez koji odmah matira."),
    ("MateIn2", "Mat u 2", "Forsirani mat u dva poteza."),
    ("BackRankMate", "Mat na zadnjem redu", "Kralj zarobljen vlastitim pješacima na osnovnom redu."),
    ("Fork", "Viljuška", "Jedna figura istovremeno napada dvije ili više protivničkih figura."),
    ("Pin", "Vezivanje", "Figura ne smije da se pomjeri jer bi otkrila vrijedniju figuru iza sebe."),
    ("Skewer", "Ražanj", "Napad na vrijedniju figuru koja se mora skloniti i otkriti figuru iza sebe."),
    ("DiscoveredAttack", "Otkriveni napad", "Pomjeranjem jedne figure otkriva se napad druge."),
    ("HangingPiece", "Nebranjena figura", "Uzimanje figure koju protivnik nije zaštitio."),
    ("RookEndgame", "Topovska završnica", "Tehnika i taktika u završnicama sa topovima."),
    ("PawnEndgame", "Pješačka završnica", "Opozicija, pravilo kvadrata i proboji pješaka.")
]

CATEGORIES = ["Otvaranja", "Srednja igra", "Završnice", "Taktika"]
FORMATS = [("Švicarski sistem", "Igrači sličnog broja bodova se uparuju svako kolo."), ("Round Robin", "Svaki igrač igra protiv svakog."),
           ("Arena", "Neprekidno uparivanje u zadanom vremenu."), ("Knockout", "Eliminacioni sistem – poraženi ispadaju.")]
DOC_TYPES = [("FIDE certifikat o tituli", "FIDE"), ("Lični dokument", "ID"), ("Trenerska licenca", "LIC")]
TIME_CONTROLS = [("Bullet 1+0", 1, 1, 0), ("Bullet 2+1", 1, 2, 1), ("Blitz 3+0", 2, 3, 0), ("Blitz 3+2", 2, 3, 2), ("Blitz 5+0", 2, 5, 0),
                 ("Rapid 10+0", 3, 10, 0), ("Rapid 15+10", 3, 15, 10), ("Classical 30+0", 4, 30, 0), ("Classical 90+30", 4, 90, 30)]
PLANS = [("Premium mjesečni", 1, 999, "Neograničene zagonetke, sve video lekcije i premium turniri – naplata svakog mjeseca."),
         ("Premium godišnji", 2, 7999, "Sve Premium pogodnosti uz uštedu od 33% – jednokratna godišnja naplata.")]

FIRST = ["Amar", "Lejla", "Emir", "Ajla", "Haris", "Amina", "Tarik", "Sara", "Kenan", "Nejra", "Adnan", "Merima", "Dino", "Lamija", "Faruk",
         "Ema", "Mirza", "Selma", "Eldar", "Hana", "Damir", "Iman", "Benjamin", "Alma", "Vedad", "Dženana", "Nedim", "Belma", "Armin", "Una",
         "Luka", "Ivana", "Marko", "Petra", "Nikola", "Ana", "Stefan", "Mia", "Filip", "Lana"]
LAST = ["Hodžić", "Begić", "Delić", "Mehić", "Kovačević", "Hadžić", "Imamović", "Osmanović", "Šehić", "Alić", "Mujić", "Ramić", "Husić",
        "Jusić", "Karić", "Selimović", "Bašić", "Omerović", "Halilović", "Mušić", "Babić", "Jurić", "Petrović", "Marić", "Novak", "Horvat",
        "Kos", "Vuković", "Popović", "Kurtović", "Zukić", "Topić", "Smajić", "Avdić", "Crnkić", "Ibrić", "Sarić", "Lukić", "Perić", "Tomić"]


def build_users(rng):
    users = [
        {"username": "desktop", "first": "Admir", "last": "Administrator", "email": "desktop@coachess.ba", "country": "BA", "roles": ["Admin"], "rating": 1500, "skill": 1500},
        {"username": "mobile", "first": "Kadir", "last": "Igrač", "email": "mobile@coachess.ba", "country": "BA", "roles": ["Player"], "rating": 1480, "skill": 1450,
         "weakTheme": "RookEndgame", "weakPhase": "Endgame"},
        {"username": "coach", "first": "Ivan", "last": "Sokolov", "email": "coach@coachess.ba", "country": "BA", "roles": ["Player", "Coach"], "rating": 2480, "skill": 2300,
         "coach": {"title": "GM", "fideId": "14400011", "fideRating": 2580, "years": 18, "specialization": "Završnice", "price": 4500, "status": "Approved",
                   "bio": "Velemajstor sa preko 18 godina trenerskog iskustva. Specijaliziran za završnice i pripremu otvaranja za takmičare do 2200.",
                   "methodology": "Svaki trening počinje analizom vaših partija, nakon čega gradimo plan rada kroz tematske pozicije i domaće zadatke.",
                   "competitive": "Višestruki prvak BiH, olimpijski reprezentativac, pobjednik međunarodnih open turnira."}},
    ]
    coaches = [
        ("Elena", "Kovač", "HR", "IM", "24611022", 2390, 9, "Otvaranja", 3500, "Approved", "Internacionalni majstor koji pomaže igračima da izgrade solidan repertoar otvaranja."),
        ("Mehmed", "Šabanović", "BA", "FM", "14402020", 2310, 12, "Taktika", 2500, "Approved", "FIDE majstor fokusiran na taktičku oštrinu i računanje varijanti."),
        ("Ana", "Petrović", "RS", "WGM", "945021", 2340, 7, "Poziciona igra", 3000, "Approved", "Ženski velemajstor – strateško planiranje i razumijevanje pješačkih struktura."),
        ("Jonas", "Berg", "NO", "GM", "1504070", 2550, 15, "Srednja igra", 6000, "Approved", "Velemajstor iz Norveške, radi sa juniorima i odraslima na dinamičkoj srednjoj igri."),
        ("Rahul", "Mehta", "IN", "IM", "5003001", 2420, 6, "Taktika", 2000, "Approved", "Brzi i dinamični treninzi taktike za blitz i rapid igrače."),
        ("Selma", "Hadžiabdić", "BA", "WIM", "14405050", 2210, 5, "Završnice", 2200, "Pending", "Trenerica sa iskustvom u šahovskim školama, fokus na završnice."),
        ("Marko", "Vidović", "ME", "FM", "907070", 2290, 4, "Otvaranja", 2400, "Pending", "Mladi FIDE majstor specijaliziran za sicilijansku odbranu."),
        ("Damir", "Lončar", "HR", "CM", "1402030", 2150, 3, "Taktika", 1500, "Rejected", "Kandidat majstor sa iskustvom u online podučavanju."),
    ]
    for i, (first, last, country, title, fide_id, fide, years, spec, price, status, bio) in enumerate(coaches):
        users.append({
            "username": (first + "." + last).lower().replace("š", "s").replace("ž", "z").replace("ć", "c").replace("č", "c").replace("đ", "d"),
            "first": first, "last": last, "email": f"{first.lower()}.{i}@coachess.ba".replace("š", "s"), "country": country,
            "roles": ["Player", "Coach"] if status == "Approved" else ["Player"], "rating": fide - 60, "skill": fide - 150,
            "coach": {"title": title, "fideId": fide_id, "fideRating": fide, "years": years, "specialization": spec, "price": price, "status": status, "bio": bio + " Radim individualno i u manjim grupama, uz jasan plan napretka.",
                      "methodology": "Kombinacija analize partija, tematskih pozicija i praktične igre sa komentarima.",
                      "competitive": "Učesnik brojnih međunarodnih turnira i ekipnih prvenstava.",
                      "rejection": "Dostavljeni FIDE certifikat nije čitljiv. Molimo pošaljite jasniju kopiju dokumenta." if status == "Rejected" else None}
        })
    countries = [c[1] for c in COUNTRIES[:6]]
    for i in range(40):
        first, last = FIRST[i], LAST[i]
        skill = int(max(800, min(2300, rng.gauss(1450, 280))))
        users.append({
            "username": (first[:1] + last).lower().replace("š", "s").replace("ž", "z").replace("ć", "c").replace("č", "c").replace("đ", "d") + str(10 + i),
            "first": first, "last": last, "email": f"igrac{i + 1}@coachess.ba", "country": rng.choice(countries), "roles": ["Player"],
            "rating": int(skill + rng.gauss(0, 60)), "skill": skill, "premium": i % 6 == 0
        })
    return users


VIDEOS = [
    ("Lucena pozicija bez tajni", "Završnice", "coach", 18, True, "RookEndgame", "Endgame", "rook endgame lucena position"),
    ("Philidorova odbrana u topovskim završnicama", "Završnice", "coach", 22, False, "RookEndgame", "Endgame", "philidor position rook endgame"),
    ("Opozicija i pravilo kvadrata", "Završnice", "selma.hadziabdic", 14, False, "PawnEndgame", "Endgame", "king opposition pawn endgame"),
    ("Sicilijanska Najdorf – osnovni planovi", "Otvaranja", "elena.kovac", 27, True, None, "Opening", "sicilian najdorf plans"),
    ("Londonski sistem za klupske igrače", "Otvaranja", "elena.kovac", 19, False, None, "Opening", "london system chess"),
    ("Viljuške skakača – 20 primjera", "Taktika", "mehmed.sabanovic", 16, False, "Fork", "Middlegame", "knight fork chess tactics"),
    ("Vezivanja i kako ih iskoristiti", "Taktika", "mehmed.sabanovic", 21, True, "Pin", "Middlegame", "chess pin tactics"),
    ("Ražanj: taktika koju svi zaborave", "Taktika", "rahul.mehta", 12, False, "Skewer", "Middlegame", "chess skewer tactic"),
    ("Mat na zadnjem redu – prepoznaj opasnost", "Taktika", "rahul.mehta", 11, False, "BackRankMate", "Middlegame", "back rank mate chess"),
    ("Planiranje u srednjoj igri", "Srednja igra", "jonas.berg", 31, True, None, "Middlegame", "chess middlegame planning"),
    ("Pješačke strukture: izolovani pješak", "Srednja igra", "ana.petrovic", 24, True, None, "Middlegame", "isolated queen pawn chess"),
    ("Otkriveni napadi u praksi", "Taktika", "jonas.berg", 15, False, "DiscoveredAttack", "Middlegame", "discovered attack chess"),
    ("Kako ne gubiti figure u blitzu", "Taktika", None, 10, False, "HangingPiece", "Middlegame", "how to stop blundering pieces chess"),
    ("Matni motivi: mat u dva", "Taktika", None, 13, False, "MateIn2", "Middlegame", "mate in two chess patterns"),
]

COURSES = [
    ("Topovske završnice od nule", "Završnice", 2, True, "coach", "RookEndgame", "Endgame", [
        ("Aktivnost topa", "U topovskim završnicama aktivan top vrijedi često više od pješaka. Top iza slobodnog pješaka je najjači.", "8/8/4k3/8/3P4/8/3R4/3K4 w - - 0 1"),
        ("Lucena pozicija", "Lucena pozicija je ključna dobijena pozicija – gradi se 'most' topom na četvrtom redu.", "1K1k4/1P6/8/8/8/8/r7/2R5 w - - 0 1"),
        ("Philidorova odbrana", "Branilac drži top na šestom redu dok pješak ne napreduje, a zatim napada s leđa.", "4k3/8/r7/4P3/4K3/8/8/1R6 b - - 0 1"),
        ("Odsjecanje kralja", "Odsjecanje protivničkog kralja od pješaka po liniji ili redu odlučuje mnoge završnice.", "8/8/8/3k4/R7/8/4P3/4K3 w - - 0 1")]),
    ("Taktički osnovni kurs", "Taktika", 1, False, "mehmed.sabanovic", "Fork", "Middlegame", [
        ("Viljuška", "Viljuška je napad jedne figure na dvije protivničke figure istovremeno.", "r3k3/8/8/8/8/8/8/4K1N1 w - - 0 1"),
        ("Vezivanje", "Vezana figura ne može se pomjeriti bez gubitka materijala iza nje.", "4k3/4r3/8/8/8/8/4R3/4K3 w - - 0 1"),
        ("Ražanj", "Ražanj je obrnuto vezivanje – napadnuta vrijednija figura se mora skloniti.", "8/8/8/3k4/8/8/8/R3K2q w - - 0 1")]),
    ("Repertoar za bijele: Londonski sistem", "Otvaranja", 2, True, "elena.kovac", None, "Opening", [
        ("Postavka figura", "Lovac na f4, pješaci na d4-e3-c3 i skakač na f3 čine stabilnu postavku.", "rnbqkbnr/ppp1pppp/8/3p4/3P1B2/8/PPP1PPPP/RN1QKBNR b KQkq - 1 2"),
        ("Napad na kraljevom krilu", "Skakač na e5 i pješak f4 često vode do jakog napada.", None),
        ("Tipične greške", "Prerano izvođenje dame i zanemarivanje razvoja su najčešće greške.", None)]),
    ("Srednja igra: planovi i strukture", "Srednja igra", 3, True, "jonas.berg", None, "Middlegame", [
        ("Procjena pozicije", "Procijenite sigurnost kralja, aktivnost figura i pješačku strukturu prije izbora plana.", None),
        ("Manjinski napad", "Napad manjinom pješaka na kraljičinom krilu stvara slabosti protivniku.", None),
        ("Dobri i loši lovci", "Lovac ograničen vlastitim pješacima je pasivan – razmijenite ga ili oslobodite.", None)]),
    ("Pješačke završnice", "Završnice", 1, False, "coach", "PawnEndgame", "Endgame", [
        ("Pravilo kvadrata", "Kralj stiže slobodnog pješaka ako može ući u njegov kvadrat.", "8/8/8/8/1p6/8/8/6K1 w - - 0 1"),
        ("Opozicija", "Kraljevi na rastojanju jednog polja – strana koja nije na potezu ima opoziciju.", "8/8/8/4k3/8/4K3/4P3/8 w - - 0 1"),
        ("Proboj", "Tri pješaka protiv tri mogu stvoriti slobodnog pješaka žrtvom.", "8/ppp5/8/PPP5/8/8/8/k6K w - - 0 1")]),
    ("Brza taktika za blitz", "Taktika", 2, False, "rahul.mehta", "HangingPiece", "Middlegame", [
        ("Provjeri svaki potez", "Prije svakog poteza provjerite šahove, uzimanja i prijetnje.", None),
        ("Nebranjene figure", "Gubitak nebranjene figure je najčešći uzrok poraza u blitzu.", None)]),
]

CLUBS = [
    ("ŠK Mostar Online", "BA", "coach", "Online zajednica šahista iz Mostara i okoline – sedmični turniri, analize i druženje.",
     [("Sedmični blitz turnir", "Svakog petka u 20:00 igramo Blitz 3+2. Prijave u aplikaciji!"),
      ("Analiza prvenstva kluba", "Objavili smo komentarisane partije sa klupskog prvenstva. Pogledajte i komentarišite.")],
     [("Klupski blitz petak", "Arena turnir za članove kluba", 5, "Online", 40), ("Simultanka sa velemajstorom", "GM Ivan Sokolov igra simultanku protiv 20 članova", 12, "Mostar, Hotel Bristol", 20)]),
    ("Sarajevo Chess Society", "BA", "jonas.berg", "Klub za igrače svih nivoa sa fokusom na klasični šah i edukaciju.",
     [("Novi ciklus predavanja", "Počinje ciklus predavanja o srednjoj igri sa GM Jonasom Bergom.")],
     [("Predavanje: Planiranje", "Interaktivno predavanje o planiranju u srednjoj igri", 9, "Online", 50)]),
    ("Balkan Tactics Club", "HR", "mehmed.sabanovic", "Svakodnevne taktičke zagonetke i takmičenja u brzom rješavanju.",
     [("Zagonetka sedmice", "Riješite novu klupsku zagonetku i podijelite rješenje u komentarima.")],
     [("Puzzle Rush izazov", "Ko riješi najviše zagonetki za 3 minute?", 3, "Online", None)]),
]

TOURNAMENTS = [
    ("Coachess Winter Open", "Švicarski sistem", "Rapid 15+10", 7, 64, 1000, 50000, 14, "Open", False, "Najveći zimski online open turnir Coachess zajednice."),
    ("Blitz Arena Petkom", "Arena", "Blitz 3+2", 1, 200, 0, 0, 3, "Open", False, "Besplatna sedmična blitz arena."),
    ("Premium Masters Cup", "Round Robin", "Classical 90+30", 9, 10, 2500, 100000, 30, "Open", True, "Zatvoreni turnir sa besplatnim ulazom za Premium članove."),
    ("Bullet Knockout", "Knockout", "Bullet 1+0", 6, 64, 500, 20000, 2, "InProgress", False, "Eliminacioni bullet turnir."),
    ("Jesenji Rapid Kup", "Švicarski sistem", "Rapid 10+0", 7, 48, 800, 25000, -40, "Completed", False, "Jesenji rapid turnir sa 7 kola."),
    ("Ljetni Classical Open", "Švicarski sistem", "Classical 30+0", 5, 32, 1500, 30000, -120, "Completed", False, "Ljetni turnir klasičnog šaha."),
    ("Proljetni turnir (priprema)", "Round Robin", "Rapid 15+10", 7, 8, 1200, 15000, 60, "Draft", False, "Turnir u pripremi – još nije objavljen."),
]


def font(size, bold=True):
    for name in (["arialbd.ttf", "DejaVuSans-Bold.ttf"] if bold else ["arial.ttf", "DejaVuSans.ttf"]):
        try:
            return ImageFont.truetype(name, size)
        except OSError:
            continue
    return ImageFont.load_default()


def board_pattern(draw, x0, y0, size, light="#EEEED2", dark="#769656"):
    sq = size // 8
    for r in range(8):
        for c in range(8):
            draw.rectangle([x0 + c * sq, y0 + r * sq, x0 + (c + 1) * sq, y0 + (r + 1) * sq], fill=light if (r + c) % 2 == 0 else dark)


def avatar(path, first, last, color):
    img = Image.new("RGB", (256, 256), color)
    d = ImageDraw.Draw(img)
    d.ellipse([18, 18, 238, 238], outline="#FFFFFF", width=6)
    text = (first[:1] + last[:1]).upper()
    f = font(96)
    w, h = d.textbbox((0, 0), text, font=f)[2:]
    d.text(((256 - w) / 2, (256 - h) / 2 - 10), text, font=f, fill="#FFFFFF")
    img.save(path, "PNG")


def banner(path, title, subtitle, color, size=(640, 360)):
    img = Image.new("RGB", size, color)
    d = ImageDraw.Draw(img)
    board_pattern(d, size[0] - size[1] + 20, 20, size[1] - 40)
    d.rectangle([0, 0, size[0] - size[1] + 10, size[1]], fill=color)
    words, lines, line = title.split(), [], ""
    for w in words:
        if len(line + " " + w) > 18:
            lines.append(line)
            line = w
        else:
            line = (line + " " + w).strip()
    lines.append(line)
    y = 40
    for l in lines[:4]:
        d.text((28, y), l, font=font(34), fill="#FFFFFF")
        y += 44
    d.text((28, size[1] - 60), subtitle, font=font(22, False), fill="#E8E8E8")
    img.save(path, "PNG")


def logo(path, name, color):
    img = Image.new("RGB", (256, 256), color)
    d = ImageDraw.Draw(img)
    board_pattern(d, 48, 48, 160, "#F4F1E8", "#B58863")
    d.rectangle([48, 172, 208, 220], fill=color)
    initials = "".join(w[0] for w in name.split()[:3]).upper()
    d.text((60, 176), initials, font=font(36), fill="#FFFFFF")
    img.save(path, "PNG")


def pdf(path, title, owner):
    text = f"{title} - {owner}"
    content = f"BT /F1 18 Tf 60 760 Td ({text}) Tj ET\nBT /F1 12 Tf 60 730 Td (Coachess - dokument za verifikaciju trenera) Tj ET".encode("latin-1", "replace")
    objects = [
        b"<< /Type /Catalog /Pages 2 0 R >>",
        b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
        b"<< /Length " + str(len(content)).encode() + b" >>\nstream\n" + content + b"\nendstream",
        b"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
    ]
    out = bytearray(b"%PDF-1.4\n")
    offsets = []
    for i, obj in enumerate(objects, 1):
        offsets.append(len(out))
        out += f"{i} 0 obj\n".encode() + obj + b"\nendobj\n"
    xref = len(out)
    out += f"xref\n0 {len(objects) + 1}\n0000000000 65535 f \n".encode()
    for o in offsets:
        out += f"{o:010d} 00000 n \n".encode()
    out += f"trailer << /Size {len(objects) + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF".encode()
    with open(path, "wb") as fh:
        fh.write(out)


def slug(value):
    table = str.maketrans("ščćžđŠČĆŽĐ", "scczdSCCZD")
    return "".join(ch if ch.isalnum() else "-" for ch in value.translate(table).lower()).strip("-")


def main():
    out = sys.argv[1]
    images = os.path.join(out, "Images")
    os.makedirs(images, exist_ok=True)
    rng = random.Random(220334)
    users = build_users(rng)
    for i, u in enumerate(users):
        u["avatar"] = f"avatar-{u['username']}.png"
        avatar(os.path.join(images, u["avatar"]), u["first"], u["last"], PALETTE[i % len(PALETTE)])
        if "coach" in u:
            u["coach"]["documents"] = []
            for code, title in (("FIDE", "FIDE certifikat"), ("ID", "Licni dokument")):
                name = f"doc-{u['username']}-{code.lower()}.pdf"
                pdf(os.path.join(images, name), title, u["first"] + " " + u["last"])
                u["coach"]["documents"].append({"type": code, "file": name})

    videos = []
    for i, (title, cat, author, minutes, premium, theme, phase, query) in enumerate(VIDEOS):
        name = f"video-{slug(title)}.png"
        banner(os.path.join(images, name), title, f"{minutes} min · {cat}", PALETTE[i % len(PALETTE)])
        videos.append({"title": title, "category": cat, "author": author, "minutes": minutes, "premium": premium, "theme": theme, "phase": phase,
                       "url": "https://www.youtube.com/results?search_query=" + query.replace(" ", "+"), "image": name,
                       "description": f"Video lekcija: {title}. Praktični primjeri i objašnjenja ključnih ideja."})

    courses = []
    for i, (title, cat, level, premium, author, theme, phase, lessons) in enumerate(COURSES):
        name = f"course-{slug(title)}.png"
        banner(os.path.join(images, name), title, f"{len(lessons)} lekcija", PALETTE[(i + 3) % len(PALETTE)])
        courses.append({"title": title, "category": cat, "level": level, "premium": premium, "author": author, "theme": theme, "phase": phase, "image": name,
                        "description": f"Kurs '{title}' kroz interaktivne lekcije sa pozicijama na tabli.",
                        "lessons": [{"title": t, "content": c, "fen": f} for t, c, f in lessons]})

    clubs = []
    for i, (name, country, owner, desc, posts, events) in enumerate(CLUBS):
        logo_name = f"club-{slug(name)}.png"
        logo(os.path.join(images, logo_name), name, PALETTE[(i + 5) % len(PALETTE)])
        post_items = []
        for j, (title, text) in enumerate(posts):
            post_image = f"post-{slug(name)}-{j + 1}.png"
            banner(os.path.join(images, post_image), title, name, PALETTE[(i + j + 2) % len(PALETTE)])
            post_items.append({"title": title, "content": text, "image": post_image})
        clubs.append({"name": name, "country": country, "owner": owner, "description": desc, "logo": logo_name, "posts": post_items,
                      "events": [{"title": t, "description": d, "inDays": days, "location": loc, "capacity": cap} for t, d, days, loc, cap in events]})

    tournaments = []
    for i, (name, fmt, tc, rounds, maxp, fee, prize, days, status, premium_free, desc) in enumerate(TOURNAMENTS):
        image = f"tournament-{slug(name)}.png"
        banner(os.path.join(images, image), name, f"{fmt} · {tc}", PALETTE[(i + 1) % len(PALETTE)])
        tournaments.append({"name": name, "format": fmt, "timeControl": tc, "rounds": rounds, "maxPlayers": maxp, "entryFee": fee, "prizeFund": prize,
                            "startsInDays": days, "status": status, "premiumFree": premium_free, "description": desc, "image": image})

    seed = {
        "countries": [{"name": n, "code": c} for n, c in COUNTRIES],
        "fideTitles": [{"name": n, "code": c} for n, c in FIDE_TITLES],
        "specializations": SPECIALIZATIONS,
        "themes": [{"code": c, "name": n, "description": d} for c, n, d in THEMES],
        "categories": CATEGORIES,
        "formats": [{"name": n, "description": d} for n, d in FORMATS],
        "documentTypes": [{"name": n, "code": c} for n, c in DOC_TYPES],
        "timeControls": [{"name": n, "category": c, "baseMinutes": b, "increment": inc} for n, c, b, inc in TIME_CONTROLS],
        "plans": [{"name": n, "interval": i, "priceCents": p, "description": d} for n, i, p, d in PLANS],
        "users": users, "videos": videos, "courses": courses, "clubs": clubs, "tournaments": tournaments
    }
    with open(os.path.join(out, "seed.json"), "w", encoding="utf-8") as fh:
        json.dump(seed, fh, ensure_ascii=False, indent=1)
    print(f"seed.json written with {len(users)} users, {len(os.listdir(images))} files")


if __name__ == "__main__":
    main()
