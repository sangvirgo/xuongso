namespace XuongSo.Domain.Inventory;

public static class MaterialAllowance
{
    public static decimal Calculate(decimal quantityPerUnit, int orderQuantity, decimal wastePercent) =>
        quantityPerUnit * orderQuantity * (1m + wastePercent / 100m);

    public static bool RequiresApproval(decimal alreadyIssued, decimal requested, decimal allowance) =>
        alreadyIssued + requested > allowance;
}
