using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using XuongSo.Api.Payroll;
using XuongSo.Api.Production;
using XuongSo.Infrastructure.Payroll;
using XuongSo.Infrastructure.Production;
using XuongSo.Infrastructure.Reporting;
using XuongSo.Infrastructure.Spreadsheets;

namespace XuongSo.Api.Controllers;

[ApiController]
[Route("api/reports")]
public sealed class ReportsController(ReportQueries reports, PayrollService payroll, ProductionDbContext db) : ControllerBase
{
    [HttpGet("daily")]
    [Authorize(Policy = ProductionAccess.Read)]
    public async Task<ActionResult<DailyOutputReport>> Daily(
        [FromQuery] DateOnly date, [FromQuery] int? lineId, CancellationToken cancellationToken)
    {
        var error = ValidateProductionQuery(date, lineId);
        return error is null
            ? Ok(await reports.GetDailyOutputAsync(date, ScopeLine(lineId), cancellationToken))
            : error;
    }

    [HttpGet("daily.xlsx")]
    [Authorize(Policy = ProductionAccess.Read)]
    public async Task<IActionResult> DailyExcel(
        [FromQuery] DateOnly date, [FromQuery] int? lineId, CancellationToken cancellationToken)
    {
        var error = ValidateProductionQuery(date, lineId);
        if (error is not null)
        {
            return error;
        }

        var report = await reports.GetDailyOutputAsync(date, ScopeLine(lineId), cancellationToken);
        return File(ReportDocuments.DailyOutput(report), ReportDocuments.ExcelContentType, $"production-{date:yyyy-MM-dd}.xlsx");
    }

    [HttpGet("efficiency")]
    [Authorize(Policy = ProductionAccess.Read)]
    public async Task<ActionResult<EfficiencyReport>> Efficiency(
        [FromQuery] DateOnly from, [FromQuery] DateOnly to, [FromQuery] int? lineId, CancellationToken cancellationToken)
    {
        var error = ValidateProductionQuery(from, lineId);
        if (error is not null)
        {
            return error;
        }

        if (to < from || to == DateOnly.MaxValue || to.DayNumber - from.DayNumber > 365)
        {
            return Problem(statusCode: 400, title: "Select a date range of at most 366 days.");
        }

        return Ok(await reports.GetEfficiencyAsync(from, to, ScopeLine(lineId), cancellationToken));
    }

    [HttpGet("payroll/{periodId:int}.xlsx")]
    [Authorize(Policy = PayrollPermissions.Read)]
    public async Task<IActionResult> PayrollExcel(int periodId, CancellationToken cancellationToken)
    {
        var report = await reports.GetPayrollAsync(periodId, cancellationToken);
        return report is null
            ? NotFound()
            : File(ReportDocuments.Payroll(report), ReportDocuments.ExcelContentType, $"payroll-{periodId}.xlsx");
    }

    [HttpGet("payroll/{periodId:int}/workers/{workerId:int}/payslip.pdf")]
    [Authorize(Policy = PayrollPermissions.Read)]
    public async Task<IActionResult> PayslipPdf(int periodId, int workerId, CancellationToken cancellationToken)
    {
        var payslip = await payroll.GetPayslipAsync(periodId, workerId, cancellationToken);
        if (payslip is null)
        {
            return NotFound();
        }

        var period = await db.PayPeriods.AsNoTracking().SingleAsync(x => x.Id == periodId, cancellationToken);
        var worker = await db.Workers.AsNoTracking().SingleAsync(x => x.Id == workerId, cancellationToken);
        return File(ReportDocuments.Payslip(payslip, worker.Code, worker.Name, period), "application/pdf",
            $"payslip-{periodId}-{workerId}.pdf");
    }

    private int? ScopeLine(int? requested) => ProductionAccess.AllowedLine(User) ?? requested;

    private ActionResult? ValidateProductionQuery(DateOnly date, int? requested)
    {
        if (date == default || requested is <= 0)
        {
            return Problem(statusCode: 400, title: "Specify a date and, optionally, a positive line ID.");
        }

        return ProductionAccess.AllowedLine(User) is int assigned && requested.HasValue && requested != assigned
            ? Forbid()
            : null;
    }
}
