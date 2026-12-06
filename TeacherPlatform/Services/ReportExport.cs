using System.Globalization;
using ClosedXML.Excel;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace TeacherPlatform.Services;

/// <summary>Turns a ReportTable into an Excel or a PDF file (FR-53).</summary>
public static class ReportExport
{
    private static bool _fontRegistered;
    private static bool _cairoRegistered;

    // ---------------- Excel ----------------
    public static byte[] ToExcel(ReportTable table)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("التقرير");
        sheet.RightToLeft = true;

        sheet.Cell(1, 1).Value = table.Title;
        sheet.Cell(1, 1).Style.Font.Bold = true;
        sheet.Cell(1, 1).Style.Font.FontSize = 14;
        sheet.Cell(2, 1).Value = table.Subtitle;

        const int headerRow = 4;
        for (var c = 0; c < table.Headers.Count; c++)
        {
            var cell = sheet.Cell(headerRow, c + 1);
            cell.Value = table.Headers[c];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#E4EEEC");
        }

        for (var r = 0; r < table.Rows.Count; r++)
            for (var c = 0; c < table.Rows[r].Count; c++)
                SetCell(sheet.Cell(headerRow + 1 + r, c + 1), table.Rows[r][c]);

        sheet.Columns().AdjustToContents(headerRow, headerRow + table.Rows.Count);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    // Numbers and percentages go in as real numbers so the teacher can calculate with them.
    private static void SetCell(IXLCell cell, string text)
    {
        var s = text.Trim();
        if (s.EndsWith('%') && decimal.TryParse(s[..^1], NumberStyles.Number, CultureInfo.InvariantCulture, out var pct))
        {
            cell.Value = pct;
            cell.Style.NumberFormat.Format = "0.0\"%\"";
        }
        else if (s.Length > 0 && decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var number))
        {
            cell.Value = number;
        }
        else
        {
            cell.Value = text;
        }
    }

    // ---------------- PDF (Arabic, right to left) ----------------
    /// <param name="fontsFolder">Optional folder with static Arabic fonts (wwwroot/fonts: Cairo-Regular.ttf,
    /// Cairo-Bold.ttf). If it has none, the Windows fonts (Tahoma, Arial) are used.</param>
    public static byte[] ToPdf(ReportTable table, string? fontsFolder)
    {
        if (!_fontRegistered && fontsFolder != null && Directory.Exists(fontsFolder))
        {
            foreach (var file in Directory.EnumerateFiles(fontsFolder))
            {
                var name = Path.GetFileName(file);
                var isFont = name.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)
                             || name.EndsWith(".otf", StringComparison.OrdinalIgnoreCase);
                // Variable fonts (Cairo[wght].ttf, ...VariableFont...) are not supported: skip them.
                if (!isFont || name.Contains('[') || name.Contains("Variable", StringComparison.OrdinalIgnoreCase)) continue;

                using var stream = new MemoryStream(File.ReadAllBytes(file));
                FontManager.RegisterFont(stream);
                if (name.StartsWith("Cairo", StringComparison.OrdinalIgnoreCase)) _cairoRegistered = true;
            }
            _fontRegistered = true;
        }

        // New QuestPDF versions do not use the Windows fonts unless asked to, and they stop with an error
        // if ANY family in the list is missing. So: Cairo alone when its files are there, otherwise Windows fonts.
        QuestPDF.Settings.UseEnvironmentFonts = true;
        var families = _cairoRegistered ? new[] { "Cairo" } : new[] { "Tahoma", "Arial" };

        var landscape = table.Headers.Count > 6;

        return Document.Create(document =>
        {
            document.Page(page =>
            {
                page.Size(landscape ? PageSizes.A4.Landscape() : PageSizes.A4);
                page.Margin(28);
                page.ContentFromRightToLeft();
                page.DefaultTextStyle(x => x.FontFamily(families).FontSize(10));

                page.Header().Column(column =>
                {
                    column.Item().Text(table.Title).FontSize(16).Bold();
                    column.Item().Text(table.Subtitle).FontSize(10).FontColor(Colors.Grey.Darken2);
                    column.Item().PaddingBottom(8);
                });

                page.Content().Table(t =>
                {
                    t.ColumnsDefinition(columns =>
                    {
                        for (var i = 0; i < table.Headers.Count; i++)
                        {
                            if (i == 0) columns.ConstantColumn(40);
                            else if (i == 1) columns.RelativeColumn(3);
                            else columns.RelativeColumn(1.4f);
                        }
                    });

                    t.Header(header =>
                    {
                        foreach (var h in table.Headers)
                            header.Cell().Background("#E4EEEC").Padding(5).Text(h).Bold();
                    });

                    var index = 0;
                    foreach (var row in table.Rows)
                    {
                        var background = index++ % 2 == 0 ? "#FFFFFF" : "#F6F7F4";
                        foreach (var cell in row)
                            t.Cell().Background(background).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2)
                                .Padding(5).Text(cell);
                    }
                });

                page.Footer().AlignCenter().Text(x =>
                {
                    x.Span("صفحة ");
                    x.CurrentPageNumber();
                    x.Span(" من ");
                    x.TotalPages();
                });
            });
        }).GeneratePdf();
    }
}
