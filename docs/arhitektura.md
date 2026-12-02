# Coachess – arhitektura sistema

## 1. Pregled

```
 ┌───────────────────┐      ┌───────────────────┐
 │ Flutter Desktop   │      │ Flutter Mobile    │
 │ (Admin, Windows)  │      │ (Igrač/Trener)    │
 └─────────┬─────────┘      └─────────┬─────────┘
           │ REST (JWT) + SignalR (GameHub)
           ▼
 ┌──────────────────────────────────────────────┐        ┌───────────────┐
 │ Coachess.API  (.NET 10, Controller→Service→DbContext) │──────▶│ Stripe Sandbox │
 │  • ML inference (ML.NET model iz baze)        │◀──webhook──└───────────────┘
 └───────┬───────────────────────┬───────────────┘
         │ EF Core               │ publish (RabbitMQ)
         ▼                       ▼
 ┌───────────────┐       ┌───────────────┐       ┌──────────────────────────────┐
 │ SQL Server    │◀──────│ RabbitMQ      │──────▶│ Coachess.Worker (zaseban kont.)│
 │ baza "220334" │       └───────────────┘       │ • e-mail (SMTP/MailKit)        │
 └───────────────┘◀──────────────────────────────│ • notifikacije                 │
                                                 │ • Stockfish analiza partija    │
                                                 │ • treniranje ML modela         │
                                                 │ • istek neplaćenih rezervacija │
                                                 └──────────────────────────────┘
```

## 2. Struktura repozitorija

```
coachess/
├─ docker-compose.yml              # sqlserver, rabbitmq, mailpit, api, worker (verzionisani tagovi)
├─ .env  (nije u repo)  / .env-tajne.zip
├─ README.md, recommender-dokumentacija.md, docs/arhitektura.md
├─ Coachess.sln
├─ src/
│  ├─ Coachess.Model/      # DTO, request/search objekti, enumi, konstante (Roles), RabbitMQ poruke, custom exceptioni
│  ├─ Coachess.Services/   # EF Core entiteti + konfiguracije, CoachessDbContext, migracije, servisi,
│  │                       # state machine, Stripe, RabbitMQ publisher, Recommender (ML.NET), seeder
│  ├─ Coachess.API/        # Controlleri, middleware, JWT, SignalR GameHub, Program.cs, Dockerfile, SeedData/
│  └─ Coachess.Worker/     # RabbitMQ consumeri (AsyncEventingBasicConsumer + exp. backoff), Stockfish, ML trening, Dockerfile
├─ UI/
│  ├─ coachess_core/       # zajednički Flutter paket: API klijent, modeli, auth, šahovska tabla, validatori
│  ├─ coachess_desktop/    # administratorska aplikacija (Windows)
│  └─ coachess_mobile/     # korisnička aplikacija (Android)
└─ tools/puzzle-generator/ # generator zagonetki verificiranih Stockfish-om (seed)
```

## 3. Baza podataka `220334`

### Referentne tabele (CRUD u desktop aplikaciji → „Šifarnici")
| Tabela | Namjena |
|---|---|
| Countries | država korisnika / trenera / kluba |
| FideTitles | GM, IM, FM, CM, WGM, ... |
| Specializations | specijalizacija trenera (otvaranja, završnice...) |
| PuzzleThemes | motivi zagonetki (Fork, Pin, BackRankMate, RookEndgame...) |
| ContentCategories | kategorije video vodiča i kurseva |
| TimeControls | Bullet/Blitz/Rapid/Classical kontrole |
| TournamentFormats | Swiss, Round Robin, Arena, Knockout |
| SubscriptionPlans | katalog cijena Premium planova (server određuje cijenu) |
| DocumentTypes | tip dokumenta trenera (FIDE certifikat, ID dokument) |
| Roles, UserRoles | role (Admin, Coach, Player) |

### Glavne tabele
| # | Tabela | Namjena |
|---|---|---|
| 1 | Users | korisnici, ELO (partije), puzzle rejting, profilna slika |
| 2 | CoachProfiles | profil trenera, status verifikacije + audit (ko/kada/zašto) |
| 3 | CoachDocuments | dokumenti za verifikaciju |
| 4 | CoachAvailabilities | sedmični raspored dostupnosti trenera |
| 5 | TrainingBookings | individualni treninzi (Pending→Confirmed→Cancelled/Completed) |
| 6 | GroupSessions | grupne radionice/masterclass |
| 7 | GroupSessionEnrollments | prijave na grupne sesije |
| 8 | Reviews | verificirane recenzije (samo nakon završene sesije) |
| 9 | VideoGuides | video vodiči (free/premium) |
| 10 | Courses / CourseLessons / LessonProgresses | kursevi, interaktivne lekcije, napredak |
| 11 | Puzzles | zagonetke (FEN, rješenje, motiv, faza, rejting, ciljana slabost) |
| 12 | PuzzleAttempts | pokušaji rješavanja (ML signal + label) |
| 13 | Games | partije (UCI potezi, satovi, rezultat) |
| 14 | GameAnalyses | Stockfish analiza po fazama (ML signal) |
| 15 | MatchmakingTickets | red čekanja za matchmaking |
| 16 | Challenges | direktni izazovi prijateljima |
| 17 | Friendships | prijateljstva i zahtjevi |
| 18 | DirectMessages | poruke među prijateljima |
| 19 | Clubs / ClubMemberships | klubovi i članstva |
| 20 | ClubPosts / ClubPostComments | objave (naslov, tekst, slika, datum) i komentari |
| 21 | ClubEvents / ClubEventRegistrations | klupski događaji i prijave |
| 22 | Tournaments / TournamentRegistrations | turniri i registracije |
| 23 | Payments / Refunds | Stripe uplate, provizije, isplate, refundacije |
| 24 | Subscriptions | Premium pretplate |
| 25 | Notifications | sistemske notifikacije (pročitano/nepročitano) |
| 26 | StatusAuditLogs | audit trag promjena statusa |
| 27 | RecommenderModels | verzionisani ML modeli (binarni model + metrike) |
| 28 | RecommendationLogs | evidencija prikazanih preporuka i objašnjenja |
| 29 | StoredFiles | slike i dokumenti (validacija MIME + magic bytes) |
| 30 | RevokedTokens / PasswordResetTokens | server-side logout, reset lozinke (hash koda, istek) |

## 4. ML pipeline (detaljno u `recommender-dokumentacija.md`)

```
PuzzleAttempts + GameAnalyses + Users + Puzzles
        │  FeatureBuilder (point-in-time, bez curenja podataka)
        ▼
20 numeričkih feature-a  ──►  ML.NET FastTree (gradient boosted trees) vs SDCA Logistic Regression (bolji AUC pobjeđuje)
        │                       hronološki split 80/20, AUC/F1/LogLoss, Permutation Feature Importance
        ▼
RecommenderModels (verzija, metrike, model bytes, IsActive)  ◄── Worker (RabbitMQ "recommender.train" + periodično)
        │
        ▼
API inference: P(uspješno rješenje) → hibridni skor (learning value + slabost + težina + novost)
        → objašnjenje (lokalni doprinosi feature-a ablacijom + čitljive rečenice) → RecommendationLogs
```

## 5. Sigurnost
- JWT (HMAC-SHA256) sa `jti`; logout upisuje `jti` u `RevokedTokens`, provjera pri svakom zahtjevu (IMemoryCache).
- PBKDF2-SHA256 (100 000 iteracija) za lozinke – isti format u seed-u i runtime-u.
- Reset kod: `RandomNumberGenerator`, čuva se samo SHA-256 hash, istek 30 min, šalje ga Worker e-mailom.
- Upload: whitelist MIME + magic bytes (PNG/JPEG/PDF), maks. 5 MB, ownership provjera pri downloadu.
- GameHub: korisnik se može pridružiti samo partiji u kojoj je igrač.
