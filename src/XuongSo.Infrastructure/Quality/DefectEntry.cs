using XuongSo.Infrastructure.Production;

namespace XuongSo.Infrastructure.Quality;

public sealed class DefectEntry
{
    public int Id { get; set; }
    public int OutputEntryId { get; set; }
    public OutputEntry? OutputEntry { get; set; }
    public required string DefectCode { get; set; }
    public int Quantity { get; set; }
}

public sealed record DefectQuantity(string DefectCode, int Quantity);
