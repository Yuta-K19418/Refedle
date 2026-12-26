using System.Globalization;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Jobs;
using Refedle.App.Cli;
using Refedle.App.Cli.IO;
using Refedle.App.Cli.IO.Csv;
using Refedle.App.Cli.IO.Factories;
using Refedle.Engine;
using Refedle.Engine.IO;

namespace Refedle.Benchmarks.App.Cli.IO.Csv;

/// <summary>
/// Measures the write side of apply for CSV output, from writer creation through disposal.
/// Cell values are generated in setup so neither reading nor data generation is timed.
/// The writer is created through its factory so the factory's stream and buffer settings
/// are part of the measurement.
/// </summary>
[SimpleJob(RuntimeMoniker.Net11_0)]
[SimpleJob(RuntimeMoniker.NativeAot11_0)]
[MemoryDiagnoser]
public class CsvRecordWriterBenchmarks
{
    private const int RowCount = 100_000;
    private const int ColumnCount = 10;

    // Rows are cycled from a small pool to keep the input footprint from dominating the run.
    private const int DistinctRowCount = 100;

    // Ten values of this many chars put every record above the factory's 64 KB stream buffer.
    private const int LongValueLength = 8_000;
    private const int LongRowCount = 1_000;
    private const int DistinctLongRowCount = 10;

    private string _outputPath = string.Empty;
    private BatchOutputSchema _schema = null!;
    private string[][] _unquotedRows = [];
    private string[][] _quotedRows = [];
    private string[][] _multibyteRows = [];
    private string[][] _longRows = [];

    /// <summary>
    /// Builds the schema and cell values, then runs every measured method once so a broken
    /// writer fails before timing. The output file is deleted if that run fails, because
    /// GlobalCleanup does not run then.
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        _outputPath = Path.Combine(Path.GetTempPath(), $"csv_record_writer_benchmark_{Guid.NewGuid()}.csv");
        _schema = BuildSchema();
        _unquotedRows = BuildRows(DistinctRowCount, CreateUnquotedValue);
        _quotedRows = BuildRows(DistinctRowCount, CreateQuotedMixValue);
        _multibyteRows = BuildRows(DistinctRowCount, CreateMultibyteValue);
        _longRows = BuildRows(DistinctLongRowCount, CreateLongValue);

        try
        {
            Write100kUnquotedRowsAsync().GetAwaiter().GetResult();
            Write100kQuotedMixRowsAsync().GetAwaiter().GetResult();
            Write100kMultibyteRowsAsync().GetAwaiter().GetResult();
            Write1kLongRowsAsync().GetAwaiter().GetResult();
        }
        catch
        {
            File.Delete(_outputPath);
            throw;
        }
    }

    /// <summary>Deletes the temporary output file.</summary>
    [GlobalCleanup]
    public void Cleanup() => File.Delete(_outputPath);

    /// <summary>Writes rows whose values never need quoting.</summary>
    [Benchmark(Description = "100k rows x 10 columns, no quoting")]
    public Task Write100kUnquotedRowsAsync() => WriteAsync(_unquotedRows, RowCount);

    /// <summary>Writes rows where half the values contain a quote, a comma, or a line break.</summary>
    [Benchmark(Description = "100k rows x 10 columns, half quoted")]
    public Task Write100kQuotedMixRowsAsync() => WriteAsync(_quotedRows, RowCount);

    /// <summary>Writes rows of Japanese text and emoji, half of them needing quoting.</summary>
    [Benchmark(Description = "100k rows x 10 columns, multibyte, half quoted")]
    public Task Write100kMultibyteRowsAsync() => WriteAsync(_multibyteRows, RowCount);

    /// <summary>Writes records larger than 64 KB, half of their values needing quoting.</summary>
    [Benchmark(Description = "1k rows x 10 columns, over 64 KB per row, half quoted")]
    public Task Write1kLongRowsAsync() => WriteAsync(_longRows, LongRowCount);

    private async Task WriteAsync(string[][] rows, int rowCount)
    {
        // The writer is a mutable struct, so it must live in a plain local rather than a
        // readonly using variable.
        CsvRecordWriter writer = await new CsvRecordWriterFactory()
            .CreateAsync(_outputPath, _schema, new ConsoleAppLogger(), CancellationToken.None)
            .ConfigureAwait(false);
        try
        {
            await writer.WriteHeaderAsync(CancellationToken.None).ConfigureAwait(false);

            for (int rowIndex = 0; rowIndex < rowCount; rowIndex++)
            {
                string[] row = rows[rowIndex % rows.Length];
                await writer.WriteStartRecordAsync(CancellationToken.None).ConfigureAwait(false);
                for (int columnIndex = 0; columnIndex < ColumnCount; columnIndex++)
                {
                    writer.WriteCellData(columnIndex, new CellData(row[columnIndex], CellPresence.Value));
                }

                await writer.WriteEndRecordAsync(CancellationToken.None).ConfigureAwait(false);
            }

            await writer.WriteFooterAsync(CancellationToken.None).ConfigureAwait(false);
            await writer.FlushAsync(CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            await writer.DisposeAsync().ConfigureAwait(false);
        }
    }

    private static BatchOutputSchema BuildSchema()
    {
        string[] columnNames = new string[ColumnCount];
        for (int i = 0; i < ColumnCount; i++)
        {
            columnNames[i] = string.Create(CultureInfo.InvariantCulture, $"column{i}");
        }

        Result<BatchOutputSchema> result = ActionApplier.BuildOutputSchema(columnNames, []);
        return result.IsFailure
            ? throw new InvalidOperationException(result.Error)
            : result.Value;
    }

    private static string[][] BuildRows(int distinctRowCount, Func<int, int, string> createValue)
    {
        string[][] rows = new string[distinctRowCount][];
        for (int rowIndex = 0; rowIndex < distinctRowCount; rowIndex++)
        {
            rows[rowIndex] = new string[ColumnCount];
            for (int columnIndex = 0; columnIndex < ColumnCount; columnIndex++)
            {
                rows[rowIndex][columnIndex] = createValue(rowIndex, columnIndex);
            }
        }

        return rows;
    }

    private static string CreateUnquotedValue(int rowIndex, int columnIndex) =>
        string.Create(CultureInfo.InvariantCulture, $"value-{rowIndex}-{columnIndex}");

    // Odd columns need quoting; they rotate through each kind of triggering character.
    private static string CreateQuotedMixValue(int rowIndex, int columnIndex)
    {
        if (columnIndex % 2 == 0)
        {
            return CreateUnquotedValue(rowIndex, columnIndex);
        }

        return ((rowIndex + columnIndex) % 3) switch
        {
            0 => string.Create(CultureInfo.InvariantCulture, $"say \"{rowIndex}\""),
            1 => string.Create(CultureInfo.InvariantCulture, $"item,{rowIndex}"),
            _ => string.Create(CultureInfo.InvariantCulture, $"line\n{rowIndex}"),
        };
    }

    // Same quoting layout as CreateQuotedMixValue, with multibyte text and surrogate pairs.
    private static string CreateMultibyteValue(int rowIndex, int columnIndex)
    {
        if (columnIndex % 2 == 0)
        {
            return string.Create(CultureInfo.InvariantCulture, $"東京都😀-{rowIndex}-{columnIndex}");
        }

        return ((rowIndex + columnIndex) % 3) switch
        {
            0 => string.Create(CultureInfo.InvariantCulture, $"彼は\"はい🎉\"{rowIndex}"),
            1 => string.Create(CultureInfo.InvariantCulture, $"大阪,京都🍣{rowIndex}"),
            _ => string.Create(CultureInfo.InvariantCulture, $"一行目\n二行目🚀{rowIndex}"),
        };
    }

    // Odd columns repeat a fragment that contains a quote, a comma, and a line break.
    private static string CreateLongValue(int rowIndex, int columnIndex)
    {
        string fragment = columnIndex % 2 == 0 ? "abcdefgh" : "ab\"cd,e\n";
        return string.Create(LongValueLength, (fragment, rowIndex), static (chars, state) =>
        {
            for (int i = 0; i < chars.Length; i++)
            {
                chars[i] = state.fragment[(i + state.rowIndex) % state.fragment.Length];
            }
        });
    }
}
