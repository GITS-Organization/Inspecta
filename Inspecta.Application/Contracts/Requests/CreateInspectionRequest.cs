using System.ComponentModel.DataAnnotations;

namespace Inspecta.Application.Contracts.Requests;

/// <summary>Payload for creating an inspection request from an email or coordinator entry.</summary>
public sealed record CreateInspectionRequest
{
    public Guid? ClientId { get; init; }

    /// <summary>The technical manager who will review the certificates. Left out: the company's default reviewer.</summary>
    public Guid? ReviewerId { get; init; }

    /// <summary>Technical manager owner; honored only for Admin requests.</summary>
    public Guid? ManagerId { get; init; }

    [Required, MaxLength(200)]
    public required string ClientName { get; init; }

    [Required, MaxLength(500)]
    public required string Location { get; init; }

    [MaxLength(500)]
    public string? Subject { get; init; }

    [MaxLength(256)]
    public string? EmailThreadId { get; init; }

    public DateTimeOffset? PreferredDate { get; init; }
    public string? AccessNotes { get; init; }

    /// <summary>The machines to inspect. May be empty when the request asks for a man day instead (<see cref="ManDayDays"/>).</summary>
    public IReadOnlyList<CreateRequestItem> Items { get; init; } = [];

    /// <summary>
    /// Days of one inspector (a man day) the quotation sells, next to the machines or instead of them, 1 to 365. A request needs at least one
    /// machine or a man day.
    /// </summary>
    [Range(0, 365)]
    public int? ManDayDays { get; init; }
}

/// <summary>One item requested for inspection.</summary>
public sealed record CreateRequestItem
{
    [Required, MaxLength(200)]
    public required string Name { get; init; }

    [Range(1, 10000)]
    public int Quantity { get; init; } = 1;

    public Guid? EquipmentId { get; init; }
    public string? Type { get; init; }
    public string? Capacity { get; init; }
    public string? SerialNumber { get; init; }

    /// <summary>Where the equipment sits on site, when different from the client location.</summary>
    [MaxLength(500)]
    public string? Location { get; init; }
    [MaxLength(4000)]
    public string? IssueDescription { get; init; }
}