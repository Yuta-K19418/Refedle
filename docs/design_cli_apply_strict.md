# Design: CLI Apply Strict Mode

## ADR 1: apply --strict stops at the first issue and exits with code 1

### Context
`apply` shows failed cell conversions and skipped rows as warnings on stderr, but the exit code stays 0. In automated processing, data inconsistencies may go unnoticed. It was therefore decided to add `--strict`, which ends the run as a failure if there is any issue that would be a warning. A decision was needed on when to stop processing.

### Options Considered
- Option A: Stop at the first issue (Pros: The failure is known early. The change is small / Cons: The problems found in one run are limited to those up to the point where it stopped)
- Option B: Process to the end, then fail (Pros: All problems can be checked together in a list / Cons: For large files, it takes time until the failure is known)

### Decision
Adopt Option A. `RecordProcessor` returns exit code 1 once it confirms an issue, and does not process the remaining rows. The issues known at that point are shown on stderr in the same form as the existing warnings. The temporary file is discarded, and an existing output file is not changed.

### Rationale
Because `--strict` is a strict mode, ending immediately on even one warning is acceptable. In addition, the existing warning display and failure handling can be used as they are for the display and the output file, so it can be implemented at minimal cost.

### Consequences
For a file with multiple problems, the next problem may be found each time the file is fixed and the command is run again. Skipped rows are checked once reading has reached the next valid row or the end of the input, so consecutive ones are shown together. The total number of skipped rows shown is the count up to the point where processing stopped.

## ADR 2: apply --strict treats everything that produces a warning as a failure

### Context
`apply --strict` stops at the first issue and exits with code 1. The current warnings appear not only for failed cell conversions and broken rows, but also for blank rows, whitespace-only rows, and non-object rows (such as `[1,2]`) in JSON Lines. A decision was therefore needed on how much of this to treat as a failure.

### Options Considered
- Option A: Include everything that currently produces a warning (Pros: The presence of warnings matches the result of `--strict`. The change is small / Cons: Even a single blank row causes a failure)
- Option B: Exclude blank and whitespace-only rows (Pros: Files that contain blank rows can also be processed / Cons: Blank rows and broken rows are grouped under the same warning reason, so logic to tell them apart must be added)

### Decision
Adopt Option A. The run fails if there is even one failed cell conversion, unreadable cell, or skipped row (a broken row, blank row, whitespace-only row, or non-object row).

### Rationale
Warnings appear in cases such as when the result does not match the user's intent, or when the input contains data that this software cannot handle. `--strict`, as a strict mode, ends abnormally when it detects even one such problem and notifies the user. In addition, cases where blank or whitespace-only rows are included are assumed not to be very frequent.

### Consequences
Even a single blank row or non-object row causes a failure. To process such a file with `--strict`, the relevant rows must be removed first. If they are not removed, run the command without `--strict`.

## ADR 3: --dry-run takes precedence when combined with --strict in apply

### Context
`apply --strict` ends abnormally when it finds something that produces a warning during conversion. `--dry-run`, on the other hand, only validates the recipe and input and shows the conversion plan, and does not convert data. The warnings that `--strict` targets therefore do not appear. A decision was needed on the behavior when both are specified.

### Options Considered
- Option A: Give precedence to `--dry-run`, and `--strict` has no effect (Pros: The change is small. The plan can be checked just by adding `--dry-run` to the command used for the actual run / Cons: The result of the run does not show that `--strict` has no effect)
- Option B: Make the combination an argument error (Pros: It is clear that `--strict` has no effect / Cons: Argument validation must be added. `--strict` has to be removed each time the plan is checked)

### Decision
Adopt Option A. When both are specified, the behavior is the same as when only `--dry-run` is specified.

### Rationale
Because `--dry-run` does not convert data, there is nothing for `--strict` to detect. Combining them does no harm, so there is no need to make it an error.

### Consequences
Even if `--dry-run --strict` succeeds, it does not show that the data has no problems. To check that, the command must be run without `--dry-run`.
