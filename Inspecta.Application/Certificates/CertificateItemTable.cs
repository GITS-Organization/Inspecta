using Inspecta.Application.Pdf.Models;

namespace Inspecta.Application.Certificates;

/// <summary>The "Details of item under examination" table of a certificate, laid out like the form of the machine.</summary>
public static class CertificateItemTable
{
    private const string InspectedItemLabel = "Inspected Item";

    /// <param name="itemName">The name of the machine as the form prints it.</param>
    /// <param name="valueOf">What a technical field of the template shows.</param>
    public static IReadOnlyList<IReadOnlyList<CertificatePdfField>> Columns(
        CertificateTemplate template, string itemName, Func<TemplateField, string?> valueOf)
    {
        CertificatePdfField Box(string key)
        {
            var field = template.Fields.FirstOrDefault(value => value.Key == key);
            if (key != CertificateTemplate.InspectedItem)
                return field is null
                    ? throw new InvalidOperationException($"The layout of template '{template.Key}' names the unknown field '{key}'.")
                    : new CertificatePdfField(field.Label, valueOf(field), field.Unit);
            // Some forms leave the machine's name for the inspector to write; an empty box still says what was examined.
            var written = field is null ? null : valueOf(field);
            return new CertificatePdfField(field?.Label ?? InspectedItemLabel, string.IsNullOrWhiteSpace(written) ? itemName : written);
        }

        return template.Layout.Select(column => (IReadOnlyList<CertificatePdfField>)column.Select(Box).ToArray()).ToArray();
    }
}
