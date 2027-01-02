using Inspecta.Application.Interfaces;
using Inspecta.Domain.Entities;
using Inspecta.Domain.Enums;
using Inspecta.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Inspecta.Infrastructure.Repositories;

public sealed class EfQuoteRepository(InspectaDbContext dbContext) : IQuoteRepository
{
    public async Task AddAsync(Quote quote, CancellationToken cancellationToken = default)
    {
        dbContext.Quotes.Add(quote);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public Task<Quote?> GetByIdAsync(Guid quoteId, CancellationToken cancellationToken = default) =>
        dbContext.Quotes.SingleOrDefaultAsync(quote => quote.Id == quoteId, cancellationToken);

    public async Task<IReadOnlyList<Quote>> ListForRequestAsync(Guid requestId, CancellationToken cancellationToken = default) =>
        await dbContext.Quotes.AsNoTracking().Where(quote => quote.RequestId == requestId)
            .OrderBy(quote => quote.Version).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Quote>> ListAsync(QuoteListFilter filter, CancellationToken cancellationToken = default)
    {
        var query = dbContext.Quotes.AsNoTracking()
            .Include(quote => quote.Request).ThenInclude(request => request!.Items)
            .AsSplitQuery()
            .Where(quote => quote.Request != null);
        if (filter.CoordinatorId is Guid coordinatorId)
            query = query.Where(quote => quote.Request!.CoordinatorId == coordinatorId);
        if (filter.ManagerId is Guid managerId) query = query.Where(quote => quote.Request!.ManagerId == managerId);
        if (filter.InspectorId is Guid inspectorId) query = query.Where(quote => quote.Request!.InspectorId == inspectorId);
        if (filter.ReviewerId is Guid reviewerId) query = query.Where(quote => quote.Request!.ReviewerId == reviewerId);
        if (filter.Assigned is true) query = query.Where(quote => quote.Request!.InspectorId != null);
        if (filter.Assigned is false) query = query.Where(quote => quote.Request!.InspectorId == null);
        if (filter.RequestStatuses is { Count: > 0 } statuses)
        {
            var allowed = statuses.ToArray();
            query = query.Where(quote => allowed.Contains(quote.Request!.Status));
        }
        if (filter.CurrentOnly) query = query.Where(quote => quote.SupersededAt == null);
        if (filter.LeaveOutStandIns) query = query.Where(quote => quote.Version != 0);
        if (filter.CreatedFrom is { } createdFrom) query = query.Where(quote => quote.CreatedAt >= createdFrom);
        if (filter.CreatedUntil is { } createdUntil) query = query.Where(quote => quote.CreatedAt < createdUntil);
        if (filter.Open is true) query = query.Where(quote => quote.Status == QuoteStatus.Open);
        if (filter.Open is false) query = query.Where(quote => quote.Status != QuoteStatus.Open);
        if (filter.Sent is true) query = query.Where(quote => quote.SentAt != null);
        if (filter.Sent is false) query = query.Where(quote => quote.SentAt == null);
        if (filter.Accepted is true) query = query.Where(quote => quote.Status == QuoteStatus.Accepted);
        if (filter.Accepted is false) query = query.Where(quote => quote.Status == QuoteStatus.Rejected);
        if (filter.Search is { Length: > 0 } search)
        {
            var escaped = search.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
            var pattern = "%" + escaped + "%";
            query = query.Where(quote =>
                (quote.ClientName != null && EF.Functions.ILike(quote.ClientName, pattern)) ||
                (quote.QuotationNumber != null && EF.Functions.ILike(quote.QuotationNumber, pattern)) ||
                (quote.RequestNumber != null && EF.Functions.ILike(quote.RequestNumber, pattern)) ||
                EF.Functions.ILike(quote.Request!.Location, pattern));
        }

        return await query
            .OrderByDescending(quote => quote.UpdatedAt)
            .ThenBy(quote => quote.Id)
            .Skip(filter.Skip)
            .Take(filter.Take)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<CertificateState>>> ListCertificateStatesAsync(
        IReadOnlyCollection<Guid> requestIds, CancellationToken cancellationToken = default)
    {
        if (requestIds.Count == 0) return new Dictionary<Guid, IReadOnlyList<CertificateState>>();
        var ids = requestIds.ToArray();
        var rows = await dbContext.Certificates.AsNoTracking()
            .Where(certificate => ids.Contains(certificate.RequestId))
            .Select(certificate => new { certificate.RequestId, certificate.RequestItemId, certificate.SubmittedAt, certificate.ReviewedAt, certificate.CertificateNumber, certificate.SentAt })
            .ToListAsync(cancellationToken);
        return rows
            .GroupBy(row => row.RequestId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<CertificateState>)group
                    .Select(row => new CertificateState(row.RequestId, row.RequestItemId, row.SubmittedAt, row.ReviewedAt, row.CertificateNumber, row.SentAt))
                    .ToArray());
    }

    public Task SaveAsync(CancellationToken cancellationToken = default) => dbContext.SaveChangesAsync(cancellationToken);
}