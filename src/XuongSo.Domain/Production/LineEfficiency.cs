namespace XuongSo.Domain.Production;

public static class LineEfficiency
{
    public static decimal Calculate(decimal earnedMinutes, long workerMinutes) =>
        workerMinutes > 0 ? earnedMinutes / workerMinutes : 0;
}
