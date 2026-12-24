# Changelog

[한국어](CHANGELOG.md)

## [0.2.15] - 2026-12-24

### Fixed

- When updating, the Windows installer now suggests the existing installation folder. Previously, it always suggested the default location, even if the app was installed elsewhere.
- Selecting the existing installation folder with Browse in the Windows installer no longer adds the folder name a second time.

## [0.2.14] - 2026-12-24

### Changed

- Settings tabs now have shorter names: `Capture` and `About`. Update checks are in `About`.

## [0.2.13] - 2026-12-24

### Added

- Check for new versions in `About & Updates` in Settings. If one is available, ShotDesk downloads the installer for your system, verifies its SHA-256, and opens it.

## [0.2.12] - 2026-12-24

### Changed

- After the first save, Save and `Ctrl/Cmd+S` no longer ask for a location. Edits are saved to the same file, and if nothing has changed, only the saved status is shown.
- Use `Save As` to change the name or location. The save dialog still opens for the first save of an opened file, or when the saved file no longer exists.

## [0.2.11] - 2026-12-09

### Changed

- Copy File Name and Copy Path briefly show the copied text and a confirmation below the button. If copying fails, the same callout shows an error.

## [0.2.10] - 2026-12-09

### Changed

- The editor always shows Copy File Name and Copy Path. They stay disabled with a save hint until you save the image or open an existing file.

## [0.2.9] - 2026-12-09

### Added

- Copy a saved image’s file name or full path from the editor toolbar.

## [0.2.8] - 2026-12-01

### Changed

- Replaced the editor toolbar icon for **Insert UI Cursor** with a mouse shape so it no longer looks like the Select tool's arrow.

## [0.2.7] - 2026-12-01

### Added

- Added an **Insert UI Cursor** tool to the editor with **10 interface cursor and mouse action stamps**:
  - 6 cursor shapes: Select Pointer, Hand Click, Move Cursor, Text Input (I-Beam), Crosshair, and Click Highlight
  - 4 mouse action icons: Left Click (Single), Left Double-Click (`×2`), Right Click, and Mouse Wheel Scroll
- Stamp size follows the stroke-width presets (S/M/L) and accent color follows the active color swatch. Inserted stamps remain editable (drag to move, press `Delete` to remove, Undo/Redo supported).

This release shipped macOS DMGs (Apple Silicon and Intel) first; Windows x64 installer and portable ZIP were added to the same release later.

## [0.2.6] - 2026-12-01

### Changed

- Clicking **Save** (`Cmd/Ctrl+S`) in the editor now opens the save dialog with the configured default save folder preselected, rather than saving immediately. The configured default format (PNG/JPEG/WebP) and timestamped filename are prefilled, and the unsaved-changes prompt uses the same flow.

This release shipped macOS DMGs (Apple Silicon and Intel) first; Windows x64 installer and portable ZIP were added to the same release later.

## [0.2.5] - 2026-12-01

### Added

- **Region capture cursor option & non-destructive cursor editing**: Toggle mouse cursor inclusion in Settings > Capture or directly on the region capture overlay (`C` key). Captured cursors appear as an editable layer in the editor so you can drag to reposition or delete only the cursor (`Delete` key or `Delete Cursor` button, with Undo support) without affecting the underlying image.
- **Window & UI part auto-detection with hierarchy cycling**: Both macOS (`AXUIElement`, requires Accessibility permission) and Windows (UI Automation + `EnumChildWindows`) now detect internal UI parts (ribbons, toolbars, sidebars, worksheets, panels) and full windows across top Z-ordered apps. Press `Tab`/`Shift+Tab` or scroll the mouse wheel to cycle between inner parts and the full window at the cursor position.

### Fixed (Windows)

- Fixed the Windows UI Automation `CurrentBoundingRectangle` struct mismatch (`double` -> Win32 `int` `RECT`) and removed the `GetForegroundWindow` dependency that scanned ShotDesk or the taskbar instead of target apps.

This release shipped macOS DMGs (Apple Silicon and Intel) first; Windows x64 installer and portable ZIP were added to the same release later.

## [0.2.4] - 2026-12-01

### Added

- Added a **Magic Wand** tool to the editor to select matching or similar colors from a clicked seed point with adjustable tolerance (0–100, default 24) and a **Contiguous** toggle (uncheck to select matching colors across the entire image).
- Changing tolerance or contiguous options updates the active selection live from the last clicked point, and works with Erase Transparent (`Delete`), Fill Color, Smart Fill, and Undo/Redo.

### Improved (macOS)

- Updated the macOS packaging script to automatically sign with a local dedicated signing keychain (`Chojema ShotDesk Local`) when present so screen recording permission persists across local rebuilds.

This release ships macOS DMGs (Apple Silicon and Intel) first. Windows users should stay on v0.2.1 until the Windows build is verified.

## [0.2.3] - 2026-12-01

### Improved

- Replaced immediate drag-to-crop with an interactive 8-handle crop overlay in the editor. Clicking the Crop button immediately shows corner and edge handles around the image, a dimmed outside mask, rule-of-thirds guides, and a live pixel size badge.
- Adjust the crop box by dragging handles or edges, moving the box, or dragging a new region. Confirm with the `Apply Crop` button, double-click, or `Enter`, and cancel with `Cancel` or `Esc`.
- Applying Crop, Auto Trim, or Exact Crop now clears any active selection rectangle.
- Cropping to the exact current image dimensions no longer creates a redundant undo entry or marks the document dirty.
- Exact Crop now shows a validation error instead of silently closing when non-numeric or `< 4` values are entered.

This release ships macOS DMGs (Apple Silicon and Intel) first. Windows users should stay on v0.2.1 until the Windows build is verified.

## [0.2.2] - 2026-11-30

### Fixed (macOS)

- Region capture on Retina displays no longer lands at twice the selected position, and selections toward the right or bottom edge now capture and open the editor.
- The selection overlay now covers the menu bar, so window highlights and selections are no longer shifted down by its height.
- The first click after starting a capture from the menu bar is no longer ignored.
- Missing screen recording permission now opens the system prompt or the Settings pane instead of failing silently.
- The macOS menu bar shows “Chojema ShotDesk” instead of “Avalonia Application”.
- A second instance launched from Terminal now forwards its command to the running app instead of starting another copy.

This release ships macOS DMGs only. Windows users should stay on v0.2.1.

## [0.2.1] - 2026-11-29

### Fixed

- The editor checks for unsaved changes before opening a capture or file, pasting an image, selecting a recent image, or closing. Failed saves and canceled switches preserve the current edits.
- Automatic saves use a unique filename when a name is taken. Overwrite saves replace the destination after the new file has been written. Undo and redo track changes relative to the last save.
- Scrolling capture stitches the correct rows after stalled frames and repeated pixel bands. The editor flags partial captures when overlap is uncertain or the frame limit is reached.
- Zoomed images can be panned past either edge on a scrollable axis, with room around the image.

The Windows x64 installer and portable package are available first. macOS downloads will be added later.

## [0.2.0] - 2026-11-29

### Changed
- Reorganized the editor: the action bar is a single row, image effects (Auto Trim, Exact Crop, Cutout, Resize, Border, Torn Edge, Beautify) live in an `Image` menu, and `Save As` and `Settings` in a `More` menu. `Save` is the only primary button
- Drawing tools are icon buttons in groups, with names and usage in tooltips
- Erase Transparent, Fill Color and Smart Fill appear only while a region is selected
- The capture overlay now dims only outside the selection or detected window, so the captured area keeps its real brightness

### Added
- Empty editor state with capture, open, paste and drop hints
- Active state for stroke widths and colour swatches
- Hotkey fields in Settings record the shortcut you press

### Improved
- Large images open fitted to the window; small images are never enlarged past 100%
- The status bar shows the file name instead of the full path (full path in a tooltip)
- Settings check boxes and selections use the app accent, and options for other platforms are hidden
- The floating widget delay button uses localized text (for example `0s`) and a tooltip

### Fixed
- Clicking `Settings` in the standalone editor (`ChojemaShotDeskEditor`) crashed the app

## [0.1.15] - 2026-11-28

### Improved
- Added tooltips with keyboard shortcuts to editor buttons (Open, Paste, Undo/Redo, Copy, Save, Zoom), plus tooltips and screen reader names for stroke widths and colour swatches
- Dialogs (Border, Torn Edge, Resize, Exact Crop, Cutout, Save confirmation, OCR result) and Settings now accept `Enter` to confirm and `Esc` to cancel
- Dialogs size their height to content so text no longer clips across languages or display scaling, with unified margins, headers, and buttons
- The capture app and standalone editor now share a single style file

### Fixed
- The `*.app/` rule in `.gitignore` excluded the `src/ShotDesk.App/` source; the repository now builds the full app on its own

## [0.1.14] - 2026-11-28

### Improved
- Updated the editor top action bar to use a responsive `WrapPanel` so buttons wrap cleanly instead of being clipped in narrow windows
- Added canvas panning with the `Pan` tool, `Space + Left Drag`, or `Middle Mouse Drag` when zoomed in
- Changed the default editor tool from `Arrow` to `Select` so dragging on the canvas does not unexpectedly draw an arrow on startup

## [0.1.13] - 2026-11-28

### Added
- Added outer `Border` tool with configurable thickness and color
- Added `Torn Edge` effect selectable for all sides or individual edges (Top, Bottom, Left, Right)
- Added horizontal/vertical `Cutout` strip removal and joining with Straight, Wave, or Torn-paper seam styles

## [0.1.12] - 2026-11-28

### Added
- Added `Ctrl (or Cmd on macOS) + Mouse Wheel` canvas zoom and `Ctrl + 0` / `Ctrl + +` / `Ctrl + -` zoom shortcuts in the editor

## [0.1.11] - 2026-11-28

### Improved
- Registered `Chojema ShotDesk Editor` in Windows `Applications`, `ProgID`, and per-extension `OpenWithProgids` with `SHChangeNotify` so it appears immediately in both Explorer right-click and "Open with" menus

## [0.1.10] - 2026-11-28

### Changed
- Removed standalone editor release archive and unified both capture (`ChojemaShotDesk.exe`) and editor (`ChojemaShotDeskEditor.exe`) inside the single `Chojema ShotDesk` Setup and portable packages

## [0.1.9] - 2026-11-28

### Changed
- Unified standalone editor app, executable, shortcut, and context-menu naming to `Chojema ShotDesk Editor` (`ChojemaShotDeskEditor`)

## [0.1.8] - 2026-11-28

### Added
- Added standalone image editor executable `ShotDeskEditor` (supports command-line file opening, file picker, drag-and-drop, and clipboard image paste `Ctrl+V`)
- Added local image file open (`Ctrl+O`), drag-and-drop, and clipboard image paste (`Ctrl+V`) to the built-in editor
- Bundled `ChojemaShotDesk` and `ShotDeskEditor` in the installer with Windows Explorer image context-menu integration (`Edit with ShotDesk Editor`)

## [0.1.7] - 2026-11-28

### Added
- Added `Exact Crop` with a 9-anchor grid (Top-Left, Center, Bottom-Right, etc.) and exact pixel dimensions (e.g., `600×300`, `300×300`)

## [0.1.6] - 2026-11-28

### Added
- Added zoom (`-` / `+`), default `100%` original size view, and `Fit` to canvas window size controls in the editor status bar
- Added Launch at Login (auto-start) option in Settings (General tab) for Windows and macOS

## [0.1.5] - 2026-11-28

### Changed
- Added a studio gradient, subtle dot-grid backdrop, and crisp outer frame to the editor canvas viewport so solid white or black captures remain clearly distinguishable

## [0.1.4] - 2026-11-28

### Changed
- Improved floating widget capture delay selector into a dropdown menu (0s / 3s / 5s / 10s)
- Added floating widget shape options (Horizontal / Vertical / Square)
- Updated Windows installer (`Setup.exe`) to display the default install path and allow changing it before installing

## [0.1.3] - 2026-11-28

### Changed
- Changed floating capture widget default so it is not always on top, and added a Settings option to toggle always-on-top behavior

## [0.1.2] - 2026-11-28

### Added
- Unsaved-changes confirmation dialog (Save / Don't Save / Cancel) when closing the editor window
- Delayed capture (0s / 3s / 5s / 10s) selectable from tray menu, floating widget, and settings with a corner countdown HUD (ESC to cancel)

## [0.1.1] - 2026-11-28

### Changed
- Redesigned the Settings window with left sidebar navigation, card layout, and a fixed bottom Save/Cancel footer
- Fixed standalone Settings dialog opened from the tray menu so floating widget and hotkey changes apply immediately on save

## [0.1.0] - 2026-11-28

### Added
- Memory-resident system tray lifecycle, optional Windows floating capture widget (auto-hidden in fullscreen), and single-instance named pipe activation
- Smart window & UI element hover highlighting with one-click capture and live `15×15` pixel magnifier loupe
- Windows (GDI/DWM with asymmetric rounded-corner alpha masking) and macOS (`screencapture`/CoreGraphics with shadow toggle) capture backends
- Cross-platform vertical scrolling capture and overlap stitching (`ImageStitcher`)
- Native OS OCR text extraction via Windows (`Windows.Media.Ocr`) and macOS (`Vision`)
- SkiaSharp image editor with annotations, eyedropper, stroke widths, selection transparent erase/color fill/smart fill, auto-trim, card beautify, aspect-locked resize, crop, recent captures history strip, and pixel-level undo/redo
- Clipboard support for Windows (transparent PNG + DIB) and macOS (PNG + text)
- Application icon assets for Windows (`.ico`) and macOS (`.app` bundle script and iconset)
- Korean/English UI, GUI settings window (with folder picker and hotkey editing), and bilingual documentation
