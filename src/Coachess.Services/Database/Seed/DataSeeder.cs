using System.Text.Json;
using Coachess.Model.Common;
using Coachess.Model.Enums;
using Coachess.Services.Database.Entities;
using Coachess.Services.Infrastructure;
using Coachess.Services.Payments;
using Coachess.Services.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Coachess.Model.Localization;

namespace Coachess.Services.Database.Seed;

public sealed class DataSeeder(
    CoachessDbContext db,
    IPasswordHasher hasher,
    IStripeGateway stripe,
    CoachessSettings settings,
    ILogger<DataSeeder> logger)
{
    public const string SeedPassword = "test";
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
    private readonly Random _random = new(220334);
    private readonly DateTime _now = DateTime.UtcNow;
    private SeedFile _seed = null!;
    private Dictionary<string, User> _users = [];
    private Dictionary<string, CoachProfile> _coaches = [];
    private int _paymentCounter;
    private bool _stripeUnavailable;

    public async Task SeedAsync()
    {
        if (await db.Roles.AnyAsync())
        {
            return;
        }

        _seed = JsonSerializer.Deserialize<SeedFile>(await System.IO.File.ReadAllTextAsync(Path.Combine(settings.SeedDataPath, "seed.json")), JsonOptions)
                ?? throw new InvalidOperationException("seed.json is empty");
        var puzzles = JsonSerializer.Deserialize<List<SeedPuzzle>>(await System.IO.File.ReadAllTextAsync(Path.Combine(settings.SeedDataPath, "puzzles.json")), JsonOptions) ?? [];
        var openings = JsonSerializer.Deserialize<List<SeedOpening>>(await System.IO.File.ReadAllTextAsync(Path.Combine(settings.SeedDataPath, "openings.json")), JsonOptions) ?? [];

        logger.LogInformation("Seeding database with {Users} users and {Puzzles} puzzles", _seed.Users.Count, puzzles.Count);
        await using var transaction = await db.Database.BeginTransactionAsync();
        SeedReferenceData();
        await db.SaveChangesAsync();
        await SeedUsersAsync();
        await SeedCoachesAsync();
        var puzzleEntities = SeedPuzzles(puzzles);
        await db.SaveChangesAsync();
        SeedLearningHistory(puzzleEntities, openings);
        await db.SaveChangesAsync();
        await SeedContentAsync();
        await SeedClubsAsync(puzzleEntities);
        await SeedBookingsAsync();
        await SeedTournamentsAsync();
        await SeedSubscriptionsAsync();
        SeedSocial();
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        logger.LogInformation("Seed completed");
    }

    private void SeedReferenceData()
    {
        db.Roles.AddRange(Roles.All.Select(r => new Role { Name = r }));
        db.Countries.AddRange(_seed.Countries.Select(c => new Country { Name = c.Name, Code = c.Code }));
        db.FideTitles.AddRange(_seed.FideTitles.Select(c => new FideTitle { Name = c.Name, Code = c.Code }));
        db.Specializations.AddRange(_seed.Specializations.Select(s => new Specialization { Name = s }));
        db.PuzzleThemes.AddRange(_seed.Themes.Select(t => new PuzzleTheme { Name = t.Name, Code = t.Code, Description = t.Description }));
        db.ContentCategories.AddRange(_seed.Categories.Select(c => new ContentCategory { Name = c }));
        db.TournamentFormats.AddRange(_seed.Formats.Select(f => new TournamentFormat { Name = f.Name, Description = f.Description }));
        db.DocumentTypes.AddRange(_seed.DocumentTypes.Select(d => new DocumentType { Name = d.Name, Code = d.Code }));
        db.TimeControls.AddRange(_seed.TimeControls.Select(t => new TimeControl { Name = t.Name, Category = (TimeControlCategory)t.Category, BaseMinutes = t.BaseMinutes, IncrementSeconds = t.Increment }));
        db.SubscriptionPlans.AddRange(_seed.Plans.Select(p => new SubscriptionPlan { Name = p.Name, Interval = (SubscriptionInterval)p.Interval, PriceCents = p.PriceCents, Description = p.Description, IsActive = true }));
    }

    private async Task SeedUsersAsync()
    {
        var roles = await db.Roles.ToDictionaryAsync(r => r.Name);
        var countries = await db.Countries.ToDictionaryAsync(c => c.Code!);
        foreach (var u in _seed.Users)
        {
            var user = new User
            {
                FirstName = u.First,
                LastName = u.Last,
                Username = u.Username,
                Email = u.Email,
                PhoneNumber = "+387 61 " + _random.Next(100, 999) + " " + _random.Next(100, 999),
                Country = countries[u.Country],
                PasswordHash = hasher.Hash(SeedPassword),
                Rating = u.Rating,
                PuzzleRating = 1200,
                IsActive = true,
                CreatedAt = _now.AddDays(-_random.Next(30, 300)),
                LastSeenAt = _now.AddMinutes(-_random.Next(0, 60 * 24 * 20)),
                ProfileImage = File(u.Avatar, FileCategory.Avatar, null),
                Bio = u.Coach is null ? "A chess player who loves tactics and online tournaments." : null,
                UserRoles = u.Roles.Select(r => new UserRole { Role = roles[r] }).ToList()
            };
            db.Users.Add(user);
            _users[u.Username] = user;
        }

        _users["mobile"].LastSeenAt = _now;
        _users["coach"].LastSeenAt = _now;
        await db.SaveChangesAsync();
        foreach (var user in _users.Values)
        {
            user.ProfileImage!.OwnerUserId = user.Id;
        }
    }

    private async Task SeedCoachesAsync()
    {
        var titles = await db.FideTitles.ToDictionaryAsync(t => t.Code!);
        var specs = await db.Specializations.ToDictionaryAsync(s => s.Name);
        var docTypes = await db.DocumentTypes.ToDictionaryAsync(d => d.Code!);
        var admin = _users["desktop"];
        foreach (var u in _seed.Users.Where(x => x.Coach is not null))
        {
            var c = u.Coach!;
            var user = _users[u.Username];
            var status = Enum.Parse<VerificationStatus>(c.Status);
            var profile = new CoachProfile
            {
                User = user,
                FideTitle = titles[c.Title],
                FideId = c.FideId,
                FideRating = c.FideRating,
                YearsExperience = c.Years,
                Specialization = specs[c.Specialization],
                Biography = c.Bio,
                Methodology = c.Methodology,
                CompetitiveExperience = c.Competitive,
                SessionPriceCents = c.Price,
                VerificationStatus = status,
                SubmittedAt = _now.AddDays(-_random.Next(3, 60)),
                ReviewedAt = status == VerificationStatus.Pending ? null : _now.AddDays(-2),
                ReviewedByUser = status == VerificationStatus.Pending ? null : admin,
                RejectionReason = c.Rejection,
                Documents = c.Documents.Select(d => new CoachDocument
                {
                    DocumentType = docTypes[d.Type],
                    StoredFile = File(d.File, FileCategory.CoachDocument, user.Id),
                    UploadedAt = _now.AddDays(-3)
                }).ToList()
            };
            if (status == VerificationStatus.Approved)
            {
                foreach (var day in new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday })
                {
                    profile.Availabilities.Add(new CoachAvailability { DayOfWeek = day, StartTime = new TimeOnly(8, 0), EndTime = new TimeOnly(12, 0) });
                    profile.Availabilities.Add(new CoachAvailability { DayOfWeek = day, StartTime = new TimeOnly(14, 0), EndTime = new TimeOnly(20, 0) });
                }
            }

            db.CoachProfiles.Add(profile);
            _coaches[u.Username] = profile;
        }

        await db.SaveChangesAsync();
        foreach (var profile in _coaches.Values)
        {
            AuditTrail.Record(db, AuditEntityType.CoachVerification, profile.Id, null, nameof(VerificationStatus.Pending), profile.UserId, "Application submitted");
            if (profile.VerificationStatus != VerificationStatus.Pending)
            {
                AuditTrail.Record(db, AuditEntityType.CoachVerification, profile.Id, nameof(VerificationStatus.Pending), profile.VerificationStatus.ToString(), admin.Id,
                    profile.RejectionReason ?? "Profile verified and published");
            }
        }
    }

    private List<Puzzle> SeedPuzzles(List<SeedPuzzle> puzzles)
    {
        var themes = db.PuzzleThemes.Local.ToDictionary(t => t.Code!);
        var counters = new Dictionary<string, int>();
        var result = new List<Puzzle>();
        foreach (var p in puzzles)
        {
            var theme = themes[p.Theme];
            counters[p.Theme] = counters.GetValueOrDefault(p.Theme) + 1;
            var entity = new Puzzle
            {
                Title = $"{theme.Name} #{counters[p.Theme]}",
                Fen = p.Fen,
                SolutionMoves = string.Join(' ', p.Solution),
                Rating = p.Rating,
                PuzzleTheme = theme,
                Phase = Enum.Parse<GamePhase>(p.Phase),
                TargetWeakness = p.Theme switch
                {
                    "RookEndgame" or "PawnEndgame" => WeaknessTarget.Endgame,
                    "MateIn1" or "HangingPiece" => WeaknessTarget.TimeTrouble,
                    "Pin" or "DiscoveredAttack" => WeaknessTarget.Middlegame,
                    _ => WeaknessTarget.Tactics
                },
                Goal = p.Theme switch
                {
                    "MateIn1" or "BackRankMate" => "White to move mates in one.",
                    "MateIn2" => "White to move mates in two.",
                    "RookEndgame" or "PawnEndgame" => "White to move finds the winning plan in the endgame.",
                    _ => "White to move wins material."
                },
                IsActive = true,
                CreatedByUser = _users["desktop"],
                CreatedAt = _now.AddDays(-200)
            };
            db.Puzzles.Add(entity);
            result.Add(entity);
        }

        return result;
    }

    private void SeedLearningHistory(List<Puzzle> puzzles, List<SeedOpening> openings)
    {
        var timeControls = db.TimeControls.Local.ToList();
        var themeCodes = db.PuzzleThemes.Local.ToDictionary(t => t.Id, t => t.Code!);
        var players = _seed.Users.Where(u => u.Username != "desktop").ToList();
        var skills = players.ToDictionary(u => u.Username, u => LatentSkill.Create(u, _random));

        var gameCount = players.Count * 6;
        for (var i = 0; i < gameCount; i++)
        {
            var white = players[_random.Next(players.Count)];
            var black = players[_random.Next(players.Count)];
            if (white.Username == black.Username)
            {
                continue;
            }

            var played = _now.AddDays(-_random.Next(1, 120)).AddMinutes(-_random.Next(0, 1440));
            var opening = openings[_random.Next(openings.Count)];
            var whiteUser = _users[white.Username];
            var blackUser = _users[black.Username];
            var expected = EloMath.Expected(skills[white.Username].Base, skills[black.Username].Base);
            var roll = _random.NextDouble();
            var result = roll < expected - 0.05 ? GameResult.WhiteWins : roll < expected + 0.05 ? GameResult.Draw : GameResult.BlackWins;
            var tc = timeControls[_random.Next(timeControls.Count)];
            var plies = opening.Moves.Split(' ').Length;
            var game = new Game
            {
                WhiteUser = whiteUser,
                BlackUser = blackUser,
                TimeControl = tc,
                IsRated = true,
                MovesUci = opening.Moves,
                MoveClocksMs = string.Join(' ', Enumerable.Range(1, plies).Select(n => Math.Max(1000, tc.BaseMinutes * 60_000L - n * 2500L))),
                WhiteTimeMs = tc.BaseMinutes * 60_000L,
                BlackTimeMs = tc.BaseMinutes * 60_000L,
                LastMoveAt = played.AddMinutes(tc.BaseMinutes),
                Status = GameStatus.Finished,
                Result = result,
                EndReason = result == GameResult.Draw ? GameEndReason.DrawAgreement : GameEndReason.Resignation,
                WhiteRatingBefore = whiteUser.Rating,
                BlackRatingBefore = blackUser.Rating,
                WhiteRatingChange = 0,
                BlackRatingChange = 0,
                AnalysisStatus = AnalysisStatus.Completed,
                StartedAt = played,
                EndedAt = played.AddMinutes(tc.BaseMinutes * 2)
            };
            db.Games.Add(game);
            foreach (var (seedUser, user) in new[] { (white, whiteUser), (black, blackUser) })
            {
                var skill = skills[seedUser.Username];
                double Accuracy(double offset) => Math.Clamp(74 + offset / 10 + Gaussian() * 6, 25, 99);
                var opening1 = Accuracy(skill.Phase[GamePhase.Opening]);
                var middle = Accuracy(skill.Phase[GamePhase.Middlegame]);
                var end = Accuracy(skill.Phase[GamePhase.Endgame]);
                var rook = Accuracy(skill.Phase[GamePhase.Endgame] + skill.Themes.GetValueOrDefault("RookEndgame"));
                game.Analyses.Add(new GameAnalysis
                {
                    User = user,
                    OpeningAccuracy = Math.Round(opening1, 1),
                    MiddlegameAccuracy = Math.Round(middle, 1),
                    EndgameAccuracy = _random.NextDouble() < 0.7 ? Math.Round(end, 1) : null,
                    RookEndgameAccuracy = _random.NextDouble() < 0.45 ? Math.Round(rook, 1) : null,
                    OverallAccuracy = Math.Round((opening1 + middle + end) / 3, 1),
                    OpeningBlunders = Blunders(opening1),
                    MiddlegameBlunders = Blunders(middle),
                    EndgameBlunders = Blunders(end),
                    TimeTroubleBlunders = Math.Max(0, (int)Math.Round(skill.TimeTrouble + Gaussian() * 0.7)),
                    MovesAnalyzed = plies / 2,
                    CreatedAt = game.EndedAt!.Value.AddMinutes(2)
                });
            }
        }

        foreach (var seedUser in players)
        {
            var skill = skills[seedUser.Username];
            var user = _users[seedUser.Username];
            var rating = (int)Math.Round(1200 + (skill.Base - 1200) * 0.7);
            var attempts = seedUser.Username == "mobile" ? 90 : _random.Next(35, 80);
            var dates = Enumerable.Range(0, attempts).Select(_ => _now.AddDays(-_random.Next(1, 110)).AddMinutes(-_random.Next(0, 1440))).OrderBy(d => d).ToList();
            if (seedUser.Username == "mobile")
            {
                dates.AddRange([_now.AddDays(-2).AddHours(-3), _now.AddDays(-1).AddHours(-2), _now.AddHours(-1)]);
            }

            foreach (var date in dates)
            {
                var near = puzzles.Where(p => Math.Abs(p.Rating - rating) < 450).ToList();
                var puzzle = (near.Count > 0 ? near : puzzles)[_random.Next(near.Count > 0 ? near.Count : puzzles.Count)];
                var mode = _random.NextDouble() switch { < 0.55 => PuzzleMode.Custom, < 0.7 => PuzzleMode.Daily, < 0.85 => PuzzleMode.Rush, _ => PuzzleMode.Survival };
                var code = themeCodes[puzzle.PuzzleThemeId];
                var effective = skill.Base + skill.Themes.GetValueOrDefault(code) + 0.6 * skill.Phase[puzzle.Phase] - (mode is PuzzleMode.Rush or PuzzleMode.Survival ? 90 : 0);
                var probability = 1 / (1 + Math.Exp(-(effective - puzzle.Rating) / 140.0));
                var solved = _random.NextDouble() < probability;
                var after = Math.Max(100, rating + EloMath.Change(rating, puzzle.Rating, solved ? 1 : 0, EloMath.PuzzleK));
                db.PuzzleAttempts.Add(new PuzzleAttempt
                {
                    User = user,
                    Puzzle = puzzle,
                    Solved = solved,
                    TimeSpentSeconds = Math.Clamp((int)(solved ? 25 + (puzzle.Rating - effective + 400) / 12 + Gaussian() * 10 : 60 + Gaussian() * 25), 3, 600),
                    MistakesCount = solved ? (_random.NextDouble() < 0.2 ? 1 : 0) : 1 + _random.Next(0, 3),
                    Mode = mode,
                    UserRatingBefore = rating,
                    UserRatingAfter = after,
                    UserGameRating = user.Rating,
                    CreatedAt = date
                });
                rating = after;
            }

            user.PuzzleRating = rating;
        }
    }

    private async Task SeedContentAsync()
    {
        var categories = db.ContentCategories.Local.ToDictionary(c => c.Name);
        var themes = db.PuzzleThemes.Local.ToDictionary(t => t.Code!);
        foreach (var v in _seed.Videos)
        {
            db.VideoGuides.Add(new VideoGuide
            {
                Title = v.Title,
                Description = v.Description,
                ContentCategory = categories[v.Category],
                CoachProfile = v.Author is null ? null : _coaches.GetValueOrDefault(v.Author),
                VideoUrl = v.Url,
                DurationMinutes = v.Minutes,
                IsPremium = v.Premium,
                ThumbnailFile = File(v.Image, FileCategory.Thumbnail, _users["desktop"].Id),
                PuzzleTheme = v.Theme is null ? null : themes[v.Theme],
                Phase = v.Phase is null ? null : Enum.Parse<GamePhase>(v.Phase),
                IsActive = true,
                ViewCount = _random.Next(40, 2500),
                CreatedAt = _now.AddDays(-_random.Next(5, 150))
            });
        }

        foreach (var c in _seed.Courses)
        {
            var course = new Course
            {
                Title = c.Title,
                Description = c.Description,
                ContentCategory = categories[c.Category],
                Level = (DifficultyLevel)c.Level,
                IsPremium = c.Premium,
                CoachProfile = _coaches.GetValueOrDefault(c.Author),
                ImageFile = File(c.Image, FileCategory.CourseImage, _users["desktop"].Id),
                PuzzleTheme = c.Theme is null ? null : themes[c.Theme],
                Phase = c.Phase is null ? null : Enum.Parse<GamePhase>(c.Phase),
                IsActive = true,
                CreatedAt = _now.AddDays(-_random.Next(10, 200)),
                Lessons = c.Lessons.Select((l, i) => new CourseLesson { OrderNo = i + 1, Title = l.Title, Content = l.Content, Fen = l.Fen }).ToList()
            };
            db.Courses.Add(course);
        }

        await db.SaveChangesAsync();
        var mobile = _users["mobile"];
        foreach (var lesson in db.CourseLessons.Local.Where(l => l.Course.Title == "Basic tactics course" || (l.Course.Title == "Pawn endgames" && l.OrderNo == 1)))
        {
            db.LessonProgresses.Add(new LessonProgress { User = mobile, CourseLesson = lesson, CompletedAt = _now.AddDays(-_random.Next(1, 20)) });
        }
    }

    private async Task SeedClubsAsync(List<Puzzle> puzzles)
    {
        var countries = db.Countries.Local.ToDictionary(c => c.Code!);
        var players = _users.Values.Where(u => u.Username != "desktop").ToList();
        foreach (var (c, index) in _seed.Clubs.Select((c, i) => (c, i)))
        {
            var owner = _users[c.Owner];
            var club = new Club
            {
                Name = c.Name,
                Description = c.Description,
                Country = countries[c.Country],
                LogoFile = File(c.Logo, FileCategory.ClubLogo, owner.Id),
                OwnerUser = owner,
                InviteCode = SecureCodes.AlphanumericCode(8),
                IsActive = true,
                CreatedAt = _now.AddDays(-150 + index * 20)
            };
            club.Memberships.Add(new ClubMembership { User = owner, Role = ClubRole.Admin, JoinedAt = club.CreatedAt });
            foreach (var member in players.Where(p => p != owner).OrderBy(_ => _random.Next()).Take(12 + index * 3))
            {
                club.Memberships.Add(new ClubMembership { User = member, Role = ClubRole.Member, JoinedAt = club.CreatedAt.AddDays(_random.Next(1, 100)) });
            }

            if (index < 2 && club.Memberships.All(m => m.User != _users["mobile"]))
            {
                club.Memberships.Add(new ClubMembership { User = _users["mobile"], Role = ClubRole.Member, JoinedAt = _now.AddDays(-30) });
            }

            foreach (var (p, j) in c.Posts.Select((p, j) => (p, j)))
            {
                var post = new ClubPost
                {
                    AuthorUser = owner, Title = p.Title, Content = p.Content, ImageFile = File(p.Image, FileCategory.PostImage, owner.Id),
                    CreatedAt = _now.AddDays(-(j + 1) * 3)
                };
                foreach (var commenter in club.Memberships.Select(m => m.User).Where(u => u != owner).Take(2))
                {
                    post.Comments.Add(new ClubPostComment { AuthorUser = commenter, Content = "Great post, see you at the board!", CreatedAt = post.CreatedAt.AddHours(5) });
                }

                club.Posts.Add(post);
            }

            foreach (var e in c.Events)
            {
                var clubEvent = new ClubEvent
                {
                    Title = e.Title, Description = e.Description, StartsAt = _now.Date.AddDays(e.InDays).AddHours(19), Location = e.Location, Capacity = e.Capacity,
                    CreatedByUser = owner, CreatedAt = _now.AddDays(-5)
                };
                foreach (var participant in club.Memberships.Select(m => m.User).Take(5))
                {
                    clubEvent.Registrations.Add(new ClubEventRegistration { User = participant, CreatedAt = _now.AddDays(-2) });
                }

                club.Events.Add(clubEvent);
            }

            db.Clubs.Add(club);
            if (c.Name == "Balkan Tactics Club")
            {
                foreach (var puzzle in puzzles.Where(p => p.Rating < 1400).Take(3))
                {
                    puzzle.Club = club;
                }
            }
        }

        await db.SaveChangesAsync();
    }

    private async Task SeedBookingsAsync()
    {
        var mobile = _users["mobile"];
        var coach = _coaches["coach"];
        var approved = _coaches.Values.Where(c => c.VerificationStatus == VerificationStatus.Approved).ToList();
        var students = _users.Values.Where(u => u.Username != "desktop" && u.CoachProfile is null).ToList();

        var completed = Booking(coach, mobile, NextSlot(-9, 15), SessionFormat.VideoCall, BookingStatus.Completed, "Analysis of rook endgames from my games");
        completed.CoachFeedback = "Great progress in the technique of cutting off the king. Homework: 10 Lucena/Philidor positions.";
        var upcoming = Booking(coach, mobile, NextSlot(4, 16), SessionFormat.VideoCall, BookingStatus.Confirmed, "Opening preparation for a tournament");
        var pgn = Booking(_coaches["elena.kovac"], mobile, NextSlot(6, 9), SessionFormat.PgnAnalysis, BookingStatus.Pending, "Analysis of my game from the Winter Open");
        pgn.PgnText = "1. e4 c5 2. Nf3 d6 3. d4 cxd4 4. Nxd4 Nf6 5. Nc3 a6 6. Be3 e5 7. Nb3 Be6 8. f3 Be7";

        var bookings = new List<TrainingBooking> { completed, upcoming, pgn };
        foreach (var (profile, i) in approved.Select((c, i) => (c, i)))
        {
            foreach (var student in students.Skip(3 + i * 4).Take(4))
            {
                var past = Booking(profile, student, NextSlot(-(5 + bookings.Count % 20), 10 + bookings.Count % 8), SessionFormat.VideoCall, BookingStatus.Completed, "General training");
                bookings.Add(past);
                db.Reviews.Add(new Review
                {
                    CoachProfile = profile, AuthorUser = student, Rating = _random.Next(4, 6),
                    Comment = new[] { "Great coach, clear explanations and concrete tasks.", "I learned a lot about planning, highly recommended!", "Patient and knowledgeable, the sessions are very dynamic." }[_random.Next(3)],
                    CreatedAt = past.CompletedAt!.Value.AddHours(3)
                });
            }
        }

        db.TrainingBookings.AddRange(bookings);
        await db.SaveChangesAsync();
        foreach (var booking in bookings)
        {
            AuditTrail.Record(db, AuditEntityType.TrainingBooking, booking.Id, null, nameof(BookingStatus.Pending), booking.StudentUserId, "Booking created");
            if (booking.Status != BookingStatus.Pending)
            {
                await AddPaymentAsync(booking.StudentUser, PaymentPurpose.TrainingBooking, booking.PriceCents, $"Private training – {booking.CoachProfile.User.FullName}",
                    booking.ConfirmedAt!.Value, p => p.TrainingBooking = booking, booking.CoachProfile);
                AuditTrail.Record(db, AuditEntityType.TrainingBooking, booking.Id, nameof(BookingStatus.Pending), nameof(BookingStatus.Confirmed), booking.StudentUserId, "Payment confirmed");
            }

            if (booking.Status == BookingStatus.Completed)
            {
                AuditTrail.Record(db, AuditEntityType.TrainingBooking, booking.Id, nameof(BookingStatus.Confirmed), nameof(BookingStatus.Completed), booking.CoachProfile.UserId, "Training held");
            }
        }

        var sessions = new[]
        {
            ("Masterclass: Rook endgames", coach, DifficultyLevel.Advanced, 5, 12, 1500L),
            ("Workshop: The Sicilian Defence", _coaches["elena.kovac"], DifficultyLevel.Intermediate, 7, 10, 1200L),
            ("Tactics training for beginners", _coaches["mehmed.sabanovic"], DifficultyLevel.Beginner, 3, 15, 0L),
            ("Strategy and plans", _coaches["jonas.berg"], DifficultyLevel.Master, 10, 8, 2500L)
        };
        foreach (var (title, profile, level, days, capacity, price) in sessions)
        {
            var session = new GroupSession
            {
                CoachProfile = profile, Title = title, Description = $"{title} – small-group work with analysis of typical positions and participants' questions.",
                Level = level, StartsAt = _now.Date.AddDays(days).AddHours(18), DurationMinutes = 90, Capacity = capacity, PricePerSeatCents = price,
                Status = GroupSessionStatus.Scheduled, CreatedAt = _now.AddDays(-10)
            };
            foreach (var student in students.OrderBy(_ => _random.Next()).Take(capacity / 2))
            {
                session.Enrollments.Add(new GroupSessionEnrollment { User = student, PriceCents = price, Status = BookingStatus.Confirmed, CreatedAt = _now.AddDays(-4), ConfirmedAt = _now.AddDays(-4) });
            }

            db.GroupSessions.Add(session);
        }

        var finished = new GroupSession
        {
            CoachProfile = coach, Title = "Endgames in practice (held)", Description = "A completed workshop on practical endgames.", Level = DifficultyLevel.Intermediate,
            StartsAt = _now.Date.AddDays(-14).AddHours(18), DurationMinutes = 90, Capacity = 10, PricePerSeatCents = 1000, Status = GroupSessionStatus.Completed, CreatedAt = _now.AddDays(-30)
        };
        finished.Enrollments.Add(new GroupSessionEnrollment { User = mobile, PriceCents = 1000, Status = BookingStatus.Completed, CreatedAt = _now.AddDays(-20), ConfirmedAt = _now.AddDays(-20) });
        db.GroupSessions.Add(finished);
        await db.SaveChangesAsync();

        foreach (var enrollment in db.GroupSessionEnrollments.Local.Where(e => e.PriceCents > 0).ToList())
        {
            await AddPaymentAsync(enrollment.User, PaymentPurpose.GroupSession, enrollment.PriceCents, $"Group session – {enrollment.GroupSession.Title}",
                enrollment.ConfirmedAt!.Value, p => p.GroupSessionEnrollment = enrollment, enrollment.GroupSession.CoachProfile);
        }
    }

    private async Task SeedTournamentsAsync()
    {
        var formats = db.TournamentFormats.Local.ToDictionary(f => f.Name);
        var timeControls = db.TimeControls.Local.ToDictionary(t => t.Name);
        var players = _users.Values.Where(u => u.Username is not "desktop" and not "mobile").ToList();
        foreach (var t in _seed.Tournaments)
        {
            var status = Enum.Parse<TournamentStatus>(t.Status);
            var startsAt = _now.Date.AddDays(t.StartsInDays).AddHours(17);
            var tournament = new Tournament
            {
                Name = t.Name, Description = t.Description, TournamentFormat = formats[t.Format], TimeControl = timeControls[t.TimeControl], Rounds = t.Rounds,
                MaxPlayers = t.MaxPlayers, EntryFeeCents = t.EntryFee, PrizeFundCents = t.PrizeFund, StartsAt = startsAt, RegistrationDeadline = startsAt.AddHours(-2),
                Status = status, IsPremiumFreeEntry = t.PremiumFree, ImageFile = File(t.Image, FileCategory.TournamentImage, _users["desktop"].Id),
                CreatedByUser = _users["desktop"], CreatedAt = startsAt.AddDays(-30)
            };
            if (status != TournamentStatus.Draft)
            {
                var count = Math.Min(t.MaxPlayers - 1, status == TournamentStatus.Open ? _random.Next(3, 9) : _random.Next(8, 16));
                var registrationStatus = status == TournamentStatus.Completed ? BookingStatus.Completed : BookingStatus.Confirmed;
                foreach (var player in players.OrderBy(_ => _random.Next()).Take(count))
                {
                    tournament.Registrations.Add(new TournamentRegistration
                    {
                        User = player, PriceCents = t.EntryFee, Status = registrationStatus, CreatedAt = startsAt.AddDays(-10), ConfirmedAt = startsAt.AddDays(-10)
                    });
                }
            }

            if (t.Name == "Bullet Knockout" || t.Name == "Autumn Rapid Cup")
            {
                tournament.Registrations.Add(new TournamentRegistration
                {
                    User = _users["mobile"], PriceCents = t.EntryFee, Status = status == TournamentStatus.Completed ? BookingStatus.Completed : BookingStatus.Confirmed,
                    CreatedAt = startsAt.AddDays(-7), ConfirmedAt = startsAt.AddDays(-7)
                });
            }

            db.Tournaments.Add(tournament);
        }

        await db.SaveChangesAsync();
        foreach (var registration in db.TournamentRegistrations.Local.Where(r => r.PriceCents > 0).ToList())
        {
            await AddPaymentAsync(registration.User, PaymentPurpose.Tournament, registration.PriceCents, $"Entry fee – {registration.Tournament.Name}",
                registration.ConfirmedAt!.Value, p => p.TournamentRegistration = registration, null);
        }
    }

    private async Task SeedSubscriptionsAsync()
    {
        var plans = db.SubscriptionPlans.Local.OrderBy(p => p.Interval).ToList();
        var premiumUsers = _seed.Users.Where(u => u.Premium).Select(u => _users[u.Username]).Append(_users["coach"]).ToList();
        foreach (var (user, i) in premiumUsers.Select((u, i) => (u, i)))
        {
            var plan = plans[i % plans.Count];
            var starts = _now.AddDays(-_random.Next(1, 20));
            var subscription = new Subscription
            {
                User = user, SubscriptionPlan = plan, PriceCents = plan.PriceCents, Status = SubscriptionStatus.Active, StartsAt = starts,
                EndsAt = plan.Interval == SubscriptionInterval.Yearly ? starts.AddYears(1) : starts.AddMonths(1), CreatedAt = starts
            };
            db.Subscriptions.Add(subscription);
            await AddPaymentAsync(user, PaymentPurpose.Subscription, plan.PriceCents, $"Coachess Premium – {plan.Name}", starts, p => p.Subscription = subscription, null);
        }

        await db.SaveChangesAsync();
    }

    private void SeedSocial()
    {
        var mobile = _users["mobile"];
        var players = _users.Values.Where(u => u.Username is not "desktop" and not "mobile" && u.CoachProfile is null).ToList();
        foreach (var friend in players.Take(6).Append(_users["coach"]))
        {
            db.Friendships.Add(new Friendship { Requester = mobile, Addressee = friend, Status = FriendshipStatus.Accepted, CreatedAt = _now.AddDays(-40), RespondedAt = _now.AddDays(-39) });
        }

        db.Friendships.Add(new Friendship { Requester = players[7], Addressee = mobile, Status = FriendshipStatus.Pending, CreatedAt = _now.AddHours(-5) });
        db.Friendships.Add(new Friendship { Requester = players[8], Addressee = mobile, Status = FriendshipStatus.Pending, CreatedAt = _now.AddHours(-30) });
        db.DirectMessages.AddRange(
            new DirectMessage { Sender = players[0], Receiver = mobile, Content = "Shall we play blitz tonight?", SentAt = _now.AddHours(-3) },
            new DirectMessage { Sender = mobile, Receiver = players[0], Content = "Sure, at 8 pm!", SentAt = _now.AddHours(-2), ReadAt = _now.AddHours(-2) });

        var notifications = new (User User, FormattableString Title, FormattableString Message, NotificationType Type, bool Read)[]
        {
            (mobile, $"Welcome to Coachess", $"Your account is ready. Try the personalized puzzles!", NotificationType.System, true),
            (mobile, $"Training confirmed", $"Your training with GM Ivan Sokolov is confirmed.", NotificationType.Booking, false),
            (mobile, $"New friend request", $"{players[7].Username} sent you a friend request.", NotificationType.Social, false),
            (_users["desktop"], $"New coach applications", $"Two coach applications are waiting for verification.", NotificationType.Verification, false),
            (_users["coach"], $"New booking", $"You have a new confirmed booking.", NotificationType.Booking, false)
        };
        foreach (var n in notifications)
        {
            var title = L.Both(n.Title);
            var message = L.Both(n.Message);
            db.Notifications.Add(new Notification
            {
                User = n.User, Title = title.En, Message = message.En, TitleBs = title.Bs, MessageBs = message.Bs, Type = n.Type, IsRead = n.Read,
                CreatedAt = _now.AddHours(-_random.Next(1, 48)), ReadAt = n.Read ? _now : null
            });
        }
    }

    private TrainingBooking Booking(CoachProfile coach, User student, DateTime start, SessionFormat format, BookingStatus status, string focus)
    {
        var created = status == BookingStatus.Pending ? _now.AddMinutes(-5) : start.AddDays(-5) < _now ? start.AddDays(-5) : _now.AddDays(-1);
        return new TrainingBooking
        {
            CoachProfile = coach, StudentUser = student, StartsAt = start, EndsAt = start.AddMinutes(60), DurationMinutes = 60, Format = format, Focus = focus,
            PriceCents = coach.SessionPriceCents, Status = status, CreatedAt = created,
            ConfirmedAt = status == BookingStatus.Pending ? null : created.AddMinutes(3),
            CompletedAt = status == BookingStatus.Completed ? start.AddMinutes(60) : null
        };
    }

    private DateTime NextSlot(int days, int hour)
    {
        var date = _now.Date.AddDays(days);
        while (date.DayOfWeek == DayOfWeek.Sunday)
        {
            date = date.AddDays(days >= 0 ? 1 : -1);
        }

        return date.AddHours(hour);
    }

    private async Task AddPaymentAsync(User user, PaymentPurpose purpose, long amount, string description, DateTime paidAt, Action<Payment> link, CoachProfile? coach)
    {
        _paymentCounter++;
        if (_stripeUnavailable)
        {
            return;
        }

        StripeIntent intent;
        try
        {
            intent = await stripe.CreateConfirmedSandboxPaymentAsync(amount, description, $"coachess-seed-{_paymentCounter}-{purpose}-{amount}-{_now:yyyyMMddHH}");
        }
        catch (Exception ex) when (ex is Stripe.StripeException or HttpRequestException or Model.Exceptions.AppException)
        {
            _stripeUnavailable = true;
            logger.LogWarning("Stripe sandbox is not reachable with the configured STRIPE_SECRET_KEY ({Message}); seed items are created without payment records", ex.Message);
            return;
        }

        var (fee, payout) = PriceCalculator.Split(intent.AmountReceived, settings.PlatformCommissionPercent, coach is not null);
        var payment = new Payment
        {
            User = user, Purpose = purpose, CoachProfile = coach, Description = description, AmountCents = amount, AmountChargedCents = intent.AmountReceived,
            PlatformFeeCents = fee, CoachPayoutCents = payout, PayoutStatus = payout > 0 ? (paidAt < _now.AddDays(-7) ? PayoutStatus.Paid : PayoutStatus.Pending) : PayoutStatus.NotApplicable,
            Currency = settings.Currency, StripePaymentIntentId = intent.Id, Status = PaymentStatus.Succeeded, CreatedAt = paidAt.AddMinutes(-2), PaidAt = paidAt
        };
        link(payment);
        db.Payments.Add(payment);
    }

    private StoredFile File(string name, FileCategory category, int? ownerId)
    {
        var data = System.IO.File.ReadAllBytes(Path.Combine(settings.SeedDataPath, "Images", name));
        var contentType = FileValidation.Detect(data) ?? throw new InvalidOperationException($"Seed file {name} has unknown format");
        var file = new StoredFile { FileName = name, ContentType = contentType, SizeBytes = data.Length, Data = data, Category = category, OwnerUserId = ownerId, CreatedAt = _now.AddDays(-60) };
        db.StoredFiles.Add(file);
        return file;
    }

    private int Blunders(double accuracy) => Math.Max(0, (int)Math.Round((86 - accuracy) / 9 + Gaussian() * 0.6));

    private double Gaussian()
    {
        var u1 = 1.0 - _random.NextDouble();
        var u2 = 1.0 - _random.NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Sin(2.0 * Math.PI * u2);
    }

    private sealed class LatentSkill
    {
        public double Base { get; private init; }
        public Dictionary<string, double> Themes { get; } = [];
        public Dictionary<GamePhase, double> Phase { get; } = [];
        public double TimeTrouble { get; private init; }

        public static LatentSkill Create(SeedUser user, Random random)
        {
            double G() => Math.Sqrt(-2.0 * Math.Log(1.0 - random.NextDouble())) * Math.Sin(2.0 * Math.PI * random.NextDouble());
            var skill = new LatentSkill { Base = user.Skill, TimeTrouble = Math.Max(0, 0.8 + G() * 0.6) };
            foreach (var code in new[] { "MateIn1", "MateIn2", "BackRankMate", "Fork", "Pin", "Skewer", "DiscoveredAttack", "HangingPiece", "RookEndgame", "PawnEndgame" })
            {
                skill.Themes[code] = G() * 140;
            }

            foreach (var phase in Enum.GetValues<GamePhase>())
            {
                skill.Phase[phase] = G() * 110;
            }

            if (user.WeakTheme is not null)
            {
                skill.Themes[user.WeakTheme] = -260;
            }

            if (user.WeakPhase is not null)
            {
                skill.Phase[Enum.Parse<GamePhase>(user.WeakPhase)] = -170;
            }

            return skill;
        }
    }
}

internal sealed class SeedFile
{
    public List<SeedNamed> Countries { get; set; } = [];
    public List<SeedNamed> FideTitles { get; set; } = [];
    public List<string> Specializations { get; set; } = [];
    public List<SeedNamed> Themes { get; set; } = [];
    public List<string> Categories { get; set; } = [];
    public List<SeedNamed> Formats { get; set; } = [];
    public List<SeedNamed> DocumentTypes { get; set; } = [];
    public List<SeedTimeControl> TimeControls { get; set; } = [];
    public List<SeedPlan> Plans { get; set; } = [];
    public List<SeedUser> Users { get; set; } = [];
    public List<SeedVideo> Videos { get; set; } = [];
    public List<SeedCourse> Courses { get; set; } = [];
    public List<SeedClub> Clubs { get; set; } = [];
    public List<SeedTournament> Tournaments { get; set; } = [];
}

internal sealed class SeedNamed
{
    public string Name { get; set; } = null!;
    public string? Code { get; set; }
    public string? Description { get; set; }
}

internal sealed class SeedTimeControl
{
    public string Name { get; set; } = null!;
    public int Category { get; set; }
    public int BaseMinutes { get; set; }
    public int Increment { get; set; }
}

internal sealed class SeedPlan
{
    public string Name { get; set; } = null!;
    public int Interval { get; set; }
    public long PriceCents { get; set; }
    public string Description { get; set; } = null!;
}

internal sealed class SeedUser
{
    public string Username { get; set; } = null!;
    public string First { get; set; } = null!;
    public string Last { get; set; } = null!;
    public string Email { get; set; } = null!;
    public string Country { get; set; } = null!;
    public List<string> Roles { get; set; } = [];
    public int Rating { get; set; }
    public int Skill { get; set; }
    public bool Premium { get; set; }
    public string? WeakTheme { get; set; }
    public string? WeakPhase { get; set; }
    public string Avatar { get; set; } = null!;
    public SeedCoach? Coach { get; set; }
}

internal sealed class SeedCoach
{
    public string Title { get; set; } = null!;
    public string FideId { get; set; } = null!;
    public int FideRating { get; set; }
    public int Years { get; set; }
    public string Specialization { get; set; } = null!;
    public long Price { get; set; }
    public string Status { get; set; } = null!;
    public string Bio { get; set; } = null!;
    public string? Methodology { get; set; }
    public string? Competitive { get; set; }
    public string? Rejection { get; set; }
    public List<SeedDocument> Documents { get; set; } = [];
}

internal sealed class SeedDocument
{
    public string Type { get; set; } = null!;
    public string File { get; set; } = null!;
}

internal sealed class SeedVideo
{
    public string Title { get; set; } = null!;
    public string Category { get; set; } = null!;
    public string? Author { get; set; }
    public int Minutes { get; set; }
    public bool Premium { get; set; }
    public string? Theme { get; set; }
    public string? Phase { get; set; }
    public string Url { get; set; } = null!;
    public string Image { get; set; } = null!;
    public string Description { get; set; } = null!;
}

internal sealed class SeedCourse
{
    public string Title { get; set; } = null!;
    public string Category { get; set; } = null!;
    public int Level { get; set; }
    public bool Premium { get; set; }
    public string Author { get; set; } = null!;
    public string? Theme { get; set; }
    public string? Phase { get; set; }
    public string Image { get; set; } = null!;
    public string Description { get; set; } = null!;
    public List<SeedLesson> Lessons { get; set; } = [];
}

internal sealed class SeedLesson
{
    public string Title { get; set; } = null!;
    public string Content { get; set; } = null!;
    public string? Fen { get; set; }
}

internal sealed class SeedClub
{
    public string Name { get; set; } = null!;
    public string Country { get; set; } = null!;
    public string Owner { get; set; } = null!;
    public string Description { get; set; } = null!;
    public string Logo { get; set; } = null!;
    public List<SeedPost> Posts { get; set; } = [];
    public List<SeedEvent> Events { get; set; } = [];
}

internal sealed class SeedPost
{
    public string Title { get; set; } = null!;
    public string Content { get; set; } = null!;
    public string Image { get; set; } = null!;
}

internal sealed class SeedEvent
{
    public string Title { get; set; } = null!;
    public string Description { get; set; } = null!;
    public int InDays { get; set; }
    public string? Location { get; set; }
    public int? Capacity { get; set; }
}

internal sealed class SeedTournament
{
    public string Name { get; set; } = null!;
    public string Format { get; set; } = null!;
    public string TimeControl { get; set; } = null!;
    public int Rounds { get; set; }
    public int MaxPlayers { get; set; }
    public long EntryFee { get; set; }
    public long PrizeFund { get; set; }
    public int StartsInDays { get; set; }
    public string Status { get; set; } = null!;
    public bool PremiumFree { get; set; }
    public string Description { get; set; } = null!;
    public string Image { get; set; } = null!;
}

internal sealed class SeedPuzzle
{
    public string Fen { get; set; } = null!;
    public List<string> Solution { get; set; } = [];
    public string Theme { get; set; } = null!;
    public string Phase { get; set; } = null!;
    public int Rating { get; set; }
}

internal sealed class SeedOpening
{
    public string Name { get; set; } = null!;
    public string Moves { get; set; } = null!;
}
