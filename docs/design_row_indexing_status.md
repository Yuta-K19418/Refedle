# Design: Row Indexing Status

## Context
`IRowIndexer.BuildIndex` is run fire-and-forget by `IndexTaskManager` through `Task.Run`. Each indexer always raises its completion notification in `finally`, so even when the build is interrupted by an exception, it is treated as "completed". The UI has no way to learn that the build failed, and the issue identified the problem that "there is a completion notification, but no place to record a failure". The indexer's state is currently represented only by `IsIndexingCompleted` (bool), and it must be decided where and how to hold the failure.

## ADR 1: Represent the row indexing status as a closed status class

### Options Considered
- Option A: In addition to `IsIndexingCompleted`, add an `IndexingFailure` (`Exception?`) property that represents the failure (Pros: the change is small / Cons: the state is represented by a combination of two values, and the combination "not completed but failed" exists for a moment. It requires an ordering rule: write the failure first and the completion afterward)
- Option B: `IndexTaskManager` watches the Task for failure and notifies the UI through a callback (Pros: the indexers do not change / Cons: completion and failure take separate paths, and the UI side has to handle their arrival order)
- Option C: Pass success or failure as an argument of the completion event (Pros: the notification and the result are one / Cons: a party that reads the state after completion (`IndexingCompletion`, tree views, and so on) cannot receive the result, so the state has to be stored after all)
- Option D: Represent the state as an enum and hold the failure reason as `Exception?` (Pros: the state is a single value / Cons: the problem of combining the enum and the reason remains)
- Option E: Add, to a base class that holds an enum, a derived class that holds a reason only on failure (Pros: the reason is held only on failure / Cons: both the enum and the type represent the state, and they can disagree)
- Option F: Represent the state as a `readonly record struct` (Pros: no allocation / Cons: a struct cannot be derived from, so this falls back to Option D. Because it holds two values, the state and the reason, a read from another thread can see a value in the middle of being rewritten (a new state combined with an old reason), and preventing this requires a `lock`. The state changes only a few times, so avoiding allocation brings no benefit either)
- Option G: Represent the state only with a closed record hierarchy (Pros: impossible states cannot be represented by the type. Because it is a single reference, one write settles the state. The compiler checks the exhaustiveness of switches / Cons: every type that implements `IRowIndexer` (each indexer and the test stubs) needs an implementation)

### Decision
Adopt Option G.
- Define the base `IndexingStatus` (closed) and the derived `IndexingRunning`, `IndexingSucceeded`, and `IndexingFailed(Exception Reason)` (one type per file).
  - `IndexingRunning` is the state until `BuildIndex` completes, and its XML comment states that it also includes the time before the build starts.
  - `IndexingSucceeded` is the state of having ended without failing, and its XML comment states that it also includes cancellation.
- `IRowIndexer` exposes `IndexingStatus IndexingStatus { get; }`.
- The indexer holds the state in a single field with the initial value `IndexingRunning`. When `BuildIndex` ends, it writes `IndexingFailed` if it stopped because of an exception other than cancellation, and `IndexingSucceeded` otherwise (success or cancellation), exactly once, before raising the completion notifications. The write uses `Volatile.Write` so that the UI thread can read the latest value.
- The public API `IsIndexingCompleted` is kept as is, and is computed from `IndexingStatus` with a `switch` expression that lists every case (`IndexingRunning` → false, `IndexingSucceeded` / `IndexingFailed` → true).
- `BuildIndex` rethrows the exception to the caller after writing the failure to the state.

### Rationale
Gathering the state into a single reference removes both impossible combinations and the write-ordering rule, and the failure reason exists only on failure.

Choice of type:
- The enum is not used together with the types so that the type is the only thing that determines the state, and the two cannot disagree.
- A struct is not used because it cannot be derived from, and because a read from another thread can see a value in the middle of being rewritten. With a class, a read or write of a single reference is atomic, and no intermediate value is visible.

Number of states:
- The states are limited to the distinctions in use now. Cancellation and the time before the build starts are not currently distinguished by any code. Because the hierarchy is closed, adding a derived class when it becomes necessary lets the compiler find every place that needs to handle it.

Handling of `IsIndexingCompleted`:
- It is kept as a public API so that the existing call sites that only check whether the build has completed do not have to change.
- It is computed with a `switch` expression that lists every case because, unlike an `is` pattern, a missing case becomes a build error when a derived class is added.

### Consequences
- Every type that implements `IRowIndexer` (each indexer and the test stubs) has to implement `IndexingStatus`. The existing call sites that use `IsIndexingCompleted` do not change.
