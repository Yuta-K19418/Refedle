using nietras.SeparatedValues;

namespace Refedle.Engine.IO.Csv;

/// <summary>
/// Reads only the header row of a CSV file to determine column names, without scanning
/// any data rows or inferring types.
/// </summary>
public static class ColumnNameScanner
{
    /// <summary>
    /// Reads the header row and returns the resolved column names in order. Blank header
    /// cells are auto-named <c>ColumnN</c>.
    /// </summary>
    /// <param name="filePath">Path to the CSV file.</param>
    /// <returns>The ordered column names; empty when the file has no rows.</returns>
    /// <exception cref="InvalidOperationException">
    /// Thrown when two columns resolve to the same name.
    /// </exception>
    public static IReadOnlyList<string> ScanColumnNames(string filePath)
    {
        ArgumentNullException.ThrowIfNull(filePath);

        using SepReader reader = CsvSep.FromFile(filePath);
        return CsvColumnNames.ReadFrom(reader);
    }
}
