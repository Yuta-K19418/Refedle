# Design: Reading CLI JSON Lines Rows Once

This design was revised in [design_cli_jsonl_match_only_used_columns.md](design_cli_jsonl_match_only_used_columns.md).

## Context
The CLI JSON Lines reader (`BareJsonLinesRecordReader`) searches for the target key from the start of the row every time it reads a value, both for values compared by filters and for values to output. As a result, it re-reads the same row as many times as there are filters and output columns.

## ADR 1: The CLI JSON Lines reader reads each row once and holds each column's value in an array

### Options Considered
- Option A: Read the row once in `MoveNextAsync` and put each column's value into a fixed-length array sized to the number of columns. Both the values compared by filters and the values to output are taken from the array (Pros: Keys are searched for only once per row / Cons: The row is read to the end even when some columns are not used)
- Option B: Search from the start of the row every time a value is needed (the current approach) (Pros: No change is needed. Reading can stop as soon as the target key is found / Cons: The more filters and output columns there are, the more times the same row is re-read)

### Decision
Adopt Option A. The array holds only the part of the row's bytes that is each column's value, and the value is converted to a string when it is used.

### Rationale
With Option B, the same part of the same row is read many times. With Option A, the number of times keys are searched for does not increase even when the number of filters or output columns grows. The values are not stored as strings because the string compared by a filter and the string to output have different forms, and strings that are never used would also be created.

### Consequences
The process that checks whether the whole row is valid JSON is kept separately, so each row is read twice: once for the check and once for extracting the values. Because values are converted to strings when they are used, only the value part is read once more.
