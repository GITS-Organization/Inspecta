using Inspecta.Application.Pdf.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Inspecta.Infrastructure.Pdf.Templates;

/// <summary>The checklist page: one grid with two columns of sections, as in the forms.</summary>
public sealed partial class CertificatePdfTemplate
{
    private sealed record ChecklistLine(string Label, string? Value, string? Note, bool IsSection);

    private static void ComposeChecklist(IContainer container, CertificatePdfModel model)
    {
        var sections = model.Checklist;
        var split = model.ChecklistLeft is { } left && left <= sections.Count ? left : BalancedSplit(sections);
        var leftLines = Lines(sections.Take(split), "Inspected");
        var rightLines = Lines(sections.Skip(split), "INSP");
        container.Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.RelativeColumn();
                columns.ConstantColumn(46);
                columns.RelativeColumn();
                columns.ConstantColumn(46);
            });
            for (var index = 0; index < Math.Max(leftLines.Count, rightLines.Count); index++)
            {
                ChecklistCells(table, model, index < leftLines.Count ? leftLines[index] : null);
                ChecklistCells(table, model, index < rightLines.Count ? rightLines[index] : null);
            }
        });
    }

    // The sections keep their order and are split where the two columns come out closest in length.
    private static int BalancedSplit(IReadOnlyList<CertificatePdfSection> sections)
    {
        var lengths = sections.Select(section => section.Rows.Count + 1).ToArray();
        var total = lengths.Sum();
        var split = sections.Count;
        var best = int.MaxValue;
        for (int index = 1, left = 0; index <= sections.Count; index++)
        {
            left += lengths[index - 1];
            var longest = Math.Max(left, total - left);
            if (longest < best) (best, split) = (longest, index);
        }

        return split;
    }

    // A section title line, then its rows. The first title of a column carries the column's heading.
    private static List<ChecklistLine> Lines(IEnumerable<CertificatePdfSection> sections, string heading)
    {
        var lines = new List<ChecklistLine>();
        foreach (var section in sections)
        {
            lines.Add(new ChecklistLine(section.Title, lines.Count == 0 ? heading : null, null, IsSection: true));
            lines.AddRange(section.Rows.Select(row => new ChecklistLine(row.Label, row.Value, row.Note, IsSection: false)));
        }

        return lines;
    }

    private static void ChecklistCells(TableDescriptor table, CertificatePdfModel model, ChecklistLine? line)
    {
        if (line is null)
        {
            table.Cell();
            table.Cell();
            return;
        }

        if (line.IsSection)
        {
            table.Cell().Element(cell => Filled(cell, Main(model))).Text(line.Label).Bold().FontSize(7.6f).FontColor(Colors.White);
            table.Cell().Element(cell => Filled(cell, Main(model))).AlignCenter().Text(line.Value ?? string.Empty).Bold().FontSize(7.6f).FontColor(Colors.White);
            return;
        }

        table.Cell().Element(LabelCell).Text(text =>
        {
            text.Span(line.Label).FontSize(7.4f);
            if (!string.IsNullOrWhiteSpace(line.Note))
                text.Span($"  ({line.Note})").FontSize(7).Italic().FontColor(PdfTheme.Muted);
        });
        table.Cell().Element(cell => Filled(cell, line.Value == "No" ? FailedFill : ValueFill)).AlignCenter()
            .Text(line.Value ?? "—").FontSize(7.4f);
    }
}
