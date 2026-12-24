using System.Data;
using Dapper;
using Microsoft.EntityFrameworkCore;
using XuongSo.Domain.Production;
using XuongSo.Infrastructure.Production;

namespace XuongSo.Infrastructure.Reporting;

public sealed record DailyOutputRow(
    int LineId, string LineName, string OrderCode, string ProductCode, string OperationName,
    int Sequence, long GoodQuantity, long DefectQuantity, decimal EarnedMinutes);

public sealed record DailyOutputReport(DateOnly Date, IReadOnlyList<DailyOutputRow> Rows)
{
    public long GoodQuantity => Rows.Sum(row => row.GoodQuantity);
    public long DefectQuantity => Rows.Sum(row => row.DefectQuantity);
    public decimal EarnedMinutes => Rows.Sum(row => row.EarnedMinutes);
}

public sealed record PayrollWorkerRow(
    int WorkerId, string WorkerCode, string WorkerName, long EntryCount, long GoodQuantity, decimal Total);

public sealed record PayrollReport(
    int PeriodId, DateOnly FromDate, DateOnly ToDate, IReadOnlyList<PayrollWorkerRow> Workers)
{
    public decimal Total => Workers.Sum(worker => worker.Total);
}

public sealed record HourlyEfficiency(
    int LineId, DateTime Hour, long GoodQuantity, decimal EarnedMinutes, int Headcount, int? WorkingMinutes)
{
    public long? WorkerMinutes => (long)Headcount * WorkingMinutes;
    public decimal? Efficiency => WorkerMinutes is long value ? LineEfficiency.Calculate(EarnedMinutes, value) : null;
}

public sealed record DailyEfficiency(
    int LineId, DateOnly Date, long GoodQuantity, decimal EarnedMinutes, int Headcount,
    int? WorkingMinutes, long? WorkerMinutes)
{
    public decimal? Efficiency => WorkerMinutes is long value ? LineEfficiency.Calculate(EarnedMinutes, value) : null;
}

public sealed record EfficiencyReport(IReadOnlyList<HourlyEfficiency> Hourly, IReadOnlyList<DailyEfficiency> Daily);

public sealed class ReportQueries(ProductionDbContext db)
{
    public async Task<DailyOutputReport> GetDailyOutputAsync(
        DateOnly date, int? lineId, CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT orders.LineId, line.Name AS LineName, orders.Code AS OrderCode, product.Code AS ProductCode,
                   operation.Name AS OperationName, operation.Sequence,
                   SUM(CONVERT(bigint, entry.GoodQuantity)) AS GoodQuantity,
                   SUM(CONVERT(bigint, entry.DefectQuantity)) AS DefectQuantity,
                   CONVERT(decimal(25,4), SUM(operation.SamMinutes * entry.GoodQuantity)) AS EarnedMinutes
            FROM dbo.OutputEntries AS entry
            INNER JOIN dbo.Bundles AS bundle ON bundle.Id = entry.BundleId
            INNER JOIN dbo.WorkOrders AS orders ON orders.Id = bundle.WorkOrderId
            INNER JOIN dbo.Operations AS operation ON operation.Id = entry.OperationId
            INNER JOIN dbo.Products AS product ON product.Id = orders.ProductId
            INNER JOIN dbo.Lines AS line ON line.Id = orders.LineId
            WHERE entry.IsVoided = 0 AND entry.WorkDate = @Date AND (@LineId IS NULL OR orders.LineId = @LineId)
            GROUP BY orders.LineId, line.Name, orders.Code, product.Code, operation.Name, operation.Sequence
            ORDER BY orders.LineId, orders.Code, operation.Sequence;
            """;
        var parameters = new DynamicParameters();
        parameters.Add("Date", date.ToDateTime(TimeOnly.MinValue), DbType.Date);
        parameters.Add("LineId", lineId, DbType.Int32);
        var rows = await db.Database.GetDbConnection().QueryAsync<DailyOutputRow>(
            new CommandDefinition(sql, parameters, cancellationToken: cancellationToken));

        return new DailyOutputReport(date, rows.AsList());
    }

    public async Task<PayrollReport?> GetPayrollAsync(int periodId, CancellationToken cancellationToken)
    {
        var period = await db.PayPeriods.AsNoTracking().SingleOrDefaultAsync(x => x.Id == periodId, cancellationToken);
        if (period is null)
        {
            return null;
        }

        var workers = await db.Database.GetDbConnection().QueryAsync<PayrollWorkerRow>(new CommandDefinition(
            "dbo.sp_PayrollForPeriod", new { PeriodId = periodId }, commandType: CommandType.StoredProcedure,
            cancellationToken: cancellationToken));

        return new PayrollReport(period.Id, period.FromDate, period.ToDate, workers.AsList());
    }

    public async Task<EfficiencyReport> GetEfficiencyAsync(
        DateOnly from, DateOnly to, int? lineId, CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT LineId, Hour, GoodQuantity, EarnedMinutes, Headcount, WorkingMinutes
            FROM dbo.HourlyOutput
            WHERE Hour >= @From AND Hour < @To AND (@LineId IS NULL OR LineId = @LineId)
            ORDER BY Hour, LineId;
            """;
        var parameters = new DynamicParameters();
        parameters.Add("From", from.ToDateTime(TimeOnly.MinValue), DbType.DateTime2);
        parameters.Add("To", to.AddDays(1).ToDateTime(TimeOnly.MinValue), DbType.DateTime2);
        parameters.Add("LineId", lineId, DbType.Int32);
        var hours = await db.Database.GetDbConnection().QueryAsync<HourlyEfficiency>(
            new CommandDefinition(sql, parameters, cancellationToken: cancellationToken));

        var days = hours.GroupBy(hour => new { hour.LineId, Date = DateOnly.FromDateTime(hour.Hour) })
            .Select(group =>
            {
                var complete = group.All(hour => hour.WorkingMinutes.HasValue);
                return new DailyEfficiency(group.Key.LineId, group.Key.Date, group.Sum(x => x.GoodQuantity),
                    group.Sum(x => x.EarnedMinutes), group.Max(x => x.Headcount),
                    complete ? group.Sum(x => x.WorkingMinutes) : null,
                    complete ? group.Sum(x => x.WorkerMinutes) : null);
            }).ToArray();
        return new EfficiencyReport(hours.AsList(), days);
    }
}
