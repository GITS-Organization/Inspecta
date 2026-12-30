using Inspecta.Application.Interfaces;
using Inspecta.Domain.Entities;
using Inspecta.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Inspecta.Infrastructure.Repositories;

public sealed class EfQuotationNumberRepository(InspectaDbContext dbContext) : IQuotationNumberRepository
{
    public Task<QuotationNumberFormat?> GetFormatAsync(Guid companyId, CancellationToken cancellationToken = default) =>
        dbContext.QuotationNumberFormats.SingleOrDefaultAsync(format => format.ManagerId == companyId, cancellationToken);

    public async Task SaveFormatAsync(QuotationNumberFormat format, CancellationToken cancellationToken = default)
    {
        if (dbContext.Entry(format).State == EntityState.Detached) dbContext.QuotationNumberFormats.Add(format);
        foreach (var number in await dbContext.TakenQuotationNumbers.Where(item => item.ManagerId == format.ManagerId).ToListAsync(cancellationToken))
            number.PlaceIn(format);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<TakenNumberRow>> ListAsync(Guid companyId, CancellationToken cancellationToken = default) =>
        await dbContext.TakenQuotationNumbers.AsNoTracking().Where(item => item.ManagerId == companyId)
            .Select(item => new TakenNumberRow(item.Number, item.TakenById, item.TakenAt, item.Sequence, item.SequenceYear))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<TakenQuotationNumber>> ListOfRequestAsync(Guid companyId, Guid requestId, CancellationToken cancellationToken = default) =>
        await dbContext.TakenQuotationNumbers.Where(item => item.ManagerId == companyId && item.RequestId == requestId).ToListAsync(cancellationToken);

    public Task<TakenQuotationNumber?> FindAsync(Guid companyId, string key, CancellationToken cancellationToken = default) =>
        dbContext.TakenQuotationNumbers.AsNoTracking().SingleOrDefaultAsync(item => item.ManagerId == companyId && item.Key == key, cancellationToken);

    public void Add(TakenQuotationNumber number) => dbContext.TakenQuotationNumbers.Add(number);

    public void Remove(TakenQuotationNumber number) => dbContext.TakenQuotationNumbers.Remove(number);

    public async Task<bool> TrySaveAsync(TakenQuotationNumber? added, CancellationToken cancellationToken = default)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException) when (added is not null)
        {
            // The primary key refused it: the other save took the number first. Any other reason is a real error.
            if (await FindAsync(added.ManagerId, added.Key, cancellationToken) is null) throw;
            // The next attempt works out again what to add and what to leave: the other save may have been this same quotation.
            foreach (var entry in dbContext.ChangeTracker.Entries<TakenQuotationNumber>().ToList()) entry.State = EntityState.Detached;
            return false;
        }
    }
}
