# Clinic Launcher (`Clinic-Launcher.exe`, ~66 KB)

Small WinForms window with a progress bar that keeps `Clinic-App.exe` up to date from GitHub:

- **Repo / releases:** https://github.com/hanyemil/dr-matthew-clinic (public)
- **Asset it downloads:** `Clinic-App.exe` from the latest release
- **Where it is stored:** `%APPDATA%\com.btech.clinic\Clinic-App.exe` (with its data: `clinic.sqlite3`,
  `tunnel\`, `whatsapp\`, `app-version.txt`). The launcher itself can sit anywhere — e.g. on the
  Desktop — it always downloads/replaces the EXE inside `%APPDATA%\com.btech.clinic\`.
- **Temporary download:** `%APPDATA%\com.btech.clinic\Clinic-App.exe.download`, renamed to
  `Clinic-App.exe` when complete.
- **Installed version:** `%APPDATA%\com.btech.clinic\app-version.txt` (written after each update)

## Flow

1. If `Clinic-App.exe` is already running → restores its window to the front and exits.
2. `HEAD https://github.com/hanyemil/dr-matthew-clinic/releases/latest` (no GitHub API, no token,
   no rate limit) → `Location: .../releases/tag/vX.Y.Z` gives the newest version.
3. If `vX.Y.Z` is newer than the installed version, or `%APPDATA%\com.btech.clinic\Clinic-App.exe`
   is missing → downloads `.../releases/latest/download/Clinic-App.exe` to
   `%APPDATA%\com.btech.clinic\Clinic-App.exe.download` with a percentage progress bar, replaces
   `Clinic-App.exe` there, saves the version, then starts it.
   (First run after upgrading from the old layout: a `Clinic-App.exe` sitting next to the launcher
   is moved into `%APPDATA%\com.btech.clinic\` instead of downloading it again.)
4. Up to date → starts `Clinic-App.exe` immediately.
5. Offline / GitHub unreachable / download fails → starts the current `Clinic-App.exe` if present;
   otherwise shows the error and a **Try again** button. Errors go to
   `%APPDATA%\com.btech.clinic\launcher.log`.

The launcher has no embedded secrets; the repository is public.

## Files

- `ClinicLauncher.cs` — C# 5 / WinForms (`.NET Framework 4.x`, built into Windows 10/11)
- `build.ps1` — compiles with `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`
- `app.ico` — icon generated from `docs\assets\logo.png`
- `Clinic-Launcher.exe` — output; copy it to `desktop\Clinic-Launcher.exe` (the launcher can be placed
  anywhere on the clinic PC, e.g. on the Desktop; the app itself lives in `%APPDATA%\com.btech.clinic\`)

Build: `powershell -NoProfile -ExecutionPolicy Bypass -File launcher\build.ps1`

## Publishing an update

1. Rebuild `desktop\Clinic-App.exe` (new version), e.g. bump `version` in
   `desktop\src-tauri\tauri.conf.json` / `Cargo.toml` if you want it to match the tag.
2. On GitHub: Releases → Draft a new release → new tag like `v1.0.1` → attach `Clinic-App.exe`
   (file name must be exactly `Clinic-App.exe`) → Publish.
3. Every clinic PC's launcher downloads the new EXE on its next start.

To replace the launcher itself on a release, attach the new `Clinic-Launcher.exe` too.
