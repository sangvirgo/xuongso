namespace XuongSo.Domain.Production;

public enum OutputViolation
{
    NegativeQuantity,
    InactiveWorker,
    WorkerFromOtherLine,
    BundleQuantityExceeded,
    PreviousOperationExceeded,
    BelowNextOperation,
    NegativeOperationTotal
}

public static class OutputRules
{
    // On edit, count the other entries for this bundle and operation in otherGoodQuantity.
    public static OutputViolation? Validate(
        int goodQuantity,
        int defectQuantity,
        int otherGoodQuantity,
        int bundleQuantity,
        int? previousOperationGood,
        int? nextOperationGood,
        bool workerIsActive,
        int workerLineId,
        int orderLineId,
        bool enforceSequence = true)
    {
        if (goodQuantity < 0 || defectQuantity < 0)
        {
            return OutputViolation.NegativeQuantity;
        }

        if (!workerIsActive)
        {
            return OutputViolation.InactiveWorker;
        }

        if (workerLineId != orderLineId)
        {
            return OutputViolation.WorkerFromOtherLine;
        }

        var operationGood = (long)otherGoodQuantity + goodQuantity;
        if (operationGood < 0)
        {
            return OutputViolation.NegativeOperationTotal;
        }

        if (operationGood > bundleQuantity)
        {
            return OutputViolation.BundleQuantityExceeded;
        }

        if (enforceSequence && operationGood > previousOperationGood)
        {
            return OutputViolation.PreviousOperationExceeded;
        }

        if (enforceSequence && operationGood < nextOperationGood)
        {
            return OutputViolation.BelowNextOperation;
        }

        return null;
    }
}
