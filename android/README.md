# N14L18 — Android File Manager (`1.0.0`)

A lightweight, fast, **100% offline** native Android file manager built with Kotlin, AndroidX, and Material 3.

- **Zero `INTERNET` permission** in `AndroidManifest.xml` — physically incapable of network calls or telemetry.
- **No accounts, no ads, no cloud sync, no analytics.**
- **Min SDK:** Android 8.0 (`API 26`) • **Target SDK:** Android 15 (`API 35`)

## Features
- **Multi-Tab Browsing**: Independent navigation tabs (`+` to open, close chip, Back/Forward history, Up folder, clickable breadcrumbs, tap-to-edit path).
- **Home Dashboard**: Internal Storage usage bar, Quick Access folders (Downloads, Documents, Pictures, DCIM, Music, Movies), pinned Bookmarks (rename/remove/unavailable indicator), and Recent Folders.
- **List & Grid Views**: Virtualized `RecyclerView` with lazy disk-cached image thumbnails, hidden files toggle, extension toggle, folder-first sorting (Name, Type, Size, Date).
- **Safe File Operations**: 1 MB streaming copy, copy-verify-delete cross-storage move, conflict dialog (`Replace`, `Keep Both`, `Skip`, `Cancel`, Apply to all), symlink loop guard, cancellation, and partial-error summaries.
- **N14L18 Trash & Undo**: Normal delete moves items into recoverable local Trash (with Restore, Delete, and Empty Trash). Bounded in-memory Undo supports rename, move, batch rename, and trash deletion.
- **Batch Rename**: Prefix, suffix, find/replace, sequential numbering, live collision/error preview, and two-phase circular-swap apply.
- **Offline ZIP Archives**: Create, inspect, and extract `.zip` files with strict **Zip Slip / path-traversal protection** and conflict prompts. *(7z/RAR are not bundled.)*
- **Local Scoped Search**: Filename, extension, Files Only, hidden files, optional plain-text content search (binary files skipped), and cancel support.
- **Duplicate File Finder**: Exact size grouping + **SHA-256** verification inside the active folder; never auto-deletes.
- **Folder Size Analyser**: On-demand, cancellable breakdown sorted largest-first with percent bars.
- **Safe Built-in Preview**: Read-only plain text (≤ 2 MB, binary check), downsampled images, and metadata summaries for audio/video/PDF (never executes active content). Open/Share via `FileProvider`.
- **Settings, Help, & About**: System/Light/Dark theme, 6 accent presets, safety confirmations, cache/history/log clearing, and bundled offline Help.

## Build & Test Commands
```bash
gradle testDebugUnitTest assembleRelease --no-daemon
```
Output APK: `artifacts/N14L18-1.0.0.apk`

## Installation
1. Copy `N14L18-1.0.0.apk` to your Android phone (USB, Quick Share, etc.).
2. Tap the APK and allow "Install unknown apps" if prompted.
3. Open **N14L18** and grant **All files access** when prompted so you can manage local folders offline.

> **Signing note:** The release APK is signed with a locally generated self-signed RSA-2048 keystore (`keystore/n14l18-release.jks`, V1/V2/V3 signing) for direct sideloading. Replace it with your own keystore for Play Store distribution.
