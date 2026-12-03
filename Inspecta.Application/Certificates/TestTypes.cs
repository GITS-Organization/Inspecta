using Inspecta.Application.Contracts.Certificates;

namespace Inspecta.Application.Certificates;

/// <summary>The ticked boxes of "Test Type", and the text beside "Other".</summary>
public sealed record TestTypeSelection(IReadOnlyList<string> Types, string? Other);

/// <summary>
/// The "Test Type" boxes of the certificate. More than one may be ticked. The ticks are saved under the text key <see cref="TextKey"/>;
/// the free text <c>testType</c> is what "Other" says. A certificate nobody ticked (older apps send only the free text) ticks the box its
/// text names, or "Other".
/// </summary>
public static class TestTypes
{
    public const string TextKey = "testTypes";
    public const string VisualFunction = "visualFunction";
    public const string LoadTest = "loadTest";
    public const string Ndt = "ndt";
    public const string Other = "other";

    public static readonly IReadOnlyList<TestTypeOption> Options =
    [
        new(VisualFunction, "Visual and Function Examination"),
        new(LoadTest, "Load Test"),
        new(Ndt, "NDT"),
        new(Other, "Other")
    ];

    private static readonly IReadOnlyDictionary<string, string> Names = new Dictionary<string, string>
    {
        ["visualfunction"] = VisualFunction,
        ["visualandfunctiontest"] = VisualFunction,
        ["visualandfunctionexamination"] = VisualFunction,
        ["visualfunctionexamination"] = VisualFunction,
        ["loadtest"] = LoadTest,
        ["ndt"] = Ndt
    };

    /// <summary>Checks the sent values and returns them as saved: each once, in the order of the form, comma separated.</summary>
    public static string Join(IReadOnlyList<string> values)
    {
        var unknown = values.FirstOrDefault(value => Options.All(option => option.Value != value));
        if (unknown is not null)
            throw new ArgumentException($"'{unknown}' is not a test type; use {string.Join(", ", Options.Select(option => option.Value))}.");
        return string.Join(",", Options.Select(option => option.Value).Where(values.Contains));
    }

    /// <param name="saved">The saved ticks, or null when nobody ever ticked a box.</param>
    /// <param name="text">The free text <c>testType</c>.</param>
    public static TestTypeSelection Selected(string? saved, string? text)
    {
        var free = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        if (saved is not null)
        {
            var ticked = saved.Split(',', StringSplitOptions.RemoveEmptyEntries);
            return new TestTypeSelection(ticked, ticked.Contains(Other) ? free : null);
        }

        if (free is null) return new TestTypeSelection([], null);
        var name = new string(free.ToLowerInvariant().Replace("&", "and").Where(char.IsLetterOrDigit).ToArray());
        return Names.TryGetValue(name, out var box) ? new TestTypeSelection([box], null) : new TestTypeSelection([Other], free);
    }
}
