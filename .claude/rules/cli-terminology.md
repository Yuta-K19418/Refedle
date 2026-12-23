---
paths:
  - "src/App/Cli/**/*.cs"
  - "tests/Refedle.Tests/App/Cli/**/*.cs"
---

# CLI Terminology

The existing code did not separate "row" and "record" by design. These definitions keep the two from getting more mixed up, so some older names may not follow them. Use them in new and changed code: type, member, variable, and test names, and comments.

## Row and Record
- **row**: one unit read from the input file (a JSON Lines line, a JSON Array element, or a logical CSV row, which may span several physical lines). It may be blank or malformed
- **record**: one unit extracted from a row as a candidate for output. Filters may still drop it, and one row can yield zero, one, or many records

## Scope
These definitions are only for the CLI, which writes an output file. The Engine has no output file, and the TUI shows the units extracted by a DrillDown as table rows, so "rows" is the right word there (`FullAggregationRowExtractor.ExtractRows`, `FocusedTableRow`). Do not rename them; call the result records once the CLI receives it.
