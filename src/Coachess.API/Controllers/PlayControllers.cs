using Coachess.Model.Common;
using Coachess.Model.Dtos;
using Coachess.Model.Localization;
using Coachess.Services.Recommender;
using Coachess.Services.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Coachess.API.Controllers;

public sealed class PuzzlesController(IPuzzleService puzzles) : ApiControllerBase
{
    [HttpGet]
    public Task<PagedResult<PuzzleListItemDto>> Search([FromQuery] PuzzleSearch search) => puzzles.SearchAsync(search);

    [HttpGet("{id:int}")]
    public Task<PuzzleDto> Get(int id) => puzzles.GetAsync(id);

    [HttpGet("daily")]
    public Task<PuzzleDto> Daily() => puzzles.GetDailyAsync();

    [HttpGet("batch")]
    public Task<IReadOnlyList<PuzzleDto>> Batch([FromQuery] PuzzleBatchRequest request) => puzzles.GetBatchAsync(request);

    [HttpGet("stats/me")]
    public Task<PuzzleStatsDto> MyStats() => puzzles.GetMyStatsAsync();

    [HttpPost("{id:int}/attempts")]
    public Task<PuzzleAttemptResultDto> Attempt(int id, PuzzleAttemptRequest request) => puzzles.SubmitAttemptAsync(id, request);

    [HttpPost]
    public Task<PuzzleDto> Create(PuzzleUpsertRequest request) => puzzles.CreateAsync(request);

    [HttpPut("{id:int}")]
    public Task<PuzzleDto> Update(int id, PuzzleUpsertRequest request) => puzzles.UpdateAsync(id, request);

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        await puzzles.DeleteAsync(id);
        return NoContent();
    }
}

public sealed class RecommendationsController(IRecommendationService recommendations) : ApiControllerBase
{
    [HttpGet("puzzles")]
    public Task<IReadOnlyList<RecommendedPuzzleDto>> Puzzles([FromQuery] int count = 3) => recommendations.GetPuzzleRecommendationsAsync(count);

    [HttpGet("content")]
    public Task<IReadOnlyList<RecommendedContentDto>> Content([FromQuery] int count = 6) => recommendations.GetContentRecommendationsAsync(count);

    [HttpGet("weaknesses")]
    public Task<WeaknessProfileDto> Weaknesses() => recommendations.GetWeaknessProfileAsync();
}

[Authorize(Roles = Roles.Admin)]
[Route("api/recommender")]
public sealed class RecommenderAdminController(IRecommenderAdminService admin) : ApiControllerBase
{
    [HttpGet("models")]
    public Task<PagedResult<RecommenderModelDto>> Models([FromQuery] BaseSearch search) => admin.GetModelsAsync(search);

    [HttpPost("models/{id:int}/activate")]
    public Task<RecommenderModelDto> Activate(int id) => admin.ActivateAsync(id);

    [HttpPost("train")]
    public async Task<IActionResult> Train()
    {
        await admin.RequestTrainingAsync();
        return Accepted(new { message = L.T($"The training request was sent to the Worker service. The new model will appear in the list when training finishes.") });
    }

    [HttpGet("stats")]
    public Task<RecommenderStatsDto> Stats() => admin.GetStatsAsync();
}

public sealed class GamesController(IGameService games) : ApiControllerBase
{
    [HttpGet("mine")]
    public Task<PagedResult<GameListItemDto>> Mine([FromQuery] GameSearch search) => games.GetMineAsync(search);

    [HttpGet("{id:int}")]
    public Task<GameDto> Get(int id) => games.GetAsync(id);

    [HttpGet("{id:int}/analysis")]
    public async Task<IActionResult> Analysis(int id)
    {
        var analysis = await games.GetAnalysisAsync(id);
        return analysis is null ? NoContent() : Ok(analysis);
    }

    [HttpPost("{id:int}/moves")]
    public Task<GameDto> Move(int id, MakeMoveRequest request) => games.MakeMoveAsync(id, request);

    [HttpPost("{id:int}/resign")]
    public Task<GameDto> Resign(int id) => games.ResignAsync(id);

    [HttpPost("{id:int}/claim-timeout")]
    public Task<GameDto> ClaimTimeout(int id) => games.ClaimTimeoutAsync(id);

    [HttpPost("computer")]
    public Task<GameDto> SaveComputerGame(ComputerGameRequest request) => games.SaveComputerGameAsync(request);
}

public sealed class MatchmakingController(IMatchmakingService matchmaking) : ApiControllerBase
{
    [HttpPost]
    public Task<MatchmakingTicketDto> Join(MatchmakingRequest request) => matchmaking.JoinAsync(request);

    [HttpGet("{id:int}")]
    public Task<MatchmakingTicketDto> Get(int id) => matchmaking.GetAsync(id);

    [HttpPost("{id:int}/cancel")]
    public Task<MatchmakingTicketDto> Cancel(int id) => matchmaking.CancelAsync(id);
}

public sealed class FriendsController(IFriendService friends) : ApiControllerBase
{
    [HttpGet]
    public Task<PagedResult<FriendDto>> Get([FromQuery] FriendSearch search) => friends.GetAsync(search);

    [HttpGet("find")]
    public Task<PagedResult<UserLookupDto>> Find([FromQuery] UserLookupSearch search) => friends.FindUsersAsync(search);

    [HttpPost("requests")]
    public Task<FriendDto> Send(FriendRequestCreate request) => friends.SendRequestAsync(request);

    [HttpPost("{id:int}/accept")]
    public Task<FriendDto> Accept(int id) => friends.RespondAsync(id, true);

    [HttpPost("{id:int}/decline")]
    public Task<FriendDto> Decline(int id) => friends.RespondAsync(id, false);

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Remove(int id)
    {
        await friends.RemoveAsync(id);
        return NoContent();
    }
}

public sealed class ChallengesController(IChallengeService challenges) : ApiControllerBase
{
    [HttpGet]
    public Task<PagedResult<ChallengeDto>> Mine([FromQuery] BaseSearch search) => challenges.GetMineAsync(search);

    [HttpPost]
    public Task<ChallengeDto> Create(CreateChallengeRequest request) => challenges.CreateAsync(request);

    [HttpPost("{id:int}/accept")]
    public Task<ChallengeDto> Accept(int id) => challenges.AcceptAsync(id);

    [HttpPost("{id:int}/decline")]
    public Task<ChallengeDto> Decline(int id) => challenges.DeclineAsync(id);

    [HttpPost("{id:int}/cancel")]
    public Task<ChallengeDto> Cancel(int id) => challenges.CancelAsync(id);
}

public sealed class MessagesController(IMessageService messages) : ApiControllerBase
{
    [HttpGet("{friendUserId:int}")]
    public Task<PagedResult<MessageDto>> Conversation(int friendUserId, [FromQuery] BaseSearch search) => messages.GetConversationAsync(friendUserId, search);

    [HttpPost("{friendUserId:int}")]
    public Task<MessageDto> Send(int friendUserId, SendMessageRequest request) => messages.SendAsync(friendUserId, request);
}

public sealed class ClubsController(IClubService clubs) : ApiControllerBase
{
    [HttpGet]
    public Task<PagedResult<ClubDto>> Search([FromQuery] ClubSearch search) => clubs.SearchAsync(search);

    [HttpGet("{id:int}")]
    public Task<ClubDto> Get(int id) => clubs.GetAsync(id);

    [HttpPost]
    public Task<ClubDto> Create(ClubUpsertRequest request) => clubs.CreateAsync(request);

    [HttpPut("{id:int}")]
    public Task<ClubDto> Update(int id, ClubUpsertRequest request) => clubs.UpdateAsync(id, request);

    [HttpPost("{id:int}/join")]
    public Task<ClubDto> Join(int id, JoinClubRequest request) => clubs.JoinAsync(id, request);

    [HttpPost("join-by-code")]
    public Task<ClubDto> JoinByCode(JoinClubRequest request) => clubs.JoinByCodeAsync(request.InviteCode ?? string.Empty);

    [HttpPost("{id:int}/leave")]
    public async Task<IActionResult> Leave(int id)
    {
        await clubs.LeaveAsync(id);
        return NoContent();
    }

    [HttpGet("{id:int}/leaderboard")]
    public Task<PagedResult<ClubMemberDto>> Leaderboard(int id, [FromQuery] BaseSearch search) => clubs.GetLeaderboardAsync(id, search);

    [HttpGet("{id:int}/posts")]
    public Task<PagedResult<ClubPostDto>> Posts(int id, [FromQuery] BaseSearch search) => clubs.GetPostsAsync(id, search);

    [HttpPost("{id:int}/posts")]
    public Task<ClubPostDto> CreatePost(int id, ClubPostUpsertRequest request) => clubs.CreatePostAsync(id, request);

    [HttpDelete("posts/{postId:int}")]
    public async Task<IActionResult> DeletePost(int postId)
    {
        await clubs.DeletePostAsync(postId);
        return NoContent();
    }

    [HttpGet("posts/{postId:int}/comments")]
    public Task<PagedResult<CommentDto>> Comments(int postId, [FromQuery] BaseSearch search) => clubs.GetCommentsAsync(postId, search);

    [HttpPost("posts/{postId:int}/comments")]
    public Task<CommentDto> Comment(int postId, CreateCommentRequest request) => clubs.AddCommentAsync(postId, request);

    [HttpGet("{id:int}/events")]
    public Task<PagedResult<ClubEventDto>> Events(int id, [FromQuery] BaseSearch search) => clubs.GetEventsAsync(id, search);

    [HttpPost("{id:int}/events")]
    public Task<ClubEventDto> CreateEvent(int id, ClubEventUpsertRequest request) => clubs.CreateEventAsync(id, request);

    [HttpPost("events/{eventId:int}/register")]
    public Task<ClubEventDto> RegisterEvent(int eventId) => clubs.RegisterForEventAsync(eventId);

    [HttpPost("events/{eventId:int}/unregister")]
    public Task<ClubEventDto> UnregisterEvent(int eventId) => clubs.UnregisterFromEventAsync(eventId);
}
