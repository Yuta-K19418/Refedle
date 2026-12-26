using AwesomeAssertions;
using Microsoft.CodeAnalysis;
using Refedle.Generators;

namespace Refedle.Tests.Generators;

public sealed class FormatDispatcherGeneratorTests
{
    private const string HintName = "FormatDispatcher.g.cs";

    // The generated dispatcher relies on the App project's implicit usings for
    // System.Collections.Generic (IReadOnlyList), which the test compilation lacks.
    private const string GlobalUsingsSource = """
        global using System.Collections.Generic;
        """;

    private const string DataFormatSource = """
        namespace Refedle.Engine.Types;

        public enum DataFormat
        {
            Csv,
            JsonLines,
        }
        """;

    private const string BatchOutputSchemaSource = """
        namespace Refedle.Engine;

        public sealed class BatchOutputSchema
        {
            public IReadOnlyList<string> Columns { get; } = [];
        }
        """;

    private const string KeyPathSegmentSource = """
        namespace Refedle.Engine.IO.DrillDown;

        public enum KeyPathSegmentKind
        {
            Key,
            Index,
        }

        public struct KeyPathSegment
        {
            public KeyPathSegment(string value, KeyPathSegmentKind kind) { }
        }
        """;

    // Each stub mirrors the production layout as its own source: a compilation file
    // may contain only one file-scoped namespace declaration.
    private const string AppCliStubsSource = """
        namespace Refedle.App.Cli;

        public enum ExitCode
        {
            Success,
            Failure,
        }

        public interface IAppLogger
        {
        }
        """;

    private const string ParsingStubsSource = """
        namespace Refedle.App.Cli.Parsing;

        public sealed class Arguments
        {
        }
        """;

    private const string IOStubsSource = """
        using System;
        using Refedle.Engine.Types;

        namespace Refedle.App.Cli.IO;

        public interface IRecordReader : IDisposable
        {
        }

        public interface IRecordWriter : IDisposable, IAsyncDisposable
        {
        }

        public sealed class RecordReaderAttribute : Attribute
        {
            public RecordReaderAttribute(DataFormat format) { }
        }

        public sealed class RecordWriterAttribute : Attribute
        {
            public RecordWriterAttribute(DataFormat format) { }
        }
        """;

    private const string CsvStubsSource = """
        using System.Threading.Tasks;

        namespace Refedle.App.Cli.IO.Csv;

        public struct CsvRecordReader : IRecordReader
        {
            public void Dispose() { }
        }

        public struct CsvRecordWriter : IRecordWriter
        {
            public void Dispose() { }

            public ValueTask DisposeAsync() => default;
        }
        """;

    private const string JsonStubsSource = """
        using System.Threading.Tasks;

        namespace Refedle.App.Cli.IO.Json;

        public struct JsonLinesRecordReader : IRecordReader
        {
            public void Dispose() { }
        }

        public struct JsonLinesRecordWriter : IRecordWriter
        {
            public void Dispose() { }

            public ValueTask DisposeAsync() => default;
        }
        """;

    private const string ApplyStubsSource = """
        using System.Threading;
        using System.Threading.Tasks;
        using Refedle.App.Cli.IO;

        namespace Refedle.App.Cli.Commands.Apply;

        public sealed record BatchRunResult(ExitCode ExitCode);

        public sealed class IssueCollector
        {
            public IssueCollector(bool isStrict) { }
        }

        public static class RecordProcessor
        {
            public static ValueTask<BatchRunResult> ProcessAsync<TReader, TWriter>(
                TReader reader,
                TWriter writer,
                IReadOnlyList<string> columns,
                IssueCollector collector,
                CancellationToken ct)
                where TReader : struct, IRecordReader
                where TWriter : struct, IRecordWriter
                => new(new BatchRunResult(ExitCode.Success));
        }
        """;

    private const string FactoryInterfacesSource = """
        using System.Threading;
        using System.Threading.Tasks;
        using Refedle.App.Cli.Commands.Apply;
        using Refedle.Engine;
        using Refedle.Engine.IO.DrillDown;

        namespace Refedle.App.Cli.IO.Factories;

        internal interface IRecordReaderFactory<TReader>
            where TReader : struct, IRecordReader
        {
            ValueTask<TReader> CreateAsync(string inputFile, IReadOnlyList<KeyPathSegment>? drillDownKeyPath, IReadOnlyList<string> inputColumnNames, BatchOutputSchema outputSchema, IAppLogger logger, IssueCollector collector, CancellationToken ct);
        }

        internal interface IRecordWriterFactory<TWriter>
            where TWriter : struct, IRecordWriter
        {
            ValueTask<TWriter> CreateAsync(string outputFile, BatchOutputSchema outputSchema, IAppLogger logger, CancellationToken ct);
        }
        """;

    private const string AllFactoriesSource = """
        using System.Threading;
        using System.Threading.Tasks;
        using Refedle.App.Cli.Commands.Apply;
        using Refedle.App.Cli.IO.Csv;
        using Refedle.App.Cli.IO.Json;
        using Refedle.Engine;
        using Refedle.Engine.IO.DrillDown;
        using Refedle.Engine.Types;

        namespace Refedle.App.Cli.IO.Factories;

        [RecordReader(DataFormat.Csv)]
        internal readonly struct CsvRecordReaderFactory : IRecordReaderFactory<CsvRecordReader>
        {
            public ValueTask<CsvRecordReader> CreateAsync(string inputFile, IReadOnlyList<KeyPathSegment>? drillDownKeyPath, IReadOnlyList<string> inputColumnNames, BatchOutputSchema outputSchema, IAppLogger logger, IssueCollector collector, CancellationToken ct)
                => new(new CsvRecordReader());
        }

        [RecordReader(DataFormat.JsonLines)]
        internal readonly struct JsonLinesRecordReaderFactory : IRecordReaderFactory<JsonLinesRecordReader>
        {
            public ValueTask<JsonLinesRecordReader> CreateAsync(string inputFile, IReadOnlyList<KeyPathSegment>? drillDownKeyPath, IReadOnlyList<string> inputColumnNames, BatchOutputSchema outputSchema, IAppLogger logger, IssueCollector collector, CancellationToken ct)
                => new(new JsonLinesRecordReader());
        }

        [RecordWriter(DataFormat.Csv)]
        internal readonly struct CsvRecordWriterFactory : IRecordWriterFactory<CsvRecordWriter>
        {
            public ValueTask<CsvRecordWriter> CreateAsync(string outputFile, BatchOutputSchema outputSchema, IAppLogger logger, CancellationToken ct)
                => new(new CsvRecordWriter());
        }

        [RecordWriter(DataFormat.JsonLines)]
        internal readonly struct JsonLinesRecordWriterFactory : IRecordWriterFactory<JsonLinesRecordWriter>
        {
            public ValueTask<JsonLinesRecordWriter> CreateAsync(string outputFile, BatchOutputSchema outputSchema, IAppLogger logger, CancellationToken ct)
                => new(new JsonLinesRecordWriter());
        }
        """;

    private const string ReaderFactoriesOnlySource = """
        using System.Threading;
        using System.Threading.Tasks;
        using Refedle.App.Cli.Commands.Apply;
        using Refedle.App.Cli.IO.Csv;
        using Refedle.App.Cli.IO.Json;
        using Refedle.Engine;
        using Refedle.Engine.IO.DrillDown;
        using Refedle.Engine.Types;

        namespace Refedle.App.Cli.IO.Factories;

        [RecordReader(DataFormat.Csv)]
        internal readonly struct CsvRecordReaderFactory : IRecordReaderFactory<CsvRecordReader>
        {
            public ValueTask<CsvRecordReader> CreateAsync(string inputFile, IReadOnlyList<KeyPathSegment>? drillDownKeyPath, IReadOnlyList<string> inputColumnNames, BatchOutputSchema outputSchema, IAppLogger logger, IssueCollector collector, CancellationToken ct)
                => new(new CsvRecordReader());
        }

        [RecordReader(DataFormat.JsonLines)]
        internal readonly struct JsonLinesRecordReaderFactory : IRecordReaderFactory<JsonLinesRecordReader>
        {
            public ValueTask<JsonLinesRecordReader> CreateAsync(string inputFile, IReadOnlyList<KeyPathSegment>? drillDownKeyPath, IReadOnlyList<string> inputColumnNames, BatchOutputSchema outputSchema, IAppLogger logger, IssueCollector collector, CancellationToken ct)
                => new(new JsonLinesRecordReader());
        }
        """;

    private const string WriterFactoriesOnlySource = """
        using System.Threading;
        using System.Threading.Tasks;
        using Refedle.App.Cli.IO.Csv;
        using Refedle.App.Cli.IO.Json;
        using Refedle.Engine;
        using Refedle.Engine.Types;

        namespace Refedle.App.Cli.IO.Factories;

        [RecordWriter(DataFormat.Csv)]
        internal readonly struct CsvRecordWriterFactory : IRecordWriterFactory<CsvRecordWriter>
        {
            public ValueTask<CsvRecordWriter> CreateAsync(string outputFile, BatchOutputSchema outputSchema, IAppLogger logger, CancellationToken ct)
                => new(new CsvRecordWriter());
        }

        [RecordWriter(DataFormat.JsonLines)]
        internal readonly struct JsonLinesRecordWriterFactory : IRecordWriterFactory<JsonLinesRecordWriter>
        {
            public ValueTask<JsonLinesRecordWriter> CreateAsync(string outputFile, BatchOutputSchema outputSchema, IAppLogger logger, CancellationToken ct)
                => new(new JsonLinesRecordWriter());
        }
        """;

    // Regression baseline for the current CSV/JSON Lines reader/writer dispatch, captured
    // before DrillDown readers/writers are added. The generator emits
    // Environment.NewLine line breaks, so the snapshot is normalized per platform.
    private const string CurrentDispatchSource = """
        // <auto-generated/>
        #nullable enable
        using System;
        using System.Threading;
        using System.Threading.Tasks;
        using Refedle.Engine;
        using Refedle.Engine.Types;
        using Refedle.Engine.IO.DrillDown;
        using Refedle.App.Cli;
        using Refedle.App.Cli.Commands.Apply;
        using Refedle.App.Cli.IO.Csv;
        using Refedle.App.Cli.IO.Factories;
        using Refedle.App.Cli.IO.Json;

        namespace Refedle.App.Cli.Generated;

        internal static class FormatDispatcher
        {
            public static async ValueTask<BatchRunResult> DispatchAsync(
                DataFormat inputFormat,
                DataFormat outputFormat,
                string inputFile,
                string outputFile,
                IReadOnlyList<KeyPathSegment>? drillDownKeyPath,
                IReadOnlyList<string> inputColumnNames,
                BatchOutputSchema outputSchema,
                bool isStrict,
                IAppLogger logger,
                CancellationToken ct)
            {
                return (inputFormat, outputFormat) switch
                {
                    (DataFormat.Csv, DataFormat.Csv) =>
                        await RunCsvToCsvAsync(inputFile, outputFile, drillDownKeyPath, inputColumnNames, outputSchema, isStrict, logger, ct),
                    (DataFormat.Csv, DataFormat.JsonLines) =>
                        await RunCsvToJsonLinesAsync(inputFile, outputFile, drillDownKeyPath, inputColumnNames, outputSchema, isStrict, logger, ct),
                    (DataFormat.JsonLines, DataFormat.Csv) =>
                        await RunJsonLinesToCsvAsync(inputFile, outputFile, drillDownKeyPath, inputColumnNames, outputSchema, isStrict, logger, ct),
                    (DataFormat.JsonLines, DataFormat.JsonLines) =>
                        await RunJsonLinesToJsonLinesAsync(inputFile, outputFile, drillDownKeyPath, inputColumnNames, outputSchema, isStrict, logger, ct),
                    _ => throw new NotSupportedException($"Unsupported format combination: {inputFormat} -> {outputFormat}")
                };
            }

            private static async ValueTask<BatchRunResult> RunCsvToCsvAsync(
                string inputFile,
                string outputFile,
                IReadOnlyList<KeyPathSegment>? drillDownKeyPath,
                IReadOnlyList<string> inputColumnNames,
                BatchOutputSchema outputSchema,
                bool isStrict,
                IAppLogger logger,
                CancellationToken ct)
            {
                var collector = new IssueCollector(isStrict);
                var readerFactory = new CsvRecordReaderFactory();
                using var reader = await readerFactory.CreateAsync(inputFile, drillDownKeyPath, inputColumnNames, outputSchema, logger, collector, ct).ConfigureAwait(false);
                var writerFactory = new CsvRecordWriterFactory();
                await using var writer = await writerFactory.CreateAsync(outputFile, outputSchema, logger, ct).ConfigureAwait(false);
                return await RecordProcessor.ProcessAsync<CsvRecordReader, CsvRecordWriter>(reader, writer, outputSchema.Columns, collector, ct).ConfigureAwait(false);
            }

            private static async ValueTask<BatchRunResult> RunCsvToJsonLinesAsync(
                string inputFile,
                string outputFile,
                IReadOnlyList<KeyPathSegment>? drillDownKeyPath,
                IReadOnlyList<string> inputColumnNames,
                BatchOutputSchema outputSchema,
                bool isStrict,
                IAppLogger logger,
                CancellationToken ct)
            {
                var collector = new IssueCollector(isStrict);
                var readerFactory = new CsvRecordReaderFactory();
                using var reader = await readerFactory.CreateAsync(inputFile, drillDownKeyPath, inputColumnNames, outputSchema, logger, collector, ct).ConfigureAwait(false);
                var writerFactory = new JsonLinesRecordWriterFactory();
                await using var writer = await writerFactory.CreateAsync(outputFile, outputSchema, logger, ct).ConfigureAwait(false);
                return await RecordProcessor.ProcessAsync<CsvRecordReader, JsonLinesRecordWriter>(reader, writer, outputSchema.Columns, collector, ct).ConfigureAwait(false);
            }

            private static async ValueTask<BatchRunResult> RunJsonLinesToCsvAsync(
                string inputFile,
                string outputFile,
                IReadOnlyList<KeyPathSegment>? drillDownKeyPath,
                IReadOnlyList<string> inputColumnNames,
                BatchOutputSchema outputSchema,
                bool isStrict,
                IAppLogger logger,
                CancellationToken ct)
            {
                var collector = new IssueCollector(isStrict);
                var readerFactory = new JsonLinesRecordReaderFactory();
                using var reader = await readerFactory.CreateAsync(inputFile, drillDownKeyPath, inputColumnNames, outputSchema, logger, collector, ct).ConfigureAwait(false);
                var writerFactory = new CsvRecordWriterFactory();
                await using var writer = await writerFactory.CreateAsync(outputFile, outputSchema, logger, ct).ConfigureAwait(false);
                return await RecordProcessor.ProcessAsync<JsonLinesRecordReader, CsvRecordWriter>(reader, writer, outputSchema.Columns, collector, ct).ConfigureAwait(false);
            }

            private static async ValueTask<BatchRunResult> RunJsonLinesToJsonLinesAsync(
                string inputFile,
                string outputFile,
                IReadOnlyList<KeyPathSegment>? drillDownKeyPath,
                IReadOnlyList<string> inputColumnNames,
                BatchOutputSchema outputSchema,
                bool isStrict,
                IAppLogger logger,
                CancellationToken ct)
            {
                var collector = new IssueCollector(isStrict);
                var readerFactory = new JsonLinesRecordReaderFactory();
                using var reader = await readerFactory.CreateAsync(inputFile, drillDownKeyPath, inputColumnNames, outputSchema, logger, collector, ct).ConfigureAwait(false);
                var writerFactory = new JsonLinesRecordWriterFactory();
                await using var writer = await writerFactory.CreateAsync(outputFile, outputSchema, logger, ct).ConfigureAwait(false);
                return await RecordProcessor.ProcessAsync<JsonLinesRecordReader, JsonLinesRecordWriter>(reader, writer, outputSchema.Columns, collector, ct).ConfigureAwait(false);
            }
        }

        """;

    // A DataFormat with JsonArray, for the nested-generic reader-type regression below.
    private const string DataFormatWithJsonArraySource = """
        namespace Refedle.Engine.Types;

        public enum DataFormat
        {
            Csv,
            JsonLines,
            JsonArray,
        }
        """;

    // A reader factory whose reader type is itself generic:
    // IRecordReaderFactory<FullAggregationRecordReader<JsonArrayBatchSourceReader>>.
    private const string BatchSourceStubsSource = """
        using System;

        namespace Refedle.App.Cli.IO;

        public interface IBatchSourceReader : IDisposable
        {
        }
        """;

    private const string NestedGenericReaderStubsSource = """
        namespace Refedle.App.Cli.IO.Json;

        public readonly struct JsonArrayBatchSourceReader : IBatchSourceReader
        {
            public void Dispose() { }
        }

        public struct FullAggregationRecordReader<TBatchSourceReader> : IRecordReader
            where TBatchSourceReader : struct, IBatchSourceReader
        {
            public void Dispose() { }
        }
        """;

    private const string NestedGenericFactoriesSource = """
        using System.Threading;
        using System.Threading.Tasks;
        using Refedle.App.Cli.Commands.Apply;
        using Refedle.App.Cli.IO.Csv;
        using Refedle.App.Cli.IO.Json;
        using Refedle.Engine;
        using Refedle.Engine.IO.DrillDown;
        using Refedle.Engine.Types;

        namespace Refedle.App.Cli.IO.Factories;

        [RecordReader(DataFormat.JsonArray)]
        internal readonly struct JsonArrayRecordReaderFactory : IRecordReaderFactory<FullAggregationRecordReader<JsonArrayBatchSourceReader>>
        {
            public ValueTask<FullAggregationRecordReader<JsonArrayBatchSourceReader>> CreateAsync(string inputFile, IReadOnlyList<KeyPathSegment>? drillDownKeyPath, IReadOnlyList<string> inputColumnNames, BatchOutputSchema outputSchema, IAppLogger logger, IssueCollector collector, CancellationToken ct)
                => new(new FullAggregationRecordReader<JsonArrayBatchSourceReader>());
        }

        [RecordWriter(DataFormat.Csv)]
        internal readonly struct CsvRecordWriterFactory : IRecordWriterFactory<CsvRecordWriter>
        {
            public ValueTask<CsvRecordWriter> CreateAsync(string outputFile, BatchOutputSchema outputSchema, IAppLogger logger, CancellationToken ct)
                => new(new CsvRecordWriter());
        }
        """;

    // The closed generic reader type must survive intact into the ProcessAsync<TReader, TWriter>
    // type-argument position — i.e. FullAggregationRecordReader<JsonArrayBatchSourceReader> with
    // its trailing '>'. A first-'>' slice would truncate it and the generated source would not compile.
    private const string NestedGenericDispatchSource = """
        // <auto-generated/>
        #nullable enable
        using System;
        using System.Threading;
        using System.Threading.Tasks;
        using Refedle.Engine;
        using Refedle.Engine.Types;
        using Refedle.Engine.IO.DrillDown;
        using Refedle.App.Cli;
        using Refedle.App.Cli.Commands.Apply;
        using Refedle.App.Cli.IO.Csv;
        using Refedle.App.Cli.IO.Factories;
        using Refedle.App.Cli.IO.Json;

        namespace Refedle.App.Cli.Generated;

        internal static class FormatDispatcher
        {
            public static async ValueTask<BatchRunResult> DispatchAsync(
                DataFormat inputFormat,
                DataFormat outputFormat,
                string inputFile,
                string outputFile,
                IReadOnlyList<KeyPathSegment>? drillDownKeyPath,
                IReadOnlyList<string> inputColumnNames,
                BatchOutputSchema outputSchema,
                bool isStrict,
                IAppLogger logger,
                CancellationToken ct)
            {
                return (inputFormat, outputFormat) switch
                {
                    (DataFormat.JsonArray, DataFormat.Csv) =>
                        await RunJsonArrayToCsvAsync(inputFile, outputFile, drillDownKeyPath, inputColumnNames, outputSchema, isStrict, logger, ct),
                    _ => throw new NotSupportedException($"Unsupported format combination: {inputFormat} -> {outputFormat}")
                };
            }

            private static async ValueTask<BatchRunResult> RunJsonArrayToCsvAsync(
                string inputFile,
                string outputFile,
                IReadOnlyList<KeyPathSegment>? drillDownKeyPath,
                IReadOnlyList<string> inputColumnNames,
                BatchOutputSchema outputSchema,
                bool isStrict,
                IAppLogger logger,
                CancellationToken ct)
            {
                var collector = new IssueCollector(isStrict);
                var readerFactory = new JsonArrayRecordReaderFactory();
                using var reader = await readerFactory.CreateAsync(inputFile, drillDownKeyPath, inputColumnNames, outputSchema, logger, collector, ct).ConfigureAwait(false);
                var writerFactory = new CsvRecordWriterFactory();
                await using var writer = await writerFactory.CreateAsync(outputFile, outputSchema, logger, ct).ConfigureAwait(false);
                return await RecordProcessor.ProcessAsync<FullAggregationRecordReader<JsonArrayBatchSourceReader>, CsvRecordWriter>(reader, writer, outputSchema.Columns, collector, ct).ConfigureAwait(false);
            }
        }

        """;

    [Fact]
    public void Execute_WithNestedGenericReaderFactory_KeepsClosedGenericTypeIntact()
    {
        // Arrange
        SourceFile[] sources =
        [
            new("GlobalUsings.cs", GlobalUsingsSource),
            new("DataFormat.cs", DataFormatWithJsonArraySource),
            new("BatchOutputSchema.cs", BatchOutputSchemaSource),
            new("KeyPathSegment.cs", KeyPathSegmentSource),
            new("AppCliStubs.cs", AppCliStubsSource),
            new("ParsingStubs.cs", ParsingStubsSource),
            new("IOStubs.cs", IOStubsSource),
            new("CsvStubs.cs", CsvStubsSource),
            new("JsonStubs.cs", JsonStubsSource),
            new("ApplyStubs.cs", ApplyStubsSource),
            new("BatchSourceStubs.cs", BatchSourceStubsSource),
            new("NestedGenericReaderStubs.cs", NestedGenericReaderStubsSource),
            new("FactoryInterfaces.cs", FactoryInterfacesSource),
            new("Factories.cs", NestedGenericFactoriesSource),
        ];
        string expectedSource = NestedGenericDispatchSource.ReplaceLineEndings();

        // Act
        SourceGeneratorOutput output = SourceGeneratorRunner.Run<FormatDispatcherGenerator>(sources);

        // Assert
        output.GeneratorDiagnostics.Should().BeEmpty();
        output.CompilationDiagnostics.Should().BeEmpty();
        GeneratedSourceResult generatedSource = output.GeneratedSources.Should().ContainSingle().Which;
        generatedSource.HintName.Should().Be(HintName);
        string generatedText = generatedSource.SourceText.ToString();
        generatedText.Should().Be(expectedSource);
    }

    [Fact]
    public void Execute_WithCsvAndJsonLinesFactories_GeneratesCurrentDispatchSource()
    {
        // Arrange
        SourceFile[] sources =
        [
            new("GlobalUsings.cs", GlobalUsingsSource),
            new("DataFormat.cs", DataFormatSource),
            new("BatchOutputSchema.cs", BatchOutputSchemaSource),
            new("KeyPathSegment.cs", KeyPathSegmentSource),
            new("AppCliStubs.cs", AppCliStubsSource),
            new("ParsingStubs.cs", ParsingStubsSource),
            new("IOStubs.cs", IOStubsSource),
            new("CsvStubs.cs", CsvStubsSource),
            new("JsonStubs.cs", JsonStubsSource),
            new("ApplyStubs.cs", ApplyStubsSource),
            new("FactoryInterfaces.cs", FactoryInterfacesSource),
            new("Factories.cs", AllFactoriesSource),
        ];
        string expectedSource = CurrentDispatchSource.ReplaceLineEndings();

        // Act
        SourceGeneratorOutput output = SourceGeneratorRunner.Run<FormatDispatcherGenerator>(sources);

        // Assert
        output.GeneratorDiagnostics.Should().BeEmpty();
        output.CompilationDiagnostics.Should().BeEmpty();
        GeneratedSourceResult generatedSource = output.GeneratedSources.Should().ContainSingle().Which;
        generatedSource.HintName.Should().Be(HintName);
        string generatedText = generatedSource.SourceText.ToString();
        generatedText.Should().Be(expectedSource);
    }

    [Fact]
    public void Execute_WithReaderFactoriesOnly_GeneratesNoSource()
    {
        // Arrange
        SourceFile[] sources =
        [
            new("GlobalUsings.cs", GlobalUsingsSource),
            new("DataFormat.cs", DataFormatSource),
            new("BatchOutputSchema.cs", BatchOutputSchemaSource),
            new("KeyPathSegment.cs", KeyPathSegmentSource),
            new("AppCliStubs.cs", AppCliStubsSource),
            new("ParsingStubs.cs", ParsingStubsSource),
            new("IOStubs.cs", IOStubsSource),
            new("CsvStubs.cs", CsvStubsSource),
            new("JsonStubs.cs", JsonStubsSource),
            new("ApplyStubs.cs", ApplyStubsSource),
            new("FactoryInterfaces.cs", FactoryInterfacesSource),
            new("ReaderFactories.cs", ReaderFactoriesOnlySource),
        ];

        // Act
        SourceGeneratorOutput output = SourceGeneratorRunner.Run<FormatDispatcherGenerator>(sources);

        // Assert
        output.GeneratorDiagnostics.Should().BeEmpty();
        output.CompilationDiagnostics.Should().BeEmpty();
        output.GeneratedSources.Should().BeEmpty();
    }

    [Fact]
    public void Execute_WithWriterFactoriesOnly_GeneratesNoSource()
    {
        // Arrange
        SourceFile[] sources =
        [
            new("GlobalUsings.cs", GlobalUsingsSource),
            new("DataFormat.cs", DataFormatSource),
            new("BatchOutputSchema.cs", BatchOutputSchemaSource),
            new("KeyPathSegment.cs", KeyPathSegmentSource),
            new("AppCliStubs.cs", AppCliStubsSource),
            new("ParsingStubs.cs", ParsingStubsSource),
            new("IOStubs.cs", IOStubsSource),
            new("CsvStubs.cs", CsvStubsSource),
            new("JsonStubs.cs", JsonStubsSource),
            new("ApplyStubs.cs", ApplyStubsSource),
            new("FactoryInterfaces.cs", FactoryInterfacesSource),
            new("WriterFactories.cs", WriterFactoriesOnlySource),
        ];

        // Act
        SourceGeneratorOutput output = SourceGeneratorRunner.Run<FormatDispatcherGenerator>(sources);

        // Assert
        output.GeneratorDiagnostics.Should().BeEmpty();
        output.CompilationDiagnostics.Should().BeEmpty();
        output.GeneratedSources.Should().BeEmpty();
    }
}
