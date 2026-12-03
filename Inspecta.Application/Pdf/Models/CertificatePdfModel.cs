using Inspecta.Application.Certificates;

namespace Inspecta.Application.Pdf.Models;

/// <summary>
/// Everything printed on one machine's Report of Thorough Examination. <c>ItemColumns</c> is the "Details of item under examination"
/// table of the machine's form. <c>Conclusion</c> is the verdict, one word: Satisfactory or Unsatisfactory (the latter prints the
/// defect report). <c>Reviewer</c> is given only once the technical manager approved. <c>QrData</c> is what the QR code opens; it is
/// given when the inspector first submits, so the preview carries it, and empty before. <c>Company</c> is the identity of the team's
/// company; empty means the built-in one. <c>ManagerEmail</c> and <c>CoordinatorEmail</c> are the job's contacts.
/// <c>ChecklistLeft</c> is how many checklist sections the form prints in the left column; empty balances the two.
/// </summary>
public sealed record CertificatePdfModel(
    string? CertificateNumber,
    DateTimeOffset? CertificateDate,
    bool IsDraft,
    string ClientName,
    string ClientAddress,
    string? ClientRepresentative,
    DateOnly? ExaminationDate,
    DateOnly? NextExaminationDate,
    string ItemName,
    IReadOnlyList<string> Standards,
    TestTypeSelection TestType,
    string Conclusion,
    IReadOnlyList<IReadOnlyList<CertificatePdfField>> ItemColumns,
    CertificatePdfQuestionnaire Questionnaire,
    IReadOnlyList<CertificatePdfSection> Checklist,
    CertificatePdfPerson Inspector,
    CertificatePdfPerson? Reviewer,
    string? QrData = null,
    CompanyBranding? Company = null,
    string? ManagerEmail = null,
    string? CoordinatorEmail = null,
    int? ChecklistLeft = null)
{
    /// <summary>An unsatisfactory examination is printed as the "Defect Report".</summary>
    public bool IsDefectReport => Conclusion.StartsWith("Unsat", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The emails of the technical manager and the coordinator of the job (once when they are the same). Empty when neither is known.
    /// </summary>
    public IReadOnlyList<string> ContactEmails() =>
        new[] { ManagerEmail, CoordinatorEmail }
            .Where(email => !string.IsNullOrWhiteSpace(email))
            .Select(email => email!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
}

/// <summary>A box of the item table: its label, its value and the unit the form prints in it.</summary>
public sealed record CertificatePdfField(string Label, string? Value, string? Unit = null)
{
    /// <summary>
    /// What the box shows. The unit follows a value that ends in a figure and stands alone in an empty box, as on the paper form; a
    /// value that already says its unit, or says something else, is left as written. Null when there is nothing to show.
    /// </summary>
    public string? Printed
    {
        get
        {
            var value = Value?.Trim();
            if (string.IsNullOrEmpty(value)) return Unit;
            return Unit is not null && char.IsDigit(value[^1]) ? $"{value} {Unit}" : value;
        }
    }
}

/// <summary>A signature as drawn strokes (normalised x,y numbers) or as a picture.</summary>
public sealed record CertificatePdfSignature(string? StrokesJson, byte[]? Image);

/// <summary>Someone named in the authorisation boxes. Without a signature only the name is printed.</summary>
public sealed record CertificatePdfPerson(string? Name, string? Qualifications = null, CertificatePdfSignature? Signature = null);

public sealed record CertificatePdfQuestionnaire(
    bool? FirstExamination,
    bool? InstalledCorrectly,
    bool? Within6Months,
    bool? Within12Months,
    bool? ExaminationScheme,
    bool? ExceptionalCircumstances,
    string DefectDescription,
    bool? ExistingDanger,
    bool? FutureDanger,
    DateOnly? FutureDangerBy,
    string RepairsRequired,
    string TestsCarriedOut,
    string? Note);

/// <summary><c>Value</c> is <c>Yes</c>, <c>No</c>, <c>N/A</c> or empty.</summary>
public sealed record CertificatePdfRow(string Label, string? Value, string? Note);

public sealed record CertificatePdfSection(string Title, IReadOnlyList<CertificatePdfRow> Rows);
