using System.ComponentModel.DataAnnotations;
using Coachess.Model.Common;

namespace Coachess.Model.Dtos;

public class LoginRequest
{
    [Required(ErrorMessage = "Username is required.")]
    public string Username { get; set; } = string.Empty;

    [Required(ErrorMessage = "Password is required.")]
    public string Password { get; set; } = string.Empty;
}

public class RegisterRequest
{
    [Required(ErrorMessage = "First name is required.")]
    [StringLength(50, MinimumLength = 2, ErrorMessage = "First name must have between 2 and 50 characters.")]
    public string FirstName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Last name is required.")]
    [StringLength(50, MinimumLength = 2, ErrorMessage = "Last name must have between 2 and 50 characters.")]
    public string LastName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Username is required.")]
    [RegularExpression("^[a-zA-Z0-9_.]{3,30}$", ErrorMessage = "Username must have 3-30 characters: letters, digits, dot or underscore.")]
    public string Username { get; set; } = string.Empty;

    [Required(ErrorMessage = "E-mail is required.")]
    [EmailAddress(ErrorMessage = "Enter the e-mail in the format name@domain.com.")]
    [StringLength(100)]
    public string Email { get; set; } = string.Empty;

    [RegularExpression(@"^\+?[0-9 ]{6,20}$", ErrorMessage = "Phone must be in the format +387 61 234 567 (6-20 digits).")]
    public string? PhoneNumber { get; set; }

    [Required(ErrorMessage = "Country is required.")]
    [Range(1, int.MaxValue, ErrorMessage = "Choose a country from the list.")]
    public int CountryId { get; set; }

    [Required(ErrorMessage = "Password is required.")]
    [RegularExpression(@"^(?=.*[A-Za-z])(?=.*\d).{8,64}$", ErrorMessage = "Password must have at least 8 characters, at least one letter and one digit.")]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Password confirmation is required.")]
    [Compare(nameof(Password), ErrorMessage = "The passwords do not match.")]
    public string ConfirmPassword { get; set; } = string.Empty;
}

public class AuthResponse
{
    public required string Token { get; init; }
    public DateTime ExpiresAt { get; init; }
    public required UserDto User { get; init; }
}

public class ForgotPasswordRequest
{
    [Required(ErrorMessage = "E-mail is required.")]
    [EmailAddress(ErrorMessage = "Enter the e-mail in the format name@domain.com.")]
    public string Email { get; set; } = string.Empty;
}

public class ResetPasswordRequest
{
    [Required(ErrorMessage = "E-mail is required.")]
    [EmailAddress(ErrorMessage = "Enter the e-mail in the format name@domain.com.")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Code is required.")]
    [RegularExpression("^[0-9]{6}$", ErrorMessage = "The code must have exactly 6 digits.")]
    public string Code { get; set; } = string.Empty;

    [Required(ErrorMessage = "New password is required.")]
    [RegularExpression(@"^(?=.*[A-Za-z])(?=.*\d).{8,64}$", ErrorMessage = "Password must have at least 8 characters, at least one letter and one digit.")]
    public string NewPassword { get; set; } = string.Empty;

    [Compare(nameof(NewPassword), ErrorMessage = "The passwords do not match.")]
    public string ConfirmPassword { get; set; } = string.Empty;
}

public class ChangePasswordRequest
{
    [Required(ErrorMessage = "Current password is required.")]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "New password is required.")]
    [RegularExpression(@"^(?=.*[A-Za-z])(?=.*\d).{8,64}$", ErrorMessage = "Password must have at least 8 characters, at least one letter and one digit.")]
    public string NewPassword { get; set; } = string.Empty;

    [Compare(nameof(NewPassword), ErrorMessage = "The passwords do not match.")]
    public string ConfirmPassword { get; set; } = string.Empty;
}

public class UserDto
{
    public int Id { get; init; }
    public required string FirstName { get; init; }
    public required string LastName { get; init; }
    public required string Username { get; init; }
    public required string Email { get; init; }
    public string? PhoneNumber { get; init; }
    public int? CountryId { get; init; }
    public string? CountryName { get; init; }
    public string? Bio { get; init; }
    public int Rating { get; init; }
    public int PuzzleRating { get; init; }
    public int? ProfileImageId { get; init; }
    public bool IsActive { get; init; }
    public bool IsPremium { get; init; }
    public DateTime? PremiumUntil { get; init; }
    public int? CoachProfileId { get; init; }
    public DateTime CreatedAt { get; init; }
    public IReadOnlyList<string> Roles { get; init; } = [];
}

public class UserSearch : BaseSearch
{
    public string? Role { get; set; }
    public bool? IsActive { get; set; }
}

public class UpdateProfileRequest
{
    [Required(ErrorMessage = "First name is required.")]
    [StringLength(50, MinimumLength = 2, ErrorMessage = "First name must have between 2 and 50 characters.")]
    public string FirstName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Last name is required.")]
    [StringLength(50, MinimumLength = 2, ErrorMessage = "Last name must have between 2 and 50 characters.")]
    public string LastName { get; set; } = string.Empty;

    [Required(ErrorMessage = "E-mail is required.")]
    [EmailAddress(ErrorMessage = "Enter the e-mail in the format name@domain.com.")]
    public string Email { get; set; } = string.Empty;

    [RegularExpression(@"^\+?[0-9 ]{6,20}$", ErrorMessage = "Phone must be in the format +387 61 234 567 (6-20 digits).")]
    public string? PhoneNumber { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Choose a country from the list.")]
    public int CountryId { get; set; }

    [StringLength(1000, ErrorMessage = "The biography can have at most 1000 characters.")]
    public string? Bio { get; set; }
}

public class AdminUpdateUserRequest : UpdateProfileRequest
{
    public bool IsActive { get; set; }

    [MinLength(1, ErrorMessage = "A user must have at least one role.")]
    public List<string> Roles { get; set; } = [];

    [RegularExpression(@"^(?=.*[A-Za-z])(?=.*\d).{8,64}$", ErrorMessage = "Password must have at least 8 characters, at least one letter and one digit.")]
    public string? NewPassword { get; set; }

    [Compare(nameof(NewPassword), ErrorMessage = "The passwords do not match.")]
    public string? ConfirmPassword { get; set; }
}

public class PublicUserDto
{
    public int Id { get; init; }
    public required string Username { get; init; }
    public required string FullName { get; init; }
    public int Rating { get; init; }
    public int? ProfileImageId { get; init; }
    public string? CountryName { get; init; }
    public bool IsOnline { get; init; }
    public string? CurrentActivity { get; init; }
}
