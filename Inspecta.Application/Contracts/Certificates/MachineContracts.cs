using System.ComponentModel.DataAnnotations;
using Inspecta.Domain.Enums;

namespace Inspecta.Application.Contracts.Certificates;

/// <summary>Where one machine's certificate stands.</summary>
public enum MachineStatus
{
    /// <summary>Nothing saved yet.</summary>
    NotStarted,

    /// <summary>The inspector is filling it in.</summary>
    Draft,

    /// <summary>Sent to the technical manager, waiting for review.</summary>
    Submitted,

    /// <summary>The technical manager sent it back with a note; the inspector fixes it and submits again.</summary>
    Returned,

    /// <summary>Approved by the technical manager; ready for the coordinator to hand to the client.</summary>
    Approved,

    /// <summary>The coordinator handed it to the client.</summary>
    Delivered
}

/// <summary>The inspector's verdict on a machine, printed in the certificate's Conclusion/Remarks.</summary>
public enum InspectionResult
{
    Satisfactory,
    Unsatisfactory
}

public static class InspectionResults
{
    public static CertificateResult ToCertificateResult(this InspectionResult result) =>
        result == InspectionResult.Satisfactory ? CertificateResult.SafeToOperate : CertificateResult.NotSafe;

    public static InspectionResult? ToInspectionResult(this CertificateResult? result) => result switch
    {
        CertificateResult.SafeToOperate or CertificateResult.SafeWithConditions => InspectionResult.Satisfactory,
        CertificateResult.NotSafe => InspectionResult.Unsatisfactory,
        _ => null
    };

    /// <summary>The word printed on the certificate.</summary>
    public static string Label(this InspectionResult result) => result == InspectionResult.Satisfactory ? "Satisfactory" : "Unsatisfactory";
}

/// <summary>
/// One machine of an assigned job, with the state of its certificate. <c>canEdit</c> and <c>canReview</c> tell the current
/// user what they can do with it now. <c>requestItemId</c> is the <c>id</c> of the item in <c>GET /requests/{requestId}</c>.
/// For the review screen it also carries what is printed on the certificate: the machine's <c>type</c>, <c>manufacturer</c>,
/// <c>capacity</c> (SWL), <c>model</c>, the inspection standards and both examination dates, with <c>pdfUrl</c> (the certificate as it
/// will be printed) and <c>qrUrl</c> (what its QR code opens) once the certificate was saved or submitted.
/// </summary>
public sealed record MachineSummaryResponse(
    Guid RequestItemId,
    string Name,
    int Quantity,
    string? SerialNumber,
    string TemplateKey,
    MachineStatus Status,
    int ChecklistTotal,
    int ChecklistAnswered,
    string? ReviewNote,
    string? CertificateNumber,
    bool CanEdit,
    bool CanReview,
    InspectionResult? Result = null,
    string? Type = null,
    string? TemplateName = null,
    string? Manufacturer = null,
    string? Capacity = null,
    string? Model = null,
    IReadOnlyList<string>? InspectionStandards = null,
    DateOnly? ExaminationDate = null,
    DateOnly? NextExaminationDate = null,
    string? PdfUrl = null,
    string? QrUrl = null,
    bool IsGear = false,
    Guid? DivisionGroupId = null,
    int? DivisionTotal = null,
    string? Kind = null,
    DateOnly? CertificateDate = null);

public sealed record MachineProgress(int Total, int Submitted, int Approved, int Delivered);

/// <summary>
/// The machines of one job and how far their certificates are. <c>canStartInspection</c>, <c>canReview</c> (the job waits for the
/// technical manager: show reject), <c>canApprove</c> (it can be approved now: show accept) and <c>canDeliver</c> tell the current
/// user whether those buttons apply to the job now. When <c>canReview</c> is true but <c>canApprove</c> is not, <c>reviewBlockers</c>
/// says why (a machine without a submitted certificate); the job can still be sent back. <c>previewZipUrl</c> downloads every
/// certificate in one ZIP. <c>reviewHistory</c> lists the technical manager's comments each time the job was sent back, newest first.
/// <c>reportCount</c> is the number of report files of the job the caller may see (the coordinator's count starts at approval) and
/// <c>canUploadReports</c> says whether the caller can add one now.
/// </summary>
public sealed record MachineListResponse(
    Guid RequestId,
    JobStatus RequestStatus,
    string ClientName,
    string Location,
    DateTimeOffset? ScheduledAt,
    MachineProgress Progress,
    bool CanStartInspection,
    bool CanDeliver,
    IReadOnlyList<MachineSummaryResponse> Machines,
    MachineDelivery? Delivery = null,
    bool CanReview = false,
    IReadOnlyList<ReviewCommentResponse>? ReviewHistory = null,
    bool CanApprove = false,
    IReadOnlyList<string>? ReviewBlockers = null,
    string? PreviewZipUrl = null,
    Requests.RequestResponse? Request = null,
    bool CanEditCertificateDetails = false,
    int ReportCount = 0,
    bool CanUploadReports = false);

/// <summary>One comment of the technical manager: on the whole job (<c>requestItemId</c> empty) or on one machine.</summary>
public sealed record ReviewCommentResponse(DateTimeOffset At, string? By, Guid? RequestItemId, string? MachineName, string Text);

/// <summary>What happened when the certificates were handed over: whether an email went out, to whom, and a note when it did not.</summary>
public sealed record MachineDelivery(
    bool EmailSent,
    string? SentTo,
    string? Notice,
    DateTimeOffset? SentAt = null,
    IReadOnlyList<string>? Cc = null,
    string? Subject = null);

/// <summary>One certificate that goes in the email: what the coordinator sees in the list and can open before sending.</summary>
public sealed record DeliveryCertificate(
    Guid? RequestItemId,
    string ItemName,
    string CertificateNumber,
    InspectionResult? Result,
    DateOnly? ExaminationDate,
    DateOnly? NextExaminationDate,
    string FileName,
    long SizeBytes,
    string PdfUrl,
    string? VerifyUrl);

/// <summary>
/// The email that would carry the certificates to the client, ready to send. <c>to</c>, <c>cc</c>, <c>subject</c> and <c>body</c> are
/// the suggestion; the coordinator may change them and send them back to <c>POST deliver-to-client</c>. <c>canSend</c> says whether the
/// Send button works and <c>blockers</c> why not; <c>testEmailTo</c> is where the test copy goes (the signed-in user).
/// </summary>
public sealed record DeliveryPreviewResponse(
    bool EmailEnabled,
    string? To,
    string? ToName,
    string Subject,
    string Body,
    IReadOnlyList<string> Attachments,
    bool RepliesToOriginalEmail,
    string? Notice,
    IReadOnlyList<string>? Cc = null,
    string? From = null,
    bool CanSend = false,
    IReadOnlyList<string>? Blockers = null,
    bool AlreadyDelivered = false,
    string? TestEmailTo = null,
    IReadOnlyList<DeliveryCertificate>? Certificates = null,
    string? BodyHtml = null,
    IReadOnlyList<DeliveryReport>? Reports = null,
    long ReportsTotalBytes = 0,
    long MaxEmailBytes = 0,
    IReadOnlyList<string>? Warnings = null);

/// <summary>One report file of the job that goes in the email unless the coordinator unticks it (send its <c>id</c> in <c>excludedReportIds</c>).</summary>
public sealed record DeliveryReport(Guid Id, string FileName, long SizeBytes, string? MachineName);

/// <summary>The test copy of the email went to this address.</summary>
public sealed record TestEmailResponse(string SentTo, string Subject);

/// <summary>A file to download.</summary>
public sealed record DownloadFile(byte[] Content, string FileName, string ContentType);

public sealed record MachineFormHeader(
    string ClientName,
    string? ClientAddress,
    string? ClientRepresentative,
    string InspectedItem,
    IReadOnlyList<string> Standards,
    DateOnly? LastExaminationDate,
    DateOnly? NextExaminationDue,
    string? InspectorName);

/// <summary>
/// A technical field: the saved value, or the machine's own detail (or the form's own text) when nothing was saved.
/// <c>unit</c> is printed after the value.
/// </summary>
public sealed record MachineFormField(string Key, string Label, string? Value, string? Unit = null);

/// <summary>One box of "Test Type": send its <c>value</c> in <c>testTypes</c>.</summary>
public sealed record TestTypeOption(string Value, string Label);

/// <summary><c>Key</c> is <c>section.item</c>: send it back in <c>checklist</c> when saving.</summary>
public sealed record MachineFormRow(string Key, string Label, string? Value, string? Note);

public sealed record MachineFormSection(string Key, string Title, IReadOnlyList<MachineFormRow> Items);

/// <summary>
/// Everything the inspector's screen needs for one machine, in one call. <c>missing</c> lists what still stops a submit
/// (empty when <c>readyToSubmit</c>); <c>canEdit</c> and <c>canReview</c> say what the current user can do now.
/// </summary>
public sealed record MachineFormResponse(
    Guid RequestId,
    Guid RequestItemId,
    JobStatus RequestStatus,
    MachineStatus Status,
    bool CanEdit,
    bool CanReview,
    bool ReadyToSubmit,
    IReadOnlyList<string> Missing,
    string TemplateKey,
    string TemplateName,
    MachineFormHeader Header,
    IReadOnlyList<MachineFormField> Fields,
    IReadOnlyList<MachineFormSection> Checklist,
    IReadOnlyList<string> ChecklistValues,
    IReadOnlyDictionary<string, bool> Answers,
    IReadOnlyDictionary<string, string> Texts,
    IReadOnlyDictionary<string, DateOnly> Dates,
    string? ReviewNote,
    string? CertificateNumber,
    InspectionResult? Result = null,
    IReadOnlyList<string>? TestTypes = null,
    IReadOnlyList<TestTypeOption>? TestTypeOptions = null);

public sealed record ChecklistAnswerRequest
{
    /// <summary><c>yes</c>, <c>no</c> or <c>na</c>.</summary>
    [Required, MaxLength(8)]
    public string Value { get; init; } = string.Empty;

    /// <summary>Required when the value is <c>no</c>.</summary>
    [MaxLength(1000)]
    public string? Note { get; init; }
}

/// <summary>What the inspector saves for one machine. Everything is optional: save as often as needed, submit when complete.</summary>
public sealed record SaveMachineFormRequest
{
    /// <summary>Technical fields by key (from <c>fields</c> of the form).</summary>
    public IReadOnlyDictionary<string, string>? Fields { get; init; }

    /// <summary>Checklist answers by <c>section.item</c>.</summary>
    public IReadOnlyDictionary<string, ChecklistAnswerRequest>? Checklist { get; init; }

    /// <summary>
    /// Questionnaire answers: <c>firstExamination</c>, <c>installedCorrectly</c>, <c>within6Months</c>, <c>within12Months</c>,
    /// <c>examinationScheme</c>, <c>exceptionalCircumstances</c>, <c>existingDanger</c>, <c>futureDanger</c>.
    /// </summary>
    public IReadOnlyDictionary<string, bool>? Answers { get; init; }

    /// <summary>
    /// <c>testType</c>, <c>conclusion</c>, <c>defectDescription</c>, <c>repairsRequired</c>, <c>testsCarriedOut</c>, <c>note</c>,
    /// <c>clientRepresentative</c>.
    /// </summary>
    public IReadOnlyDictionary<string, string>? Texts { get; init; }

    /// <summary><c>examination</c>, <c>nextExamination</c>, <c>futureDangerBy</c>, as <c>yyyy-MM-dd</c>.</summary>
    public IReadOnlyDictionary<string, DateOnly>? Dates { get; init; }

    /// <summary><c>satisfactory</c> or <c>unsatisfactory</c>: the one word printed in Conclusion/Remarks. Required before submitting.</summary>
    public InspectionResult? Result { get; init; }

    /// <summary>
    /// The ticked boxes of "Test Type": <c>visualFunction</c>, <c>loadTest</c>, <c>ndt</c>, <c>other</c> (several may be ticked; with
    /// <c>other</c>, <c>texts.testType</c> says what). Leave out to keep what is saved; an empty list unticks every box.
    /// </summary>
    public IReadOnlyList<string>? TestTypes { get; init; }
}

/// <summary>Optional details when the technical manager approves a machine.</summary>
public sealed record ApproveMachineRequest
{
    /// <summary>The hand-drawn signature as normalised strokes (a JSON array); printed under the manager's name.</summary>
    public string? Signature { get; init; }

    /// <summary>Keep this signature for the next approvals, so it need not be drawn again.</summary>
    public bool RememberSignature { get; init; }
}

/// <summary>The technical manager's reason for sending a certificate back.</summary>
public sealed record ReturnMachineRequest
{
    [Required, MaxLength(4000)]
    public string Note { get; init; } = string.Empty;
}

/// <summary>The technical manager sends the whole job back to the inspector.</summary>
public sealed record ReturnJobRequest
{
    /// <summary>What to fix in general; shown on every machine and kept in the job's review history.</summary>
    [Required, MaxLength(4000)]
    public string Note { get; init; } = string.Empty;

    /// <summary>Optional comments on single machines (a wrong serial number, a spelling mistake...).</summary>
    public IReadOnlyList<MachineReviewComment>? Machines { get; init; }
}

/// <summary>A comment on one machine when the job is sent back.</summary>
public sealed record MachineReviewComment
{
    [Required]
    public Guid RequestItemId { get; init; }

    [Required, MaxLength(4000)]
    public string Comment { get; init; } = string.Empty;
}

/// <summary>Optional details when the coordinator hands the certificates to the client.</summary>
public sealed record DeliverCertificatesRequest
{
    /// <summary>Who received them (defaults to the client's certificates email).</summary>
    [MaxLength(320)]
    public string? SentTo { get; init; }

    /// <summary>The text of the email to the client; leave out to use the suggested text from the preview.</summary>
    [MaxLength(8000)]
    public string? Message { get; init; }

    /// <summary>Other addresses to copy (at most 10).</summary>
    public IReadOnlyList<string>? Cc { get; init; }

    /// <summary>The subject; leave out to use the suggested one (a reply in the original thread).</summary>
    [MaxLength(300)]
    public string? Subject { get; init; }

    /// <summary>Extra files to send with the certificates (at most 5, 15 MB together): the certificates stay first.</summary>
    public IReadOnlyList<Mail.EmailAttachmentUpload>? Attachments { get; init; }

    /// <summary>
    /// Report files of the job that must NOT go with the email. Leave out (or empty) to send every report of the job; an id that is not a report
    /// of this job answers 400.
    /// </summary>
    public IReadOnlyList<Guid>? ExcludedReportIds { get; init; }
}

/// <summary>Hand the certificates over without sending an email (given on paper, by chat, picked up...).</summary>
public sealed record ManualDeliveryRequest
{
    /// <summary>Who received them, if known.</summary>
    [MaxLength(320)]
    public string? DeliveredTo { get; init; }

    /// <summary>How they were handed over; kept in the job's history.</summary>
    [MaxLength(1000)]
    public string? Note { get; init; }
}
