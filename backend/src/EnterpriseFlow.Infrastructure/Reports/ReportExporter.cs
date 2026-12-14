using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using EnterpriseFlow.Application.Reports;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace EnterpriseFlow.Infrastructure.Reports;

// One report -> three formats. All three are built from the same "sections", so they always match.
public sealed class ReportExporter : IReportExporter
{
    static ReportExporter() => QuestPDF.Settings.License = LicenseType.Community; // free under QuestPDF's community terms

    private sealed record Section(string Title, string[] Headers, List<object?[]> Rows);

    private static List<Section> Sections(ReportOverview r) =>
    [
        new("Report", ["Setting", "Value"],
        [
            ["Period", $"{Text(r.Filter.From)} to {Text(r.Filter.To)}"],
            ["Department", r.Filter.DepartmentName ?? "All"],
            ["Member", r.Filter.MemberName ?? "All"],
            ["Generated (UTC)", r.GeneratedAt]
        ]),
        new("Overview", ["Card", "Value"],
        [
            ["Active projects", r.Cards.ActiveProjects],
            ["Overdue tasks", r.Cards.OverdueTasks],
            ["Open requests", r.Cards.OpenRequests],
            ["Pending approvals", r.Cards.PendingApprovals]
        ]),
        new("Tasks completed per week", ["Week starting", "Tasks completed"],
            [.. r.Completions.Select(c => new object?[] { c.WeekStart, c.Count })]),
        new("Response time per week", ["Week starting", "Average hours", "Decisions"],
            [.. r.ResponseTimes.Select(x => new object?[] { x.WeekStart, x.AverageHours, x.Decisions })]),
        new("Workload by team", ["Team", "Open tasks", "Overdue tasks"],
            [.. r.Workload.Select(w => new object?[] { w.Team, w.OpenTasks, w.OverdueTasks })]),
        new("Upcoming deadlines", ["Due", "Task", "Project", "Assignee"],
            [.. r.Deadlines.Select(d => new object?[] { d.DueDate, d.Title, d.ProjectName, d.AssigneeName ?? "Unassigned" })])
    ];

    // ---------- CSV ----------

    public byte[] ToCsv(ReportOverview report)
    {
        var csv = new StringBuilder();
        foreach (var section in Sections(report))
        {
            csv.AppendLine(Cell(section.Title));
            csv.AppendLine(string.Join(",", section.Headers.Select(Cell)));
            foreach (var row in section.Rows)
                csv.AppendLine(string.Join(",", row.Select(value => Cell(Text(value)))));
            csv.AppendLine();
        }
        // The UTF-8 "BOM" at the start tells Excel the file is UTF-8 (so names with accents display correctly).
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(csv.ToString())];
    }

    private static string Cell(string text)
    {
        // Security: a cell starting with = + - @ would be run as a FORMULA by Excel ("CSV injection").
        // Task titles are typed by users, so we neutralize them with a leading apostrophe.
        if (text.Length > 0 && "=+-@".Contains(text[0]))
            text = "'" + text;
        return text.Contains(',') || text.Contains('"') || text.Contains('\n')
            ? $"\"{text.Replace("\"", "\"\"")}\""
            : text;
    }

    // ---------- Excel ----------

    public byte[] ToExcel(ReportOverview report)
    {
        using var workbook = new XLWorkbook();
        foreach (var section in Sections(report))
        {
            var sheet = workbook.Worksheets.Add(section.Title.Length > 31 ? section.Title[..31] : section.Title);
            for (var c = 0; c < section.Headers.Length; c++)
                sheet.Cell(1, c + 1).Value = section.Headers[c];
            sheet.Row(1).Style.Font.Bold = true;

            for (var r = 0; r < section.Rows.Count; r++)
                for (var c = 0; c < section.Rows[r].Length; c++)
                    sheet.Cell(r + 2, c + 1).Value = ExcelValue(section.Rows[r][c]); // values, never formulas

            sheet.Columns().AdjustToContents();
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static XLCellValue ExcelValue(object? value) => value switch
    {
        null => Blank.Value,
        int number => (double)number,
        double number => number,
        DateOnly day => day.ToDateTime(TimeOnly.MinValue),
        DateTime time => time,
        _ => value.ToString() ?? string.Empty
    };

    // ---------- PDF ----------

    public byte[] ToPdf(ReportOverview report) =>
        Document.Create(document =>
        {
            document.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(36);
                page.DefaultTextStyle(style => style.FontSize(10));

                page.Header().Text("EnterpriseFlow overview").FontSize(18).SemiBold();

                page.Content().PaddingVertical(12).Column(column =>
                {
                    column.Spacing(14);
                    foreach (var section in Sections(report))
                    {
                        column.Item().Text(section.Title).FontSize(12).SemiBold();
                        column.Item().Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                foreach (var _ in section.Headers) columns.RelativeColumn();
                            });
                            foreach (var header in section.Headers)
                                table.Cell().BorderBottom(1).Padding(3).Text(header).SemiBold();
                            foreach (var row in section.Rows)
                                foreach (var value in row)
                                    table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3).Text(Text(value));
                        });
                    }
                });

                page.Footer().AlignCenter().Text(text =>
                {
                    text.Span("Page ");
                    text.CurrentPageNumber();
                    text.Span(" of ");
                    text.TotalPages();
                });
            });
        }).GeneratePdf();

    // ---------- shared ----------

    private static string Text(object? value) => value switch
    {
        null => "",
        DateOnly day => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        DateTime time => time.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? ""
    };
}