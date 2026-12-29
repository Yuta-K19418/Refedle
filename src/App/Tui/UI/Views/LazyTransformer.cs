using Refedle.Engine.Filtering;
using Refedle.Engine.Models;
using Refedle.Engine.Models.Actions;
using Refedle.Engine.Types;

namespace Refedle.App.Tui.UI.Views;

/// <summary>
/// Wraps an <see cref="IExtendedTableSource"/> and applies an ordered Action Stack of
/// <see cref="IMorphAction"/>s lazily — only to the cells currently requested by the TableView.
/// When one or more <see cref="FilterAction"/>s are present, uses an
/// <see cref="IFilterRowIndexer"/> (provided via a factory in <see cref="Create"/>)
/// to map filtered row indices to source rows.
/// Use <see cref="Create"/> to construct — the constructor is private.
/// </summary>
internal sealed class LazyTransformer : LazyTransformerBase
{
    private readonly IFilterRowIndexer? _filterRowIndexer;

    private LazyTransformer(
        IExtendedTableSource source,
        IFilterRowIndexer? filterRowIndexer,
        string[] columnNames,
        string[] rawColumnNames,
        IReadOnlyList<ColumnType> columnTypes,
        IReadOnlyList<int> sourceColumnIndices,
        IReadOnlyList<string?> fillValues,
        IReadOnlyList<string?> formatStrings,
        IReadOnlyList<bool> castMarkers
    )
        : base(
            source,
            columnNames,
            rawColumnNames,
            columnTypes,
            sourceColumnIndices,
            fillValues,
            formatStrings,
            castMarkers
        )
    {
        _filterRowIndexer = filterRowIndexer;
    }

    /// <summary>
    /// Creates a new <see cref="LazyTransformer"/> by applying the action stack to derive
    /// the output column mapping on creation.
    /// </summary>
    /// <param name="source">The underlying data source providing raw cell values.</param>
    /// <param name="originalSchema">The schema of the source before any actions are applied.</param>
    /// <param name="actions">The ordered list of transformation actions to apply.</param>
    /// <param name="filterRowIndexerFactory">
    /// Optional factory that receives resolved <see cref="FilterSpec"/>s and returns an
    /// <see cref="IFilterRowIndexer"/>. Pass <see langword="null"/> to leave filters on existing
    /// columns unapplied; a filter on a column that does not exist at that point in the stack leaves
    /// no row either way.
    /// The caller is responsible for invoking <see cref="IFilterRowIndexer.BuildIndexAsync"/>
    /// on a background task after construction.
    /// </param>
    public static LazyTransformer Create(
        IExtendedTableSource source,
        TableSchema originalSchema,
        IReadOnlyList<IMorphAction> actions,
        Func<IReadOnlyList<FilterSpec>, IFilterRowIndexer>? filterRowIndexerFactory = null
    )
    {
        return Build(
            source,
            originalSchema,
            actions,
            keepUnknownFilterColumns: false,
            (filterSpecs, _) => filterRowIndexerFactory?.Invoke(filterSpecs));
    }

    /// <summary>
    /// Creates a <see cref="LazyTransformer"/> for JSON Lines, whose schema can lack columns that
    /// first appear late in the file. Unlike <see cref="Create"/>, filters on such columns are
    /// kept and read the property from each row; a row without the property is excluded.
    /// </summary>
    /// <param name="source">The underlying data source providing raw cell values.</param>
    /// <param name="originalSchema">The schema of the source before any actions are applied.</param>
    /// <param name="actions">The ordered list of transformation actions to apply.</param>
    /// <param name="filterRowIndexerFactory">
    /// Receives resolved <see cref="FilterSpec"/>s and the property names their source column
    /// indices refer to. Called only when there is at least one spec and every filter's name refers
    /// to a column at that point in the stack.
    /// </param>
    public static LazyTransformer CreateForJsonLines(
        IExtendedTableSource source,
        TableSchema originalSchema,
        IReadOnlyList<IMorphAction> actions,
        Func<IReadOnlyList<FilterSpec>, IReadOnlyList<string>, IFilterRowIndexer> filterRowIndexerFactory
    )
    {
        ArgumentNullException.ThrowIfNull(filterRowIndexerFactory);

        return Build(
            source,
            originalSchema,
            actions,
            keepUnknownFilterColumns: true,
            (filterSpecs, unknownFilterColumns) => filterRowIndexerFactory(
                filterSpecs,
                [.. originalSchema.Columns.Select(static c => c.Name), .. unknownFilterColumns]));
    }

    // The factory is called only when there are filters to evaluate against the rows.
    private static LazyTransformer Build(
        IExtendedTableSource source,
        TableSchema originalSchema,
        IReadOnlyList<IMorphAction> actions,
        bool keepUnknownFilterColumns,
        Func<IReadOnlyList<FilterSpec>, IReadOnlyList<string>, IFilterRowIndexer?> createFilterRowIndexer
    )
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(originalSchema);
        ArgumentNullException.ThrowIfNull(actions);

        (string[] columnNames, string[] rawColumnNames, IReadOnlyList<ColumnType> columnTypes, IReadOnlyList<int> sourceColumnIndices, IReadOnlyList<string?> fillValues, IReadOnlyList<string?> formatStrings, IReadOnlyList<bool> castMarkers, IReadOnlyList<FilterSpec> filterSpecs, IReadOnlyList<string> unknownFilterColumns, bool hasAbsentColumnFilter) =
            TransformedSchemaBuilder.Build(originalSchema, actions, keepUnknownFilterColumns);
        IFilterRowIndexer? filterRowIndexer = hasAbsentColumnFilter
            ? new NoMatchFilterRowIndexer()
            : null;
        if (filterRowIndexer is null && filterSpecs.Count > 0)
        {
            filterRowIndexer = createFilterRowIndexer(filterSpecs, unknownFilterColumns);
        }

        return new LazyTransformer(
            source,
            filterRowIndexer,
            columnNames,
            rawColumnNames,
            columnTypes,
            sourceColumnIndices,
            fillValues,
            formatStrings,
            castMarkers
        );
    }

    /// <summary>
    /// Gets the filter row indexer created by the factory, if any.
    /// The caller must invoke <see cref="IFilterRowIndexer.BuildIndexAsync"/> on a background task.
    /// </summary>
    internal IFilterRowIndexer? FilterRowIndexer => _filterRowIndexer;

    /// <inheritdoc/>
    /// <remarks>
    /// When <see cref="FilterRowIndexer"/> is present, the value may be partial
    /// while <see cref="IFilterRowIndexer.BuildIndexAsync"/> is still running
    /// on a background task. The caller is responsible for waiting for index
    /// build completion before displaying row counts.
    /// </remarks>
    public override long TotalRows =>
        _filterRowIndexer is not null ? _filterRowIndexer.TotalMatchedRows : Source.TotalRows;

    /// <inheritdoc/>
    public override object this[long row, int col]
    {
        get
        {
            ObjectDisposedException.ThrowIf(IsDisposed, this);

            if (row < 0 || row >= TotalRows)
            {
                throw new ArgumentOutOfRangeException(nameof(row));
            }

            if (col < 0 || col >= Columns)
            {
                throw new ArgumentOutOfRangeException(nameof(col));
            }

            // The filtered row space is indexed by IFilterRowIndexer, which is int-based.
            long sourceRow = _filterRowIndexer is not null
                ? _filterRowIndexer.GetSourceRow((int)row)
                : row;

            if (sourceRow < 0)
            {
                return string.Empty;
            }

            return ResolveDisplayValue(col, sourceRow, SourceColumnIndices[col]);
        }
    }
}
