# Design: Empty and Whitespace-Only JSON Keys as Column Names

## ADR: Keep Empty and Whitespace-Only JSON Keys as Column Names

### Context
Keys such as `""` and `" "` are valid JSON, but the column name guard (`ColumnSchema`) throws an ArgumentException for them, so the TUI table view and the CLI for JSON Array / JSON Object fail. The CLI for JSON Lines succeeds. CSV replaces empty and whitespace-only headers with `Column{n}`.

### Decision
Keep the key as the column name (Pros: no data is lost, output keys stay as they were, and the change is small / Cons: hard to tell apart in the TUI headers). Empty and whitespace-only JSON keys are used as column names as they are. The TUI and the CLI handle them the same way for all of JSON Lines, JSON Array, and JSON Object.

### Rationale
In CSV, values are determined by position, so even if `Column{n}` is assigned, later processing can identify the column by that name, and it becomes easier to understand. In JSON, keys have no order, so `Column{n}` cannot be assigned. Therefore, the key is kept as the column name. Empty and whitespace-only JSON keys are a rare case, so not much cost is spent on handling them.

### Rejected Alternatives
- **Replace them with `Column{n}`, the same as CSV** (Pros: consistent with CSV, and the headers are easy to read) — rejected because JSON keys have no order, so numbers cannot be assigned, and both value lookup and output keys would change.
- **Skip them** (Pros: the exception goes away) — rejected because the values would silently disappear from the output.
- **Report an error** (Pros: data is not changed silently) — rejected because valid JSON could not be handled, and the CLI for JSON Lines, which succeeds today, would also fail.

### Consequences
- CSV's replacement with `Column{n}` stays as it is.
- When a key is duplicated within one object, the first occurrence still wins, as it does today.
- In the TUI headers, `""` and `" "` are hard to tell apart.
