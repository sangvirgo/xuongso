using System.Globalization;
using System.IO.Compression;
using System.Xml;
using ClosedXML.Excel;
using DocumentFormat.OpenXml.Packaging;

namespace XuongSo.Infrastructure.Spreadsheets;

public sealed record WorkbookImportError(int Row, string Worksheet, string Message);

public sealed record WorkbookImportResult(int ImportedRows, IReadOnlyList<WorkbookImportError> Errors);

internal sealed class ImportWorkbook(XLWorkbook workbook, List<WorkbookImportError> errors)
{
    private const int MaximumRows = 10_000;
    private const long MaximumExpandedSize = 40 * 1024 * 1024;

    public static XLWorkbook Open(Stream source)
    {
        using (var archive = new ZipArchive(source, ZipArchiveMode.Read, leaveOpen: true))
        {
            if (archive.Entries.Count > 2_000 || archive.Entries.Any(entry => entry.Length > MaximumExpandedSize) ||
                archive.Entries.Sum(entry => entry.Length) > MaximumExpandedSize)
            {
                throw new InvalidDataException("Workbook expansion exceeds the import limit.");
            }
        }

        source.Position = 0;
        return new XLWorkbook(source);
    }

    public static bool IsInvalidWorkbook(Exception exception) => exception is
        InvalidDataException or IOException or OpenXmlPackageException or XmlException or FormatException
        or ArgumentException or InvalidOperationException or NotSupportedException;

    public List<T> Read<T>(string worksheet, string[] headers, Func<ImportRow, T> read)
    {
        var sheet = workbook.Worksheets.FirstOrDefault(x =>
            x.Name.Equals(worksheet, StringComparison.OrdinalIgnoreCase));
        if (sheet is null)
        {
            errors.Add(new WorkbookImportError(1, worksheet, "Thiếu trang tính bắt buộc."));
            return [];
        }

        var header = new ImportRow(sheet, 1, errors);
        for (var index = 0; index < headers.Length; index++)
        {
            var expected = headers[index];
            if (!sheet.Cell(1, index + 1).HasFormula &&
                sheet.Cell(1, index + 1).GetString().Trim().Equals(expected, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            header.Error($"Cột {index + 1} phải có tên {expected}.");
        }

        if (header.HasErrors)
        {
            return [];
        }

        var end = sheet.LastRowUsed()?.RowNumber() ?? 1;
        if (end > MaximumRows + 1)
        {
            header.Error($"Chỉ được nhập tối đa {MaximumRows} dòng dữ liệu.");
            return [];
        }

        var rows = new List<T>();
        for (var number = 2; number <= end; number++)
        {
            if (Enumerable.Range(1, headers.Length).All(column => sheet.Cell(number, column).IsEmpty()))
            {
                continue;
            }

            var row = new ImportRow(sheet, number, errors);
            var value = read(row);
            if (!row.HasErrors)
            {
                rows.Add(value);
            }
        }

        if (rows.Count == 0 && !errors.Any(x => x.Worksheet == sheet.Name))
        {
            errors.Add(new WorkbookImportError(2, sheet.Name, "Cần ít nhất một dòng dữ liệu."));
        }

        return rows;
    }
}

internal sealed class ImportRow(IXLWorksheet sheet, int number, List<WorkbookImportError> errors)
{
    public bool HasErrors { get; private set; }

    public void Error(string message)
    {
        HasErrors = true;
        errors.Add(new WorkbookImportError(number, sheet.Name, message));
    }

    public string Text(int column, string field, int limit)
    {
        var cell = sheet.Cell(number, column);
        var value = cell.HasFormula || cell.DataType == XLDataType.Error ? string.Empty : cell.GetString().Trim();
        if (value.Length == 0 || value.Length > limit)
        {
            Error($"{field} phải là giá trị nhập trực tiếp, dài từ 1 đến {limit} ký tự.");
        }

        return value;
    }

    public int PositiveInteger(int column, string field) =>
        (int)Number(column, field, 1, int.MaxValue, 0);

    public decimal Number(int column, string field, decimal minimum, decimal maximum, int scale = 4)
    {
        var cell = sheet.Cell(number, column);
        decimal value = 0;
        var valid = !cell.HasFormula && (cell.DataType == XLDataType.Number
            ? cell.TryGetValue(out value)
            : decimal.TryParse(cell.GetString(), NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite |
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value));
        if (valid && value >= minimum && value <= maximum && decimal.Round(value, scale) == value)
        {
            return value;
        }

        var kind = scale == 0 ? "số nguyên" : "số";
        var precision = scale == 0 ? string.Empty : $", tối đa {scale} chữ số thập phân";
        Error($"{field} phải là {kind} từ {Display(minimum)} đến {Display(maximum)}{precision}.");
        return minimum;
    }

    public bool Boolean(int column, string field)
    {
        var cell = sheet.Cell(number, column);
        if (!cell.HasFormula)
        {
            if (cell.DataType == XLDataType.Boolean)
            {
                return cell.GetBoolean();
            }

            if (bool.TryParse(cell.GetString().Trim(), out var value))
            {
                return value;
            }
        }

        Error($"{field} phải là TRUE hoặc FALSE.");
        return false;
    }

    private static string Display(decimal value) =>
        value.ToString("#,##0.####", CultureInfo.GetCultureInfo("vi-VN"));
}
