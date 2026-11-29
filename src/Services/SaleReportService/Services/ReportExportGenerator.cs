using System.Globalization;
using NPOI.HSSF.UserModel;
using NPOI.SS.UserModel;
using NPOI.SS.Util;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SaleReportService.DTOs;
using SaleReportService.Models;

namespace SaleReportService.Services;

/// <summary>
/// Generates formatted CSV, PDF, and Excel (.xls) sales report files from saved SaleReport records
/// and real drug-wise breakdown details.
/// </summary>
public static class ReportExportGenerator
{
    public static byte[] GenerateCsv(
        SaleReport report,
        int totalItemsSold,
        decimal totalPurchaseCost,
        decimal profitMargin,
        IReadOnlyList<DrugSalesDetailDto> drugWiseSales,
        string? breakdownNote = null)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine(CsvRow("Pharmacy Management System - Sales Report"));
        sb.AppendLine(CsvRow("Report ID", report.SaleReportId.ToString(CultureInfo.InvariantCulture)));
        sb.AppendLine(CsvRow("Report Type", report.ReportType));
        sb.AppendLine(CsvRow("Date Range", $"{report.FromDate:yyyy-MM-dd} to {report.ToDate:yyyy-MM-dd}"));
        sb.AppendLine(CsvRow("Generated Date", $"{report.GeneratedDate:yyyy-MM-dd HH:mm:ss} UTC"));
        sb.AppendLine(CsvRow("Total Orders", report.TotalOrders.ToString(CultureInfo.InvariantCulture)));
        sb.AppendLine(CsvRow("Total Items Sold", totalItemsSold.ToString(CultureInfo.InvariantCulture)));
        sb.AppendLine(CsvRow("Total Revenue", report.TotalRevenue.ToString("F2", CultureInfo.InvariantCulture)));
        sb.AppendLine(CsvRow("Total Purchase Cost", totalPurchaseCost.ToString("F2", CultureInfo.InvariantCulture)));
        sb.AppendLine(CsvRow("Total Profit", report.Profit.ToString("F2", CultureInfo.InvariantCulture)));
        sb.AppendLine(CsvRow("Profit Margin (%)", profitMargin.ToString("F2", CultureInfo.InvariantCulture)));
        sb.AppendLine();
        sb.AppendLine(CsvRow("Drug ID", "Drug Name", "Quantity Sold", "Selling Price", "Purchase Cost/Unit", "Total Revenue", "Total Purchase Cost", "Total Profit"));

        if (drugWiseSales.Count == 0)
        {
            var note = string.IsNullOrWhiteSpace(breakdownNote)
                ? "No item-level order breakdown records found for this report period."
                : breakdownNote;
            sb.AppendLine(CsvRow(note));
        }
        else
        {
            foreach (var item in drugWiseSales)
            {
                sb.AppendLine(CsvRow(
                    item.DrugId.ToString(CultureInfo.InvariantCulture),
                    item.DrugName,
                    item.QuantitySold.ToString(CultureInfo.InvariantCulture),
                    item.SellingPrice.ToString("F2", CultureInfo.InvariantCulture),
                    item.PurchaseCostPerUnit.ToString("F2", CultureInfo.InvariantCulture),
                    item.TotalRevenue.ToString("F2", CultureInfo.InvariantCulture),
                    item.TotalPurchaseCost.ToString("F2", CultureInfo.InvariantCulture),
                    item.TotalProfit.ToString("F2", CultureInfo.InvariantCulture)));
            }
        }

        return System.Text.Encoding.UTF8.GetBytes(sb.ToString());
    }

    private static string CsvRow(params string[] values) =>
        string.Join(",", values.Select(EscapeCsv));

    private static string EscapeCsv(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
        {
            return $"\"{value.Replace("\"", "\"\"")}\"";
        }
        return value;
    }
    public static byte[] GeneratePdf(
        SaleReport report,
        int totalItemsSold,
        decimal totalPurchaseCost,
        decimal profitMargin,
        IReadOnlyList<DrugSalesDetailDto> drugWiseSales,
        string? breakdownNote = null)
    {
        QuestPDF.Settings.License = LicenseType.Community;

        var title = $"Pharmacy Management System - {report.ReportType} Sales Report";
        var dateRange = $"{report.FromDate:yyyy-MM-dd} to {report.ToDate:yyyy-MM-dd}";
        var generatedAt = $"{report.GeneratedDate:yyyy-MM-dd HH:mm:ss} UTC";

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(32);
                page.DefaultTextStyle(x => x.FontSize(10).FontColor(Colors.Grey.Darken4));

                page.Header().Column(col =>
                {
                    col.Item().Text(title).FontSize(16).Bold().FontColor(Colors.Blue.Darken3);
                    col.Item().PaddingTop(4).Text($"Report ID: #{report.SaleReportId}   |   Date Range: {dateRange}   |   Generated: {generatedAt}")
                        .FontSize(9).FontColor(Colors.Grey.Darken1);
                    col.Item().PaddingVertical(8).LineHorizontal(1).LineColor(Colors.Grey.Lighten2);
                });

                page.Content().Column(col =>
                {
                    col.Spacing(14);

                    col.Item().Text("Financial Summary").FontSize(12).Bold().FontColor(Colors.Blue.Darken2);

                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.RelativeColumn(2);
                            columns.RelativeColumn(2);
                            columns.RelativeColumn(2);
                        });

                        AddSummaryCell(table, "Total Orders", report.TotalOrders.ToString(CultureInfo.InvariantCulture));
                        AddSummaryCell(table, "Total Items Sold", totalItemsSold.ToString(CultureInfo.InvariantCulture));
                        AddSummaryCell(table, "Profit Margin", $"{profitMargin:F2}%");
                        AddSummaryCell(table, "Total Revenue", $"{report.TotalRevenue:N2}");
                        AddSummaryCell(table, "Total Purchase Cost", $"{totalPurchaseCost:N2}");
                        AddSummaryCell(table, "Total Profit", $"{report.Profit:N2}");
                    });

                    col.Item().Text("Drug-Wise Sales Breakdown").FontSize(12).Bold().FontColor(Colors.Blue.Darken2);

                    if (drugWiseSales.Count == 0)
                    {
                        var note = string.IsNullOrWhiteSpace(breakdownNote)
                            ? "No item-level order breakdown records found for this report period."
                            : breakdownNote;
                        col.Item().Border(1).BorderColor(Colors.Grey.Lighten2).Padding(10)
                            .Text(note).Italic().FontColor(Colors.Grey.Darken1);
                    }
                    else
                    {
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                columns.ConstantColumn(42);
                                columns.RelativeColumn(2.4f);
                                columns.ConstantColumn(50);
                                columns.RelativeColumn(1.1f);
                                columns.RelativeColumn(1.1f);
                                columns.RelativeColumn(1.2f);
                                columns.RelativeColumn(1.2f);
                                columns.RelativeColumn(1.2f);
                            });

                            table.Header(header =>
                            {
                                AddHeaderCell(header, "ID");
                                AddHeaderCell(header, "Drug Name");
                                AddHeaderCell(header, "Qty");
                                AddHeaderCell(header, "Sell Price");
                                AddHeaderCell(header, "Unit Cost");
                                AddHeaderCell(header, "Revenue");
                                AddHeaderCell(header, "Cost");
                                AddHeaderCell(header, "Profit");
                            });

                            foreach (var item in drugWiseSales)
                            {
                                AddDataCell(table, item.DrugId.ToString(CultureInfo.InvariantCulture));
                                AddDataCell(table, item.DrugName);
                                AddDataCell(table, item.QuantitySold.ToString(CultureInfo.InvariantCulture), alignRight: true);
                                AddDataCell(table, $"{item.SellingPrice:N2}", alignRight: true);
                                AddDataCell(table, $"{item.PurchaseCostPerUnit:N2}", alignRight: true);
                                AddDataCell(table, $"{item.TotalRevenue:N2}", alignRight: true);
                                AddDataCell(table, $"{item.TotalPurchaseCost:N2}", alignRight: true);
                                AddDataCell(table, $"{item.TotalProfit:N2}", alignRight: true);
                            }
                        });
                    }
                });

                page.Footer().AlignCenter().Text(x =>
                {
                    x.Span("Pharmacy Management System - Official Sales Report | Page ");
                    x.CurrentPageNumber();
                    x.Span(" of ");
                    x.TotalPages();
                });
            });
        }).GeneratePdf();
    }

    public static byte[] GenerateExcel(
        SaleReport report,
        int totalItemsSold,
        decimal totalPurchaseCost,
        decimal profitMargin,
        IReadOnlyList<DrugSalesDetailDto> drugWiseSales,
        string? breakdownNote = null)
    {
        using var workbook = new HSSFWorkbook();
        var sheet = workbook.CreateSheet("SalesReport");

        var titleFont = workbook.CreateFont();
        titleFont.IsBold = true;
        titleFont.FontHeightInPoints = 14;
        var titleStyle = workbook.CreateCellStyle();
        titleStyle.SetFont(titleFont);

        var boldFont = workbook.CreateFont();
        boldFont.IsBold = true;
        var headerStyle = workbook.CreateCellStyle();
        headerStyle.SetFont(boldFont);
        headerStyle.FillForegroundColor = IndexedColors.Grey25Percent.Index;
        headerStyle.FillPattern = FillPattern.SolidForeground;
        headerStyle.BorderBottom = BorderStyle.Thin;
        headerStyle.BorderTop = BorderStyle.Thin;
        headerStyle.BorderLeft = BorderStyle.Thin;
        headerStyle.BorderRight = BorderStyle.Thin;

        var labelStyle = workbook.CreateCellStyle();
        labelStyle.SetFont(boldFont);

        var dataStyle = workbook.CreateCellStyle();
        dataStyle.BorderBottom = BorderStyle.Thin;
        dataStyle.BorderTop = BorderStyle.Thin;
        dataStyle.BorderLeft = BorderStyle.Thin;
        dataStyle.BorderRight = BorderStyle.Thin;

        int rowIdx = 0;

        // Title
        var titleRow = sheet.CreateRow(rowIdx++);
        var titleCell = titleRow.CreateCell(0);
        titleCell.SetCellValue($"Pharmacy Management System - {report.ReportType} Sales Report");
        titleCell.CellStyle = titleStyle;
        sheet.AddMergedRegion(new CellRangeAddress(0, 0, 0, 7));

        rowIdx++; // blank row

        // Metadata & Summary
        AddKeyValueRow(sheet, ref rowIdx, "Report ID", report.SaleReportId.ToString(CultureInfo.InvariantCulture), labelStyle);
        AddKeyValueRow(sheet, ref rowIdx, "Report Type", report.ReportType, labelStyle);
        AddKeyValueRow(sheet, ref rowIdx, "Date Range", $"{report.FromDate:yyyy-MM-dd} to {report.ToDate:yyyy-MM-dd}", labelStyle);
        AddKeyValueRow(sheet, ref rowIdx, "Generated Date", $"{report.GeneratedDate:yyyy-MM-dd HH:mm:ss} UTC", labelStyle);
        AddKeyValueRow(sheet, ref rowIdx, "Total Orders", report.TotalOrders, labelStyle);
        AddKeyValueRow(sheet, ref rowIdx, "Total Items Sold", totalItemsSold, labelStyle);
        AddKeyValueRow(sheet, ref rowIdx, "Total Revenue", (double)report.TotalRevenue, labelStyle);
        AddKeyValueRow(sheet, ref rowIdx, "Total Purchase Cost", (double)totalPurchaseCost, labelStyle);
        AddKeyValueRow(sheet, ref rowIdx, "Total Profit", (double)report.Profit, labelStyle);
        AddKeyValueRow(sheet, ref rowIdx, "Profit Margin (%)", (double)profitMargin, labelStyle);

        rowIdx++; // blank row

        // Drug-wise breakdown section
        var sectionRow = sheet.CreateRow(rowIdx++);
        var sectionCell = sectionRow.CreateCell(0);
        sectionCell.SetCellValue("Drug-Wise Sales Breakdown");
        sectionCell.CellStyle = labelStyle;

        string[] headers =
        {
            "Drug ID", "Drug Name", "Quantity Sold", "Selling Price",
            "Purchase Cost/Unit", "Total Revenue", "Total Purchase Cost", "Total Profit"
        };

        var headerRow = sheet.CreateRow(rowIdx++);
        for (int c = 0; c < headers.Length; c++)
        {
            var cell = headerRow.CreateCell(c);
            cell.SetCellValue(headers[c]);
            cell.CellStyle = headerStyle;
        }

        if (drugWiseSales.Count == 0)
        {
            var emptyRow = sheet.CreateRow(rowIdx++);
            var noteCell = emptyRow.CreateCell(0);
            noteCell.SetCellValue(string.IsNullOrWhiteSpace(breakdownNote)
                ? "No item-level order breakdown records found for this report period."
                : breakdownNote);
        }
        else
        {
            foreach (var item in drugWiseSales)
            {
                var r = sheet.CreateRow(rowIdx++);
                SetCell(r, 0, item.DrugId, dataStyle);
                SetCell(r, 1, item.DrugName, dataStyle);
                SetCell(r, 2, item.QuantitySold, dataStyle);
                SetCell(r, 3, (double)item.SellingPrice, dataStyle);
                SetCell(r, 4, (double)item.PurchaseCostPerUnit, dataStyle);
                SetCell(r, 5, (double)item.TotalRevenue, dataStyle);
                SetCell(r, 6, (double)item.TotalPurchaseCost, dataStyle);
                SetCell(r, 7, (double)item.TotalProfit, dataStyle);
            }
        }

        int[] columnWidths = { 12, 32, 16, 16, 20, 18, 22, 16 };
        for (int c = 0; c < columnWidths.Length; c++)
        {
            sheet.SetColumnWidth(c, columnWidths[c] * 256);
        }

        using var ms = new MemoryStream();
        workbook.Write(ms);
        return ms.ToArray();
    }

    private static void AddSummaryCell(TableDescriptor table, string label, string value)
    {
        table.Cell().Border(1).BorderColor(Colors.Grey.Lighten2).Background(Colors.Grey.Lighten4).Padding(8).Column(c =>
        {
            c.Item().Text(label).FontSize(8).FontColor(Colors.Grey.Darken1);
            c.Item().PaddingTop(2).Text(value).FontSize(11).Bold();
        });
    }

    private static void AddHeaderCell(TableCellDescriptor header, string text)
    {
        header.Cell().Background(Colors.Blue.Darken3).Padding(5)
            .Text(text).FontSize(9).Bold().FontColor(Colors.White);
    }

    private static void AddDataCell(TableDescriptor table, string text, bool alignRight = false)
    {
        var cell = table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(5);
        if (alignRight)
        {
            cell.AlignRight().Text(text).FontSize(9);
        }
        else
        {
            cell.Text(text).FontSize(9);
        }
    }

    private static void AddKeyValueRow(ISheet sheet, ref int rowIdx, string key, string value, ICellStyle labelStyle)
    {
        var row = sheet.CreateRow(rowIdx++);
        var c0 = row.CreateCell(0);
        c0.SetCellValue(key);
        c0.CellStyle = labelStyle;
        row.CreateCell(1).SetCellValue(value);
    }

    private static void AddKeyValueRow(ISheet sheet, ref int rowIdx, string key, double value, ICellStyle labelStyle)
    {
        var row = sheet.CreateRow(rowIdx++);
        var c0 = row.CreateCell(0);
        c0.SetCellValue(key);
        c0.CellStyle = labelStyle;
        row.CreateCell(1).SetCellValue(value);
    }

    private static void SetCell(IRow row, int col, string val, ICellStyle style)
    {
        var cell = row.CreateCell(col);
        cell.SetCellValue(val);
        cell.CellStyle = style;
    }

    private static void SetCell(IRow row, int col, double val, ICellStyle style)
    {
        var cell = row.CreateCell(col);
        cell.SetCellValue(val);
        cell.CellStyle = style;
    }
}
