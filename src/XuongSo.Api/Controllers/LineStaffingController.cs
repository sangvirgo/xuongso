using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using XuongSo.Infrastructure.Production;
using XuongSo.Infrastructure.Reporting;

namespace XuongSo.Api.Controllers;

[ApiController]
[Route("api/reports/staffing")]
[Authorize(Policy = "catalog.manage")]
public sealed class LineStaffingController(ProductionDbContext db) : ControllerBase
{
    [HttpPut]
    public async Task<IActionResult> SetStaffing(StaffingInput input, CancellationToken cancellationToken)
    {
        if (input.WorkDate == default || input.Hour is < 0 or > 23 ||
            input.Headcount < 0 || input.WorkingMinutes is < 0 or > 60)
        {
            return Problem(statusCode: 422, title: "Provide a valid date, hour, headcount and working minutes.");
        }

        if (!await db.Lines.AnyAsync(line => line.Id == input.LineId, cancellationToken))
        {
            return NotFound();
        }

        var hour = input.WorkDate.ToDateTime(new TimeOnly(input.Hour, 0));
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var row = await db.Set<LineStaffing>().FromSql($"""
            SELECT * FROM dbo.LineStaffing WITH (UPDLOCK, HOLDLOCK)
            WHERE LineId = {input.LineId} AND Hour = {hour}
            """).SingleOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            row = new LineStaffing { LineId = input.LineId, Hour = hour };
            db.Add(row);
        }

        row.Headcount = input.Headcount;
        row.WorkingMinutes = input.WorkingMinutes;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return NoContent();
    }

    public sealed record StaffingInput(int LineId, DateOnly WorkDate, int Hour, int Headcount, int WorkingMinutes);
}
