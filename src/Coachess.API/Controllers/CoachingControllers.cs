using Coachess.Model.Common;
using Coachess.Model.Dtos;
using Coachess.Services.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Coachess.API.Controllers;

public sealed class CoachesController(ICoachService coaches, IReviewService reviews) : ApiControllerBase
{
    [HttpGet]
    public Task<PagedResult<CoachListItemDto>> Search([FromQuery] CoachSearch search) => coaches.SearchAsync(search);

    [HttpGet("{id:int}")]
    public Task<CoachDetailsDto> Get(int id) => coaches.GetAsync(id);

    [HttpGet("{id:int}/availability")]
    public Task<IReadOnlyList<CoachAvailabilityDto>> Availability(int id) => coaches.GetAvailabilityAsync(id);

    [HttpGet("{id:int}/slots")]
    public Task<IReadOnlyList<TimeSlotDto>> Slots(int id, [FromQuery] DateOnly date, [FromQuery] int durationMinutes = 60) => coaches.GetSlotsAsync(id, date, durationMinutes);

    [HttpGet("{id:int}/reviews")]
    public Task<ReviewSummaryDto> Reviews(int id, [FromQuery] BaseSearch search) => reviews.GetForCoachAsync(id, search);

    [HttpPost("{id:int}/reviews")]
    public Task<ReviewDto> Review(int id, CreateReviewRequest request) => reviews.CreateAsync(id, request);

    [HttpGet("application")]
    public async Task<IActionResult> MyApplication()
    {
        var application = await coaches.GetMyApplicationAsync();
        return application is null ? NoContent() : Ok(application);
    }

    [HttpPost("application")]
    public Task<CoachVerificationDetailsDto> Apply(CoachApplicationRequest request) => coaches.ApplyAsync(request);

    [HttpPost("application/documents")]
    public Task<CoachDocumentDto> AddDocument([FromQuery] int fileId, [FromQuery] int documentTypeId) => coaches.AddDocumentAsync(fileId, documentTypeId);

    [Authorize(Roles = Roles.Coach)]
    [HttpPost("availability")]
    public Task<CoachAvailabilityDto> AddAvailability(CoachAvailabilityRequest request) => coaches.AddAvailabilityAsync(request);

    [Authorize(Roles = Roles.Coach)]
    [HttpDelete("availability/{id:int}")]
    public async Task<IActionResult> DeleteAvailability(int id)
    {
        await coaches.DeleteAvailabilityAsync(id);
        return NoContent();
    }

    [Authorize(Roles = Roles.Admin)]
    [HttpGet("verifications")]
    public Task<PagedResult<CoachVerificationListItemDto>> Verifications([FromQuery] CoachVerificationSearch search) => coaches.SearchVerificationsAsync(search);

    [Authorize(Roles = Roles.Admin)]
    [HttpGet("verifications/{id:int}")]
    public Task<CoachVerificationDetailsDto> Verification(int id) => coaches.GetVerificationAsync(id);

    [Authorize(Roles = Roles.Admin)]
    [HttpPost("verifications/{id:int}/approve")]
    public Task<CoachVerificationDetailsDto> Approve(int id) => coaches.ApproveAsync(id);

    [Authorize(Roles = Roles.Admin)]
    [HttpPost("verifications/{id:int}/reject")]
    public Task<CoachVerificationDetailsDto> Reject(int id, ReasonRequest request) => coaches.RejectAsync(id, request);
}

public sealed class BookingsController(IBookingService bookings) : ApiControllerBase
{
    [HttpPost]
    public Task<BookingDto> Create(CreateBookingRequest request) => bookings.CreateAsync(request);

    [HttpGet("mine")]
    public Task<PagedResult<BookingDto>> Mine([FromQuery] BookingSearch search) => bookings.SearchMineAsync(search);

    [Authorize(Roles = Roles.Admin)]
    [HttpGet]
    public Task<PagedResult<BookingDto>> All([FromQuery] BookingSearch search) => bookings.SearchAllAsync(search);

    [HttpGet("{id:int}")]
    public Task<BookingDto> Get(int id) => bookings.GetAsync(id);

    [HttpPost("{id:int}/cancel")]
    public Task<BookingDto> Cancel(int id, [FromBody] CancelRequest? request) => bookings.CancelAsync(id, request?.Reason);

    [HttpPost("{id:int}/complete")]
    public Task<BookingDto> Complete(int id, CompleteBookingRequest request) => bookings.CompleteAsync(id, request);
}

public sealed class CancelRequest
{
    [System.ComponentModel.DataAnnotations.StringLength(500, ErrorMessage = "The reason can have at most 500 characters.")]
    public string? Reason { get; set; }
}

public sealed class GroupSessionsController(IGroupSessionService sessions) : ApiControllerBase
{
    [HttpGet]
    public Task<PagedResult<GroupSessionDto>> Search([FromQuery] GroupSessionSearch search) => sessions.SearchAsync(search);

    [HttpGet("{id:int}")]
    public Task<GroupSessionDto> Get(int id) => sessions.GetAsync(id);

    [Authorize(Roles = Roles.Coach)]
    [HttpPost]
    public Task<GroupSessionDto> Create(GroupSessionUpsertRequest request) => sessions.CreateAsync(request);

    [Authorize(Roles = Roles.AdminOrCoach)]
    [HttpPut("{id:int}")]
    public Task<GroupSessionDto> Update(int id, GroupSessionUpsertRequest request) => sessions.UpdateAsync(id, request);

    [Authorize(Roles = Roles.AdminOrCoach)]
    [HttpPost("{id:int}/cancel")]
    public Task<GroupSessionDto> Cancel(int id, ReasonRequest request) => sessions.CancelAsync(id, request);

    [Authorize(Roles = Roles.AdminOrCoach)]
    [HttpPost("{id:int}/complete")]
    public Task<GroupSessionDto> Complete(int id) => sessions.CompleteAsync(id);

    [HttpPost("{id:int}/enroll")]
    public Task<EnrollmentDto> Enroll(int id) => sessions.EnrollAsync(id);

    [HttpGet("enrollments/mine")]
    public Task<PagedResult<EnrollmentDto>> MyEnrollments([FromQuery] BaseSearch search) => sessions.MyEnrollmentsAsync(search);

    [HttpPost("enrollments/{enrollmentId:int}/cancel")]
    public Task<EnrollmentDto> CancelEnrollment(int enrollmentId) => sessions.CancelEnrollmentAsync(enrollmentId);
}

public sealed class VideoGuidesController(IVideoGuideService videos) : ApiControllerBase
{
    [HttpGet]
    public Task<PagedResult<VideoGuideDto>> Search([FromQuery] VideoGuideSearch search) => videos.SearchAsync(search);

    [HttpGet("{id:int}")]
    public Task<VideoGuideDto> Get(int id) => videos.GetAsync(id);

    [HttpPost("{id:int}/open")]
    public Task<VideoGuideDto> Open(int id) => videos.OpenAsync(id);

    [Authorize(Roles = Roles.Admin)]
    [HttpPost]
    public Task<VideoGuideDto> Create(VideoGuideUpsertRequest request) => videos.CreateAsync(request);

    [Authorize(Roles = Roles.Admin)]
    [HttpPut("{id:int}")]
    public Task<VideoGuideDto> Update(int id, VideoGuideUpsertRequest request) => videos.UpdateAsync(id, request);

    [Authorize(Roles = Roles.Admin)]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        await videos.DeleteAsync(id);
        return NoContent();
    }
}

public sealed class CoursesController(ICourseService courses) : ApiControllerBase
{
    [HttpGet]
    public Task<PagedResult<CourseDto>> Search([FromQuery] CourseSearch search) => courses.SearchAsync(search);

    [HttpGet("{id:int}")]
    public Task<CourseDetailsDto> Get(int id) => courses.GetAsync(id);

    [HttpPost("lessons/{lessonId:int}/complete")]
    public Task<CourseLessonDto> CompleteLesson(int lessonId) => courses.CompleteLessonAsync(lessonId);

    [Authorize(Roles = Roles.Admin)]
    [HttpPost]
    public Task<CourseDto> Create(CourseUpsertRequest request) => courses.CreateAsync(request);

    [Authorize(Roles = Roles.Admin)]
    [HttpPut("{id:int}")]
    public Task<CourseDto> Update(int id, CourseUpsertRequest request) => courses.UpdateAsync(id, request);

    [Authorize(Roles = Roles.Admin)]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        await courses.DeleteAsync(id);
        return NoContent();
    }

    [Authorize(Roles = Roles.Admin)]
    [HttpPost("{id:int}/lessons")]
    public Task<CourseLessonDto> AddLesson(int id, CourseLessonUpsertRequest request) => courses.AddLessonAsync(id, request);

    [Authorize(Roles = Roles.Admin)]
    [HttpPut("lessons/{lessonId:int}")]
    public Task<CourseLessonDto> UpdateLesson(int lessonId, CourseLessonUpsertRequest request) => courses.UpdateLessonAsync(lessonId, request);

    [Authorize(Roles = Roles.Admin)]
    [HttpDelete("lessons/{lessonId:int}")]
    public async Task<IActionResult> DeleteLesson(int lessonId)
    {
        await courses.DeleteLessonAsync(lessonId);
        return NoContent();
    }
}
