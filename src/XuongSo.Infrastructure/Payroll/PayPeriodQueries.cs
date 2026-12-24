using Microsoft.EntityFrameworkCore;

namespace XuongSo.Infrastructure.Payroll;

internal static class PayPeriodQueries
{
    // Hold the range even if no period covers this date yet. Period creation and locking must wait.
    internal static IQueryable<PayPeriod> HoldForDate(this DbSet<PayPeriod> periods, DateOnly date) =>
        periods.FromSql($"""
            SELECT * FROM dbo.PayPeriods WITH (HOLDLOCK)
            WHERE FromDate <= {date} AND ToDate >= {date}
            """).AsNoTracking();
}
