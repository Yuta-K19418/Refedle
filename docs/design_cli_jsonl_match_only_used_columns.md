# Design: Reading Only the Used Columns of CLI JSON Lines Rows

This document revises the design in [design_cli_jsonl_read_row_once.md](design_cli_jsonl_read_row_once.md) as a new file.

## ADR 1: When reading a row, match only the used columns and stop reading once all of them are found

### Context
When a row is read once and each column's value is put into an array, the row is read to the end and every property is matched against the names of all input columns. In measurements, when only the first 2 of 50 columns were used, this was 44% slower than before the change, when the row was searched again for each column (from 632.9 ms to 912.4 ms for 20,000 rows). On the other hand, when all 5 columns of data with only 5 columns were used, it was 10% faster.

### Options Considered
- Option A: Match only the columns used by filters or the output, and stop reading once all of them are found (Pros: Removes unnecessary matching and reading for rows where few columns are used / Cons: The used columns must be picked out in advance, and the filters and the output must be linked to them)
- Option B: Match all input columns and read the row to the end (Pros: Simple structure / Cons: Slower than before the change when there are many input columns and few used columns)

### Decision
Adopt Option A. It is put into the type shared by the CLI JSON readers, and is also applied to `BareJsonLinesRecordReader`.

### Rationale
The values of unused columns are only read and thrown away. Because the first value is used for a duplicated key, the result does not change even if nothing is read after all the needed columns are found. Measurements confirmed that Option B is slower than before the change when few columns are used.

### Consequences
When any of the used columns is missing from the row, or is at the end of the row, the row is read to the end. The part after all the used columns are found is not read, so this process does not notice damage in the later part of the row. The side that passes the row must have already checked for broken rows.
