using System.Globalization;
using System.Text;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Jobs;
using Refedle.App.Cli;
using Refedle.App.Cli.Commands.Apply;
using Refedle.App.Cli.IO;
using Refedle.App.Cli.IO.Factories;
using Refedle.Engine;
using Refedle.Engine.IO.DrillDown;
using Refedle.Engine.Types;

namespace Refedle.Benchmarks.App.Cli.Commands.Apply;

/// <summary>
/// Measures the read side of apply for JSON inputs: column name resolution, reader creation,
/// and a full forward pass over every record. Writing is excluded so read-path differences
/// are not hidden by output cost. Setup generates and reads every input once, so measurements
/// reflect a warm OS page cache rather than cold-disk performance.
/// </summary>
[SimpleJob(RuntimeMoniker.Net11_0)]
[SimpleJob(RuntimeMoniker.NativeAot11_0)]
[MemoryDiagnoser]
public class ApplyInputReadBenchmarks
{
    // Two children per record so the DrillDown paths exercise multi-row expansion.
    private const int ChildrenPerRecord = 2;

    private static readonly string[] _bareColumnNames = ["id", "name", "age", "score", "active"];
    private static readonly string[] _drillDownColumnNames = ["orderId", "item", "qty", "price"];
    private static readonly KeyPathSegment[] _ordersKeyPath = [new("orders", KeyPathSegmentKind.Key)];

    private string _jsonLinesPath = string.Empty;
    private string _jsonLinesDrillDownPath = string.Empty;
    private string _jsonArrayPath = string.Empty;
    private BatchOutputSchema _bareSchema = null!;
    private BatchOutputSchema _drillDownSchema = null!;

    /// <summary>Number of input records (lines for JSON Lines, top-level elements for JSON Array).</summary>
    [Params(100_000, 1_000_000)]
    public int RowCount { get; set; }

    private long ExpectedDrillDownCount => (long)RowCount * ChildrenPerRecord;

    /// <summary>
    /// Generates the three input files, verifies each path resolves exactly the expected column
    /// names, and runs every measured method once so a broken input or reader fails before timing.
    /// Files created so far are deleted if any step fails, because GlobalCleanup does not run then.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        string prefix = Path.Combine(Path.GetTempPath(), $"apply_input_read_benchmark_{Guid.NewGuid()}");
        _jsonLinesPath = $"{prefix}_bare.jsonl";
        _jsonLinesDrillDownPath = $"{prefix}_drilldown.jsonl";
        _jsonArrayPath = $"{prefix}_drilldown.json";

        try
        {
            WriteLines(_jsonLinesPath, static (sb, i) => AppendBareRecord(sb, i));
            WriteLines(_jsonLinesDrillDownPath, static (sb, i) => AppendDrillDownRecord(sb, i));
            WriteJsonArray(_jsonArrayPath);

            VerifyColumnNames(DataFormat.JsonLines, _jsonLinesPath, null, _bareColumnNames);
            VerifyColumnNames(DataFormat.JsonLines, _jsonLinesDrillDownPath, _ordersKeyPath, _drillDownColumnNames);
            VerifyColumnNames(DataFormat.JsonArray, _jsonArrayPath, _ordersKeyPath, _drillDownColumnNames);

            // The schema is built here, not in the measured methods, to keep it out of the timed
            // scope; the verified names above guarantee it matches what the methods resolve.
            _bareSchema = BuildSchema(_bareColumnNames);
            _drillDownSchema = BuildSchema(_drillDownColumnNames);

            _ = ReadJsonLinesAsync().GetAwaiter().GetResult();
            _ = ReadJsonLinesDrillDownAsync().GetAwaiter().GetResult();
            _ = ReadJsonArrayDrillDownAsync().GetAwaiter().GetResult();
        }
        catch
        {
            DeleteInputFiles();
            throw;
        }
    }

    /// <summary>Deletes the temporary input files.</summary>
    [GlobalCleanup]
    public void Cleanup() => DeleteInputFiles();

    /// <summary>Reads a JSON Lines file without DrillDown, from column resolution to the last record.</summary>
    [Benchmark(Description = "JSON Lines, no DrillDown")]
    public async Task<long> ReadJsonLinesAsync()
    {
        IReadOnlyList<string> columnNames = await ResolveColumnNamesAsync(
            DataFormat.JsonLines, _jsonLinesPath, null).ConfigureAwait(false);

        long count = await ReadAllAsync(
            new JsonLinesRecordReaderFactory().CreateAsync(
                _jsonLinesPath, null, columnNames, _bareSchema, NullAppLogger.Instance, new IssueCollector(), CancellationToken.None)).ConfigureAwait(false);
        VerifyCount(count, RowCount);
        return count;
    }

    /// <summary>Reads a JSON Lines file with a DrillDown KeyPath, from column resolution to the last record.</summary>
    [Benchmark(Description = "JSON Lines, DrillDown")]
    public async Task<long> ReadJsonLinesDrillDownAsync()
    {
        IReadOnlyList<string> columnNames = await ResolveColumnNamesAsync(
            DataFormat.JsonLines, _jsonLinesDrillDownPath, _ordersKeyPath).ConfigureAwait(false);

        long count = await ReadAllAsync(
            new JsonLinesRecordReaderFactory().CreateAsync(
                _jsonLinesDrillDownPath, _ordersKeyPath, columnNames, _drillDownSchema, NullAppLogger.Instance, new IssueCollector(), CancellationToken.None)).ConfigureAwait(false);
        VerifyCount(count, ExpectedDrillDownCount);
        return count;
    }

    /// <summary>Reads a JSON Array file with a DrillDown KeyPath, from column resolution to the last record.</summary>
    [Benchmark(Description = "JSON Array, DrillDown")]
    public async Task<long> ReadJsonArrayDrillDownAsync()
    {
        IReadOnlyList<string> columnNames = await ResolveColumnNamesAsync(
            DataFormat.JsonArray, _jsonArrayPath, _ordersKeyPath).ConfigureAwait(false);

        long count = await ReadAllAsync(
            new JsonArrayRecordReaderFactory().CreateAsync(
                _jsonArrayPath, _ordersKeyPath, columnNames, _drillDownSchema, NullAppLogger.Instance, new IssueCollector(), CancellationToken.None)).ConfigureAwait(false);
        VerifyCount(count, ExpectedDrillDownCount);
        return count;
    }

    private static async Task<IReadOnlyList<string>> ResolveColumnNamesAsync(
        DataFormat format,
        string path,
        IReadOnlyList<KeyPathSegment>? keyPath)
    {
        Result<IReadOnlyList<string>> result = await ColumnNameResolver.ResolveColumnNamesAsync(
            format, path, keyPath, CancellationToken.None).ConfigureAwait(false);
        return result.IsFailure
            ? throw new InvalidOperationException($"Column resolution failed: {result.Error}")
            : result.Value;
    }

    private static void VerifyColumnNames(
        DataFormat format,
        string path,
        IReadOnlyList<KeyPathSegment>? keyPath,
        string[] expected)
    {
        IReadOnlyList<string> actual = ResolveColumnNamesAsync(format, path, keyPath).GetAwaiter().GetResult();
        if (!actual.SequenceEqual(expected, StringComparer.Ordinal))
        {
            throw new InvalidOperationException(
                $"Expected columns [{string.Join(", ", expected)}] but resolved [{string.Join(", ", actual)}].");
        }
    }

    private void DeleteInputFiles()
    {
        // File.Delete ignores missing files but rejects empty paths, which setup may not have assigned yet.
        foreach (string path in (string[])[_jsonLinesPath, _jsonLinesDrillDownPath, _jsonArrayPath])
        {
            if (path.Length > 0)
            {
                File.Delete(path);
            }
        }
    }

    // The reader is a mutable struct, so it must live in a plain local: a using variable is
    // readonly and every call on it would operate on a defensive copy.
    private static async Task<long> ReadAllAsync<TReader>(ValueTask<TReader> createTask)
        where TReader : struct, IRecordReader
    {
        TReader reader = await createTask.ConfigureAwait(false);
        try
        {
            long count = 0;
            while (await reader.MoveNextAsync(CancellationToken.None).ConfigureAwait(false))
            {
                count++;
            }

            return count;
        }
        finally
        {
            reader.Dispose();
        }
    }

    private static BatchOutputSchema BuildSchema(string[] columnNames)
    {
        Result<BatchOutputSchema> result = ActionApplier.BuildOutputSchema(columnNames, []);
        return result.IsFailure
            ? throw new InvalidOperationException(result.Error)
            : result.Value;
    }

    private static void VerifyCount(long actual, long expected)
    {
        if (actual != expected)
        {
            throw new InvalidOperationException($"Expected {expected} records but read {actual}.");
        }
    }

    private void WriteLines(string path, Action<StringBuilder, int> appendRecord)
    {
        using StreamWriter writer = new(path, append: false, new UTF8Encoding(false));
        StringBuilder sb = new();
        for (int i = 0; i < RowCount; i++)
        {
            sb.Clear();
            appendRecord(sb, i);
            writer.WriteLine(sb);
        }
    }

    private void WriteJsonArray(string path)
    {
        using StreamWriter writer = new(path, append: false, new UTF8Encoding(false));
        StringBuilder sb = new();
        writer.WriteLine('[');
        for (int i = 0; i < RowCount; i++)
        {
            sb.Clear();
            if (i > 0)
            {
                sb.Append(',');
            }

            AppendDrillDownRecord(sb, i);
            writer.WriteLine(sb);
        }

        writer.Write(']');
    }

    private static void AppendBareRecord(StringBuilder sb, int i) =>
        sb.Append(CultureInfo.InvariantCulture,
            $$"""{"id":{{i}},"name":"user{{i}}","age":{{20 + (i % 50)}},"score":{{i % 100}}.5,"active":{{(i % 2 == 0 ? "true" : "false")}}}""");

    private static void AppendDrillDownRecord(StringBuilder sb, int i) =>
        sb.Append(CultureInfo.InvariantCulture,
            $$"""{"id":{{i}},"customer":"user{{i}}","orders":[{"orderId":{{i * 2}},"item":"item{{i % 100}}","qty":{{1 + (i % 5)}},"price":{{i % 100}}.5},{"orderId":{{(i * 2) + 1}},"item":"item{{(i + 1) % 100}}","qty":{{1 + ((i + 1) % 5)}},"price":{{(i + 1) % 100}}.0}]}""");

    private sealed class NullAppLogger : IAppLogger
    {
        public static NullAppLogger Instance { get; } = new();

        public ValueTask WriteInfoAsync(string message) => ValueTask.CompletedTask;

        public ValueTask WriteWarningAsync(string message) => ValueTask.CompletedTask;

        public ValueTask WriteErrorAsync(string message) => ValueTask.CompletedTask;
    }
}
