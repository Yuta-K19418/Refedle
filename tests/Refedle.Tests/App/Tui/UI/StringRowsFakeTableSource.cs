using System.Text;
using System.Text.Json;
using Refedle.App.Tui.UI.Views;
using Refedle.Engine.IO.DrillDown;

namespace Refedle.Tests.App.Tui.UI;

internal sealed class StringRowsFakeTableSource(string[][] data, string[] columnNames) : IExtendedTableSource
{
    public long TotalRows => data.Length;
    public int Columns => columnNames.Length;
    public string[] ColumnNames => columnNames;
    public string[] RawColumnNames => columnNames;
    public object this[long row, int col] => data[(int)row][col];

    /// <summary>
    /// The same rows as JSON objects keyed by the non-"#" column names, for components that scan row bytes.
    /// </summary>
    public IReadOnlyList<FocusedTableRow> Rows =>
        [.. data.Select(r => new FocusedTableRow(
            Encoding.UTF8.GetBytes(
                "{" + string.Join(",", r.Skip(1).Select((v, i) => $"{JsonSerializer.Serialize(columnNames[i + 1])}:{JsonSerializer.Serialize(v)}")) + "}"),
            r[0]))];
}
