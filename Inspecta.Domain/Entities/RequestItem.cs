namespace Inspecta.Domain.Entities;

public sealed class RequestItem
{
    private RequestItem() { }

    public Guid Id { get; private set; }
    public Guid RequestId { get; private set; }
    public InspectionRequest? Request { get; private set; }
    public Guid? EquipmentId { get; private set; }

    /// <summary>
    /// True when the client's record was made from this very line: it then carries the line's id. Only such a record is taken back when the
    /// line is removed; one the line was only linked to stays.
    /// </summary>
    public bool MadeItsRecord => EquipmentId == Id;

    public string Name { get; private set; } = string.Empty;
    public string? Type { get; private set; }
    public string? Category { get; private set; }
    public string? Manufacturer { get; private set; }
    public string? Model { get; private set; }
    public string? Capacity { get; private set; }
    public string? PrNumber { get; private set; }
    public string? Location { get; private set; }
    public int Quantity { get; private set; }
    public string? SerialNumber { get; private set; }
    public string? IssueDescription { get; private set; }

    /// <summary>The certificates one gear was divided into share this id; null for a machine that was never divided.</summary>
    public Guid? DivisionGroupId { get; private set; }

    /// <summary>The quantity of the gear before it was divided (the sum the inspector is expected to reach); null when not divided.</summary>
    public int? DivisionTotal { get; private set; }

    public List<InspectionCertificate> Certificates { get; private set; } = [];

    /// <summary>Throws when the values would not make a valid item, without creating anything.</summary>
    public static void Validate(string name, int quantity, Guid? equipmentId)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Item name is required.", nameof(name));
        if (quantity < 1) throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be at least one.");
        if (equipmentId == Guid.Empty) throw new ArgumentException("Equipment id cannot be empty.", nameof(equipmentId));
    }

    public static RequestItem Create(
        string name,
        int quantity,
        Guid? equipmentId = null,
        string? type = null,
        string? capacity = null,
        string? serialNumber = null,
        string? category = null,
        string? manufacturer = null,
        string? model = null,
        string? prNumber = null,
        string? location = null,
        string? issueDescription = null,
        Guid? id = null)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Item name is required.", nameof(name));
        if (quantity < 1) throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be at least one.");
        if (equipmentId == Guid.Empty) throw new ArgumentException("Equipment id cannot be empty.", nameof(equipmentId));
        if (id == Guid.Empty) throw new ArgumentException("Item id cannot be empty.", nameof(id));

        return new RequestItem
        {
            Id = id ?? Guid.NewGuid(),
            EquipmentId = equipmentId,
            Name = name.Trim(),
            Type = type?.Trim(),
            Category = category?.Trim(),
            Manufacturer = manufacturer?.Trim(),
            Model = model?.Trim(),
            Capacity = capacity?.Trim(),
            PrNumber = prNumber?.Trim(),
            Location = location?.Trim(),
            Quantity = quantity,
            SerialNumber = serialNumber?.Trim(),
            IssueDescription = string.IsNullOrWhiteSpace(issueDescription) ? null : issueDescription.Trim()
        };
    }

    public void Update(
        string name,
        int quantity,
        Guid? equipmentId,
        string? type,
        string? capacity,
        string? serialNumber,
        string? location,
        string? issueDescription)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Item name is required.", nameof(name));
        if (quantity < 1) throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be at least one.");
        if (equipmentId == Guid.Empty) throw new ArgumentException("Equipment id cannot be empty.", nameof(equipmentId));

        Name = name.Trim();
        Quantity = quantity;
        EquipmentId = equipmentId;
        Type = type?.Trim();
        Capacity = capacity?.Trim();
        SerialNumber = serialNumber?.Trim();
        Location = location?.Trim();
        IssueDescription = string.IsNullOrWhiteSpace(issueDescription) ? null : issueDescription.Trim();
    }

    /// <summary>Changes the machine's own details while the job is under way; the link to the registered item stays as it is.</summary>
    public void Edit(
        string name,
        int quantity,
        string? type,
        string? capacity,
        string? serialNumber,
        string? manufacturer,
        string? model,
        string? location,
        string? issueDescription)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Item name is required.", nameof(name));
        if (quantity < 1) throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be at least one.");

        Name = name.Trim();
        Quantity = quantity;
        Type = type?.Trim();
        Capacity = capacity?.Trim();
        SerialNumber = serialNumber?.Trim();
        Manufacturer = manufacturer?.Trim();
        Model = model?.Trim();
        Location = location?.Trim();
        IssueDescription = string.IsNullOrWhiteSpace(issueDescription) ? null : issueDescription.Trim();
    }

    /// <summary>Makes the item one certificate of a divided gear.</summary>
    public void JoinDivision(Guid groupId, int total)
    {
        if (groupId == Guid.Empty) throw new ArgumentException("Division group is required.", nameof(groupId));
        if (total < 1) throw new ArgumentOutOfRangeException(nameof(total));
        DivisionGroupId = groupId;
        DivisionTotal = total;
    }

    /// <summary>The same machine with another quantity and serial numbers: one share of a gear that is split over several certificates.</summary>
    public RequestItem CopyWith(int quantity, string? serialNumber)
    {
        if (quantity < 1) throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be at least one.");
        return new RequestItem
        {
            Id = Guid.NewGuid(),
            EquipmentId = EquipmentId,
            Name = Name,
            Type = Type,
            Category = Category,
            Manufacturer = Manufacturer,
            Model = Model,
            Capacity = Capacity,
            PrNumber = PrNumber,
            Location = Location,
            Quantity = quantity,
            SerialNumber = serialNumber?.Trim(),
            IssueDescription = IssueDescription
        };
    }

    /// <summary>Gives the item its share of a split: the quantity and the serial numbers it now stands for.</summary>
    public void SetShare(int quantity, string? serialNumber)
    {
        if (quantity < 1) throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be at least one.");
        Quantity = quantity;
        SerialNumber = serialNumber?.Trim();
    }

    public void MatchEquipment(Guid equipmentId)
    {
        if (equipmentId == Guid.Empty)
            throw new ArgumentException("Equipment is required.", nameof(equipmentId));
        EquipmentId = equipmentId;
    }

    public void UnmatchEquipment() => EquipmentId = null;
}
/// <summary>One equipment item as sent by a screen that saves the whole request: an existing item when <c>Id</c> is set, a new one otherwise.</summary>
public sealed record RequestItemSpec(
    Guid? Id,
    string Name,
    int Quantity,
    Guid? EquipmentId,
    string? Type,
    string? Capacity,
    string? SerialNumber,
    string? Location,
    string? IssueDescription);

/// <summary>Items a request revision added and removed, so the data layer can persist them in the same save.</summary>
public sealed record RequestItemChanges(IReadOnlyList<RequestItem> Added, IReadOnlyList<RequestItem> Removed);
