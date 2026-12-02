using System.ComponentModel.DataAnnotations;
using Coachess.Model.Common;

namespace Coachess.Model.Dtos;

public class LoginRequest
{
    [Required(ErrorMessage = "Korisničko ime je obavezno.")]
    public string Username { get; set; } = string.Empty;

    [Required(ErrorMessage = "Lozinka je obavezna.")]
    public string Password { get; set; } = string.Empty;
}

public class RegisterRequest
{
    [Required(ErrorMessage = "Ime je obavezno.")]
    [StringLength(50, MinimumLength = 2, ErrorMessage = "Ime mora imati između 2 i 50 znakova.")]
    public string FirstName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Prezime je obavezno.")]
    [StringLength(50, MinimumLength = 2, ErrorMessage = "Prezime mora imati između 2 i 50 znakova.")]
    public string LastName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Korisničko ime je obavezno.")]
    [RegularExpression("^[a-zA-Z0-9_.]{3,30}$", ErrorMessage = "Korisničko ime mora imati 3-30 znakova: slova, brojevi, tačka ili donja crta.")]
    public string Username { get; set; } = string.Empty;

    [Required(ErrorMessage = "E-mail je obavezan.")]
    [EmailAddress(ErrorMessage = "Unesite e-mail u formatu ime@domena.com.")]
    [StringLength(100)]
    public string Email { get; set; } = string.Empty;

    [RegularExpression(@"^\+?[0-9 ]{6,20}$", ErrorMessage = "Telefon mora biti u formatu +387 61 234 567 (6-20 cifara).")]
    public string? PhoneNumber { get; set; }

    [Required(ErrorMessage = "Država je obavezna.")]
    [Range(1, int.MaxValue, ErrorMessage = "Odaberite državu iz liste.")]
    public int CountryId { get; set; }

    [Required(ErrorMessage = "Lozinka je obavezna.")]
    [RegularExpression(@"^(?=.*[A-Za-z])(?=.*\d).{8,64}$", ErrorMessage = "Lozinka mora imati najmanje 8 znakova, barem jedno slovo i jedan broj.")]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Potvrda lozinke je obavezna.")]
    [Compare(nameof(Password), ErrorMessage = "Lozinke se ne podudaraju.")]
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
    [Required(ErrorMessage = "E-mail je obavezan.")]
    [EmailAddress(ErrorMessage = "Unesite e-mail u formatu ime@domena.com.")]
    public string Email { get; set; } = string.Empty;
}

public class ResetPasswordRequest
{
    [Required(ErrorMessage = "E-mail je obavezan.")]
    [EmailAddress(ErrorMessage = "Unesite e-mail u formatu ime@domena.com.")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Kod je obavezan.")]
    [RegularExpression("^[0-9]{6}$", ErrorMessage = "Kod mora imati tačno 6 cifara.")]
    public string Code { get; set; } = string.Empty;

    [Required(ErrorMessage = "Nova lozinka je obavezna.")]
    [RegularExpression(@"^(?=.*[A-Za-z])(?=.*\d).{8,64}$", ErrorMessage = "Lozinka mora imati najmanje 8 znakova, barem jedno slovo i jedan broj.")]
    public string NewPassword { get; set; } = string.Empty;

    [Compare(nameof(NewPassword), ErrorMessage = "Lozinke se ne podudaraju.")]
    public string ConfirmPassword { get; set; } = string.Empty;
}

public class ChangePasswordRequest
{
    [Required(ErrorMessage = "Trenutna lozinka je obavezna.")]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "Nova lozinka je obavezna.")]
    [RegularExpression(@"^(?=.*[A-Za-z])(?=.*\d).{8,64}$", ErrorMessage = "Lozinka mora imati najmanje 8 znakova, barem jedno slovo i jedan broj.")]
    public string NewPassword { get; set; } = string.Empty;

    [Compare(nameof(NewPassword), ErrorMessage = "Lozinke se ne podudaraju.")]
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
    [Required(ErrorMessage = "Ime je obavezno.")]
    [StringLength(50, MinimumLength = 2, ErrorMessage = "Ime mora imati između 2 i 50 znakova.")]
    public string FirstName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Prezime je obavezno.")]
    [StringLength(50, MinimumLength = 2, ErrorMessage = "Prezime mora imati između 2 i 50 znakova.")]
    public string LastName { get; set; } = string.Empty;

    [Required(ErrorMessage = "E-mail je obavezan.")]
    [EmailAddress(ErrorMessage = "Unesite e-mail u formatu ime@domena.com.")]
    public string Email { get; set; } = string.Empty;

    [RegularExpression(@"^\+?[0-9 ]{6,20}$", ErrorMessage = "Telefon mora biti u formatu +387 61 234 567 (6-20 cifara).")]
    public string? PhoneNumber { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Odaberite državu iz liste.")]
    public int CountryId { get; set; }

    [StringLength(1000, ErrorMessage = "Biografija može imati najviše 1000 znakova.")]
    public string? Bio { get; set; }
}

public class AdminUpdateUserRequest : UpdateProfileRequest
{
    public bool IsActive { get; set; }

    [MinLength(1, ErrorMessage = "Korisnik mora imati barem jednu ulogu.")]
    public List<string> Roles { get; set; } = [];

    [RegularExpression(@"^(?=.*[A-Za-z])(?=.*\d).{8,64}$", ErrorMessage = "Lozinka mora imati najmanje 8 znakova, barem jedno slovo i jedan broj.")]
    public string? NewPassword { get; set; }

    [Compare(nameof(NewPassword), ErrorMessage = "Lozinke se ne podudaraju.")]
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
