using AwesomeAssertions;
using Refedle.App.Cli.IO;
using Refedle.App.Cli.IO.Factories;
using Refedle.App.Cli.IO.Json;
using Refedle.Engine;
using Refedle.Engine.IO;

namespace Refedle.Tests.App.Cli.IO.Factories;

public sealed class JsonLinesRecordWriterFactoryTests() : IDisposable
{
    private readonly string _testDir = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), Path.GetRandomFileName())).FullName;

    public void Dispose()
    {
        if (Directory.Exists(_testDir))
        {
            Directory.Delete(_testDir, recursive: true);
        }
    }

    [Fact]
    public async Task CreateAsync_ReturnsWriterThatWritesJsonLinesWithoutUtf8Bom()
    {
        // Arrange
        string outputFile = Path.Combine(_testDir, "out.jsonl");
        JsonLinesRecordWriterFactory factory = new();
        BatchOutputSchema outputSchema = new([new BatchOutputColumn("value", "value")], []);

        // Act
        using (JsonLinesRecordWriter writer = await factory.CreateAsync(outputFile, outputSchema, new TestAppLogger(), CancellationToken.None))
        {
            await writer.WriteHeaderAsync(default);
            await writer.WriteStartRecordAsync(default);
            writer.WriteCellData(0, new CellData("a", CellPresence.Value, CellEncoding.PlainText));
            await writer.WriteEndRecordAsync(default);
            await writer.WriteFooterAsync(default);
            await writer.FlushAsync(default);
        }

        // Assert — check the BOM bytes literally so the test does not depend on the input-side utility.
        byte[] bytes = File.ReadAllBytes(outputFile);
        byte[] utf8Bom = [0xEF, 0xBB, 0xBF];
        bytes.AsSpan(0, 3).SequenceEqual(utf8Bom).Should().BeFalse();
        File.ReadAllText(outputFile).Should().Be("{\"value\":\"a\"}\n");
    }

    [Fact]
    public async Task Dispose_WithoutFlushAsync_WritesBufferedOutputAndReleasesTheFile()
    {
        // Arrange
        string outputFile = Path.Combine(_testDir, "out.jsonl");
        JsonLinesRecordWriterFactory factory = new();
        BatchOutputSchema outputSchema = new([new BatchOutputColumn("value", "value")], []);

        // Act
        using (JsonLinesRecordWriter writer = await factory.CreateAsync(outputFile, outputSchema, new TestAppLogger(), CancellationToken.None))
        {
            await writer.WriteStartRecordAsync(default);
            writer.WriteCellData(0, new CellData("a", CellPresence.Value, CellEncoding.PlainText));
            await writer.WriteEndRecordAsync(default);
        }

        // Assert — an exclusive open fails while the writer still holds the file.
        Action openExclusively = () => File.Open(outputFile, FileMode.Open, FileAccess.Read, FileShare.None).Dispose();
        openExclusively.Should().NotThrow();
        File.ReadAllText(outputFile).Should().Be("{\"value\":\"a\"}\n");
        File.Delete(outputFile);
        File.Exists(outputFile).Should().BeFalse();
    }
}
