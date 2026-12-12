# Design: DrillDown Return Destination

## Context
When `ModeController` creates a DrillDownState, it records the `AppState.CurrentMode` at that moment as `PreviousMode`. A recipe can be loaded from any view, so loading one from the JSON Lines table view, FocusedTable, or the error (Placeholder) view records a mode that is not a tree. `ViewManager.ReturnFromDrillDown` handles only the three tree modes and throws `UnreachableException` for any other mode. The same happens not only with FullAggregation DrillDown (JSON Lines / JSON Array) but also on the path that replays a JSON Object Single DrillDown from a recipe.

## ADR 1: The DrillDown return destination is the current tree when started from a tree view, otherwise the tree for the file format

### Options Considered
- Option A: Always derive the corresponding tree mode from the request's `Format` and record it in `PreviousMode` (Pros: no branching / Cons: it changes how the return destination is determined even for a DrillDown from a tree view, which has no bug)
- Option B: Keep recording `PreviousMode` as it is, and map non-tree modes in `ReturnFromDrillDown` (Pros: the meaning of the record does not change / Cons: DrillDownState does not hold the format, so the format must be determined separately at return time)
- Option C: Record `CurrentMode` if it is a tree mode, and only when it is not a tree, derive the corresponding tree mode from `Format` (JsonLines → JsonLinesTree, JsonArray → JsonArrayTree, JsonObject → JsonObjectTree) and record it (Pros: a DrillDown from a tree view records the same mode as before the change. The change is limited to the cases where the bug occurs / Cons: one more level of checking)

### Decision
Adopt Option C. For both FullAggregation DrillDown and Single DrillDown, when the DrillDownState is created, set `PreviousMode` to `CurrentMode` if it is a tree mode, otherwise to the tree mode derived from `Format`.

### Rationale
The only cause of the bug is that a non-tree mode is recorded as the return destination. Option C uses the mode to record as is when it is a tree and fills it in from the format only when it is not, so the fix is limited to this bug. Option A changes how the return destination is determined even on the path from a tree view, which has no bug. Option B adds work to determine the format again at return time. The XML comment of `DrillDownState.PreviousMode` defines it as "the mode to return to when leaving the DrillDown", and Option C is consistent with this definition.

### Consequences
- The behavior of a DrillDown from a tree view does not change.
- When a recipe is loaded from the table view, FocusedTable, or the error view, Backspace also returns to the tree for the file format.
- `ReturnFromDrillDown` continues to assume that the tree's backing data (RowIndexer / JsonObjectEntries) is cached.
