using System.ComponentModel.DataAnnotations;
using Coachess.Model.Common;
using Coachess.Model.Enums;

namespace Coachess.Model.Dtos;

public class FriendDto
{
    public int FriendshipId { get; init; }
    public required PublicUserDto User { get; init; }
    public FriendshipStatus Status { get; init; }
    public bool IsIncoming { get; init; }
    public DateTime CreatedAt { get; init; }
}

public class FriendSearch : BaseSearch
{
    public FriendshipStatus? Status { get; set; }
}

public class UserLookupSearch : BaseSearch;

public class UserLookupDto
{
    public required PublicUserDto User { get; init; }
    public FriendshipStatus? FriendshipStatus { get; init; }
    public bool CanSendRequest { get; init; }
}

public class FriendRequestCreate
{
    [Range(1, int.MaxValue, ErrorMessage = "Choose a user.")]
    public int UserId { get; set; }
}

public class ChallengeDto
{
    public int Id { get; init; }
    public required PublicUserDto Challenger { get; init; }
    public required PublicUserDto Challenged { get; init; }
    public required string TimeControlName { get; init; }
    public ChallengeStatus Status { get; init; }
    public bool IsIncoming { get; init; }
    public int? GameId { get; init; }
    public DateTime CreatedAt { get; init; }
}

public class CreateChallengeRequest
{
    [Range(1, int.MaxValue, ErrorMessage = "Choose a friend.")]
    public int ChallengedUserId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Choose a time control.")]
    public int TimeControlId { get; set; }
}

public class MessageDto
{
    public int Id { get; init; }
    public int SenderId { get; init; }
    public required string Content { get; init; }
    public DateTime SentAt { get; init; }
    public DateTime? ReadAt { get; init; }
    public bool IsMine { get; init; }
}

public class SendMessageRequest
{
    [Required(ErrorMessage = "The message cannot be empty.")]
    [StringLength(1000, MinimumLength = 1, ErrorMessage = "The message can have at most 1000 characters.")]
    public string Content { get; set; } = string.Empty;
}

public class ClubDto
{
    public int Id { get; init; }
    public required string Name { get; init; }
    public string? Description { get; init; }
    public string? CountryName { get; init; }
    public int? CountryId { get; init; }
    public int? LogoFileId { get; init; }
    public int MemberCount { get; init; }
    public int OnlineMembers { get; init; }
    public bool IsMember { get; init; }
    public ClubRole? MyRole { get; init; }
    public string? InviteCode { get; init; }
    public required string OwnerName { get; init; }
    public DateTime CreatedAt { get; init; }
}

public class ClubSearch : BaseSearch
{
    public bool MineOnly { get; set; }
    public int? CountryId { get; set; }
}

public class ClubUpsertRequest
{
    [Required(ErrorMessage = "Club name is required.")]
    [StringLength(100, MinimumLength = 3, ErrorMessage = "The name must have between 3 and 100 characters.")]
    public string Name { get; set; } = string.Empty;

    [StringLength(2000, ErrorMessage = "The description can have at most 2000 characters.")]
    public string? Description { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Choose a country from the list.")]
    public int CountryId { get; set; }

    public int? LogoFileId { get; set; }
}

public class JoinClubRequest
{
    [RegularExpression("^[A-Z0-9]{8}$", ErrorMessage = "The invite code must have 8 capital letters or digits.")]
    public string? InviteCode { get; set; }
}

public class ClubMemberDto
{
    public int Position { get; init; }
    public required PublicUserDto User { get; init; }
    public string? FideTitleCode { get; init; }
    public ClubRole Role { get; init; }
    public bool IsMe { get; init; }
    public DateTime JoinedAt { get; init; }
}

public class ClubPostDto
{
    public int Id { get; init; }
    public required string Title { get; init; }
    public required string Content { get; init; }
    public int? ImageFileId { get; init; }
    public required string AuthorName { get; init; }
    public DateTime CreatedAt { get; init; }
    public int CommentCount { get; init; }
}

public class ClubPostUpsertRequest
{
    [Required(ErrorMessage = "Title is required.")]
    [StringLength(150, MinimumLength = 3, ErrorMessage = "The title must have between 3 and 150 characters.")]
    public string Title { get; set; } = string.Empty;

    [Required(ErrorMessage = "Post text is required.")]
    [StringLength(4000, MinimumLength = 5, ErrorMessage = "The text must have between 5 and 4000 characters.")]
    public string Content { get; set; } = string.Empty;

    public int? ImageFileId { get; set; }
}

public class CommentDto
{
    public int Id { get; init; }
    public required string AuthorName { get; init; }
    public int? AuthorImageId { get; init; }
    public required string Content { get; init; }
    public DateTime CreatedAt { get; init; }
    public bool IsMine { get; init; }
}

public class CreateCommentRequest
{
    [Required(ErrorMessage = "The comment cannot be empty.")]
    [StringLength(1000, MinimumLength = 1, ErrorMessage = "The comment can have at most 1000 characters.")]
    public string Content { get; set; } = string.Empty;
}

public class ClubEventDto
{
    public int Id { get; init; }
    public required string Title { get; init; }
    public string? Description { get; init; }
    public DateTime StartsAt { get; init; }
    public string? Location { get; init; }
    public int? Capacity { get; init; }
    public int RegisteredCount { get; init; }
    public bool IsRegistered { get; init; }
}

public class ClubEventUpsertRequest
{
    [Required(ErrorMessage = "Event name is required.")]
    [StringLength(150, MinimumLength = 3, ErrorMessage = "The name must have between 3 and 150 characters.")]
    public string Title { get; set; } = string.Empty;

    [StringLength(2000, ErrorMessage = "The description can have at most 2000 characters.")]
    public string? Description { get; set; }

    [Required(ErrorMessage = "Event date is required.")]
    public DateTime StartsAt { get; set; }

    [StringLength(200, ErrorMessage = "The location can have at most 200 characters.")]
    public string? Location { get; set; }

    [Range(2, 1000, ErrorMessage = "Capacity must be between 2 and 1000.")]
    public int? Capacity { get; set; }
}

public class NotificationDto
{
    public int Id { get; init; }
    public required string Title { get; init; }
    public required string Message { get; init; }
    public NotificationType Type { get; init; }
    public bool IsRead { get; init; }
    public DateTime CreatedAt { get; init; }
}

public class NotificationSearch : BaseSearch
{
    public bool? IsRead { get; set; }
}
