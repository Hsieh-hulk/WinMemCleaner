# Changelog

## 1.0.0 (unreleased)
- Manual / hotkey / tray clean with six selectable actions and before/after statistics
- Threshold and scheduled auto-clean with cooldown; resume-from-sleep reset
- Tray icon with live usage, exclusion list, JSON settings with import/export
- Import rejects JSON files that are not WinMemCleaner settings; export shows a success message
- Minimizing keeps the window on the taskbar; closing (X) always hides to the tray and the app exits from the tray menu (the "minimize to tray" option was removed)
- Main window "ⓘ 項目說明" button opens a dialog explaining what each clean action touches and its impact, plus what the Light / Standard / Deep presets include
- Startup via scheduled task (elevated, no UAC prompt), reconciled on launch
- Startup task XML is staged in an admin-only directory under %ProgramData% (random name, removed after import) instead of %TEMP%
- Inno Setup installer (`installer/WinMemCleaner.iss`): defaults to Program Files, warns and asks for confirmation when another folder is chosen, removes the startup task on uninstall
