using Inspecta.Application.Certificates;
using Inspecta.Application.Pdf.Models;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace Inspecta.Infrastructure.Pdf.Templates;

/// <summary>The first page: the sections of the form from the certificate details to the authorisation.</summary>
public sealed partial class CertificatePdfTemplate
{
    private const float LabelWidth = 112;
    private const float AnswerWidth = 150;
    // A longer answer takes the width of the page under its question instead of the narrow answer column.
    private const int LongAnswer = 90;
    // A longer text of the item table (a list of serial numbers) is printed smaller, so a gear certificate stays one page.
    private const int LongBox = 250;
    private const float AuthorisationHeight = 56;

    // The standing notes of the forms.
    private static readonly string[] GeneralNotes =
    [
        "This certificate becomes invalid if any repair or modification is carried out that affects strength or stability.",
        "The information contained herein is limited to the accessible portions of the item examined only.",
        "This certificate must be signed, stamped and carry a unique certificate number."
    ];

    private static void ComposeBody(IContainer container, CertificatePdfModel model) =>
        container.Column(column =>
        {
            ComposeCertificateDetails(column, model);
            ComposeClient(column, model);
            Bar(column, model, "DETAILS OF ITEM UNDER EXAMINATION");
            column.Item().Element(content => ComposeItemTable(content, model.ItemColumns));
            ComposeExaminationDetails(column, model);
            if (model.IsDefectReport) ComposeDefectReasons(column, model);
            else ComposeQuestionnaire(column, model);
            Bar(column, model, "REMARKS");
            Wide(column, "Remarks / Ref. Report No.", model.Questionnaire.Note);
            // The notes and the signatures stay on one page.
            column.Item().ShowEntire().Column(closing =>
            {
                ComposeGeneralNotes(closing, model);
                Bar(closing, model, "AUTHORISATION");
                closing.Item().Element(content => ComposeAuthorisation(content, model));
            });
            if (model.Checklist.Count > 0)
            {
                column.Item().PageBreak();
                column.Item().Element(content => ComposeChecklist(content, model));
            }
        });

    private static void ComposeCertificateDetails(ColumnDescriptor column, CertificatePdfModel model)
    {
        Bar(column, model, "CERTIFICATE DETAILS");
        Pairs(column, ("Certificate Number", model.CertificateNumber ?? "(on approval)"), ("Certificate Date", IssueDate(model)));
        // A defect report names no next examination: the item is not to be used.
        if (model.IsDefectReport) Wide(column, "Examination Date", Format(model.ExaminationDate));
        else Pairs(column, ("Examination Date", Format(model.ExaminationDate)), ("Next Examination Date", Format(model.NextExaminationDate)));
        column.Item().Row(row =>
        {
            Label(row.ConstantItem(LabelWidth), "Conclusion");
            row.RelativeItem().Element(ValueCell).Column(lines =>
            {
                var satisfactory = string.Equals(model.Conclusion, "Satisfactory", StringComparison.OrdinalIgnoreCase);
                lines.Item().Row(boxes =>
                {
                    TickBox(boxes.RelativeItem(), satisfactory, "Satisfactory");
                    TickBox(boxes.RelativeItem(), model.IsDefectReport, "Unsatisfactory");
                });
                // A conclusion written by hand on an older draft is neither box: it is printed as written.
                if (!satisfactory && !model.IsDefectReport) lines.Item().Text(model.Conclusion).Bold();
                if (model.IsDefectReport)
                    lines.Item().PaddingTop(3).AlignCenter().Text("NOT SAFE TO USE").Bold().Underline().FontSize(10.5f).FontColor(Red);
            });
        });
    }

    private static void ComposeClient(ColumnDescriptor column, CertificatePdfModel model)
    {
        Bar(column, model, "CLIENT DETAILS");
        Pairs(column, ("Client Name", model.ClientName), ("Client Representative", model.ClientRepresentative));
        Wide(column, "Location / Address", model.ClientAddress);
    }

    /// <summary>
    /// The columns of the machine's form, each a label and a value. A column with fewer boxes than the longest one divides the height
    /// between them when it divides evenly, as the forms do (the Description box of a gear); otherwise its rows stay empty at the end.
    /// </summary>
    private static void ComposeItemTable(IContainer container, IReadOnlyList<IReadOnlyList<CertificatePdfField>> columns) =>
        container.Table(table =>
        {
            var rows = columns.Max(boxes => boxes.Count);
            // A short second column holds the long texts (serial numbers, description): it gets the widest value box.
            var wideSecond = columns.Count == 2 && columns[1].Count * 2 <= rows;
            table.ColumnsDefinition(definition =>
            {
                for (var index = 0; index < columns.Count; index++)
                {
                    var (label, value) = columns.Count >= 3 ? (17f, 16.3f) : !wideSecond ? (21f, 29f) : index == 0 ? (17f, 21f) : (12f, 50f);
                    definition.RelativeColumn(label);
                    definition.RelativeColumn(value);
                }
            });
            for (var index = 0; index < columns.Count; index++)
            {
                var boxes = columns[index];
                var span = boxes.Count > 0 && rows % boxes.Count == 0 ? rows / boxes.Count : 1;
                var column = (uint)(index * 2 + 1);
                for (var box = 0; box < rows / span; box++)
                {
                    var field = box < boxes.Count ? boxes[box] : null;
                    var row = (uint)(box * span + 1);
                    Label(table.Cell().Row(row).Column(column).RowSpan((uint)span), field?.Label ?? string.Empty);
                    var value = table.Cell().Row(row).Column(column + 1).RowSpan((uint)span).Element(ValueCell);
                    if (field is not null) value.Text(Show(field.Printed)).FontSize(field.Printed?.Length > LongBox ? 6.8f : TextSize);
                }
            }
        });

    private static void ComposeExaminationDetails(ColumnDescriptor column, CertificatePdfModel model)
    {
        Bar(column, model, "EXAMINATION DETAILS");
        Wide(column, "Standard of Inspection", string.Join("\n", model.Standards));
        column.Item().Row(row =>
        {
            Label(row.ConstantItem(LabelWidth), "Test Type");
            row.RelativeItem().Element(ValueCell).Row(boxes =>
            {
                var ticked = model.TestType.Types;
                TickBox(boxes.RelativeItem(36), ticked.Contains(TestTypes.VisualFunction), "Visual and Function Examination");
                TickBox(boxes.RelativeItem(15), ticked.Contains(TestTypes.LoadTest), "Load Test");
                TickBox(boxes.RelativeItem(11), ticked.Contains(TestTypes.Ndt), "NDT");
                TickBox(boxes.RelativeItem(38), ticked.Contains(TestTypes.Other),
                    $"Other: {(string.IsNullOrWhiteSpace(model.TestType.Other) ? "_________" : model.TestType.Other)}");
            });
        });
    }

    private static void ComposeQuestionnaire(ColumnDescriptor column, CertificatePdfModel model)
    {
        var q = model.Questionnaire;
        Bar(column, model, "EXAMINATION QUESTIONNAIRE");
        Ask(column, "Is this the first examination after installation or assembly at a new site or location?", q.FirstExamination);
        Ask(column, "If YES, has the equipment been installed correctly?", q.InstalledCorrectly);
        Ask(column, "Was the examination carried out within an interval of 6 months?", q.Within6Months);
        Ask(column, "Was the examination carried out within an interval of 12 months?", q.Within12Months);
        Ask(column, "Was the examination carried out in accordance with an examination scheme?", q.ExaminationScheme);
        Ask(column, "Was the examination carried out after the occurrence of exceptional circumstances?", q.ExceptionalCircumstances);
        Written(column, "Identification of any part found to have a defect which is or could become a danger to people and a description of the defect",
            q.DefectDescription);
        Ask(column, "Is the above an existing or imminent danger to persons *Note-This is a reportable defect", q.ExistingDanger);
        Ask(column, "Is the above a defect which is not yet but could become a danger to people", q.FutureDanger,
            q.FutureDanger == true && q.FutureDangerBy is { } by ? $"YES By: {Format(by)}" : "YES By: N/A");
        Written(column, "Particulars of any repair, renewal or alteration required to remedy the defect identified above", q.RepairsRequired);
        Written(column, "Particulars of any tests carried out as part of the examination", q.TestsCarriedOut);
    }

    private static void ComposeDefectReasons(ColumnDescriptor column, CertificatePdfModel model)
    {
        var q = model.Questionnaire;
        Bar(column, model, "DEFECT REASONS:");
        column.Item().Background(LabelFill).MinHeight(95).Padding(6).Column(lines =>
        {
            lines.Spacing(4);
            lines.Item().Text(q.DefectDescription).FontSize(9);
            lines.Item().Text(text =>
            {
                text.Span("Repair / alteration required: ").Bold();
                text.Span(q.RepairsRequired);
            });
            lines.Item().Text(text =>
            {
                text.Span("Tests carried out: ").Bold();
                text.Span(q.TestsCarriedOut);
            });
        });
    }

    private static void ComposeGeneralNotes(ColumnDescriptor column, CertificatePdfModel model)
    {
        Bar(column, model, "GENERAL NOTES AND RECOMMENDATIONS");
        column.Item().PaddingVertical(1).PaddingHorizontal(4).Column(notes =>
        {
            foreach (var note in GeneralNotes) notes.Item().Text($"• {note}").Bold().FontSize(7.2f);
        });
    }

    private static void ComposeAuthorisation(IContainer container, CertificatePdfModel model) =>
        container.Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                for (var index = 0; index < 4; index++) columns.RelativeColumn();
            });
            var issuer = Details(model)?.IssuerName ?? BuiltInIssuer;
            foreach (var heading in new[]
                     {
                         "Name & Qualifications of Person Making this Report",
                         "Name of Person Signing / Authenticating this Report on Behalf of the Author",
                         $"For {issuer}",
                         "QR Code"
                     })
                table.Cell().Element(LabelCell).AlignCenter().Text(heading).Bold().FontSize(7.4f).AlignCenter();

            Person(table.Cell(), model.Inspector);
            // Empty until the technical manager approves.
            Person(table.Cell(), model.Reviewer);
            Person(table.Cell(), new CertificatePdfPerson(Details(model)?.SignerName ?? BuiltInSigner));
            // Filled from the first submit; once approved, scanning it opens the public check page with the PDF.
            table.Cell().Element(ValueCell).MinHeight(AuthorisationHeight).AlignCenter().AlignMiddle().Element(qr =>
            {
                if (string.IsNullOrWhiteSpace(model.QrData)) return;
                qr.Width(48).Height(48).Image(QrCodes.RenderPng(model.QrData)).FitArea();
            });
        });

    // The name, the qualifications under it, and the signature under them.
    private static void Person(IContainer container, CertificatePdfPerson? person) =>
        container.Element(ValueCell).MinHeight(AuthorisationHeight).AlignMiddle().Column(lines =>
        {
            lines.Item().AlignCenter().Text(Show(person?.Name)).AlignCenter();
            if (!string.IsNullOrWhiteSpace(person?.Qualifications))
                lines.Item().AlignCenter().Text(person.Qualifications).FontSize(6.2f).AlignCenter();
            if (person?.Signature is { } signature)
                lines.Item().PaddingTop(2).AlignCenter().Width(SignatureDrawing.Width).Height(SignatureDrawing.Height)
                    .Element(box => SignatureDrawing.Draw(box, signature));
        });

    // ---- Rows of the form ---------------------------------------------------------------------------------------

    private static void Pairs(ColumnDescriptor column, (string Label, string? Value) left, (string Label, string? Value) right) =>
        column.Item().Row(row =>
        {
            Label(row.ConstantItem(LabelWidth), left.Label);
            Value(row.RelativeItem(), left.Value);
            Label(row.ConstantItem(LabelWidth), right.Label);
            Value(row.RelativeItem(), right.Value);
        });

    private static void Wide(ColumnDescriptor column, string label, string? value) =>
        column.Item().Row(row =>
        {
            Label(row.ConstantItem(LabelWidth), label);
            Value(row.RelativeItem(), value);
        });

    /// <summary>A question answered by a YES or a NO box.</summary>
    private static void Ask(ColumnDescriptor column, string question, bool? answer, string yes = "YES") =>
        column.Item().Row(row =>
        {
            Label(row.RelativeItem(), question);
            row.ConstantItem(AnswerWidth).Element(ValueCell).Row(boxes =>
            {
                TickBox(boxes.RelativeItem(3), answer == true, yes);
                TickBox(boxes.RelativeItem(2), answer == false, "NO");
            });
        });

    /// <summary>A question answered in words: beside it when short, under it when long.</summary>
    private static void Written(ColumnDescriptor column, string question, string? answer)
    {
        if (answer?.Length > LongAnswer)
        {
            column.Item().Element(LabelCell).Text(question).Bold();
            column.Item().Element(ValueCell).Text(answer);
            return;
        }

        column.Item().Row(row =>
        {
            Label(row.RelativeItem(), question);
            row.ConstantItem(AnswerWidth).Element(ValueCell).AlignCenter().Text(Show(answer)).Bold().AlignCenter();
        });
    }
}
