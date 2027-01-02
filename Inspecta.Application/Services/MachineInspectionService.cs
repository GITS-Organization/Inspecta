using System.Text;
using Inspecta.Application.Certificates;
using Inspecta.Application.Contracts.Certificates;
using Inspecta.Application.Exceptions;
using Inspecta.Application.Interfaces;
using Inspecta.Application.Pdf;
using Inspecta.Application.Pdf.Models;
using Inspecta.Domain.Entities;
using Inspecta.Domain.Enums;

namespace Inspecta.Application.Services;

public sealed class MachineInspectionService(
    ICertificateRepository certificateRepository,
    IRequestRepository requestRepository,
    IUserRepository userRepository,
    IEquipmentRepository equipmentRepository,
    IClientRepository clientRepository,
    IPdfGenerator pdfGenerator,
    ICertificateFileRepository certificateFiles,
    CertificateOptions? options = null,
    CertificateDeliveryService? deliveryService = null,
    IQrCodeRenderer? qrCodes = null,
    ITransactionRunner? transactions = null,
    ICompanyBrandingProvider? companyBranding = null,
    IJobReportRepository? jobReports = null,
    JobReportOptions? reportOptions = null,
    ICompanyVerificationDomainRepository? verificationDomains = null,
    ISignatureImageRepository? signatureImages = null,
    IQuoteRepository? quotes = null) : IMachineInspectionService
{
    private const int MaxTextLength = 4000;

    // ---- Inspector: start and fill in ---------------------------------------------------------------------------

    public async Task<MachineListResponse> StartInspectionAsync(
        Guid requestId, Guid actorId, string role, CancellationToken cancellationToken = default)
    {
        var request = await LoadAsync(requestId, actorId, role, tracking: true, cancellationToken);
        if (!CanEdit(request, actorId, role))
            throw new AuthException("forbidden", "Only the assigned inspector can start this inspection.", 403);

        if (request.Status is JobStatus.Assigned)
            request.TransitionTo(JobStatus.TaskAccepted, actorId);
        if (request.Status is JobStatus.TaskAccepted)
            request.TransitionTo(JobStatus.InProgress, actorId);
        else if (request.Status is not (JobStatus.InProgress or JobStatus.CertificateReturned))
            throw new InvalidOperationException("The inspection can only start once the job is assigned.");

        await requestRepository.SaveAsync(request, cancellationToken);
        return await BuildListAsync(request, actorId, role, cancellationToken);
    }

    public async Task<MachineListResponse> ListMachinesAsync(
        Guid requestId, Guid actorId, string role, CancellationToken cancellationToken = default)
    {
        var request = await LoadAsync(requestId, actorId, role, tracking: false, cancellationToken);
        return await BuildListAsync(request, actorId, role, cancellationToken);
    }

    public async Task<MachineFormResponse> GetFormAsync(
        Guid requestId, Guid requestItemId, Guid actorId, string role, CancellationToken cancellationToken = default)
    {
        var request = await LoadAsync(requestId, actorId, role, tracking: false, cancellationToken);
        var item = FindItem(request, requestItemId);
        var certificate = request.Certificates.SingleOrDefault(value => value.RequestItemId == requestItemId);
        EnsureTemplateCertificate(certificate);
        return await BuildFormAsync(request, item, certificate, actorId, role, cancellationToken);
    }

    public async Task<MachineFormResponse> SaveFormAsync(
        Guid requestId, Guid requestItemId, Guid actorId, string role, SaveMachineFormRequest form,
        CancellationToken cancellationToken = default)
    {
        var request = await LoadAsync(requestId, actorId, role, tracking: false, cancellationToken);
        if (!CanEdit(request, actorId, role))
            throw new AuthException("forbidden", "Only the assigned inspector can edit this certificate.", 403);
        if (request.Status is not (JobStatus.InProgress or JobStatus.CertificateReturned))
            throw new AuthException("inspection_not_started", "Start the inspection before filling the certificates.", 409);

        var item = FindItem(request, requestItemId);
        var (match, equipment) = await ResolveAsync(item, cancellationToken);
        var template = match.Template;

        var certificate = await certificateRepository.GetByRequestItemIdAsync(requestId, requestItemId, tracking: true, cancellationToken);
        EnsureTemplateCertificate(certificate);
        var isNew = certificate is null;
        certificate ??= InspectionCertificate.CreateForTemplate(
            requestId, request.InspectorId ?? actorId, requestItemId, item.EquipmentId, template.Key, template.Version);
        if (role == "inspector" && certificate.InspectorId != actorId)
            throw new AuthException("forbidden", "This certificate belongs to another inspector.", 403);
        if (StatusOf(isNew ? null : certificate) is MachineStatus.Submitted or MachineStatus.Approved or MachineStatus.Delivered)
            throw new AuthException("certificate_locked", "A submitted certificate cannot be edited; wait for the review or for it to be returned.", 409);
        certificate.UseTemplate(template.Key, template.Version);

        var technical = Merge(certificate.Technical, ReadFields(form.Fields, template));
        var checklist = Merge(certificate.Checklist, ReadChecklist(form.Checklist, template));
        var texts = Merge(certificate.TextsOf(), ReadTexts(form.Texts));
        if (form.TestTypes is { } ticked) texts[TestTypes.TextKey] = TestTypes.Join(ticked);
        if (match.Item?.Gear == true)
        {
            // The description is counted as it will be printed, also when the form fills it in by itself.
            var description = template.Fields.FirstOrDefault(field => field.Key == "description") is { } box
                ? ValueOf(box, technical, item, equipment, match)
                : null;
            EnsureGearFitsOnePage(technical.GetValueOrDefault("serialNumber") ?? item.SerialNumber, description, texts);
        }
        var dates = Merge(certificate.DatesOf(), ReadDates(form.Dates));
        var answers = Merge(MachineFormRules.WithDefaults(certificate.AnswersOf()), ReadAnswers(form.Answers));
        if (answers.TryGetValue("within6Months", out var six) && !(form.Answers?.ContainsKey("within12Months") ?? false))
            answers["within12Months"] = !six;
        if (answers.TryGetValue("within12Months", out var twelve) && !(form.Answers?.ContainsKey("within6Months") ?? false))
            answers["within6Months"] = !twelve;
        if (answers.TryGetValue("within6Months", out var a6) && answers.TryGetValue("within12Months", out var a12) && a6 == a12)
            throw new ArgumentException("Within 6 months and within 12 months must be opposite answers.");
        // "First examination" and "installed correctly" are always opposite answers, like the two intervals above.
        var touchedFirst = form.Answers?.ContainsKey("firstExamination") ?? false;
        var touchedInstalled = form.Answers?.ContainsKey("installedCorrectly") ?? false;
        if (touchedFirst && !touchedInstalled) answers["installedCorrectly"] = !answers["firstExamination"];
        if (touchedInstalled && !touchedFirst) answers["firstExamination"] = !answers["installedCorrectly"];
        if ((touchedFirst || touchedInstalled) && answers["firstExamination"] == answers["installedCorrectly"])
            throw new ArgumentException("First examination and installed correctly must be opposite answers.");
        if (!answers.GetValueOrDefault("futureDanger")) dates.Remove("futureDangerBy");

        certificate.SaveForm(technical, checklist, texts, dates, answers);
        if (form.Result is { } result) certificate.SetFinalResult(result.ToCertificateResult());
        if (isNew) await certificateRepository.AddAsync(certificate, cancellationToken);
        else await certificateRepository.SaveAsync(cancellationToken);

        return await BuildFormAsync(request, item, certificate, actorId, role, cancellationToken, equipment);
    }

    public async Task<MachineListResponse> SplitAsync(
        Guid requestId, Guid requestItemId, Guid actorId, string role, SplitMachineRequest split,
        CancellationToken cancellationToken = default)
    {
        var request = await LoadAsync(requestId, actorId, role, tracking: true, cancellationToken);
        if (!CanEdit(request, actorId, role))
            throw new AuthException("forbidden", "Only the assigned inspector can divide a machine.", 403);
        if (request.Status is not (JobStatus.InProgress or JobStatus.CertificateReturned))
            throw new AuthException("inspection_not_started", "Start the inspection before dividing a machine.", 409);

        var item = FindItem(request, requestItemId);
        var (match, _) = await ResolveAsync(item, cancellationToken);
        if (match.Template.Fields.All(field => field.Key != "serialNumber"))
            throw new AuthException("not_divisible", "This kind of machine has no serial number list to divide.", 409);
        if (await certificateRepository.GetByRequestItemIdAsync(requestId, requestItemId, tracking: false, cancellationToken) is not null)
            throw new AuthException("machine_already_started", "This machine's certificate was already started; divide it before filling it in.", 409);

        var serials = ReadSerialNumbers(split.SerialNumbers);
        var longest = serials.Max(value => value.Length);
        var fewest = (int)Math.Ceiling(serials.Count / (double)SerialNumbers.PerCertificate(longest));
        var certificates = Math.Min(split.Certificates ?? fewest, serials.Count);
        var shares = SerialNumbers.Divide(serials, certificates);
        if (shares.Any(share => SerialNumbers.Join(share).Length > SerialNumbers.MaxCharacters))
            throw new ArgumentException(
                $"{serials.Count} serial numbers do not fit on {certificates} certificate(s) ({SerialNumbers.MaxCharacters} characters at most on each). Use at least {fewest}.");

        var added = request.SplitItem(requestItemId, shares, SerialNumbers.Separator, actorId);
        await requestRepository.SaveRevisionAsync(request, new RequestItemChanges(added, []), cancellationToken);
        return await BuildListAsync(request, actorId, role, cancellationToken);
    }

    private static List<string> ReadSerialNumbers(IReadOnlyList<string>? values)
    {
        var serials = (values ?? []).Select(value => value?.Trim() ?? string.Empty).Where(value => value.Length > 0).ToList();
        if (serials.Count == 0) throw new ArgumentException("Give at least one serial number.");
        if (serials.Count > SerialNumbers.MaxCount) throw new ArgumentException($"At most {SerialNumbers.MaxCount} serial numbers can be divided at once.");
        if (serials.FirstOrDefault(value => value.Length > SerialNumbers.MaxLength) is { } tooLong)
            throw new ArgumentException($"The serial number '{tooLong[..20]}...' is longer than {SerialNumbers.MaxLength} characters.");
        if (serials.Any(value => value.Contains(',')))
            throw new ArgumentException("A serial number cannot contain a comma; send one serial number per entry.");
        var repeated = serials.GroupBy(value => value, StringComparer.OrdinalIgnoreCase).Where(group => group.Count() > 1).Select(group => group.Key).Take(5).ToList();
        if (repeated.Count > 0) throw new ArgumentException($"These serial numbers are repeated: {string.Join(", ", repeated)}.");
        return serials;
    }

    public async Task<MachineFormResponse> SubmitAsync(
        Guid requestId, Guid requestItemId, Guid actorId, string role, CancellationToken cancellationToken = default)
    {
        var request = await LoadAsync(requestId, actorId, role, tracking: true, cancellationToken);
        if (!CanEdit(request, actorId, role))
            throw new AuthException("forbidden", "Only the assigned inspector can submit this certificate.", 403);
        if (request.Status is not (JobStatus.InProgress or JobStatus.CertificateReturned))
            throw new AuthException("inspection_not_started", "Start the inspection before submitting.", 409);

        var item = FindItem(request, requestItemId);
        var certificate = await certificateRepository.GetByRequestItemIdAsync(requestId, requestItemId, tracking: true, cancellationToken)
            ?? throw new AuthException("nothing_to_submit", "Fill the certificate before submitting it.", 409);
        EnsureTemplateCertificate(certificate);
        var (match, equipment) = await ResolveAsync(item, cancellationToken);
        var template = TemplateOf(certificate, match);

        var texts = certificate.TextsOf();
        var problems = MachineFormRules.Problems(template, certificate.Checklist, texts, certificate.DatesOf(), MachineFormRules.WithDefaults(certificate.AnswersOf()), certificate.FinalResult);
        if (problems.Count > 0)
            throw new AuthException("certificate_incomplete", $"Complete the certificate first. Missing: {string.Join("; ", problems)}.", 409) { Problems = problems };

        await ApplySubmitAsync(request, certificate, texts, match, equipment, cancellationToken);
        MoveToReviewWhenEveryMachineIsSubmitted(request, actorId);
        await requestRepository.SaveAsync(request, cancellationToken);
        return await BuildFormAsync(request, item, certificate, actorId, role, cancellationToken, equipment);
    }

    /// <summary>
    /// Submits every certificate of the job in one go, all or nothing: when any machine has no saved certificate or an incomplete one, nothing
    /// is submitted and the answer lists what is missing on each machine. Certificates already submitted are left alone.
    /// </summary>
    public async Task<MachineListResponse> SubmitAllAsync(
        Guid requestId, Guid actorId, string role, CancellationToken cancellationToken = default)
    {
        var request = await LoadAsync(requestId, actorId, role, tracking: true, cancellationToken);
        if (!CanEdit(request, actorId, role))
            throw new AuthException("forbidden", "Only the assigned inspector can submit the certificates.", 403);
        if (request.Status is not (JobStatus.InProgress or JobStatus.CertificateReturned))
            throw new AuthException("inspection_not_started", "Start the inspection before submitting.", 409);

        var ready = new List<(InspectionCertificate Certificate, TemplateMatch Match, Item? Equipment)>();
        var problems = new List<string>();
        foreach (var item in request.Items)
        {
            var certificate = request.Certificates.SingleOrDefault(value => value.RequestItemId == item.Id); // already loaded with the job: no query per machine
            if (StatusOf(certificate) is MachineStatus.Submitted or MachineStatus.Approved or MachineStatus.Delivered) continue;

            var label = item.SerialNumber is { Length: > 0 } serials && item.Quantity > 1
                ? $"{item.Name} ({(serials.Length > 24 ? serials[..24] + "..." : serials)})"
                : item.Name;
            if (certificate is null)
            {
                problems.Add($"{label}: the certificate is not filled in");
                continue;
            }

            EnsureTemplateCertificate(certificate);
            var (match, equipment) = await ResolveAsync(item, cancellationToken);
            var missing = MachineFormRules.Problems(
                TemplateOf(certificate, match), certificate.Checklist, certificate.TextsOf(), certificate.DatesOf(),
                MachineFormRules.WithDefaults(certificate.AnswersOf()), certificate.FinalResult);
            if (missing.Count > 0) problems.Add($"{label}: {string.Join("; ", missing)}");
            else ready.Add((certificate, match, equipment));
        }

        if (problems.Count > 0)
            throw new AuthException(
                "certificate_incomplete", $"{problems.Count} certificate(s) are not ready, so nothing was submitted. Complete them first.", 409)
            { Problems = problems };
        if (ready.Count == 0)
            throw new AuthException("nothing_to_submit", "Every certificate of this job was already submitted.", 409);

        foreach (var (certificate, match, equipment) in ready)
            await ApplySubmitAsync(request, certificate, certificate.TextsOf(), match, equipment, cancellationToken);
        MoveToReviewWhenEveryMachineIsSubmitted(request, actorId);
        await requestRepository.SaveAsync(request, cancellationToken);
        return await BuildListAsync(request, actorId, role, cancellationToken);
    }

    // What submitting one certificate does: the standard text, the inspector's name and qualifications, and the QR (made on the first submit
    // and kept, so the technical manager previews the certificate with it).
    private async Task ApplySubmitAsync(
        InspectionRequest request, InspectionCertificate certificate, IReadOnlyDictionary<string, string> texts, TemplateMatch match, Item? equipment,
        CancellationToken cancellationToken)
    {
        // The certificate goes to review on the form it was checked against.
        var template = TemplateOf(certificate, match);
        certificate.UseTemplate(template.Key, template.Version);
        var finalTexts = MachineFormRules.WithDefaults(texts);
        // Fixed on every submit: a certificate sent back takes the standard its machine has now.
        finalTexts["standardOfInspection"] = string.Join("\n", StandardsOf(match, equipment));
        certificate.SaveForm(certificate.Technical, certificate.Checklist, finalTexts, certificate.DatesOf(), MachineFormRules.WithDefaults(certificate.AnswersOf()));

        var inspector = await userRepository.GetByIdAsync(certificate.InspectorId, cancellationToken);
        var preparedBy = inspector?.FullName ?? "Inspector";
        var qualifications = inspector is null ? null : string.Join(", ", inspector.Qualifications.Select(value => value.Name));
        certificate.SubmitForm(preparedBy, qualifications, inspector?.CertificateSignature);
        if (certificate.VerificationCode is null)
        {
            var reserved = NewVerificationCode();
            certificate.ReserveVerification(reserved, await VerifyUrlAsync(request.ManagerId, reserved, cancellationToken));
        }
    }

    private static void MoveToReviewWhenEveryMachineIsSubmitted(InspectionRequest request, Guid actorId)
    {
        if (request.Items.Count > 0 && request.Items.All(value => request.Certificates.Any(existing =>
                existing.RequestItemId == value.Id &&
                (existing.IsApproved || existing is { SubmittedAt: not null, ReviewedAt: null }))))
        {
            if (request.Status == JobStatus.CertificateReturned)
                request.TransitionTo(JobStatus.InProgress, actorId);
            if (request.Status == JobStatus.InProgress)
                request.TransitionTo(JobStatus.CertificateSubmitted, actorId);
        }
    }

    // ---- Technical manager: review ------------------------------------------------------------------------------

    public async Task<MachineFormResponse> ApproveAsync(
        Guid requestId, Guid requestItemId, Guid actorId, string role, ApproveMachineRequest? approval = null,
        CancellationToken cancellationToken = default)
    {
        EnsureReviewer(role);
        var request = await LoadAsync(requestId, actorId, role, tracking: true, cancellationToken);
        EnsureIsTheReviewerOf(request, actorId, role);
        EnsureUnderReview(request);
        var item = FindItem(request, requestItemId);
        var certificate = await certificateRepository.GetByRequestItemIdAsync(requestId, requestItemId, tracking: true, cancellationToken)
            ?? throw new KeyNotFoundException("Certificate was not found.");
        EnsureTemplateCertificate(certificate);
        if (certificate.SubmittedAt is null || certificate.ReviewedAt is not null)
            throw new AuthException("not_submitted", "Only a submitted certificate can be approved.", 409);
        certificate.UseEquipment(item.EquipmentId);

        var reviewer = await userRepository.GetByIdAsync(actorId, cancellationToken);
        var inspector = await userRepository.GetByIdAsync(certificate.InspectorId, cancellationToken);
        certificate.CompleteInspectorSignature(inspector?.CertificateSignature);
        // A signature drawn now wins over the one in the manager's profile (which may be a picture).
        var drawn = string.IsNullOrWhiteSpace(approval?.Signature) ? null : approval.Signature;
        var signature = drawn is not null ? new HandSignature(drawn, null) : reviewer?.CertificateSignature;
        var number = await certificateFiles.NextCertificateNumberAsync(request.ManagerId ?? Guid.Empty, DateTimeOffset.UtcNow.Year, cancellationToken);
        for (var skipped = 0; skipped < 50 && await certificateFiles.NumberTakenAsync(request.ManagerId ?? Guid.Empty, number, certificate.Id, cancellationToken); skipped++)
            number = await certificateFiles.NextCertificateNumberAsync(request.ManagerId ?? Guid.Empty, DateTimeOffset.UtcNow.Year, cancellationToken);
        // The code and QR were reserved on submit and are kept; older submissions get them now.
        var code = certificate.VerificationCode ?? NewVerificationCode();
        certificate.ApproveForm(
            actorId, reviewer?.FullName ?? string.Empty, number, code, certificate.QrData ?? await VerifyUrlAsync(request.ManagerId, code, cancellationToken),
            signature?.StrokesJson, signature?.ImageHash);
        if (approval is { RememberSignature: true } && drawn is not null)
            reviewer?.SetSignature(drawn);

        if (certificate.EquipmentId is Guid equipmentId &&
            certificate.DatesOf() is { } dates &&
            dates.TryGetValue("examination", out var examination) && dates.TryGetValue("nextExamination", out var next))
        {
            // The registered machine remembers when it was last inspected and when it is due again.
            var registered = await equipmentRepository.GetByIdAsync(equipmentId, tracking: true, cancellationToken);
            if (registered is { IsArchived: false } && next > examination)
            {
                try
                {
                    if (certificate.FinalResult is { } verdict)
                        registered.RecordInspection(DateOnly.FromDateTime(examination.UtcDateTime), DateOnly.FromDateTime(next.UtcDateTime), verdict);
                    else registered.RecordInspection(examination, next);
                }
                catch (InvalidOperationException) { /* a retired machine keeps its old dates */ }
            }
        }

        if (request.Items.Count > 0 && request.Items.All(value =>
                request.Certificates.Any(existing => existing.RequestItemId == value.Id && existing.IsApproved)))
            request.TransitionTo(JobStatus.CertificateApproved, actorId);

        // The PDF is drawn once, now, and filed under the client exactly as issued.
        var (match, _) = await ResolveAsync(item, cancellationToken);
        var pdf = await RenderPdfAsync(request, item, certificate, cancellationToken);
        var examined = certificate.DatesOf();
        await certificateFiles.AddAsync(
            IssuedCertificateFile.Create(
                certificate.Id,
                request.Id,
                request.ManagerId ?? Guid.Empty,
                request.ClientId,
                request.ClientName,
                match.Item?.Name ?? item.Name,
                number,
                code,
                examined.TryGetValue("examination", out var examinedOn) ? DateOnly.FromDateTime(examinedOn.UtcDateTime) : null,
                examined.TryGetValue("nextExamination", out var nextOn) ? DateOnly.FromDateTime(nextOn.UtcDateTime) : null,
                pdf.FileName,
                pdf.Content,
                equipmentId: certificate.EquipmentId,
                qrData: certificate.QrData,
                preparedBy: certificate.TextsOf().GetValueOrDefault("preparedByName"),
                result: certificate.FinalResult),
            cancellationToken);

        await requestRepository.SaveAsync(request, cancellationToken);
        return await BuildFormAsync(request, item, certificate, actorId, role, cancellationToken);
    }

    public async Task<MachineFormResponse> ReturnAsync(
        Guid requestId, Guid requestItemId, Guid actorId, string role, string note, CancellationToken cancellationToken = default)
    {
        EnsureReviewer(role);
        if (string.IsNullOrWhiteSpace(note)) throw new ArgumentException("A note explaining what to fix is required.", nameof(note));
        var request = await LoadAsync(requestId, actorId, role, tracking: true, cancellationToken);
        EnsureIsTheReviewerOf(request, actorId, role);
        EnsureUnderReview(request);
        var item = FindItem(request, requestItemId);
        var certificate = await certificateRepository.GetByRequestItemIdAsync(requestId, requestItemId, tracking: true, cancellationToken)
            ?? throw new KeyNotFoundException("Certificate was not found.");
        EnsureTemplateCertificate(certificate);
        if (certificate.SubmittedAt is null || certificate.ReviewedAt is not null)
            throw new AuthException("not_submitted", "Only a submitted certificate can be returned.", 409);

        var reviewer = await userRepository.GetByIdAsync(actorId, cancellationToken);
        certificate.ReturnForChanges(actorId, note, reviewer?.FullName);
        if (request.Status == JobStatus.CertificateSubmitted)
            request.TransitionTo(JobStatus.CertificateReturned, actorId, note);

        await requestRepository.SaveAsync(request, cancellationToken);
        return await BuildFormAsync(request, item, certificate, actorId, role, cancellationToken);
    }

    /// <summary>
    /// Approves the whole job: every machine, once all of them are submitted. A job is reviewed as a whole, because its
    /// certificates are handed to the client together.
    /// </summary>
    public async Task<MachineListResponse> ApproveAllAsync(
        Guid requestId, Guid actorId, string role, ApproveMachineRequest? approval = null, CancellationToken cancellationToken = default)
    {
        EnsureReviewer(role);
        var request = await LoadAsync(requestId, actorId, role, tracking: false, cancellationToken);
        EnsureIsTheReviewerOf(request, actorId, role);
        EnsureWholeJobSubmitted(request);

        // Everything that can be checked is checked before anything is changed, so a refusal says why and leaves the job as it was.
        var blockers = ReviewBlockers(request);
        if (blockers.Count > 0)
            throw new AuthException("job_not_ready", $"The job cannot be approved yet: {string.Join("; ", blockers)}.", 409) { Problems = blockers };
        if (!string.IsNullOrWhiteSpace(approval?.Signature)) InspectionCertificate.ValidateSignature(approval.Signature);

        // All or nothing: every number, PDF and approval is saved in one transaction. If anything fails, nothing is approved and
        // no certificate number is used up.
        await certificateFiles.EnsureCounterAsync(request.ManagerId ?? Guid.Empty, DateTimeOffset.UtcNow.Year, cancellationToken);
        await InTransactionAsync(async () =>
        {
            foreach (var requestItemId in WaitingForReview(request))
                await ApproveAsync(requestId, requestItemId, actorId, role, approval, cancellationToken);
            return true;
        }, cancellationToken);
        return await ListMachinesAsync(requestId, actorId, role, cancellationToken);
    }

    /// <summary>
    /// Sets the certificate number and the certificate date of the approved certificates of a job that is ready to be handed over, and draws
    /// each changed certificate again (the stored file is replaced). The inspector's examination dates are not touched. All or nothing.
    /// </summary>
    public async Task<MachineListResponse> UpdateCertificateDetailsAsync(
        Guid requestId, Guid actorId, string role, UpdateCertificateDetailsRequest details, CancellationToken cancellationToken = default)
    {
        var request = await LoadAsync(requestId, actorId, role, tracking: true, cancellationToken);
        EnsureCanDeliver(request, actorId, role);
        var changes = details.Certificates ?? [];
        if (changes.Count == 0) throw new ArgumentException("Send the certificates to change.");
        if (changes.Select(change => change.RequestItemId).Distinct().Count() != changes.Count)
            throw new ArgumentException("A certificate is listed twice.");

        var managerId = request.ManagerId ?? Guid.Empty;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var numbers = changes.Select(change => change.CertificateNumber?.Trim() ?? string.Empty).ToList();
        if (numbers.Any(number => number.Length == 0)) throw new ArgumentException("Every certificate needs a number.");
        if (numbers.Distinct(StringComparer.OrdinalIgnoreCase).Count() != numbers.Count) throw new ArgumentException("Two certificates cannot have the same number.");
        // The other certificates of the job keep their numbers: a number cannot be taken from them either.
        foreach (var other in request.Certificates.Where(value => value.IsApproved && changes.All(change => change.RequestItemId != value.RequestItemId)))
            if (numbers.Contains(other.CertificateNumber!, StringComparer.OrdinalIgnoreCase))
                throw new AuthException("certificate_number_taken", $"The number {other.CertificateNumber} belongs to another certificate of this job.", 409);

        var work = new List<(RequestItem Item, InspectionCertificate Certificate, CertificateDetail Detail)>();
        foreach (var change in changes)
        {
            var item = FindItem(request, change.RequestItemId);
            var certificate = await certificateRepository.GetByRequestItemIdAsync(requestId, change.RequestItemId, tracking: true, cancellationToken)
                ?? throw new KeyNotFoundException("Certificate was not found.");
            if (!certificate.IsApproved || certificate.IsDelivered)
                throw new AuthException("not_editable", $"The certificate of {item.Name} cannot be changed: it is not approved, or it was already handed over.", 409);
            if (change.CertificateDate < new DateOnly(2020, 1, 1) || change.CertificateDate > today.AddDays(1))
                throw new ArgumentException($"The date of {item.Name} must be between 2020 and today.");
            var number = change.CertificateNumber.Trim();
            if (await certificateFiles.NumberTakenAsync(managerId, number, certificate.Id, cancellationToken))
                throw new AuthException("certificate_number_taken", $"The number {number} is already used by another certificate.", 409);
            work.Add((item, certificate, change));
        }

        await InTransactionAsync(async () =>
        {
            foreach (var (item, certificate, change) in work)
            {
                if (certificate.CertificateNumber == change.CertificateNumber.Trim() && certificate.CertificateDate == change.CertificateDate) continue;
                certificate.ChangeIssueDetails(change.CertificateNumber, change.CertificateDate);
                var issued = await certificateFiles.GetForUpdateAsync(certificate.Id, cancellationToken)
                    ?? throw new InvalidOperationException("The issued file of this certificate is missing.");
                var pdf = await RenderPdfAsync(request, item, certificate, cancellationToken);
                issued.Reissue(certificate.CertificateNumber!, CertificateMoment(certificate) ?? DateTimeOffset.UtcNow, pdf.FileName, pdf.Content);
            }

            await requestRepository.SaveAsync(request, cancellationToken);
            return true;
        }, cancellationToken);
        return await ListMachinesAsync(requestId, actorId, role, cancellationToken);
    }

    private async Task<PdfFile> RenderPdfAsync(InspectionRequest request, RequestItem item, InspectionCertificate certificate, CancellationToken cancellationToken)
    {
        var (match, equipment) = await ResolveAsync(item, cancellationToken);
        var template = TemplateOf(certificate, match);
        var client = await FindClientAsync(request, cancellationToken);
        var inspector = await userRepository.GetByIdAsync(certificate.InspectorId, cancellationToken);
        var company = companyBranding is null ? null : await companyBranding.GetAsync(request.ManagerId, cancellationToken);
        var contacts = await ContactEmailsAsync(request, cancellationToken);
        // Until approval, an inspector who registered a signature after sending the certificate already previews it signed.
        var inspectorSignature = await PrintedSignatureAsync(
            certificate.InspectorSignature ?? (certificate.IsApproved ? null : inspector?.CertificateSignature), cancellationToken);
        var reviewerSignature = await PrintedSignatureAsync(certificate.ReviewerSignature, cancellationToken);
        return pdfGenerator.Generate(BuildPdfModel(
            request, item, certificate, template, match, equipment, client, inspector, company, contacts, inspectorSignature, reviewerSignature));
    }

    private async Task<CertificatePdfSignature?> PrintedSignatureAsync(HandSignature? signature, CancellationToken cancellationToken)
    {
        if (signature is null) return null;
        if (signature.ImageHash is null) return new CertificatePdfSignature(signature.StrokesJson, null);
        var picture = signatureImages is null ? null : await signatureImages.FindAsync(signature.ImageHash, cancellationToken);
        return picture is null ? null : new CertificatePdfSignature(null, picture);
    }

    /// <summary>
    /// Sends the whole job back to the inspector with a note for the job and, where given, a comment on single machines. Every
    /// machine that was submitted is reopened; all comments are kept in the job's review history. A job whose machines were
    /// never all submitted can be sent back too, so the inspector can finish them.
    /// </summary>
    public async Task<MachineListResponse> ReturnToInspectorAsync(
        Guid requestId, Guid actorId, string role, ReturnJobRequest returned, CancellationToken cancellationToken = default)
    {
        EnsureReviewer(role);
        if (string.IsNullOrWhiteSpace(returned.Note)) throw new ArgumentException("A note explaining what to fix is required.", nameof(returned));
        var request = await LoadAsync(requestId, actorId, role, tracking: true, cancellationToken);
        EnsureIsTheReviewerOf(request, actorId, role);
        EnsureWholeJobSubmitted(request);

        var comments = new Dictionary<Guid, string>();
        foreach (var machine in returned.Machines ?? [])
        {
            if (request.Items.All(value => value.Id != machine.RequestItemId))
                throw new ArgumentException($"Machine {machine.RequestItemId} is not part of this job.", nameof(returned));
            if (string.IsNullOrWhiteSpace(machine.Comment)) continue;
            comments[machine.RequestItemId] = comments.TryGetValue(machine.RequestItemId, out var earlier)
                ? $"{earlier}\n{machine.Comment.Trim()}"
                : machine.Comment.Trim();
        }

        var reviewer = await userRepository.GetByIdAsync(actorId, cancellationToken);
        var note = returned.Note.Trim();
        var now = DateTimeOffset.UtcNow;
        request.ReviewComments.Add(ReviewComment.Create(request.Id, null, actorId, reviewer?.FullName, note, now));
        foreach (var (requestItemId, comment) in comments)
            request.ReviewComments.Add(ReviewComment.Create(request.Id, requestItemId, actorId, reviewer?.FullName, comment, now));
        foreach (var requestItemId in WaitingForReview(request))
        {
            var certificate = request.Certificates.Single(value => value.RequestItemId == requestItemId);
            // The inspector sees the machine's own comment first, then the general note.
            var shown = comments.TryGetValue(requestItemId, out var comment) ? $"{comment}\n{note}" : note;
            certificate.ReturnForChanges(actorId, shown, reviewer?.FullName);
        }

        request.TransitionTo(JobStatus.CertificateReturned, actorId, note);
        await requestRepository.SaveAsync(request, cancellationToken);
        return await BuildListAsync(request, actorId, role, cancellationToken);
    }

    /// <summary>
    /// Why a job in review cannot be approved: every machine needs a certificate the inspector submitted (made with the current
    /// forms). Empty when it can.
    /// </summary>
    private static IReadOnlyList<string> ReviewBlockers(InspectionRequest request)
    {
        if (request.Items.Count == 0) return ["the job has no machines"];
        var blockers = new List<string>();
        foreach (var item in request.Items.OrderBy(value => value.Name, StringComparer.OrdinalIgnoreCase))
        {
            var certificate = request.Certificates.SingleOrDefault(value => value.RequestItemId == item.Id);
            if (certificate is null) blockers.Add($"{item.Name}: the inspector has not filled in its certificate");
            else if (!certificate.UsesTemplate) blockers.Add($"{item.Name}: its certificate was made with the older form and cannot be reviewed here");
            else if (StatusOf(certificate) != MachineStatus.Submitted) blockers.Add($"{item.Name}: its certificate has not been submitted");
        }

        return blockers;
    }

    private async Task<T> InTransactionAsync<T>(Func<Task<T>> work, CancellationToken cancellationToken) =>
        transactions is null ? await work() : await transactions.RunAsync(work, cancellationToken);

    private static void EnsureWholeJobSubmitted(InspectionRequest request)
    {
        if (request.Status != JobStatus.CertificateSubmitted)
            throw new AuthException("not_under_review", "The job is reviewed once the inspector has submitted every machine.", 409);
    }

    private static IReadOnlyList<Guid> WaitingForReview(InspectionRequest request) =>
        request.Items
            .Where(item => StatusOf(request.Certificates.SingleOrDefault(value => value.RequestItemId == item.Id)) == MachineStatus.Submitted)
            .Select(item => item.Id)
            .ToArray();

    // ---- PDF, QR and delivery -----------------------------------------------------------------------------------

    /// <summary>
    /// Every certificate of the job in one ZIP, as it will be printed, so the technical manager can look at them all before
    /// approving: drafts carry the DRAFT mark, approved ones are the stored final files. Machines not saved yet are left out.
    /// </summary>
    public async Task<DownloadFile> GetPreviewZipAsync(Guid requestId, Guid actorId, string role, CancellationToken cancellationToken = default)
    {
        var request = await LoadAsync(requestId, actorId, role, tracking: false, cancellationToken);
        if (role == "coordinator")
            throw new AuthException("forbidden", "The coordinator gets the certificates once they are approved (certificates.zip).", 403);

        var entries = new List<(string Name, byte[] Content)>();
        var number = 0;
        foreach (var item in request.Items.OrderBy(value => value.Name, StringComparer.OrdinalIgnoreCase))
        {
            number++;
            if (request.Certificates.SingleOrDefault(value => value.RequestItemId == item.Id) is not { UsesTemplate: true }) continue;
            var pdf = await GetPdfAsync(requestId, item.Id, actorId, role, cancellationToken);
            entries.Add(($"{number:00}-{SafeName(item.Name)}.pdf", pdf.Content));
        }

        // The inspector's reports go next to the certificates, under reports/.
        var reports = jobReports is null
            ? []
            : JobReportRules.ZipEntries(JobReportRules.Live(await jobReports.ListWithContentAsync(request.Id, cancellationToken), DateTimeOffset.UtcNow));
        if (entries.Count == 0 && reports.Count == 0) throw new KeyNotFoundException("No certificate of this job has been saved yet.");
        return new DownloadFile(CertificateDeliveryService.Zip([], entries.Concat(reports)), $"preview-{SafeName(request.ClientName)}.zip", "application/zip");
    }

    /// <summary>The QR code of an approved certificate (the one printed on it) as a PNG, to send to the client.</summary>
    public async Task<DownloadFile> GetQrCodeAsync(
        Guid requestId, Guid requestItemId, Guid actorId, string role, CancellationToken cancellationToken = default)
    {
        var request = await LoadAsync(requestId, actorId, role, tracking: false, cancellationToken);
        FindItem(request, requestItemId);
        var certificate = request.Certificates.SingleOrDefault(value => value.RequestItemId == requestItemId)
            ?? throw new KeyNotFoundException("Certificate was not found.");
        if (!certificate.IsApproved || string.IsNullOrWhiteSpace(certificate.QrData))
            throw new AuthException("not_approved", "A certificate gets its QR code when it is approved.", 409);
        return QrFile(certificate.QrData, certificate.CertificateNumber);
    }

    private DownloadFile QrFile(string qrData, string? certificateNumber) =>
        new((qrCodes ?? throw new InvalidOperationException("QR codes are not available.")).RenderPng(qrData),
            $"qr-{SafeName(certificateNumber ?? "certificate")}.png", "image/png");

    public async Task<PdfFile> GetPdfAsync(
        Guid requestId, Guid requestItemId, Guid actorId, string role, CancellationToken cancellationToken = default)
    {
        var request = await LoadAsync(requestId, actorId, role, tracking: false, cancellationToken);
        var item = FindItem(request, requestItemId);
        var certificate = request.Certificates.SingleOrDefault(value => value.RequestItemId == requestItemId)
            ?? throw new KeyNotFoundException("Certificate was not found.");
        EnsureTemplateCertificate(certificate);
        if (role == "coordinator" && !certificate.IsApproved)
            throw new AuthException("not_approved", "The certificate is available to the coordinator once it is approved.", 409);
        // An approved certificate is served exactly as it was issued.
        if (certificate.IsApproved && await certificateFiles.GetByCertificateIdAsync(certificate.Id, cancellationToken) is { } issued)
            return new PdfFile(issued.Content, issued.FileName);

        return await RenderPdfAsync(request, item, certificate, cancellationToken);
    }

    public async Task<MachineListResponse> DeliverAsync(
        Guid requestId, Guid actorId, string role, DeliverCertificatesRequest delivery, CancellationToken cancellationToken = default)
    {
        var request = await LoadAsync(requestId, actorId, role, tracking: true, cancellationToken);
        EnsureCanDeliver(request, actorId, role);

        var client = await FindClientAsync(request, cancellationToken);
        var files = await certificateFiles.ListForRequestAsync(request.Id, cancellationToken);
        var extra = ExtraEmailAttachments.Decode(delivery.Attachments);
        // The email goes first: if the mail server refuses it nothing below changes and the call can be repeated.
        CertificateDeliveryResult sent;
        if (deliveryService is null)
            sent = new CertificateDeliveryResult(false, null, "Email delivery is not available, so no email was sent. The certificates are marked as handed over.");
        else
        {
            // Every report of the job goes with the certificates unless the coordinator unticked it (only when an email is really sent).
            var reports = deliveryService.Enabled ? await ReportsForEmailAsync(request, delivery.ExcludedReportIds, cancellationToken) : null;
            sent = await deliveryService.DeliverAsync(
                request, files, new CertificateEmailDraft(delivery.SentTo, delivery.Cc, delivery.Subject, delivery.Message, extra, reports), cancellationToken);
        }

        var sentTo = sent.SentTo ?? (string.IsNullOrWhiteSpace(delivery.SentTo) ? client?.CertificatesEmail : delivery.SentTo);
        await MarkDeliveredAsync(request, actorId, sentTo, string.IsNullOrWhiteSpace(sentTo) ? null : $"Delivered to {sentTo}", cancellationToken);
        return (await BuildListAsync(request, actorId, role, cancellationToken)) with
        {
            Delivery = new MachineDelivery(sent.EmailSent, sentTo, sent.Notice, sent.SentAt ?? DateTimeOffset.UtcNow, sent.Cc, sent.Subject)
        };
    }

    /// <summary>Hands the certificates over without an email: they were given on paper, by chat, or picked up.</summary>
    public async Task<MachineListResponse> DeliverManuallyAsync(
        Guid requestId, Guid actorId, string role, ManualDeliveryRequest manual, CancellationToken cancellationToken = default)
    {
        var request = await LoadAsync(requestId, actorId, role, tracking: true, cancellationToken);
        EnsureCanDeliver(request, actorId, role);

        var deliveredTo = string.IsNullOrWhiteSpace(manual.DeliveredTo) ? null : manual.DeliveredTo.Trim();
        var note = new StringBuilder("Handed over without an email");
        if (deliveredTo is not null) note.Append($" to {deliveredTo}");
        if (!string.IsNullOrWhiteSpace(manual.Note)) note.Append($": {manual.Note.Trim()}");
        await MarkDeliveredAsync(request, actorId, deliveredTo, note.ToString(), cancellationToken);
        return (await BuildListAsync(request, actorId, role, cancellationToken)) with
        {
            Delivery = new MachineDelivery(false, deliveredTo, "The certificates were marked as handed over without an email.", DateTimeOffset.UtcNow)
        };
    }

    private void EnsureCanDeliver(InspectionRequest request, Guid actorId, string role)
    {
        if (role == "inspector")
            throw new AuthException("forbidden", "Inspectors cannot deliver certificates.", 403);
        if (role == "coordinator" && !RequestAccess.CanManageQuotes(request, actorId, role))
            throw new AuthException("forbidden", "Only the coordinator that owns the request can deliver its certificates.", 403);
        if (request.Status != JobStatus.CertificateApproved)
            throw new AuthException("not_approved", "Every certificate of the job must be approved before it is delivered.", 409);
    }

    private async Task MarkDeliveredAsync(InspectionRequest request, Guid actorId, string? sentTo, string? note, CancellationToken cancellationToken)
    {
        foreach (var certificate in request.Certificates.Where(value => value.IsApproved && !value.IsDelivered))
            certificate.MarkDelivered(sentTo);
        request.TransitionTo(JobStatus.SentToClient, actorId, note);
        // The report files' clock starts with the delivery (email, email switched off or by hand), saved with it in one go: a failed email never reaches here.
        if (jobReports is not null)
            await jobReports.StageRetentionAsync(request.Id, DateTimeOffset.UtcNow + (reportOptions ?? new JobReportOptions()).Retention, cancellationToken);
        await requestRepository.SaveAsync(request, cancellationToken);
    }

    /// <summary>
    /// The reports of the job that go in the email: every live report except the ones the coordinator unticked. Only the list is read here (names and
    /// sizes); the bytes are read later, by <see cref="CertificateReportSelection.LoadAsync"/>, after the size check and under the send lock. An id that is
    /// not (or no longer) a report of this job matches nothing and is ignored, so a retry never fails on it and a report of another job or company can
    /// never be reached. Null when no report goes.
    /// </summary>
    private async Task<CertificateReportSelection?> ReportsForEmailAsync(
        InspectionRequest request, IReadOnlyList<Guid>? excludedIds, CancellationToken cancellationToken)
    {
        if (jobReports is null) return null;
        var excluded = (excludedIds ?? []).ToHashSet();
        var chosen = JobReportRules.Live(await jobReports.ListForRequestAsync(request.Id, cancellationToken), DateTimeOffset.UtcNow)
            .Where(file => !excluded.Contains(file.Id))
            .ToList();
        if (chosen.Count == 0) return null;

        var names = JobReportRules.UniqueNames(chosen);
        var nameOf = chosen.Select((file, index) => (file.Id, Name: names[index])).ToDictionary(item => item.Id, item => item.Name);
        var ids = chosen.Select(file => file.Id).ToList();
        var jobReportsRepository = jobReports;
        return new CertificateReportSelection(
            names,
            chosen.Sum(file => (long)file.ContentLength),
            async token => (await jobReportsRepository.ListWithContentAsync(request.Id, ids, token))
                .Select(file => new EmailAttachment(nameOf[file.Id], file.Content, file.ContentType)).ToArray());
    }

    public async Task<DeliveryPreviewResponse> PreviewDeliveryAsync(
        Guid requestId, Guid actorId, string role, CancellationToken cancellationToken = default)
    {
        var request = await LoadDeliverableAsync(requestId, actorId, role, cancellationToken);
        var files = await certificateFiles.ListSummariesForRequestAsync(request.Id, cancellationToken); // no PDF bytes: the preview only describes them
        var certificates = files.Select(file =>
        {
            var requestItemId = request.Certificates.SingleOrDefault(value => value.Id == file.CertificateId)?.RequestItemId;
            return new DeliveryCertificate(
                requestItemId, file.ItemName, file.CertificateNumber, file.Result.ToInspectionResult(), file.ExaminationDate, file.NextExaminationDate,
                file.FileName, file.ContentLength,
                requestItemId is Guid itemId ? $"/api/v1/quotation-queue/{request.Id}/machines/{itemId}/pdf" : $"/api/v1/clients/{file.ClientId}/certificates/{file.Id}/pdf",
                file.QrData);
        }).ToArray();
        var alreadyDelivered = request.Status == JobStatus.SentToClient;
        // Said before the job leaves the coordinator's sight; it never stops the delivery.
        IReadOnlyList<string> warnings = request.QuotationIsSeparate && quotes is not null
            && (await quotes.ListForRequestAsync(request.Id, cancellationToken)).Any(quote => quote.IsEditable)
            ? ["The quotation of this man day was not sent yet."]
            : [];

        // The job's reports: all of them are listed (ticked by default); the coordinator sends the ones to leave out in excludedReportIds.
        var live = jobReports is null
            ? []
            : JobReportRules.Live(await jobReports.ListForRequestAsync(request.Id, cancellationToken), DateTimeOffset.UtcNow).ToList();
        var reportNames = JobReportRules.UniqueNames(live);
        var reports = live
            .Select((file, index) => new DeliveryReport(file.Id, reportNames[index], file.ContentLength, request.Items.FirstOrDefault(item => item.Id == file.RequestItemId)?.Name))
            .ToArray();
        var reportsTotal = live.Sum(file => (long)file.ContentLength);
        var maxEmailBytes = (reportOptions ?? new JobReportOptions()).MaxEmailBytes;

        if (deliveryService is null)
            return new DeliveryPreviewResponse(
                false, null, null, string.Empty, string.Empty, files.Select(file => file.FileName).ToArray(), false, "Email delivery is not available.",
                Cc: [], CanSend: false, Blockers: ["Email delivery is not available."], AlreadyDelivered: alreadyDelivered, Certificates: certificates,
                Reports: reports, ReportsTotalBytes: reportsTotal, MaxEmailBytes: maxEmailBytes, Warnings: warnings);

        var plan = await deliveryService.PlanAsync(request, files, null, cancellationToken);
        var blockers = new List<string>();
        if (alreadyDelivered) blockers.Add("The certificates were already delivered.");
        if (!deliveryService.Enabled) blockers.Add("Email delivery is switched off: handing the certificates over will not send this email.");
        if (plan.ToAddress is null) blockers.Add("There is no address to email: the request has no source email and the client has no certificates email. Type one.");
        if (!plan.MailboxConfigured) blockers.Add("The coordinator's mailbox is not set up, so nothing can be sent from it.");
        // The certificates and all the reports together would not fit one email: the coordinator unticks some (the server checks again when sending).
        if (deliveryService.Enabled && !alreadyDelivered && reports.Length > 0 && files.Sum(file => (long)file.ContentLength) + reportsTotal > maxEmailBytes)
            blockers.Add($"The reports are too large to email together with the certificates ({CertificateDeliveryService.Megabytes(files.Sum(file => (long)file.ContentLength) + reportsTotal)} MB, the limit is {CertificateDeliveryService.Megabytes(maxEmailBytes)} MB). Untick some reports.");
        var tester = await userRepository.GetByIdAsync(actorId, cancellationToken);
        return new DeliveryPreviewResponse(
            deliveryService.Enabled, plan.ToAddress, plan.ToName, plan.Subject, plan.Body, plan.AttachmentNames.Concat(reportNames).ToArray(), plan.RepliesToOriginalEmail,
            blockers.Count > 0 ? blockers[0] : null,
            plan.Cc,
            plan.FromAddress,
            CanSend: blockers.Count == 0,
            Blockers: blockers,
            AlreadyDelivered: alreadyDelivered,
            TestEmailTo: deliveryService.Enabled && plan.MailboxConfigured ? tester?.Email : null,
            Certificates: certificates,
            BodyHtml: plan.BodyHtml,
            Reports: reports,
            ReportsTotalBytes: reportsTotal,
            MaxEmailBytes: maxEmailBytes,
            Warnings: warnings);
    }

    /// <summary>Sends the email exactly as it would go out, marked [TEST], to the signed-in user only. Nothing changes.</summary>
    public async Task<TestEmailResponse> SendTestDeliveryAsync(
        Guid requestId, Guid actorId, string role, DeliverCertificatesRequest draft, CancellationToken cancellationToken = default)
    {
        var request = await LoadDeliverableAsync(requestId, actorId, role, cancellationToken);
        if (deliveryService is null || !deliveryService.Enabled)
            throw new AuthException("email_disabled", "Email delivery is switched off, so no test email can be sent.", 409);
        var files = await certificateFiles.ListForRequestAsync(request.Id, cancellationToken);
        var tester = await userRepository.GetByIdAsync(actorId, cancellationToken)
            ?? throw new KeyNotFoundException("User was not found.");
        var extra = ExtraEmailAttachments.Decode(draft.Attachments);
        var reports = await ReportsForEmailAsync(request, draft.ExcludedReportIds, cancellationToken); // the same reports as the real email
        var result = await deliveryService.SendTestAsync(
            request, files, new CertificateEmailDraft(draft.SentTo, draft.Cc, draft.Subject, draft.Message, extra, reports), tester.Email, tester.FullName, cancellationToken);
        return new TestEmailResponse(result.SentTo, result.Subject);
    }

    public async Task<DownloadFile> GetCertificatesZipAsync(
        Guid requestId, Guid actorId, string role, CancellationToken cancellationToken = default)
    {
        var request = await LoadDeliverableAsync(requestId, actorId, role, cancellationToken);
        var files = await certificateFiles.ListForRequestAsync(request.Id, cancellationToken);
        if (files.Count == 0) throw new KeyNotFoundException("The job has no issued certificates.");
        // Each certificate's QR code goes next to the PDFs, under qr/.
        var qrImages = qrCodes is null
            ? []
            : files.Where(file => !string.IsNullOrWhiteSpace(file.QrData))
                .Select(file => ($"qr/{Path.GetFileNameWithoutExtension(file.FileName)}.png", qrCodes.RenderPng(file.QrData!)))
                .ToArray();
        // The inspector's reports go under reports/ while they exist; after they expire this is exactly the ZIP it always was.
        var reports = jobReports is null
            ? []
            : JobReportRules.ZipEntries(JobReportRules.Live(await jobReports.ListWithContentAsync(request.Id, cancellationToken), DateTimeOffset.UtcNow));
        return new DownloadFile(CertificateDeliveryService.Zip(files, qrImages.Concat(reports)), $"certificates-{SafeName(request.ClientName)}.zip", "application/zip");
    }

    // The job's approved certificates are for the coordinator side (owner, technical manager, Admin) once every machine is approved.
    private async Task<InspectionRequest> LoadDeliverableAsync(Guid requestId, Guid actorId, string role, CancellationToken cancellationToken)
    {
        var request = await LoadAsync(requestId, actorId, role, tracking: false, cancellationToken);
        if (role == "inspector")
            throw new AuthException("forbidden", "Inspectors cannot hand over certificates.", 403);
        if (role == "coordinator" && !RequestAccess.CanManageQuotes(request, actorId, role))
            throw new AuthException("forbidden", "Only the coordinator that owns the request can do this.", 403);
        if (request.Status is not (JobStatus.CertificateApproved or JobStatus.SentToClient))
            throw new AuthException("not_approved", "Every certificate of the job must be approved first.", 409);
        return request;
    }

    internal static string SafeName(string value)
    {
        var cleaned = new string(value.Select(character => char.IsLetterOrDigit(character) ? character : '-').ToArray()).Trim('-');
        return cleaned.Length > 0 ? cleaned : "client";
    }

    // ---- Building responses -------------------------------------------------------------------------------------

    private async Task<MachineListResponse> BuildListAsync(InspectionRequest request, Guid actorId, string role, CancellationToken cancellationToken)
    {
        var machines = new List<MachineSummaryResponse>();
        foreach (var item in request.Items.OrderBy(value => value.Name, StringComparer.OrdinalIgnoreCase))
        {
            var certificate = request.Certificates.SingleOrDefault(value => value.RequestItemId == item.Id);
            var (match, equipment) = await ResolveAsync(item, cancellationToken);
            var template = TemplateOf(certificate, match);
            var answered = certificate is { UsesTemplate: true }
                ? certificate.Checklist.Keys.Count(key => template.ChecklistPaths.Contains(key))
                : 0;
            // What the certificate prints: the value the inspector saved in the technical fields, else the machine's own data.
            string? Printed(string prefill)
            {
                var field = template.Fields.FirstOrDefault(value => value.Prefill == prefill);
                return field is not null && certificate is { UsesTemplate: true } &&
                       certificate.Technical.TryGetValue(field.Key, out var saved) && !string.IsNullOrWhiteSpace(saved)
                    ? saved
                    : PrefillValue(prefill, item, equipment);
            }

            var dates = certificate is { UsesTemplate: true } ? ToDateOnly(certificate.DatesOf()) : new Dictionary<string, DateOnly>();
            machines.Add(new MachineSummaryResponse(
                item.Id,
                item.Name,
                item.Quantity,
                item.SerialNumber,
                template.Key,
                StatusOf(certificate),
                template.ChecklistPaths.Count(),
                answered,
                certificate?.ReviewNote,
                certificate?.CertificateNumber,
                CanEditMachine(request, StatusOf(certificate), actorId, role),
                CanReviewMachine(request, StatusOf(certificate), actorId, role),
                certificate?.FinalResult.ToInspectionResult(),
                match.Item?.Name ?? item.Type,
                template.Name,
                Printed("manufacturer"),
                Printed("capacity"),
                Printed("model"),
                StandardsOf(match, equipment),
                dates.TryGetValue("examination", out var examinedOn) ? examinedOn : null,
                dates.TryGetValue("nextExamination", out var nextOn) ? nextOn : null,
                certificate is { UsesTemplate: true } ? $"/api/v1/quotation-queue/{request.Id}/machines/{item.Id}/pdf" : null,
                certificate is { UsesTemplate: true } ? certificate.QrData : null,
                match.Item?.Gear == true,
                item.DivisionGroupId,
                item.DivisionTotal,
                match.Item?.Kind,
                certificate is { IsApproved: true } ? certificate.CertificateDate : null));
        }

        var delivered = await DeliveryInfoAsync(request, cancellationToken);
        // The coordinator's view of the reports starts at approval, like the certificates.
        var reportCount = jobReports is null || role == "coordinator" && !JobReportRules.IsApproved(request.Status)
            ? 0
            : await jobReports.CountForRequestAsync(request.Id, DateTimeOffset.UtcNow, cancellationToken);
        var canUploadReports = jobReports is not null && JobReportRules.IsOpenForUpload(request.Status) && CanEdit(request, actorId, role);
        var isReviewer = IsTheReviewerOf(request, actorId, role);
        var waitingForDecision = isReviewer && request.Status == JobStatus.CertificateSubmitted;
        var blockers = waitingForDecision ? ReviewBlockers(request) : [];

        var progress = new MachineProgress(
            machines.Count,
            machines.Count(value => value.Status is MachineStatus.Submitted or MachineStatus.Approved or MachineStatus.Delivered),
            machines.Count(value => value.Status is MachineStatus.Approved or MachineStatus.Delivered),
            machines.Count(value => value.Status == MachineStatus.Delivered));
        return new MachineListResponse(
            request.Id, request.Status, request.ClientName, request.Location, request.ScheduledAt, progress,
            CanStartInspection: request.Status is JobStatus.Assigned or JobStatus.TaskAccepted && CanEdit(request, actorId, role),
            CanDeliver: request.Status == JobStatus.CertificateApproved && CanDeliverJob(request, actorId, role),
            machines,
            CanEditCertificateDetails: request.Status == JobStatus.CertificateApproved && CanDeliverJob(request, actorId, role),
            Delivery: delivered,
            CanReview: waitingForDecision,
            ReviewHistory: request.ReviewComments
                .OrderByDescending(comment => comment.CreatedAt.UtcDateTime)
                .Select(comment => new ReviewCommentResponse(
                    comment.CreatedAt,
                    comment.ReviewerName,
                    comment.RequestItemId,
                    request.Items.SingleOrDefault(value => value.Id == comment.RequestItemId)?.Name,
                    comment.Text))
                .ToArray(),
            CanApprove: waitingForDecision && blockers.Count == 0,
            ReviewBlockers: blockers,
            PreviewZipUrl: isReviewer && request.Certificates.Any(value => value.UsesTemplate)
                ? $"/api/v1/quotation-queue/{request.Id}/certificates/preview.zip"
                : null,
            // The request itself (client, contact, items, original email, history), so a screen needs no second call. Not for inspectors.
            Request: role == "inspector" ? null : RequestResponseMapper.Map(request),
            ReportCount: reportCount,
            CanUploadReports: canUploadReports);
    }

    private async Task<MachineFormResponse> BuildFormAsync(
        InspectionRequest request,
        RequestItem item,
        InspectionCertificate? certificate,
        Guid actorId,
        string role,
        CancellationToken cancellationToken,
        Item? knownEquipment = null)
    {
        var (match, equipment) = knownEquipment is null
            ? await ResolveAsync(item, cancellationToken)
            : (CertificateTemplateCatalog.Resolve(item.Name, knownEquipment.Name), knownEquipment);
        var template = TemplateOf(certificate, match);
        var client = await FindClientAsync(request, cancellationToken);
        var inspector = await userRepository.GetByIdAsync(certificate?.InspectorId ?? request.InspectorId ?? Guid.Empty, cancellationToken);

        var technical = certificate?.Technical ?? new Dictionary<string, string>();
        var checklist = certificate?.Checklist ?? new Dictionary<string, CertificateChecklistEntry>();
        var texts = certificate?.TextsOf() ?? new Dictionary<string, string>();
        var status = StatusOf(certificate);

        var fields = template.Fields
            .Select(field => new MachineFormField(field.Key, field.Label, ValueOf(field, technical, item, equipment, match), field.Unit))
            .ToArray();
        var sections = template.Checklist
            .Select(section => new MachineFormSection(
                section.Key,
                section.Title,
                section.Items.Select(row =>
                {
                    var path = $"{section.Key}.{row.Key}";
                    return checklist.TryGetValue(path, out var entry)
                        ? new MachineFormRow(path, row.Label, entry.Value, entry.Note)
                        : new MachineFormRow(path, row.Label, null, null);
                }).ToArray()))
            .ToArray();

        if (!texts.ContainsKey("clientRepresentative") && PrimaryContact(client) is { } representative)
            texts["clientRepresentative"] = representative;
        if (!texts.ContainsKey("testType") && !string.IsNullOrWhiteSpace(equipment?.TestType))
            texts["testType"] = equipment.TestType;

        var header = new MachineFormHeader(
            request.ClientName,
            client?.Location ?? request.Location,
            texts.GetValueOrDefault("clientRepresentative"),
            match.Item?.Name ?? item.Name,
            PrintedStandards(certificate, texts, match, equipment),
            equipment?.LastInspectionAt is { } lastInspection ? DateOnly.FromDateTime(lastInspection.UtcDateTime) : null,
            equipment?.NextInspectionDueAt is { } nextDue ? DateOnly.FromDateTime(nextDue.UtcDateTime) : null,
            inspector?.FullName);

        // The ticks are given as a list of their own, not among the texts a screen sends back.
        var testTypes = TestTypes.Selected(texts.GetValueOrDefault(TestTypes.TextKey), texts.GetValueOrDefault("testType")).Types;
        texts.Remove(TestTypes.TextKey);

        var editable = CanEditMachine(request, status, actorId, role);
        IReadOnlyList<string> missing = editable
            ? MachineFormRules.Problems(template, checklist, texts, certificate?.DatesOf() ?? new Dictionary<string, DateTimeOffset>(), certificate?.AnswersOf() ?? new Dictionary<string, bool>(), certificate?.FinalResult)
            : [];

        return new MachineFormResponse(
            request.Id,
            item.Id,
            request.Status,
            status,
            editable,
            CanReviewMachine(request, status, actorId, role),
            editable && missing.Count == 0,
            missing,
            template.Key,
            template.Name,
            header,
            fields,
            sections,
            ChecklistValues.All,
            MachineFormRules.WithDefaults(certificate?.AnswersOf()),
            texts,
            ToDateOnly(certificate?.DatesOf() ?? new Dictionary<string, DateTimeOffset>()),
            certificate?.ReviewNote,
            certificate?.CertificateNumber,
            certificate?.FinalResult.ToInspectionResult(),
            testTypes,
            TestTypes.Options);
    }

    // The "Certificate Date" printed on the certificate: the day the coordinator chose, else the approval moment.
    private static DateTimeOffset? CertificateMoment(InspectionCertificate certificate) =>
        certificate.IssueDate is { } chosen ? new DateTimeOffset(chosen.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) : certificate.ReviewedAt;

    private static CertificatePdfModel BuildPdfModel(
        InspectionRequest request,
        RequestItem item,
        InspectionCertificate certificate,
        CertificateTemplate template,
        TemplateMatch match,
        Item? equipment,
        Client? client,
        AppUser? inspector,
        CompanyBranding? company,
        (string? Manager, string? Coordinator) contacts,
        CertificatePdfSignature? inspectorSignature,
        CertificatePdfSignature? reviewerSignature)
    {
        var texts = MachineFormRules.WithDefaults(certificate.TextsOf());
        var dates = certificate.DatesOf();
        var answers = MachineFormRules.WithDefaults(certificate.AnswersOf());
        var technical = certificate.Technical;
        var checklist = certificate.Checklist;

        DateOnly? Date(string key) => dates.TryGetValue(key, out var value) ? DateOnly.FromDateTime(value.UtcDateTime) : null;
        bool? Answer(string key) => answers.TryGetValue(key, out var value) ? value : null;
        string? Text(string key) => texts.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;
        // Conclusion/Remarks holds one word: Satisfactory or Unsatisfactory. Older drafts without a result keep their text.
        var result = certificate.FinalResult.ToInspectionResult();

        var standards = PrintedStandards(certificate, texts, match, equipment);
        var preparedName = Text("preparedByName") ?? inspector?.FullName;
        var qualifications = Text("preparedByQualifications") ??
                             (inspector is null ? null : string.Join(", ", inspector.Qualifications.Select(value => value.Name)));
        var savedTestTypes = certificate.TextsOf().GetValueOrDefault(TestTypes.TextKey);
        var testType = TestTypes.Selected(savedTestTypes, Text("testType") ?? (savedTestTypes is null ? equipment?.TestType : null));
        var printedName = match.Item?.PrintedName ?? match.Item?.Name ?? item.Name;

        return new CertificatePdfModel(
            certificate.CertificateNumber,
            certificate.IsApproved ? CertificateMoment(certificate) : null,
            IsDraft: !certificate.IsApproved,
            request.ClientName,
            !string.IsNullOrWhiteSpace(client?.Location) ? client.Location : request.Location,
            Text("clientRepresentative") ?? PrimaryContact(client),
            Date("examination"),
            Date("nextExamination"),
            printedName,
            standards,
            testType,
            result?.Label() ?? Text("conclusion") ?? MachineFormRules.DefaultConclusion,
            CertificateItemTable.Columns(template, printedName, field => ValueOf(field, technical, item, equipment, match)),
            new CertificatePdfQuestionnaire(
                Answer("firstExamination"),
                Answer("installedCorrectly"),
                Answer("within6Months"),
                Answer("within12Months"),
                Answer("examinationScheme"),
                Answer("exceptionalCircumstances"),
                Text("defectDescription") ?? MachineFormRules.DefaultDefects,
                Answer("existingDanger"),
                Answer("futureDanger"),
                Date("futureDangerBy"),
                Text("repairsRequired") ?? MachineFormRules.DefaultRepairs,
                Text("testsCarriedOut") ?? MachineFormRules.DefaultTests,
                Text("note")),
            template.Checklist
                .Select(section => new CertificatePdfSection(
                    section.Title,
                    section.Items.Select(row =>
                    {
                        var path = $"{section.Key}.{row.Key}";
                        return checklist.TryGetValue(path, out var entry)
                            ? new CertificatePdfRow(row.Label, entry.Value switch { ChecklistValues.Yes => "Yes", ChecklistValues.No => "No", _ => "N/A" }, entry.Note)
                            : new CertificatePdfRow(row.Label, null, null);
                    }).ToArray()))
                .ToArray(),
            new CertificatePdfPerson(preparedName, string.IsNullOrWhiteSpace(qualifications) ? null : qualifications, inspectorSignature),
            // The technical manager is named and signs only once the certificate is approved.
            certificate.IsApproved ? new CertificatePdfPerson(certificate.ReviewerName, null, reviewerSignature) : null,
            certificate.QrData,
            company,
            contacts.Manager,
            contacts.Coordinator,
            template.ChecklistLeft);
    }

    // The header of the certificate shows the reviewer's (the technical manager the job was given to) and the coordinator's email.
    private async Task<(string? Manager, string? Coordinator)> ContactEmailsAsync(InspectionRequest request, CancellationToken cancellationToken)
    {
        var reviewer = request.ReviewerId is Guid reviewerId ? await userRepository.GetByIdAsync(reviewerId, cancellationToken) : null;
        var coordinator = request.CoordinatorId is Guid coordinatorId ? await userRepository.GetByIdAsync(coordinatorId, cancellationToken) : null;
        return (reviewer?.Email, coordinator?.Email);
    }

    // ---- Helpers ------------------------------------------------------------------------------------------------

    private async Task<InspectionRequest> LoadAsync(
        Guid requestId, Guid actorId, string role, bool tracking, CancellationToken cancellationToken)
    {
        var request = await requestRepository.GetByIdAsync(requestId, tracking, cancellationToken);
        if (request is null || !RequestAccess.IsVisible(request, actorId, role))
            throw new KeyNotFoundException("Request was not found.");
        return request;
    }

    private static RequestItem FindItem(InspectionRequest request, Guid requestItemId) =>
        request.Items.SingleOrDefault(value => value.Id == requestItemId)
        ?? throw new KeyNotFoundException("Machine was not found.");

    private static bool CanEdit(InspectionRequest request, Guid actorId, string role) =>
        role is "admin" or "technical_manager" || (role == "inspector" && request.InspectorId == actorId);

    private static void EnsureReviewer(string role)
    {
        if (role is not ("admin" or "technical_manager"))
            throw new AuthException("forbidden", "Only the technical manager can review certificates.", 403);
    }

    // Every job has the technical manager it was given to for review; the others can look but not decide. The platform owner can always decide.
    private static void EnsureIsTheReviewerOf(InspectionRequest request, Guid actorId, string role)
    {
        if (!IsTheReviewerOf(request, actorId, role))
            throw new AuthException("not_the_reviewer", "This job was given to another technical manager for review.", 403);
    }

    private static bool IsTheReviewerOf(InspectionRequest request, Guid actorId, string role) =>
        role == "admin" || role == "technical_manager" && request.ReviewerId == actorId;

    private static void EnsureUnderReview(InspectionRequest request)
    {
        if (request.Status is not (JobStatus.CertificateSubmitted or JobStatus.CertificateReturned))
            throw new AuthException("not_under_review", "Certificates can be reviewed once every machine has been submitted.", 409);
    }

    private static void EnsureTemplateCertificate(InspectionCertificate? certificate)
    {
        if (certificate is { UsesTemplate: false })
            throw new AuthException("legacy_certificate", "This certificate was created with the older form and cannot be opened here.", 409);
    }

    private async Task<(TemplateMatch Match, Item? Equipment)> ResolveAsync(RequestItem item, CancellationToken cancellationToken)
    {
        var equipment = item.EquipmentId is Guid id
            ? await equipmentRepository.GetByIdAsync(id, tracking: false, cancellationToken)
            : null;
        return (CertificateTemplateCatalog.Resolve(item.Name, equipment?.Name), equipment);
    }

    private async Task<Client?> FindClientAsync(InspectionRequest request, CancellationToken cancellationToken) =>
        request.ClientId is Guid id ? await clientRepository.GetByIdAsync(id, tracking: false, cancellationToken) : null;

    private static string? PrimaryContact(Client? client) =>
        client?.Contacts.OrderByDescending(contact => contact.IsPrimary).FirstOrDefault()?.Name;

    // The standard of inspection is fixed by the machine's name in the catalogue; one registered with the machine is only the fallback for a
    // name the catalogue has no standard for.
    private static IReadOnlyList<string> StandardsOf(TemplateMatch match, Item? equipment) =>
        match.Item is { Standards.Count: > 0 } catalogued
            ? catalogued.Standards
            : !string.IsNullOrWhiteSpace(equipment?.InspectionStandard)
                ? equipment.InspectionStandard.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                : [];

    // A certificate under review or approved shows the standard it was sent with; one still being filled follows its machine.
    private static IReadOnlyList<string> PrintedStandards(
        InspectionCertificate? certificate, IReadOnlyDictionary<string, string> texts, TemplateMatch match, Item? equipment) =>
        StatusOf(certificate) is not (MachineStatus.NotStarted or MachineStatus.Draft or MachineStatus.Returned) &&
        texts.TryGetValue("standardOfInspection", out var sent) && !string.IsNullOrWhiteSpace(sent)
            ? sent.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            : StandardsOf(match, equipment);

    // What happened at delivery, shown on the job afterwards: the email that went out, or that it was handed over without one.
    private async Task<MachineDelivery?> DeliveryInfoAsync(InspectionRequest request, CancellationToken cancellationToken)
    {
        if (request.Status != JobStatus.SentToClient) return null;
        if (deliveryService is not null && await deliveryService.GetSentAsync(request.Id, cancellationToken) is { } sent)
            return new MachineDelivery(true, sent.ToAddress, null, sent.SentAt, sent.Cc, sent.Subject);
        var certificate = request.Certificates.Where(value => value.IsDelivered).OrderByDescending(value => value.SentAt).FirstOrDefault();
        return new MachineDelivery(false, certificate?.SentTo, "Handed over without an email.", certificate?.SentAt);
    }

    private static string? ValueOf(
        TemplateField field, IReadOnlyDictionary<string, string> technical, RequestItem item, Item? equipment, TemplateMatch match) =>
        FieldValues.Of(field, technical, PrefillValue(field.Prefill, item, equipment), match.Item?.Description);

    // A certificate still being filled follows the current form of its machine; one under review or approved keeps the form it was filled on.
    private static CertificateTemplate TemplateOf(InspectionCertificate? certificate, TemplateMatch match) =>
        certificate is { UsesTemplate: true } && StatusOf(certificate) is not (MachineStatus.Draft or MachineStatus.Returned)
            ? CertificateTemplateCatalog.Find(certificate.TemplateId) ?? match.Template
            : match.Template;

    private static string? PrefillValue(string? prefill, RequestItem item, Item? equipment) => prefill switch
    {
        "name" => item.Name,
        "quantity" => item.Quantity.ToString(System.Globalization.CultureInfo.InvariantCulture),
        "manufacturer" => item.Manufacturer ?? equipment?.Manufacturer,
        "capacity" => item.Capacity ?? equipment?.Capacity,
        "model" => string.Join(" / ", new[] { item.Model ?? equipment?.Model, equipment?.YearOfManufacture?.ToString() }.Where(value => !string.IsNullOrWhiteSpace(value))) is { Length: > 0 } model ? model : null,
        "serialNumber" => item.SerialNumber ?? (GearRules.IsGear(item.Name) ? null : equipment?.SerialNumber),
        _ => null
    };

    public static MachineStatus StatusOf(InspectionCertificate? certificate) => certificate switch
    {
        null => MachineStatus.NotStarted,
        { IsApproved: true, IsDelivered: true } => MachineStatus.Delivered,
        { IsApproved: true } => MachineStatus.Approved,
        { SubmittedAt: not null, ReviewedAt: null } => MachineStatus.Submitted,
        { ReviewedAt: not null } => MachineStatus.Returned,
        _ => MachineStatus.Draft
    };

    /// <summary>The same status from the light state of a certificate (no form data).</summary>
    public static MachineStatus StatusOf(CertificateState? certificate) => certificate switch
    {
        null => MachineStatus.NotStarted,
        { IsApproved: true, IsDelivered: true } => MachineStatus.Delivered,
        { IsApproved: true } => MachineStatus.Approved,
        { SubmittedAt: not null, ReviewedAt: null } => MachineStatus.Submitted,
        { ReviewedAt: not null } => MachineStatus.Returned,
        _ => MachineStatus.Draft
    };

    // Long enough that a code cannot be guessed from the QR of another certificate.
    private static string NewVerificationCode() => Guid.NewGuid().ToString("N")[..16].ToUpperInvariant();

    // The address the QR code opens: the company's own primary verification host when it has one, otherwise the platform address as always.
    private async Task<string> VerifyUrlAsync(Guid? companyId, string code, CancellationToken cancellationToken)
    {
        var host = verificationDomains is not null && companyId is { } id ? await verificationDomains.FindPrimaryHostAsync(id, cancellationToken) : null;
        return host is null ? (options ?? new CertificateOptions()).VerifyUrl(code) : CertificateOptions.VerifyUrlOn(host, code);
    }

    private static Dictionary<string, T> Merge<T>(IReadOnlyDictionary<string, T> current, IReadOnlyDictionary<string, T> changes)
    {
        var result = new Dictionary<string, T>(current);
        foreach (var (key, value) in changes) result[key] = value;
        return result;
    }

    // A gear certificate is one page: its serial text, its description and its free texts share one budget of characters.
    private static void EnsureGearFitsOnePage(string? serialNumbers, string? description, IReadOnlyDictionary<string, string> texts)
    {
        var used = (serialNumbers?.Trim().Length ?? 0) + (description?.Trim().Length ?? 0) +
                   new[] { "defectDescription", "repairsRequired", "testsCarriedOut", "note" }
                       .Sum(key => texts.TryGetValue(key, out var value) ? value.Trim().Length : 0);
        if (used > SerialNumbers.PageBudget)
            throw new ArgumentException(
                $"The serial numbers, the description and the texts take {used} characters and one page holds {SerialNumbers.PageBudget}. Shorten them or move serial numbers to another certificate.");
    }

    private static Dictionary<string, string> ReadFields(IReadOnlyDictionary<string, string>? fields, CertificateTemplate template)
    {
        var result = new Dictionary<string, string>();
        foreach (var (key, value) in fields ?? new Dictionary<string, string>())
        {
            // A key an earlier version of the form used is still taken: an app may hold a draft it filled on that version.
            if (template.Fields.All(field => field.Key != key && field.From?.Contains(key) != true))
                throw new ArgumentException($"'{key}' is not a field of this certificate.");
            result[key] = Limit(value, key);
            if (key == "serialNumber" && result[key].Length > SerialNumbers.MaxCharacters)
                throw new ArgumentException($"The serial numbers are too long for one certificate ({SerialNumbers.MaxCharacters} characters at most). Divide the machine into more certificates.");
        }

        return result;
    }

    private static Dictionary<string, CertificateChecklistEntry> ReadChecklist(
        IReadOnlyDictionary<string, ChecklistAnswerRequest>? answers, CertificateTemplate template)
    {
        var paths = template.ChecklistPaths.ToHashSet();
        var result = new Dictionary<string, CertificateChecklistEntry>();
        foreach (var (key, answer) in answers ?? new Dictionary<string, ChecklistAnswerRequest>())
        {
            if (!paths.Contains(key)) throw new ArgumentException($"'{key}' is not a checklist row of this certificate.");
            var value = answer.Value?.Trim().ToLowerInvariant();
            if (!ChecklistValues.IsValid(value))
                throw new ArgumentException($"The answer for '{key}' must be yes, no or na.");
            result[key] = new CertificateChecklistEntry(value!, string.IsNullOrWhiteSpace(answer.Note) ? null : Limit(answer.Note.Trim(), key));
        }

        return result;
    }

    private static Dictionary<string, string> ReadTexts(IReadOnlyDictionary<string, string>? texts)
    {
        var result = new Dictionary<string, string>();
        foreach (var (key, value) in texts ?? new Dictionary<string, string>())
        {
            if (!MachineFormRules.TextKeys.Contains(key))
                throw new ArgumentException($"'{key}' is not a text of this certificate.");
            result[key] = Limit(value, key);
        }

        return result;
    }

    private static Dictionary<string, DateTimeOffset> ReadDates(IReadOnlyDictionary<string, DateOnly>? dates)
    {
        var result = new Dictionary<string, DateTimeOffset>();
        foreach (var (key, value) in dates ?? new Dictionary<string, DateOnly>())
        {
            if (!MachineFormRules.DateKeys.Contains(key))
                throw new ArgumentException($"'{key}' is not a date of this certificate.");
            result[key] = new DateTimeOffset(value.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        }

        return result;
    }

    private static Dictionary<string, DateOnly> ToDateOnly(IReadOnlyDictionary<string, DateTimeOffset> dates) =>
        dates.ToDictionary(pair => pair.Key, pair => DateOnly.FromDateTime(pair.Value.UtcDateTime));

    private static bool CanEditMachine(InspectionRequest request, MachineStatus status, Guid actorId, string role) =>
        status is MachineStatus.NotStarted or MachineStatus.Draft or MachineStatus.Returned &&
        request.Status is JobStatus.InProgress or JobStatus.CertificateReturned &&
        CanEdit(request, actorId, role);

    // The technical manager reviews the job as a whole, once every machine is submitted.
    private static bool CanReviewMachine(InspectionRequest request, MachineStatus status, Guid actorId, string role) =>
        IsTheReviewerOf(request, actorId, role) && status == MachineStatus.Submitted &&
        request.Status == JobStatus.CertificateSubmitted;

    private static bool CanDeliverJob(InspectionRequest request, Guid actorId, string role) =>
        role is "admin" or "technical_manager" || (role == "coordinator" && RequestAccess.CanManageQuotes(request, actorId, role));

    private static Dictionary<string, bool> ReadAnswers(IReadOnlyDictionary<string, bool>? answers)
    {
        var result = new Dictionary<string, bool>();
        foreach (var (key, value) in answers ?? new Dictionary<string, bool>())
        {
            if (!MachineFormRules.AnswerKeys.Contains(key))
                throw new ArgumentException($"'{key}' is not a question of this certificate.");
            result[key] = value;
        }

        return result;
    }

    private static string Limit(string value, string key) =>
        value.Length > MaxTextLength ? throw new ArgumentException($"'{key}' is too long.") : value.Trim();
}
