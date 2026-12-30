# Design: Filters on Missing and Renamed Columns

## ADR 1: Also apply filters on columns missing from the initial schema, reading the values directly from the JSON

### Context
The TUI first builds the JSON Lines schema from the rows at the start of the file, and a background read adds columns that first appear in later rows. Filters on columns missing from the initial schema were skipped, and the filter was not rebuilt after the columns were added. As a result, the rows were not filtered until the view was refreshed.

### Options Considered
- Option A: Apply the recipe's filters even if the columns they use are missing from the initial schema, and read the values directly from the JSON of each row (Pros: The row count is correct from the start, without waiting for the columns to be added. No re-read is needed / Cons: Renames and deletes of columns missing from the schema must be tracked for filters)
- Option B: When columns are added and the filter conditions change, rebuild the filter and read the file again (Pros: Only columns in the schema need to be handled / Cons: A wrong row count is shown until the columns are added. The file must be read once more, and the view position returns to the top)

### Decision
Option A is adopted. Rows without the property are treated the same as null and excluded from the filter results.

### Rationale
With Option A, the row count is correct on the first read and does not change partway through. Option B shows wrong results until the columns are added, and also takes extra time for the re-read.

### Consequences
- This applies only to the JSON Lines table. The CSV and DrillDown tables do not change, because they have all columns from the start.
- As before, the column itself appears on the screen only after it has been added. Until then, only the filter results are already correct.

## ADR 2: Filters on columns that do not exist match 0 rows

### Context
In the TUI's JSON Lines table, it was decided to also apply filters on columns missing from the initial schema and to exclude rows without the property from the results. As a result, when the filter column is found nowhere in the file, for example because of a typo in the column name, all rows are excluded and 0 rows match.

In the CLI, on the other hand, the same filter is ignored and all rows are output. When a filter uses the old name of a renamed column or the name of a deleted column, the filter is ignored in both the CLI and the TUI.

Filters on columns that do not exist are therefore split between cases that match 0 rows and cases where the filter is ignored. One of the two behaviors had to be chosen for all cases.

### Options Considered
- Option A: Match 0 rows (Pros: Consistent with the policy of excluding rows without the property. Typos in column names are easier to notice / Cons: The current behavior of the CLI and the TUI changes)
- Option B: Ignore the filter and keep all rows (Pros: The current behavior of the CLI can stay as is / Cons: Unfiltered results appear even though a filter was specified. In the JSON Lines table, the column is known to be missing only after all rows have been read, so the display changes partway through from 0 rows to all rows)

### Decision
Option A is adopted. A filter on a column that does not exist even after following renames matches 0 rows in both the CLI and the TUI. All of the following cases are treated the same way.
- A column found nowhere in the file
- The old name of a renamed column
- A deleted column

A column that does not exist is treated like a column where every row is null. Null rows do not match any operator, so `NotEquals` also matches 0 rows.

### Rationale
Applying a recipe is modeled on running actions one at a time on the columns of a table in the TUI. Under this model, a column that does not exist when the filter runs cannot be used for filtering, so each of the following cases matches 0 rows.
- A column found nowhere in the file: No row has a value, so no row matches the condition.
- The old name of a renamed column: After the rename, the table has no column with that name. To filter, use the new column name.
- A deleted column: Even if the values remain in the original file, the table no longer has the column after the delete. To filter, place the filter before the delete.

With Option B, all rows are kept even though a filter was specified, so typos in column names are hard to notice and the results are also harder to predict.

### Consequences
- Going forward, neither the CLI nor the TUI will ignore filters on columns that do not exist, and the result will be 0 rows.

## ADR 3: Filters use the column name at that point in the recipe

### Context
The actions in a recipe are applied from top to bottom. When a filter is placed after a column rename, it must be decided whether the filter uses the new name or the original name. The CLI and the TUI have worked with the new name from before, but the reason had not been written down.

### Options Considered
- Option A: Use the column name at that point (the new name after a rename) (Pros: The name shown on the TUI screen stays in the recipe as is. The recipe can be read from top to bottom / Cons: For columns found later, the original name must be looked up from the current name. When a rename is added or removed, later filters must also be rewritten)
- Option B: Use the original column name even after a rename (Pros: Filters do not need to be rewritten when a rename is added or removed. No name lookup is needed / Cons: The name shown on the screen and the name written in the recipe differ. The behavior changes for every format in the CLI and the TUI, and existing recipes that use the new name no longer work correctly)

### Decision
Option A is adopted, and the current behavior is kept. After `late` is renamed to `x`, the filter uses `x`. When the JSON value is read, the original name `late` is used.

### Rationale
Applying a recipe is modeled on running actions one at a time on the columns of a table in the TUI. Under this model, the table has a column with the new name after a rename, so the filter also uses that name. The name shown on the screen stays in the recipe as is, which is also intuitive and easy to use.

If Option B were chosen, it would be more consistent to make the whole recipe independent of the order of actions, but that would greatly change both the recipe format and the TUI operations.

### Consequences
- However many times a column is renamed, a filter can use the name the column has when the filter runs.
- The old name of a renamed column is treated as a column that does not exist.
