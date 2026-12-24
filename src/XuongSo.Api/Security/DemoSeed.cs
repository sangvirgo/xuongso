using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using XuongSo.Infrastructure.Payroll;
using XuongSo.Infrastructure.Production;
using XuongSo.Infrastructure.Reporting;
using XuongSo.Infrastructure.Security;

namespace XuongSo.Api.Security;

internal static partial class DemoSeed
{
    private static readonly string[] AdminPermissions =
    [
        "production.read", "production.write", "security.manage", "catalog.manage", "catalog.import",
        "payroll.approve-output", "payroll.adjust-output", "payroll.manage-periods", "payroll.read",
        "inventory.read", "inventory.issue", "inventory.manage-bom", "inventory.approve-overissue", "quality.read"
    ];

    public static async Task RunAsync(IServiceProvider services, IConfiguration configuration)
    {
        var db = services.GetRequiredService<ProductionDbContext>();
        var clock = services.GetRequiredService<TimeProvider>();
        var localTime = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(clock.GetUtcNow(),
            configuration["Production:TimeZone"] ?? "Asia/Ho_Chi_Minh");
        var today = DateOnly.FromDateTime(localTime.DateTime);

        await using var transaction = await db.Database.BeginTransactionAsync();
        var lines = await db.Lines.Where(x => x.Name == "Chuyền 1").ToListAsync();
        if (lines.Count == 0)
        {
            lines = Enumerable.Range(1, 3).Select(number => new Line { Name = $"Chuyền {number}" }).ToList();
            db.Lines.AddRange(lines);
            await db.SaveChangesAsync();
        }

        if (!await db.WorkOrders.AnyAsync(order => order.Code == "DEMO-NEW"))
        {
            var allLines = await db.Lines.OrderBy(x => x.Id).Take(3).ToListAsync();
            if (allLines.Count < 3 || allLines[0].Id != lines[0].Id)
            {
                throw new InvalidOperationException("The demo dataset requires a dedicated database.");
            }
            await SeedProductionAsync(db, allLines, today);
        }

        var password = configuration["Demo:Password"] ?? "XuongSo-Demo!2026";
        var users = services.GetRequiredService<UserManager<AppUser>>();
        var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
        var existingPermissions = await db.Permissions.Select(x => x.Code).ToListAsync();
        db.Permissions.AddRange(AdminPermissions.Except(existingPermissions)
            .Select(code => new Permission { Code = code }));
        await db.SaveChangesAsync();

        await SeedAccountAsync(db, users, roles, "admin", "Admin", null, password, AdminPermissions);
        await SeedAccountAsync(db, users, roles, "quandoc", "Quản đốc", null, password,
            ["production.read", "payroll.approve-output", "payroll.adjust-output", "inventory.read",
             "inventory.approve-overissue", "quality.read"]);
        await SeedAccountAsync(db, users, roles, "totruong1", "Tổ trưởng", lines[0].Id, password,
            ["production.read", "production.write", "quality.read"]);
        await SeedAccountAsync(db, users, roles, "thukho", "Thủ kho", null, password,
            ["production.read", "inventory.read", "inventory.issue"]);
        await SeedAccountAsync(db, users, roles, "ketoan", "Kế toán", null, password,
            ["payroll.manage-periods", "payroll.read"]);

        await transaction.CommitAsync();
    }

    private static async Task SeedAccountAsync(ProductionDbContext db, UserManager<AppUser> users,
        RoleManager<IdentityRole> roles, string username, string roleName, int? lineId, string password,
        string[] permissions)
    {
        var role = await roles.FindByNameAsync(roleName);
        if (role is null)
        {
            role = new IdentityRole(roleName);
            EnsureSuccess(await roles.CreateAsync(role));
            db.RolePermissions.AddRange(permissions.Select(code => new RolePermission
            {
                RoleId = role.Id,
                PermissionCode = code
            }));
            await db.SaveChangesAsync();
        }

        var user = await users.FindByNameAsync(username);
        if (user is null)
        {
            user = new AppUser { UserName = username, LineId = lineId, LockoutEnabled = true };
            EnsureSuccess(await users.CreateAsync(user, password));
            EnsureSuccess(await users.AddToRoleAsync(user, roleName));
        }
    }

    private static void EnsureSuccess(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(string.Join(", ", result.Errors.Select(error => error.Code)));
        }
    }

    private static async Task SeedProductionAsync(ProductionDbContext db, List<Line> lines, DateOnly today)
    {
        var shirt = new Product { Code = "TS-01", Name = "Áo thun" };
        var polo = new Product { Code = "PL-01", Name = "Áo polo" };
        db.Products.AddRange(shirt, polo);
        var workers = Enumerable.Range(1, 40).Select(number => new Worker
        {
            Code = FormattableString.Invariant($"CN{number:00}"),
            Name = $"Công nhân {number}",
            IsActive = true,
            LineId = lines[(number - 1) % lines.Count].Id
        }).ToList();
        db.Workers.AddRange(workers);
        await db.SaveChangesAsync();

        var operations = new List<Operation>();
        foreach (var (product, count) in new[] { (shirt, 15), (polo, 20) })
        {
            for (var sequence = 1; sequence <= count; sequence++)
            {
                operations.Add(new Operation
                {
                    ProductId = product.Id, Sequence = sequence, Name = sequence == 1 ? "May thân" : $"Công đoạn {sequence}",
                    SamMinutes = 0.5m + sequence * 0.1m, PieceRate = 1400 + sequence * 100
                });
            }
        }

        var orders = new[]
        {
            NewOrder("DEMO-NEW", shirt.Id, lines[0].Id, 100, today.AddDays(15), WorkOrderStatus.New),
            NewOrder("DEMO-ONTIME", shirt.Id, lines[0].Id, 200, today.AddDays(20), WorkOrderStatus.InProgress),
            NewOrder("DEMO-RISK", polo.Id, lines[1].Id, 500, today.AddDays(2), WorkOrderStatus.AtRisk),
            NewOrder("DEMO-DONE", polo.Id, lines[2].Id, 100, today.AddDays(10), WorkOrderStatus.Completed)
        };
        db.Operations.AddRange(operations);
        db.WorkOrders.AddRange(orders);
        db.PayPeriods.AddRange(
            new PayPeriod { FromDate = today.AddDays(-20), ToDate = today.AddDays(-6),
                LockedAt = AtLocalHour(today.AddDays(-5)), LockedBy = "demo" },
            new PayPeriod { FromDate = today.AddDays(-5), ToDate = today.AddDays(15) });
        await db.SaveChangesAsync();

        var bundles = orders.Select(order => new Bundle
        {
            WorkOrderId = order.Id, Number = 1, QrCode = $"{order.Code}-01", Quantity = order.Quantity
        }).ToArray();
        db.Bundles.AddRange(bundles);
        await db.SaveChangesAsync();

        var pendingDefects = new List<OutputEntry>();
        for (var orderIndex = 1; orderIndex < orders.Length; orderIndex++)
        {
            var order = orders[orderIndex];
            var active = workers.Where(person => person.LineId == order.LineId).ToArray();
            for (var day = 0; day < 10; day++)
            {
                var date = today.AddDays(day - 9);
                db.Add(new LineStaffing
                {
                    LineId = order.LineId, Hour = date.ToDateTime(new TimeOnly(9, 0)),
                    Headcount = active.Length, WorkingMinutes = day % 3 == 0 ? 45 : 60
                });
                foreach (var operation in operations.Where(step => step.ProductId == order.ProductId))
                {
                    var output = new OutputEntry
                    {
                        WorkDate = date,
                        RecordedAt = AtLocalHour(date),
                        BundleId = bundles[orderIndex].Id,
                        OperationId = operation.Id,
                        WorkerId = active[(operation.Sequence + day) % active.Length].Id,
                        GoodQuantity = orderIndex == 2 ? 3 : 10,
                        DefectQuantity = (day + operation.Sequence) % 9 == 0 ? 1 : 0,
                        Status = OutputStatus.Approved,
                        RecordedBy = "demo",
                        ApprovedPieceRate = operation.PieceRate
                    };
                    db.OutputEntries.Add(output);
                    if (output.DefectQuantity > 0)
                    {
                        pendingDefects.Add(output);
                    }
                }
            }
        }

        await db.SaveChangesAsync();
        await SeedMaterialsAndDefectsAsync(db, orders, pendingDefects);
    }

    private static WorkOrder NewOrder(string code, int productId, int lineId, int quantity,
        DateOnly dueDate, WorkOrderStatus status) =>
        new() { Code = code, ProductId = productId, LineId = lineId, Quantity = quantity, DueDate = dueDate, Status = status };

    private static DateTimeOffset AtLocalHour(DateOnly date) =>
        new(date.ToDateTime(new TimeOnly(9, 0)), TimeSpan.FromHours(7));
}
