using AwesomeAssertions;
using Refedle.App;
using Refedle.Engine;
using Refedle.Engine.Types;
using Refedle.TestHelpers.IO;

namespace Refedle.Tests.App;

public sealed class FormatDetectorTests : IDisposable
{
    private readonly TempFileCollection _tempFiles = new();
    private readonly string _csvFilePath;
    private readonly string _jsonlFilePath;
    private readonly string _jsonArrayFilePath;
    private readonly string _unsupportedFilePath;
    private readonly string _emptyFilePath;
    private readonly string _nonExistentFilePath;
    private readonly string _jsonObjectFilePath;
    private readonly string _jsonObjectWithWhitespacePath;
    private readonly string _jsonArrayWithWhitespacePath;
    private readonly string _jsonUnknownRootPath;
    private readonly string _whitespaceOnlyJsonPath;
    private readonly string _jsonObjectWithBomPath;

    public FormatDetectorTests()
    {
        _csvFilePath = _tempFiles.ReservePath(".csv");
        _jsonlFilePath = _tempFiles.ReservePath(".jsonl");
        _jsonArrayFilePath = _tempFiles.ReservePath(".json");
        _unsupportedFilePath = _tempFiles.ReservePath(".txt");
        _emptyFilePath = _tempFiles.ReservePath(".csv");
        _nonExistentFilePath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.csv");
        _jsonObjectFilePath = _tempFiles.ReservePath(".json");
        _jsonObjectWithWhitespacePath = _tempFiles.ReservePath(".json");
        _jsonArrayWithWhitespacePath = _tempFiles.ReservePath(".json");
        _jsonUnknownRootPath = _tempFiles.ReservePath(".json");
        _whitespaceOnlyJsonPath = _tempFiles.ReservePath(".json");
        _jsonObjectWithBomPath = _tempFiles.ReservePath(".json");
    }

    public void Dispose() => _tempFiles.Dispose();

    public static TheoryData<string> NullOrEmptyPaths => [null!, ""];

    [Theory]
    [MemberData(nameof(NullOrEmptyPaths))]
    public void DetectInputFile_WithNullOrEmptyPath_ReturnsFailure(string path)
    {
        // Arrange

        // Act
        Result<DataFormat> result = FormatDetector.DetectInputFile(path);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Contain("path cannot be empty");
    }

    [Fact]
    public async Task DetectInputFile_WithCsvFile_ReturnsCsvFormat()
    {
        // Arrange
        await File.WriteAllTextAsync(_csvFilePath, "header\ndata");

        // Act
        Result<DataFormat> result = FormatDetector.DetectInputFile(_csvFilePath);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(DataFormat.Csv);
    }

    [Fact]
    public async Task DetectInputFile_WithJsonLinesFile_ReturnsJsonLinesFormat()
    {
        // Arrange
        await File.WriteAllTextAsync(_jsonlFilePath, "{}");

        // Act
        Result<DataFormat> result = FormatDetector.DetectInputFile(_jsonlFilePath);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(DataFormat.JsonLines);
    }

    [Fact]
    public async Task DetectInputFile_WithJsonArrayFile_ReturnsJsonArrayFormat()
    {
        // Arrange
        await File.WriteAllTextAsync(_jsonArrayFilePath, "[1,2,3]");

        // Act
        Result<DataFormat> result = FormatDetector.DetectInputFile(_jsonArrayFilePath);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(DataFormat.JsonArray);
    }

    [Fact]
    public async Task DetectInputFile_WithUnsupportedFormat_ReturnsFailure()
    {
        // Arrange
        await File.WriteAllTextAsync(_unsupportedFilePath, "{}");

        // Act
        Result<DataFormat> result = FormatDetector.DetectInputFile(_unsupportedFilePath);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Contain("Unsupported file format");
    }

    [Fact]
    public void DetectInputFile_WithNonExistentFile_ReturnsFailure()
    {
        // Arrange

        // Act
        Result<DataFormat> result = FormatDetector.DetectInputFile(_nonExistentFilePath);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Contain("does not exist");
    }

    [Fact]
    public async Task DetectInputFile_WithEmptyFile_ReturnsFailure()
    {
        // Arrange
        await File.WriteAllBytesAsync(_emptyFilePath, []);

        // Act
        Result<DataFormat> result = FormatDetector.DetectInputFile(_emptyFilePath);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Contain("is empty");
    }

    [Fact]
    public async Task DetectInputFile_WithJsonObjectFile_ReturnsJsonObject()
    {
        // Arrange
        await File.WriteAllTextAsync(_jsonObjectFilePath, "{\"id\":1}");

        // Act
        Result<DataFormat> result = FormatDetector.DetectInputFile(_jsonObjectFilePath);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(DataFormat.JsonObject);
    }

    [Fact]
    public async Task DetectInputFile_WithJsonObjectFileAndLeadingWhitespace_ReturnsJsonObject()
    {
        // Arrange
        await File.WriteAllTextAsync(_jsonObjectWithWhitespacePath, "  \n{\"id\":1}");

        // Act
        Result<DataFormat> result = FormatDetector.DetectInputFile(_jsonObjectWithWhitespacePath);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(DataFormat.JsonObject);
    }

    [Fact]
    public async Task DetectInputFile_WithJsonArrayFileAndLeadingWhitespace_ReturnsJsonArray()
    {
        // Arrange
        await File.WriteAllTextAsync(_jsonArrayWithWhitespacePath, "  \n[1,2,3]");

        // Act
        Result<DataFormat> result = FormatDetector.DetectInputFile(_jsonArrayWithWhitespacePath);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(DataFormat.JsonArray);
    }

    [Fact]
    public async Task DetectInputFile_WithJsonFileWithUnknownRoot_ReturnsFailure()
    {
        // Arrange
        await File.WriteAllTextAsync(_jsonUnknownRootPath, "\"hello\"");

        // Act
        Result<DataFormat> result = FormatDetector.DetectInputFile(_jsonUnknownRootPath);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Contain("Unrecognized JSON root token");
    }

    [Fact]
    public async Task DetectInputFile_WithWhitespaceOnlyJsonFile_ReturnsFailure()
    {
        // Arrange
        await File.WriteAllTextAsync(_whitespaceOnlyJsonPath, "   \t\r\n  ");

        // Act
        Result<DataFormat> result = FormatDetector.DetectInputFile(_whitespaceOnlyJsonPath);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Contain("no valid JSON root token");
    }

    [Fact]
    public async Task DetectInputFile_WithJsonObjectFileAndBom_ReturnsJsonObject()
    {
        // Arrange — write UTF-8 BOM (0xEF 0xBB 0xBF) followed by a JSON object
        byte[] content = [0xEF, 0xBB, 0xBF, .. "{\"id\":1}"u8];
        await File.WriteAllBytesAsync(_jsonObjectWithBomPath, content);

        // Act
        Result<DataFormat> result = FormatDetector.DetectInputFile(_jsonObjectWithBomPath);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(DataFormat.JsonObject);
    }

    [Theory]
    [MemberData(nameof(NullOrEmptyPaths))]
    public void DetectOutputFile_WithNullOrEmptyPath_ReturnsFailure(string path)
    {
        // Arrange

        // Act
        Result<DataFormat> result = FormatDetector.DetectOutputFile(path);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Contain("path cannot be empty");
    }

    [Fact]
    public void DetectOutputFile_WithNonExistentCsvPath_ReturnsCsvFormat()
    {
        // Arrange — the output file does not exist yet; only the extension is inspected.
        string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.csv");

        // Act
        Result<DataFormat> result = FormatDetector.DetectOutputFile(path);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(DataFormat.Csv);
    }

    [Fact]
    public void DetectOutputFile_WithNonExistentJsonLinesPath_ReturnsJsonLinesFormat()
    {
        // Arrange
        string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.jsonl");

        // Act
        Result<DataFormat> result = FormatDetector.DetectOutputFile(path);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(DataFormat.JsonLines);
    }

    [Fact]
    public void DetectOutputFile_WithNonExistentJsonPath_ReturnsJsonArrayFormat()
    {
        // Arrange — .json output is always JSON Array shaped, so no content sniffing occurs.
        string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");

        // Act
        Result<DataFormat> result = FormatDetector.DetectOutputFile(path);

        // Assert
        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(DataFormat.JsonArray);
    }

    [Fact]
    public void DetectOutputFile_WithUnsupportedExtension_ReturnsFailure()
    {
        // Arrange
        string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.xml");

        // Act
        Result<DataFormat> result = FormatDetector.DetectOutputFile(path);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Contain("Unsupported file format");
    }
}
