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
    [Range(1, int.MaxValue, ErrorMessage = "Odaberite korisnika.")]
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
    [Range(1, int.MaxValue, ErrorMessage = "Odaberite prijatelja.")]
    public int ChallengedUserId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Odaberite vremensku kontrolu.")]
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
    [Required(ErrorMessage = "Poruka ne može biti prazna.")]
    [StringLength(1000, MinimumLength = 1, ErrorMessage = "Poruka može imati najviše 1000 znakova.")]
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
    [Required(ErrorMessage = "Naziv kluba je obavezan.")]
    [StringLength(100, MinimumLength = 3, ErrorMessage = "Naziv mora imati između 3 i 100 znakova.")]
    public string Name { get; set; } = string.Empty;

    [StringLength(2000, ErrorMessage = "Opis može imati najviše 2000 znakova.")]
    public string? Description { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Odaberite državu iz liste.")]
    public int CountryId { get; set; }

    public int? LogoFileId { get; set; }
}

public class JoinClubRequest
{
    [RegularExpression("^[A-Z0-9]{8}$", ErrorMessage = "Pozivni kod mora imati 8 velikih slova ili cifara.")]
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
    [Required(ErrorMessage = "Naslov je obavezan.")]
    [StringLength(150, MinimumLength = 3, ErrorMessage = "Naslov mora imati između 3 i 150 znakova.")]
    public string Title { get; set; } = string.Empty;

    [Required(ErrorMessage = "Tekst objave je obavezan.")]
    [StringLength(4000, MinimumLength = 5, ErrorMessage = "Tekst mora imati između 5 i 4000 znakova.")]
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
    [Required(ErrorMessage = "Komentar ne može biti prazan.")]
    [StringLength(1000, MinimumLength = 1, ErrorMessage = "Komentar može imati najviše 1000 znakova.")]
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
    [Required(ErrorMessage = "Naziv događaja je obavezan.")]
    [StringLength(150, MinimumLength = 3, ErrorMessage = "Naziv mora imati između 3 i 150 znakova.")]
    public string Title { get; set; } = string.Empty;

    [StringLength(2000, ErrorMessage = "Opis može imati najviše 2000 znakova.")]
    public string? Description { get; set; }

    [Required(ErrorMessage = "Datum događaja je obavezan.")]
    public DateTime StartsAt { get; set; }

    [StringLength(200, ErrorMessage = "Lokacija može imati najviše 200 znakova.")]
    public string? Location { get; set; }

    [Range(2, 1000, ErrorMessage = "Kapacitet mora biti između 2 i 1000.")]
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
