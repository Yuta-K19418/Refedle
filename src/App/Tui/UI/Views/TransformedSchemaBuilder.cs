using System.Diagnostics;
using Refedle.Engine.Filtering;
using Refedle.Engine.IO.Csv;
using Refedle.Engine.Models;
using Refedle.Engine.Models.Actions;
using Refedle.Engine.Types;

namespace Refedle.App.Tui.UI.Views;

/// <summary>
/// Derives the transformed column schema consumed by the lazy table transformers:
/// applies an ordered Action Stack of <see cref="IMorphAction"/>s to a
/// <see cref="TableSchema"/> and produces the output column names, raw names, types,
/// source index mapping, fill values, timestamp format strings, cast markers, and
/// resolved <see cref="FilterSpec"/>s.
/// Actions targeting a non-existent column name are silently skipped, except filters: a filter
/// whose column does not exist at that point in the stack is reported, so that no row is shown.
/// When <c>keepUnknownFilterColumns</c> is set, a name not in the schema counts as existing until
/// an action renames or deletes it.
/// </summary>
internal static class TransformedSchemaBuilder
{
    /// <summary>
    /// Applies the action stack sequentially to build the transformed column schema.
    /// A <see cref="Dictionary{TKey,TValue}"/> keyed by column name provides O(1) lookups per action.
    /// </summary>
    internal static (
        string[] columnNames,
        string[] rawColumnNames,
        IReadOnlyList<ColumnType> columnTypes,
        IReadOnlyList<int> sourceColumnIndices,
        IReadOnlyList<string?> fillValues,
        IReadOnlyList<string?> formatStrings,
        IReadOnlyList<bool> castMarkers,
        IReadOnlyList<FilterSpec> filterSpecs,
        IReadOnlyList<string> unknownFilterColumns,
        bool hasAbsentColumnFilter
    ) Build(
        TableSchema originalSchema,
        IReadOnlyList<IMorphAction> actions,
        bool keepUnknownFilterColumns = false,
        string? pseudoColumnName = null)
    {
        List<WorkingColumn> working = [.. originalSchema
            .Columns.Select(static c => new WorkingColumn(
                SourceIndex: c.ColumnIndex,
                Name: c.Name,
                Type: c.Type
            ))];

        Dictionary<string, int> nameToIndex = working.Select(static (w, i) => (w.Name, i)).ToDictionary(static t => t.Name, static t => t.i, StringComparer.Ordinal);
        List<FilterSpec> filterSpecs = [];
        FilterColumnBindings? bindings = keepUnknownFilterColumns ? new(originalSchema) : null;
        bool hasAbsentColumnFilter = false;

        foreach (IMorphAction action in actions)
        {
            if (action is FilterAction filter)
            {
                // A filter on the caller's pseudo column is skipped rather than counted as absent.
                bool isResolved = TryAddFilterSpec(filter, working, nameToIndex, filterSpecs, bindings);
                hasAbsentColumnFilter |= !isResolved && !string.Equals(filter.ColumnName, pseudoColumnName, StringComparison.Ordinal);
                continue;
            }

            ApplyAction(action, working, nameToIndex, bindings);
        }

        // Pre-size to avoid reallocation; collection expressions do not support capacity hints.
        List<WorkingColumn> remaining = [with(nameToIndex.Count)];
        foreach (int idx in nameToIndex.Values.Order())
        {
            remaining.Add(working[idx]);
        }

        return (
            remaining
                .ConvertAll(static workingColumn => $"{workingColumn.Name} ({ColumnTypeLabel.ToLabel(workingColumn.Type)})")
                .ToArray(),
            remaining.ConvertAll(static workingColumn => workingColumn.Name).ToArray(),
            remaining.ConvertAll(static workingColumn => workingColumn.Type),
            remaining.ConvertAll(static workingColumn => workingColumn.SourceIndex),
            remaining.ConvertAll(static workingColumn => workingColumn.FillValue),
            remaining.ConvertAll(static workingColumn => workingColumn.FormatString),
            remaining.ConvertAll(static workingColumn => workingColumn.WasCast),
            filterSpecs,
            bindings?.UnknownColumns ?? [],
            hasAbsentColumnFilter
        );
    }

    private static void ApplyAction(
        IMorphAction action,
        List<WorkingColumn> working,
        Dictionary<string, int> nameToIndex,
        FilterColumnBindings? bindings)
    {
        switch (action)
        {
            case RenameColumnAction rename:
                ApplyRename(rename, working, nameToIndex);
                bindings?.Rename(rename.OldName, rename.NewName);
                break;
            case DeleteColumnAction delete:
                nameToIndex.Remove(delete.ColumnName);
                bindings?.Remove(delete.ColumnName);
                break;
            case CastColumnAction cast:
                ApplyCast(cast, working, nameToIndex);
                break;
            case FillColumnAction fill:
                ApplyFill(fill, working, nameToIndex);
                break;
            case FormatTimestampAction formatTs:
                ApplyFormatTimestamp(formatTs, working, nameToIndex);
                break;
            default:
                throw new UnreachableException($"Unhandled {nameof(IMorphAction)} type: {action.GetType()}");
        }
    }

    private static void ApplyRename(RenameColumnAction rename, List<WorkingColumn> working, Dictionary<string, int> nameToIndex)
    {
        if (!nameToIndex.TryGetValue(rename.OldName, out int renameIdx))
        {
            return;
        }

        working[renameIdx] = working[renameIdx] with { Name = rename.NewName };
        nameToIndex.Remove(rename.OldName);
        nameToIndex[rename.NewName] = renameIdx;
    }

    private static void ApplyCast(CastColumnAction cast, List<WorkingColumn> working, Dictionary<string, int> nameToIndex)
    {
        if (!nameToIndex.TryGetValue(cast.ColumnName, out int castIdx))
        {
            return;
        }

        WorkingColumn col = working[castIdx];
        string? formatString = col.FormatString;
        if (formatString is null && cast.TargetType == ColumnType.Timestamp)
        {
            // Seed the default so a cast Timestamp column renders formatted; an existing
            // format (set via FormatTimestamp) is never replaced by a later cast.
            formatString = CellDisplayFormatter.DefaultTimestampFormat;
        }

        working[castIdx] = col with { Type = cast.TargetType, WasCast = true, FormatString = formatString };
    }

    // Returns false when the filter's column does not exist at this point in the stack.
    private static bool TryAddFilterSpec(
        FilterAction filter,
        List<WorkingColumn> working,
        Dictionary<string, int> nameToIndex,
        List<FilterSpec> filterSpecs,
        FilterColumnBindings? bindings)
    {
        // Row-level filter: does not modify column schema.
        // Resolve column name to source index and record FilterSpec.
        int? sourceIndex = bindings is not null
            ? bindings.ResolveSourceIndex(filter.ColumnName)
            : FindSchemaSourceIndex(filter.ColumnName, working, nameToIndex);
        if (sourceIndex is not { } sourceColumnIndex)
        {
            return false;
        }

        filterSpecs.Add(
            new FilterSpec(
                SourceColumnIndex: sourceColumnIndex,
                ComparisonType: filter.ComparisonType,
                Operator: filter.Operator,
                Value: filter.Value
            )
        );
        return true;
    }

    private static int? FindSchemaSourceIndex(string name, List<WorkingColumn> working, Dictionary<string, int> nameToIndex) =>
        nameToIndex.TryGetValue(name, out int idx) ? working[idx].SourceIndex : null;

    private static void ApplyFill(FillColumnAction fill, List<WorkingColumn> working, Dictionary<string, int> nameToIndex)
    {
        if (!nameToIndex.TryGetValue(fill.ColumnName, out int fillIdx))
        {
            return;
        }

        ColumnType inferredType = TypeInferrer.InferType(fill.Value.AsSpan());
        working[fillIdx] = working[fillIdx] with { FillValue = fill.Value, Type = inferredType };
    }

    private static void ApplyFormatTimestamp(
        FormatTimestampAction formatTs,
        List<WorkingColumn> working,
        Dictionary<string, int> nameToIndex)
    {
        if (!nameToIndex.TryGetValue(formatTs.ColumnName, out int fmtIdx))
        {
            return;
        }

        // An empty target format falls back to the default; an explicit format replaces
        // any earlier one (last write wins, matching the engine's per-column transform map).
        working[fmtIdx] = working[fmtIdx] with
        {
            FormatString = string.IsNullOrEmpty(formatTs.TargetFormat)
                ? CellDisplayFormatter.DefaultTimestampFormat
                : formatTs.TargetFormat,
        };
    }

    /// <summary>
    /// Internal working representation of a column during schema transformation.
    /// Tracks source column index, current name, type, optional fill value, optional
    /// format string, and whether a cast targeted the column.
    /// </summary>
    private sealed record WorkingColumn(
        int SourceIndex,
        string Name,
        ColumnType Type,
        string? FillValue = null,
        string? FormatString = null,
        bool WasCast = false
    );
}
