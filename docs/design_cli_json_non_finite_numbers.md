# Design: Write Non-Finite Numeric Text as a JSON String, Keeping the Original Text

## Context
When the CLI converts CSV to JSON (JSON Lines / JSON array), a cell whose text is
NaN / Infinity / -Infinity (case-insensitive), or a value beyond the range of double such as 1e400,
is classified as numeric. The JSON writer passes the non-finite value to Utf8JsonWriter.WriteNumberValue(double),
which throws ArgumentException, and the whole conversion fails.
The same classification is also used for transformed-column output (fill values and the results of timestamp formatting).

In standard JSON (RFC 8259 / ECMA-404), numbers are decimal notation only, and there is no numeric
literal for NaN / Infinity. By the specification, `"key": NaN` is invalid JSON, and the only way to represent NaN
in standard JSON is the string "NaN".
For JSON input, number tokens are written out as their original text and strings are treated as strings,
so this problem does not occur.

## ADR 1: Write non-finite numeric text as a JSON string, keeping the original text

### Options Considered
- Option A: Write the original cell text as a JSON string (e.g., "NaN", "1e400")
  (Pros: no original information is lost. Same as VisiData's default behavior / Cons: strings get mixed into numeric columns)
- Option B: Write null
  (Pros: keeps the column type as number or null. Same as qsv (tojsonl) / Cons: the original text is lost and cannot be distinguished from a real null)

### Decision
Adopt Option A. A cell that becomes a non-finite value is written as a JSON string containing the original cell text as is.
This applies to both the CSV read path and the transformed-column path.

### Rationale
- Since standard JSON has no numeric representation for NaN / Infinity, they cannot be written as numbers. The only form
  that can represent them in standard JSON is a string, so writing them as strings is the representation that follows the specification.
- A "NaN" that appears in JSON input can also only be a string by the specification, so output derived from CSV takes the same form.
- Priority was given to not losing cell information through conversion. With null, it would become impossible to tell from the output
  whether the original was NaN or empty.

### Consequences
- In CLI output, values of the same key can mix numbers and strings (e.g., `1`, `2.5`, `"NaN"`).
  This is because the CLI conversion path has no column types and decides how to write each cell individually. Since this is a rare case, it is accepted.
- Values beyond the range, such as 1e400, are also written as strings, the same as Infinity.
- If, in the future, columns containing these values are judged as Text and usability suffers, a response will be considered.
