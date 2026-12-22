# Clinic Launcher (`Clinic-Launcher.exe`, ~68 KB)

Small WinForms window with a progress bar that keeps `Clinic-App.exe` up to date.

- **Repo:** https://github.com/hanyemil/dr-matthew-clinic (public)
- **Release source:** the `releases` branch, written by `release-tool\Clinic-Release.exe` and pushed
  over SSH. Files: `latest.json`, `Clinic-App.exe`, `CHANGELOG.md`.
- **Manifest:** `https://raw.githubusercontent.com/hanyemil/dr-matthew-clinic/refs/heads/releases/latest.json`
  ```json
  { "version": "1.0.2", "tag": "v1.0.2", "file": "Clinic-App.exe",
    "sha256": "…", "size": 30969856, "date": "2026-12-22",
    "notes": ["point 1", "point 2"] }
  ```
- **EXE download URL:** tag-pinned `https://raw.githubusercontent.com/hanyemil/dr-matthew-clinic/v<version>/Clinic-App.exe`
  (a new path for every release, so the raw CDN can never serve the previous version's EXE).
- **Where the app is stored:** `%APPDATA%\com.btech.clinic\Clinic-App.exe` (with its data:
  `clinic.sqlite3`, `tunnel\`, `whatsapp\`, `app-version.txt`). The launcher itself can sit
  anywhere — e.g. on the Desktop or in the project's `desktop\` folder.
- **Temporary download:** `%APPDATA%\com.btech.clinic\Clinic-App.exe.download` (renamed when done).
- **Installed version:** `%APPDATA%\com.btech.clinic\app-version.txt`.
- **Pending What's-new:** `%APPDATA%\com.btech.clinic\update-notes.json` (written after an update;
  the app shows the points once on its first run and deletes the file).

## Flow

1. If `Clinic-App.exe` is already running → restores its window to the front and exits.
2. Reads `releases/latest.json` from `raw.githubusercontent.com` with a cache-busting query
   (no GitHub API, no token, no rate limit).
3. If `version` is newer than the installed version, or `Clinic-App.exe` is missing →
   downloads `v<version>/Clinic-App.exe` with a percentage progress bar, verifies the `sha256`
   from the manifest, replaces `%APPDATA%\com.btech.clinic\Clinic-App.exe`, saves the version,
   writes `update-notes.json` with the points, then starts the app.
4. Up to date → starts `Clinic-App.exe` immediately.
5. Offline / manifest or download fails / hash mismatch → starts the current `Clinic-App.exe` if
   present; otherwise shows the error and a **Try again** button. Errors go to
   `%APPDATA%\com.btech.clinic\launcher.log`.
6. First run after upgrading from the old layout: a `Clinic-App.exe` sitting next to the launcher
   is moved into `%APPDATA%\com.btech.clinic\` instead of downloading it again.

The launcher has no embedded secrets; the repository is public.

## Files

- `ClinicLauncher.cs` — C# 5 / WinForms (`.NET Framework 4.x`, built into Windows 10/11)
- `build.ps1` — compiles with `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`
- `app.ico` — icon generated from `docs\assets\logo.png`
- `Clinic-Launcher.exe` — output (also copied to `desktop\Clinic-Launcher.exe`)

Build: `powershell -NoProfile -ExecutionPolicy Bypass -File launcher\build.ps1`

## Publishing an update

Use `release-tool\Clinic-Release.exe` (see `release-tool\README.md`): enter the new version and the
"What's new" points, press **Publish release** — it pushes the `releases` branch over SSH. No
manual GitHub steps.
