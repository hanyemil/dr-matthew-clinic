# Dr. Matthew Clinic — desktop app releases & tools

Windows desktop app for Dr. Matthew Clinic (patients, appointments, queue, ledger, prescriptions,
WhatsApp, phone access) in a single `Clinic-App.exe`, a small `Clinic-Launcher.exe` that keeps it
updated, and `Clinic-Release.exe` for publishing new versions over SSH.

## Download (clinic PC)

You only need the launcher: grab `Clinic-Launcher.exe` from the `launcher/` folder of this repo
(or from the old Releases page) and run it. It downloads the latest `Clinic-App.exe` into
`%APPDATA%\com.btech.clinic\`, shows a progress bar, then starts it. Put the launcher wherever you
like (Desktop, `C:\Clinic\`, …).

## Where things are stored

`%APPDATA%\com.btech.clinic\` (= `C:\Users\<user>\AppData\Roaming\com.btech.clinic\`):

| Item | Notes |
|---|---|
| `Clinic-App.exe` | The app — downloaded/updated here by the launcher (`Clinic-App.exe.download` while downloading) |
| `app-version.txt` | Installed version, written by the launcher |
| `update-notes.json` | Pending "What's new" points written by the launcher; shown once by the app on its first run, then deleted |
| `launcher.log` | Only created if the launcher hits an error |
| `clinic.sqlite3` | Database (created empty on a new PC; restore a backup to load existing data) |
| `tunnel\cloudflared.exe` | Extracted from the EXE (phone access via Cloudflare Quick Tunnel) |
| `whatsapp\wa-bundle.cjs` + `whatsapp\auth\` | WhatsApp service bundle + linked session (runs with the PC's Node 22.13+/24; if Node is not installed the EXE downloads the official `node.exe` once into `whatsapp\node.exe`) |

## How updates work

1. The developer runs `release-tool\Clinic-Release.exe`, types the new version and the
   **What's new** points (one per line) and presses **Publish release**.
2. The tool builds a fresh single-commit `releases` branch (`Clinic-App.exe`, `latest.json`,
   `CHANGELOG.md`) and force-pushes it to this repo **over SSH** (no token needed).
3. `Clinic-Launcher.exe` on each clinic PC reads
   `https://raw.githubusercontent.com/hanyemil/dr-matthew-clinic/releases/latest.json`
   (no GitHub API, no token, no rate limit). If `version` is newer than
   `%APPDATA%\com.btech.clinic\app-version.txt` (or `Clinic-App.exe` is missing) it downloads
   `v<version>/Clinic-App.exe` (tag-pinned), checks the `sha256`, replaces the EXE, saves the version, writes
   `update-notes.json`, and starts the app.
4. On its first run after the update the app shows **«ما الجديد في الإصدار X»** with the points
   as a bullet list, then removes the pending file. (A headless `--server` start leaves the notes
   for the next normal GUI start.)
5. Offline / GitHub unreachable → the launcher starts the current `Clinic-App.exe`; if there is
   none it shows the error with a **Try again** button (errors go to `launcher.log`).
6. If the app is already running, the launcher just brings its window to the front.

## Repository layout

| Path | What |
|---|---|
| `launcher/` | `ClinicLauncher.cs`, `build.ps1`, `Clinic-Launcher.exe` — updater/launcher (C# WinForms, .NET Framework 4.x) |
| `release-tool/` | `ReleasePublisher.cs`, `build.ps1`, `Clinic-Release.exe` — version + notes + SSH upload tool |
| `releases` branch + `vX.Y.Z` tags | `latest.json`, `Clinic-App.exe`, `CHANGELOG.md` — written only by `Clinic-Release.exe` |

`main` holds the tools' source; `releases` holds the published app (always one fresh commit, so the
repo stays ~30 MB).

## Building the tools

Both are compiled with the built-in .NET Framework compiler — no Visual Studio or SDK:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File launcher\build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File release-tool\build.ps1
```

Publishing requires `git` with SSH access to GitHub (`ssh -T git@github.com` → `Hi hanyemil!`).

## Release tool CLI (automation)

```powershell
release-tool\Clinic-Release.exe --publish --version 1.0.2 --exe path\to\Clinic-App.exe --notes-file notes.txt
```
