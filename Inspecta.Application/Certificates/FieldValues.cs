namespace Inspecta.Application.Certificates;

/// <summary>What a technical box of the certificate shows, on the screen and in print.</summary>
public static class FieldValues
{
    /// <summary>
    /// What the inspector saved (even when emptied); else the value saved under the keys an earlier version of the form used; else the
    /// machine's own detail; else the catalogue's text for a description; else the text the form prints by itself.
    /// </summary>
    public static string? Of(
        TemplateField field, IReadOnlyDictionary<string, string> saved, string? machineDetail, string? catalogueDescription)
    {
        if (saved.TryGetValue(field.Key, out var value)) return value;
        var earlier = string.Join(" / ", (field.From ?? [])
            .Select(key => saved.GetValueOrDefault(key))
            .Where(text => !string.IsNullOrWhiteSpace(text)));
        if (earlier.Length > 0) return earlier;
        if (machineDetail is not null) return machineDetail;
        if (field.Key == "description" && catalogueDescription is not null) return catalogueDescription;
        return field.Default;
    }
}
