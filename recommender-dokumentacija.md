# Coachess – sistem preporuke (ML + Explainable AI)

Ovaj dokument opisuje kako Coachess preporučuje šahovske zagonetke i edukativni sadržaj (video vodiče i kurseve). Preporuka se ne zasniva samo na pravilima ili poklapanju tagova. Koristi se **nadgledano mašinsko učenje (binarna klasifikacija)**: model se trenira nad stvarnim podacima iz baze, evaluira na odvojenom skupu, verzioniše i čuva u bazi, a zatim se poziva (inference) pri svakom zahtjevu za preporuku. Predikcija modela se kombinuje sa sadržajnim (content-based) i težinskim bodovanjem u hibridni skor. Svaka preporuka ima čitljivo objašnjenje.

Kod se nalazi u `src/Coachess.Services/Recommender/`:

| Datoteka | Uloga |
|---|---|
| `PuzzleFeatures.cs` | ML ulazni red (`PuzzleFeatureRow`), izlaz (`PuzzlePrediction`) i katalog od 20 feature-a sa ljudski čitljivim nazivima |
| `LearningState.cs` | Stanje učenja korisnika (`UserLearningState`) i učitavanje podataka. Isti kod gradi feature-e za treniranje i za inference |
| `RecommenderTrainer.cs` | Treniranje, evaluacija, odabir modela, Permutation Feature Importance i perzistencija |
| `RecommenderModelStore.cs` | Učitava aktivnu verziju modela iz baze i kešira je (singleton). Vrši batch predikcije |
| `RecommendationService.cs` | Inference, hibridni skor, objašnjenja, profil slabosti, preporuka sadržaja i admin operacije |

Treniranje se izvršava u **Worker** servisu (`src/Coachess.Worker`), a ne u API-ju. API samo poziva model.

---

## 1. Problem koji model rješava

Za par (korisnik, zagonetka) model procjenjuje vjerovatnoću:

> **P(korisnik uspješno rješava zagonetku | njegova historija u tom trenutku, karakteristike zagonetke)**

Ova vjerovatnoća je osnova preporuke jer:

* Zagonetka koju bi korisnik sigurno riješio (P ≈ 1) ga ništa ne uči.
* Zagonetka koju gotovo sigurno ne može riješiti (P ≈ 0) ga frustrira.
* Najveća edukativna vrijednost je u **zoni poželjne težine**. Coachess cilja P ≈ 0,65, a optimalni raspon je 55–75 %.

**Labela** pri treniranju je `PuzzleAttempts.Solved`, odnosno stvarni ishod pokušaja.

---

## 2. Izvori podataka (svi signali se stvarno upisuju i koriste)

| Tabela / polje | Kako nastaje u aplikaciji | Gdje se koristi |
|---|---|---|
| `PuzzleAttempts.Solved` | Mobilna aplikacija šalje ishod nakon rješavanja (`POST /api/puzzles/{id}/attempts`) | Labela, `ThemeAccuracy`, `RecentPuzzleAccuracy`, `PuzzleSuccessRate` |
| `PuzzleAttempts.TimeSpentSeconds` | Mjeri se u aplikaciji od otvaranja do kraja zagonetke | `ThemeAvgSolveSeconds` |
| `PuzzleAttempts.MistakesCount` | Broj netačnih poteza tokom rješavanja | `ThemeMistakeRate` |
| `PuzzleAttempts.Mode` | Recommended, Daily, Custom, Survival, Rush ili Club | `TimedMode` (Rush i Survival se igraju pod vremenskim pritiskom) |
| `PuzzleAttempts.UserRatingBefore` | Puzzle rejting korisnika u trenutku pokušaja | `UserPuzzleRating`, `RatingGap` |
| `PuzzleAttempts.UserGameRating` | ELO iz partija u trenutku pokušaja | `UserGameRating` |
| `PuzzleAttempts.CreatedAt` | Vrijeme pokušaja | Hronološki redoslijed (bez curenja podataka), `DaysSinceThemePractice` |
| `PuzzleAttempts.RecommendationLogId` | Postavlja se kada je zagonetka otvorena iz preporuke | Evaluacija u produkciji (stopa prihvatanja preporuka i uspješnost preporučenih zagonetki) |
| `GameAnalyses.*Accuracy` | Worker analizira svaku završenu partiju Stockfish-om | `PhaseGameAccuracy` (posebno `RookEndgameAccuracy` za topovske završnice), `OverallGameAccuracy` |
| `GameAnalyses.*Blunders` | Stockfish: pad šanse za pobjedu od najmanje 30 procentnih poena | `PhaseBlunderRate` |
| `GameAnalyses.TimeTroubleBlunders` | Grube greške odigrane sa manje od 10 % preostalog vremena na satu | `TimeTroubleBlunderRate` |
| `GameAnalyses.MovesAnalyzed` | Broj analiziranih poteza | Težina pri prosjeku preciznosti po fazi |
| `Games` (broj analiziranih partija) | Partije online, protiv prijatelja i protiv računara | `GamesAnalyzedLog` |
| `Puzzles.Rating / PuzzleThemeId / Phase / TargetWeakness / SolutionMoves` | Unosi ih administrator u desktop aplikaciji | `PuzzleRating`, tema, faza, `WeaknessTagMatch`, `SolutionLength` |
| `RecommendationLogs` | Svaka prikazana preporuka sa skorom, P(uspjeh) i objašnjenjem | Penal za novost (preporuka prikazana u zadnjih 12 h, a nije pokušana) i KPI na desktopu |

### Stockfish analiza partija (Worker)

Kada partija završi, API objavljuje `GameFinishedMessage` na RabbitMQ. Worker zatim radi sljedeće:

1. Za svaku poziciju pokreće Stockfish (`go depth N`, `STOCKFISH_DEPTH`) i uzima FEN pozicije naredbom `d`.
2. Za svaki potez računa šansu za pobjedu prije i poslije poteza: `win% = 50 + 50·(2/(1+e^(−0.00368·cp)) − 1)`.
3. Preciznost poteza računa kao `103.1668·e^(−0.04354·Δwin%) − 3.1669`. To je ista formula koju koristi Lichess.
4. Fazu određuje iz materijala na tabli: otvaranje (do 10. poteza), srednja igra ili završnica. Topovska završnica je pozicija u kojoj su na tabli samo kraljevi, topovi i pješaci.
5. Rezultat upisuje u `GameAnalyses` za svakog igrača i šalje notifikaciju.

---

## 3. Feature-i (20 numeričkih)

Svi feature-i se računaju **point-in-time**. Za pokušaj u trenutku *t* koriste se samo pokušaji i analize partija koji su se desili prije *t*. Tako u treniranju nema curenja podataka (data leakage).

| # | Feature | Opis |
|---|---|---|
| 1 | `UserPuzzleRating` | Puzzle rejting korisnika |
| 2 | `UserGameRating` | ELO iz partija |
| 3 | `PuzzleRating` | ELO težina zagonetke |
| 4 | `RatingGap` | Težina zagonetke minus rejting korisnika |
| 5 | `ThemeAccuracy` | Bayes-izglađena uspješnost u motivu: (s + 1,5) / (n + 3) |
| 6 | `ThemeAttemptsLog` | log(1 + broj pokušaja u motivu) |
| 7 | `ThemeAvgSolveSeconds` | Prosječno vrijeme uspješnog rješavanja motiva (ograničeno na 300 s) |
| 8 | `ThemeMistakeRate` | Prosječan broj grešaka po pokušaju u motivu |
| 9 | `DaysSinceThemePractice` | Broj dana od zadnjeg vježbanja motiva (najviše 60) |
| 10 | `RecentPuzzleAccuracy` | Izglađena uspješnost u zadnjih 20 zagonetki |
| 11 | `PhaseGameAccuracy` | Ponderisana preciznost u fazi zagonetke u zadnjih 10 analiziranih partija. Za motiv RookEndgame koristi se preciznost u topovskim završnicama |
| 12 | `PhaseBlunderRate` | Grube greške po partiji u toj fazi |
| 13 | `TimeTroubleBlunderRate` | Grube greške u vremenskoj oskudici po partiji |
| 14 | `OverallGameAccuracy` | Ukupna preciznost u partijama |
| 15 | `GamesAnalyzedLog` | log(1 + broj analiziranih partija) |
| 16 | `PuzzleSuccessRate` | Globalna (Laplace) uspješnost zagonetke, izračunata samo iz ranijih pokušaja |
| 17 | `PuzzlePopularityLog` | log(1 + broj ranijih pokušaja zagonetke) |
| 18 | `SolutionLength` | Broj poteza igrača u rješenju |
| 19 | `WeaknessTagMatch` | Koliko se oznaka zagonetke (`TargetWeakness`, koju unosi admin) poklapa sa izmjerenom slabošću korisnika (0–1) |
| 20 | `TimedMode` | 1 za Rush i Survival, inače 0 |

`UserLearningState.BuildFeatures` koristi se **i u treniranju i u inference-u**. Zato su feature-i u produkciji izračunati na potpuno isti način kao pri treniranju (nema train/serve skew-a).

---

## 4. Treniranje i odabir modela

Biblioteka je **ML.NET 5** (`Microsoft.ML`, `Microsoft.ML.FastTree`).

1. **Dataset:** svi `PuzzleAttempts` (najviše 200 000), hronološki poredani. Za svaki se gradi red feature-a iz stanja korisnika *prije* tog pokušaja.
2. **Split:** hronološki, 80 % za treniranje i 20 % za test. Test skup su uvijek najnoviji pokušaji, što odgovara stvarnoj upotrebi modela.
3. **Kandidati:**
   * **FastTree (gradient boosted decision trees):** 300 stabala, 8 listova, `learningRate` 0,04, najmanje 25 primjera po listu, `featureFraction` 0,9. Hvata nelinearne interakcije, npr. slabu završnicu u kombinaciji sa velikim `RatingGap`.
   * **SDCA logistička regresija** (sa normalizacijom mean/variance) kao baseline.
4. **Evaluacija na test skupu:** AUC (ROC), Accuracy, F1 i LogLoss.
5. **Odabir:** pobjeđuje model sa većim AUC-om. Metrike oba modela se čuvaju; `BaselineAuc` je AUC alternativnog modela.
6. **Globalna objašnjivost:** *Permutation Feature Importance* (3 permutacije) na test skupu. Rezultat je pad AUC-a po feature-u. Desktop aplikacija ga prikazuje na ekranu „Sistem preporuke".
7. **Finalni model** se ponovo trenira na 100 % podataka istim pipeline-om i serijalizuje (`mlContext.Model.Save`).
8. **Prosjeci feature-a** iz cijelog skupa se čuvaju kao *baseline vrijednosti* za lokalna objašnjenja (sekcija 6).

### Rezultat na seed podacima (lokalni smoke test)

| Model | AUC | F1 |
|---|---|---|
| SDCA logistička regresija (izabrana) | **0,902** | 0,853 |
| FastTree (GBDT) | 0,883 | – |

Na seed podacima pobjeđuje logistička regresija. Razlog je to što su sintetički pokušaji u seed-u generisani iz latentnog logističkog modela vještine (sekcija 9). Sa stvarnim podacima iz aplikacije (Stockfish analize, nelinearni obrasci) Worker pri svakom treniranju ponovo upoređuje oba modela i automatski bira bolji.

### Upravljanje modelima (model management)

* Tabela `RecommenderModels` čuva: `Version`, `Algorithm`, `TrainedAt`, broj uzoraka, `Auc`, `Accuracy`, `F1Score`, `LogLoss`, `BaselineAuc`, `FeatureImportanceJson`, `FeatureBaselineJson`, `ModelData` (binarni ML.NET model) i `IsActive`.
* **Aktivacija:** novi model se automatski aktivira ako je AUC ≥ `RECOMMENDER_MIN_AUC` i nije lošiji od aktivnog za više od 0,01. Administrator može ručno aktivirati bilo koju verziju (`POST /api/recommender/models/{id}/activate`), što omogućava rollback.
* **Okidači treniranja:**
  * Worker trenira automatski pri prvom pokretanju ako aktivni model ne postoji.
  * Periodično, svakih `RECOMMENDER_RETRAIN_HOURS` sati.
  * Na zahtjev administratora: dugme „Treniraj novi model" šalje `RecommenderTrainingMessage` na red `coachess.recommender-training`. Po završetku admin dobija notifikaciju sa metrikama.
* Treniranje se pokreće tek kada postoji najmanje `RECOMMENDER_MIN_TRAINING_SAMPLES` pokušaja.
* **API strana:** `RecommenderModelStore` je singleton. Svakih 60 s provjerava ID aktivnog modela i, ako se promijenio, učitava novu verziju iz baze bez restarta API-ja.

---

## 5. Inference i hibridni skor

`GET /api/recommendations/puzzles?count=3` (korisnik iz JWT tokena):

1. **Kandidati:** aktivne zagonetke (javne ili iz klubova čiji je korisnik član) u rasponu ±600 ELO oko puzzle rejtinga korisnika, njih najviše 300. Već riješene zagonetke se isključuju.
2. **Predikcija:** feature-i za sve kandidate idu u jedan batch kroz model i daju P(uspjeh).
3. **Hibridni skor:**

```
learningValue = 1 − |P − 0,65| / 0,65                       (ML komponenta – zona učenja)
weakness      = 0,45·slabostMotiva + 0,35·slabostFaze + 0,20·WeaknessTagMatch   (content-based)
novelty       = 1 (nova) | 0,45 (ranije neuspješna) × 0,5 ako je prikazana u zadnjih 12 h
score         = 0,45·learningValue + 0,40·weakness + 0,15·novelty
```

* `slabostMotiva = (1 − ThemeAccuracy) · (0,5 + 0,5·min(1, n/8))`. Ako motiv nikada nije vježban, vrijednost je 0,35 (istraživanje).
* `slabostFaze = clamp((80 − preciznostUFazi) / 30, 0, 1)`, izračunata iz Stockfish analiza.

4. Vraćaju se top N zagonetki. Svaka prikazana preporuka upisuje se u `RecommendationLogs`.
5. **Očekivani ELO dobitak** prikazan korisniku računa se kao `K · (1 − E)`, gdje je `E` Elo očekivanje za rejting korisnika i rejting zagonetke, a `K = 24`.

**Cold start:** dok ne postoji aktivni model, P se računa kao `0,7·Elo očekivanje + 0,3·ThemeAccuracy`. Odgovor tada ima `IsColdStart = true`, a korisnik dobija napomenu da se personalizovani model još trenira.

---

## 6. Objašnjivost (Explainable AI)

Svaka preporuka nosi tri sloja objašnjenja:

1. **Naslov (headline):** bira se dominantna komponenta slabosti. Primjer iz prijave:
   > *„Odabrano na osnovu niže preciznosti u topovskim završnicama u posljednjih 5 partija"*
2. **Lista razloga:**
   * rečenica o slabosti sa stvarnim brojevima, npr. *„Tvoja preciznost u završnicama u posljednjih 7 analiziranih partija je 61 % (ukupni prosjek 74 %)."*
   * procjena modela: *„Model (FastTree, v3) procjenjuje 62 % šanse da je riješiš – optimalna zona učenja je 55–75 %."*
   * dva najuticajnija faktora iz lokalnog objašnjenja, npr. *„Razlika težine i tvog rejtinga: +180 → smanjuje šansu za 9 p.p."*
   * očekivani ELO dobitak.
3. **Lokalni doprinosi feature-a** (`Contributions`) metodom **ablacije prema baseline-u**. Za svaki feature *i*:

```
doprinos_i = P(x) − P(x sa feature_i zamijenjenim prosjekom iz treniranja)
```

Metoda je model-agnostička: radi i za stabla i za linearni model, slično SHAP pristupu sa jednom baseline tačkom. Računa se u jednom batch pozivu (20 perturbacija po preporuci). Mobilna aplikacija prikazuje doprinose kao zelene i crvene trake na ekranu *Chess Puzzles → „Zašto mi je ovo preporučeno?"*.

**Globalna objašnjivost** (Permutation Feature Importance) prikazana je administratoru u desktop aplikaciji za svaku verziju modela.

---

## 7. Preporuka edukativnog sadržaja i profil slabosti

`GET /api/recommendations/weaknesses` gradi **profil slabosti pomoću istog ML modela**:

* Za svaki motiv pravi se *probe* zagonetka na nivou korisnika (rejting jednak korisnikovom, tipična faza i dužina rješenja za taj motiv). Model zatim predviđa P(uspjeh) za tu zagonetku.
* `severity = clamp((0,8 − P) / 0,45, 0, 1)`. Kada korisnik ima najmanje 3 pokušaja u motivu, vrijednost se kombinuje sa stvarnom stopom grešaka.
* Za faze igre (otvaranje, srednja igra, završnica) koristi se preciznost iz Stockfish analiza.

`GET /api/recommendations/content` rangira video vodiče i kurseve koji imaju `PuzzleThemeId` ili `Phase` (administrator ih postavlja u desktop formi):

```
videoScore  = 0,8·severity(motiv/faza) + 0,1 + 0,1·popularnost(log ViewCount)
courseScore = 0,8·severity(motiv/faza) + 0,2·poklapanje nivoa kursa sa ELO rejtingom korisnika
```

Završeni kursevi se isključuju. Uz svaku preporuku ide razlog, npr. *„Preporučeno jer: Model procjenjuje 48 % uspješnosti u motivu 'Viljuška' (tvoja stvarna uspješnost 41 % u 12 pokušaja)."*

---

## 8. Integracija sa API-jem

| Endpoint | Uloga | Autorizacija |
|---|---|---|
| `GET /api/recommendations/puzzles?count=` | Personalizovane zagonetke sa objašnjenjem | Prijavljeni korisnik |
| `GET /api/recommendations/weaknesses` | ML profil slabosti | Prijavljeni korisnik |
| `GET /api/recommendations/content?count=` | Video vodiči i kursevi | Prijavljeni korisnik |
| `POST /api/puzzles/{id}/attempts` | Upis ishoda (labela i signali) i `recommendationLogId` | Prijavljeni korisnik |
| `GET /api/recommender/models` | Verzije, metrike, važnost feature-a | Admin |
| `POST /api/recommender/models/{id}/activate` | Aktivacija ili rollback verzije | Admin |
| `POST /api/recommender/train` | Zahtjev za treniranje (RabbitMQ → Worker) | Admin |
| `GET /api/recommender/stats` | Stopa prihvatanja i uspješnost preporuka (30 dana) | Admin |

**Keširanje:** rezultat preporuka se po korisniku kešira 10 minuta (`IMemoryCache`), da se `RecommendationLogs` ne puni pri svakom osvježavanju ekrana. Keš se briše nakon svakog novog pokušaja.

---

## 9. Seed podaci za ML

* **163 zagonetke** u 10 motiva generisane su skriptama `tools/puzzle-generator/*.py` i **verificirane Stockfish-om** (MultiPV 2: rješenje je jedinstveno najbolji potez). Motiv i faza su određeni pomoću python-chess biblioteke.
* Historija partija i pokušaja za 50 korisnika je **sintetička i to je namjerno**. Svaki korisnik ima latentnu vještinu (osnovnu, po motivu i po fazi). Iz nje se generišu analize partija (preciznost po fazama) i ishodi pokušaja (logistička vjerovatnoća u odnosu na težinu zagonetke, sa penalom za Rush i Survival režim). Model zato ima stvarne korelacije koje može naučiti.
* Korisnik `mobile` ima naglašenu slabost u topovskim završnicama i završnicama, kao u scenariju iz prijave, što se vidi u preporukama i profilu slabosti.
* Sve nove partije odigrane u aplikaciji analizira stvarni Stockfish u Worker kontejneru, a novi pokušaji ulaze u sljedeće treniranje.
