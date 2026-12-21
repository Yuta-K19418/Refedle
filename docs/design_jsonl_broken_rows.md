# Design: Broken JSON Lines Rows in the TUI, Schema Scans, and Full Aggregation

## ADR 1: In the TUI tree view, show only broken JSON Lines rows as `[Invalid JSON]`

### Context
In the CLI, it was decided not to output broken JSON Lines rows (ADR 1 in `design_cli_jsonl_row_validation.md`) and to skip rows whose top-level value is not an object as out of scope (ADR 3 in `design_cli_jsonl_row_validation.md`). The TUI tree view shows each row as one node labeled with its physical row number (`Line N`). Currently, a row with broken syntax is shown as `[Invalid JSON]`, but a row with extra text after `}` looks like a normal object (because it is not read to the end; inferred). A row that is not an object is shown as it is. A decision was needed on how far to align the tree with the CLI criteria.

### Options Considered
- Option A: Show only broken rows as `[Invalid JSON]`, using the same criteria as the CLI, and keep showing non-object rows as now (Pros: The criteria for broken rows match the CLI. Rows that are valid JSON can be shown in line with the tree's role of showing structure / Cons: Non-object rows are handled differently from the CLI)
- Option B: Align everything with the CLI, including non-object rows (Pros: The handling matches completely / Cons: The tree does not extract column values, so there is no reason to hide rows that are valid JSON)
- Option C: Keep as now (Pros: No change / Cons: Rows such as those with extra text after `}` look like normal rows)

### Decision
Adopt Option A. In the tree view, rows that are broken by the same criteria as the CLI (syntax errors, rows where non-whitespace follows `}`, rows containing invalid UTF-8, and so on) are shown as `[Invalid JSON]`. Non-object rows are shown as now.

### Rationale
Broken rows are not valid JSON, so the tree handles them by the same criteria as the CLI. On the other hand, the CLI skips non-object rows because column values cannot be extracted from them, and this does not apply to the tree, which shows the structure of the JSON without using columns.

### Consequences
Rows with extra text after `}` and rows containing invalid UTF-8 are also shown as `[Invalid JSON]` in the tree. A difference remains: non-object rows are shown in the tree and skipped in the CLI.

## ADR 2: In the TUI table view, keep broken JSON Lines rows and show every cell as `<error>`

### Context
In the CLI, it was decided not to output broken JSON Lines rows (ADR 1 in `design_cli_jsonl_row_validation.md`). In the current TUI table view, cells before the broken position show values, and cells after it show `<error>`. A row with extra text after `}` cannot be told apart from a normal row. In the TUI table, the row number in the file is used directly as the row number in the table. Hiding broken rows shifts this correspondence, so the whole file would have to be read first to count the broken rows.

### Options Considered
- Option A: As in the CLI, close up and hide broken rows (Pros: The handling matches the CLI. Broken rows do not appear in the table / Cons: A mechanism to read the whole file is needed. Internally this amounts to always applying a filter, and the change is large (about 6 to 9 files). Right after opening, rows appear to increase little by little)
- Option B: Keep broken rows and show every cell as `<error>` (Pros: Only the rows to be shown need to be checked, so the change is small. Broken rows can be told apart from normal rows / Cons: The handling differs from the CLI. The table has no row number column, so which row it is can only be judged by position)
- Option C: Keep as now (Pros: No change / Cons: Some values of a broken row are shown as if they were normal values. Rows with extra text after `}` cannot be told apart)

### Decision
Adopt Option B. In the TUI table view, broken rows (by the same criteria as the CLI) are kept in the table, and every cell of such a row is shown as `<error>`.

### Rationale
Closing up and hiding broken rows needs a mechanism to read the whole file, which makes the change large. Showing every cell as `<error>` makes broken rows distinguishable from normal rows with a small change.

### Consequences
Broken rows are not output in the CLI, and are shown in the TUI table view as rows containing only `<error>`. This difference remains.

## ADR 3: In the TUI table view, make the row cache hold whether a row is broken

### Context
In the TUI table view, it was decided to show every cell of a broken row as `<error>` (ADR 2). The table takes a row from the cache of row bytes (`RowByteCache`) and extracts and shows cell values from it one at a time. The process that extracts a cell value is called for each cell, so checking the whole row there would check the same row as many times as there are columns.

### Options Considered
- Option A: Change the cached type to `TableRow(bool IsValid, JsonRawBytes Bytes)` and check the row when it is put into the cache (Pros: The type shows whether the row is broken. One check per row is enough / Cons: One new type is added, and the cached type has to be changed)
- Option B: For a broken row, put the fixed string `<error>` into the cache instead of the row bytes (Pros: The cached type does not change / Cons: The table source judges whether a row is broken by whether the retrieved bytes match `<error>`, so the intent is hard to read from the code)
- Option C: Have the table source remember the result for only the last row it checked (Pros: The cache does not have to change / Cons: The same row is checked again on every redraw. The amount of implementation is not much different from Option A)

### Decision
Adopt Option A. Create `public readonly record struct TableRow(bool IsValid, JsonRawBytes Bytes);` in `src/Engine/IO/JsonLines/TableRow.cs`, and change the type of the values held in `RowByteCache` to `TableRow`. `RowByteCache` checks a row when it puts the row in, and the table source shows every cell of a row whose `IsValid` is false as `<error>`.

### Rationale
The type clearly shows whether a row is broken, and the check is done only once, when the row is put into the cache. Option B judges whether a row is broken by matching bytes, so the intent is hard to read from the code. Option C checks more often than Option A and has no advantage other than not having to change the cache.

### Consequences
Only the JSON Lines table source uses `RowByteCache`, so the type change stays within that range. A check that reads the whole row runs each time a row is put into the cache.

## ADR 4: Exclude broken rows from TUI filters, and check only the rows that match the conditions

### Context
In the CLI, it was decided not to output broken JSON Lines rows regardless of whether a filter is present (ADR 1 in `design_cli_jsonl_row_validation.md`).

When a filter is applied in the TUI, `FilterRowIndexer` reads every row of the file in the background and records in a list the rows that match the conditions of all filters. The filtered table shows only the rows in this list.

Even now, a row whose filtered cell becomes `<error>` is excluded for every operator. However, when the broken part is after the target column, the target cell can be read normally, so the row matches the conditions.

### Options Considered
- Option A: Before looking at the filter conditions, check the whole row for every row and exclude broken rows (Pros: Processes in the same order as the CLI / Cons: Slow, because rows that do not match the conditions are also checked)
- Option B: Check the whole row only for rows that match all conditions, and exclude broken rows (Pros: The result is the same as Option A, and fewer rows are checked. The narrower the filter, the faster / Cons: None in particular)
- Option C: Keep as now (Pros: No change / Cons: Broken rows are mixed into the filter results)

### Decision
Adopt Option B. `FilterRowIndexer` checks the whole row, by the same criteria as the CLI, only for rows that match the conditions of all filters. Rows that turn out to be broken are not recorded in the list.

### Rationale
Rows that do not match the conditions are excluded without being checked. Therefore, checking only the rows that match gives the same result as Option A, and is faster by the number of rows that no longer need checking.

### Consequences
Broken rows are no longer shown in a filtered table, so the handling matches the CLI. In a table without a filter, broken rows are shown as rows whose cells are all `<error>` (ADR 2).

## ADR 5: In the TUI table and tree views, treat empty and whitespace-only rows as broken rows too

### Context
In the TUI, it was decided to keep broken rows as rows whose cells are all `<error>` in the table view (ADR 2) and to show them as `[Invalid JSON]` in the tree view (ADR 1). The TUI also counts empty rows and whitespace-only rows as one row each, so a decision is needed on how to show these rows.

In the jsonlines.org specification, each row must be a valid JSON value, and an empty row is not one. The specification does not mention whitespace-only rows, but they contain no JSON value, so they are likewise not valid rows.

The current handling is as follows. In the tree view, empty rows are not shown, and the row numbers skip by that amount (`Line 1` is followed by `Line 3`).

| How it is read | Empty row | Whitespace-only row |
|---|---|---|
| TUI table view | Every cell is `<null>` | Every cell is `<error>` |
| TUI tree view | Not shown | `[Invalid JSON]` |
| TUI filter | Excluded from the results | Excluded from the results |
| Full Aggregation DrillDown (TUI and CLI) | Skipped | Skipped |
| Normal CLI reading | Skipped | Skipped |

### Options Considered
- Option A: Treat empty rows and whitespace-only rows as broken rows too, showing every cell as `<error>` in the table and `[Invalid JSON]` in the tree (Pros: Conforms to the jsonlines.org specification. The table and the tree handle them the same way / Cons: The handling differs from the CLI, which skips them. In a file with extra empty rows, there are more `<error>` and `[Invalid JSON]` rows)
- Option B: In the table, leave every cell of empty rows and whitespace-only rows blank (Pros: Looking at the table shows that it is just an empty row / Cons: They are not valid rows in the specification, yet they are handled differently from broken rows)
- Option C: Keep as now (Pros: No change / Cons: In the table, an empty row looks like a normal row with no values. In the tree, the screen does not show why the row numbers skip. Empty rows and whitespace-only rows are shown differently)

### Decision
Adopt Option A. Empty rows and whitespace-only rows are also treated as broken rows, with every cell shown as `<error>` in the table view and as `[Invalid JSON]` in the tree view.

### Rationale
In the jsonlines.org specification, neither empty rows nor whitespace-only rows are valid rows. Showing them the same way as broken rows makes the handling match between the table and the tree, and the row numbers in the tree no longer skip.

### Consequences
Empty rows and whitespace-only rows are skipped in the CLI, and are shown as broken rows in the TUI table and tree views. This difference remains.

Only the handling of empty rows in the table view and the tree view changes. The handling after the decision is as follows.

| How it is read | Empty row | Whitespace-only row |
|---|---|---|
| TUI table view | Every cell is `<error>` | Every cell is `<error>` |
| TUI tree view | `[Invalid JSON]` | `[Invalid JSON]` |
| TUI filter | Excluded from the results | Excluded from the results |
| Full Aggregation DrillDown (TUI and CLI) | Skipped | Skipped |
| Normal CLI reading | Skipped | Skipped |

## ADR 6: Ignore broken rows in the JSON Lines schema scan too, using the same criteria as row reading

### Context
In JSON Lines, keys can differ from row to row. For this reason, the TUI table view and the CLI first scan the rows to determine which columns exist (the TUI also determines the types). `SchemaScanner` does this scan in the TUI, and `PropertyNameScanner` does it in the CLI.

It was decided not to output broken rows in the CLI (ADR 1 in `design_cli_jsonl_row_validation.md`) and to show every cell of a broken row as `<error>` in the TUI table view (ADR 2). However, the schema scan uses different criteria for broken rows from row reading, and the handling also differs between the TUI and the CLI. The current handling is as follows (confirmed by running it).

| State of the row | TUI | CLI |
|---|---|---|
| Has extra text after `}` | Reflected in columns and types | Ignored |
| Contains invalid UTF-8 in a value | Reflected in columns and types | Reflected in columns |
| Contains invalid UTF-8 in a key | The scan fails with an exception | The scan fails with an exception |
| Cut off partway | Ignored | Ignored |
| Not an object | Ignored | Ignored |

When a broken row is reflected, keys that exist only in that row become columns, producing columns that have no value in any row. In the TUI, a column that would be numeric from the normal rows alone can become a string column. In the CLI, a single row containing invalid UTF-8 in a key makes the whole command fail with exit code 1.

### Options Considered
- Option A: In both the TUI and the CLI, check the whole row by the same criteria as row reading and ignore broken rows (Pros: Columns and types are determined by normal rows only. The criteria match between the TUI and the CLI. A row containing invalid UTF-8 in a key does not cause a failure / Cons: The scan becomes slower by the added check)
- Option B: Do as in Option A for the TUI only (Pros: The change is small / Cons: In the CLI, the problem remains that the whole command fails because of a row that should be skipped)
- Option C: Keep as now (Pros: No change, and the scan does not become slower / Cons: Keys of broken rows become columns. A single row containing invalid UTF-8 in a key makes the scan fail)

### Decision
Adopt Option A. The schema scans of the TUI and the CLI check the whole row by the same criteria as row reading, and ignore broken rows. The keys of an ignored row do not become columns and are not used to determine types.

### Rationale
The values of broken rows are neither output nor shown, so there is no reason to determine columns or types from those rows. Matching the criteria also means that the whole CLI command no longer fails because of a row that should be skipped.

### Consequences
Keys that exist only in broken rows do not become columns in either the TUI or the CLI. The scan becomes slower by the added check of the whole row (how much slower has not been measured).

The handling after the decision is as follows.

| State of the row | TUI | CLI |
|---|---|---|
| Has extra text after `}` | Ignored | Ignored |
| Contains invalid UTF-8 (in a key or a value) | Ignored | Ignored |
| Cut off partway | Ignored | Ignored |
| Not an object | Ignored | Ignored |

## ADR 7: Skip broken rows in JSON Lines Full Aggregation too

### Context
Full Aggregation DrillDown extracts the value at the selected position from every row of the file and combines the values into one table. Empty rows and whitespace-only rows in JSON Lines are skipped in both the TUI and the CLI.

The handling of a broken row changes depending on where in the row it is broken. When a key inside the row is selected, the current handling is as follows (confirmed by running it).

| State of the row | TUI | CLI |
|---|---|---|
| Cut off before or partway through the extracted value | The whole operation fails | The whole operation fails |
| Cut off after the extracted value | The value enters the results | The value enters the results |
| Has extra text after `}` | The value enters the results | The value enters the results |
| Contains invalid UTF-8 in the extracted value | A garbled value enters the results | The whole operation fails |
| Contains invalid UTF-8 in a key of the extracted value | The whole operation fails | The whole operation fails |
| Contains invalid UTF-8 outside the extracted value | The value enters the results | The value enters the results |

A single broken row can make the whole operation fail, or the values of a broken row can be mixed in with normal values and be impossible to tell apart.

On the other hand, rows that are not objects (e.g. `[{"x":2}]`, `12`) are valid as JSON. In Full Aggregation that targets the row itself, the values of such rows also enter the results.

### Options Considered
- Option A: In both the TUI and the CLI, check the whole row and skip broken rows. Handle non-object rows as now (Pros: Even with broken rows, the results of the remaining rows are obtained. Values of broken rows are not mixed in. Matches the handling of empty rows / Cons: Skipping goes unnoticed. Slower by the added check)
- Option B: If there is a broken row, make the whole operation fail (Pros: The presence of a broken row is noticed / Cons: No results are obtained at all because of one row. The handling differs from normal CLI reading, which skips broken rows)
- Option C: Keep as now (Pros: No change / Cons: Depending on where the row is broken, the whole operation can fail, or the values of the broken row can be mixed in)

### Decision
Adopt Option A. JSON Lines Full Aggregation checks the whole row and skips broken rows in both the TUI and the CLI. A broken row is a row that is not, as a whole, a single JSON value written in valid UTF-8. Non-object rows are handled as now if they are valid as JSON.

### Rationale
The values of broken rows cannot be trusted, so they are not mixed into the results. It also avoids losing the results of normal rows because of one broken row. Empty rows, and broken rows in normal CLI reading, are skipped in the same way.

Non-object rows are not skipped because Full Aggregation can also extract values from rows that are arrays or numbers.

### Consequences
Even with broken rows, results can be obtained from the remaining rows. Users are not told that broken rows were skipped. It becomes slower by the added check of the whole row (how much slower has not been measured).

The handling after the decision is as follows.

| State of the row | TUI | CLI |
|---|---|---|
| Cut off partway | Skipped | Skipped |
| Has extra text after `}` | Skipped | Skipped |
| Contains invalid UTF-8 (in a key or a value) | Skipped | Skipped |
| Not an object, but valid as JSON | Not skipped (as now) | Not skipped (as now) |
