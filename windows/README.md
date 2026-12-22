# N14L18

**N14L18** is a lightweight, fast, offline-first native Windows desktop file manager built with C#, **.NET 10 LTS**, and **WPF**.

It operates completely offline with zero accounts, zero cloud services, zero telemetry, zero ads, and zero runtime network dependencies.

---

## Key Features

### Navigation & Workspace
- **Multiple Tabs** (`Ctrl+T`, `Ctrl+W`, `Ctrl+Shift+T` to reopen closed tab, `Ctrl+Tab` / `Ctrl+Shift+Tab`) with independent navigation history, view mode, and sorting.
- **Optional Dual-Pane Mode** for side-by-side browsing and direct copy/move between panes.
- **Editable Address Bar & Breadcrumbs** (`Ctrl+L` / `Alt+D`) supporting absolute paths, drive letters, and UNC network paths (`\\server\share`).
- **Left Sidebar** with Quick Access known folders, collapsible sections, pinned user **Bookmarks** (add, rename label, drag-and-drop reorder, broken-link detection, remove), and **Drives** with free-space bars.
- **Home** and **This PC** overview pages, plus optional recent folders history with Clear History.

### File Browsing & Display
- Five view modes: **Details** (`Ctrl+1`), **Compact List** (`Ctrl+2`), **Small Icons**, **Medium Icons** (`Ctrl+3`), and **Large Icons**.
- Folder-first sorting by default; sortable by Name, Type, Size, and Date Modified (ascending/descending).
- Virtualized Details list and lazy disk-cached image thumbnails so folders with thousands of items stay responsive.
- Configurable hidden files, system files, and file extensions display.
- Designed empty, loading, and error/inaccessible states.

### Safe File Operations
- Background **Copy** and **Move** using a **1 MB streaming buffer** (never loads entire large files into RAM).
- Same-volume atomic moves and safe copy-verify-then-delete cross-volume moves.
- **Conflict Resolution Dialog**: Replace, Skip, Keep Both (unique name generation), Cancel, and "Apply to all". Never silently overwrites.
- **Recycle Bin Deletion** (`Delete`) via Windows Shell (`SHFileOperationW`), plus separate confirmed **Permanent Delete** (`Shift+Delete`).
- **Bounded In-Memory Undo/Redo** (`Ctrl+Z` / `Ctrl+Y`) for safe reversible operations (rename, move, batch rename, recycle bin delete).
- Live **Operations Queue** with current filename, byte/item progress, elapsed time, Cancel, and partial-failure summaries.
- **Explorer-Compatible Clipboard & Drag-and-Drop** (`FileDropList` + `Preferred DropEffect`).
- **Symlink/Junction Protection**: skips reparse points during recursive operations/searches by default to prevent infinite loops.

### Local Offline Search
- Scoped strictly to the active folder and its subfolders (no full-drive crawl or always-on background indexer).
- Filters: filename, extension, Files/Folders only, min/max size (KB), modified date range, hidden files, and optional plain-text content search.
- Incremental results, cancellation (`Esc`), skipped-folder reporting, and local **Saved Searches**.

### Advanced Tools & Windows Integration
- **Batch Rename**: prefix, suffix, find/replace, sequential numbering (`{name}_{num}`), live collision & invalid-name preview, safe two-phase apply (supports circular swap renames), and Undo.
- **ZIP Archives**: create and extract `.zip` files with strict **Zip Slip / path-traversal protection**, conflict prompts, and progress reporting. *(7z/RAR are not bundled in this offline build.)*
- **Duplicate File Finder**: size grouping + bounded-concurrency **SHA-256** confirmation inside a user-selected folder; never auto-deletes (default action moves selected copies to Recycle Bin).
- **Folder Size Analyser**: on-demand, cancellable, permission-aware recursive breakdown with click-through navigation.
- **Safe Preview Pane**: inline plain-text preview (capped at 2 MB with binary detection), image preview (up to 25 MB), and metadata-only summaries for audio/video/PDF (never executes scripts, installers, or active content).
- **Properties Window**: exact byte sizes, timestamps, Read-only/Hidden attribute editing, cancellable background folder size calculation, and drive capacity bars.
- **Windows Integration**: `WM_DEVICECHANGE` USB/drive refresh, open with default app, Show in Windows File Explorer, Open Command Prompt / PowerShell here (explicit user action only), and Light/Dark/Follow Windows theme with 6 restrained accent presets.

---

## System Requirements

- **Runtime (Published Build)**: Windows 11 (64-bit) or Windows 10 22H2 (64-bit). No separate .NET runtime installation is required.
- **Building from Source**: .NET 10.0 SDK (Windows 10/11 recommended for interactive UI testing; Linux cross-build is supported via `EnableWindowsTargeting=true`).

---

## Solution Structure

```
N14L18/
  N14L18.sln
  Directory.Build.props
  src/
    N14L18.Core/         # Models, interfaces, validation, MVVM primitives, ViewModels (net10.0)
    N14L18.Services/     # Filesystem, copy/move, search, ZIP, duplicate, size, rename, preview, settings, logs (net10.0)
    N14L18.Windows/      # Win32 Shell Recycle Bin, clipboard, known folders, thumbnails, theme detection (net10.0-windows)
    N14L18.App/          # WPF desktop UI, themes, locally bundled vector icons, dialogs (net10.0-windows)
  tests/
    N14L18.Tests/        # xUnit automated tests & performance benchmarks (net10.0)
  assets/
    icons/               # n14l18.svg & multi-size N14L18.ico
  installer/
    N14L18.nsi           # Offline NSIS Modern UI 2 installer script
  docs/
    TEST_REPORT.md       # Honest automated test results, benchmarks, & 52-item checklist
  artifacts/             # Build outputs (publish, portable zip, installer exe)
```

---

## Build, Test, & Package Commands

```bash
# Restore & build full solution (Release)
dotnet restore N14L18.sln
dotnet build N14L18.sln -c Release

# Run automated unit, service, ViewModel, and performance tests
dotnet test tests/N14L18.Tests/N14L18.Tests.csproj -c Release

# Publish self-contained Windows x64 release build
dotnet publish src/N14L18.App/N14L18.App.csproj -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=false -o artifacts/publish/win-x64

# Package portable ZIP (from artifacts/publish/win-x64)
cd artifacts/publish/win-x64 && zip -r ../../portable/N14L18-1.0.0-win-x64-portable.zip .

# Build offline NSIS installer (requires NSIS / makensis)
makensis installer/N14L18.nsi
```

### Output Locations
- **Self-contained build**: `artifacts/publish/win-x64/N14L18.exe` (and bundled .NET 10 runtime DLLs)
- **Portable archive**: `artifacts/portable/N14L18-1.0.0-win-x64-portable.zip`
- **Windows installer**: `artifacts/installer/N14L18-1.0.0-win-x64-Setup.exe`
- **Automated test results**: `tests/N14L18.Tests/TestResults/test_results.trx`

---

## Install & Uninstall

- **Installer (`N14L18-1.0.0-win-x64-Setup.exe`)**:
  - Installs per-user into `%LOCALAPPDATA%\Programs\N14L18\` (no administrator prompt required).
  - Creates Start Menu shortcuts and an optional Desktop shortcut.
  - Does **not** register file associations, replace Windows File Explorer, install background services, or add startup tasks.
  - Uninstall via **Settings → Apps → Installed apps → N14L18 File Manager** or `%LOCALAPPDATA%\Programs\N14L18\Uninstall.exe`. User settings under `%LOCALAPPDATA%\N14L18\` are **preserved by default** unless you explicitly choose to remove them during uninstall.
- **Portable (`N14L18-1.0.0-win-x64-portable.zip`)**:
  - Extract to any folder and run `N14L18.exe`.

---

## Local Data & Settings Locations

All app state stays locally under `%LOCALAPPDATA%\N14L18\`:
- `settings.json` — Preferences, theme, accent, window geometry, and last open tabs (corrupted files are backed up to `.bak` and safely reset to defaults).
- `bookmarks.json` — Pinned Quick Access bookmarks.
- `recent.json` — Optional recent folders list.
- `saved_searches.json` — Saved local search filters.
- `ThumbCache\` — Cached PNG thumbnails (clearable from **Settings → Thumbnails & Privacy**).
- `Logs\` — Rotating local diagnostic logs (capped at 10 MB total / 2 MB per file; never logs file contents; clearable from Settings or About).

---

## Keyboard Shortcuts

| Shortcut | Action |
|---|---|
| `Alt+Left` / `Alt+Right` | Back / Forward |
| `Alt+Up` | Parent folder |
| `Ctrl+L` or `Alt+D` | Focus editable address bar |
| `F5` | Refresh |
| `Ctrl+T` / `Ctrl+W` | New tab / Close current tab |
| `Ctrl+Shift+T` | Reopen last closed tab |
| `Ctrl+Tab` / `Ctrl+Shift+Tab` | Next / Previous tab |
| `Ctrl+C` / `Ctrl+X` / `Ctrl+V` | Copy / Cut / Paste |
| `Ctrl+Z` / `Ctrl+Y` | Undo / Redo (safe reversible actions) |
| `Ctrl+A` | Select all |
| `F2` | Rename selected item |
| `Delete` / `Shift+Delete` | Move to Recycle Bin / Permanent delete confirmation |
| `Ctrl+Shift+N` | New folder |
| `Ctrl+Shift+C` | Copy full path(s) |
| `Alt+Enter` | Properties |
| `Ctrl+F` | Focus search bar |
| `Ctrl+1` / `Ctrl+2` / `Ctrl+3` | Details / Compact list / Medium icons view |
| `Esc` | Cancel search / exit inline rename / exit address bar |

---

## Troubleshooting

- **Windows SmartScreen warning on unsigned builds**: Because this local build is not signed with a paid Authenticode certificate, Windows SmartScreen may display an "Unknown publisher" notice. Run `dotnet publish` yourself from source or click *More info → Run anyway* only if you trust the build origin.
- **Corrupted settings**: Delete `%LOCALAPPDATA%\N14L18\settings.json` (or N14L18 will automatically fall back to defaults and copy the bad file to `settings.json.bak`).
- **Missing/disconnected drive or UNC path**: N14L18 shows an unavailable state with **Retry** and **Go Home** rather than crashing. Broken bookmarks display a warning state and can be removed from their right-click menu.
- **Linux cross-build note**: `N14L18.App` builds and publishes cleanly to a `win-x64` GUI executable on Linux using `.NET 10` + `EnableWindowsTargeting=true`, while live WPF window rendering and Shell COM Recycle Bin behavior must be validated on Windows 10/11. See [docs/TEST_REPORT.md](docs/TEST_REPORT.md) for full details.
