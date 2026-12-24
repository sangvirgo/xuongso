namespace XuongSo.Domain.Payroll;

public static class PiecePay
{
    public static decimal Calculate(int approvedGoodQuantity, decimal rate) => approvedGoodQuantity * rate;
}
