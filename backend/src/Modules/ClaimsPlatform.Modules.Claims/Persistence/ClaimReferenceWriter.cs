using ClaimsPlatform.Modules.Claims.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ClaimsPlatform.Modules.Claims.Persistence;

/// <summary>
/// Decides whether a failed save was caused by a duplicate <c>Claims.ClaimNumber</c>, and nothing else.
/// Provider-specific, so implemented in Infrastructure (SQLite) and swappable for another database.
/// </summary>
public interface IClaimNumberConflictDetector
{
    bool IsDuplicateClaimNumber(DbUpdateException exception);
}

/// <summary>
/// Persistence boundary for new claims (ARCHITECTURE.md §6.1, D16): the unique index is the guarantee. Only a
/// duplicate-ClaimNumber violation triggers a retry with a new reference, at most <see cref="MaxAttempts"/> attempts
/// in total. Any other database error propagates unchanged. Exhaustion throws <see cref="ClaimReferenceGenerationException"/>.
/// </summary>
public static class ClaimReferenceWriter
{
    public const int MaxAttempts = 3;

    public static async Task<Claim> AddWithUniqueReferenceAsync(DbContext db, IClaimNumberConflictDetector conflicts,
        Func<string> nextReference, Func<string, Claim> createClaim, ILogger logger, CancellationToken ct = default)
    {
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            var claim = createClaim(nextReference());
            db.Add(claim);
            try
            {
                await db.SaveChangesAsync(ct);
                return claim;
            }
            catch (DbUpdateException ex) when (conflicts.IsDuplicateClaimNumber(ex))
            {
                logger.LogWarning("Claim reference collision on attempt {Attempt}/{Max}.", attempt, MaxAttempts);
                db.Entry(claim).State = EntityState.Detached;
                foreach (var a in claim.Activities) db.Entry(a).State = EntityState.Detached;
            }
        }

        logger.LogError("Claim reference generation exhausted after {Max} attempts.", MaxAttempts);
        throw new ClaimReferenceGenerationException(MaxAttempts);
    }
}
