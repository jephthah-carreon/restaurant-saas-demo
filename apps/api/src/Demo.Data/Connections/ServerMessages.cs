using System.Data.Common;
using Microsoft.Data.SqlClient;

namespace Demo.Data.Connections;

/// <summary>Passes on what SQL Server says besides rows, such as the statistics of a query, until it is disposed of.</summary>
internal sealed class ServerMessages : IDisposable
{
    private readonly SqlConnection _connection;
    private readonly Action<string> _onMessage;

    public ServerMessages(DbConnection connection, Action<string> onMessage)
    {
        _connection = (SqlConnection)connection;
        _onMessage = onMessage;
        _connection.InfoMessage += Tell;
    }

    public void Dispose() => _connection.InfoMessage -= Tell;

    private void Tell(object sender, SqlInfoMessageEventArgs message) => _onMessage(message.Message);
}
