using System.Globalization;
using Inspecta.Application.Contracts.Quotations;
using Inspecta.Domain.Entities;

namespace Inspecta.Application.Services;

/// <summary>A written table whose every value has been checked.</summary>
internal sealed record PricingTable(IReadOnlyList<QuoteItem> Items, IReadOnlyList<string?> Headings, string Currency);

/// <summary>Turns what the coordinator writes in the pricing table into the lines of the quotation, and back.</summary>
internal static class PricingTableMapper
{
    /// <summary>The unit of a machine added to the table from the job.</summary>
    private const string MachineUnit = "Each";

    /// <summary>Checks the whole table before anything of the quotation changes.</summary>
    public static PricingTable Read(PricingTableRequest table, Quote quote, InspectionRequest request)
    {
        var rows = table.Rows ?? throw new ArgumentException("Send the rows of the table.");
        var machines = request.Items.ToDictionary(item => item.Id);
        var items = new List<QuoteItem>();
        for (var index = 0; index < rows.Count; index++)
        {
            if (rows[index] is not { } row || IsEmpty(row)) continue;
            // An id of another request is dropped and the row stays as a free one.
            var machine = row.RequestItemId is Guid id ? machines.GetValueOrDefault(id) : null;
            try
            {
                items.Add(QuoteItem.Row(
                    machine?.Id, machine is null ? null : machine.Type ?? machine.Name, machine?.PrNumber,
                    row.Description, row.Unit, row.Quantity, row.UnitPricePiastres, row.UnitPriceText, row.AmountPiastres, row.AmountText));
            }
            catch (ArgumentException exception)
            {
                throw new ArgumentException($"Row {index + 1}: {exception.Message}");
            }
        }

        if (items.Count == 0) throw new ArgumentException("Write at least one row in the table.");
        if (items.Count > Quote.MaxRows) throw new ArgumentException($"The table can have at most {Quote.MaxRows} rows.");
        var headings = table.Headings ?? quote.GetPricingHeadings() ?? Quote.UsualHeadings;
        Quote.ValidatePricingHeadings(headings);
        return new PricingTable(items, headings, table.Currency is null ? quote.Currency : Currencies.Require(table.Currency));
    }

    private static bool IsEmpty(PricingRowRequest row) =>
        row is { UnitPricePiastres: null, AmountPiastres: null }
        && new[] { row.Description, row.Unit, row.Quantity, row.UnitPriceText, row.AmountText }.All(string.IsNullOrWhiteSpace);

    public static PricingTableResponse ToResponse(Quote quote)
    {
        var items = quote.GetItems();
        return new PricingTableResponse(
            quote.HasPricingTable,
            quote.GetPricingHeadings() ?? Quote.UsualHeadings,
            items.Select(ToRow).ToArray(),
            items.Select((item, index) => (item, Number: index + 1)).Where(row => !row.item.IsPriced).Select(row => row.Number).ToArray(),
            quote.Currency,
            Currencies.All);
    }

    private static PricingRowResponse ToRow(QuoteItem item) => item.Cells is { } cells
        ? new PricingRowResponse(
            item.RequestItemId, item.Description ?? string.Empty, cells.Unit ?? string.Empty, cells.Quantity ?? string.Empty,
            item.UnitPricePiastres, cells.UnitPriceText, cells.AmountPiastres, cells.AmountText, item.TotalPiastres)
        : new PricingRowResponse(
            item.RequestItemId, item.Description ?? item.Type, item.PricingUnit, item.Quantity.ToString(CultureInfo.InvariantCulture),
            item.UnitPricePiastres, null, null, null, item.TotalPiastres);

    /// <summary>
    /// The machines of the job with no row yet. Certificates that share one machine (divided or split) are one machine: it is offered once, with its
    /// whole quantity, and not at all once any of them has a row.
    /// </summary>
    public static IReadOnlyList<MachineToAdd> MachinesToAdd(Quote quote, InspectionRequest request)
    {
        if (!quote.IsEditable) return [];
        var written = quote.GetItems().Select(item => item.RequestItemId).OfType<Guid>().ToHashSet();
        return request.Items
            .GroupBy(item => item.DivisionGroupId ?? item.EquipmentId ?? item.Id)
            .Where(machine => !machine.Any(item => written.Contains(item.Id)))
            .Select(machine => new MachineToAdd(
                machine.First().Id, machine.First().Name, MachineUnit,
                machine.Select(item => item.DivisionTotal).FirstOrDefault(total => total is not null) ?? machine.Sum(item => item.Quantity)))
            .ToArray();
    }

    /// <summary>What the Scope box starts with while the table was never saved and the box is empty: a line per machine, never a price.</summary>
    public static IReadOnlyList<string> SuggestedScope(Quote quote)
    {
        if (!quote.IsEditable || quote.HasPricingTable || quote.GetScopeOfWork().Count > 0) return [];
        return quote.GetItems()
            .Where(item => item.IsMachine)
            .Select(item => $"{item.Quantity} x {item.Description ?? item.Type}" + (item.PrNumber is null ? string.Empty : $" (PR {item.PrNumber})"))
            .ToArray();
    }

    /// <summary>What stops the quotation from being sent, in words the coordinator can act on; empty when nothing does.</summary>
    public static IReadOnlyList<string> Problems(Quote quote)
    {
        var items = quote.GetItems();
        if (!quote.HasPricingTable)
        {
            var unpriced = quote.GetUnpricedItems();
            return unpriced.Count == 0 ? [] : ["Set a price for every item first: " + string.Join(", ", unpriced.Select(item => item.Description ?? item.Type)) + "."];
        }

        var problems = new List<string>();
        for (var index = 0; index < items.Count; index++)
        {
            if (items[index].Description is null) problems.Add($"Row {index + 1} has no description.");
            if (!items[index].IsPriced) problems.Add($"Row {index + 1} has no amount. Write one, or a word such as Included.");
        }

        if (problems.Count == 0 && quote.SubtotalPiastres == 0) problems.Add("Add a price to at least one row.");
        return problems;
    }

    /// <summary>What the coordinator may have forgotten; it does not stop the quotation.</summary>
    public static IReadOnlyList<string> Warnings(Quote quote, InspectionRequest request)
    {
        if (!quote.IsEditable || !quote.HasPricingTable) return [];
        var warnings = new List<string>();
        if (quote.GetScopeOfWork().Count == 0) warnings.Add("The scope of work is empty: its page will show only the title.");
        if ((request.ManDayDays is > 0 || request.QuotationIsSeparate) && !quote.GetItems().Any(item => NamesAManDay(item.Description)))
            warnings.Add("The request asks for a man day and the table has no row for it.");
        return warnings;
    }

    private static bool NamesAManDay(string? description) =>
        description is not null && new[] { "man day", "man-day", "manday" }.Any(name => description.Contains(name, StringComparison.OrdinalIgnoreCase));
}
