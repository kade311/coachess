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
    [Required(ErrorMessage = "Title is required.")]
    [StringLength(150, MinimumLength = 3, ErrorMessage = "The title must have between 3 and 150 characters.")]
    public string Title { get; set; } = string.Empty;

    [StringLength(2000, ErrorMessage = "The description can have at most 2000 characters.")]
    public string? Description { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Choose a category from the list.")]
    public int ContentCategoryId { get; set; }

    public int? CoachProfileId { get; set; }

    [Required(ErrorMessage = "Video URL is required.")]
    [Url(ErrorMessage = "Enter a valid URL in the format https://...")]
    public string VideoUrl { get; set; } = string.Empty;

    [Range(1, 600, ErrorMessage = "The duration must be between 1 and 600 minutes.")]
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
    [Required(ErrorMessage = "Title is required.")]
    [StringLength(150, MinimumLength = 3, ErrorMessage = "The title must have between 3 and 150 characters.")]
    public string Title { get; set; } = string.Empty;

    [StringLength(2000, ErrorMessage = "The description can have at most 2000 characters.")]
    public string? Description { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Choose a category from the list.")]
    public int ContentCategoryId { get; set; }

    [EnumDataType(typeof(DifficultyLevel), ErrorMessage = "Choose a difficulty level.")]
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
    [Range(1, 200, ErrorMessage = "The lesson number must be between 1 and 200.")]
    public int OrderNo { get; set; }

    [Required(ErrorMessage = "Lesson title is required.")]
    [StringLength(150, MinimumLength = 3, ErrorMessage = "The title must have between 3 and 150 characters.")]
    public string Title { get; set; } = string.Empty;

    [Required(ErrorMessage = "Lesson content is required.")]
    [StringLength(8000, MinimumLength = 10, ErrorMessage = "The content must have between 10 and 8000 characters.")]
    public string Content { get; set; } = string.Empty;

    [StringLength(100, ErrorMessage = "FEN can have at most 100 characters.")]
    public string? Fen { get; set; }
}
