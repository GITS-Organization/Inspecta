using Inspecta.Domain.Entities;

namespace Inspecta.Application.Interfaces;

/// <summary>A taken number as the lists need it.</summary>
public sealed record TakenNumberRow(string Number, Guid? TakenById, DateTimeOffset TakenAt, int? Sequence, int? SequenceYear);

/// <summary>The quotation numbers of a company. Everything is asked for by company id.</summary>
public interface IQuotationNumberRepository
{
    Task<QuotationNumberFormat?> GetFormatAsync(Guid companyId, CancellationToken cancellationToken = default);

    /// <summary>Saves the format and finds the place of every number already taken in it, in one save.</summary>
    Task SaveFormatAsync(QuotationNumberFormat format, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TakenNumberRow>> ListAsync(Guid companyId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<TakenQuotationNumber>> ListOfRequestAsync(Guid companyId, Guid requestId, CancellationToken cancellationToken = default);
    Task<TakenQuotationNumber?> FindAsync(Guid companyId, string key, CancellationToken cancellationToken = default);

    /// <summary>Added to the current unit of work: saved together with the quotation.</summary>
    void Add(TakenQuotationNumber number);
    void Remove(TakenQuotationNumber number);

    /// <summary>
    /// Saves the unit of work. <c>false</c> when somebody took <paramref name="added"/> at the same moment: nothing was saved then, the
    /// numbers added or removed are forgotten, the other changes are still waiting, and another number can be staged.
    /// </summary>
    Task<bool> TrySaveAsync(TakenQuotationNumber? added, CancellationToken cancellationToken = default);
}
