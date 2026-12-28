using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Demo.Data.Connections;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Demo.Data.Performance;

/// <summary>What a query returned and what it cost.</summary>
/// <param name="Rows">Its rows as text, to compare with those of another query of the same shape.</param>
/// <param name="Time">From sending it to its last row.</param>
/// <param name="PagesRead">The 8 KB pages it read from memory or disk; 0 when its rows were counted.</param>
/// <param name="RowsRead">The rows it read from tables and indexes to work out its own; 0 when its pages were counted.</param>
public sealed record MeasuredQuery(IReadOnlyList<string> Rows, TimeSpan Time, long PagesRead, long RowsRead);

/// <summary>Runs EF Core queries with a hint and reads what SQL Server says about them (D13.1).</summary>
public static partial class MeasuredQueries
{
    private const int TimeoutSeconds = 60;
    private const int SqlTimeout = -2;
    private const string ShowplanNamespace = "http://schemas.microsoft.com/sqlserver/2004/07/showplan";

    /// <summary>Runs the query and counts the pages it reads.</summary>
    /// <param name="db">The context the query is from.</param>
    /// <param name="query">The query.</param>
    /// <param name="useColumnstore">Whether SQL Server may choose a columnstore index.</param>
    /// <param name="cancellationToken">Stops it.</param>
    /// <exception cref="TimeoutException">It took longer than a minute.</exception>
    public static Task<MeasuredQuery> MeasureAsync(this DemoDbContext db, IQueryable query, bool useColumnstore, CancellationToken cancellationToken) =>
        RunAsync(db, query, useColumnstore, "SET STATISTICS IO ON;", "SET STATISTICS IO OFF;", cancellationToken);

    /// <summary>
    /// Runs the query and counts the rows it reads, which are in its plan. Collecting the plan takes time, so this run
    /// isn't one to measure. The login needs SHOWPLAN, which only the performance database gives it.
    /// </summary>
    /// <inheritdoc cref="MeasureAsync"/>
    public static Task<MeasuredQuery> CountRowsReadAsync(this DemoDbContext db, IQueryable query, bool useColumnstore, CancellationToken cancellationToken) =>
        RunAsync(db, query, useColumnstore, "SET STATISTICS XML ON;", "SET STATISTICS XML OFF;", cancellationToken);

    /// <summary>The server, its edition and how many orders the database has.</summary>
    public static async Task<(string Server, string Edition, long Orders)> DescribeDatabaseAsync(this DemoDbContext db, CancellationToken cancellationToken)
    {
        var orders = db.Orders.EntityType.GetSchemaQualifiedTableName();
        var version = await db.Database.SqlQuery<string>($"SELECT @@VERSION AS Value").SingleAsync(cancellationToken);
        var edition = await db.Database.SqlQuery<string>($"SELECT CAST(SERVERPROPERTY('Edition') AS nvarchar(128)) AS Value").SingleAsync(cancellationToken);
        // Counting a million rows for a caption would take longer than most of the reports.
        var count = await db.Database.SqlQuery<long>(
            $"SELECT ISNULL(SUM(rows), 0) AS Value FROM sys.partitions WHERE object_id = OBJECT_ID({orders}) AND index_id IN (0, 1)").SingleAsync(cancellationToken);
        return (ServerName().Match(version).Value, edition.Replace(" (64-bit)", "", StringComparison.Ordinal), count);
    }

    private static async Task<MeasuredQuery> RunAsync(
        DemoDbContext db, IQueryable query, bool useColumnstore, string before, string after, CancellationToken cancellationToken)
    {
        await db.Database.OpenConnectionAsync(cancellationToken);
        var pages = 0L;
        try
        {
            await using var command = query.CreateDbCommand();
            await SetAsync(command.Connection!, before, cancellationToken);
            using var messages = new ServerMessages(command.Connection!, CountPages);
            // Two processors, as many as the planned server gives SQL Server, so a larger one measures the same.
            command.CommandText += useColumnstore ? "\nOPTION (MAXDOP 2)" : "\nOPTION (IGNORE_NONCLUSTERED_COLUMNSTORE_INDEX, MAXDOP 2)";
            command.CommandTimeout = TimeoutSeconds;
            var clock = Stopwatch.StartNew();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            var rows = await RowsAsync(reader, cancellationToken);
            var time = clock.Elapsed;
            var rowsRead = 0L;
            while (await reader.NextResultAsync(cancellationToken))
            {
                while (await reader.ReadAsync(cancellationToken))
                {
                    rowsRead += RowsReadIn(reader.GetString(0));
                }
            }

            await reader.DisposeAsync();
            await SetAsync(command.Connection!, after, cancellationToken);
            return new(rows, time, pages, rowsRead);
        }
        catch (SqlException exception) when (exception.Number == SqlTimeout)
        {
            throw new TimeoutException($"A query took longer than {TimeoutSeconds} seconds.", exception);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }

        void CountPages(string message) =>
            pages += PagesRead().Matches(message).Sum(match => long.Parse(match.Groups[1].ValueSpan, CultureInfo.InvariantCulture));
    }

    private static async Task SetAsync(DbConnection connection, string option, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = option;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<List<string>> RowsAsync(DbDataReader reader, CancellationToken cancellationToken)
    {
        List<string> rows = [];
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(string.Join('|', Enumerable.Range(0, reader.FieldCount).Select(column => Text(reader.GetValue(column)))));
        }

        return rows;
    }

    /// <summary>The same for the same amount, whatever number type and scale a view gives it.</summary>
    private static string Text(object value) => value switch
    {
        decimal number => number.ToString("0.############", CultureInfo.InvariantCulture),
        DateTime day => day.ToString("O", CultureInfo.InvariantCulture),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "",
    };

    /// <summary>The rows every scan and seek of the plan read, before any filter on them, except those a columnstore index can apply itself.</summary>
    private static long RowsReadIn(string plan) => XDocument.Parse(plan)
        .Descendants(Showplan("RelOp"))
        .Sum(step =>
        {
            var isColumnstore = step.Elements(Showplan("IndexScan")).Any(scan => (string?)scan.Attribute("Storage") == "ColumnStore");
            return step.Elements(Showplan("RunTimeInformation")).Elements(Showplan("RunTimeCountersPerThread"))
                .Sum(counters => Count(counters, "ActualRowsRead")
                    // A columnstore scan has only the rows it passed on, and those it added up itself.
                    ?? (isColumnstore ? (Count(counters, "ActualRows") ?? 0) + (Count(counters, "ActualLocallyAggregatedRows") ?? 0) : 0));
        });

    private static XName Showplan(string name) => XName.Get(name, ShowplanNamespace);

    private static long? Count(XElement counters, string name) => (long?)counters.Attribute(name);

    // Columnstore pages are counted apart, as "lob logical reads".
    [GeneratedRegex(@"logical reads (\d+)")]
    private static partial Regex PagesRead();

    [GeneratedRegex(@"SQL Server \d+")]
    private static partial Regex ServerName();
}
