# Design: Parenthesized Negative Numbers and Numeric Parsing Styles

## ADR: Parenthesized negative numbers are not numbers

### Context

Whether an accounting-style parenthesized negative number (for example, `(5)` meaning -5) was treated as a number differed between code paths.

- CSV type inference parses floating-point values with `NumberStyles.Float | NumberStyles.AllowThousands`. It does not allow parentheses, so a column of `(5)` values is inferred as Text.
- Filter evaluation, filter value validation, the CLI JSON output (cell classification and writing), and the TUI display formatting used `NumberStyles.Any`. It allows parentheses, so the same `(5)` was read as -5.

As a result, a column inferred as Text was treated as negative numbers by filters and by the CLI output.

### Decision

- Parenthesized negative numbers are not numbers.
- All floating-point parsing uses the same styles as CSV type inference: `NumberStyles.Float | NumberStyles.AllowThousands` (InvariantCulture). This covers filter evaluation, filter value validation, the CLI cell classification and JSON writing, and the TUI display formatting.
- The CLI cell classification and JSON writing use the same styles, because a value classified as numeric is assumed to parse again when it is written.

### Rationale

- Other tools do not treat parenthesized negative numbers as numbers either. Both the standard numeric type of VisiData and the type inference of qsv handle them this way.

### Rejected Alternatives

- **Align CSV type inference with `NumberStyles.Any` and treat parenthesized negative numbers as numbers.** Rejected for the reason above.

### Consequences

- Because `Any` is no longer used, values with a trailing sign (`5-`) and values with a currency symbol (`¤5`) are no longer numbers either, in addition to parenthesized negative numbers.
- JSON Lines type inference is not changed. In JSON Lines, the type of a value is decided by how it is written (unquoted `-5` is a number, and quoted `"(5)"` is a string), so the contents of a string are never read again as a number. A parenthesized value is a string from the start, and this problem does not occur.
