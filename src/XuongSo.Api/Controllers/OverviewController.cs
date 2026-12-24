using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using XuongSo.Api.Production;
using XuongSo.Infrastructure.Reporting;

namespace XuongSo.Api.Controllers;

[ApiController]
[Route("api/reports/overview")]
public sealed class OverviewController(
    OverviewQueries overview, TimeProvider clock, IConfiguration configuration) : ControllerBase
{
    private const int DefaultDays = 10;
    private const int MaximumDays = 31;

    [HttpGet]
    [Authorize(Policy = ProductionAccess.Read)]
    public async Task<ActionResult<OverviewReport>> Get(
        CancellationToken cancellationToken, [FromQuery] int days = DefaultDays)
    {
        if (days is < 1 or > MaximumDays)
        {
            return Problem(statusCode: 400, title: $"Select between 1 and {MaximumDays} days.");
        }

        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(
            configuration["Production:TimeZone"] ?? "Asia/Ho_Chi_Minh");
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), timeZone).DateTime);
        return await overview.GetAsync(today, days, ProductionAccess.AllowedLine(User), cancellationToken);
    }
}
