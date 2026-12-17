using nietras.SeparatedValues;
using Refedle.App.Cli.IO.Csv;
using Refedle.Engine;
using Refedle.Engine.IO.Csv;
using Refedle.Engine.IO.DrillDown;
using Refedle.Engine.Types;

namespace Refedle.App.Cli.IO.Factories;

[RecordReader(DataFormat.Csv)]
internal readonly struct CsvRecordReaderFactory : IRecordReaderFactory<CsvRecordReader>
{
    public async ValueTask<CsvRecordReader> CreateAsync(
        string inputFile,
        IReadOnlyList<KeyPathSegment>? drillDownKeyPath,
        IReadOnlyList<string> inputColumnNames,
        BatchOutputSchema outputSchema,
        IAppLogger logger,
        CancellationToken ct)
    {
        SepReader sepReader = await CsvSep.FromFileAsync(inputFile, ct).ConfigureAwait(false);
        try
        {
            // The header row was already resolved into inputColumnNames; skip it so only data rows are read
            await sepReader.MoveNextAsync(ct).ConfigureAwait(false);

            // Ownership passes to the returned reader only on success
            return new CsvRecordReader(sepReader, inputColumnNames, outputSchema);
        }
        catch
        {
            sepReader.Dispose();
            throw;
        }
    }
}
