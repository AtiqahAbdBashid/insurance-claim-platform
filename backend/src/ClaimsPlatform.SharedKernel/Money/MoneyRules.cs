using System.Globalization;
using System.Text.RegularExpressions;
using ClaimsPlatform.SharedKernel.Errors;

namespace ClaimsPlatform.SharedKernel.Money;

/// <summary>
/// Financial amount rules (ARCHITECTURE.md §6.3, §6.3.1). All arithmetic uses System.Decimal; nothing converts via double.
/// </summary>
public static partial class MoneyRules
{
    /// <summary>Database precision is DECIMAL(18,4); SQLite does not enforce it (§6.3.2), so these rules do.</summary>
    public const int MaxStoredScale = 4;
    public const int MaxIntegerDigits = 14;

    // [0-9] rather than \d: in .NET, \d matches any Unicode digit.
    [GeneratedRegex(@"^(0|[1-9][0-9]{0,13})(\.[0-9]{1,4})?$", RegexOptions.CultureInvariant)]
    private static partial Regex AmountPattern();

    /// <summary>Parses a decimal-string amount for a currency with <paramref name="currencyDecimals"/> minor units.</summary>
    public static bool TryParse(string? input, int currencyDecimals, out decimal value, out string? error)
    {
        value = 0m;
        if (input is null) { error = "An amount is required."; return false; }
        if (!AmountPattern().IsMatch(input))
        {
            error = "Amount must be a plain decimal string such as \"4200.50\" (digits, optional single '.', at most 14 integer and 4 fraction digits).";
            return false;
        }

        var dot = input.IndexOf('.');
        var scale = dot < 0 ? 0 : input.Length - dot - 1;
        if (scale > currencyDecimals)
        {
            error = $"Amount has {scale} decimal places; this currency allows at most {currencyDecimals}.";
            return false;
        }

        value = decimal.Parse(input, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        if (value <= 0m) { error = "Amount must be greater than zero."; return false; }

        error = null;
        return true;
    }

    /// <summary>Domain invariant: same rules for values that did not come from a string (e.g. seed data).</summary>
    public static void EnsureValid(decimal value, int currencyDecimals, string field)
    {
        if (value <= 0m) throw new DomainValidationException($"{field} must be greater than zero.");
        if (decimal.Round(value, currencyDecimals) != value)
            throw new DomainValidationException($"{field} has more decimal places than the currency allows ({currencyDecimals}).");
        if (decimal.Truncate(value) >= 100_000_000_000_000m)
            throw new DomainValidationException($"{field} exceeds {MaxIntegerDigits} integer digits.");
    }

    /// <summary>Formats with exactly the currency's minor units, invariant culture, no grouping: "4200.50".</summary>
    public static string Format(decimal value, int currencyDecimals) =>
        decimal.Round(value, currencyDecimals, MidpointRounding.ToEven)
               .ToString(currencyDecimals == 0 ? "0" : "0." + new string('0', currencyDecimals), CultureInfo.InvariantCulture);
}
