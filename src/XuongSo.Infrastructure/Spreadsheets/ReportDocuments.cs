using System.Globalization;
using ClosedXML.Excel;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using XuongSo.Infrastructure.Payroll;
using XuongSo.Infrastructure.Reporting;

namespace XuongSo.Infrastructure.Spreadsheets;

public static class ReportDocuments
{
    public const string ExcelContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static byte[] DailyOutput(DailyOutputReport report)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Daily output");
        Header(sheet, "Line ID", "Line", "Work order", "Product", "Sequence", "Operation",
            "Good quantity", "Defect quantity", "Earned minutes");

        var row = 2;
        foreach (var output in report.Rows)
        {
            sheet.Cell(row, 1).Value = output.LineId;
            sheet.Cell(row, 2).Value = output.LineName;
            sheet.Cell(row, 3).Value = output.OrderCode;
            sheet.Cell(row, 4).Value = output.ProductCode;
            sheet.Cell(row, 5).Value = output.Sequence;
            sheet.Cell(row, 6).Value = output.OperationName;
            sheet.Cell(row, 7).Value = output.GoodQuantity;
            sheet.Cell(row, 8).Value = output.DefectQuantity;
            sheet.Cell(row, 9).Value = output.EarnedMinutes;
            row++;
        }

        sheet.Cell(row, 1).Value = "Totals";
        sheet.Cell(row, 7).Value = report.GoodQuantity;
        sheet.Cell(row, 8).Value = report.DefectQuantity;
        sheet.Cell(row, 9).Value = report.EarnedMinutes;
        sheet.Row(row).Style.Font.Bold = true;
        sheet.Column(9).Style.NumberFormat.Format = "#,##0.0000";
        sheet.Columns(1, 9).AdjustToContents();
        return Save(workbook);
    }

    public static byte[] Payroll(PayrollReport report)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Payroll");
        Header(sheet, "Worker ID", "Worker code", "Worker name", "Entries", "Good quantity", "Total (VND)");

        var row = 2;
        foreach (var worker in report.Workers)
        {
            sheet.Cell(row, 1).Value = worker.WorkerId;
            sheet.Cell(row, 2).Value = worker.WorkerCode;
            sheet.Cell(row, 3).Value = worker.WorkerName;
            sheet.Cell(row, 4).Value = worker.EntryCount;
            sheet.Cell(row, 5).Value = worker.GoodQuantity;
            sheet.Cell(row, 6).Value = worker.Total;
            row++;
        }

        sheet.Cell(row, 1).Value = "Totals";
        sheet.Cell(row, 4).Value = report.Workers.Sum(x => x.EntryCount);
        sheet.Cell(row, 5).Value = report.Workers.Sum(x => x.GoodQuantity);
        sheet.Cell(row, 6).Value = report.Total;
        sheet.Row(row).Style.Font.Bold = true;
        sheet.Column(6).Style.NumberFormat.Format = "#,##0.####";
        sheet.Columns(1, 6).AdjustToContents();
        return Save(workbook);
    }

    public static byte[] Payslip(Payslip payslip, string workerCode, string workerName, PayPeriod period) =>
        Document.Create(document =>
        {
            document.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(30);
                page.DefaultTextStyle(style => style.FontSize(10));
                page.Header().Column(header =>
                {
                    header.Item().Text("Phiếu lương khoán").FontSize(21).SemiBold();
                    header.Item().Text($"Công nhân: {workerCode} – {workerName}");
                    header.Item().Text($"Kỳ lương: {period.FromDate:dd/MM/yyyy} – {period.ToDate:dd/MM/yyyy}");
                });
                page.Content().PaddingTop(15).Column(content =>
                {
                    content.Item().Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.ConstantColumn(57);
                            columns.RelativeColumn(2);
                            columns.RelativeColumn(3);
                            columns.ConstantColumn(33);
                            columns.ConstantColumn(62);
                            columns.ConstantColumn(68);
                        });
                        table.Header(header =>
                        {
                            foreach (var label in new[] { "Ngày", "Bó", "Công đoạn", "SL đạt", "Đơn giá", "Thành tiền" })
                            {
                                header.Cell().Element(PdfCell).Text(label).SemiBold();
                            }
                        });
                        foreach (var line in payslip.Lines)
                        {
                            table.Cell().Element(PdfCell).Text(line.WorkDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
                            table.Cell().Element(PdfCell).Text(line.BundleQrCode);
                            var operation = line.Reason is null
                                ? line.OperationName
                                : $"{line.OperationName}\nĐiều chỉnh dòng {line.AdjustsEntryId}: {line.Reason}";
                            table.Cell().Element(PdfCell).Text(operation);
                            table.Cell().Element(PdfCell).AlignRight().Text(line.GoodQuantity.ToString(CultureInfo.InvariantCulture));
                            table.Cell().Element(PdfCell).AlignRight().Text(Vnd(line.PieceRate));
                            table.Cell().Element(PdfCell).AlignRight().Text(Vnd(line.Amount));
                        }
                    });
                    content.Item().PaddingTop(10).AlignRight().Text($"Tổng lương: {Vnd(payslip.Total)} VND").SemiBold();
                });
                page.Footer().AlignRight().Text(text =>
                {
                    text.CurrentPageNumber();
                    text.Span(" / ");
                    text.TotalPages();
                });
            });
        }).GeneratePdf();

    private static IContainer PdfCell(IContainer cell) =>
        cell.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4);

    private static string Vnd(decimal amount) => amount.ToString("#,##0.####", CultureInfo.GetCultureInfo("vi-VN"));

    private static void Header(IXLWorksheet sheet, params string[] labels)
    {
        for (var column = 0; column < labels.Length; column++)
        {
            sheet.Cell(1, column + 1).Value = labels[column];
        }

        var header = sheet.Range(1, 1, 1, labels.Length);
        header.Style.Font.Bold = true;
        header.Style.Fill.BackgroundColor = XLColor.LightGray;
        sheet.SheetView.FreezeRows(1);
    }

    private static byte[] Save(XLWorkbook workbook)
    {
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }
}
