namespace Inspecta.Domain.Entities;

/// <summary>
/// What the coordinator typed in one row of a freely written pricing table. The line around it keeps a whole quantity and a numeric price as well,
/// so an earlier version of the application can still read it.
/// </summary>
/// <param name="AmountPiastres">The amount as typed; empty when it follows from the quantity and the price.</param>
/// <param name="AmountText">A word printed in place of the amount and never added, such as "Included".</param>
public sealed record QuoteItemCells(string? Unit, string? Quantity, string? UnitPriceText, long? AmountPiastres, string? AmountText);
