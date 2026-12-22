# Changelog

All notable changes to **N14L18** are documented here.

## [1.0.0] - 2026-12-22

### Added
- **Phase 1 — Foundation & Core File Manager**
  - Four-project solution (`N14L18.Core`, `N14L18.Services`, `N14L18.Windows`, `N14L18.App`) plus `N14L18.Tests`.
  - Centralized branding (`N14L18`), custom multi-size `N14L18.ico` and SVG vector icon, and locally bundled 24x24 geometric icon dictionary.
  - Navigation: Back, Forward, Up, Refresh, clickable breadcrumbs, editable address bar (drives, paths, UNC).
  - Virtualized Details view, Compact list, Small/Medium/Large icon grids, folder-first sorting, multi-select, and context menus.
  - Background `FileOperationService`: 1 MB streaming copy, safe copy-verify-delete cross-volume move, conflict resolution dialog (Replace / Skip / Keep Both / Cancel / Apply to all), Recycle Bin delete (`SHFileOperationW`), confirmed permanent delete, rename (with case-only rename handling), create folder/text file, and symlink/junction loop protection.
  - Atomic JSON settings persistence with validation and corrupt-file fallback (`.bak`).
- **Phase 2 — Productivity**
  - Multi-tab browsing with independent history, close/reopen closed tab (`Ctrl+Shift+T`), and optional session restore.
  - Pinned Quick Access bookmarks (add, rename label, reorder via drag/menu, remove, broken bookmark indicator) and recent folders history with Clear History.
  - Local offline Search service with incremental results, extension/type/size/date/hidden filters, optional plain-text content search, cancellation, skipped-folder reporting, and saved searches.
  - Properties window for files, folders (cancellable background recursive size), and drives (storage capacity bar).
  - Explorer-compatible clipboard (`FileDropList` + `Preferred DropEffect`) and drag-and-drop (copy vs move with Shift).
  - Full keyboard shortcut routing guarded against text inputs.
  - Light, Dark, and Follow Windows themes with 6 accent presets and Windows DWM dark title bar integration.
  - Bounded in-memory Undo/Redo service for reversible operations.
- **Phase 3 — Advanced Tools**
  - Batch Rename with prefix, suffix, find/replace, sequential numbering, live collision preview, two-phase swap-safe apply, and Undo.
  - Offline ZIP creation and extraction with strict Zip Slip / path-traversal protection and conflict resolution.
  - Duplicate File Finder (exact size grouping + bounded-concurrency SHA-256 hashing; never auto-deletes).
  - Folder Size Analyser (background, cancellable, permission-aware tree view).
  - Safe Preview pane (plain text up to 2 MB with binary detection, images up to 25 MB, metadata-only media/PDF summaries).
  - Optional Dual-Pane mode with Copy/Move to Other Pane actions.
- **Phase 4 — Release & Documentation**
  - 47 automated xUnit tests (all passing) including 5,000-file folder listing and 100 MB streaming copy memory profiling.
  - Static offline/privacy audit verifying zero network/telemetry APIs.
  - Self-contained `win-x64` release build, portable ZIP archive, and offline NSIS installer (`N14L18-1.0.0-win-x64-Setup.exe`).
  - Bundled offline Help window, About window, README, and honest TEST_REPORT.md.

### Known Limitations
- **7z / RAR / TAR extraction**: Intentionally not included because offline third-party libraries were not bundled. Only `.zip` is supported natively.
- **PDF & media inline rendering**: PDF rendering and embedded audio/video playback are intentionally omitted to keep N14L18 lightweight and safe; metadata and an "Open with default app" button are shown instead.
- **Authenticode code signing**: Local release binaries and installer are unsigned.
- **Linux cross-build testing**: Automated tests, compilation, self-contained `win-x64` publish, PE GUI header inspection, and NSIS packaging were executed on Linux (Ubuntu 24.04). Live interactive WPF GUI rendering, Windows Shell Recycle Bin UI restoration, drag-and-drop with File Explorer, DPI scaling (100–200%), and Windows Defender/SmartScreen checks require execution on Windows 10/11 hardware.
