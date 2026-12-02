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
    [Required(ErrorMessage = "Naziv je obavezan.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Naziv mora imati između 2 i 100 znakova.")]
    public string Name { get; set; } = string.Empty;

    [StringLength(20, ErrorMessage = "Kod može imati najviše 20 znakova.")]
    public string? Code { get; set; }

    [StringLength(500, ErrorMessage = "Opis može imati najviše 500 znakova.")]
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
    [Required(ErrorMessage = "Naziv je obavezan.")]
    [StringLength(50, MinimumLength = 2, ErrorMessage = "Naziv mora imati između 2 i 50 znakova.")]
    public string Name { get; set; } = string.Empty;

    [EnumDataType(typeof(TimeControlCategory), ErrorMessage = "Odaberite kategoriju (Bullet, Blitz, Rapid, Classical).")]
    public TimeControlCategory Category { get; set; }

    [Range(1, 180, ErrorMessage = "Osnovno vrijeme mora biti između 1 i 180 minuta.")]
    public int BaseMinutes { get; set; }

    [Range(0, 60, ErrorMessage = "Inkrement mora biti između 0 i 60 sekundi.")]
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
    [Required(ErrorMessage = "Naziv je obavezan.")]
    [StringLength(50, MinimumLength = 2, ErrorMessage = "Naziv mora imati između 2 i 50 znakova.")]
    public string Name { get; set; } = string.Empty;

    [EnumDataType(typeof(SubscriptionInterval), ErrorMessage = "Odaberite interval (mjesečno ili godišnje).")]
    public SubscriptionInterval Interval { get; set; }

    [Range(100, 100000, ErrorMessage = "Cijena mora biti između 1,00 i 1000,00 EUR (unos u centima: 100-100000).")]
    public long PriceCents { get; set; }

    [StringLength(500, ErrorMessage = "Opis može imati najviše 500 znakova.")]
    public string? Description { get; set; }

    public bool IsActive { get; set; } = true;
}

public class ReferenceSearch : BaseSearch;
