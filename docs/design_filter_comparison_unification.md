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

- For JSON inputs, a row whose filtered cell holds the literal string `"<null>"` or `"<error>"` is also excluded, in both the TUI and batch. The exclusion compares the extracted text, which is the same as for null, missing, and unreadable cells. CSV filters do not make this check, so a CSV cell holding `<null>` is compared as ordinary text.
- A broken JSON Lines row is still evaluated when the value of the filtered key comes before the broken part, because the rest of the row is not validated once that value has been read. This holds in both the TUI and batch.
- In the JSON Lines Full Aggregation drill-down, a row that is broken in the part read while finding the drill-down key fails before any filter runs, so decision 2 does not apply to it. A row broken only after the drill-down value is not read that far and is processed. An empty line is skipped by the TUI, while batch fails on it. A whitespace-only line fails in both.
