using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using XuongSo.Infrastructure.Production;
using XuongSo.Api.Payroll;
using XuongSo.Api.Production;
using XuongSo.Infrastructure.Payroll;

namespace XuongSo.Api.Controllers;

[ApiController]
[Route("api/payroll")]
public sealed class PayrollController(
    PayrollService payroll,
    ProductionDbContext db,
    AdjustmentWriter adjustments,
    OutputNotifications notifications,
    IConfiguration configuration) : ControllerBase
{
    [HttpGet("periods")]
    [Authorize(Policy = PayrollPermissions.Read)]
    public async Task<IActionResult> Periods(CancellationToken cancellationToken) =>
        Ok(await db.PayPeriods.AsNoTracking().OrderByDescending(x => x.FromDate).ToListAsync(cancellationToken));

    [HttpPost("periods")]
    [Authorize(Policy = PayrollPermissions.Manage)]
    public async Task<ActionResult<PayPeriod>> CreatePeriod(PeriodDates dates, CancellationToken cancellationToken)
    {
        if (dates.FromDate == default || dates.FromDate > dates.ToDate)
        {
            return Problem(statusCode: 400, title: "Invalid payroll period dates.");
        }

        var period = await payroll.CreatePeriodAsync(dates.FromDate, dates.ToDate, cancellationToken);
        return period is null
            ? Problem(statusCode: 409, title: "Payroll periods cannot overlap.")
            : StatusCode(StatusCodes.Status201Created, period);
    }

    [HttpPut("periods/{id:int}/lock")]
    [Authorize(Policy = PayrollPermissions.Manage)]
    public async Task<IActionResult> LockPeriod(int id, CancellationToken cancellationToken)
    {
        var actor = User.FindFirst("sub")?.Value;
        if (string.IsNullOrWhiteSpace(actor) || actor.Length > 200)
        {
            return Forbid();
        }

        var error = await payroll.LockPeriodAsync(id, actor, cancellationToken);
        return error switch
        {
            null => NoContent(),
            "unapproved_output" => Problem(statusCode: 409, title: "Production output must be approved before closing.",
                detail: error),
            _ => Problem(statusCode: 404, title: "Payroll period not found.")
        };
    }

    [HttpPost("approvals")]
    [Authorize(Policy = PayrollPermissions.Approve)]
    public async Task<IActionResult> ApproveDay(DailyApproval approval, CancellationToken cancellationToken)
    {
        if (approval.WorkDate == default || approval.LineId <= 0)
        {
            return Problem(statusCode: 400, title: "A line and work date are required.");
        }

        if (ProductionAccess.AllowedLine(User) is int line && line != approval.LineId)
        {
            return Forbid();
        }

        var result = await payroll.ApproveDayAsync(approval.WorkDate, approval.LineId, cancellationToken);
        return result.Error is null
            ? Ok(new { approved = result.Count })
            : Problem(statusCode: 409, title: "Output was not approved.", detail: result.Error);
    }

    [HttpPost("output/{id:int}/adjustments")]
    [Authorize(Policy = PayrollPermissions.Adjust)]
    public async Task<IActionResult> Adjust(int id, AdjustmentRequest request, CancellationToken cancellationToken)
    {
        var actor = User.FindFirst("sub")?.Value;
        if (string.IsNullOrWhiteSpace(actor) || actor.Length > 200)
        {
            return Forbid();
        }

        var result = await adjustments.CreateAsync(id, request.GoodQuantityDelta, request.WorkDate, request.Reason,
            actor, ProductionAccess.AllowedLine(User), configuration.GetValue("Production:EnforceSequence", true),
            cancellationToken);
        if (result.Entry is not { } entry || result.LineId is not int lineId)
        {
            return Problem(statusCode: result.Error switch
            {
                "not_found" => 404,
                "original_not_finalized" or "open_period_required" => 409,
                _ => 422
            }, title: "Adjustment was not recorded.", detail: result.Error);
        }

        await notifications.BroadcastAsync(lineId, entry.BundleId, entry.Id);

        return CreatedAtAction(nameof(ProductionController.GetOutput), "Production", new { entryId = entry.Id },
            new { entry.Id, entry.AdjustsEntryId, entry.GoodQuantity, entry.WorkDate, entry.Reason });
    }

    [HttpGet("periods/{periodId:int}/workers/{workerId:int}/payslip")]
    [Authorize(Policy = PayrollPermissions.Read)]
    public async Task<ActionResult<Payslip>> Payslip(int periodId, int workerId, CancellationToken cancellationToken)
    {
        var payslip = await payroll.GetPayslipAsync(periodId, workerId, cancellationToken);
        return payslip is null ? NotFound() : Ok(payslip);
    }

    public sealed record PeriodDates(DateOnly FromDate, DateOnly ToDate);
    public sealed record DailyApproval(DateOnly WorkDate, int LineId);
    public sealed record AdjustmentRequest(int GoodQuantityDelta, DateOnly WorkDate, string Reason);
}
