using System.ComponentModel.DataAnnotations;
using Coachess.Model.Common;
using Coachess.Model.Enums;

namespace Coachess.Model.Dtos;

public class VideoGuideDto
{
    public int Id { get; init; }
    public required string Title { get; init; }
    public string? Description { get; init; }
    public int ContentCategoryId { get; init; }
    public required string CategoryName { get; init; }
    public int? CoachProfileId { get; init; }
    public required string AuthorName { get; init; }
    public int DurationMinutes { get; init; }
    public bool IsPremium { get; init; }
    public bool IsLocked { get; init; }
    public string? VideoUrl { get; init; }
    public int? ThumbnailFileId { get; init; }
    public int? PuzzleThemeId { get; init; }
    public string? PuzzleThemeName { get; init; }
    public GamePhase? Phase { get; init; }
    public bool IsActive { get; init; }
    public int ViewCount { get; init; }
    public DateTime CreatedAt { get; init; }
}

public class VideoGuideSearch : BaseSearch
{
    public int? ContentCategoryId { get; set; }
    public int? CoachProfileId { get; set; }
    public bool? IsPremium { get; set; }
    public bool IncludeInactive { get; set; }
}

public class VideoGuideUpsertRequest
{
    [Required(ErrorMessage = "Naslov je obavezan.")]
    [StringLength(150, MinimumLength = 3, ErrorMessage = "Naslov mora imati između 3 i 150 znakova.")]
    public string Title { get; set; } = string.Empty;

    [StringLength(2000, ErrorMessage = "Opis može imati najviše 2000 znakova.")]
    public string? Description { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Odaberite kategoriju iz liste.")]
    public int ContentCategoryId { get; set; }

    public int? CoachProfileId { get; set; }

    [Required(ErrorMessage = "URL videa je obavezan.")]
    [Url(ErrorMessage = "Unesite ispravan URL u formatu https://...")]
    public string VideoUrl { get; set; } = string.Empty;

    [Range(1, 600, ErrorMessage = "Trajanje mora biti između 1 i 600 minuta.")]
    public int DurationMinutes { get; set; }

    public bool IsPremium { get; set; }

    public int? PuzzleThemeId { get; set; }

    public GamePhase? Phase { get; set; }

    public bool IsActive { get; set; } = true;

    public int? ThumbnailFileId { get; set; }
}

public class CourseDto
{
    public int Id { get; init; }
    public required string Title { get; init; }
    public string? Description { get; init; }
    public int ContentCategoryId { get; init; }
    public required string CategoryName { get; init; }
    public DifficultyLevel Level { get; init; }
    public bool IsPremium { get; init; }
    public bool IsLocked { get; init; }
    public required string AuthorName { get; init; }
    public int? ImageFileId { get; init; }
    public int LessonCount { get; init; }
    public int CompletedLessons { get; init; }
    public int? PuzzleThemeId { get; init; }
    public GamePhase? Phase { get; init; }
    public bool IsActive { get; init; }
}

public class CourseDetailsDto : CourseDto
{
    public IReadOnlyList<CourseLessonDto> Lessons { get; init; } = [];
}

public class CourseLessonDto
{
    public int Id { get; init; }
    public int OrderNo { get; init; }
    public required string Title { get; init; }
    public string? Content { get; init; }
    public string? Fen { get; init; }
    public bool IsCompleted { get; init; }
}

public class CourseSearch : BaseSearch
{
    public int? ContentCategoryId { get; set; }
    public DifficultyLevel? Level { get; set; }
    public bool IncludeInactive { get; set; }
}

public class CourseUpsertRequest
{
    [Required(ErrorMessage = "Naslov je obavezan.")]
    [StringLength(150, MinimumLength = 3, ErrorMessage = "Naslov mora imati između 3 i 150 znakova.")]
    public string Title { get; set; } = string.Empty;

    [StringLength(2000, ErrorMessage = "Opis može imati najviše 2000 znakova.")]
    public string? Description { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Odaberite kategoriju iz liste.")]
    public int ContentCategoryId { get; set; }

    [EnumDataType(typeof(DifficultyLevel), ErrorMessage = "Odaberite nivo težine.")]
    public DifficultyLevel Level { get; set; }

    public bool IsPremium { get; set; }

    public int? CoachProfileId { get; set; }

    public int? PuzzleThemeId { get; set; }

    public GamePhase? Phase { get; set; }

    public bool IsActive { get; set; } = true;

    public int? ImageFileId { get; set; }
}

public class CourseLessonUpsertRequest
{
    [Range(1, 200, ErrorMessage = "Redni broj mora biti između 1 i 200.")]
    public int OrderNo { get; set; }

    [Required(ErrorMessage = "Naslov lekcije je obavezan.")]
    [StringLength(150, MinimumLength = 3, ErrorMessage = "Naslov mora imati između 3 i 150 znakova.")]
    public string Title { get; set; } = string.Empty;

    [Required(ErrorMessage = "Sadržaj lekcije je obavezan.")]
    [StringLength(8000, MinimumLength = 10, ErrorMessage = "Sadržaj mora imati između 10 i 8000 znakova.")]
    public string Content { get; set; } = string.Empty;

    [StringLength(100, ErrorMessage = "FEN može imati najviše 100 znakova.")]
    public string? Fen { get; set; }
}
