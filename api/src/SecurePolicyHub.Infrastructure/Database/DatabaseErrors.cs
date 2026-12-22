using Microsoft.Data.SqlClient;
using Npgsql;

namespace SecurePolicyHub.Infrastructure.Database;

/// <summary>The same two situations have different error codes in each database.</summary>
internal static class DatabaseErrors
{
    // SQL Server
    private const int DuplicateKeyInIndex = 2601;
    private const int DuplicateKeyInConstraint = 2627;
    private const int Deadlock = 1205;

    public static bool IsUniqueViolation(this Exception exception) => Causes(exception).Any(cause => cause is
        PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }
        or SqlException { Number: DuplicateKeyInIndex or DuplicateKeyInConstraint });

    /// <summary>
    /// Two transactions got in each other's way and the database cancelled one. PostgreSQL notices a
    /// broken serializable order, SQL Server takes locks and ends up in a deadlock.
    /// </summary>
    public static bool IsTransactionConflict(this Exception exception) => Causes(exception).Any(cause => cause is
        PostgresException { SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected }
        or SqlException { Number: Deadlock });

    // EF Core wraps the original error once or twice, depending on where it happens.
    private static IEnumerable<Exception> Causes(Exception exception)
    {
        for (var cause = exception; cause is not null; cause = cause.InnerException)
        {
            yield return cause;
        }
    }
}
