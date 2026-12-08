using Coachess.Model.Common;
using Coachess.Model.Dtos;
using Coachess.Services.Payments;
using Coachess.Services.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Coachess.API.Controllers;

public sealed class TournamentsController(ITournamentService tournaments) : ApiControllerBase
{
    [HttpGet]
    public Task<PagedResult<TournamentDto>> Search([FromQuery] TournamentSearch search) => tournaments.SearchAsync(search);

    [HttpGet("{id:int}")]
    public Task<TournamentDto> Get(int id) => tournaments.GetAsync(id);

    [HttpPost("{id:int}/register")]
    public Task<TournamentDto> Register(int id) => tournaments.RegisterAsync(id);

    [HttpPost("registrations/{registrationId:int}/cancel")]
    public Task<TournamentDto> CancelRegistration(int registrationId, [FromBody] CancelRequest? request) => tournaments.CancelRegistrationAsync(registrationId, request?.Reason);

    [Authorize(Roles = Roles.Admin)]
    [HttpPost]
    public Task<TournamentDto> Create(TournamentUpsertRequest request) => tournaments.CreateAsync(request);

    [Authorize(Roles = Roles.Admin)]
    [HttpPut("{id:int}")]
    public Task<TournamentDto> Update(int id, TournamentUpsertRequest request) => tournaments.UpdateAsync(id, request);

    [Authorize(Roles = Roles.Admin)]
    [HttpPost("{id:int}/status")]
    public Task<TournamentDto> ChangeStatus(int id, ChangeTournamentStatusRequest request) => tournaments.ChangeStatusAsync(id, request);

    [Authorize(Roles = Roles.Admin)]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        await tournaments.DeleteAsync(id);
        return NoContent();
    }

    [Authorize(Roles = Roles.Admin)]
    [HttpGet("{id:int}/registrations")]
    public Task<PagedResult<TournamentRegistrationDto>> Registrations(int id, [FromQuery] BaseSearch search) => tournaments.GetRegistrationsAsync(id, search);

    [Authorize(Roles = Roles.Admin)]
    [HttpGet("report")]
    public Task<TournamentReportDto> Report([FromQuery] DateTime from, [FromQuery] DateTime to) => tournaments.GetReportAsync(from, to);
}

public sealed class PaymentsController(IPaymentService payments) : ApiControllerBase
{
    [HttpGet("config")]
    public PaymentConfigDto Config() => payments.GetConfig();

    [HttpPost]
    public Task<PaymentIntentDto> Create(CreatePaymentRequest request) => payments.CreateAsync(request);

    [HttpPost("{id:int}/confirm")]
    public Task<PaymentDto> Confirm(int id) => payments.ConfirmAsync(id);

    [HttpPost("{id:int}/abandon")]
    public async Task<IActionResult> Abandon(int id)
    {
        await payments.AbandonAsync(id);
        return NoContent();
    }

    [HttpGet("mine")]
    public Task<PagedResult<PaymentDto>> Mine([FromQuery] PaymentSearch search) => payments.GetMineAsync(search);

    [AllowAnonymous]
    [HttpPost("webhook")]
    public async Task<IActionResult> Webhook()
    {
        using var reader = new StreamReader(Request.Body);
        var json = await reader.ReadToEndAsync();
        await payments.HandleWebhookAsync(json, Request.Headers["Stripe-Signature"].ToString());
        return Ok();
    }

    [Authorize(Roles = Roles.Admin)]
    [HttpGet]
    public Task<PagedResult<PaymentDto>> Search([FromQuery] PaymentSearch search) => payments.SearchAsync(search);

    [Authorize(Roles = Roles.Admin)]
    [HttpGet("{id:int}")]
    public Task<PaymentDetailsDto> Get(int id) => payments.GetDetailsAsync(id);

    [Authorize(Roles = Roles.Admin)]
    [HttpPost("{id:int}/refund")]
    public Task<PaymentDetailsDto> Refund(int id, RefundRequest request) => payments.RefundAsync(id, request);

    [Authorize(Roles = Roles.Admin)]
    [HttpPost("{id:int}/payout")]
    public Task<PaymentDto> MarkPayout(int id) => payments.MarkPayoutPaidAsync(id);

    [Authorize(Roles = Roles.Admin)]
    [HttpGet("summary")]
    public Task<FinanceSummaryDto> Summary() => payments.GetSummaryAsync();

    [Authorize(Roles = Roles.Admin)]
    [HttpGet("report")]
    public Task<FinanceReportDto> Report([FromQuery] DateTime from, [FromQuery] DateTime to) => payments.GetReportAsync(from, to);

    [Authorize(Roles = Roles.Admin)]
    [HttpGet("export")]
    public async Task<IActionResult> Export([FromQuery] PaymentSearch search) =>
        File(await payments.ExportCsvAsync(search), "text/csv", $"coachess-transakcije-{DateTime.UtcNow:yyyyMMdd}.csv");
}

public sealed class SubscriptionsController(ISubscriptionService subscriptions) : ApiControllerBase
{
    [HttpGet("current")]
    public async Task<IActionResult> Current()
    {
        var current = await subscriptions.GetCurrentAsync();
        return current is null ? NoContent() : Ok(current);
    }

    [HttpGet("history")]
    public Task<PagedResult<SubscriptionDto>> History([FromQuery] BaseSearch search) => subscriptions.GetHistoryAsync(search);

    [HttpPost]
    public Task<SubscriptionDto> Subscribe(CreateSubscriptionRequest request) => subscriptions.SubscribeAsync(request);

    [HttpPost("{id:int}/cancel")]
    public Task<SubscriptionDto> Cancel(int id) => subscriptions.CancelPendingAsync(id);
}
