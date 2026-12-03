# Design: Unifying the File Open Dialog

## ADR: Remove the File Menu and Route Opening Files Through the `o` Dialog

### Context
Opening a data file and loading a recipe used to live in the File menu. We had been considering adding a shortcut key for loading a recipe, but instead of adding another entry point, we looked at folding recipe loading into the existing open action.

### Decision
- Remove the File menu.
- Route opening files through the file selection dialog that the `o` key opens. No new key is added.
- Add Data / Recipe radio buttons to the dialog so the user can choose whether to open the selected file as a data file or load it as a recipe.
- Show the radio buttons at the bottom of the dialog only when `o` is pressed while a data file is open. When nothing is open, they are not shown.
- After a file is selected, show its path at the top of the screen on a white background that extends to the right edge of the row.

### Rationale
- Every File menu item (Open, Save Recipe, Load Recipe, Exit) is covered by the `o` dialog and the existing keys (`s` and `q`), so there is no reason to keep the menu.
- Separate entry points for opening mean more places to learn. Folding everything into the existing `o` leaves a single entry point.
- Opening data and loading a recipe are both "choose a file" operations, so choosing them in the same dialog is natural. The label is Data rather than File because a recipe is also a file, and splitting the options by role is clearer.
- A recipe is applied to the open data file, so offering it when no file is open would be meaningless.
- So that which file is open can be seen at a glance.

### Rejected Alternatives
- **Add a dedicated recipe-load key (`r`)** — rejected because it adds another entry point for opening.
- **Keep the File menu and only add a recipe-load shortcut** — rejected for the same reason.

### Consequences
- Opening is consolidated on the `o` key, and operations through the File menu are gone.
- Loading a recipe requires a data file to be open first.

## ADR: Filter the Listing on Recipe Selection by Moving Out of and Back Into the Folder

### Context
When the radio buttons switch between Data and Recipe, the file listing must also be narrowed to the selected kind. However, the standard file selection dialog has no public way to rebuild the listing that is shown. The listing is rebuilt only when the dialog moves to a folder.

### Decision
- When Recipe is selected, the file listing shows only .yaml files. When Data is selected, it shows only csv / json / jsonl files.
- The listing is rebuilt within the standard file selection dialog. When the radio selection changes, the dialog moves to the parent folder once and then back to the original folder, which makes it rebuild the listing.
- The side effects of this method are accepted: each switch adds two entries to the navigation history, the listing flickers because it is rebuilt twice, switching has no effect in the root folder, and the selected row and the path input field are reset.

### Rationale
- Only yaml files can be loaded as a recipe, and only csv / json / jsonl files can be opened as data, so files of the other kind serve no purpose in the listing.
- In the standard dialog the listing is rebuilt only when moving between folders, so using that behavior is the way to do this within the public API.
- None of the side effects blocks the operation itself, and switching the radio selection is not a frequent operation, so they were judged acceptable.

### Rejected Alternatives
- **Build a custom file selection dialog** — rejected because the implementation would grow too large just for filtering.
- **Rebuild the listing by rewriting the dialog's internals through reflection** — rejected because it violates the AOT rules.
- **Show all four kinds of files without filtering** — rejected because files that cannot be chosen would appear in the listing.

### Consequences
- Switching the radio selection leaves moves to the parent folder in the navigation history.
- In the root folder, switching does not filter the listing.

## ADR: Remove All Key Blocks During DrillDown Scans

### Context
During a DrillDown scan a loading view is shown, and the only keys that work are Q (quit) and Backspace (cancel). On top of that, as a second guard, Esc / F10 / Alt+F were blocked by the app. With the File menu removed in this change, the menu that F10 / Alt+F opened no longer exists.

### Decision
- Remove all of the Esc / F10 / Alt+F key blocks during DrillDown scans.
- Do not add tests that check that the unblocked keys pass through during a scan.

### Rationale
- For F10 / Alt+F, the menu the block protected is gone. Pressing Esc is the user's own action, and quitting with Esc during a scan reflects the user's intent, so it needs no special protection.
- Keys working is the normal state, and adding tests just to confirm that they are not blocked was judged to be excessive.

### Rejected Alternatives
- **Keep only the Esc block** — rejected because pressing Esc is the user's own action, and there is no reason to treat it specially.

### Consequences
- Pressing Esc during a scan requests quitting without a confirmation, even when there are unsaved changes.
