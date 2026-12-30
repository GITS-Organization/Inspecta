using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Inspecta.Domain.Entities;

/// <summary>
/// How a company writes its quotation numbers and where its sequence starts, for example <c>INT/{number}/{year} rev01</c> from 614. One row per
/// company; without one nothing is suggested. There is no counter to keep: the next number is the first one from the start that is not taken,
/// so a number typed far ahead by mistake does not move the sequence.
/// </summary>
public sealed partial class QuotationNumberFormat
{
    public const int MaxStartAt = 99_999_999;
    public const int MaxMinDigits = 8;

    private Regex? reader;

    private QuotationNumberFormat() { }

    /// <summary>The company, the same id as the tenant everywhere else.</summary>
    public Guid ManagerId { get; private set; }

    /// <summary>The text of the number with <c>{number}</c> once, and optionally <c>{year}</c>, <c>{yy}</c> or <c>{month}</c>.</summary>
    public string Pattern { get; private set; } = string.Empty;

    public int StartAt { get; private set; }

    /// <summary>The year <see cref="StartAt"/> was given for; later years of a yearly sequence start from 1.</summary>
    public int StartYear { get; private set; }

    public bool RestartsEachYear { get; private set; }

    /// <summary>The number is filled with zeros up to this many digits.</summary>
    public int MinDigits { get; private set; } = 1;

    public DateTimeOffset UpdatedAt { get; private set; }
    public Guid? UpdatedById { get; private set; }

    public static QuotationNumberFormat Create(Guid companyId)
    {
        if (companyId == Guid.Empty) throw new ArgumentException("Company is required.", nameof(companyId));
        return new QuotationNumberFormat { ManagerId = companyId };
    }

    /// <summary>Replaces the format. One that cannot work throws an <see cref="ArgumentException"/> that says why; nothing is changed then.</summary>
    public void Update(string? pattern, int startAt, bool restartsEachYear, int minDigits, Guid? updatedById, DateOnly today)
    {
        var text = pattern?.Trim() ?? string.Empty;
        if (text.Length == 0) throw new ArgumentException("Enter the number format, for example INT/{number}/{year} rev01.");
        if (text.Any(char.IsControl)) throw new ArgumentException("The number format cannot contain control characters.");
        var tokens = Token().Matches(text).Select(match => match.Value).ToArray();
        if (tokens.FirstOrDefault(token => token is not ("{number}" or "{year}" or "{yy}" or "{month}")) is { } unknown)
            throw new ArgumentException($"{unknown} is not known in the number format. Use {{number}}, {{year}}, {{yy}} or {{month}}.");
        if (!tokens.Contains("{number}")) throw new ArgumentException("The number format must contain {number}.");
        if (tokens.Distinct().Count() != tokens.Length) throw new ArgumentException("Each part of the number format can be used once.");
        if (tokens.Contains("{year}") && tokens.Contains("{yy}")) throw new ArgumentException("Use {year} or {yy} once, not both.");
        if (restartsEachYear && !tokens.Contains("{year}") && !tokens.Contains("{yy}"))
            throw new ArgumentException("A sequence that restarts every year needs {year} or {yy} in the number format, or numbers would repeat.");
        if (startAt is < 1 or > MaxStartAt) throw new ArgumentException($"The number to start from must be from 1 to {MaxStartAt}.");
        if (minDigits is < 1 or > MaxMinDigits) throw new ArgumentException($"The digits of the number must be from 1 to {MaxMinDigits}.");
        var longest = Render(text, MaxStartAt, minDigits, today);
        if (longest.Length > Quote.MaxProposalNumberLength)
            throw new ArgumentException($"The number format is too long: a number can have {Quote.MaxProposalNumberLength} characters.");
        // What is written must be read back as the same number, or a taken number would not be recognised.
        if (Read(ReaderOf(text), TakenQuotationNumber.KeyOf(Render(text, startAt, minDigits, today)))?.Number != startAt)
            throw new ArgumentException("The number format cannot be read back: {number} must stand apart from the revision and the other parts.");

        // Saving another detail next year with the same start must not move this year's sequence back to it.
        var startYear = Pattern.Length > 0 && startAt == StartAt && restartsEachYear == RestartsEachYear ? StartYear : today.Year;
        (Pattern, StartAt, StartYear, RestartsEachYear, MinDigits) = (text, startAt, startYear, restartsEachYear, minDigits);
        reader = null;
        UpdatedAt = DateTimeOffset.UtcNow;
        UpdatedById = updatedById;
    }

    /// <summary>The number written the way the company writes it.</summary>
    public string Render(int number, DateOnly day) => Render(Pattern, number, MinDigits, day);

    /// <summary>The place of a number (its <see cref="TakenQuotationNumber.KeyOf"/>) in the sequence; empty when it is written in another shape.</summary>
    public (int Number, int? Year)? Read(string key) => Read(reader ??= ReaderOf(Pattern), key);

    /// <summary>The first number of the sequence that is not taken.</summary>
    public int NextFree(IEnumerable<(int Number, int? Year)> taken, DateOnly day)
    {
        var used = taken.Where(item => !RestartsEachYear || item.Year == day.Year).Select(item => item.Number).ToHashSet();
        var next = RestartsEachYear && day.Year != StartYear ? 1 : StartAt;
        while (used.Contains(next)) next++;
        return next;
    }

    private static string Render(string pattern, int number, int minDigits, DateOnly day) => Token().Replace(pattern, match => match.Value switch
    {
        "{number}" => number.ToString("D" + minDigits, CultureInfo.InvariantCulture),
        "{year}" => day.Year.ToString("D4", CultureInfo.InvariantCulture),
        "{yy}" => (day.Year % 100).ToString("D2", CultureInfo.InvariantCulture),
        "{month}" => day.Month.ToString("D2", CultureInfo.InvariantCulture),
        _ => match.Value
    });

    private static (int Number, int? Year)? Read(Regex reader, string key)
    {
        var match = reader.Match(key);
        if (!match.Success) return null;
        int? year = match.Groups["year"].Success ? Value("year") : match.Groups["yy"].Success ? 2000 + Value("yy") : null;
        return (Value("number"), year);

        int Value(string part) => int.Parse(match.Groups[part].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture);
    }

    // The pattern as a reader of keys: its own text compared the way keys are, its parts as digits.
    private static Regex ReaderOf(string pattern)
    {
        var text = TakenQuotationNumber.WithoutRevision(pattern);
        var expression = new StringBuilder("^");
        var from = 0;
        foreach (var match in Token().Matches(text).Cast<Match>())
        {
            expression.Append(Literal(text[from..match.Index])).Append(match.Value switch
            {
                "{number}" => "0*(?<number>[0-9]{1,9})",
                "{year}" => "(?<year>[0-9]{4})",
                "{yy}" => "(?<yy>[0-9]{2})",
                _ => "[0-9]{2}"
            });
            from = match.Index + match.Length;
        }
        expression.Append(Literal(text[from..])).Append('$');
        return new Regex(expression.ToString(), RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

        static string Literal(string part) => Regex.Escape(TakenQuotationNumber.Compact(part));
    }

    [GeneratedRegex(@"\{[^{}]*\}", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex Token();
}
