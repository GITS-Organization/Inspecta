using Inspecta.Domain.Enums;
using System.Text.Json;

namespace Inspecta.Domain.Entities;

/// <summary>
/// A quotation for an inspection request. It stays <see cref="QuoteStatus.Open"/> while it is prepared and
/// while it waits for the client (<see cref="SentAt"/> tells which), and is closed by an acceptance or rejection.
/// </summary>
public sealed class Quote
{
    public const int DefaultValidForDays = 14;
    public const int MaxValidForDays = 365;
    public const string DefaultPricingUnit = "Per Visit";
    public const int MaxProposalNumberLength = 64;
    public const int MaxSubjectLength = 200;
    public const int MaxHeaderTitleLength = 100;

    /// <summary>The most rows a quotation can have.</summary>
    public const int MaxRows = 100;

    public const int MaxHeadingLength = 60;

    /// <summary>The headings of the pricing table until the coordinator changes them. The currency and the amount always follow and keep their names.</summary>
    public static readonly IReadOnlyList<string> UsualHeadings = ["No.", "Description of service", "Unit", "Qty", "Unit price"];

    /// <summary>As long as a client's address, so a box filled in from the client's record can always be saved.</summary>
    public const int MaxClientDetailLength = Client.MaxAddressLength;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private Quote() { }

    public Guid Id { get; private set; }
    public Guid RequestId { get; private set; }
    public InspectionRequest? Request { get; private set; }
    public string? RequestNumber { get; private set; }
    public int Version { get; private set; }
    /// <summary>The total the client pays for (before VAT): the subtotal minus the discount. This is the price everything else reads.</summary>
    public long AmountPiastres { get; private set; }

    /// <summary>The total of all lines, before the discount.</summary>
    public long SubtotalPiastres { get; private set; }

    /// <summary>Percentage taken off the subtotal, 0 to 100 with at most two decimals. 0 means no discount.</summary>
    public decimal DiscountPercent { get; private set; }

    /// <summary>The amount the discount takes off, rounded to the piastre.</summary>
    public long DiscountPiastres => DiscountOf(SubtotalPiastres, DiscountPercent);

    public const decimal MaxDiscountPercent = 100m;

    /// <summary>The usual VAT rate: what the screen offers when the coordinator ticks "Add VAT". A new quotation starts with no VAT (0).</summary>
    public const decimal DefaultVatPercent = 14m;

    public const decimal MaxVatPercent = 100m;

    /// <summary>VAT in percent of <see cref="AmountPiastres"/> (the total after the discount), 0 to 100 with at most two decimals. 0 means no VAT.</summary>
    public decimal VatPercent { get; private set; }

    /// <summary>The VAT amount, rounded to the piastre. <see cref="AmountPiastres"/> itself stays before VAT.</summary>
    public long VatPiastres => VatOf(AmountPiastres, VatPercent);

    /// <summary>What the client pays with the VAT: the amount plus the VAT.</summary>
    public long TotalWithVatPiastres => AmountPiastres + VatPiastres;

    /// <summary>The VAT on an amount: <c>amount x percent / 100</c> rounded to the nearest piastre, a half going up.</summary>
    public static long VatOf(long amountPiastres, decimal percent) =>
        (long)Math.Round(amountPiastres * percent / 100m, 0, MidpointRounding.AwayFromZero);

    /// <summary>
    /// The discount on a subtotal: <c>subtotal x percent / 100</c> rounded to the nearest piastre, a half going up. The one place
    /// this is worked out, so the quotation, its response and its PDF show the same number.
    /// </summary>
    public static long DiscountOf(long subtotalPiastres, decimal percent) =>
        (long)Math.Round(subtotalPiastres * percent / 100m, 0, MidpointRounding.AwayFromZero);

    public int ValidForDays { get; private set; } = DefaultValidForDays;
    public DateTimeOffset ValidUntil { get; private set; }
    public QuoteType Type { get; private set; } = QuoteType.Offer;
    public QuoteStatus Status { get; private set; }
    public string? ClientName { get; private set; }

    /// <summary>Person the offer is addressed to (the "Attention" line of the PDF).</summary>
    public string? ContactName { get; private set; }

    /// <summary>
    /// What the offer is about, as the coordinator typed it (the "Subject" of the cover and of the cover letter). Empty until typed: the
    /// document then prints the subject worked out from the equipment types.
    /// </summary>
    public string? Subject { get; private set; }

    /// <summary>The short title printed in the header of every page of the proposal, typed separately from <see cref="Subject"/>. Empty: the subject is used.</summary>
    public string? HeaderTitle { get; private set; }

    /// <summary>
    /// The client's phone on the cover as the coordinator typed it for this quotation, one or more lines. Empty: the client's own is printed.
    /// </summary>
    public string? ClientPhone { get; private set; }

    /// <summary>The client's email on the cover, like <see cref="ClientPhone"/>.</summary>
    public string? ClientEmail { get; private set; }

    /// <summary>The client's address on the cover, like <see cref="ClientPhone"/>.</summary>
    public string? ClientAddress { get; private set; }

    /// <summary>Stable number shown on the cover, kept across revisions (for example <c>QT-2026-1A2B3C</c>).</summary>
    public string? QuotationNumber { get; private set; }
    public string? Message { get; private set; }
    public string? EquipmentSummary { get; private set; }
    public string? ClientReply { get; private set; }
    public string ItemsJson { get; private set; } = "[]";
    public string NotesJson { get; private set; } = "[]";

    /// <summary>
    /// The five headings of a freely written pricing table (an empty one is the usual heading). Null for a quotation whose lines follow the
    /// request's items: it keeps printing the way it always did.
    /// </summary>
    public string? PricingHeadingsJson { get; private set; }

    /// <summary>The one currency of every amount of this quotation (see <see cref="Currencies"/>).</summary>
    public string Currency { get; private set; } = Currencies.Default;
    public string ScopeJson { get; private set; } = "[]";
    public long? ClientCounterPricePiastres { get; private set; }
    public DateTimeOffset? ClientRespondedAt { get; private set; }
    public DateTimeOffset? SentAt { get; private set; }

    /// <summary>
    /// What the quotation printed from the company and the coordinator when it was sent (terms, bank accounts, contacts, the signature lines), as JSON.
    /// Set once by <see cref="Send"/> and never changed, so a sent quotation keeps printing what the client was sent. Empty for a quotation sent
    /// before this was kept, and for a draft.
    /// </summary>
    public string? CompanyContentJson { get; private set; }

    /// <summary>Set when a newer revision (a counter offer) replaced this sent quotation.</summary>
    public DateTimeOffset? SupersededAt { get; private set; }
    public DateTimeOffset? LastReminderAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public long ItemsTotalPiastres => GetItems().Aggregate(0L, (total, item) => checked(total + item.TotalPiastres));

    public bool IsSent => SentAt is not null;

    /// <summary>
    /// The placeholder of a job that never had a quotation (man day, contract client, direct certificate; see <see cref="CreateAccepted"/>):
    /// it is stamped as sent and answered at creation but has no items and nothing was ever emailed. A real sent quotation always has items.
    /// </summary>
    public bool IsPlaceholder => SentAt is not null && GetItems().Count == 0;

    /// <summary>The latest revision; older sent revisions are kept as history.</summary>
    public bool IsCurrent => SupersededAt is null;

    /// <summary>Items, prices and texts can only change while the quotation is open and not yet sent.</summary>
    public bool IsEditable => Status == QuoteStatus.Open && SentAt is null;

    /// <summary>A sent quotation the client did not answer within its validity period.</summary>
    public bool IsExpired => Status == QuoteStatus.Open && SentAt is not null && ValidUntil < DateTimeOffset.UtcNow;

    /// <summary>
    /// Reference printed on the document, for example <c>INT/417/2026 rev01</c>, typed by the coordinator while the quote is a draft. Empty until
    /// then: a new quotation gets no number of its own and cannot be sent without one. A revision continues the number of the one it replaces.
    /// </summary>
    public string ProposalNumber => RequestNumber ?? string.Empty;

    /// <summary>The coordinator has typed the quotation number (or it was carried over from the revision before).</summary>
    public bool HasProposalNumber => !string.IsNullOrWhiteSpace(RequestNumber);

    public IReadOnlyList<QuoteItem> GetItems() =>
        JsonSerializer.Deserialize<List<QuoteItem>>(ItemsJson, JsonOptions)
        ?? throw new JsonException("Quote items must be a JSON array.");

    public IReadOnlyList<string> GetNotes() =>
        JsonSerializer.Deserialize<List<string>>(NotesJson, JsonOptions)
        ?? throw new JsonException("Quote notes must be a JSON array.");

    public IReadOnlyList<string> GetScopeOfWork() =>
        JsonSerializer.Deserialize<List<string>>(ScopeJson, JsonOptions)
        ?? throw new JsonException("Quote scope of work must be a JSON array.");

    /// <summary>True when the coordinator writes the pricing table freely.</summary>
    public bool HasPricingTable => PricingHeadingsJson is not null;

    /// <summary>The five headings as they are printed, or null without a written table.</summary>
    public IReadOnlyList<string>? GetPricingHeadings() => PricingHeadingsJson is null
        ? null
        : (JsonSerializer.Deserialize<List<string>>(PricingHeadingsJson, JsonOptions) ?? throw new JsonException("Quote headings must be a JSON array."))
            .Select((heading, index) => heading.Length == 0 ? UsualHeadings[index] : heading)
            .ToArray();

    /// <summary>Items that still need a price before the quotation can be sent.</summary>
    public IReadOnlyList<QuoteItem> GetUnpricedItems() => GetItems().Where(item => !item.IsPriced).ToArray();

    public static Quote Create(
        Guid requestId,
        int version,
        long amountPiastres,
        DateTimeOffset validUntil,
        Guid createdBy,
        QuoteType type = QuoteType.Offer,
        string? requestNumber = null,
        string? clientName = null,
        string? message = null,
        string? equipmentSummary = null,
        long? subtotalPiastres = null,
        DateTimeOffset? createdAt = null,
        string? quotationNumber = null,
        string? contactName = null)
    {
        if (requestId == Guid.Empty || createdBy == Guid.Empty) throw new ArgumentException("Request and creator are required.");
        if (version < 1) throw new ArgumentOutOfRangeException(nameof(version));
        if (amountPiastres < 0) throw new ArgumentOutOfRangeException(nameof(amountPiastres));
        if (subtotalPiastres is < 0) throw new ArgumentOutOfRangeException(nameof(subtotalPiastres));
        if (validUntil <= DateTimeOffset.UtcNow) throw new ArgumentException("Quote expiry must be in the future.", nameof(validUntil));
        if (!Enum.IsDefined(type)) throw new ArgumentOutOfRangeException(nameof(type));

        var now = createdAt ?? DateTimeOffset.UtcNow;
        var id = Guid.NewGuid();
        var number = string.IsNullOrWhiteSpace(quotationNumber)
            ? $"QT-{now.Year}-{id.ToString("N")[..6].ToUpperInvariant()}"
            : quotationNumber.Trim();
        return new Quote
        {
            Id = id,
            RequestId = requestId,
            Version = version,
            QuotationNumber = number,
            ContactName = string.IsNullOrWhiteSpace(contactName) ? null : contactName.Trim(),
            // No number is made up: the coordinator types the company's own reference before sending.
            RequestNumber = string.IsNullOrWhiteSpace(requestNumber) ? null : requestNumber.Trim(),
            AmountPiastres = amountPiastres,
            SubtotalPiastres = subtotalPiastres ?? amountPiastres,
            ValidUntil = validUntil,
            Type = type,
            Status = QuoteStatus.Open,
            ClientName = clientName?.Trim(),
            Message = message?.Trim(),
            EquipmentSummary = equipmentSummary?.Trim(),
            CreatedBy = createdBy,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    /// <summary>
    /// The placeholder quotation of a job that never had one (a man day, or a certificate created directly): already accepted, with no
    /// items and no price, so the job shows in the quotation queue like any other. <paramref name="prefix"/> starts its number (MD, DC).
    /// </summary>
    public static Quote CreateAccepted(Guid requestId, Guid createdBy, string prefix, string? clientName = null, string? summary = null)
    {
        if (requestId == Guid.Empty || createdBy == Guid.Empty) throw new ArgumentException("Request and creator are required.");
        var now = DateTimeOffset.UtcNow;
        var id = Guid.NewGuid();
        var number = $"{prefix.Trim().ToUpperInvariant()}-{now.Year}-{id.ToString("N")[..6].ToUpperInvariant()}";
        return new Quote
        {
            Id = id,
            RequestId = requestId,
            Version = 1,
            QuotationNumber = number,
            RequestNumber = $"{number} rev01",
            AmountPiastres = 0,
            SubtotalPiastres = 0,
            VatPercent = 0m,
            ValidUntil = now.AddDays(DefaultValidForDays),
            Type = QuoteType.Offer,
            Status = QuoteStatus.Accepted,
            ClientName = clientName?.Trim(),
            EquipmentSummary = summary?.Trim(),
            SentAt = now,
            ClientRespondedAt = now,
            CreatedBy = createdBy,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public void SetDraftDetails(
        IEnumerable<QuoteItem> items,
        string? message,
        string? equipmentSummary,
        string? clientName = null,
        IEnumerable<string>? notes = null,
        IEnumerable<string>? scopeOfWork = null,
        int? validForDays = null,
        string? contactName = null)
    {
        EnsureEditable();
        ArgumentNullException.ThrowIfNull(items);
        var quoteItems = items
            .Select(item => item.Cells is not null ? item : QuoteItem.Create(
                item.RequestItemId, item.Type, item.Quantity, item.UnitPricePiastres, item.PricingUnit,
                item.Description, item.PrNumber))
            .ToArray();
        if (quoteItems.Length == 0)
            throw new ArgumentException("A quote must contain at least one item.", nameof(items));
        if (quoteItems.Length > MaxRows && quoteItems.Any(item => item.Cells is not null))
            throw new ArgumentException($"The table can have at most {MaxRows} rows.");
        if (clientName is not null && string.IsNullOrWhiteSpace(clientName))
            throw new ArgumentException("Client name cannot be empty.", nameof(clientName));
        if (validForDays is < 1 or > MaxValidForDays)
            throw new ArgumentOutOfRangeException(nameof(validForDays), $"Validity must be between 1 and {MaxValidForDays} days.");

        ItemsJson = JsonSerializer.Serialize(quoteItems, JsonOptions);
        Recalculate();
        Message = string.IsNullOrWhiteSpace(message) ? null : message.Trim();
        EquipmentSummary = equipmentSummary?.Trim();
        if (contactName is not null)
            ContactName = string.IsNullOrWhiteSpace(contactName) ? null : contactName.Trim();
        if (clientName is not null)
            ClientName = clientName.Trim();
        if (notes is not null)
            NotesJson = SerializeTexts(notes);
        if (scopeOfWork is not null)
            ScopeJson = SerializeTexts(scopeOfWork);
        if (validForDays is int days)
        {
            ValidForDays = days;
            ValidUntil = DateTimeOffset.UtcNow.AddDays(days);
        }

        UpdatedAt = DateTimeOffset.UtcNow;
    }

    /// <summary>
    /// Turns the lines into a freely written table with these five headings; a blank one prints the usual heading. Only while the quotation is a draft.
    /// </summary>
    public void SetPricingHeadings(IReadOnlyList<string?> headings)
    {
        EnsureEditable();
        PricingHeadingsJson = JsonSerializer.Serialize(CleanHeadings(headings), JsonOptions);
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    /// <summary>Checks the headings before anything else is changed: five of them, each at most <see cref="MaxHeadingLength"/> characters.</summary>
    public static void ValidatePricingHeadings(IReadOnlyList<string?> headings) => CleanHeadings(headings);

    private static string[] CleanHeadings(IReadOnlyList<string?> headings)
    {
        ArgumentNullException.ThrowIfNull(headings);
        if (headings.Count != UsualHeadings.Count)
            throw new ArgumentException($"The table has {UsualHeadings.Count} headings that can be changed.");
        return headings
            .Select((heading, index) => CleanTitle(heading ?? string.Empty, "A heading", MaxHeadingLength) is { } text && text != UsualHeadings[index] ? text : string.Empty)
            .ToArray();
    }

    /// <summary>Chooses the currency of the whole quotation (none given: EGP). The numbers stay as typed: nothing is converted. Only while it is a draft.</summary>
    public void SetCurrency(string? code)
    {
        EnsureEditable();
        Currency = Currencies.Require(code);
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    /// <summary>
    /// Sets the discount, in percent of the subtotal (0 removes it). Only while the quotation is a draft. The amount follows at once, and
    /// keeps following when the lines change.
    /// </summary>
    public void SetDiscount(decimal percent)
    {
        EnsureEditable();
        ValidateDiscount(percent);

        DiscountPercent = percent;
        Recalculate();
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    /// <summary>Checks a discount before anything else is changed: 0 to 100 percent, at most two decimals.</summary>
    public static void ValidateDiscount(decimal percent)
    {
        if (percent < 0m || percent > MaxDiscountPercent)
            throw new ArgumentOutOfRangeException(nameof(percent), $"The discount must be between 0 and {MaxDiscountPercent} percent.");
        if (decimal.Round(percent, 2) != percent)
            throw new ArgumentException("The discount can have at most two decimals.", nameof(percent));
    }

    /// <summary>Sets the VAT in percent (0 switches it off). Only while the quotation is a draft; the amount before VAT does not change.</summary>
    public void SetVat(decimal percent)
    {
        EnsureEditable();
        ValidateVat(percent);

        VatPercent = percent;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    /// <summary>Checks a VAT before anything else is changed: 0 to 100 percent, at most two decimals.</summary>
    public static void ValidateVat(decimal percent)
    {
        if (percent < 0m || percent > MaxVatPercent)
            throw new ArgumentOutOfRangeException(nameof(percent), $"The VAT must be between 0 and {MaxVatPercent} percent.");
        if (decimal.Round(percent, 2) != percent)
            throw new ArgumentException("The VAT can have at most two decimals.", nameof(percent));
    }

    // The subtotal follows the lines; the amount is the subtotal less the discount.
    private void Recalculate()
    {
        SubtotalPiastres = ItemsTotalPiastres;
        AmountPiastres = SubtotalPiastres - DiscountOf(SubtotalPiastres, DiscountPercent);
    }

    /// <summary>Changes the reference printed on the document. Only while the quotation is a draft.</summary>
    public void SetProposalNumber(string proposalNumber)
    {
        EnsureEditable();
        var value = proposalNumber?.Trim();
        if (string.IsNullOrEmpty(value))
            throw new ArgumentException("Proposal number cannot be empty.", nameof(proposalNumber));
        if (value.Length > MaxProposalNumberLength)
            throw new ArgumentException($"Proposal number cannot be longer than {MaxProposalNumberLength} characters.", nameof(proposalNumber));
        if (value.Any(char.IsControl))
            throw new ArgumentException("Proposal number cannot contain control characters.", nameof(proposalNumber));

        RequestNumber = value;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    /// <summary>
    /// Sets what the coordinator types for the document: the subject and the short title of the page header. A value left out (<c>null</c>)
    /// keeps the current one; an empty one clears it, so the document prints the automatic subject again. Only while the quotation is a draft.
    /// </summary>
    public void SetTitles(string? subject, string? headerTitle)
    {
        EnsureEditable();
        var cleanSubject = subject is null ? Subject : CleanTitle(subject, "The subject", MaxSubjectLength);
        var cleanHeader = headerTitle is null ? HeaderTitle : CleanTitle(headerTitle, "The header title", MaxHeaderTitleLength);
        Subject = cleanSubject;
        HeaderTitle = cleanHeader;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    /// <summary>
    /// The client's details typed for the cover of this quotation. <c>null</c> keeps what is there; an empty text clears it, and the client's own
    /// is printed again.
    /// </summary>
    public void SetClientDetails(string? phone, string? email, string? address)
    {
        EnsureEditable();
        var cleanPhone = phone is null ? ClientPhone : CleanLines(phone, "The client's phone", MaxClientDetailLength);
        var cleanEmail = email is null ? ClientEmail : CleanLines(email, "The client's email", MaxClientDetailLength);
        var cleanAddress = address is null ? ClientAddress : CleanLines(address, "The client's address", MaxClientDetailLength);
        ClientPhone = cleanPhone;
        ClientEmail = cleanEmail;
        ClientAddress = cleanAddress;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    /// <summary>A revision starts with the titles and the client's details typed for the quotation it replaces.</summary>
    public void CopyCoverFrom(Quote previous)
    {
        ArgumentNullException.ThrowIfNull(previous);
        EnsureEditable();
        Subject = previous.Subject;
        HeaderTitle = previous.HeaderTitle;
        ClientPhone = previous.ClientPhone;
        ClientEmail = previous.ClientEmail;
        ClientAddress = previous.ClientAddress;
    }

    // The text may take several lines; blank ones are dropped. A tab or another control character, which a pasted address may bring, is a space.
    private static string? CleanLines(string value, string field, int maxLength)
    {
        var lines = value.Split('\n')
            .Select(line => string.Join(' ', string.Concat(line.Select(letter => char.IsControl(letter) ? ' ' : letter)).Split(' ', StringSplitOptions.RemoveEmptyEntries)))
            .Where(line => line.Length > 0);
        var text = string.Join('\n', lines);
        if (text.Length > maxLength) throw new ArgumentException($"{field} cannot be longer than {maxLength} characters.");
        return text.Length == 0 ? null : text;
    }

    private static string? CleanTitle(string value, string field, int maxLength)
    {
        var text = value.Trim();
        if (text.Length == 0) return null;
        if (text.Length > maxLength) throw new ArgumentException($"{field} cannot be longer than {maxLength} characters.");
        if (text.Any(char.IsControl)) throw new ArgumentException($"{field} cannot contain control characters.");
        return text;
    }

    /// <summary>Marks a sent, still open quotation as replaced by a newer revision (a counter offer).</summary>
    public void Supersede()
    {
        if (Status != QuoteStatus.Open || SentAt is null || SupersededAt is not null)
            throw new InvalidOperationException("Only the current open quote that was sent can be replaced by a new revision.");

        SupersededAt = DateTimeOffset.UtcNow;
        UpdatedAt = SupersededAt.Value;
    }

    /// <summary>
    /// Marks a quotation the client refused as replaced by the next one: a man day goes on after a refusal, so it can get another quotation. What the
    /// client answered, and when, is kept.
    /// </summary>
    public void SupersedeRefused()
    {
        if (Status != QuoteStatus.Rejected || SentAt is null || SupersededAt is not null)
            throw new InvalidOperationException("Only the current quotation that the client refused can be replaced this way.");

        SupersededAt = DateTimeOffset.UtcNow;
        UpdatedAt = SupersededAt.Value;
    }

    /// <summary>The reason kept on a man day's draft that nobody needs to send.</summary>
    public const string NotNeededReason = "No quotation needed.";

    /// <summary>A draft that was closed because the man day needs no quotation; it was never sent.</summary>
    public bool IsNotNeeded => Status == QuoteStatus.Rejected && SentAt is null && ClientReply == NotNeededReason;

    /// <summary>A quotation is wanted after all: the draft closed as not needed goes on with its rows and its number.</summary>
    public void OpenAgain()
    {
        if (!IsNotNeeded || SupersededAt is not null)
            throw new InvalidOperationException("Only a draft that was closed as not needed can be opened again.");
        Status = QuoteStatus.Open;
        ClientReply = null;
        ClientRespondedAt = null;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    /// <summary>The placeholder steps aside (version 0) for the real quotations of a man day, which count from 1; the job stays in the queue through it.</summary>
    public void StandBeside()
    {
        if (!IsPlaceholder) throw new InvalidOperationException("Only the placeholder of a job can stand beside its quotation.");
        Version = 0;
    }

    /// <summary>The client accepted the real quotation of a man day: it takes the place of the placeholder in the queue.</summary>
    public void GiveWayTo(Quote accepted)
    {
        ArgumentNullException.ThrowIfNull(accepted);
        if (!IsPlaceholder) throw new InvalidOperationException("Only the placeholder of a job can give way to its quotation.");
        if (accepted.Status != QuoteStatus.Accepted) throw new InvalidOperationException("The placeholder gives way only to an accepted quotation.");
        SupersededAt = DateTimeOffset.UtcNow;
        UpdatedAt = SupersededAt.Value;
    }

    /// <summary>
    /// Proposal number for the next revision: keeps the reference and adds one to the trailing <c>revNN</c> the coordinator typed (rev03 becomes
    /// rev04); a number without one gets <c>rev</c> plus <paramref name="version"/>. Without a number to continue there is none: the coordinator
    /// types it.
    /// </summary>
    public static string? NextRevisionNumber(string? previousNumber, int version)
    {
        if (string.IsNullOrWhiteSpace(previousNumber)) return null;
        var match = System.Text.RegularExpressions.Regex.Match(
            previousNumber, @"^(?<base>.*?)\s*rev(?<n>\d{1,6})\s*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase,
            TimeSpan.FromMilliseconds(100));
        var next = match.Success ? int.Parse(match.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture) + 1 : version;
        var reference = match.Success ? match.Groups["base"].Value.Trim() : previousNumber.Trim();
        var suffix = $"rev{next:D2}";
        var number = reference.Length == 0 ? suffix : $"{reference} {suffix}";
        return number.Length > MaxProposalNumberLength ? null : number;
    }

    /// <summary>Marks the quotation as sent to the client. Every item must be priced. <paramref name="companyContentJson"/> is what the PDF was drawn with (see <see cref="CompanyContentJson"/>).</summary>
    public void Send(string? companyContentJson = null)
    {
        EnsureEditable();
        if (!HasProposalNumber)
            throw new InvalidOperationException("Enter the quotation number before the quote is sent.");
        if (GetItems().Count == 0)
            throw new InvalidOperationException("A quote must contain at least one item before it is sent.");
        if (GetUnpricedItems().Count > 0)
            throw new InvalidOperationException("Every item must have a price before the quote is sent.");
        if (HasPricingTable && (SubtotalPiastres == 0 || GetItems().Any(item => item.Description is null)))
            throw new InvalidOperationException("Every row must have a description, and the total must be above zero, before the quote is sent.");
        if (SubtotalPiastres != ItemsTotalPiastres || AmountPiastres != SubtotalPiastres - DiscountPiastres)
            throw new InvalidOperationException("Quote total must match its line items less the discount.");

        SentAt = DateTimeOffset.UtcNow;
        CompanyContentJson = string.IsNullOrWhiteSpace(companyContentJson) ? null : companyContentJson;
        ValidUntil = SentAt.Value.AddDays(ValidForDays);
        UpdatedAt = SentAt.Value;
    }

    /// <summary>Closes a sent quotation as accepted or rejected.</summary>
    public void RecordClientDecision(QuoteStatus decision, string? note = null)
    {
        if (Status != QuoteStatus.Open || SentAt is null || SupersededAt is not null)
            throw new InvalidOperationException("Only the current open quote that was sent can receive a decision.");
        if (decision is not (QuoteStatus.Accepted or QuoteStatus.Rejected))
            throw new ArgumentException("Decision must be accepted or rejected.", nameof(decision));
        if (decision == QuoteStatus.Rejected && string.IsNullOrWhiteSpace(note))
            throw new ArgumentException("A rejection reason is required.", nameof(note));

        Status = decision;
        ClientReply = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        ClientRespondedAt = DateTimeOffset.UtcNow;
        UpdatedAt = ClientRespondedAt.Value;
    }

    /// <summary>Closes the quotation as rejected by us, whether or not it was sent. The reason is required.</summary>
    public void Reject(string reason)
    {
        if (Status != QuoteStatus.Open || SupersededAt is not null)
            throw new InvalidOperationException("Only the current open quote can be rejected.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("A rejection reason is required.", nameof(reason));

        Status = QuoteStatus.Rejected;
        ClientReply = reason.Trim();
        ClientRespondedAt = DateTimeOffset.UtcNow;
        UpdatedAt = ClientRespondedAt.Value;
    }

    public void RecordReminder(DateTimeOffset? sentAt = null)
    {
        if (Status != QuoteStatus.Open || SentAt is null)
            throw new InvalidOperationException("Only an open quote that was sent can be reminded.");
        LastReminderAt = sentAt ?? DateTimeOffset.UtcNow;
        UpdatedAt = LastReminderAt.Value;
    }

    private void EnsureEditable()
    {
        if (!IsEditable)
            throw new InvalidOperationException("Only an open quote that was not sent can be edited.");
    }

    private static string SerializeTexts(IEnumerable<string> values) =>
        JsonSerializer.Serialize(
            values.Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value.Trim()).ToArray(),
            JsonOptions);
}
