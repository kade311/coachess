# Coachess – šahovska edukativna i takmičarska platforma

Seminarski rad iz predmeta **Razvoj softvera II** (FIT Mostar). Autor: Kadir Mušija, IB220334.

Coachess povezuje šahiste sa verificiranim trenerima i nudi:

* individualne i grupne treninge sa Stripe plaćanjem
* video vodiče, kurseve i interaktivne lekcije
* personalizovane zagonetke koje preporučuje ML model
* online partije (matchmaking i izazovi), igru protiv računara i Stockfish analizu partija
* turnire, klubove, prijatelje i Premium pretplatu

| Komponenta | Tehnologija | Lokacija |
|---|---|---|
| REST API | .NET 10, EF Core 10 (SQL Server), JWT, SignalR, Stripe.net, ML.NET | `src/Coachess.API`, `src/Coachess.Services`, `src/Coachess.Model` |
| Worker (pomoćni mikroservis) | .NET 10 Worker, RabbitMQ consumer, MailKit, Stockfish, ML.NET trening | `src/Coachess.Worker` |
| Desktop (admin) | Flutter (Windows), fl_chart, pdf/printing | `UI/coachess_desktop` |
| Mobilna aplikacija | Flutter (Android), flutter_stripe (PaymentSheet), SignalR | `UI/coachess_mobile` |
| Zajednički Flutter paket | API klijent, modeli, šahovska pravila i AI, widgeti | `UI/coachess_core` |
| Infrastruktura | SQL Server 2022, RabbitMQ 4.2, Mailpit | `docker-compose.yml` |

Arhitektura i spisak tabela: [`docs/arhitektura.md`](docs/arhitektura.md).
Sistem preporuke (ML + Explainable AI): [`recommender-dokumentacija.md`](recommender-dokumentacija.md).

---

## Korisnički nalozi za pristup

| Kontekst | Korisničko ime | Lozinka |
|---|---|---|
| Desktop verzija (Administrator) | `desktop` | `test` |
| Mobilna verzija (Igrač) | `mobile` | `test` |
| Trener (mobilna – trenerski panel, GM Ivan Sokolov) | `coach` | `test` |
| Premium igrač (mobilna) | `ahodzic10` | `test` |

Svi seed korisnici imaju lozinku `test`. Korisnik `mobile` nema Premium, pa se na njemu vide zaključani sadržaji i Stripe kupovina pretplate.

### Jezik aplikacije

Aplikacije su na engleskom jeziku. Prekidač **EN/BS** (na ekranu za prijavu, u gornjoj traci desktop aplikacije i u meniju *More* na mobilnoj) prebacuje interfejs na bosanski; izbor se pamti. Aplikacije šalju `Accept-Language` zaglavlje, pa API vraća poruke o greškama, validaciji i objašnjenja preporuka na odabranom jeziku. Notifikacije se čuvaju na oba jezika. Seed podaci (kursevi, turniri, klubovi…) su na engleskom, a imena korisnika ostaju izvorna.

---

## Pokretanje

### 1. Konfiguracija (`.env`)

Sva konfiguracija se nalazi u jednom `.env` fajlu u korijenu repozitorija. Unutar koda i `appsettings.json` nema konfiguracionih vrijednosti.

* Fajl se dostavlja kao `.env-tajne.zip` (šifra je navedena na DL sistemu). Raspakujte ga u korijen repozitorija.
* Za Stripe Sandbox unesite svoje **test** ključeve sa Stripe Dashboard-a → Developers → API keys:

```
STRIPE_SECRET_KEY=sk_test_...
STRIPE_PUBLISHABLE_KEY=pk_test_...
```

API šalje publishable ključ mobilnoj aplikaciji preko `GET /api/payments/config`, pa u Flutter kodu nema ključeva.

### 2. Backend (Docker)

```
docker compose up --build
```

| Servis | Adresa |
|---|---|
| API + Swagger | http://localhost:5000/swagger |
| RabbitMQ Management | http://localhost:15672 (korisnik i lozinka iz `.env`) |
| Mailpit (pregled poslanih e-mailova) | http://localhost:8025 |
| SQL Server | localhost,1433 – baza **`220334`** |

Pri prvom pokretanju:

* API primjenjuje EF migracije i seed-a bazu: 51 korisnik, 163 zagonetke verificirane Stockfish-om, partije, turniri, klubovi i slike. Ako su Stripe ključevi validni, kreiraju se i stvarne Stripe sandbox uplate za seed rezervacije.
* Worker sačeka bazu, istrenira prvu verziju ML modela preporuke i počne slušati RabbitMQ redove.

### 3. Flutter aplikacije

Potreban je Flutter (stable ≥ 3.47) i Android SDK. Platformske foldere (`android/`, `windows/`) generišite jednom, bez prepisivanja postojećih datoteka:

```
powershell -ExecutionPolicy Bypass -File UI\setup-platforms.ps1
```

**Desktop (Windows), API na `localhost`:**

```
cd UI/coachess_desktop
flutter run -d windows --dart-define=API_BASE_URL=http://localhost:5000
```

**Mobilna (Android emulator), API na `10.0.2.2`:**

```
cd UI/coachess_mobile
flutter run --dart-define=API_BASE_URL=http://10.0.2.2:5000
```

Adresa API-ja se čita preko `String.fromEnvironment('API_BASE_URL')`. Ako se ne navede, koristi se `http://localhost:5000` (desktop) odnosno `http://10.0.2.2:5000` (mobilna).

### 4. Stripe testiranje

* Test kartica: `4242 4242 4242 4242`, bilo koji budući datum i bilo koji CVC.
* Plaćanje se otvara u aplikaciji kroz Stripe **PaymentSheet**. Nakon toga aplikacija poziva `POST /api/payments/{id}/confirm`, a server provjerava PaymentIntent direktno kod Stripe-a. Klijent nikada sam ne evidentira uplatu.
* Opciono, webhook:

```
stripe listen --forward-to localhost:5000/api/payments/webhook
```

  Dobijeni `whsec_...` upišite u `STRIPE_WEBHOOK_SECRET`. Webhook i confirm endpoint koriste isti idempotentni postupak finalizacije.
* Webhook obrađuje sljedeće događaje (za produkcijski endpoint u Stripe Dashboard-u odaberite iste):

| Događaj | Šta se dešava |
|---|---|
| `payment_intent.succeeded` | Finalizacija uplate i potvrda rezervacije, prijave ili pretplate |
| `payment_intent.payment_failed` | Notifikacija korisniku |
| `refund.created` | Refundacija pokrenuta direktno iz Stripe Dashboard-a se upisuje u bazu; puni povrat otkazuje stavku. Refundacije koje je pokrenuo Coachess (metadata `coachess_payment_id`) se preskaču jer su već upisane |
| `refund.updated` / `refund.failed` | Refundacija *Na čekanju* prelazi u *Uspješno* ili *Neuspješno*; neuspješna vraća iznos u saldo uplate i obavještava korisnika i administratore |
| `charge.dispute.created` | Audit zapis i e-mail/notifikacija administratorima |

* Refundacija koju Stripe vrati sa statusom `pending` evidentira se kao *Na čekanju*. Iznos se odmah rezerviše, pa se ista uplata ne može refundirati preko stvarno naplaćenog iznosa.
* PaymentIntent-i se kreiraju sa `allow_redirects = never`, pa PaymentSheet nudi samo metode plaćanja bez preusmjeravanja (kartice, Google Pay). Mobilnoj aplikaciji zato ne treba povratni URL.

---

## Release (predaja)

```
cd UI/coachess_mobile
flutter clean
flutter build apk --release --dart-define=API_BASE_URL=http://10.0.2.2:5000
```

```
cd UI/coachess_desktop
flutter clean
flutter build windows --release --dart-define=API_BASE_URL=http://localhost:5000
```

ZIP arhiva `fit-build-gggg-mm-dd.zip` za GitHub Release sadrži:

* `coachess_mobile/build/app/outputs/flutter-apk/app-release.apk`
* folder `coachess_desktop/build/windows/x64/runner/Release/`

`.env` se ne postavlja ni u repozitorij ni u release. Umjesto njega se prilaže `.env-tajne.zip` sa šifrom:

```
"C:\Program Files\7-Zip\7z.exe" a -tzip -pfit .env-tajne.zip .env
```

---

## Mikroservisi i RabbitMQ

API objavljuje poruke na RabbitMQ preko singleton konekcije i jednog kanala zaštićenog semaforom. Worker je zaseban projekat i zaseban kontejner (`src/Coachess.Worker/Dockerfile`). Poruke obrađuje preko `AsyncEventingBasicConsumer`-a. Ako obrada ne uspije, ponavlja je sa eksponencijalnim backoff-om (1 s → 2 s → 4 s → 8 s), a nakon toga poruku šalje u dead-letter red (`*.dlq`).

| Red | Zadatak u Worker-u |
|---|---|
| `coachess.email` | Slanje e-mailova preko SMTP-a (dobrodošlica, kod za reset lozinke, refundacije, otkazivanja) |
| `coachess.notification` | Upis sistemskih notifikacija u bazu i, po potrebi, slanje e-maila |
| `coachess.game-analysis` | Stockfish analiza završene partije (preciznost po fazama, grube greške, vremenska oskudica) |
| `coachess.recommender-training` | Treniranje, evaluacija i verzionisanje ML modela preporuke |

Worker pored toga periodično:

* otkazuje neplaćene rezervacije nakon `PENDING_PAYMENT_TIMEOUT_MINUTES` minuta i oslobađa termin
* označava istekle Premium pretplate
* trenira model svakih `RECOMMENDER_RETRAIN_HOURS` sati

---

## Ključna poslovna pravila

* **Rezervacije, prijave na grupne sesije i registracije na turnire** prolaze kroz centralizovanu state machine (`Pending → Confirmed → Cancelled/Completed`).
  * Backend provjerava zauzetost termina i preklapanje sa grupnim sesijama.
  * Duplikati su spriječeni filtriranim unique indeksima.
  * Svaka promjena statusa upisuje audit trag u `StatusAuditLogs` (ko, kada, zašto).
* **Otkazivanje:**
  * Polaznik može otkazati plaćeni trening najkasnije 24 h prije početka i tada dobija automatsku Stripe refundaciju.
  * Trener i administrator mogu otkazati u bilo kojem trenutku, uz obavezan razlog i notifikaciju polazniku.
* **Šahovske partije:** pravila šaha provjerava server (`Coachess.Services/Chess/ChessPosition.cs`).
  * Prije upisa poteza server iz dosadašnjih poteza rekonstruiše poziciju i odbija svaki nelegalan potez.
  * Nakon svakog poteza server sam utvrđuje mat, pat, nedovoljno materijala i pravilo 50 poteza. Tek tada završava partiju i mijenja rejting.
  * Klijent šalje samo potez. Pravila u Flutter paketu služe samo za prikaz table i označavanje dozvoljenih poteza.
  * Partija protiv računara se pri snimanju ponovo odigra na serveru. Ishod određuje završna pozicija, a od klijenta se prihvata samo predaja igrača ili isteklo vrijeme.
* **Recenzija** je zaključana dok korisnik nema završenu individualnu ili grupnu sesiju sa trenerom. Aplikacija prikazuje razlog zaključavanja.
* **Plaćanje:**
  * Cijenu određuje server iz kataloga (cijena trenera, `SubscriptionPlans`, kotizacija).
  * Potvrda plaćanja je idempotentna (atomični `UPDATE ... WHERE Status = Pending`).
  * Isti item se ne može platiti dvaput.
  * DTO-ovi sadrže `IsPaid`.
  * Refundacija se računa iz **stvarno naplaćenog** iznosa (`AmountReceived` sa Stripe-a).
  * Platforma uzima proviziju (`PLATFORM_COMMISSION_PERCENT`), a ostatak ide treneru kao isplata.

---

## Sigurnost

* JWT sa `jti` claim-om. `POST /api/auth/logout` upisuje token u `RevokedTokens`, pa se odbija pri svakom sljedećem zahtjevu (server-side invalidacija).
* Lozinke se hešuju PBKDF2-SHA256 algoritmom sa 100 000 iteracija. Seed i runtime koriste isti format.
* Reset lozinke koristi 6-cifreni kod generisan sa `RandomNumberGenerator`. U bazi se čuva samo SHA-256 hash koda, sa istekom od 30 minuta i najviše 5 pokušaja.
* Register ne prima uloge od klijenta. Svaki novi korisnik dobija ulogu `Player`.
* `userId` se uvijek čita iz tokena (`ICurrentUserService`). Admin rute imaju `[Authorize(Roles = "Admin")]`.
* Upload provjerava MIME tip i magic bytes (PNG, JPEG, PDF) i ima limit od 5 MB. Dokumente trenera može preuzeti samo vlasnik ili administrator.
* SignalR `GameHub` pušta korisnika u grupu partije samo ako je učesnik te partije.
* `[AllowAnonymous]` imaju samo:
  * login i register (uz listu država za registracionu formu)
  * forgot-password i reset-password (korisnik u tom trenutku nema token)
  * Stripe webhook (zaštićen provjerom Stripe potpisa)
* Globalni `ExceptionHandlingMiddleware` mapira custom izuzetke na HTTP statuse. Klijent dobija standardizovanu poruku bez stack trace-a; stack trace se prikazuje samo u Development okruženju.
