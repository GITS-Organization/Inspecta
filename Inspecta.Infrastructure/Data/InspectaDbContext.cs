using Inspecta.Domain.Entities;
using Inspecta.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Inspecta.Infrastructure.Data;

public sealed class InspectaDbContext(
    DbContextOptions<InspectaDbContext> options,
    CurrentTenant currentTenant) : DbContext(options)
{
    private bool IsTenantAdmin => currentTenant.IsAdmin;
    private Guid? TenantId => currentTenant.TenantId;

    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Client> Clients => Set<Client>();
    public DbSet<ClientContact> ClientContacts => Set<ClientContact>();
    public DbSet<Item> Items => Set<Item>();
    public DbSet<InspectionRequest> Requests => Set<InspectionRequest>();
    public DbSet<RequestItem> RequestItems => Set<RequestItem>();
    public DbSet<RequestEmail> RequestEmails => Set<RequestEmail>();
    public DbSet<ClientMailRule> ClientMailRules => Set<ClientMailRule>();
    public DbSet<CompanyProfile> CompanyProfiles => Set<CompanyProfile>();
    public DbSet<CompanyQuotationContent> CompanyQuotationContents => Set<CompanyQuotationContent>();
    public DbSet<QuotationNumberFormat> QuotationNumberFormats => Set<QuotationNumberFormat>();
    public DbSet<TakenQuotationNumber> TakenQuotationNumbers => Set<TakenQuotationNumber>();
    public DbSet<CompanyVerificationDomain> CompanyVerificationDomains => Set<CompanyVerificationDomain>();
    public DbSet<ClientReply> ClientReplies => Set<ClientReply>();
    public DbSet<OutboundEmail> OutboundEmails => Set<OutboundEmail>();
    public DbSet<RenewalReminder> RenewalReminders => Set<RenewalReminder>();
    public DbSet<RenewalReminderReply> RenewalReminderReplies => Set<RenewalReminderReply>();
    public DbSet<JobStatusHistory> JobStatusHistory => Set<JobStatusHistory>();
    public DbSet<Quote> Quotes => Set<Quote>();
    public DbSet<InspectionCertificate> Certificates => Set<InspectionCertificate>();
    public DbSet<CoordinatorEmailConfig> CoordinatorEmailConfigs => Set<CoordinatorEmailConfig>();
    public DbSet<QuotationDraft> QuotationDrafts => Set<QuotationDraft>();
    public DbSet<CertificateCounter> CertificateCounters => Set<CertificateCounter>();
    public DbSet<IssuedCertificateFile> IssuedCertificateFiles => Set<IssuedCertificateFile>();
    public DbSet<SignatureImage> SignatureImages => Set<SignatureImage>();
    public DbSet<JobReportFile> JobReportFiles => Set<JobReportFile>();
    public DbSet<ReviewComment> ReviewComments => Set<ReviewComment>();
    public DbSet<CertificateDelivery> CertificateDeliveries => Set<CertificateDelivery>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<ExecutiveTargets> ExecutiveTargets => Set<ExecutiveTargets>();
    public DbSet<InvoicePayment> InvoicePayments => Set<InvoicePayment>();
    public DbSet<InvoiceEvent> InvoiceEvents => Set<InvoiceEvent>();

    /// <summary>
    /// PostgreSQL ('timestamp with time zone') only accepts a DateTimeOffset with offset 0, and a mail Date header or an API date can carry any
    /// offset. Every DateTimeOffset of every entity is written as the same instant in UTC, so no entity can ever hit that error.
    /// </summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<UtcDateTimeOffsetConverter>();
        configurationBuilder.Properties<DateTimeOffset?>().HaveConversion<UtcDateTimeOffsetConverter>();
    }

    private sealed class UtcDateTimeOffsetConverter() : ValueConverter<DateTimeOffset, DateTimeOffset>(
        value => value.ToUniversalTime(),
        value => value);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // A company is the tenant itself, so it has no tenant filter: who may read it is decided by the services.
        var company = modelBuilder.Entity<Company>();
        company.HasKey(item => item.Id);
        company.Property(item => item.Name).HasMaxLength(Company.MaxNameLength).IsRequired();
        company.Property(item => item.SubscriptionStatus).HasConversion<string>().HasMaxLength(24);
        company.Property(item => item.KeepsBuiltInIdentity).HasDefaultValue(false);

        var user = modelBuilder.Entity<AppUser>();
        user.HasKey(item => item.Id);
        user.HasIndex(item => new { item.ManagerId, item.Role });
        user.HasQueryFilter(item => !item.IsDeleted);
        user.HasOne<AppUser>()
            .WithMany()
            .HasForeignKey(item => item.CreatedById)
            .OnDelete(DeleteBehavior.Restrict);
        user.Property(item => item.Email).HasMaxLength(320).IsRequired();
        user.HasIndex(item => item.Email).IsUnique();
        user.Property(item => item.FullName).HasMaxLength(200).IsRequired();
        user.Property(item => item.JobTitle).HasMaxLength(AppUser.MaxJobTitle);
        user.Property(item => item.PasswordHash).HasMaxLength(512).IsRequired();
        user.Property(item => item.Role).HasConversion<string>().HasMaxLength(32);
        user.Property(item => item.QualificationsJson).HasMaxLength(4000).IsRequired();
        user.Property(item => item.SubscriptionStatus).HasConversion<string>().HasMaxLength(24);
        user.Property(item => item.SignatureImageHash).HasMaxLength(64);

        // Pictures are found only by the hash a user or a certificate of the caller's own company holds.
        var signatureImage = modelBuilder.Entity<SignatureImage>();
        signatureImage.HasKey(item => item.Hash);
        signatureImage.Property(item => item.Hash).HasMaxLength(64);
        signatureImage.Property(item => item.Content).IsRequired();

        var refreshToken = modelBuilder.Entity<RefreshToken>();
        refreshToken.HasKey(item => item.Id);
        refreshToken.Property(item => item.TokenHash).HasMaxLength(64).IsRequired();
        refreshToken.HasIndex(item => item.TokenHash).IsUnique();
        refreshToken.HasIndex(item => new { item.UserId, item.FamilyId });
        refreshToken.HasQueryFilter(item => item.User != null && !item.User.IsDeleted);
        refreshToken.HasOne(item => item.User)
            .WithMany(item => item.RefreshTokens)
            .HasForeignKey(item => item.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        var client = modelBuilder.Entity<Client>();
        client.HasKey(item => item.Id);
        client.HasIndex(item => item.ManagerId);
        client.HasQueryFilter(item => IsTenantAdmin || TenantId != null && item.ManagerId == TenantId);
        client.Property(item => item.Name).HasMaxLength(200).IsRequired();
        client.HasMany(item => item.Contacts).WithOne().HasForeignKey(item => item.ClientId).OnDelete(DeleteBehavior.Cascade);
        client.HasMany(item => item.Requests).WithOne(item => item.Client)
            .HasForeignKey(item => item.ClientId).OnDelete(DeleteBehavior.Restrict);

        var contact = modelBuilder.Entity<ClientContact>();
        contact.HasKey(item => item.Id);
        contact.HasQueryFilter(value => IsTenantAdmin ||
            TenantId != null && value.Client != null && value.Client.ManagerId == TenantId);
        contact.Property(item => item.Name).HasMaxLength(200).IsRequired();
        contact.Property(item => item.Email).HasMaxLength(320);
        contact.HasOne(value => value.Client).WithMany(value => value.Contacts)
            .HasForeignKey(value => value.ClientId).OnDelete(DeleteBehavior.Cascade);

        var item = modelBuilder.Entity<Item>();
        item.ToTable("Items");
        item.HasKey(item => item.Id);
        item.Property(item => item.Name).HasMaxLength(200).IsRequired();
        item.Property(item => item.ItemType).HasConversion<string>().HasMaxLength(24);
        item.Property(item => item.InspectionStandard).HasMaxLength(200);
        item.Property(item => item.TestType).HasMaxLength(200);
        item.Property(item => item.Status).HasConversion<string>().HasMaxLength(24);
        item.Property(item => item.LastInspectionResult).HasConversion<string>().HasMaxLength(32);
        item.Property(item => item.LabelsJson).IsRequired();
        item.Property(item => item.DatesJson).IsRequired();
        item.Property(item => item.ChecklistJson).IsRequired();
        item.Property(item => item.AttachmentsJson).IsRequired();
        item.HasQueryFilter(value => IsTenantAdmin ||
            TenantId != null && value.Client != null && value.Client.ManagerId == TenantId);
        item.HasOne(value => value.Client).WithMany().HasForeignKey(value => value.ClientId).OnDelete(DeleteBehavior.Restrict);

        var request = modelBuilder.Entity<InspectionRequest>();
        request.HasKey(item => item.Id);
        request.HasIndex(item => new { item.ManagerId, item.Status, item.CreatedAt });
        request.HasIndex(item => item.CoordinatorId);
        request.Property(item => item.EmailFromName).HasMaxLength(500);
        request.HasOne(item => item.Email).WithOne(item => item.Request)
            .HasForeignKey<RequestEmail>(item => item.RequestId).OnDelete(DeleteBehavior.Cascade);
        request.HasQueryFilter(item => IsTenantAdmin || TenantId != null && item.ManagerId == TenantId);
        request.Property(item => item.ClientName).HasMaxLength(200).IsRequired();
        request.Property(item => item.Location).HasMaxLength(500).IsRequired();
        request.Property(item => item.Status).HasConversion<string>().HasMaxLength(32);
        request.Property(item => item.Source).HasConversion<string>().HasMaxLength(24);
        request.Property(item => item.Triage).HasConversion<string>().HasMaxLength(16);
        // Giving a request to an inspector as a man day changes its kind once: a send or an acceptance that read it before that is refused, not saved over it.
        // Only the kind is checked, so the daily work on a job never stops a colleague.
        request.Property(item => item.Kind).HasConversion<string>().HasMaxLength(16).HasDefaultValue(RequestKind.Standard).IsConcurrencyToken();
        request.HasIndex(item => new { item.Triage, item.CreatedAt });
        request.HasMany(item => item.Items).WithOne(item => item.Request).HasForeignKey(item => item.RequestId).OnDelete(DeleteBehavior.Cascade);
        request.HasMany(item => item.Certificates).WithOne(item => item.Request)
            .HasForeignKey(item => item.RequestId).OnDelete(DeleteBehavior.Cascade);
        request.HasMany(item => item.History).WithOne(item => item.Request).HasForeignKey(item => item.RequestId).OnDelete(DeleteBehavior.Cascade);
        request.HasOne(item => item.Client).WithMany(item => item.Requests)
            .HasForeignKey(item => item.ClientId).OnDelete(DeleteBehavior.Restrict);

        var requestItem = modelBuilder.Entity<RequestItem>();
        requestItem.HasKey(item => item.Id);
        requestItem.HasQueryFilter(value => IsTenantAdmin ||
            TenantId != null && value.Request != null && value.Request.ManagerId == TenantId);
        requestItem.Property(item => item.Name).HasMaxLength(200).IsRequired();
        requestItem.HasOne(value => value.Request).WithMany(value => value.Items)
            .HasForeignKey(value => value.RequestId).OnDelete(DeleteBehavior.Cascade);
        requestItem.HasOne<Item>().WithMany().HasForeignKey(item => item.EquipmentId).OnDelete(DeleteBehavior.SetNull);
        requestItem.HasIndex(item => item.DivisionGroupId);
        requestItem.HasMany(item => item.Certificates).WithOne(item => item.RequestItem)
            .HasForeignKey(item => item.RequestItemId).OnDelete(DeleteBehavior.Restrict);

        var requestEmail = modelBuilder.Entity<RequestEmail>();
        requestEmail.HasKey(item => item.Id);
        requestEmail.HasIndex(item => item.RequestId).IsUnique();
        requestEmail.HasIndex(item => new { item.CoordinatorId, item.MailboxUidValidity, item.MailboxUid }).IsUnique();
        requestEmail.HasQueryFilter(value => IsTenantAdmin ||
            TenantId != null && value.Request != null && value.Request.ManagerId == TenantId);
        requestEmail.HasOne<AppUser>().WithMany().HasForeignKey(item => item.CoordinatorId).OnDelete(DeleteBehavior.Restrict);
        requestEmail.Property(item => item.MailboxUidValidity).HasMaxLength(64).IsRequired();
        requestEmail.Property(item => item.MessageId).HasMaxLength(998);
        requestEmail.Property(item => item.InReplyTo).HasMaxLength(998);
        requestEmail.Property(item => item.FromAddress).HasMaxLength(320);
        requestEmail.Property(item => item.FromName).HasMaxLength(500);
        requestEmail.Property(item => item.Subject).HasMaxLength(998);

        var history = modelBuilder.Entity<JobStatusHistory>();
        history.HasKey(item => item.Id);
        history.HasQueryFilter(value => IsTenantAdmin ||
            TenantId != null && value.Request != null && value.Request.ManagerId == TenantId);
        history.Property(item => item.FromStatus).HasConversion<string>();
        history.Property(item => item.ToStatus).HasConversion<string>();
        history.HasIndex(item => new { item.RequestId, item.OccurredAt });
        history.HasOne(value => value.Request).WithMany(value => value.History)
            .HasForeignKey(value => value.RequestId).OnDelete(DeleteBehavior.Cascade);

        var reviewComment = modelBuilder.Entity<ReviewComment>();
        reviewComment.HasKey(item => item.Id);
        reviewComment.HasQueryFilter(value => IsTenantAdmin ||
            TenantId != null && value.Request != null && value.Request.ManagerId == TenantId);
        reviewComment.Property(item => item.Text).HasMaxLength(4000);
        reviewComment.Property(item => item.ReviewerName).HasMaxLength(200);
        reviewComment.HasIndex(item => new { item.RequestId, item.CreatedAt });
        reviewComment.HasOne(value => value.Request).WithMany(value => value.ReviewComments)
            .HasForeignKey(value => value.RequestId).OnDelete(DeleteBehavior.Cascade);

        var quote = modelBuilder.Entity<Quote>();
        quote.HasKey(item => item.Id);
        quote.HasQueryFilter(item => IsTenantAdmin ||
            TenantId != null && item.Request != null && item.Request.ManagerId == TenantId);
        // A quotation cannot be answered and replaced at the same moment: the first to save wins, the other is refused.
        quote.Property(item => item.Status).HasConversion<string>().HasMaxLength(24).IsConcurrencyToken();
        quote.Property(item => item.SupersededAt).IsConcurrencyToken();
        quote.Property(item => item.Type).HasConversion<string>().HasMaxLength(24);
        quote.Property(item => item.ContactName).HasMaxLength(200);
        quote.Property(item => item.Subject).HasMaxLength(Quote.MaxSubjectLength);
        quote.Property(item => item.HeaderTitle).HasMaxLength(Quote.MaxHeaderTitleLength);
        quote.Property(item => item.ClientPhone).HasMaxLength(Quote.MaxClientDetailLength);
        quote.Property(item => item.ClientEmail).HasMaxLength(Quote.MaxClientDetailLength);
        quote.Property(item => item.ClientAddress).HasMaxLength(Quote.MaxClientDetailLength);
        quote.Property(item => item.QuotationNumber).HasMaxLength(40);
        quote.Property(item => item.DiscountPercent).HasPrecision(5, 2);
        quote.Property(item => item.VatPercent).HasPrecision(5, 2);
        quote.Property(item => item.Currency).HasMaxLength(3).IsRequired().HasDefaultValue(Currencies.Default);
        quote.HasIndex(item => new { item.RequestId, item.Version }).IsUnique();
        quote.HasOne(item => item.Request).WithMany().HasForeignKey(item => item.RequestId).OnDelete(DeleteBehavior.Cascade);

        var invoice = modelBuilder.Entity<Invoice>();
        invoice.HasKey(item => item.Id);
        invoice.HasQueryFilter(item => IsTenantAdmin || TenantId != null && item.ManagerId == TenantId);
        invoice.HasIndex(item => item.QuoteId).IsUnique();
        invoice.HasIndex(item => item.RequestId);
        invoice.HasIndex(item => new { item.ManagerId, item.Stage });
        invoice.Property(item => item.Number).HasMaxLength(40).IsRequired();
        invoice.Property(item => item.ClientName).HasMaxLength(200).IsRequired();
        invoice.Property(item => item.QuotationReference).HasMaxLength(100);
        invoice.Property(item => item.Stage).HasConversion<string>().HasMaxLength(24);
        invoice.Property(item => item.DiscountPercent).HasPrecision(5, 2);
        invoice.Property(item => item.VatPercent).HasPrecision(5, 2);
        invoice.Property(item => item.Currency).HasMaxLength(3).IsRequired().HasDefaultValue(Currencies.Default);
        // Every rule method bumps it: two changes made at the same moment cannot both be saved.
        invoice.Property(item => item.RowVersion).IsConcurrencyToken();
        invoice.Ignore(item => item.PaidPiastres);
        invoice.Ignore(item => item.BalancePiastres);
        invoice.Ignore(item => item.PaymentState);
        invoice.HasMany(item => item.Payments).WithOne().HasForeignKey(payment => payment.InvoiceId).OnDelete(DeleteBehavior.Cascade);
        invoice.HasMany(item => item.Events).WithOne().HasForeignKey(entry => entry.InvoiceId).OnDelete(DeleteBehavior.Cascade);
        invoice.Navigation(item => item.Payments).UsePropertyAccessMode(PropertyAccessMode.Field);
        invoice.Navigation(item => item.Events).UsePropertyAccessMode(PropertyAccessMode.Field);

        var executiveTargets = modelBuilder.Entity<ExecutiveTargets>();
        executiveTargets.HasKey(item => item.ManagerId);
        executiveTargets.HasQueryFilter(item => IsTenantAdmin || TenantId != null && item.ManagerId == TenantId);

        var invoicePayment = modelBuilder.Entity<InvoicePayment>();
        invoicePayment.HasKey(item => item.Id);
        invoicePayment.HasQueryFilter(item => IsTenantAdmin || TenantId != null && item.ManagerId == TenantId);
        invoicePayment.HasIndex(item => item.InvoiceId);
        invoicePayment.HasIndex(item => new { item.ManagerId, item.PaidOn });
        invoicePayment.Property(item => item.Label).HasMaxLength(InvoicePayment.MaxLabelLength);
        invoicePayment.Property(item => item.Reason).HasMaxLength(InvoicePayment.MaxReasonLength);
        invoicePayment.Ignore(item => item.IsReversal);

        var invoiceEvent = modelBuilder.Entity<InvoiceEvent>();
        invoiceEvent.HasKey(item => item.Id);
        invoiceEvent.HasQueryFilter(item => IsTenantAdmin || TenantId != null && item.ManagerId == TenantId);
        invoiceEvent.HasIndex(item => item.InvoiceId);
        invoiceEvent.Property(item => item.Kind).HasConversion<string>().HasMaxLength(24);
        invoiceEvent.Property(item => item.Note).HasMaxLength(Invoice.MaxNoteLength);

        var certificate = modelBuilder.Entity<InspectionCertificate>();
        certificate.HasKey(item => item.Id);
        certificate.HasQueryFilter(item => IsTenantAdmin ||
            TenantId != null && item.Request != null && item.Request.ManagerId == TenantId);
        certificate.HasIndex(item => new { item.RequestId, item.RequestItemId }).IsUnique();
        certificate.Property(item => item.FunctionCheck).HasConversion<string>().HasMaxLength(24);
        certificate.Property(item => item.FinalResult).HasConversion<string>().HasMaxLength(32);
        certificate.Property(item => item.InspectorSignatureImageHash).HasMaxLength(64);
        certificate.Property(item => item.ReviewerSignatureImageHash).HasMaxLength(64);
        certificate.HasIndex(item => item.VerificationCode);
        certificate.HasIndex(item => item.CertificateNumber);

        var counter = modelBuilder.Entity<CertificateCounter>();
        counter.HasKey(item => item.Id);
        counter.HasIndex(item => new { item.ManagerId, item.Year }).IsUnique();
        // Two approvals taking the same number: the second save fails and takes the next one.
        counter.Property(item => item.LastNumber).IsConcurrencyToken();

        var issued = modelBuilder.Entity<IssuedCertificateFile>();
        issued.HasKey(item => item.Id);
        issued.HasQueryFilter(item => IsTenantAdmin || TenantId != null && item.ManagerId == TenantId);
        issued.HasIndex(item => item.CertificateId).IsUnique();
        issued.HasIndex(item => item.VerificationCode).IsUnique();
        issued.HasIndex(item => new { item.ManagerId, item.CertificateNumber }).IsUnique();
        issued.HasIndex(item => new { item.ClientId, item.IssuedAt });
        issued.HasIndex(item => item.EquipmentId);
        issued.HasIndex(item => new { item.ManagerId, item.IssuedAt });
        issued.Property(item => item.ClientName).HasMaxLength(200);
        issued.Property(item => item.ItemName).HasMaxLength(200);
        issued.Property(item => item.CertificateNumber).HasMaxLength(64);
        issued.Property(item => item.VerificationCode).HasMaxLength(64);
        issued.Property(item => item.QrData).HasMaxLength(512);
        issued.Property(item => item.PreparedBy).HasMaxLength(200);
        issued.Property(item => item.Result).HasConversion<string>().HasMaxLength(24);
        issued.Property(item => item.FileName).HasMaxLength(260);
        issued.Property(item => item.Sha256).HasMaxLength(64);
        issued.HasOne(item => item.Body).WithOne().HasForeignKey<IssuedCertificateContent>(body => body.IssuedCertificateFileId)
            .IsRequired().OnDelete(DeleteBehavior.Cascade);
        var issuedContent = modelBuilder.Entity<IssuedCertificateContent>();
        issuedContent.HasKey(item => item.IssuedCertificateFileId);
        issuedContent.ToTable("IssuedCertificateContents");
        issuedContent.Property(item => item.Bytes).IsRequired();
        // Only ever read through its file, which carries the team filter.

        // A report file of a job. The job owns it (deleted with it); the machine link is optional and is emptied when the machine leaves the job.
        var jobReport = modelBuilder.Entity<JobReportFile>();
        jobReport.HasKey(item => item.Id);
        jobReport.HasQueryFilter(item => IsTenantAdmin || TenantId != null && item.ManagerId == TenantId);
        jobReport.HasIndex(item => item.RequestId);
        jobReport.HasIndex(item => item.ExpiresAt);
        jobReport.HasIndex(item => item.ManagerId);
        jobReport.Property(item => item.UploadedByName).HasMaxLength(JobReportFile.MaxUploaderNameLength);
        jobReport.Property(item => item.FileName).HasMaxLength(JobReportFile.MaxFileNameLength);
        jobReport.Property(item => item.ContentType).HasMaxLength(JobReportFile.MaxContentTypeLength);
        jobReport.Property(item => item.Sha256).HasMaxLength(64);
        jobReport.HasOne<InspectionRequest>().WithMany().HasForeignKey(item => item.RequestId).OnDelete(DeleteBehavior.Cascade);
        jobReport.HasOne<RequestItem>().WithMany().HasForeignKey(item => item.RequestItemId).OnDelete(DeleteBehavior.SetNull);
        jobReport.HasOne(item => item.Body).WithOne().HasForeignKey<JobReportContent>(body => body.JobReportFileId)
            .IsRequired().OnDelete(DeleteBehavior.Cascade);
        var jobReportContent = modelBuilder.Entity<JobReportContent>();
        jobReportContent.HasKey(item => item.JobReportFileId);
        jobReportContent.ToTable("JobReportContents");
        jobReportContent.Property(item => item.Bytes).IsRequired();
        // Only ever read through its file, which carries the team filter.

        var delivery =modelBuilder.Entity<CertificateDelivery>();
        delivery.HasKey(item => item.Id);
        delivery.HasQueryFilter(item => IsTenantAdmin || TenantId != null && item.ManagerId == TenantId);
        delivery.HasIndex(item => item.RequestId);
        delivery.Property(item => item.ToAddress).HasMaxLength(320);
        delivery.Property(item => item.CcAddresses).HasMaxLength(2000);
        delivery.Ignore(item => item.Cc);
        delivery.Property(item => item.Subject).HasMaxLength(500);
        delivery.Property(item => item.MessageId).HasMaxLength(255);
        delivery.Property(item => item.AttachmentNames).HasMaxLength(CertificateDelivery.MaxAttachmentNamesLength);

        var emailConfig = modelBuilder.Entity<CoordinatorEmailConfig>();
        emailConfig.HasKey(item => item.CoordinatorId);
        emailConfig.HasIndex(item => item.TenantId);
        emailConfig.Property(item => item.ImapServer).HasMaxLength(255).IsRequired();
        emailConfig.Property(item => item.EmailUsername).HasMaxLength(320).IsRequired();
        emailConfig.Property(item => item.LastUidValidity).HasMaxLength(64);
        emailConfig.Property(item => item.SmtpServer).HasMaxLength(255);
        emailConfig.Property(item => item.EncryptedPassword).HasMaxLength(2048).IsRequired();
        // No length limit: a Microsoft refresh token is long, and encrypted it is longer still (a 2048 limit made saving a connection fail).
        emailConfig.Property(item => item.MicrosoftTenantId).HasMaxLength(64);
        emailConfig.Property(item => item.LastAuthError).HasMaxLength(500);
        emailConfig.Property(item => item.LastFailedStep).HasMaxLength(16);
        emailConfig.HasOne<AppUser>()
            .WithOne()
            .HasForeignKey<CoordinatorEmailConfig>(item => item.CoordinatorId)
            .OnDelete(DeleteBehavior.Cascade);

        var mailRule = modelBuilder.Entity<ClientMailRule>();
        mailRule.HasKey(item => item.Id);
        mailRule.HasIndex(item => new { item.ManagerId, item.Pattern }).IsUnique();
        mailRule.HasQueryFilter(item => IsTenantAdmin || TenantId != null && item.ManagerId == TenantId);
        mailRule.Property(item => item.Pattern).HasMaxLength(320).IsRequired();
        mailRule.Ignore(item => item.IsDomain);
        mailRule.HasOne<AppUser>().WithMany().HasForeignKey(item => item.CreatedById).OnDelete(DeleteBehavior.Restrict);
        mailRule.HasOne<Client>().WithMany().HasForeignKey(item => item.ClientId).OnDelete(DeleteBehavior.SetNull);

        // No query filter: the profile is always read by the manager id, and its logo is public (it is in the emails).
        var companyProfile = modelBuilder.Entity<CompanyProfile>();
        companyProfile.HasKey(item => item.Id);
        companyProfile.HasIndex(item => item.ManagerId).IsUnique();
        companyProfile.Ignore(item => item.Phones);
        companyProfile.Ignore(item => item.Emails);
        companyProfile.Property(item => item.Name).HasMaxLength(200).IsRequired();
        companyProfile.Property(item => item.CertificateTitle).HasMaxLength(200);
        companyProfile.Property(item => item.IssuerName).HasMaxLength(200);
        companyProfile.Property(item => item.Tagline).HasMaxLength(200);
        companyProfile.Property(item => item.Address).HasMaxLength(500).IsRequired();
        companyProfile.Property(item => item.PhonesJson).IsRequired();
        companyProfile.Property(item => item.EmailsJson).IsRequired();
        companyProfile.Property(item => item.Website).HasMaxLength(200).IsRequired();
        companyProfile.Property(item => item.SignerName).HasMaxLength(200);
        companyProfile.Property(item => item.UsesBuiltInDetails).HasDefaultValue(false);
        companyProfile.Property(item => item.PrimaryColor).HasMaxLength(7).IsRequired();
        companyProfile.Property(item => item.AccentColor).HasMaxLength(7).IsRequired();

        // No query filter, like the profile: it is always read by the company id, which the API takes from the caller (or the platform owner names).
        var quotationContent = modelBuilder.Entity<CompanyQuotationContent>();
        quotationContent.HasKey(item => item.CompanyId);
        quotationContent.Ignore(item => item.Terms);
        quotationContent.Ignore(item => item.BankAccounts);
        quotationContent.Ignore(item => item.Contacts);
        quotationContent.Ignore(item => item.Signatories);
        quotationContent.Property(item => item.TermsJson).IsRequired();
        quotationContent.Property(item => item.BankAccountsJson).IsRequired();
        quotationContent.Property(item => item.ContactsJson).IsRequired();

        var numberFormat = modelBuilder.Entity<QuotationNumberFormat>();
        numberFormat.HasKey(item => item.ManagerId);
        numberFormat.HasQueryFilter(item => IsTenantAdmin || TenantId != null && item.ManagerId == TenantId);
        numberFormat.Property(item => item.ManagerId).ValueGeneratedNever();
        numberFormat.Property(item => item.Pattern).HasMaxLength(Quote.MaxProposalNumberLength).IsRequired();

        // The primary key is the rule: one number, one request of the company, also when two people save at the same moment.
        var takenNumber = modelBuilder.Entity<TakenQuotationNumber>();
        takenNumber.HasKey(item => new { item.ManagerId, item.Key });
        takenNumber.HasQueryFilter(item => IsTenantAdmin || TenantId != null && item.ManagerId == TenantId);
        takenNumber.HasIndex(item => item.RequestId);
        takenNumber.Property(item => item.Key).HasMaxLength(Quote.MaxProposalNumberLength);
        takenNumber.Property(item => item.Number).HasMaxLength(Quote.MaxProposalNumberLength).IsRequired();

        // A company's own verification addresses. Tenant filter like the other company tables; the one lookup of "which company owns this host"
        // (the public page, and the check that a host is free) bypasses it on purpose in EfCompanyVerificationDomainRepository.
        var verificationDomain = modelBuilder.Entity<CompanyVerificationDomain>();
        verificationDomain.HasKey(item => item.Id);
        verificationDomain.HasQueryFilter(item => IsTenantAdmin || TenantId != null && item.ManagerId == TenantId);
        verificationDomain.HasIndex(item => item.Host).IsUnique();
        verificationDomain.HasIndex(item => item.ManagerId);
        verificationDomain.Property(item => item.Host).HasMaxLength(CompanyVerificationDomain.MaxHostLength).IsRequired();

        var clientReply = modelBuilder.Entity<ClientReply>();
        clientReply.HasKey(item => item.Id);
        clientReply.HasIndex(item => item.RequestId);
        clientReply.HasIndex(item => new { item.ManagerId, item.MessageId }).IsUnique();
        clientReply.HasQueryFilter(item => IsTenantAdmin || TenantId != null && item.ManagerId == TenantId);
        clientReply.Property(item => item.MessageId).HasMaxLength(998);
        clientReply.Property(item => item.InReplyTo).HasMaxLength(998);
        clientReply.Property(item => item.FromAddress).HasMaxLength(320);
        clientReply.Property(item => item.FromName).HasMaxLength(500);
        clientReply.Property(item => item.Subject).HasMaxLength(998);
        clientReply.HasOne<InspectionRequest>().WithMany().HasForeignKey(item => item.RequestId).OnDelete(DeleteBehavior.Cascade);

        var outboundEmail = modelBuilder.Entity<OutboundEmail>();
        outboundEmail.HasKey(item => item.Id);
        outboundEmail.HasIndex(item => new { item.QuoteId, item.Kind }).IsUnique();
        outboundEmail.HasIndex(item => item.RequestId);
        outboundEmail.HasQueryFilter(item => IsTenantAdmin || TenantId != null && item.ManagerId == TenantId);
        outboundEmail.Property(item => item.Kind).HasConversion<string>().HasMaxLength(16);
        outboundEmail.Property(item => item.Status).HasConversion<string>().HasMaxLength(16);
        outboundEmail.Property(item => item.ToAddress).HasMaxLength(320).IsRequired();
        outboundEmail.Property(item => item.ToName).HasMaxLength(500);
        outboundEmail.Property(item => item.FromAddress).HasMaxLength(320).IsRequired();
        outboundEmail.Property(item => item.FromName).HasMaxLength(500);
        outboundEmail.Property(item => item.CcAddresses).HasMaxLength(2000);
        outboundEmail.Property(item => item.Subject).HasMaxLength(998).IsRequired();
        outboundEmail.Property(item => item.MessageId).HasMaxLength(998).IsRequired();
        outboundEmail.Property(item => item.InReplyTo).HasMaxLength(998);
        outboundEmail.Property(item => item.AttachmentFileName).HasMaxLength(260);
        outboundEmail.Property(item => item.LastError).HasMaxLength(500);
        outboundEmail.Ignore(item => item.IsStalePending);
        outboundEmail.HasOne<Quote>().WithMany().HasForeignKey(item => item.QuoteId).OnDelete(DeleteBehavior.Cascade);
        outboundEmail.HasOne<InspectionRequest>().WithMany().HasForeignKey(item => item.RequestId).OnDelete(DeleteBehavior.Cascade);

        var renewalReminder = modelBuilder.Entity<RenewalReminder>();
        renewalReminder.HasKey(item => item.Id);
        renewalReminder.HasIndex(item => new { item.ManagerId, item.SendKey }).IsUnique();
        renewalReminder.HasIndex(item => new { item.ManagerId, item.ClientId, item.CreatedAt });
        renewalReminder.HasIndex(item => item.MessageId);
        renewalReminder.HasQueryFilter(item => IsTenantAdmin || TenantId != null && item.ManagerId == TenantId);
        renewalReminder.Property(item => item.Status).HasConversion<string>().HasMaxLength(16);
        renewalReminder.Property(item => item.ToAddress).HasMaxLength(320).IsRequired();
        renewalReminder.Property(item => item.ToName).HasMaxLength(500);
        renewalReminder.Property(item => item.FromAddress).HasMaxLength(320).IsRequired();
        renewalReminder.Property(item => item.FromName).HasMaxLength(500);
        renewalReminder.Property(item => item.Subject).HasMaxLength(998).IsRequired();
        renewalReminder.Property(item => item.MessageId).HasMaxLength(998).IsRequired();
        renewalReminder.Property(item => item.LastError).HasMaxLength(500);
        // Two clicks on the retry of a failed reminder: both read the same row, the first to save wins, the other is refused (the date of its last change is the token).
        renewalReminder.Property(item => item.UpdatedAt).IsConcurrencyToken();
        renewalReminder.Ignore(item => item.IsStalePending);
        renewalReminder.Ignore(item => item.State);
        renewalReminder.HasOne<Client>().WithMany().HasForeignKey(item => item.ClientId).OnDelete(DeleteBehavior.Restrict);
        renewalReminder.HasOne<InspectionRequest>().WithMany().HasForeignKey(item => item.RequestId).OnDelete(DeleteBehavior.SetNull);

        var renewalReply = modelBuilder.Entity<RenewalReminderReply>();
        renewalReply.HasKey(item => item.Id);
        renewalReply.HasIndex(item => item.ReminderId);
        renewalReply.HasIndex(item => new { item.ManagerId, item.MessageId }).IsUnique();
        renewalReply.HasQueryFilter(item => IsTenantAdmin || TenantId != null && item.ManagerId == TenantId);
        renewalReply.Property(item => item.MessageId).HasMaxLength(998);
        renewalReply.Property(item => item.InReplyTo).HasMaxLength(998);
        renewalReply.Property(item => item.FromAddress).HasMaxLength(320);
        renewalReply.Property(item => item.FromName).HasMaxLength(500);
        renewalReply.Property(item => item.Subject).HasMaxLength(998);
        renewalReply.HasOne<RenewalReminder>().WithMany().HasForeignKey(item => item.ReminderId).OnDelete(DeleteBehavior.Cascade);

        var quotationDraft = modelBuilder.Entity<QuotationDraft>();
        quotationDraft.HasKey(item => item.Id);
        quotationDraft.HasIndex(item => item.TenantId);
        quotationDraft.HasIndex(item => new
        {
            item.CoordinatorId,
            item.SourceUidValidity,
            item.SourceUid
        }).IsUnique();
        quotationDraft.HasQueryFilter(item =>
            IsTenantAdmin || TenantId != null && item.TenantId == TenantId);
        quotationDraft.Property(item => item.ClientName).HasMaxLength(200);
        quotationDraft.Property(item => item.Location).HasMaxLength(500);
        quotationDraft.Property(item => item.MachineDetails).HasMaxLength(4000);
        quotationDraft.Property(item => item.AmountPiastres);
        quotationDraft.Property(item => item.ValidUntil);
        quotationDraft.Property(item => item.RawEmailBody).IsRequired();
        quotationDraft.Property(item => item.EmailHtmlBody);
        quotationDraft.Property(item => item.SenderEmail).HasMaxLength(320);
        quotationDraft.Property(item => item.SenderName).HasMaxLength(500);
        quotationDraft.Property(item => item.EmailSubject).HasMaxLength(998);
        quotationDraft.Property(item => item.ToAddressesJson);
        quotationDraft.Property(item => item.CcAddressesJson);
        quotationDraft.Property(item => item.BccAddressesJson);
        quotationDraft.Property(item => item.ReplyToAddressesJson);
        quotationDraft.Property(item => item.AttachmentMetadataJson);
        quotationDraft.Property(item => item.EmailMessageId).HasMaxLength(998);
        quotationDraft.Property(item => item.InReplyTo).HasMaxLength(998);
        quotationDraft.Property(item => item.References);
        quotationDraft.Property(item => item.Status).HasConversion<string>().HasMaxLength(24);
        quotationDraft.Property(item => item.SourceUidValidity).HasMaxLength(64).IsRequired();
        quotationDraft.HasOne(item => item.Coordinator)
            .WithMany()
            .HasForeignKey(item => item.CoordinatorId)
            .OnDelete(DeleteBehavior.Restrict);

        // Every Guid key is created by the application. Left as "generated on add", EF treats a new entity that was added
        // through a tracked parent (a status history row, for example) as already existing and updates it instead of inserting.
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (entityType.FindPrimaryKey()?.Properties is [{ ClrType: var keyType } key] && keyType == typeof(Guid))
                key.ValueGenerated = ValueGenerated.Never;
        }
    }
}
