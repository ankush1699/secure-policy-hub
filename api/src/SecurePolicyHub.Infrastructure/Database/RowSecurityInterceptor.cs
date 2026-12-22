using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SecurePolicyHub.Application;

namespace SecurePolicyHub.Infrastructure.Database;

/// <summary>
/// Tells PostgreSQL who is asking, every time a connection is opened. Connections come from a pool
/// and were used by someone else before, so an empty value has to be set as well.
/// </summary>
internal sealed class RowSecurityInterceptor(IRequestContext request) : DbConnectionInterceptor
{
    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var command = SetUser(connection);
        command.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(
        DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        await using var command = SetUser(connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private DbCommand SetUser(DbConnection connection)
    {
        var command = connection.CreateCommand();
        command.CommandText = "SELECT set_config('app.user_id', @user, false)";
        var user = command.CreateParameter();
        user.ParameterName = "user";
        user.Value = request.Caller?.UserId.ToString() ?? "";
        command.Parameters.Add(user);
        return command;
    }
}
