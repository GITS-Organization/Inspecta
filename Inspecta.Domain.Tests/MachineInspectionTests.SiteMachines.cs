using Inspecta.Application.Contracts.Certificates;
using Inspecta.Application.Contracts.Requests;
using Inspecta.Application.Exceptions;
using Inspecta.Domain.Entities;
using Inspecta.Domain.Enums;
using Inspecta.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Inspecta.Domain.Tests;

/// <summary>Machines the inspector adds on site: what is kept for the client, corrected and taken back.</summary>
public sealed partial class MachineInspectionTests
{
    private Task<MachineListResponse> AddOnSite(Guid job, AddMachineRequest machine) =>
        Machines(service => service.AddAsync(job, inspector.Id, "inspector", machine));

    private Task<MachineListResponse> CorrectOnSite(Guid job, Guid machineId, EditMachineRequest machine) =>
        Machines(service => service.EditAsync(job, machineId, inspector.Id, "inspector", machine));

    private Task<MachineListResponse> RemoveOnSite(Guid job, Guid machineId) =>
        Machines(service => service.RemoveAsync(job, machineId, inspector.Id, "inspector"));

    /// <summary>The machines in the client's list, as the client's page shows them.</summary>
    private async Task<List<Item>> ClientMachines()
    {
        await using var db = CreateContext();
        return await db.Items.AsNoTracking().Where(item => item.ClientId == clientId && item.ArchivedAt == null).ToListAsync();
    }

    private async Task<Guid?> RecordOf(Guid machineId)
    {
        await using var db = CreateContext();
        return (await db.RequestItems.AsNoTracking().SingleAsync(item => item.Id == machineId)).EquipmentId;
    }

    /// <summary>Puts a record straight into the database, as it was before the job.</summary>
    private async Task<Guid> Registered(string name, string? serialNumber = null, string? capacity = null, Guid? client = null)
    {
        await using var db = CreateContext();
        var record = Item.Create(client ?? clientId, name);
        record.UpdateDetails(name, null, null, null, serialNumber, capacity, ItemType.Equipment, null);
        db.Items.Add(record);
        await db.SaveChangesAsync();
        return record.Id;
    }

    private async Task<Guid> AnotherClient()
    {
        await using var db = CreateContext();
        var other = Client.Create("Another Client", managerId: manager.Id);
        db.Clients.Add(other);
        await db.SaveChangesAsync();
        return other.Id;
    }

    /// <summary>A line that is in the job as the coordinator's request left it.</summary>
    private async Task<Guid> LineInJob(RequestItem line)
    {
        await using var db = CreateContext();
        var repository = new EfRequestRepository(db);
        var request = (await repository.GetByIdAsync(requestId, tracking: true))!;
        request.AddMachine(line, coordinator.Id);
        await repository.SaveRevisionAsync(request, new RequestItemChanges([line], []));
        return line.Id;
    }

    /// <summary>A man day under way with this one machine and its certificate begun.</summary>
    private async Task<(Guid Job, Guid Machine)> BegunOnSite(AddMachineRequest machine)
    {
        var job = await RequestManDay(inspector.Id);
        await Run(service => service.StartInspectionAsync(job.Id, inspector.Id, "inspector"));
        var added = (await AddOnSite(job.Id, machine)).Machines.Single();
        await Run(service => service.SaveFormAsync(job.Id, added.RequestItemId, inspector.Id, "inspector", CompleteForm(added.TemplateKey)));
        return (job.Id, added.RequestItemId);
    }

    private async Task SubmitAndApprove(Guid job, Guid machine)
    {
        await Run(service => service.SubmitAsync(job, machine, inspector.Id, "inspector"));
        await Run(service => service.ApproveAsync(job, machine, manager.Id, "technical_manager"));
    }

    private Task<MachineListResponse> CertifyDirectly(params CreateRequestItem[] machines) =>
        Direct(service => service.CreateAsync(new CreateCertificationRequest { ClientId = clientId, Machines = machines }, inspector.Id, "inspector", manager.Id));

    /// <summary>A refused direct certificate leaves no job behind.</summary>
    private async Task<T> RefusedDirectly<T>(params CreateRequestItem[] machines) where T : Exception
    {
        var refused = await Assert.ThrowsAsync<T>(() => CertifyDirectly(machines));
        await using var db = CreateContext();
        Assert.Equal(requestId, (await db.Requests.AsNoTracking().SingleAsync()).Id);
        return refused;
    }

    [Theory]
    [InlineData("Scissor Lift", ItemType.Equipment)]
    [InlineData("Air Compressor", ItemType.NonLifting)]
    public async Task AMachineAddedOnSiteIsKeptForTheClientWithItsKind(string name, ItemType kind)
    {
        // Any job under way, not only a man day: this one was quoted with its own machines.
        await AddOnSite(requestId, new AddMachineRequest { Name = name, SerialNumber = "N-1", Capacity = "500 kg", Manufacturer = "Genie", Model = "GS" });

        var kept = (await ClientMachines()).Single(item => item.Name == name);
        Assert.Equal(("N-1", "500 kg", "Genie", "GS", kind), (kept.SerialNumber, kept.Capacity, kept.Manufacturer, kept.Model, kept.ItemType));
    }

    [Fact]
    public async Task AMachineAddedOnSiteRemembersItsNextInspectionOnceItsCertificateIsApproved()
    {
        var (job, machine) = await BegunOnSite(new AddMachineRequest { Name = "Scissor Lift", SerialNumber = "SL-1" });

        await SubmitAndApprove(job, machine);

        Assert.NotNull((await ClientMachines()).Single(item => item.SerialNumber == "SL-1").NextInspectionDueAt);
    }

    [Fact]
    public async Task ANewMachineIsChosenFromTheListOfTypes()
    {
        var refused = await Assert.ThrowsAsync<ArgumentException>(() => AddOnSite(requestId, new AddMachineRequest { Name = "Mystery machine", SerialNumber = "M-1" }));

        Assert.Contains("from the list", refused.Message);
        Assert.Single(await ClientMachines());
    }

    [Fact]
    public async Task AMachineTheClientAlreadyHasIsLinkedByItsSerialNumberNotRepeated()
    {
        var job = await RequestManDay(inspector.Id);

        // The other name of the same type, the serial number in small letters, and a capacity the record does not have.
        var added = await AddOnSite(job.Id, new AddMachineRequest { Name = "Forklift", SerialNumber = " fk-100 ", Capacity = "3 ton" });

        Assert.Equal(forkliftEquipmentId, await RecordOf(added.Machines.Single().RequestItemId));
        Assert.Single(await ClientMachines());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("N/A")] // what people write when the plate is missing is not a serial number
    public async Task TwoMachinesWithoutASerialNumberStayTwoMachines(string? serialNumber)
    {
        var job = await RequestManDay(inspector.Id);

        await AddOnSite(job.Id, new AddMachineRequest { Name = "Hydraulic Jack", SerialNumber = serialNumber });
        await AddOnSite(job.Id, new AddMachineRequest { Name = "Hydraulic Jack", SerialNumber = serialNumber });

        Assert.Equal(2, (await ClientMachines()).Count(item => item.Name == "Hydraulic Jack"));
    }

    [Fact]
    public async Task AMachineAlreadyInTheJobIsNotAddedTwice()
    {
        var refused = await Assert.ThrowsAsync<AuthException>(() => AddOnSite(requestId, new AddMachineRequest { Name = "Forklift Truck", SerialNumber = "FK-100" }));

        Assert.Equal(("machine_already_in_job", 409), (refused.Code, refused.StatusCode));
    }

    [Fact]
    public async Task ACorrectionReachesTheClientsListAndABlankKeepsWhatWasThere()
    {
        await CorrectOnSite(requestId, forkliftItemId, new EditMachineRequest { Name = "Forklift Truck", SerialNumber = "FK-101", Model = "8FG", Manufacturer = " " });

        var kept = (await ClientMachines()).Single();
        Assert.Equal((forkliftEquipmentId, "FK-101", "8FG", "Toyota"), (kept.Id, kept.SerialNumber, kept.Model, kept.Manufacturer));
        Assert.Equal("Visual & function test", kept.TestType);
    }

    [Fact]
    public async Task ACorrectionCannotTakeTheSerialNumberOfAnotherMachineOfTheJob()
    {
        var added = await AddOnSite(requestId, new AddMachineRequest { Name = "Forklift Truck", SerialNumber = "FK-200" });
        var second = added.Machines.Single(machine => machine.SerialNumber == "FK-200").RequestItemId;

        var refused = await Assert.ThrowsAsync<AuthException>(() => CorrectOnSite(requestId, second, new EditMachineRequest { Name = "Forklift Truck", SerialNumber = "FK-100" }));

        Assert.Equal(("machine_already_in_job", 409), (refused.Code, refused.StatusCode));
        Assert.Equal(["FK-100", "FK-200"], (await ClientMachines()).Select(item => item.SerialNumber).Order());
    }

    [Fact]
    public async Task AMistypedSerialNumberCorrectedToAMachineTheClientHasMovesTheCertificateToIt()
    {
        var (job, machine) = await BegunOnSite(new AddMachineRequest { Name = "Forklift Truck", SerialNumber = "FK-10O" });

        await CorrectOnSite(job, machine, new EditMachineRequest { Name = "Forklift Truck", SerialNumber = "FK-100" });
        await SubmitAndApprove(job, machine);

        var kept = (await ClientMachines()).Single();
        Assert.Equal(forkliftEquipmentId, kept.Id);
        Assert.NotNull(kept.NextInspectionDueAt);
        await using var db = CreateContext();
        Assert.Equal(forkliftEquipmentId, (await db.IssuedCertificateFiles.AsNoTracking().SingleAsync()).EquipmentId);
    }

    [Fact]
    public async Task AMachineCorrectedToAGearNoLongerDatesTheMachineItWasPickedFrom()
    {
        var (job, machine) = await BegunOnSite(new AddMachineRequest { EquipmentId = forkliftEquipmentId });

        await CorrectOnSite(job, machine, new EditMachineRequest { Name = "Eye Bolt", Quantity = 2, SerialNumber = "EB-1" });
        await Run(service => service.SaveFormAsync(job, machine, inspector.Id, "inspector", CompleteForm("gear")));
        await SubmitAndApprove(job, machine);

        Assert.Null((await ClientMachines()).Single().NextInspectionDueAt);
    }

    [Fact]
    public async Task TwoOldRecordsWithOneSerialNumberDoNotStopACorrection()
    {
        await Registered("Forklift Truck", "FK-100");

        await CorrectOnSite(requestId, forkliftItemId, new EditMachineRequest { Name = "Forklift Truck", SerialNumber = "FK-100", Location = "Hall 2" });

        Assert.Equal(forkliftEquipmentId, await RecordOf(forkliftItemId));
        Assert.Equal("Hall 2", (await ClientMachines()).Single(item => item.Id == forkliftEquipmentId).LocationInsideClientLocation);
    }

    [Fact]
    public async Task ACorrectionChangesOnlyWhatWasCorrectedInTheClientsList()
    {
        await using (var db = CreateContext())
        {
            // The coordinator put the record right after the machine was picked with "3 ton".
            var record = await db.Items.SingleAsync(item => item.Id == forkliftEquipmentId);
            record.UpdateDetails(record.Name, record.Category, record.Manufacturer, record.Model, record.SerialNumber, "5 ton", record.ItemType, null);
            await db.SaveChangesAsync();
        }

        await CorrectOnSite(requestId, forkliftItemId, new EditMachineRequest { Name = "Forklift Truck", SerialNumber = "FK-100", Capacity = "3 ton", Location = "Hall 2" });

        var kept = (await ClientMachines()).Single();
        Assert.Equal(("5 ton", "Hall 2"), (kept.Capacity, kept.LocationInsideClientLocation));
    }

    [Fact]
    public async Task ACorrectionNeverReachesTheMachineOfAnotherClient()
    {
        var other = await AnotherClient();
        var foreign = await Registered("Scissor Lift", "SL-1", client: other);
        var line = await LineInJob(RequestItem.Create("Scissor Lift", 1, foreign, serialNumber: "SL-1"));

        await CorrectOnSite(requestId, line, new EditMachineRequest { Name = "Scissor Lift", SerialNumber = "SL-2" });

        await using var db = CreateContext();
        Assert.Equal("SL-1", (await db.Items.AsNoTracking().SingleAsync(item => item.Id == foreign)).SerialNumber);
    }

    [Fact]
    public async Task AMachineTypedInTheRequestJoinsTheClientsListOnlyWhenItsTypeIsChosenOnSite()
    {
        var line = await LineInJob(RequestItem.Create("Air Compressor", 1));

        await CorrectOnSite(requestId, line, new EditMachineRequest { Name = "Air Compressor", SerialNumber = "AC-1" });
        Assert.Null(await RecordOf(line));

        await CorrectOnSite(requestId, line, new EditMachineRequest { Name = "Scissor Lift", SerialNumber = "AC-1" });
        Assert.Equal((await ClientMachines()).Single(item => item.Name == "Scissor Lift").Id, await RecordOf(line));
    }

    [Fact]
    public async Task ACorrectedTypeIsChosenFromTheListButAnOldNameCanStay()
    {
        var old = await LineInJob(RequestItem.Create("Old rig", 1, serialNumber: "R-1"));

        var kept = await CorrectOnSite(requestId, old, new EditMachineRequest { Name = "Old rig", SerialNumber = "R-2" });
        Assert.Equal("R-2", kept.Machines.Single(machine => machine.RequestItemId == old).SerialNumber);
        await Assert.ThrowsAsync<ArgumentException>(() => CorrectOnSite(requestId, old, new EditMachineRequest { Name = "Older rig" }));
        Assert.DoesNotContain(await ClientMachines(), item => item.Name == "Old rig");
    }

    [Fact]
    public async Task AnArchivedMachineIsRefusedWithAReason()
    {
        await using (var db = CreateContext())
        {
            (await db.Items.SingleAsync(item => item.Id == forkliftEquipmentId)).Archive();
            await db.SaveChangesAsync();
        }
        var job = await RequestManDay(inspector.Id);

        var refused = await Assert.ThrowsAsync<ArgumentException>(() => AddOnSite(job.Id, new AddMachineRequest { EquipmentId = forkliftEquipmentId }));

        Assert.Contains("archived", refused.Message);
    }

    [Fact]
    public async Task AMachineCorrectedToAGearLeavesTheClientsListAndAGearCorrectedToAMachineJoinsIt()
    {
        var job = await RequestManDay(inspector.Id);
        var machine = (await AddOnSite(job.Id, new AddMachineRequest { Name = "Scissor Lift", SerialNumber = "X-1" })).Machines.Single().RequestItemId;

        await CorrectOnSite(job.Id, machine, new EditMachineRequest { Name = "Eye Bolt", Quantity = 6 });
        Assert.Null(await RecordOf(machine));
        Assert.DoesNotContain(await ClientMachines(), item => item.SerialNumber == "X-1");

        await CorrectOnSite(job.Id, machine, new EditMachineRequest { Name = "Jib Crane", SerialNumber = "J-1" });
        Assert.Equal((await ClientMachines()).Single(item => item.Name == "Jib Crane").Id, await RecordOf(machine));
    }

    [Fact]
    public async Task RemovingAMachineTakesBackOnlyTheRecordThisJobMade()
    {
        var job = await RequestManDay(inspector.Id);
        var mistake = (await AddOnSite(job.Id, new AddMachineRequest { Name = "Scissor Lift", SerialNumber = "SL-1" })).Machines.Single().RequestItemId;
        var picked = (await AddOnSite(job.Id, new AddMachineRequest { EquipmentId = forkliftEquipmentId })).Machines.Single(machine => machine.Name == "Forklift Truck").RequestItemId;

        await RemoveOnSite(job.Id, mistake);
        await RemoveOnSite(job.Id, picked);

        Assert.Equal(forkliftEquipmentId, (await ClientMachines()).Single().Id);
    }

    [Fact]
    public async Task ARecordAnotherJobUsesStaysWhenItsFirstJobRemovesTheMachine()
    {
        var first = await RequestManDay(inspector.Id);
        var machine = (await AddOnSite(first.Id, new AddMachineRequest { Name = "Scissor Lift", SerialNumber = "SL-1" })).Machines.Single().RequestItemId;
        var second = await RequestManDay(inspector.Id);
        await AddOnSite(second.Id, new AddMachineRequest { EquipmentId = await RecordOf(machine) });

        await RemoveOnSite(first.Id, machine);

        Assert.Contains(await ClientMachines(), item => item.SerialNumber == "SL-1");
    }

    [Fact]
    public async Task ADirectCertificateRefusesTheMachineOfAnotherClient()
    {
        var foreign = await Registered("Scissor Lift", client: await AnotherClient());

        var refused = await RefusedDirectly<ArgumentException>(new CreateRequestItem { Name = "Scissor Lift", EquipmentId = foreign });

        Assert.Contains("does not belong to the client", refused.Message);
    }

    [Fact]
    public async Task ADirectCertificateKeepsAMachineWithoutASerialNumberAsANewOne()
    {
        await Registered("Hydraulic Jack");

        await CertifyDirectly(new CreateRequestItem { Name = "Hydraulic Jack" });

        Assert.Equal(2, (await ClientMachines()).Count(item => item.Name == "Hydraulic Jack"));
    }

    [Fact]
    public async Task ADirectCertificateRefusesOneMachineTwice()
    {
        var lift = new CreateRequestItem { Name = "Scissor Lift", SerialNumber = "SL-9" };

        Assert.Equal("machine_already_in_job", (await RefusedDirectly<AuthException>(lift, lift)).Code);
    }

    [Fact]
    public async Task ADirectCertificateIsForAMachineFromTheListOfTypes() =>
        Assert.Contains("from the list", (await RefusedDirectly<ArgumentException>(new CreateRequestItem { Name = "Mystery machine" })).Message);
}
