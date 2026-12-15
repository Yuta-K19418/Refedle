# Design: Blank Lines in JSON Lines Full Aggregation DrillDown

## ADR: Skip Empty and Whitespace-Only Lines in JSON Lines Full Aggregation DrillDown

### Context
How empty lines and whitespace-only lines in JSON Lines are handled differs by the way the file is read. In Full Aggregation DrillDown, the TUI and the CLI do not handle them the same way.

| How JSON Lines is read | Empty line | Whitespace-only line |
|---|---|---|
| Normal (no DrillDown), TUI | Shown as an invalid JSON line | Shown as an invalid JSON line |
| Normal (no DrillDown), CLI | Skipped | Skipped |
| Full Aggregation DrillDown, TUI | Skipped | Fails |
| Full Aggregation DrillDown, CLI | Fails (even with extra empty lines at the end of the file) | Fails |

The jsonlines.org specification states that an empty line is not a valid JSON value. JSON Array reads the whole array as a single JSON value, so this problem does not occur there.

### Decision
In JSON Lines Full Aggregation DrillDown, both the TUI and the CLI skip empty lines and whitespace-only lines (Pros: matches normal CLI reading, and extra newlines at the end of the file no longer cause a failure / Cons: input irregularities can go unnoticed).

### Rationale
Under the JSON Lines specification, empty lines and whitespace-only lines are not valid lines. However, the normal view (no DrillDown) shows these lines as invalid JSON and handles them without crashing the app. So that Full Aggregation DrillDown also does not crash the app, these lines are left out of the aggregation, and both kinds are skipped.

### Rejected Alternatives
- **Make both an error** — this would not let input irregularities go unnoticed, but it was rejected because it conflicts with normal reading, and files that the TUI can open today would no longer open.
- **Skip only empty lines and make whitespace-only lines an error** — this is close to the current TUI behavior and is a smaller change, but it was rejected because the difference between empty and whitespace-only lines is hard for users to see, and it also conflicts with normal reading.

### Consequences
- In JSON Lines Full Aggregation DrillDown, both the TUI and the CLI skip empty lines and whitespace-only lines and no longer fail.
- Users are not told that lines were skipped.
- The TUI normal view (no DrillDown) stays as it is and shows these lines as invalid JSON lines. CLI reading without DrillDown also stays as it is and skips them.
