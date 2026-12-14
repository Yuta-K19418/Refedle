# Design: Startup Recipe and File Switching

## Context
When an input file A and a recipe are specified at startup, the recipe is loaded and applied after A has finished loading. While fixing file switching during recipe loading, reading the code showed that if the user opens another file B while A is loading, the startup recipe meant for A can be applied to B. B can have a different schema from A, in which case the recipe meant for A does not match B's columns or structure.

## ADR 1: A startup recipe is discarded, not applied to another file opened while the input file is loading

### Options Considered
- Option A: Discard the startup recipe meant for A instead of applying it to B. If it needs to be applied to B, the user loads the recipe manually (Pros: avoids applying a recipe to a file with a different schema; consistent with the main fix, which discards a recipe when the file is switched during loading / Cons: the recipe specified at startup may not be applied, and the user is not notified)
- Option B: Keep the current behavior and apply it to the file open at that time (B) (Pros: no change needed / Cons: the recipe is applied to a file with a different schema, causing unintended transformations or errors)
- Option C: Do not fix it in this PR and file a separate issue (Pros: the PR scope stays as the issue defines it / Cons: a known bug with the same symptom remains)

### Decision
Adopt Option A and fix it in this PR. The startup recipe meant for input file A is discarded, not applied to another file B opened while A is loading. Reapplying it is left to the user's manual action.

### Rationale
B can have a different schema from A, and applying the recipe meant for A to B gives unintended results. It follows the same approach as the main fix, which discards a recipe when the file is switched during recipe loading, and the symptom users see is the same, so it is fixed in the same PR.

### Consequences
A recipe specified at startup is not applied if another file is opened while the input file is loading, and the user is not notified. If needed, the user reloads the recipe from the Open dialog.
