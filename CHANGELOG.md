# Changelog

## 1.0.0 (2026-12-21)
- Manual / hotkey / tray clean with six selectable actions and before/after statistics
- Threshold and scheduled auto-clean with cooldown; resume-from-sleep reset
- Tray icon with live usage, exclusion list, JSON settings with import/export
- Import rejects JSON files that are not WinMemCleaner settings; export shows a success message
- Minimizing keeps the window on the taskbar; closing (X) always hides to the tray and the app exits from the tray menu (the "minimize to tray" option was removed)
- Main window "ⓘ 項目說明" button opens a dialog explaining what each clean action touches and its impact, plus what the Light / Standard / Deep presets include
- Startup via scheduled task (elevated, no UAC prompt), reconciled on launch
- Startup task XML is staged in a fresh admin-only directory under %SystemRoot%\Temp (random name, removed after import) instead of the user %TEMP%, so a non-elevated process cannot swap it before import
- All P/Invokes resolve from System32 only (DefaultDllImportSearchPaths)
- Inno Setup installer (`installer/WinMemCleaner.iss`): defaults to Program Files, warns and asks for confirmation when another folder is chosen, warns when the .NET 10 Desktop Runtime is missing, launches the elevated app after install through ShellExecute (UAC prompt) instead of failing with error 740, stops the app and removes the startup task on uninstall
- README is bilingual: `README.md` (English, default) and `README.zh-TW.md` (繁體中文) with a language switcher on top; the logo is centered above the title so the heading rule no longer cuts through it
- README (both languages) now explains step by step how to verify downloads against the SHA256SUMS file
