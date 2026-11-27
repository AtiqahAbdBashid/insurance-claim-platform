using System.Security.Cryptography;
using ClaimsPlatform.SharedKernel.Markets;

namespace ClaimsPlatform.Modules.Claims.Domain;

/// <summary>{MarketCode}-{yyyy}-{8 random Crockford base32 chars} (ARCHITECTURE.md §6.1, D16).</summary>
public static class ClaimReferenceGenerator
{
    /// <summary>Crockford base32: digits plus letters excluding I, L, O, U.</summary>
    public const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    public const int RandomLength = 8;

    public static string Generate(MarketDefinition market, DateTime nowUtc)
    {
        Span<char> suffix = stackalloc char[RandomLength];
        for (var i = 0; i < RandomLength; i++) suffix[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        return $"{market.Code}-{market.LocalDate(nowUtc).Year:D4}-{new string(suffix)}";
    }
}
