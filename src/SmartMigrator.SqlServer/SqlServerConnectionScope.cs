using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace SmartMigrator.SqlServer;

/// <summary>
/// DbContext'in bağlantısını kullanır; kapalıysa açar ve iş bitince yalnızca kendi açtığını kapatır.
/// Komutlar varsa context'in aktif transaction'ına katılır.
/// </summary>
internal static class SqlServerConnectionScope
{
    public static async Task<T> RunAsync<T>(DbContext context, Func<SqlConnection, SqlTransaction?, Task<T>> work, CancellationToken ct)
    {
        var connection = (SqlConnection)context.Database.GetDbConnection();
        var openedHere = connection.State != ConnectionState.Open;
        if (openedHere)
            await connection.OpenAsync(ct);
        try
        {
            var tx = context.Database.CurrentTransaction?.GetDbTransaction() as SqlTransaction;
            return await work(connection, tx);
        }
        finally
        {
            if (openedHere)
                await connection.CloseAsync();
        }
    }
}
