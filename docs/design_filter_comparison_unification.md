# Design: Shared Filter Comparison Between the TUI and Batch

## Background

`FilterAction` carries a `ComparisonType` (Text / Number / Timestamp) chosen when the filter is created. Batch evaluation compared by it, but TUI evaluation compared by the schema column type and did not look at it, so the same filter could select different rows in the TUI and in batch.

## Decisions

### 1. The TUI compares by the action's `ComparisonType`

- **Decision:** TUI filter evaluation compares by the `ComparisonType` of the `FilterAction`, in line with batch evaluation.
- **Rejected alternative:** Keep comparing by the schema column type as the TUI semantics.

### 2. JSON null, missing keys, broken lines, and empty lines are excluded

- **Decision:** The TUI excludes JSON null, missing keys, broken lines, and empty lines from filter results, in line with batch evaluation.
- **Rationale:** This follows the SQL convention: null is not a subject of comparison. Extracting null rows with `Equals <null>` is no longer possible, which is accepted.
- **Rejected alternative:** Handle the exclusion in a separate change, for the reason above.

### 3. Numeric filters fall back to floating point

- **Decision:** In a Number filter with an ordering operator (such as `GreaterThan`), when the value or the threshold cannot be read as an integer (such as `1e3` or `1.0`), both are compared as floating point, in line with batch evaluation. If either of them cannot be read as floating point either, the row is excluded. String operators such as `Equals` still compare the text. The decisions on the displayed representation and on Cast do not change.
- **Rationale:** Cast is Cast, and Filter is Filter. It is acceptable for casting `1e3` to an integer to display `<invalid>`, but it is wrong for a filter not to match because the value cannot be read as an integer.
- **Rejected alternative:** Keep excluding such values on integer columns, for the same reason.

### 4. One `FilterSpec` for both pipelines

- **Decision:** `BatchFilterSpec` is removed. `FilterSpec` carries the `ComparisonType`, and `FilterEvaluator` has a single public overload.
- **Rejected alternatives:**
  - Only replace the column type in the TUI spec. Two types of the same shape would remain and could diverge again.
  - Keep the column type and add `ComparisonType`. An unused field would remain, and it would be unclear which one the comparison uses.

### 5. Repeated numeric parsing is not optimized

- **Decision:** The repeated parsing caused by per-row type resolution is left as is.
- **Rationale:** It adds no allocation, and no speed problem has been measured.
- **Rejected alternatives:** Skip type resolution for string operators; add a benchmark and measure first.

## Known Limitations

- A null, missing, or unreadable cell becomes the text `"<null>"` or `"<error>"` when it is extracted, and filters exclude these rows. As a result, a row that holds the literal string `"<null>"` or `"<error>"` is also excluded. CSV filters do not make this check, so a CSV cell holding `<null>` is compared as ordinary text.
- Reading a JSON Lines row stops once the needed value has been read, and the rest of the row is not validated. How a broken row is handled depends on where the broken part is relative to the value being read:
  1. When the value comes before the broken part, the value can be read, so the broken part is not validated and the row is evaluated or processed as is. This is the same in filter evaluation and in a drill-down, in both the TUI and batch.
  2. When the value comes after the broken part, the value cannot be read. In filter evaluation, the row is excluded. In a drill-down, reading fails and an error occurs before any filter runs.
  3. In a drill-down, an empty line is skipped by the TUI and causes an error in batch. A whitespace-only line causes an error in both.
