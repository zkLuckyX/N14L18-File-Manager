# N14L18 — File Manager (`1.0.0`)

Lightweight, fast, **100% offline** File Manager for **Windows 10/11 (x64)** and **Android (8.0–15)**.
Zero accounts, zero cloud sync, zero ads, zero telemetry, zero runtime network access.

---

## Direct Downloads (v1.0.0)

| Platform | File | Size | Direct Download |
|---|---|---|---|
| **Windows 11 / 10 (64-bit) Installer** | `N14L18-1.0.0-win-x64-Setup.exe` | 43 MB | [Download `.exe` Installer](https://github.com/zkLuckyX/N14L18-File-Manager/raw/main/downloads/N14L18-1.0.0-win-x64-Setup.exe) |
| **Windows 11 / 10 (64-bit) Portable** | `N14L18-1.0.0-win-x64-portable.zip` | 61 MB | [Download Portable `.zip`](https://github.com/zkLuckyX/N14L18-File-Manager/raw/main/downloads/N14L18-1.0.0-win-x64-portable.zip) |
| **Android 8.0–15 APK** | `N14L18-1.0.0.apk` | 1.9 MB | [Download Android `.apk`](https://github.com/zkLuckyX/N14L18-File-Manager/raw/main/downloads/N14L18-1.0.0.apk) |
| **Checksums** | `SHA256SUMS.txt` | — | [View SHA-256 Checksums](https://github.com/zkLuckyX/N14L18-File-Manager/raw/main/downloads/SHA256SUMS.txt) |

---

## Repository Contents
- `downloads/` — Ready-to-install Windows `.exe` installer, portable `.zip`, signed Android `.apk`, and SHA-256 checksums.
- `windows/` — Full **.NET 10 LTS / WPF** source code (`N14L18.sln`, 47/47 automated tests passing, docs, NSIS installer script).
- `android/` — Full **Kotlin / Material 3** Android source code (8/8 JUnit tests passing, zero `INTERNET` permission).

> **Note:** Both builds were compiled and automatically tested on Linux (Ubuntu 24.04). Live interactive GUI checks on physical Windows 10/11 and Android devices are pending — see `windows/docs/TEST_REPORT.md` for full honest details.
>
> **Security note:** The Android release signing keystore is intentionally excluded from this repository. The Windows binaries are unsigned local builds (SmartScreen may show "Unknown publisher" until you sign them with your own certificate).
