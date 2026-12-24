using System.Data;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using XuongSo.Infrastructure.Inventory;
using XuongSo.Infrastructure.Production;

namespace XuongSo.Infrastructure.Spreadsheets;

public enum WorkbookImportKind
{
    Catalog,
    Workers,
    Bom
}

public sealed class WorkbookImporter(ProductionDbContext db)
{
    private static readonly StringComparer CodeComparer = StringComparer.OrdinalIgnoreCase;

    public async Task<WorkbookImportResult> ImportAsync(
        WorkbookImportKind kind, Stream source, CancellationToken cancellationToken)
    {
        XLWorkbook workbook;
        try
        {
            workbook = ImportWorkbook.Open(source);
        }
        catch (Exception exception) when (ImportWorkbook.IsInvalidWorkbook(exception))
        {
            return new(0, [new WorkbookImportError(1, "Workbook", "The file is not a valid XLSX workbook within the size limit.")]);
        }

        using (workbook)
        {
            var errors = new List<WorkbookImportError>();
            var input = new ImportWorkbook(workbook, errors);
            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);
            var count = kind switch
            {
                WorkbookImportKind.Catalog => await ImportCatalogAsync(input, errors, cancellationToken),
                WorkbookImportKind.Workers => await ImportWorkersAsync(input, errors, cancellationToken),
                WorkbookImportKind.Bom => await ImportBomAsync(input, errors, cancellationToken),
                _ => throw new ArgumentOutOfRangeException(nameof(kind))
            };
            if (errors.Count > 0)
            {
                return new(0, errors);
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new(count, []);
        }
    }

    private async Task<int> ImportCatalogAsync(
        ImportWorkbook input, List<WorkbookImportError> errors, CancellationToken cancellationToken)
    {
        var products = input.Read("Products", ["Code", "Name"],
            row => new ProductRow(row, row.Text(1, "Code", 60), row.Text(2, "Name", 160)));
        var operations = input.Read("Operations", ["ProductCode", "Sequence", "Name", "SamMinutes", "PieceRate"], row =>
            new OperationRow(row, row.Text(1, "ProductCode", 60), row.PositiveInteger(2, "Sequence"),
                row.Text(3, "Name", 160), row.Number(4, "SamMinutes", 0.0001m, 99999999.9999m),
                row.Number(5, "PieceRate", 0, 99999999999999.9999m)));
        if (errors.Count > 0)
        {
            return 0;
        }

        var knownCodes = (await db.Products.IgnoreQueryFilters().Select(x => x.Code).ToListAsync(cancellationToken))
            .ToHashSet(CodeComparer);
        var newProducts = new Dictionary<string, Product>(CodeComparer);
        var routes = operations.ToLookup(x => x.ProductCode, CodeComparer);
        foreach (var product in products)
        {
            if (knownCodes.Contains(product.Code) || !newProducts.TryAdd(product.Code,
                new Product { Code = product.Code, Name = product.Name }))
            {
                product.Source.Error("Product code already exists or is repeated in the workbook.");
            }

            if (!routes.Contains(product.Code))
            {
                product.Source.Error("Product requires at least one operation in this workbook.");
            }
        }

        foreach (var route in routes)
        {
            var sequences = new HashSet<int>();
            foreach (var operation in route)
            {
                if (!newProducts.ContainsKey(operation.ProductCode))
                {
                    operation.Source.Error("ProductCode must reference a product in the Products worksheet.");
                }

                if (!sequences.Add(operation.Sequence))
                {
                    operation.Source.Error("Operation sequence is repeated for this product.");
                }
            }
        }

        if (errors.Count > 0)
        {
            return 0;
        }

        db.Products.AddRange(newProducts.Values);
        await db.SaveChangesAsync(cancellationToken);
        db.Operations.AddRange(operations.Select(row => new Operation
        {
            ProductId = newProducts[row.ProductCode].Id,
            Sequence = row.Sequence,
            Name = row.Name,
            SamMinutes = row.SamMinutes,
            PieceRate = row.PieceRate
        }));

        return products.Count + operations.Count;
    }

    private async Task<int> ImportWorkersAsync(
        ImportWorkbook input, List<WorkbookImportError> errors, CancellationToken cancellationToken)
    {
        var rows = input.Read("Workers", ["Code", "Name", "LineId", "IsActive"], row => new WorkerRow(row,
            row.Text(1, "Code", 60), row.Text(2, "Name", 160), row.PositiveInteger(3, "LineId"), row.Boolean(4, "IsActive")));
        if (errors.Count > 0)
        {
            return 0;
        }

        var knownCodes = (await db.Workers.Select(x => x.Code).ToListAsync(cancellationToken)).ToHashSet(CodeComparer);
        var lines = (await db.Lines.Select(x => x.Id).ToListAsync(cancellationToken)).ToHashSet();
        foreach (var row in rows)
        {
            if (!knownCodes.Add(row.Code))
            {
                row.Source.Error("Worker code already exists or is repeated in the workbook.");
            }

            if (!lines.Contains(row.LineId))
            {
                row.Source.Error("LineId does not match a production line.");
            }
        }

        if (errors.Count == 0)
        {
            db.Workers.AddRange(rows.Select(row => new Worker
            {
                Code = row.Code, Name = row.Name, LineId = row.LineId, IsActive = row.IsActive
            }));
        }

        return rows.Count;
    }

    private async Task<int> ImportBomAsync(
        ImportWorkbook input, List<WorkbookImportError> errors, CancellationToken cancellationToken)
    {
        var rows = input.Read("BOM", ["ProductCode", "MaterialCode", "QuantityPerUnit", "WastePct"], row =>
            new BomRow(row, row.Text(1, "ProductCode", 60), row.Text(2, "MaterialCode", 60),
                row.Number(3, "QuantityPerUnit", 0.0001m, 99999999999999.9999m),
                row.Number(4, "WastePct", 0, 99999.9999m)));
        if (errors.Count > 0)
        {
            return 0;
        }

        var products = await db.Products.ToDictionaryAsync(x => x.Code, x => x.Id, CodeComparer, cancellationToken);
        var materials = await db.Set<Material>()
            .ToDictionaryAsync(x => x.Code, x => x.Id, CodeComparer, cancellationToken);
        var knownKeys = (await db.Set<BomLine>().Select(x => new { x.ProductId, x.MaterialId })
                .ToListAsync(cancellationToken))
            .Select(x => (x.ProductId, x.MaterialId)).ToHashSet();
        var records = new List<BomLine>();

        foreach (var row in rows)
        {
            if (!products.TryGetValue(row.ProductCode, out var productId))
            {
                row.Source.Error("ProductCode does not match an active product.");
            }

            if (!materials.TryGetValue(row.MaterialCode, out var materialId))
            {
                row.Source.Error("MaterialCode does not match an active material.");
            }

            if (row.Source.HasErrors)
            {
                continue;
            }

            if (!knownKeys.Add((productId, materialId)))
            {
                row.Source.Error("The product and material pair already exists or is repeated in the workbook.");
                continue;
            }

            records.Add(new BomLine
            {
                ProductId = productId, MaterialId = materialId,
                QuantityPerUnit = row.QuantityPerUnit, WastePercent = row.WastePercent
            });
        }

        if (errors.Count == 0)
        {
            db.Set<BomLine>().AddRange(records);
        }

        return rows.Count;
    }

    private sealed record ProductRow(ImportRow Source, string Code, string Name);
    private sealed record OperationRow(
        ImportRow Source, string ProductCode, int Sequence, string Name, decimal SamMinutes, decimal PieceRate);
    private sealed record WorkerRow(ImportRow Source, string Code, string Name, int LineId, bool IsActive);
    private sealed record BomRow(
        ImportRow Source, string ProductCode, string MaterialCode, decimal QuantityPerUnit, decimal WastePercent);
}
