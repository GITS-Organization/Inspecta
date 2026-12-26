using Inspecta.Application.Certificates;
using Inspecta.Application.Exceptions;
using Inspecta.Application.Interfaces;
using Inspecta.Domain.Entities;
using Inspecta.Domain.Enums;

namespace Inspecta.Application.Services;

/// <summary>
/// Keeps the machines of a request tied to its client. A machine picked by id must be one of the request client's.
/// With <paramref name="createMissing"/> (the original behaviour) machines and clients that are not in the records are
/// created from the typed text; without it they are only linked when they already exist, so the records stay the ones
/// the team registered. A machine chosen on site is registered either way.
/// </summary>
public sealed class RequestEquipmentRegistrar(IEquipmentCatalog catalog, bool createMissing = true) : IRequestEquipmentRegistrar
{
    public async Task RegisterAsync(InspectionRequest request, CancellationToken cancellationToken = default)
    {
        if (request.ManagerId is not Guid managerId || !request.CanEditDetails) return;
        await EnsureMachinesBelongToTheClientAsync(request, request.Items, cancellationToken);

        // Gears (slings, shackles, hooks...) are inspected in numbers and are not kept as registered items.
        var unmatched = request.Items
            .Where(item => item.EquipmentId is null && Certificates.CertificateTemplateCatalog.Resolve(item.Name).Item?.Gear != true)
            .ToList();
        if (unmatched.Count == 0) return;

        var clientId = request.ClientId ?? await ResolveClientAsync(request, managerId, cancellationToken);
        if (clientId is null) return;

        // Items that are the same machine inside one save share a single record.
        var registered = new Dictionary<string, Item>(StringComparer.Ordinal);
        foreach (var item in unmatched)
        {
            var key = $"{item.Name.Trim().ToLowerInvariant()}|{Normalize(item.SerialNumber)?.ToLowerInvariant()}|{Normalize(item.Capacity)?.ToLowerInvariant()}";
            if (!registered.TryGetValue(key, out var equipment))
            {
                equipment = await catalog.FindEquipmentAsync(clientId.Value, item.Name, item.SerialNumber, item.Capacity, cancellationToken)
                    ?? (createMissing ? CreateEquipment(clientId.Value, item) : null);
                if (equipment is null) continue;
                registered[key] = equipment;
            }

            item.MatchEquipment(equipment.Id);
        }
    }

    public async Task RegisterMachinesAsync(InspectionRequest request, IReadOnlyCollection<RequestItem> machines, CancellationToken cancellationToken = default)
    {
        if (request.ClientId is not Guid clientId) return;
        await EnsureMachinesBelongToTheClientAsync(request, machines, cancellationToken);

        var records = (await catalog.ListClientEquipmentAsync(clientId, cancellationToken)).ToList();
        foreach (var machine in machines.Where(value => value.EquipmentId is null && KindOf(value.Name) is { Gear: false }))
        {
            var record = FindBySerial(records, machine);
            if (record is null)
            {
                record = CreateEquipment(clientId, machine, await FreeIdAsync(machine, cancellationToken));
                records.Add(record);
            }

            Link(request, machine, record);
        }
    }

    public async Task UpdateMachineAsync(InspectionRequest request, RequestItem machine, MachineDetails before, CancellationToken cancellationToken = default)
    {
        if (request.ClientId is not Guid clientId) return;
        if (GearRules.IsGear(machine.Name))
        {
            await WithdrawMachineAsync(machine, cancellationToken);
            machine.UnmatchEquipment();
            return;
        }

        var typeChanged = !Same(before.Name, machine.Name);
        if (machine.EquipmentId is not Guid equipmentId)
        {
            // A machine typed in the request stays out of the list until somebody on site chooses its type from the catalogue.
            if (typeChanged) await RegisterMachinesAsync(request, [machine], cancellationToken);
            return;
        }

        // The shares of a divided machine stand for one record, and none of them holds all of its details.
        if (request.Items.Any(other => other.Id != machine.Id && other.EquipmentId == equipmentId)) return;

        if (typeChanged || !Same(before.SerialNumber, machine.SerialNumber))
        {
            var others = (await catalog.ListClientEquipmentAsync(clientId, cancellationToken)).Where(record => record.Id != equipmentId);
            if (FindBySerial(others, machine) is { } same)
            {
                await WithdrawMachineAsync(machine, cancellationToken);
                Link(request, machine, same);
                return;
            }
        }

        if (await catalog.GetEquipmentAsync(equipmentId, cancellationToken) is not { ArchivedAt: null } equipment || equipment.ClientId != clientId) return;
        equipment.UpdateDetails(
            typeChanged ? machine.Name : equipment.Name,
            equipment.Category,
            Corrected(before.Manufacturer, machine.Manufacturer, equipment.Manufacturer),
            Corrected(before.Model, machine.Model, equipment.Model),
            Corrected(before.SerialNumber, machine.SerialNumber, equipment.SerialNumber),
            Corrected(before.Capacity, machine.Capacity, equipment.Capacity),
            typeChanged ? ItemTypeOf(machine.Name) : null,
            Corrected(before.Location, machine.Location, equipment.LocationInsideClientLocation));
    }

    public async Task WithdrawMachineAsync(RequestItem machine, CancellationToken cancellationToken = default)
    {
        if (!machine.MadeItsRecord || await catalog.IsLinkedElsewhereAsync(machine.Id, machine.Id, cancellationToken)) return;
        if (await catalog.GetEquipmentAsync(machine.Id, cancellationToken) is { LastInspectedOn: null } equipment) equipment.Archive();
    }

    // A record made for a line carries the line's id, unless an earlier record of the same line (now archived) has it.
    private async Task<Guid?> FreeIdAsync(RequestItem line, CancellationToken cancellationToken) =>
        await catalog.GetEquipmentAsync(line.Id, cancellationToken) is null ? line.Id : null;

    // The machine of the same type with this serial number. Without one nothing says that two machines are the same, and a text without a
    // digit ("N/A", "-") is what people write when there is none.
    private static Item? FindBySerial(IEnumerable<Item> records, RequestItem machine) =>
        machine.SerialNumber?.Any(char.IsDigit) == true && KindOf(machine.Name) is { } kind
            ? records.FirstOrDefault(record => KindOf(record.Name) == kind && Same(record.SerialNumber, machine.SerialNumber))
            : null;

    private static void Link(InspectionRequest request, RequestItem machine, Item record)
    {
        if (request.Items.Any(other => other.Id != machine.Id && other.EquipmentId == record.Id))
            throw new AuthException("machine_already_in_job", "A machine with this serial number is already in the job.", 409);
        machine.MatchEquipment(record.Id);
    }

    // Only what this correction changed goes to the record, which may hold newer values than the job; a blank does not wipe it.
    private static string? Corrected(string? before, string? now, string? record) =>
        Normalize(now) is { } value && !Same(before, now) ? value : record;

    private static bool Same(string? left, string? right) =>
        string.Equals(Normalize(left), Normalize(right), StringComparison.OrdinalIgnoreCase);

    private async Task EnsureMachinesBelongToTheClientAsync(
        InspectionRequest request, IEnumerable<RequestItem> machines, CancellationToken cancellationToken)
    {
        var picked = machines.Where(item => item.EquipmentId is not null).Select(item => item.EquipmentId!.Value).Distinct().ToList();
        if (picked.Count == 0) return;

        var owners = await catalog.GetEquipmentOwnersAsync(picked, cancellationToken);
        foreach (var equipmentId in picked)
        {
            if (!owners.TryGetValue(equipmentId, out var owner))
                throw new ArgumentException("The selected machine was not found.");
            if (request.ClientId is Guid clientId && owner != clientId)
                throw new ArgumentException("The selected machine does not belong to the client of this request. Choose one of the client's machines.");
        }
    }

    private async Task<Guid?> ResolveClientAsync(InspectionRequest request, Guid managerId, CancellationToken cancellationToken)
    {
        var name = request.ClientName?.Trim();
        if (string.IsNullOrEmpty(name)) return null;

        var client = await catalog.FindClientByNameAsync(managerId, name, cancellationToken);
        if (client is null)
        {
            if (!createMissing) return null;
            client = Client.Create(
                name,
                location: string.IsNullOrWhiteSpace(request.Location) ? null : request.Location,
                notes: "Created automatically from a request.",
                managerId: managerId);
            catalog.Stage(client);
        }

        request.SetClient(client.Id);
        return client.Id;
    }

    private Item CreateEquipment(Guid clientId, RequestItem item, Guid? id = null)
    {
        var equipment = Item.Create(clientId, item.Name, id);
        equipment.UpdateDetails(
            item.Name,
            item.Category,
            item.Manufacturer,
            item.Model,
            item.SerialNumber,
            item.Capacity,
            ItemTypeOf(item.Name),
            item.Location);
        catalog.Stage(equipment);
        return equipment;
    }

    private static CatalogItem? KindOf(string name) => CertificateTemplateCatalog.Resolve(name).Item;

    // Null for a name the catalogue does not know: the record keeps the kind it has.
    private static ItemType? ItemTypeOf(string name) => KindOf(name)?.Kind switch
    {
        null => null,
        CatalogKinds.NonLifting => ItemType.NonLifting,
        _ => ItemType.Equipment
    };

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
