using System.Linq.Expressions;
using Coachess.Model.Common;
using Coachess.Model.Dtos;
using Coachess.Model.Enums;
using Coachess.Model.Exceptions;
using Coachess.Model.Localization;
using Coachess.Model.Messaging;
using Coachess.Services.Chess;
using Coachess.Services.Database.Entities;
using Coachess.Services.Database;
using Coachess.Services.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Coachess.Services.Services;

public interface IGameRealtimeNotifier
{
    Task GameUpdatedAsync(int gameId);
    Task MatchFoundAsync(int userId, int gameId);
}

public interface IGameService
{
    Task<GameDto> GetAsync(int id);
    Task<PagedResult<GameListItemDto>> GetMineAsync(GameSearch search);
    Task<GameDto> MakeMoveAsync(int id, MakeMoveRequest request);
    Task<GameDto> ResignAsync(int id);
    Task<GameDto> ClaimTimeoutAsync(int id);
    Task<GameDto> SaveComputerGameAsync(ComputerGameRequest request);
    Task<GameAnalysisDto?> GetAnalysisAsync(int id);
    Task<bool> IsParticipantAsync(int gameId, int userId);
}

public sealed class GameService(
    CoachessDbContext db,
    ICurrentUserService currentUser,
    IGameRealtimeNotifier realtime,
    IMessagePublisher publisher,
    ILogger<GameService> logger) : IGameService
{
    public async Task<GameDto> GetAsync(int id)
    {
        var userId = currentUser.UserId;
        var row = await db.Games.AsNoTracking().Where(g => g.Id == id && (g.WhiteUserId == userId || g.BlackUserId == userId || currentUser.IsAdmin))
                      .Select(Row).FirstOrDefaultAsync()
                  ?? throw new NotFoundException(L.T($"Game not found."));
        return ToDto(row);
    }

    public async Task<PagedResult<GameListItemDto>> GetMineAsync(GameSearch search)
    {
        var userId = currentUser.UserId;
        var query = db.Games.AsNoTracking().Where(g => g.WhiteUserId == userId || g.BlackUserId == userId);
        if (search.Status.HasValue)
        {
            query = query.Where(g => g.Status == search.Status);
        }

        if (!string.IsNullOrWhiteSpace(search.Search))
        {
            query = query.Where(g => (g.WhiteUser != null && g.WhiteUser.Username.Contains(search.Search)) || (g.BlackUser != null && g.BlackUser.Username.Contains(search.Search)));
        }

        var total = await query.CountAsync();
        var rows = await query.OrderByDescending(g => g.StartedAt).Skip(search.Skip).Take(search.PageSize)
            .Select(g => new
            {
                g.Id, g.WhiteUserId, g.IsVsComputer, g.ComputerLevel, g.Status, g.Result, g.WhiteRatingChange, g.BlackRatingChange, g.AnalysisStatus, g.StartedAt,
                White = g.WhiteUser != null ? g.WhiteUser.Username : null,
                Black = g.BlackUser != null ? g.BlackUser.Username : null,
                TimeControl = g.TimeControl.Name
            }).ToListAsync();
        var items = rows.Select(g =>
        {
            var isWhite = g.WhiteUserId == userId;
            var opponent = (isWhite ? g.Black : g.White) ?? L.T($"Computer (level {g.ComputerLevel})");
            // Codes; the apps show them in the selected language.
            var outcome = g.Status != GameStatus.Finished ? "InProgress"
                : g.Result == GameResult.Draw ? "Draw"
                : (g.Result == GameResult.WhiteWins) == isWhite ? "Win" : "Loss";
            return new GameListItemDto
            {
                Id = g.Id, OpponentName = opponent, MyColor = isWhite ? "White" : "Black", TimeControlName = g.TimeControl, Status = g.Status, Result = g.Result,
                Outcome = outcome, RatingChange = isWhite ? g.WhiteRatingChange : g.BlackRatingChange, AnalysisStatus = g.AnalysisStatus, StartedAt = g.StartedAt
            };
        }).ToList();
        return new PagedResult<GameListItemDto> { Items = items, TotalCount = total, Page = search.Page, PageSize = search.PageSize };
    }

    public async Task<GameDto> MakeMoveAsync(int id, MakeMoveRequest request)
    {
        var game = await LoadPlayableAsync(id);
        var userId = currentUser.UserId;
        var moves = SplitMoves(game.MovesUci);
        var whiteToMove = moves.Count % 2 == 0;
        if ((whiteToMove ? game.WhiteUserId : game.BlackUserId) != userId)
        {
            throw new BusinessException(L.T($"It is not your move."));
        }

        // The position is rebuilt from the stored moves; the client is never trusted with legality or the result.
        var position = ChessPosition.Replay(moves, out var corruptIndex)
                       ?? throw new InvalidOperationException($"Game {id} has an illegal stored move at index {corruptIndex}.");
        if (!position.TryPlay(request.Move))
        {
            throw new ValidationAppException(nameof(request.Move), L.T($"The move {request.Move} is not legal in this position."));
        }

        var now = DateTime.UtcNow;
        var increment = game.TimeControl.IncrementSeconds * 1000L;
        if (moves.Count >= 2 && game.LastMoveAt.HasValue)
        {
            var elapsed = (long)(now - game.LastMoveAt.Value).TotalMilliseconds;
            if (whiteToMove)
            {
                game.WhiteTimeMs -= elapsed;
            }
            else
            {
                game.BlackTimeMs -= elapsed;
            }
        }

        var remaining = whiteToMove ? game.WhiteTimeMs : game.BlackTimeMs;
        if (remaining <= 0)
        {
            await FinishAsync(game, whiteToMove ? GameResult.BlackWins : GameResult.WhiteWins, GameEndReason.Timeout);
            return await GetAsync(id);
        }

        if (moves.Count >= 2)
        {
            if (whiteToMove)
            {
                game.WhiteTimeMs += increment;
            }
            else
            {
                game.BlackTimeMs += increment;
            }
        }

        moves.Add(request.Move);
        game.MovesUci = string.Join(' ', moves);
        game.MoveClocksMs = string.Join(' ', SplitMoves(game.MoveClocksMs).Append((whiteToMove ? game.WhiteTimeMs : game.BlackTimeMs).ToString()));
        game.LastMoveAt = now;

        var end = EndOf(position.Outcome, moverIsWhite: whiteToMove);
        if (end is { } finished)
        {
            await FinishAsync(game, finished.Result, finished.Reason);
        }
        else
        {
            await SaveAsync();
        }

        await realtime.GameUpdatedAsync(id);
        return await GetAsync(id);
    }

    public async Task<GameDto> ResignAsync(int id)
    {
        var game = await LoadPlayableAsync(id);
        var resignerIsWhite = game.WhiteUserId == currentUser.UserId;
        var result = SplitMoves(game.MovesUci).Count < 2 ? GameResult.None : resignerIsWhite ? GameResult.BlackWins : GameResult.WhiteWins;
        await FinishAsync(game, result, result == GameResult.None ? GameEndReason.Aborted : GameEndReason.Resignation);
        await realtime.GameUpdatedAsync(id);
        return await GetAsync(id);
    }

    public async Task<GameDto> ClaimTimeoutAsync(int id)
    {
        var game = await LoadPlayableAsync(id);
        var moves = SplitMoves(game.MovesUci);
        var whiteToMove = moves.Count % 2 == 0;
        if (moves.Count < 2 || !game.LastMoveAt.HasValue)
        {
            throw new BusinessException(L.T($"The clock has not started yet."));
        }

        var elapsed = (long)(DateTime.UtcNow - game.LastMoveAt.Value).TotalMilliseconds;
        var remaining = (whiteToMove ? game.WhiteTimeMs : game.BlackTimeMs) - elapsed;
        if (remaining > 0)
        {
            throw new BusinessException(L.T($"Your opponent's time has not run out yet."));
        }

        if (whiteToMove)
        {
            game.WhiteTimeMs = 0;
        }
        else
        {
            game.BlackTimeMs = 0;
        }

        await FinishAsync(game, whiteToMove ? GameResult.BlackWins : GameResult.WhiteWins, GameEndReason.Timeout);
        await realtime.GameUpdatedAsync(id);
        return await GetAsync(id);
    }

    public async Task<GameDto> SaveComputerGameAsync(ComputerGameRequest request)
    {
        var timeControl = await db.TimeControls.AsNoTracking().FirstOrDefaultAsync(t => t.Id == request.TimeControlId)
                          ?? throw new ValidationAppException(nameof(request.TimeControlId), L.T($"The selected time control does not exist."));
        var moves = SplitMoves(request.Moves);
        var clocks = SplitMoves(request.MoveClocksMs);
        if (clocks.Count != moves.Count || clocks.Any(c => !long.TryParse(c, out var v) || v < 0))
        {
            throw new ValidationAppException(nameof(request.MoveClocksMs), L.T($"Every move must have the remaining clock time (ms)."));
        }

        var position = ChessPosition.Replay(moves, out var illegalIndex)
                       ?? throw new ValidationAppException(nameof(request.Moves), L.T($"Move {illegalIndex + 1} ({moves[illegalIndex]}) is not legal in that position."));
        var (result, endReason) = ComputerGameEnd(position, request);

        var userId = currentUser.UserId;
        var now = DateTime.UtcNow;
        var game = new Game
        {
            WhiteUserId = request.PlayAsWhite ? userId : null,
            BlackUserId = request.PlayAsWhite ? null : userId,
            TimeControlId = timeControl.Id,
            IsRated = false,
            IsVsComputer = true,
            ComputerLevel = request.Level,
            MovesUci = string.Join(' ', moves),
            MoveClocksMs = string.Join(' ', clocks),
            WhiteTimeMs = timeControl.BaseMinutes * 60_000L,
            BlackTimeMs = timeControl.BaseMinutes * 60_000L,
            Status = GameStatus.Finished,
            Result = result,
            EndReason = endReason,
            AnalysisStatus = moves.Count >= 10 ? AnalysisStatus.Pending : AnalysisStatus.NotRequested,
            StartedAt = now,
            EndedAt = now,
            LastMoveAt = now
        };
        db.Games.Add(game);
        await db.SaveChangesAsync();
        if (game.AnalysisStatus == AnalysisStatus.Pending)
        {
            await publisher.PublishAsync(QueueNames.GameAnalysis, new GameFinishedMessage { GameId = game.Id });
        }

        return await GetAsync(game.Id);
    }

    public async Task<GameAnalysisDto?> GetAnalysisAsync(int id)
    {
        await GetAsync(id);
        return await db.GameAnalyses.AsNoTracking().Where(a => a.GameId == id && a.UserId == currentUser.UserId)
            .Select(a => new GameAnalysisDto
            {
                GameId = a.GameId, OverallAccuracy = a.OverallAccuracy, OpeningAccuracy = a.OpeningAccuracy, MiddlegameAccuracy = a.MiddlegameAccuracy,
                EndgameAccuracy = a.EndgameAccuracy, RookEndgameAccuracy = a.RookEndgameAccuracy, OpeningBlunders = a.OpeningBlunders,
                MiddlegameBlunders = a.MiddlegameBlunders, EndgameBlunders = a.EndgameBlunders, TimeTroubleBlunders = a.TimeTroubleBlunders,
                MovesAnalyzed = a.MovesAnalyzed, CreatedAt = a.CreatedAt
            }).FirstOrDefaultAsync();
    }

    public Task<bool> IsParticipantAsync(int gameId, int userId) =>
        db.Games.AnyAsync(g => g.Id == gameId && (g.WhiteUserId == userId || g.BlackUserId == userId));

    private async Task<Game> LoadPlayableAsync(int id)
    {
        var userId = currentUser.UserId;
        var game = await db.Games.Include(g => g.TimeControl).Include(g => g.WhiteUser).Include(g => g.BlackUser)
                       .FirstOrDefaultAsync(g => g.Id == id && (g.WhiteUserId == userId || g.BlackUserId == userId))
                   ?? throw new NotFoundException(L.T($"Game not found."));
        if (game.Status != GameStatus.InProgress)
        {
            throw new BusinessException(L.T($"The game is over."));
        }

        return game;
    }

    private async Task FinishAsync(Game game, GameResult result, GameEndReason reason)
    {
        game.Status = result == GameResult.None ? GameStatus.Aborted : GameStatus.Finished;
        game.Result = result;
        game.EndReason = reason;
        game.EndedAt = DateTime.UtcNow;
        if (game.IsRated && result != GameResult.None && game.WhiteUser is not null && game.BlackUser is not null)
        {
            var whiteScore = result switch { GameResult.WhiteWins => 1.0, GameResult.BlackWins => 0.0, _ => 0.5 };
            var whiteChange = EloMath.Change(game.WhiteUser.Rating, game.BlackUser.Rating, whiteScore, EloMath.GameK);
            var blackChange = EloMath.Change(game.BlackUser.Rating, game.WhiteUser.Rating, 1 - whiteScore, EloMath.GameK);
            game.WhiteRatingChange = whiteChange;
            game.BlackRatingChange = blackChange;
            game.WhiteUser.Rating += whiteChange;
            game.BlackUser.Rating += blackChange;
        }

        var analyze = game.Status == GameStatus.Finished && SplitMoves(game.MovesUci).Count >= 10;
        game.AnalysisStatus = analyze ? AnalysisStatus.Pending : AnalysisStatus.NotRequested;
        await SaveAsync();
        logger.LogInformation("Game {GameId} finished: {Result} by {Reason}", game.Id, result, reason);
        if (analyze)
        {
            await publisher.PublishAsync(QueueNames.GameAnalysis, new GameFinishedMessage { GameId = game.Id });
        }

        foreach (var playerId in new[] { game.WhiteUserId, game.BlackUserId }.OfType<int>())
        {
            await publisher.NotifyAsync(playerId, $"Game over", $"Game #{game.Id} is over ({DescribeResult(result, reason)}).", NotificationType.Game);
        }
    }

    private async Task SaveAsync()
    {
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException(L.T($"The game state has changed. Refresh the board."));
        }
    }

    internal static List<string> SplitMoves(string value) => value.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();

    /// <summary>How the game ends after the last move, decided only from the position on the board.</summary>
    internal static (GameResult Result, GameEndReason Reason)? EndOf(ChessOutcome outcome, bool moverIsWhite) => outcome switch
    {
        ChessOutcome.Checkmate => (moverIsWhite ? GameResult.WhiteWins : GameResult.BlackWins, GameEndReason.Checkmate),
        ChessOutcome.Stalemate => (GameResult.Draw, GameEndReason.Stalemate),
        ChessOutcome.InsufficientMaterial => (GameResult.Draw, GameEndReason.InsufficientMaterial),
        ChessOutcome.FiftyMoveRule => (GameResult.Draw, GameEndReason.FiftyMoveRule),
        _ => null
    };

    /// <summary>
    /// A finished position decides the result by itself. Otherwise only endings the board cannot show are accepted:
    /// the player resigning, or a flag falling on the player's or the computer's clock.
    /// </summary>
    private static (GameResult, GameEndReason) ComputerGameEnd(ChessPosition position, ComputerGameRequest request)
    {
        if (EndOf(position.Outcome, moverIsWhite: !position.WhiteToMove) is { } decided)
        {
            return decided;
        }

        var playerLoses = request.PlayAsWhite ? GameResult.BlackWins : GameResult.WhiteWins;
        return request.EndReason switch
        {
            GameEndReason.Resignation when request.Result == playerLoses => (request.Result, GameEndReason.Resignation),
            GameEndReason.Timeout when request.Result == (position.WhiteToMove ? GameResult.BlackWins : GameResult.WhiteWins) => (request.Result, GameEndReason.Timeout),
            _ => throw new ValidationAppException(nameof(request.EndReason), L.T($"The game result does not match the final position."))
        };
    }

    // Returned as FormattableString so the notification translates it into each language.
    private static FormattableString DescribeResult(GameResult result, GameEndReason reason)
    {
        FormattableString outcome = result switch
        {
            GameResult.WhiteWins => $"white won",
            GameResult.BlackWins => $"black won",
            GameResult.Draw => $"draw",
            _ => $"aborted"
        };
        FormattableString how = reason switch
        {
            GameEndReason.Checkmate => $", checkmate",
            GameEndReason.Resignation => $", resignation",
            GameEndReason.Timeout => $", time ran out",
            GameEndReason.Stalemate => $", stalemate",
            GameEndReason.InsufficientMaterial => $", insufficient material",
            GameEndReason.FiftyMoveRule => $", fifty-move rule",
            _ => $""
        };
        return $"{outcome}{how}";
    }

    private sealed class GameRow
    {
        public int Id { get; init; }
        public int? WhiteUserId { get; init; }
        public int? BlackUserId { get; init; }
        public string? WhiteName { get; init; }
        public string? BlackName { get; init; }
        public int? WhiteRating { get; init; }
        public int? BlackRating { get; init; }
        public string TimeControlName { get; init; } = null!;
        public int BaseMinutes { get; init; }
        public int IncrementSeconds { get; init; }
        public bool IsRated { get; init; }
        public bool IsVsComputer { get; init; }
        public int? ComputerLevel { get; init; }
        public string MovesUci { get; init; } = null!;
        public long WhiteTimeMs { get; init; }
        public long BlackTimeMs { get; init; }
        public DateTime? LastMoveAt { get; init; }
        public GameStatus Status { get; init; }
        public GameResult Result { get; init; }
        public GameEndReason EndReason { get; init; }
        public int? WhiteRatingChange { get; init; }
        public int? BlackRatingChange { get; init; }
        public AnalysisStatus AnalysisStatus { get; init; }
        public DateTime StartedAt { get; init; }
        public DateTime? EndedAt { get; init; }
    }

    private static readonly Expression<Func<Game, GameRow>> Row = g => new GameRow
    {
        Id = g.Id,
        WhiteUserId = g.WhiteUserId,
        BlackUserId = g.BlackUserId,
        WhiteName = g.WhiteUser != null ? g.WhiteUser.Username : null,
        BlackName = g.BlackUser != null ? g.BlackUser.Username : null,
        WhiteRating = g.WhiteUser != null ? g.WhiteUser.Rating : null,
        BlackRating = g.BlackUser != null ? g.BlackUser.Rating : null,
        TimeControlName = g.TimeControl.Name,
        BaseMinutes = g.TimeControl.BaseMinutes,
        IncrementSeconds = g.TimeControl.IncrementSeconds,
        IsRated = g.IsRated,
        IsVsComputer = g.IsVsComputer,
        ComputerLevel = g.ComputerLevel,
        MovesUci = g.MovesUci,
        WhiteTimeMs = g.WhiteTimeMs,
        BlackTimeMs = g.BlackTimeMs,
        LastMoveAt = g.LastMoveAt,
        Status = g.Status,
        Result = g.Result,
        EndReason = g.EndReason,
        WhiteRatingChange = g.WhiteRatingChange,
        BlackRatingChange = g.BlackRatingChange,
        AnalysisStatus = g.AnalysisStatus,
        StartedAt = g.StartedAt,
        EndedAt = g.EndedAt
    };

    private static GameDto ToDto(GameRow g)
    {
        var computer = L.T($"Computer (level {g.ComputerLevel})");
        return new GameDto
        {
            Id = g.Id, WhiteUserId = g.WhiteUserId, BlackUserId = g.BlackUserId, WhiteName = g.WhiteName ?? computer, BlackName = g.BlackName ?? computer,
            WhiteRating = g.WhiteRating, BlackRating = g.BlackRating, TimeControlName = g.TimeControlName, BaseMinutes = g.BaseMinutes,
            IncrementSeconds = g.IncrementSeconds, IsRated = g.IsRated, IsVsComputer = g.IsVsComputer, ComputerLevel = g.ComputerLevel,
            Moves = SplitMoves(g.MovesUci), WhiteTimeMs = g.WhiteTimeMs, BlackTimeMs = g.BlackTimeMs, LastMoveAt = g.LastMoveAt, Status = g.Status,
            Result = g.Result, EndReason = g.EndReason, WhiteRatingChange = g.WhiteRatingChange, BlackRatingChange = g.BlackRatingChange,
            AnalysisStatus = g.AnalysisStatus, StartedAt = g.StartedAt, EndedAt = g.EndedAt, ServerTime = DateTime.UtcNow
        };
    }
}

public static class GameFactory
{
    public static Game Create(int whiteUserId, int blackUserId, TimeControl timeControl, int whiteRating, int blackRating) => new()
    {
        WhiteUserId = whiteUserId,
        BlackUserId = blackUserId,
        TimeControlId = timeControl.Id,
        IsRated = true,
        WhiteTimeMs = timeControl.BaseMinutes * 60_000L,
        BlackTimeMs = timeControl.BaseMinutes * 60_000L,
        Status = GameStatus.InProgress,
        Result = GameResult.None,
        EndReason = GameEndReason.None,
        AnalysisStatus = AnalysisStatus.NotRequested,
        WhiteRatingBefore = whiteRating,
        BlackRatingBefore = blackRating,
        StartedAt = DateTime.UtcNow
    };
}

public interface IMatchmakingService
{
    Task<MatchmakingTicketDto> JoinAsync(MatchmakingRequest request);
    Task<MatchmakingTicketDto> GetAsync(int ticketId);
    Task<MatchmakingTicketDto> CancelAsync(int ticketId);
}

public sealed class MatchmakingService(CoachessDbContext db, ICurrentUserService currentUser, IGameRealtimeNotifier realtime) : IMatchmakingService
{
    private static readonly TimeSpan TicketLifetime = TimeSpan.FromMinutes(10);

    public async Task<MatchmakingTicketDto> JoinAsync(MatchmakingRequest request)
    {
        var userId = currentUser.UserId;
        var timeControl = await db.TimeControls.FirstOrDefaultAsync(t => t.Id == request.TimeControlId)
                          ?? throw new ValidationAppException(nameof(request.TimeControlId), L.T($"The selected time control does not exist."));
        if (await db.Games.AnyAsync(g => g.Status == GameStatus.InProgress && !g.IsVsComputer && (g.WhiteUserId == userId || g.BlackUserId == userId)))
        {
            throw new ConflictException(L.T($"You already have a game in progress. Finish it before looking for a new opponent."));
        }

        var now = DateTime.UtcNow;
        var stale = now - TicketLifetime;
        await db.MatchmakingTickets.Where(t => t.Status == MatchmakingStatus.Searching && t.CreatedAt < stale)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.Status, MatchmakingStatus.Cancelled));
        var existing = await db.MatchmakingTickets.Where(t => t.UserId == userId && t.Status == MatchmakingStatus.Searching).FirstOrDefaultAsync();
        if (existing is not null)
        {
            existing.Status = MatchmakingStatus.Cancelled;
        }

        var rating = await db.Users.Where(u => u.Id == userId).Select(u => u.Rating).SingleAsync();
        var ticket = new MatchmakingTicket { UserId = userId, TimeControlId = timeControl.Id, Rating = rating, Status = MatchmakingStatus.Searching, CreatedAt = now };
        db.MatchmakingTickets.Add(ticket);
        await db.SaveChangesAsync();
        await TryMatchAsync(ticket, timeControl);
        return await GetAsync(ticket.Id);
    }

    public async Task<MatchmakingTicketDto> GetAsync(int ticketId)
    {
        var ticket = await db.MatchmakingTickets.Include(t => t.TimeControl).FirstOrDefaultAsync(t => t.Id == ticketId && t.UserId == currentUser.UserId)
                     ?? throw new NotFoundException(L.T($"Matchmaking request not found."));
        if (ticket.Status == MatchmakingStatus.Searching)
        {
            await TryMatchAsync(ticket, ticket.TimeControl);
        }

        var waiting = (int)((ticket.MatchedAt ?? DateTime.UtcNow) - ticket.CreatedAt).TotalSeconds;
        var range = RangeFor(waiting);
        return new MatchmakingTicketDto
        {
            Id = ticket.Id, Status = ticket.Status, TimeControlName = ticket.TimeControl.Name, RatingRangeMin = ticket.Rating - range,
            RatingRangeMax = ticket.Rating + range, WaitingSeconds = waiting, GameId = ticket.GameId
        };
    }

    public async Task<MatchmakingTicketDto> CancelAsync(int ticketId)
    {
        var ticket = await db.MatchmakingTickets.FirstOrDefaultAsync(t => t.Id == ticketId && t.UserId == currentUser.UserId)
                     ?? throw new NotFoundException(L.T($"Matchmaking request not found."));
        if (ticket.Status != MatchmakingStatus.Searching)
        {
            throw new BusinessException(L.T($"An opponent has already been found or the search was cancelled."));
        }

        ticket.Status = MatchmakingStatus.Cancelled;
        await db.SaveChangesAsync();
        return await GetAsync(ticketId);
    }

    private async Task TryMatchAsync(MatchmakingTicket ticket, TimeControl timeControl)
    {
        var waiting = (int)(DateTime.UtcNow - ticket.CreatedAt).TotalSeconds;
        var range = RangeFor(waiting);
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var opponent = await db.MatchmakingTickets
            .Where(t => t.Status == MatchmakingStatus.Searching && t.TimeControlId == ticket.TimeControlId && t.UserId != ticket.UserId
                        && t.Rating >= ticket.Rating - range && t.Rating <= ticket.Rating + range)
            .OrderBy(t => t.CreatedAt).FirstOrDefaultAsync();
        if (opponent is null)
        {
            await transaction.RollbackAsync();
            return;
        }

        var whiteFirst = (ticket.Id + opponent.Id) % 2 == 0;
        var white = whiteFirst ? ticket : opponent;
        var black = whiteFirst ? opponent : ticket;
        var game = GameFactory.Create(white.UserId, black.UserId, timeControl, white.Rating, black.Rating);
        db.Games.Add(game);
        await db.SaveChangesAsync();
        foreach (var t in new[] { ticket, opponent })
        {
            t.Status = MatchmakingStatus.Matched;
            t.MatchedAt = DateTime.UtcNow;
            t.GameId = game.Id;
        }

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        await realtime.MatchFoundAsync(opponent.UserId, game.Id);
        await realtime.MatchFoundAsync(ticket.UserId, game.Id);
    }

    private static int RangeFor(int waitingSeconds) => Math.Min(500, 100 + waitingSeconds / 10 * 50);
}
