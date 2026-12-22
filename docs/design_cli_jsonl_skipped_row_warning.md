# Design: CLI JSON Lines Skipped Row Warnings

## ADR 1: Also warn about broken rows skipped in Full Aggregation in the CLI

### Context
It has been decided that the plain CLI read warns about skipped JSON Lines rows to stderr at the end of the run. The Full Aggregation DrillDown also skips broken rows, but the user is not told that they were skipped. In implementing the warnings, a decision was needed on whether to also warn about rows skipped in Full Aggregation.

### Options Considered
- Option A: Warn (Pros: The user can notice that rows are missing from the result. The handling aligns with the plain read / Cons: The number and reason of each skipped row must also be passed from the Full Aggregation read)
- Option B: Do not warn (Pros: Fewer changes / Cons: The user cannot notice that rows are missing from the result. For the same broken row, whether a warning appears depends on whether DrillDown is used)

### Decision
Adopt Option A. Broken rows skipped in the CLI Full Aggregation are reported as warnings to stderr at the end of the run, in the same form as the plain read. The exit code remains success (0).

### Rationale
Without a warning, the user cannot notice that some rows are not in the result. Because cell warnings show the line number, the change to pass line numbers from the Full Aggregation read is needed in any case, and the additional change is small.

### Consequences
In the CLI, skipped broken rows appear in the warnings regardless of whether DrillDown is used. Non-object rows do not appear in the warnings in Full Aggregation, because they are not skipped there.

## ADR 2: Warn about blank JSON Lines rows with the same reason as broken rows, and show the total number of skipped rows at the end

### Context
It has been decided that the CLI warns about skipped JSON Lines rows to stderr at the end of the run, up to a cap (100 entries), but this is not implemented yet. Blank and whitespace-only rows are also skipped, by the same check as broken rows. The current check only returns whether a row is valid, so blank rows and broken rows cannot be told apart. A decision was needed on whether to include blank rows in the warnings and, if so, whether to give them a different reason from broken rows.

The current handling is as follows.

| Row state | Plain read | Full Aggregation |
|---|---|---|
| Broken row | Skipped (no warning) | Skipped (no warning) |
| Blank or whitespace-only row | Skipped (no warning) | Skipped (no warning) |
| Not an object, but valid JSON | Skipped (no warning) | Not skipped |

### Options Considered
- Option A: Warn about blank rows and broken rows with one shared reason (Pros: The user can notice that there are rows that do not conform to the specification. The current check does not need to change / Cons: Whether a row is blank or its data is broken cannot be known without looking at that line of the file. When there are many blank rows, the cap fills up and the line numbers of broken rows may not appear in the list)
- Option B: Warn about blank rows with their own reason (Pros: Blank rows and broken rows can be told apart from the warning alone / Cons: The check must be changed to also return the reason)
- Option C: Do not warn about blank rows (Pros: Blank rows do not fill up the cap / Cons: The user cannot notice that rows that do not conform to the specification were skipped. Determining whether a row is blank is also needed)

### Decision
Adopt Option A. Blank and whitespace-only rows are still skipped as now, and are reported with the same reason as broken rows, "skipped because it is blank or not valid JSON". The total number of skipped rows, including non-object rows, is shown at the end of the warnings. This applies to both the plain read and Full Aggregation.

### Rationale
The warning shows the line number, so whether a row is blank or broken can be known by looking at the file. Even when the cap fills up and some rows do not appear in the list, knowing the total prompts the user to review the whole file.

### Consequences
There are two warning reasons: "blank or not valid JSON" and "not a JSON object". When there are many blank rows, the cap fills up and the line numbers of broken rows may not appear in the list. Even then, the warning and the total number of skipped rows are shown.

The handling after this decision is as follows.

| Row state | Plain read | Full Aggregation |
|---|---|---|
| Broken row | Skipped with a warning (blank or not valid JSON) | Skipped with a warning (blank or not valid JSON) |
| Blank or whitespace-only row | Skipped with a warning (blank or not valid JSON) | Skipped with a warning (blank or not valid JSON) |
| Not an object, but valid JSON | Skipped with a warning (not a JSON object) | Not skipped (as now) |
