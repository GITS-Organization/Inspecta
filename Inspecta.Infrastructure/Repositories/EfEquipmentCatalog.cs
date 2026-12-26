using Inspecta.Application.Interfaces;
using Inspecta.Domain.Entities;
using Inspecta.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Inspecta.Infrastructure.Repositories;

public sealed class EfEquipmentCatalog(InspectaDbContext dbContext) : IEquipmentCatalog
{
    public Task<Client?> FindClientByNameAsync(Guid managerId, string name, CancellationToken cancellationToken = default)
    {
        var lowered = name.Trim().ToLower();
        return dbContext.Clients.FirstOrDefaultAsync(
            client => client.ManagerId == managerId && client.ArchivedAt == null && client.Name.ToLower() == lowered,
            cancellationToken);
    }

    public async Task<Item?> FindEquipmentAsync(
        Guid clientId,
        string name,
        string? serialNumber,
        string? capacity,
        CancellationToken cancellationToken = default)
    {
        var lowered = name.Trim().ToLower();
        var candidates = await dbContext.Items
            .Where(item => item.ClientId == clientId && item.ArchivedAt == null && item.Name.ToLower() == lowered)
            .ToListAsync(cancellationToken);
        return candidates.FirstOrDefault(item =>
            Same(item.SerialNumber, serialNumber) && Same(item.Capacity, capacity));
    }

    public async Task<IReadOnlyDictionary<Guid, Guid>> GetEquipmentOwnersAsync(
        IReadOnlyCollection<Guid> equipmentIds,
        CancellationToken cancellationToken = default) =>
        equipmentIds.Count == 0
            ? new Dictionary<Guid, Guid>()
            : await dbContext.Items
                .Where(item => equipmentIds.Contains(item.Id))
                .ToDictionaryAsync(item => item.Id, item => item.ClientId, cancellationToken);

    public Task<Item?> GetEquipmentAsync(Guid equipmentId, CancellationToken cancellationToken = default) =>
        dbContext.Items.FirstOrDefaultAsync(item => item.Id == equipmentId, cancellationToken);

    public Task<bool> IsLinkedElsewhereAsync(Guid equipmentId, Guid requestItemId, CancellationToken cancellationToken = default) =>
        dbContext.RequestItems.AnyAsync(line => line.EquipmentId == equipmentId && line.Id != requestItemId, cancellationToken);

    public async Task<IReadOnlyList<Item>> ListClientEquipmentAsync(Guid clientId, CancellationToken cancellationToken = default) =>
        await dbContext.Items.IgnoreQueryFilters().AsNoTracking()
            .Where(item => item.ClientId == clientId && item.ArchivedAt == null)
            .ToListAsync(cancellationToken);

    public void Stage(Client client) => dbContext.Clients.Add(client);

    public void Stage(Item equipment) => dbContext.Items.Add(equipment);

    private static bool Same(string? left, string? right) =>
        string.Equals(
            string.IsNullOrWhiteSpace(left) ? null : left.Trim(),
            string.IsNullOrWhiteSpace(right) ? null : right.Trim(),
            StringComparison.OrdinalIgnoreCase);
}
