using XuongSo.Domain.Inventory;
using XuongSo.Domain.Payroll;
using XuongSo.Domain.Production;

namespace XuongSo.UnitTests;

public sealed class CalculationTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1500)]
    [InlineData(2, 3000)]
    [InlineData(-1, -1500)]
    public void Piece_pay_uses_approved_quantity_and_preserves_signed_adjustments(int quantity, int expected)
    {
        Assert.Equal((decimal)expected, PiecePay.Calculate(quantity, 1500m));
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(10, 0, 0)]
    [InlineData(0, 100, 0)]
    [InlineData(100, 100, 100)]
    [InlineData(101, 100, 101)]
    public void Efficiency_divides_earned_minutes_by_worker_minutes_without_capping_at_one(
        int earnedMinutes, int workerMinutes, int expectedHundredths)
    {
        Assert.Equal(expectedHundredths / 100m, LineEfficiency.Calculate(earnedMinutes, workerMinutes));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 11)]
    [InlineData(2, 22)]
    public void Material_allowance_applies_waste_to_the_order_quantity(int orderQuantity, int expected)
    {
        Assert.Equal((decimal)expected, MaterialAllowance.Calculate(10m, orderQuantity, 10m));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public void Overissue_approval_is_required_only_past_the_allowance(int requested, bool expected)
    {
        Assert.Equal((decimal)expected, MaterialAllowance.RequiresApproval(21m, requested, 22m));
    }
}
