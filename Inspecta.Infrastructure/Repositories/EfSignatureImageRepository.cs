using Inspecta.Application.Interfaces;
using Inspecta.Domain.Entities;
using Inspecta.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Inspecta.Infrastructure.Repositories;

public sealed class EfSignatureImageRepository(InspectaDbContext dbContext) : ISignatureImageRepository
{
    public async Task AddIfMissingAsync(SignatureImage image, CancellationToken cancellationToken = default)
    {
        if (await dbContext.SignatureImages.AnyAsync(value => value.Hash == image.Hash, cancellationToken)) return;
        dbContext.SignatureImages.Add(image);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<byte[]?> FindAsync(string hash, CancellationToken cancellationToken = default) =>
        await dbContext.SignatureImages.AsNoTracking().Where(value => value.Hash == hash).Select(value => value.Content)
            .SingleOrDefaultAsync(cancellationToken);
}
