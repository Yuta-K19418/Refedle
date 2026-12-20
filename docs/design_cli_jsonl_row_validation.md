# Design: CLI JSON Lines Row Validation

## ADR 1: Validate the whole syntax of each JSON Lines row in the CLI and do not output broken rows

### Context
The CLI JSON Lines reader (`BareJsonLinesRecordReader`) reads, for each cell, only from the start of the row up to the target key. There is no syntax check of the whole row anywhere. As a result, columns before the broken position are read as values, pass the filter, and are output. Only the columns after the broken position become `Invalid`. A per-row check existed before, but it was removed for performance. Because reading the whole row increases the cost, a decision was needed on whether to perform the check.

### Options Considered
- Option A: Check the whole row and do not output broken rows (Pros: Handles rows as the JSON Lines specification defines. Partial values of a broken row do not slip into the output unnoticed / Cons: Even when few columns are used, the cost of reading the row to the end is incurred)
- Option B: Do not check (as now) (Pros: No additional cost / Cons: Depending on the key position, a broken row passes the filter and is output)

### Decision
Adopt Option A. The CLI JSON Lines reader checks the syntax of the whole row, and broken rows are not output regardless of whether a filter is present. Skipped rows are reported as warnings to stderr at the end of the run, in the same form as cell warnings. The exit code remains success (0).

### Rationale
Whether a row is broken cannot be determined without reading it to the end. Other tools also detect broken rows (jq and jless fail the whole input. DuckDB's `read_json` and tabiew (Polars) fail by default. VisiData shows it as an error row). This cost cannot be avoided. Not checking while handling JSON Lines is not appropriate. The exit code is aligned with how cell warnings are handled.

### Consequences
Because the row is read to the end even when few columns are used, it may be slower by that amount (it will not be measured). Broken rows that are currently output as `Invalid` cells disappear from the output.

## ADR 2: Treat a JSON Lines row with extra text after the closing brace as broken

### Context
It was decided that the CLI checks the whole syntax of each JSON Lines row and does not output broken rows (ADR 1). On top of that, a decision was needed on whether to include rows like `{"a":"trail","b":4} garbage`, which are a valid object up to the closing brace followed by extra text, among broken rows. Currently, such a row is not excluded by the filter, and in the output the extra text is dropped, giving `{"a":"trail","b":4}`. Also, the handling differs: the batch column-name scan ignores the keys of this row, while the TUI schema scan uses them.

### Options Considered
- Option A: Treat it as broken (Pros: Handles rows as the JSON Lines specification defines. Extra text is not silently dropped / Cons: Even a row with only trailing garbage is not output, regardless of whether a filter is present)
- Option B: Treat it as not broken (Pros: The content up to the closing brace is readable, so the filter can be evaluated with those values / Cons: Treats a row outside the specification as valid, and the extra text is silently dropped)

### Decision
Adopt Option A. A row with extra text after the closing brace is treated as broken.

### Rationale
The JSON Lines specification is "one JSON value per line, terminated by a newline", and a row with extra text after the closing brace does not satisfy it.

### Consequences
A row with extra text after the closing brace is not output. The whole-row validation also needs to confirm that no non-whitespace character follows the closing brace. Whitespace after the closing brace is allowed (in RFC 8259, whitespace before and after a value is valid, and jsonlines.org also states that surrounding whitespace is ignored. CRLF rows do not become broken either).

## ADR 3: Skip a JSON Lines row whose top-level value is not an object as out of scope

### Context
It was decided that the CLI checks the whole syntax of each JSON Lines row and does not output broken rows (ADR 1). On top of that, a decision was needed on how to handle rows like `[1,2]`, `123`, and `"abc"`, which are valid JSON but whose top-level value is not an object. The JSON Lines specification allows any JSON value on each line, so these are valid rows under the specification and are not broken. On the other hand, the CLI builds one output record by extracting column values from each row by key name, so column values cannot be extracted from a row without keys. Currently, such a row is output with all cells `Invalid`. The CLI column-name scan skips this row.

### Options Considered
- Option A: Treat it as broken (Pros: Can be handled the same way as broken rows / Cons: Treats a row that is valid under the specification as "broken", and the warning reason does not match reality)
- Option B: Skip it as out of scope and warn with the reason that it is not an object (Pros: Rows from which column values cannot be extracted do not slip into the output. Aligns with the column-name scan. The warning reason matches reality / Cons: Rows that are valid under the specification are also not output)
- Option C: As now, output it as a row with all cells `Invalid` (Pros: Does not discard rows that are valid under the specification / Cons: Empty rows slip into the output. Inconsistent with the column-name scan)

### Decision
Adopt Option B. A row whose top-level value is not an object is not output regardless of whether a filter is present, and is skipped as out of scope. Skipped rows are reported as warnings at the end of the run, like broken rows, with the reason "skipped because it is not a JSON object".

### Rationale
Since one output record is built by extracting column values, column values cannot be extracted from a non-object row, and outputting it would produce a meaningless record. However, because it is valid JSON, it is distinguished from broken rows.

### Consequences
In the warnings, broken rows and non-object rows can be told apart by their reason. The exit code remains success (0), the same as for broken rows.

## ADR 4: Treat a JSON Lines row containing invalid UTF-8 as broken

### Context
It was decided that the CLI checks the whole syntax of each JSON Lines row and does not output broken rows (ADR 1). The implementation checks the row by reading it to the end with `Utf8JsonReader`, but `Skip()` only checks the JSON structure and does not check the UTF-8 inside strings. As a result, review found that a row containing an invalid byte (e.g. `0xFF`) inside a string could pass the check, pass the filter, and be output.

### Options Considered
- Option A: Also check the UTF-8 of the whole row and treat it as broken if invalid (Pros: Handles rows as the JSON Lines specification (UTF-8) defines. Invalid bytes do not turn into replacement characters and slip into the output / Cons: One more check per row)
- Option B: Check only the structure (Pros: No additional check / Cons: A row containing invalid bytes is output as a valid row)

### Decision
Adopt Option A. Apply `Utf8.IsValid` to the whole row, and skip a row containing invalid UTF-8 as broken.

### Rationale
The JSON Lines specification requires UTF-8, and a row containing invalid bytes does not satisfy it. Since it can be checked without memory allocation, it is included as a defense.

### Consequences
A row containing invalid UTF-8 is not output, regardless of whether a filter is present.

## ADR 5: Skip a JSON Lines row nested deeper than 64 levels without changing the limit

### Context
It was decided that the CLI checks the whole syntax of each JSON Lines row and does not output broken rows (ADR 1). The `Utf8JsonReader` used for the check throws an exception by default when nesting exceeds 64 levels. Because the row is now read to the end, a row containing nesting deeper than 64 levels is skipped in the same way as a broken row. Previously, the values of columns before the deep part were output. The limit is not changed anywhere in src, and the CLI column-name scan also skips such rows with the same limit.

### Options Considered
- Option A: Keep the limit and skip the row (Pros: Aligns with the column-name scan. No additional setting / Cons: Rows deeper than 64 levels are not output)
- Option B: Raise the limit (Pros: Deep rows can also be output / Cons: Other read paths such as the column-name scan would need to be changed to match)

### Decision
Adopt Option A. The limit stays at the default of 64 levels, and rows exceeding it are skipped. No test case is added for this behavior.

### Rationale
Exceeding 64 levels in real data is a rare case, so it is not handled to that extent.

### Consequences
A row containing nesting deeper than 64 levels is not output, regardless of whether a filter is present.
