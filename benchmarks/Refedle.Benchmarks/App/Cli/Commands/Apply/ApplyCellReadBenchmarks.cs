using System.Globalization;
using System.Text;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Jobs;
using Refedle.App.Cli;
using Refedle.App.Cli.Commands.Apply;
using Refedle.App.Cli.IO.Factories;
using Refedle.App.Cli.IO.Json;
using Refedle.Engine;
using Refedle.Engine.Filtering;
using Refedle.Engine.IO.DrillDown;
using Refedle.Engine.Models.Actions;

namespace Refedle.Benchmarks.App.Cli.Commands.Apply;

/// <summary>
/// Measures the read side of apply including filter evaluation and every output cell, for
/// Full Aggregation DrillDown over JSON Lines. Every record passes the filter, so all output
/// cells of all records are read. Writing is excluded.
/// </summary>
[SimpleJob(RuntimeMoniker.Net11_0)]
[MemoryDiagnoser]
public class ApplyCellReadBenchmarks
{
    private const int RowCount = 20_000;

    private static readonly KeyPathSegment[] _keyPath = [new("row", KeyPathSegmentKind.Key)];

    private string _path = string.Empty;
    private string[] _columnNames = [];
    private BatchOutputSchema _schema = null!;

    /// <summary>Which columns of each record are used.</summary>
    [Params(CellReadShape.AllOfFive, CellReadShape.AllOfFifty, CellReadShape.FirstTwoOfFifty, CellReadShape.LastTwoOfFifty)]
    public CellReadShape Shape { get; set; }

    /// <summary>Generates the input and runs the measured method once so a broken setup fails before timing.</summary>
    [GlobalSetup]
    public void Setup()
    {
        int columnCount = Shape == CellReadShape.AllOfFive ? 5 : 50;
        _columnNames = [.. Enumerable.Range(0, columnCount)
            .Select(static i => string.Create(CultureInfo.InvariantCulture, $"column{i}"))];

        string[] outputNames = Shape switch
        {
            CellReadShape.FirstTwoOfFifty => _columnNames[..2],
            CellReadShape.LastTwoOfFifty => _columnNames[^2..],
            _ => _columnNames,
        };
        FilterSpec filter = new(
            Array.IndexOf(_columnNames, outputNames[0]), ComparisonType.Text, FilterOperator.StartsWith, "value");
        _schema = new BatchOutputSchema([.. outputNames.Select(static n => new BatchOutputColumn(n, n))], [filter]);

        _path = Path.Combine(Path.GetTempPath(), $"apply_cell_read_benchmark_{Guid.NewGuid()}.jsonl");
        WriteInput();

        try
        {
            _ = ReadAllCellsAsync().GetAwaiter().GetResult();
        }
        catch
        {
            File.Delete(_path);
            throw;
        }
    }

    /// <summary>Deletes the temporary input file.</summary>
    [GlobalCleanup]
    public void Cleanup() => File.Delete(_path);

    /// <summary>Reads 20,000 rows, evaluating the filter and reading every output cell.</summary>
    [Benchmark]
    public async Task<long> ReadAllCellsAsync()
    {
        // The reader is a mutable struct, so it must live in a plain local rather than a using variable.
        JsonLinesRecordReader reader = await new JsonLinesRecordReaderFactory().CreateAsync(
            _path, _keyPath, _columnNames, _schema, NullAppLogger.Instance, new IssueCollector(), CancellationToken.None).ConfigureAwait(false);
        try
        {
            long records = 0;
            long chars = 0;
            while (await reader.MoveNextAsync(CancellationToken.None).ConfigureAwait(false))
            {
                if (!reader.EvaluateFilters())
                {
                    continue;
                }

                records++;
                for (int i = 0; i < _schema.Columns.Count; i++)
                {
                    chars += reader.GetCellData(i).Value.Length;
                }
            }

            return records == RowCount
                ? chars
                : throw new InvalidOperationException($"Expected {RowCount} records but read {records}.");
        }
        finally
        {
            reader.Dispose();
        }
    }

    private void WriteInput()
    {
        using StreamWriter writer = new(_path, append: false, new UTF8Encoding(false));
        StringBuilder sb = new();
        for (int i = 0; i < RowCount; i++)
        {
            sb.Clear();
            sb.Append("""{"row":{""");
            sb.AppendJoin(',', _columnNames.Select(n => $"\"{n}\":\"value{i.ToString(CultureInfo.InvariantCulture)}\""));
            sb.Append("}}");
            writer.WriteLine(sb);
        }
    }

    private sealed class NullAppLogger : IAppLogger
    {
        public static NullAppLogger Instance { get; } = new();

        public ValueTask WriteInfoAsync(string message) => ValueTask.CompletedTask;

        public ValueTask WriteWarningAsync(string message) => ValueTask.CompletedTask;

        public ValueTask WriteErrorAsync(string message) => ValueTask.CompletedTask;
    }
}
