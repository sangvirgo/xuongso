namespace XuongSo.Domain.Production;

public readonly record struct OperationOutput(int Sequence, DateOnly WorkDate, int GoodQuantity);

public sealed record WorkOrderProgress(
    int FinishedQuantity,
    decimal CompletionPercentage,
    IReadOnlyDictionary<int, decimal> PercentageByOperation,
    bool AtRisk)
{
    public static WorkOrderProgress Calculate(
        int orderQuantity,
        IReadOnlyCollection<int> operationSequences,
        IEnumerable<OperationOutput> outputs,
        DateOnly today,
        DateOnly dueDate)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(orderQuantity);
        if (operationSequences.Count == 0)
        {
            throw new ArgumentException("A work order needs at least one operation.", nameof(operationSequences));
        }

        var lastSequence = operationSequences.Max();
        var firstPaceDay = Math.Max(DateOnly.MinValue.DayNumber, today.DayNumber - 2);
        var totals = new Dictionary<int, int>();
        var recentFinished = 0;

        foreach (var output in outputs)
        {
            if (output.WorkDate > today)
            {
                continue;
            }

            totals[output.Sequence] = totals.GetValueOrDefault(output.Sequence) + output.GoodQuantity;
            if (output.Sequence == lastSequence && output.WorkDate.DayNumber >= firstPaceDay)
            {
                recentFinished += output.GoodQuantity;
            }
        }

        var finished = totals.GetValueOrDefault(lastSequence);
        var remainingDays = Math.Max(0, dueDate.DayNumber - today.DayNumber);
        var remainingQuantity = orderQuantity - finished;
        var percentages = operationSequences.ToDictionary(
            sequence => sequence,
            sequence => 100m * totals.GetValueOrDefault(sequence) / orderQuantity);

        return new WorkOrderProgress(
            finished,
            percentages[lastSequence],
            percentages,
            remainingQuantity > 0 && Math.Max(0, recentFinished) * (decimal)remainingDays < 3m * remainingQuantity);
    }
}
