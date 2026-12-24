using XuongSo.Domain.Production;

namespace XuongSo.UnitTests;

public sealed class ProductionTests
{
    private static readonly DateOnly Today = new(2026, 12, 24);

    [Fact]
    public void Completion_counts_only_the_final_operation()
    {
        var progress = WorkOrderProgress.Calculate(100, [10, 40],
            [new(10, Today, 90), new(40, Today, 30), new(40, Today.AddDays(1), 5)],
            Today, Today.AddDays(2));

        Assert.Equal(30, progress.FinishedQuantity);
        Assert.Equal(30m, progress.CompletionPercentage);
        Assert.Equal(90m, progress.PercentageByOperation[10]);
    }

    [Theory]
    [InlineData(0, 1, true)]
    [InlineData(59, 2, true)]
    [InlineData(60, 2, false)]
    [InlineData(61, 2, false)]
    [InlineData(100, 0, false)]
    public void Forecast_uses_three_calendar_days_and_strict_pace_comparison(
        int recent, int remainingDays, bool expectedAtRisk)
    {
        var progress = WorkOrderProgress.Calculate(100, [40], [new(40, Today.AddDays(-2), recent)],
            Today, Today.AddDays(remainingDays));

        Assert.Equal(expectedAtRisk, progress.AtRisk);
    }

    [Fact]
    public void Old_output_counts_toward_completion_but_not_current_pace()
    {
        var progress = WorkOrderProgress.Calculate(100, [40],
            [new(40, Today.AddDays(-3), 95)], Today, Today.AddDays(3));

        Assert.Equal(95m, progress.CompletionPercentage);
        Assert.True(progress.AtRisk);
    }

    [Theory]
    [InlineData(0, 0, null)]
    [InlineData(6, 4, null)]
    [InlineData(7, 4, OutputViolation.BundleQuantityExceeded)]
    [InlineData(-1, 0, OutputViolation.NegativeQuantity)]
    public void Checks_total_across_all_entries_on_one_bundle(
        int good, int otherGood, OutputViolation? expected)
    {
        Assert.Equal(expected, OutputRules.Validate(good, 0, otherGood, 10, null, null, true, 1, 1));
    }

    [Theory]
    [InlineData(5, true, null)]
    [InlineData(6, true, OutputViolation.PreviousOperationExceeded)]
    [InlineData(6, false, null)]
    [InlineData(3, true, OutputViolation.BelowNextOperation)]
    public void Sequence_has_to_hold_on_both_sides_of_an_edit(
        int good, bool enforceSequence, OutputViolation? expected)
    {
        Assert.Equal(expected, OutputRules.Validate(good, 0, 0, 10, 5, 4, true, 1, 1, enforceSequence));
    }

    [Theory]
    [InlineData(false, 1, OutputViolation.InactiveWorker)]
    [InlineData(true, 2, OutputViolation.WorkerFromOtherLine)]
    public void Worker_must_be_active_on_the_orders_line(
        bool active, int lineId, OutputViolation expected)
    {
        Assert.Equal(expected, OutputRules.Validate(1, 0, 0, 10, null, null, active, lineId, 1));
    }
}
