using ClaimsPlatform.Modules.Claims.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ClaimsPlatform.Infrastructure.Persistence;

/// <summary>
/// SQLite classification of duplicate claim references, using structured error codes first:
/// <c>SqliteErrorCode</c> 19 (SQLITE_CONSTRAINT) and <c>SqliteExtendedErrorCode</c> 2067 (SQLITE_CONSTRAINT_UNIQUE).
/// SQLite exposes no structured constraint or index name, so the violated column is identified from its fixed
/// "UNIQUE constraint failed: Claims.ClaimNumber" text. This is a documented limitation (ARCHITECTURE.md §6.1),
/// pinned by regression tests. Foreign-key, NOT NULL, CHECK and other unique violations never match.
/// </summary>
public sealed class SqliteClaimNumberConflictDetector : IClaimNumberConflictDetector
{
    public const int SqliteConstraint = 19;
    public const int SqliteConstraintUnique = 2067;
    private const string ClaimNumberColumn = "Claims.ClaimNumber";

    public bool IsDuplicateClaimNumber(DbUpdateException exception) =>
        exception.InnerException is SqliteException
        {
            SqliteErrorCode: SqliteConstraint,
            SqliteExtendedErrorCode: SqliteConstraintUnique,
        } sqlite
        && sqlite.Message.Contains(ClaimNumberColumn, StringComparison.Ordinal);
}
