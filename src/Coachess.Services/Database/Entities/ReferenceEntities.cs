using Coachess.Model.Enums;

namespace Coachess.Services.Database.Entities;

public interface IReferenceEntity
{
    int Id { get; set; }
    string Name { get; set; }
    string? Code { get; set; }
    string? Description { get; set; }
}

public class Country : IReferenceEntity
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public string? Code { get; set; }
    public string? Description { get; set; }
}

public class FideTitle : IReferenceEntity
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public string? Code { get; set; }
    public string? Description { get; set; }
}

public class Specialization : IReferenceEntity
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public string? Code { get; set; }
    public string? Description { get; set; }
}

public class PuzzleTheme : IReferenceEntity
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public string? Code { get; set; }
    public string? Description { get; set; }
}

public class ContentCategory : IReferenceEntity
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public string? Code { get; set; }
    public string? Description { get; set; }
}

public class TournamentFormat : IReferenceEntity
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public string? Code { get; set; }
    public string? Description { get; set; }
}

public class DocumentType : IReferenceEntity
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public string? Code { get; set; }
    public string? Description { get; set; }
}

public class TimeControl
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public TimeControlCategory Category { get; set; }
    public int BaseMinutes { get; set; }
    public int IncrementSeconds { get; set; }
}

public class SubscriptionPlan
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public SubscriptionInterval Interval { get; set; }
    public long PriceCents { get; set; }
    public string? Description { get; set; }
    public bool IsActive { get; set; }
}

public class Role
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public ICollection<UserRole> UserRoles { get; set; } = [];
}

public class UserRole
{
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public int RoleId { get; set; }
    public Role Role { get; set; } = null!;
}
