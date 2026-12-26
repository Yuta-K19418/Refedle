using Refedle.App.Cli.IO.Csv;
using Refedle.Engine;
using Refedle.Engine.Types;

namespace Refedle.App.Cli.IO.Factories;

[RecordWriter(DataFormat.Csv)]
internal readonly struct CsvRecordWriterFactory : IRecordWriterFactory<CsvRecordWriter>
{
    private const int StreamBufferSize = 1024 * 64; // 64 KB

    public ValueTask<CsvRecordWriter> CreateAsync(
        string outputFile,
        BatchOutputSchema outputSchema,
        IAppLogger logger,
        CancellationToken ct)
    {
        FileStream stream = new(outputFile, FileMode.Create, FileAccess.Write, FileShare.Read, StreamBufferSize, useAsync: true);
        return new(new CsvRecordWriter(stream, outputSchema));
    }
}
