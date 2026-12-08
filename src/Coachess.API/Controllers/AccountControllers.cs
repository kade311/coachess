using Coachess.Model.Common;
using Coachess.Model.Dtos;
using Coachess.Model.Enums;
using Coachess.Model.Localization;
using Coachess.Services.Database.Entities;
using Coachess.Services.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Coachess.API.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public abstract class ApiControllerBase : ControllerBase;

[Route("api/auth")]
public sealed class AuthController(IAuthService auth, IReferenceService<Country> countries) : ApiControllerBase
{
    [AllowAnonymous]
    [HttpPost("register")]
    public Task<AuthResponse> Register(RegisterRequest request) => auth.RegisterAsync(request);

    [AllowAnonymous]
    [HttpGet("register/countries")]
    public Task<IReadOnlyList<LookupItem>> RegisterCountries() => countries.LookupAsync();

    [AllowAnonymous]
    [HttpPost("login")]
    public Task<AuthResponse> Login(LoginRequest request) => auth.LoginAsync(request);

    [AllowAnonymous]
    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordRequest request)
    {
        await auth.ForgotPasswordAsync(request);
        return Ok(new { message = L.T($"If the account exists, a password reset code has been sent to its e-mail.") });
    }

    [AllowAnonymous]
    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest request)
    {
        await auth.ResetPasswordAsync(request);
        return Ok(new { message = L.T($"Your password has been changed. Sign in with the new password.") });
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await auth.LogoutAsync();
        return NoContent();
    }

    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request)
    {
        await auth.ChangePasswordAsync(request);
        return Ok(new { message = L.T($"Your password has been changed.") });
    }
}

public sealed class UsersController(IUserService users) : ApiControllerBase
{
    [HttpGet("me")]
    public Task<UserDto> Me() => users.GetMeAsync();

    [HttpPut("me")]
    public Task<UserDto> UpdateMe(UpdateProfileRequest request) => users.UpdateMeAsync(request);

    [HttpPut("me/profile-image/{fileId:int}")]
    public Task<UserDto> SetProfileImage(int fileId) => users.SetProfileImageAsync(fileId);

    [Authorize(Roles = Roles.Admin)]
    [HttpGet]
    public Task<PagedResult<UserDto>> Search([FromQuery] UserSearch search) => users.SearchAsync(search);

    [Authorize(Roles = Roles.Admin)]
    [HttpGet("{id:int}")]
    public Task<UserDto> Get(int id) => users.GetByIdAsync(id);

    [Authorize(Roles = Roles.Admin)]
    [HttpPut("{id:int}")]
    public Task<UserDto> Update(int id, AdminUpdateUserRequest request) => users.AdminUpdateAsync(id, request);
}

public sealed class FilesController(IFileService files) : ApiControllerBase
{
    [HttpPost]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<FileUploadResultDto> Upload(IFormFile file, [FromForm] FileCategory category)
    {
        await using var stream = file.OpenReadStream();
        using var memory = new MemoryStream();
        await stream.CopyToAsync(memory);
        return await files.UploadAsync(memory.ToArray(), file.FileName, file.ContentType, category);
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Download(int id)
    {
        var (data, contentType, fileName) = await files.GetAsync(id);
        Response.Headers.CacheControl = "private, max-age=3600";
        return contentType == "application/pdf" ? File(data, contentType, fileName) : File(data, contentType);
    }
}

public sealed class NotificationsController(INotificationService notifications) : ApiControllerBase
{
    [HttpGet]
    public Task<PagedResult<NotificationDto>> Get([FromQuery] NotificationSearch search) => notifications.GetMineAsync(search);

    [HttpGet("unread-count")]
    public async Task<object> UnreadCount() => new { count = await notifications.UnreadCountAsync() };

    [HttpPut("{id:int}/read")]
    public async Task<IActionResult> MarkRead(int id)
    {
        await notifications.MarkReadAsync(id);
        return NoContent();
    }

    [HttpPut("read-all")]
    public async Task<IActionResult> MarkAllRead()
    {
        await notifications.MarkAllReadAsync();
        return NoContent();
    }
}

public abstract class ReferenceControllerBase<T>(IReferenceService<T> service) : ApiControllerBase where T : class, IReferenceEntity
{
    [HttpGet("lookup")]
    public Task<IReadOnlyList<LookupItem>> Lookup() => service.LookupAsync();

    [Authorize(Roles = Roles.Admin)]
    [HttpGet]
    public Task<PagedResult<ReferenceDto>> Search([FromQuery] ReferenceSearch search) => service.SearchAsync(search);

    [Authorize(Roles = Roles.Admin)]
    [HttpGet("{id:int}")]
    public Task<ReferenceDto> Get(int id) => service.GetAsync(id);

    [Authorize(Roles = Roles.Admin)]
    [HttpPost]
    public Task<ReferenceDto> Create(ReferenceUpsertRequest request) => service.CreateAsync(request);

    [Authorize(Roles = Roles.Admin)]
    [HttpPut("{id:int}")]
    public Task<ReferenceDto> Update(int id, ReferenceUpsertRequest request) => service.UpdateAsync(id, request);

    [Authorize(Roles = Roles.Admin)]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        await service.DeleteAsync(id);
        return NoContent();
    }
}

public sealed class CountriesController(IReferenceService<Country> service) : ReferenceControllerBase<Country>(service);

public sealed class FideTitlesController(IReferenceService<FideTitle> service) : ReferenceControllerBase<FideTitle>(service);

public sealed class SpecializationsController(IReferenceService<Specialization> service) : ReferenceControllerBase<Specialization>(service);

public sealed class PuzzleThemesController(IReferenceService<PuzzleTheme> service) : ReferenceControllerBase<PuzzleTheme>(service);

public sealed class ContentCategoriesController(IReferenceService<ContentCategory> service) : ReferenceControllerBase<ContentCategory>(service);

public sealed class TournamentFormatsController(IReferenceService<TournamentFormat> service) : ReferenceControllerBase<TournamentFormat>(service);

public sealed class DocumentTypesController(IReferenceService<DocumentType> service) : ReferenceControllerBase<DocumentType>(service);

public sealed class TimeControlsController(ITimeControlService service) : ApiControllerBase
{
    [HttpGet("lookup")]
    public Task<IReadOnlyList<TimeControlDto>> Lookup() => service.AllAsync();

    [Authorize(Roles = Roles.Admin)]
    [HttpGet]
    public Task<PagedResult<TimeControlDto>> Search([FromQuery] ReferenceSearch search) => service.SearchAsync(search);

    [Authorize(Roles = Roles.Admin)]
    [HttpPost]
    public Task<TimeControlDto> Create(TimeControlUpsertRequest request) => service.CreateAsync(request);

    [Authorize(Roles = Roles.Admin)]
    [HttpPut("{id:int}")]
    public Task<TimeControlDto> Update(int id, TimeControlUpsertRequest request) => service.UpdateAsync(id, request);

    [Authorize(Roles = Roles.Admin)]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        await service.DeleteAsync(id);
        return NoContent();
    }
}

public sealed class SubscriptionPlansController(ISubscriptionPlanService service) : ApiControllerBase
{
    [HttpGet("active")]
    public Task<IReadOnlyList<SubscriptionPlanDto>> Active() => service.ActiveAsync();

    [Authorize(Roles = Roles.Admin)]
    [HttpGet]
    public Task<PagedResult<SubscriptionPlanDto>> Search([FromQuery] ReferenceSearch search) => service.SearchAsync(search);

    [Authorize(Roles = Roles.Admin)]
    [HttpPost]
    public Task<SubscriptionPlanDto> Create(SubscriptionPlanUpsertRequest request) => service.CreateAsync(request);

    [Authorize(Roles = Roles.Admin)]
    [HttpPut("{id:int}")]
    public Task<SubscriptionPlanDto> Update(int id, SubscriptionPlanUpsertRequest request) => service.UpdateAsync(id, request);

    [Authorize(Roles = Roles.Admin)]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        await service.DeleteAsync(id);
        return NoContent();
    }
}

[Authorize(Roles = Roles.Admin)]
public sealed class DashboardController(IDashboardService dashboard) : ApiControllerBase
{
    [HttpGet]
    public Task<DashboardDto> Get([FromQuery] int months = 6) => dashboard.GetAsync(months);

    [HttpGet("content-stats")]
    public Task<ContentStatsDto> ContentStats() => dashboard.GetContentStatsAsync();
}
