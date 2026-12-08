using System.ComponentModel.DataAnnotations;
using Coachess.Model.Common;
using Coachess.Model.Enums;

namespace Coachess.Model.Dtos;

public class ReferenceDto
{
    public int Id { get; init; }
    public required string Name { get; init; }
    public string? Code { get; init; }
    public string? Description { get; init; }
    public int UsageCount { get; init; }
}

public class ReferenceUpsertRequest
{
    [Required(ErrorMessage = "Name is required.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "The name must have between 2 and 100 characters.")]
    public string Name { get; set; } = string.Empty;

    [StringLength(20, ErrorMessage = "The code can have at most 20 characters.")]
    public string? Code { get; set; }

    [StringLength(500, ErrorMessage = "The description can have at most 500 characters.")]
    public string? Description { get; set; }
}

public class TimeControlDto
{
    public int Id { get; init; }
    public required string Name { get; init; }
    public TimeControlCategory Category { get; init; }
    public int BaseMinutes { get; init; }
    public int IncrementSeconds { get; init; }
    public int UsageCount { get; init; }
}

public class TimeControlUpsertRequest
{
    [Required(ErrorMessage = "Name is required.")]
    [StringLength(50, MinimumLength = 2, ErrorMessage = "The name must have between 2 and 50 characters.")]
    public string Name { get; set; } = string.Empty;

    [EnumDataType(typeof(TimeControlCategory), ErrorMessage = "Choose a category (Bullet, Blitz, Rapid, Classical).")]
    public TimeControlCategory Category { get; set; }

    [Range(1, 180, ErrorMessage = "Base time must be between 1 and 180 minutes.")]
    public int BaseMinutes { get; set; }

    [Range(0, 60, ErrorMessage = "Increment must be between 0 and 60 seconds.")]
    public int IncrementSeconds { get; set; }
}

public class SubscriptionPlanDto
{
    public int Id { get; init; }
    public required string Name { get; init; }
    public SubscriptionInterval Interval { get; init; }
    public long PriceCents { get; init; }
    public string? Description { get; init; }
    public bool IsActive { get; init; }
    public int UsageCount { get; init; }
}

public class SubscriptionPlanUpsertRequest
{
    [Required(ErrorMessage = "Name is required.")]
    [StringLength(50, MinimumLength = 2, ErrorMessage = "The name must have between 2 and 50 characters.")]
    public string Name { get; set; } = string.Empty;

    [EnumDataType(typeof(SubscriptionInterval), ErrorMessage = "Choose an interval (monthly or yearly).")]
    public SubscriptionInterval Interval { get; set; }

    [Range(100, 100000, ErrorMessage = "The price must be between 1.00 and 1000.00 EUR (entered in cents: 100-100000).")]
    public long PriceCents { get; set; }

    [StringLength(500, ErrorMessage = "The description can have at most 500 characters.")]
    public string? Description { get; set; }

    public bool IsActive { get; set; } = true;
}

public class ReferenceSearch : BaseSearch;
