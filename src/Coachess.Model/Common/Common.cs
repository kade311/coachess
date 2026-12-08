namespace Coachess.Model.Common;

public static class Roles
{
    public const string Admin = "Admin";
    public const string Coach = "Coach";
    public const string Player = "Player";
    public const string AdminOrCoach = Admin + "," + Coach;

    public static readonly string[] All = [Admin, Coach, Player];
}

public static class Paging
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;
}

public class BaseSearch
{
    private int _page = 1;
    private int _pageSize = Paging.DefaultPageSize;

    public int Page
    {
        get => _page;
        set => _page = value < 1 ? 1 : value;
    }

    public int PageSize
    {
        get => _pageSize;
        set => _pageSize = value < 1 ? Paging.DefaultPageSize : Math.Min(value, Paging.MaxPageSize);
    }

    public string? Search { get; set; }

    public int Skip => (Page - 1) * PageSize;
}

public class PagedResult<T>
{
    public required IReadOnlyList<T> Items { get; init; }
    public int TotalCount { get; init; }
    public int Page { get; init; }
    public int PageSize { get; init; }
}

public class LookupItem
{
    public int Id { get; init; }
    public required string Name { get; init; }
}

public class ActionAvailability
{
    public bool Allowed { get; init; }
    public string? Reason { get; init; }

    public static ActionAvailability Yes() => new() { Allowed = true };
    public static ActionAvailability No(string reason) => new() { Allowed = false, Reason = reason };
}

public class ReasonRequest
{
    [System.ComponentModel.DataAnnotations.Required(ErrorMessage = "A reason is required.")]
    [System.ComponentModel.DataAnnotations.StringLength(500, MinimumLength = 5, ErrorMessage = "The reason must have between 5 and 500 characters.")]
    public string Reason { get; set; } = string.Empty;
}
