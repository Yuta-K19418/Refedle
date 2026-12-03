# Design: Loading View During Full Aggregation DrillDown Scans

## Background

The Full Aggregation DrillDown scan takes tens of seconds on large files. During that time the screen does not change and no progress is shown, so the app looks frozen.

## Decision 1: Use a Full-Screen Loading View During the Scan

### Options Considered

- Switch to a full-screen loading view (LoadingView) during the scan.
- An overlay approach.
- Keep only a shared base class for the common overlay handling.

### Decision

- Switch to a full-screen LoadingView during the scan. The message is `Scanning…`, following the precedent of the FocusedTable filter (`LoadingView.Create`).
- On completion, show the FocusedTable as before; on failure, show the error display as before.
- Do not show a percentage, and do not report scanner progress.
- Do not unify the overlay handling.

### Rationale

- The current behavior of the other cases (such as the FocusedTable filter and the lazy filtering of CSV/JSON Lines) has not yet been grasped and sorted out. Whether to add an overlay will be decided in a separate piece of work that does that sorting. The requirement this time can be met with a minimal-cost implementation with only the loading view.
- With the LoadingView approach, the common overlay handling is not needed ("do not keep what is not needed"). Keeping only a shared base class is not done either.

## Decision 2: Operations That Work During the Scan

### Options Considered

- Make nothing operable during the scan, limit the keys that work to `Q` and `Backspace`, and stop `t`, `o`, `s`, `c`, `?`, the File menu, Load Recipe, and so on.
- Keep quit, opening another file, and help.
- Keep only quit and help.
- Stop everything.
- Keep the hints for the stopped keys in the status bar.

### Decision

- Nothing can be operated during the scan. Only `Q` and `Backspace` work; `t`, `o`, `s`, `c`, `?`, the File menu, Load Recipe, and so on are stopped.
- Even during the scan, key input inside an open dialog is not stopped (for example, so that the unsaved-changes confirmation shown when `q` is pressed can be answered). What is stopped are the shortcut keys and the File menu.
- The status bar during the scan shows both `q:Quit` and `bs:Back`.
- From keys and the File menu, a second DrillDown scan cannot be started during a scan. The rare case that can arise through a dialog is handled in Decision 6.

### Rationale

- To keep the complexity of state transitions to a minimum. Even during a scan, it is easier to operate when the user can get out by quitting the app (`Q`) or going back (`Backspace`).
- Limiting the keys that work to `Q` and `Backspace` means a second DrillDown scan cannot be started during a scan (it cannot happen because nothing can be operated).
- Stopping every key would make it impossible to answer the `q` unsaved-changes confirmation, so keys inside dialogs are not stopped.

## Decision 3: Aborting the Scan With Backspace

### Options Considered

- With `Backspace` during the scan, abort that scan and return to the previous screen.
- Make `Backspace` during the scan do nothing.
- As a way to implement the abort, stop `AppState.Cts`.
- Propagate the abort to the caller as an exception.

### Decision

- `Backspace` during the scan aborts the scan and returns to the previous screen.
- The abort stops only that scan and produces neither an error nor an exception.
- The previous screen is rebuilt in the mode that was current when the scan started. The rebuild follows the precedent of the existing processing for returning from a DrillDown, and the expansion state of the tree is initialized.

### Rationale

- Stopping `AppState.Cts` is not taken because it would stop index building as well.
- Propagating an exception is not taken because the File menu's Action is async void and the app could crash.

## Decision 4: Display When the Scan Ends With an Exception or a Cancellation

### Options Considered

- When an exception occurs in the scan, ViewManager displays the error. The exception is not returned to the caller. The display processing is not waited for either. (The adopted option.)
- Leave displaying the exception to the caller.
- Return the exception to the caller.
- Wait for the display processing to finish.

### Decision

- Besides the processing that receives the scan result (success or failure), there is a separate mechanism that handles the display when the scan ends with an exception or a cancellation. However, for a cancellation other than Backspace, the view is not changed; switching the screen is left to whatever caused the cancellation (such as opening another file).
- When the scan ends with an exception too, the loading view is not left up and the error is displayed.
- When the scan ends with a cancellation, nothing is displayed. For example, when another file is chosen in a dialog that was opened before recipe replay started the scan, this keeps the new screen from being overwritten.
- ViewManager displays the error for a scan exception and does not return it to the caller. However, a cancellation that is not the user aborting with Backspace (for example, the original scan being stopped by opening another file) is returned to the caller as an exception, as before. The display processing is not waited for.

### Rationale

- Recipe-based execution has no processing to receive and display an exception. Leaving the display to the caller would mean the error is not displayed on the recipe path, so that option is not taken.
- Returning the exception to the caller would also have AppKeyHandler receive it, so the error display would appear twice. Moreover, a display that appears late can replace the next screen, which has already switched, so it is not returned.
- Waiting for the display processing to finish would keep waiting when the app is being closed, so it is not waited for.

## Decision 5: Order of Showing the Loading View and Starting the Scan

### Options Considered

- Start the scan after waiting for the loading view to be shown.
- Skip Begin if already shut down.

### Decision

- Start the scan after waiting for the loading view to be shown.

### Rationale

- So that there is no need to consider the ordering of showing the view and applying the result.

## Decision 6: Rare Cases Not Handled This Time

### Context

- There is a case where another file can be opened during a scan from an Open dialog that had been open since before the scan. It only happens when `o` is pressed in the brief window just before a recipe is loaded; when the file opens, the original scan is cancelled through `AppState.Cts`.
- There is a case where a second scan starts from a Load Recipe dialog that had been open from before, while the startup recipe is scanning. In that case, the old scan's error or result can replace the new `Scanning…`.

### Options Considered

- Do not handle either case this time.
- Handle it with measures such as closing the dialog or stopping operations at the start of the scan.
- Add processing that ignores results and errors from outside the current session.

### Decision

- Neither case is handled this time.
- Write in a code comment the premise that a second scan cannot be started from keys or the File menu.

### Rationale

- Both are rare cases.
