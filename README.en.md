<p align="center">
  <img src="assets/icon.svg" alt="Chojema ShotDesk" width="112" />
</p>

# Chojema ShotDesk

[한국어](README.md)

**Chojema ShotDesk** is a lightweight, memory-resident screen capture and image annotation application for Windows and macOS. It stays quietly in the system tray (or macOS menu bar) with minimal idle memory usage and provides smart window/element detection, scrolling capture, native OCR, and the standalone **Chojema ShotDesk Editor** bundled in the same package.

<p align="center">
  <img src="assets/editor-screenshot.png" alt="Chojema ShotDesk Editor screenshot" width="820" />
</p>

## Key Features

- **Low-Memory Residency**: Stays in the system tray and immediately releases bitmaps, undo buffers, and history caches when the editor window closes.
- **Smart Window & UI Part Detection**: Highlights windows and internal UI parts (ribbons, toolbars, sidebars, worksheets, panels) under the cursor for one-click capture, or drag freely to select any region. Use `Tab`/`Shift+Tab` or the mouse wheel to cycle between inner parts and the full window.
- **Non-Destructive Cursor Capture**: Toggle cursor inclusion in Settings or on the capture overlay (`C` key). Captured cursors appear as an editable layer in the editor so you can move or delete only the cursor (`Delete`) without altering the image.
- **Live Pixel Loupe**: Displays a `15×15` pixel magnifier with `(X, Y)` coordinates and `#HEX` color readout during region selection.
- **Scrolling Capture & Auto-Stitching**: Automatically scrolls and stitches tall content into a single seamless screenshot on both Windows and macOS.
- **Native OS OCR**: Extracts text from screen regions or edited images using built-in Windows (`Windows.Media.Ocr`) and macOS (`Vision`) engines with no external dependencies.
- **Rounded Window Corner Masking**: Handles Windows 11 rounded and asymmetric window corners with alpha transparency, and supports optional shadow exclusion on macOS.
- **Standalone Image Editor (`Chojema ShotDesk Editor`)**:
  - Included in the unified package alongside `ChojemaShotDesk.exe`, and can also be launched independently via `ChojemaShotDeskEditor.exe`.
  - Supports opening local image files (`Ctrl+O`), drag-and-drop, and pasting clipboard images (`Ctrl+V`).
  - On Windows (`Setup.exe`), automatically registers in both the Explorer context menu and **Open with** for supported image formats.
- **Full-Featured Image Editing & Effects**:
  - Annotations: Arrow, rectangle, ellipse, line, freehand pen, highlighter, pixelate blur, step numbers, text callouts, **10 UI cursor & mouse action stamps** (pointer, hand, move, I-beam, crosshair, click highlight, left single/double-click, right click, wheel scroll), eyedropper, and stroke widths (S/M/L).
  - Region Editing: Marquee selection and **Magic Wand (similar color selection with tolerance and contiguous toggle)** with transparent erase (`Delete`), solid color fill, and boundary-interpolated smart fill.
  - Sizing & Cropping: **Interactive 8-handle Crop** (dimmed outside mask, rule-of-thirds guides, `Enter`/`Esc`), 9-anchor `Exact Crop`, aspect-locked `Resize`, and `Auto Trim` for outer margins.
  - Safe Saving: The first Save (`Ctrl/Cmd+S`) opens the save dialog preselected to the configured default folder; later saves update the same file directly. Use `Save As` to change the name or location. The editor prompts before discarding unsaved edits.
  - Borders & Cutouts: One-click `Beautify` card background & shadow, outer `Border` (custom thickness and color), `Torn Edge` on all or individual sides, and horizontal/vertical `Cutout` with straight, wave, or torn-paper seam styles.
  - Canvas Navigation: `Ctrl + Mouse Wheel` (`Cmd + Wheel` on macOS) zoom, `Ctrl+0` / `Ctrl++` / `Ctrl+-` shortcuts, status-bar `100%` / `Fit` view modes, and canvas panning via `Pan` tool, `Space + Drag`, or `Middle Mouse Drag`.
  - Recent captures history strip and pixel-level Undo/Redo (`Ctrl+Z` / `Ctrl+Y`).
- **Optional Floating Widget (Windows)**: Toggleable from the tray menu with horizontal/vertical/square layouts, capture delay selector (None / 3s / 5s / 10s), draggable position persistence, and automatic hiding during fullscreen apps.
- **Bilingual UI & GUI Settings**: Supports Korean and English with launch-at-login toggle, folder picker, format selection (PNG/JPEG/WebP), and customizable hotkeys. `About & Updates` checks for a new version, then downloads and opens its installer.

## Default Shortcuts

| Action | Windows | macOS |
|---|---|---|
| Capture Region | `PrintScreen` | `Cmd + Shift + 4` |
| Capture Full Screen | `Ctrl + PrintScreen` | `Cmd + Shift + 3` |
| Capture Active Window | `Alt + PrintScreen` | `Cmd + Shift + 5` |
| Capture OCR Text | `Ctrl + Shift + O` | `Cmd + Shift + O` |
| Editor Zoom | `Ctrl + Wheel` / `Ctrl + +` / `Ctrl + -` / `Ctrl + 0` | `Cmd + Wheel` / `Cmd + +` / `Cmd + -` / `Cmd + 0` |
| Open / Paste in Editor | `Ctrl + O` / `Ctrl + V` | `Cmd + O` / `Cmd + V` |

## Requirements

- .NET 10 SDK or later (for building from source)
- Windows 10/11 (x64 / ARM64) or macOS 13+ (Apple Silicon / Intel)

## Build and Run

### Windows

```powershell
dotnet restore ChojemaShotDesk.slnx
dotnet build ChojemaShotDesk.slnx -c Release
dotnet run --project src/ShotDesk.App/ShotDesk.App.csproj -c Release
# Launch the standalone editor directly
dotnet run --project src/ShotDesk.Editor/ShotDesk.Editor.csproj -c Release
```

### macOS

Run the bundling script on macOS to generate `Chojema ShotDesk.app`:

```bash
chmod +x packaging/macos/build-macos-app.sh
./packaging/macos/build-macos-app.sh osx-arm64
```

Use `osx-x64` instead of `osx-arm64` for Intel Macs.

## Changelog

See [CHANGELOG.en.md](CHANGELOG.en.md) ([한국어](CHANGELOG.md)) for release notes.

## License

[MIT License](LICENSE) © Chojema
