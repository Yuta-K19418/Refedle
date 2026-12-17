using System.Globalization;
using nietras.SeparatedValues;

namespace Refedle.Engine.IO.Csv;

/// <summary>
/// Resolves CSV column names from the first row of a reader opened by <see cref="CsvSep"/>.
/// </summary>
/// <remarks>
/// Sep rejects repeated header names when it opens a file with a header, so the first row is read
/// as data here and the names are resolved and checked for uniqueness by this class instead.
/// </remarks>
public static class CsvColumnNames
{
    /// <summary>
    /// Reads the first row of <paramref name="reader"/> and returns the resolved column names in order.
    /// Blank or whitespace-only cells are auto-named <c>ColumnN</c> (1-based position).
    /// </summary>
    /// <param name="reader">A reader positioned before its first row.</param>
    /// <returns>The ordered column names, or an empty array when the file has no rows.</returns>
    /// <exception cref="InvalidOperationException">
    /// Two columns resolve to the same name, whether both were written in the file or an
    /// auto-named column collides with a written one.
    /// </exception>
    public static string[] ReadFrom(SepReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);

        if (!reader.MoveNext())
        {
            return [];
        }

        SepReader.Row row = reader.Current;
        HashSet<string> seen = [with(StringComparer.Ordinal)];
        string[] names = new string[row.ColCount];
        for (int i = 0; i < names.Length; i++)
        {
            string name = row[i].ToString();
            string resolvedName = string.IsNullOrWhiteSpace(name)
                ? string.Create(CultureInfo.InvariantCulture, $"Column{i + 1}")
                : name;

            if (!seen.Add(resolvedName))
            {
                throw new InvalidOperationException($"Duplicate column name found: '{resolvedName}'");
            }

            names[i] = resolvedName;
        }

        return names;
    }
}
