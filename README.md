# Dr. Matthew Clinic — desktop app releases

Windows desktop app for Dr. Matthew Clinic (patients, appointments, queue, ledger, prescriptions,
WhatsApp, phone access) in a single `Clinic-App.exe` plus a small `Clinic-Launcher.exe` that keeps
it updated from this repository's **Releases**.

## Download

Open the [latest release](../../releases/latest) and download:

| File | What it is |
|---|---|
| `Clinic-Launcher.exe` | Small launcher (~66 KB). Put it anywhere you like (e.g. on the Desktop). |
| `Clinic-App.exe` | The clinic app (~29.5 MB). The launcher downloads/replaces this file automatically. |

On a new PC you only need `Clinic-Launcher.exe`: run it and it downloads the latest
`Clinic-App.exe` into `%APPDATA%\com.btech.clinic\`, shows a progress bar, then starts it.
No installer, no .NET download, no Node, no tunnel folder needed (Windows 10/11).

## Where things are stored

`%APPDATA%\com.btech.clinic\` (= `C:\Users\<user>\AppData\Roaming\com.btech.clinic\`):

| Item | Notes |
|---|---|
| `Clinic-App.exe` | The app — downloaded/updated here by the launcher (temporary name `Clinic-App.exe.download`) |
| `app-version.txt` | Installed version, written by the launcher |
| `launcher.log` | Only created if the launcher hits an error |
| `clinic.sqlite3` | Database (created empty on a new PC; restore a backup to load existing data) |
| `tunnel\cloudflared.exe` | Extracted from the EXE (phone access via Cloudflare Quick Tunnel) |
| `whatsapp\wa-bundle.cjs` + `whatsapp\auth\` | WhatsApp service bundle + linked session (runs with the PC's Node 22.13+/24; if Node is not installed the EXE downloads the official `node.exe` once into `whatsapp\node.exe`) |

## How the launcher works

1. If `Clinic-App.exe` is already running, it brings that window to the front and exits.
2. Reads `%APPDATA%\com.btech.clinic\app-version.txt` (installed version).
3. Asks GitHub for the latest release here via the plain
   `https://github.com/hanyemil/dr-matthew-clinic/releases/latest` redirect (no API, no token, no
   rate limit).
4. If the release tag is newer (or `%APPDATA%\com.btech.clinic\Clinic-App.exe` is missing) it
   downloads the asset `Clinic-App.exe` from `releases/latest/download/Clinic-App.exe` into
   `%APPDATA%\com.btech.clinic\Clinic-App.exe.download` with a progress bar, replaces
   `Clinic-App.exe`, saves the new version and starts it. (A `Clinic-App.exe` still sitting next to
   the launcher from the old layout is moved into `%APPDATA%\com.btech.clinic\` first.)
5. Offline (or if GitHub is unreachable) it just starts the current `Clinic-App.exe`.
6. If anything fails and no local app exists, it shows the error with a **Try again** button.
   Errors are logged to `%APPDATA%\com.btech.clinic\launcher.log`.

The launcher contains no tokens or secrets — this repository is public and read anonymously.

## Publishing an update

1. Bump the version and rebuild `Clinic-App.exe` (see the clinic project's `desktop\README.md`).
2. On GitHub: **Releases → Draft a new release**, choose a new tag (e.g. `v1.0.1`), attach
   `Clinic-App.exe` as an asset (the file name must be exactly `Clinic-App.exe`), publish.
3. Launchers on clinic PCs see the newer tag on their next start, download the new EXE into
   `%APPDATA%\com.btech.clinic\` and run it.

The version comparison is numeric on the tag (e.g. `v1.0.10` > `v1.0.9`); the installed version is
kept in `%APPDATA%\com.btech.clinic\app-version.txt`.

## Launcher source

`launcher/ClinicLauncher.cs` (C# 5 / WinForms, .NET Framework 4.x) and `launcher/build.ps1`:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File launcher\build.ps1
```

Compiled with the built-in `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe` — no Visual
Studio or SDK needed. Repository/asset names are constants at the top of `LauncherForm`.
