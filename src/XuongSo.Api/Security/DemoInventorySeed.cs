using XuongSo.Infrastructure.Inventory;
using XuongSo.Infrastructure.Production;
using XuongSo.Infrastructure.Quality;

namespace XuongSo.Api.Security;

internal static partial class DemoSeed
{
    private static readonly string[] DefectCodes =
    [
        "BỎ MŨI", "LỆCH ĐƯỜNG MAY", "BỎ MŨI", "Ố BẨN", "BỎ MŨI", "LỆCH ĐƯỜNG MAY", "ĐỨT CHỈ", "Ố BẨN", "BỎ MŨI",
        "LỆCH ĐƯỜNG MAY", "SAI CỠ"
    ];

    private static async Task SeedMaterialsAndDefectsAsync(ProductionDbContext db, WorkOrder[] orders,
        List<OutputEntry> outputs)
    {
        Material[] materials =
        [
            new() { Code = "FABRIC", Name = "Vải cotton", Unit = "m", OnHand = 10000 },
            new() { Code = "THREAD", Name = "Chỉ may", Unit = "m", OnHand = 20000 },
            new() { Code = "LABEL", Name = "Nhãn vải", Unit = "cái", OnHand = 1000 },
            new() { Code = "BUTTON", Name = "Nút áo", Unit = "cái", OnHand = 3000 },
            new() { Code = "BAG", Name = "Túi đóng gói", Unit = "cái", OnHand = 1000 }
        ];
        db.Set<Material>().AddRange(materials);
        await db.SaveChangesAsync();

        foreach (var productId in orders.Select(order => order.ProductId).Distinct())
        {
            foreach (var material in materials)
            {
                db.Set<BomLine>().Add(new BomLine
                {
                    ProductId = productId, MaterialId = material.Id,
                    QuantityPerUnit = material.Code == "THREAD" ? 4m : 1m, WastePercent = 2m
                });
            }
        }

        db.Set<DefectEntry>().AddRange(outputs.Select(output => new DefectEntry
        {
            OutputEntryId = output.Id, DefectCode = DefectCodes[output.Id % DefectCodes.Length],
            Quantity = output.DefectQuantity
        }));
        await db.SaveChangesAsync();
    }
}
