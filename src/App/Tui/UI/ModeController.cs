using System.Globalization;
using Refedle.App.Tui.Workers;
using Refedle.App.Tui.Workers.Schema;
using Refedle.Engine;
using Refedle.Engine.IO;
using Refedle.Engine.IO.DrillDown;
using Refedle.Engine.Models;

namespace Refedle.App.Tui.UI;

/// <summary>
/// Orchestrates view mode transitions and associated lazy initialization logic.
/// </summary>
internal sealed class ModeController
{
    private readonly AppState _state;
    private readonly Action<Action> _uiThreadInvoke;
    private readonly Func<string, ISchemaScanner> _scannerFactory;

    internal ModeController(
        AppState state,
        Action<Action> uiThreadInvoke,
        Func<string, ISchemaScanner> scannerFactory)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(uiThreadInvoke);
        ArgumentNullException.ThrowIfNull(scannerFactory);

        _state = state;
        _uiThreadInvoke = uiThreadInvoke;
        _scannerFactory = scannerFactory;
    }

    /// <summary>
    /// Toggles the JSON Lines display mode between Tree and Table.
    /// Performs a lazy schema scan on the first switch to Table mode.
    /// </summary>
    /// <returns>A <see cref="Result"/> indicating success or the reason for failure.</returns>
    public async ValueTask<Result> ToggleJsonLinesModeAsync()
    {
        if (_state.CurrentMode == ViewMode.JsonLinesTable)
        {
            _state.EnterJsonLinesTree();
            return Results.Success();
        }

        if (_state.CurrentMode != ViewMode.JsonLinesTree)
        {
            return Results.Success();
        }

        IRowIndexer? rowIndexer = _state.RowIndexer;
        if (rowIndexer is null)
        {
            return Results.Success();
        }

        // Subsequent switch: reuse cached schema
        if (_state.Schema is not null)
        {
            _state.EnterJsonLinesTable();
            return Results.Success();
        }

        // First switch: scan schema lazily
        if (string.IsNullOrWhiteSpace(_state.CurrentFilePath))
        {
            return Results.Failure("No file is currently open");
        }

        ISchemaScanner scanner = _scannerFactory(_state.CurrentFilePath);
        // Capture by value before the fire-and-forget scan: StartBackgroundScanAsync
        // reports cancellation as success, so the guards must detect that the CTS was
        // renewed while the scan was still running.
        CancellationToken scanToken = _state.Cts.Token;

        try
        {
            TableSchema schema = await scanner.InitialScanAsync().ConfigureAwait(true);

            // Skip state writes for an already-cancelled scan: RenewCtsWithCancel always
            // cancels the token when a session is replaced.
            if (scanToken.IsCancellationRequested)
            {
                return Results.Success();
            }

            _state.CompleteJsonLinesSchemaScan(schema);

            Task indexingCompleted = IndexingCompletion.WhenCompletedAsync(rowIndexer);
            _ = BackgroundSchemaRefiner.StartAsync(
                _state, scanner, schema, _uiThreadInvoke, indexingCompleted, scanToken);

            return Results.Success();
        }
        catch (InvalidOperationException ex)
        {
            return ToScanFailure(ex.Message, scanToken);
        }
        catch (InvalidDataException ex)
        {
            return ToScanFailure($"Invalid JSON Lines format: {ex.Message}", scanToken);
        }
    }

    /// <summary>
    /// Converts an initial-scan failure into a result, suppressing the error when the scan
    /// belonged to a cancelled (replaced) file session so the replacement session never sees
    /// a stale error. Token-only: the failure is evaluated off the UI thread.
    /// </summary>
    /// <param name="error">The scan error message.</param>
    /// <param name="scanToken">The token captured when the scan started.</param>
    /// <returns>A suppressed success for a stale session, otherwise the failure.</returns>
    private static Result ToScanFailure(string error, CancellationToken scanToken)
    {
        return scanToken.IsCancellationRequested ? Results.Success() : Results.Failure(error);
    }

    /// <summary>
    /// Executes the Single DrillDown command for the given request.
    /// Parses the selected node's bytes in memory, infers schema, and stores results in AppState.
    /// </summary>
    /// <param name="request">The DrillDown request carrying the selected node bytes and context.</param>
    /// <returns>A <see cref="Result"/> indicating success or the reason for failure.</returns>
    public Result DrillDown(SingleDrillDownRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        Result<(TableSchema schema, IReadOnlyList<JsonRawBytes> childRawValues)> result = DrillDownSchemaExtractor.ExtractFromNode(request.NodeBytes, request.Format);
        if (result.IsFailure)
        {
            return Results.Failure(result.Error);
        }

        IReadOnlyList<JsonRawBytes> children = result.Value.childRawValues;
        FocusedTableRow[] rows = new FocusedTableRow[children.Count];
        for (int i = 0; i < children.Count; i++)
        {
            rows[i] = new FocusedTableRow(children[i], string.Create(CultureInfo.InvariantCulture, $"[{i}]"));
        }

        _state.EnterFocusedTable(new DrillDownState(rows, result.Value.schema, _state.CurrentMode, request.KeyPath, ActionStack: request.InitialActionStack));

        return Results.Success();
    }

    /// <summary>
    /// Executes the Full Aggregation DrillDown file scan on a background thread and returns the result.
    /// Does not mutate AppState — the caller is responsible for applying the result on the UI thread.
    /// </summary>
    /// <param name="request">The full-aggregation DrillDown request carrying the KeyPath.</param>
    /// <param name="scanToken">Cancels this scan alone, in addition to the current file session's token.</param>
    /// <returns>A <see cref="Result{T}"/> containing the scanned <see cref="DrillDownState"/> on success.</returns>
    public async ValueTask<Result<DrillDownState>> FullAggregationDrillDownAsync(
        FullAggregationDrillDownRequest request,
        CancellationToken scanToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // The caller may be off the UI thread (recipe replay), so _state is read on the UI thread
        // and captured by value before the background scan.
        TaskCompletionSource<(string filePath, CancellationToken ct, ViewMode previousMode)> captured = new(
            TaskCreationOptions.RunContinuationsAsynchronously);
        _uiThreadInvoke(() =>
            captured.SetResult((_state.CurrentFilePath, _state.Cts.Token, _state.CurrentMode)));
        (string? filePath, CancellationToken ct, ViewMode previousMode) = await captured.Task.ConfigureAwait(false);

        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(ct, scanToken);
        Result<(TableSchema schema, IReadOnlyList<FocusedTableRow> rows)> result = await FullAggregationScanRunner.RunAsync(filePath, request.Format, request.KeyPath, linked.Token)
            .ConfigureAwait(false);

        if (result.IsFailure)
        {
            return Results.Failure<DrillDownState>(result.Error);
        }

        return Results.Success(new DrillDownState(result.Value.rows, result.Value.schema, previousMode, request.KeyPath, ActionStack: request.InitialActionStack));
    }
}
