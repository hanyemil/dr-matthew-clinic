# Clinic Release Publisher (`Clinic-Release.exe`, ~70 KB)

Small WinForms app for the developer to publish a new version of `Clinic-App.exe` over **SSH**
(no GitHub token needed). You choose the version, write the "What's new" points, and press
**Publish release**.

## What it does

1. Checks the current published version (`https://raw.githubusercontent.com/hanyemil/dr-matthew-clinic/releases/latest.json`)
   and refuses to publish a version that is not greater (e.g. `1.0.1` → next suggestion `1.0.2`).
2. Takes the EXE you selected (default: `desktop\src-tauri\target\release\clinic-desktop.exe`, else
   `%APPDATA%\com.btech.clinic\Clinic-App.exe`).
3. In a temp folder it builds a fresh single-commit **`releases`** branch containing:
   - `Clinic-App.exe` — the uploaded app
   - `latest.json` — `{ version, tag, file, sha256, size, date, notes: ["point 1", …] }`
   - `CHANGELOG.md` — previous changelog + new `## vX.Y.Z — date` section with the points
4. Force-pushes that branch with `git push --force origin HEAD:refs/heads/releases` to
   `git@github.com:hanyemil/dr-matthew-clinic.git` (SSH key `~/.ssh/id_ed25519`). Because the branch
   is always a single fresh commit, the repo stays ~30 MB instead of growing with every release.
5. Creates and pushes an annotated tag `vX.Y.Z` on that commit. The launcher downloads the EXE
   from the tag-pinned raw URL (`.../vX.Y.Z/Clinic-App.exe`), so a new release always gets a fresh
   CDN path and can never be served the previous EXE from cache.
6. `main` branch (source/README) is not touched.

## What happens on clinic PCs

1. `Clinic-Launcher.exe` reads `releases/latest.json` (no API, no token, no rate limit).
2. If `version` is newer than `%APPDATA%\com.btech.clinic\app-version.txt` it downloads
   `v<version>/Clinic-App.exe` (tag-pinned), verifies the `sha256` from `latest.json`, replaces
   `%APPDATA%\com.btech.clinic\Clinic-App.exe`, saves the version and writes
   `%APPDATA%\com.btech.clinic\update-notes.json` with your points.
3. It starts the app; on its first run the app shows a message
   **«ما الجديد في الإصدار X»** with your points as a bullet list, then deletes the pending file so
   it never shows again. (If the app is started headless with `--server`, the notes wait for the
   next normal GUI start.)

## GUI

Run `release-tool\Clinic-Release.exe`:

- **New version** — prefilled with the next patch after the current published version.
- **App EXE to upload** — Browse… (defaults to the latest release build).
- **What's new** — one point per line; each line becomes a bullet point in the app's message.
- **Publish release (SSH)** — shows the git steps in the log box and a confirmation when done.

## CLI (same logic, for automation)

```powershell
release-tool\Clinic-Release.exe --publish --version 1.0.2 --exe desktop\src-tauri\target\release\clinic-desktop.exe --notes-file notes.txt
```
`notes.txt` is UTF-8, one point per line. Exit code 0 = published.

## Build

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File release-tool\build.ps1
```

Compiled with the built-in `csc.exe` (.NET Framework 4.x), icon `launcher\app.ico`.
Requires `git` on PATH with working SSH access to GitHub (`ssh -T git@github.com`).
