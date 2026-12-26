using Inspecta.Domain.Entities;

namespace Inspecta.Application.Interfaces;

public interface IRequestEquipmentRegistrar
{
    /// <summary>
    /// Registers every machine of the request that is not matched to a record yet, under the request client, and links
    /// the request item to it. A request without a client gets one: the team client with the same name, or a new one.
    /// Nothing is saved here; the caller saves the request and the staged records together.
    /// </summary>
    Task RegisterAsync(InspectionRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Registers these machines under the job's client and links each to its record: the people inspecting chose them from the catalogue,
    /// so they are always kept, whatever the setting for machines typed in a request. The client's machine of the same type and serial number
    /// is used when there is one, and it cannot be twice in the job. Gears and names the catalogue does not know are left alone. A picked
    /// machine must be the client's. Nothing is saved here.
    /// </summary>
    Task RegisterMachinesAsync(InspectionRequest request, IReadOnlyCollection<RequestItem> machines, CancellationToken cancellationToken = default);

    /// <summary>
    /// Carries a correction of a machine of the job to its record in the client's list: only what changed since <paramref name="before"/>,
    /// and a blank changes nothing. When the new serial number is another machine of the client, the job's machine is linked to that one.
    /// A machine that became a gear leaves the list, and one without a record gets it when its type is chosen. Nothing is saved here.
    /// </summary>
    Task UpdateMachineAsync(InspectionRequest request, RequestItem machine, MachineDetails before, CancellationToken cancellationToken = default);

    /// <summary>
    /// Archives the client's record of a machine taken out of the job, when this job made the record and nothing else uses it yet.
    /// Nothing is saved here.
    /// </summary>
    Task WithdrawMachineAsync(RequestItem machine, CancellationToken cancellationToken = default);
}

/// <summary>The details of a machine of a job that its record in the client's list has too, as they were before a correction.</summary>
public sealed record MachineDetails(
    string Name, string? SerialNumber, string? Capacity, string? Manufacturer, string? Model, string? Location)
{
    public static MachineDetails Of(RequestItem machine) =>
        new(machine.Name, machine.SerialNumber, machine.Capacity, machine.Manufacturer, machine.Model, machine.Location);
}
