# Design: Sequential Reading of CLI JSON Input

## ADR 1: Benchmark Measurement Scope

### Context
We want to find out how much faster it gets by removing `RowIndexer` from the CLI JSON readers and changing them to read sequentially from the beginning. At the time of the issue, the run time had not been measured yet. `ColumnNameResolver` and each Factory's `CreateAsync` are expected not to change how they are called after the change.

### Options Considered
- Option A: Measure the reading side end to end. Treat column name resolution, Reader creation by the Factory, and reading all records as one measurement (pros: the effect of removing the index building that happens twice and the effect of switching to sequential reading can be measured together / cons: how much each contributed cannot be seen separately).
- Option B: Measure per component. Measure column name resolution, and Reader creation through reading all records, separately (pros: the effect of each component is visible / cons: the effect on `apply` as a whole has to be read by adding the results together).
- Option C: Build both Option A and Option B (pros: both views are available / cons: the number of methods grows and the run time gets longer).
- Option D: Measure all of `apply`. Measure `Runner.RunAsync` including writing to the output file (pros: closest to actual usage / cons: the cost of writing is large, and the difference on the reading side becomes hard to see).

### Decision
Adopt Option A. In the same order as `apply`, treat `ColumnNameResolver.ResolveColumnNamesAsync`, the Factory's `CreateAsync`, and reading all records as one measurement.

### Rationale
The effect can be measured including the two full scans that actually happen in `apply`. Because the way the entry point is called does not change, before and after the change can be compared with the same benchmark. Because writing is not included, the difference on the reading side is not buried in the cost of writing.

### Consequences
How much each of column name resolution and the Reader side contributed cannot be told from this benchmark alone.

## ADR 2: Input Paths Measured by the Benchmark

### Context
The reading paths affected by this change are three: JSON Lines (without DrillDown), JSON Lines (with DrillDown), and JSON Array (with DrillDown). Which classes a path goes through differs per path. JSON Lines without DrillDown goes through `BareJsonLinesRecordReader`. The two with DrillDown go through `FullAggregationRecordReader` and `FullAggregationSchemaScanner`. In JSON Array, it additionally goes through `ElementReader`.

### Options Considered
- Option A: Measure all three (pros: every part of the scope the change affects can be checked / cons: the number of measurement cases grows and the run time gets longer).
- Option B: Measure only some of the paths (pros: it finishes in a short time / cons: a path that gets slower but is not measured would go unnoticed).

### Decision
Adopt Option A. Measure the three: JSON Lines (without DrillDown), JSON Lines (with DrillDown), and JSON Array (with DrillDown).

### Rationale
The content of the change differs per path. For example, in JSON Array, a new API is added to `ElementReader`. Therefore, every path needs to be checked individually.

### Consequences
The number of measurement cases is the number of paths (3) multiplied by the number of data sizes.

## ADR 3: Input Data Sizes for the Benchmark

### Context
What this change removes is the cost of the full scan that reads the whole file. Therefore, we want to see how the time grows when the number of rows increases. The input data is created as a temporary file in the benchmark setup phase and deleted at the end.

### Options Considered
- Option A: 100,000 rows and 1,000,000 rows (pros: whether the time grows in proportion to the number of rows can be checked, and the run time stays moderate / cons: the tendency at smaller sizes is unknown).
- Option B: 10,000, 100,000, and 1,000,000 rows (pros: the tendency can be seen in finer detail / cons: the run time gets longer).
- Option C: 100,000 rows only (pros: the run time is the shortest / cons: how it changes with size is unknown).

### Decision
Adopt Option A. The input data sizes are two: 100,000 rows and 1,000,000 rows.

### Rationale
With two sizes, whether the time grows in proportion to the number of rows can be checked. There is no need to look as finely as three sizes would allow, so the option that does not extend the run time was chosen.

### Consequences
At 1,000,000 rows, the input file becomes roughly several tens of MB to 100MB. The number of measurement cases is six, the three paths multiplied by the two sizes.

## ADR 4: Number of Child Elements in the Benchmark Data with DrillDown

### Context
In the two paths with DrillDown (JSON Lines and JSON Array), each record's `orders` array is expanded to produce output rows. For the benchmark test data, we also need to decide how many child elements to put in the array. The number of child elements changes whether the processing that expands one record into multiple rows is exercised, and the file size.

### Options Considered
- Option A: Two per record (pros: the processing that expands one record into multiple rows is also measured, and it is close to actual DrillDown / cons: the 1,000,000-row file becomes about 150MB).
- Option B: One per record (pros: even at 1,000,000 rows it stays within about 100MB / cons: the processing that expands one record into multiple rows is not exercised).

### Decision
Adopt Option A. In the data with DrillDown, each record's `orders` array is given two child elements.

### Rationale
Measuring with data that does not exercise the expansion processing would be a measurement far from actual DrillDown. Being close to actual usage was prioritized over the larger file.

### Consequences
The files with DrillDown become about 15MB at 100,000 rows and about 150MB at 1,000,000 rows (an estimate before the actual measurement). The number of records read becomes twice the number of input records.

## ADR 5: Shape of the Resume-Reading API Added to ElementReader for JSON Array

### Context
The CLI JSON Array reader gets the start position of every 1000 elements from `RowIndexer`'s `GetCheckPoint` and uses it as the starting point of the next batch. Once `RowIndexer` is removed, the start position is no longer known, so a means to read on from where the previous read ended must be added to `ElementReader`. JSON Lines already has `RowReader.EnumerateLines`, which reads one line at a time while moving forward. The current `ReadElements` borrows a 1MB buffer each time it is called, reads up to 1MB, and then takes out only the number of elements needed. Also, passing the position where the previous read finished straight to the next call produces invalid JSON (`[,{...`) because of the comma between elements.

### Options Considered
- Option A: Add a forward-only enumeration API. Give it the same shape as `EnumerateLines`, keep the read state and the buffer, and read through to the end in order (pros: the same bytes are not read over and over. The comma problem does not happen either. It becomes the same shape as JSON Lines / cons: the 1MB buffer is kept borrowed until the read finishes).
- Option B: Make `ReadElements` also return the next start position (pros: the change is small. The same method can continue to be used as in the TUI / cons: the waste of reading and discarding 1MB on every call remains. Separate processing to skip the comma is also needed).

### Decision
Adopt Option A. Add to `ElementReader` an enumeration API, in the same shape as `EnumerateLines`, that returns elements in order from the beginning.

### Rationale
The waste of reading the same bytes over and over disappears, and no processing to skip the comma is needed. Because it becomes the same shape as JSON Lines, the construction of the two readers lines up. Option B, although the change is small, leaves the wasteful reading that this change is meant to remove.

### Consequences
`ElementReader` gains the enumeration method `EnumerateElements`. The existing `ReadElements` that the TUI uses remains as it is. The 1MB buffer is kept borrowed until the read finishes.

## ADR 6: JSON Lines Without DrillDown, Column Name Resolution, and Schema Scanning Receive Records One at a Time Without Accumulating Them

### Context
Once `RowIndexer` is removed, the CLI JSON Lines reading takes the form of reading sequentially from the beginning with `RowReader.EnumerateLines`. The current `BareJsonLinesRecordReader` and `ColumnNameResolver` process rows one at a time after accumulating copies of 1000 rows from `ReadLines` into a list. The split into 1000-row chunks was to match the interval of `RowIndexer`'s checkpoints, and the processing itself has always been one row at a time. Inside `EnumerateLines`, a 64KB buffer is reused to cut out and copy one row at a time.

Removing `RowIndexer` also requires the following to be decided.
- `FullAggregationSchemaScanner` also loses its reason to split by 1000 once `BuildIndex` is removed.
- If column name resolution passes rows one at a time, because `PropertyNameScanner.ScanPropertyNames` takes `IReadOnlyList`, a list must be created on every call.
- The cancellation that was checked every 1000 rows needs a new place to be checked. Checking after reading the next record causes the following two problems.
  - On empty input, the cancellation is missed.
  - The row where an exception was thrown due to cancellation is skipped on retry.

### Options Considered
- Option A: The reading without DrillDown and `ColumnNameResolver` take rows one at a time from the enumerator. The schema scan is not changed. (pros: the scope is narrow / cons: in the schema scan, the 1000-item list remains with no reason for the split. The place to check cancellation is undetermined)
- Option B: In addition to Option A, `FullAggregationSchemaScanner` also processes one record at a time. Widen the argument of `ScanPropertyNames` to `IEnumerable<JsonRawBytes>`. In the sequential-read loop, check cancellation before reading the next record. (pros: it matches the unbatched way of reading. No per-row list is needed. Cancellation is detected even on empty input, and after cancellation no further record is read / cons: the argument type of Engine's public method changes. However, callers still compile as they are)
- Option C: Accumulate 1000 rows at a time (take 1000 rows at a time from `EnumerateLines` into a list). (pros: it is close to the current structure, so the change is small / cons: the 1000-row list remains although the reason for the split is gone)

### Decision
Adopt Option B.
- `BareJsonLinesRecordReader` holds an `IEnumerator<JsonRawBytes>` and takes out one row at a time. `_currentBatch`, `_batchIndex`, `_batchStart`, and `_rowIndexer` are removed.
- `ColumnNameResolver` and `FullAggregationSchemaScanner` also read one record at a time.
- `PropertyNameScanner.ScanPropertyNames` takes `IEnumerable<JsonRawBytes>`.
- In the sequential-read loop, cancellation is checked once per record before reading the next record.
- The `FullAggregationRecordReader` with DrillDown keeps the flow of expanding 1000 records at a time as `ReadNextBatch(fetch)` (as proposed in the issue).

### Rationale
The reason for splitting by 1000 was `RowIndexer`'s checkpoints, and once they are gone there is no need to split. The processing is unchanged at one record at a time, so there is no reason to choose Option C, which uses extra memory for the accumulation. The two reasons for not choosing Option A are the following.
- The same reason applies to the schema scan.
- If column name resolution creates a list for each row, the allocations that were reduced by not accumulating come back.

Checking cancellation before reading is, as with `BuildIndex(ct)` before the change, so that cancellation is detected even on empty input. It is also so that a call that threw an exception due to cancellation does not consume a record.

The reason the `FullAggregationRecordReader` with DrillDown keeps receiving 1000 records at a time is that `FullAggregationRowExtractor.ExtractRows`, which takes out the DrillDown rows, takes a list of records and rebuilds its working collection on every call. Passing records one at a time would create that collection as many times as there are records, increasing allocations. Avoiding that would require reworking Engine's `ExtractRows`.

### Consequences
- In the reading without DrillDown, column name resolution, and schema scanning, what is held at the same time is only the read buffer (64KB for JSON Lines, 1MB for JSON Array) and the single record being processed.
- The per-row copy (the `ToArray` in `LineChunkCursor.CutLine`) remains as much as before the change.
- Cancellation checking goes from every 1000 records to every record (it is only a `CancellationToken` check, so it is light).
- Because the argument type of `ScanPropertyNames` changes, already-compiled assemblies that reference Engine need to be recompiled (Engine is not distributed externally).
