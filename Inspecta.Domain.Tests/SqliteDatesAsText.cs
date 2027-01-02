using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Inspecta.Domain.Tests;

/// <summary>
/// SQLite refuses to sort or compare a <see cref="DateTimeOffset"/>, so the lists of the API answered 500 in the tests. Here the same text SQLite
/// stores anyway is declared as text, which it can sort: every date is UTC, so the order is the right one. Only the test host uses this; the model on
/// PostgreSQL is untouched.
/// </summary>
internal sealed class SqliteDatesAsText(ModelCustomizerDependencies dependencies) : RelationalModelCustomizer(dependencies)
{
    private static readonly ValueConverter<DateTimeOffset, string> AsText = new(
        value => value.ToString(@"yyyy\-MM\-dd HH\:mm\:ss.FFFFFFFzzz", CultureInfo.InvariantCulture),
        text => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture));

    public override void Customize(ModelBuilder modelBuilder, DbContext context)
    {
        base.Customize(modelBuilder, context);
        foreach (var property in modelBuilder.Model.GetEntityTypes().SelectMany(entity => entity.GetProperties())
                     .Where(property => property.ClrType == typeof(DateTimeOffset) || property.ClrType == typeof(DateTimeOffset?)))
            property.SetValueConverter(AsText);
    }
}
