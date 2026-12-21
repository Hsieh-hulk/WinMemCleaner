<p align="center">
  <img src="assets/icon-1024.png" alt="WinMemCleaner logo" width="128">
</p>

<h1 align="center">WinMemCleaner</h1>

<p align="center">
  <strong>English</strong> |
  <a href="README.zh-TW.md">繁體中文</a>
</p>

A lightweight Windows memory cleaner and monitor (C# / .NET 10 / WinForms).

## Features
- Manual clean: main window button, tray menu, global hotkey
- Auto clean: usage threshold (sustained for N seconds) and scheduled, with a cooldown
- Dynamic tray icon showing memory usage, with tooltip
- Exclusion list (protects `System`, `Registry`, `dwm.exe`, `explorer.exe` by default); settings can be exported/imported

## Requirements
- Windows 11 x64 (verified). Windows 10 should work in theory but is **untested**
- .NET 10 Desktop Runtime (or use the self-contained build)
- Administrator rights (required to purge the standby list / system caches)

## Installation
Use the installer `WinMemCleaner-Setup-<version>.exe` (download from GitHub Releases):
- Installs to `C:\Program Files\WinMemCleaner` by default. The app runs as administrator and starts at logon, so it **must be installed in a location only administrators can write to**; if someone else can replace the exe, they gain administrator rights.
- If you choose another folder, the installer asks you to confirm it is admin-writable only; folders under your user profile (Downloads, Desktop, etc.) trigger a strong warning.
- Uninstalling also removes the startup scheduled task and asks whether to delete settings and logs.

The portable zip is for advanced users: extract it to an admin-only location such as `C:\Program Files`. Do **not** enable start-at-logon while it sits in Downloads or on the Desktop.

### Verify your download (optional, recommended)
Besides the installer, the release page includes a `WinMemCleaner-<version>-win-x64.SHA256SUMS.txt` file. It lists the "SHA-256 hash" of each file (think of it as the file's fingerprint). You compute the fingerprint of what you downloaded and compare it with the list; if they match exactly, the file is intact and was not swapped along the way.

1. Download the installer (e.g. `WinMemCleaner-Setup-1.0.0.exe`) and the `.SHA256SUMS.txt` file into the same folder (e.g. Downloads).
2. Right-click an empty spot in that folder and choose "Open in Terminal" (or "Open PowerShell window here").
3. Paste the command below and press Enter (replace the file name with the one you actually downloaded):
   ```powershell
   Get-FileHash .\WinMemCleaner-Setup-1.0.0.exe -Algorithm SHA256
   ```
4. A string of letters and digits is shown in the `Hash` column. Open `.SHA256SUMS.txt` in Notepad and find the line with the same file name; it starts with a similar string.
5. If the two strings are identical (case doesn't matter), the file is fine and you can install it. If even one character differs, **do not run it**: delete it and download again, and report it on GitHub if it still differs.

Each line in `.SHA256SUMS.txt` has the format `hash  file-name`. The zip works the same way: just use the zip's file name in the command.

## Build and test
```powershell
dotnet build WinMemCleaner.sln
dotnet test
powershell -ExecutionPolicy Bypass -File scripts\verify.ps1
```

## Notes
- Trimming working sets means pages must be reloaded from disk later, which can cause brief slowdowns; the default profile is the lightweight one.
- 1.0.0 is not code-signed, so SmartScreen or antivirus software may warn (the app elevates and calls internal system APIs).
- See `docs/RELEASE-CHECKLIST.md` for the release verification checklist.

## License
Code is MIT-licensed; see `LICENSE`.

The app icon is from Flaticon (by [Magnific](https://www.magnific.com)). It requires attribution under the Flaticon License and is **not** covered by the MIT license; see `THIRD-PARTY-NOTICES.md`.

Icons made by [Magnific](https://www.magnific.com) from [www.flaticon.com](https://www.flaticon.com/).
