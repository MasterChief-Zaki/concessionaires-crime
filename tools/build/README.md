# Windows build

`build-windows.ps1` makes the packaged Windows release: one exe that runs without Godot or the .NET SDK installed.

## Requirements

- Godot 4.8 .NET (`Godot_v4.8-stable_mono_win64.exe`).
- The .NET SDK (for the gate and the C# build).
- The free, official Godot 4.8 .NET export templates. Download `Godot_v4.8-stable_mono_export_templates.tpz` from the [4.8-stable release](https://github.com/godotengine/godot/releases/tag/4.8-stable), check it against `SHA512-SUMS.txt` on the same page, then install it in the editor with Editor > Manage Export Templates > Install From File. They end up in `%APPDATA%\Godot\export_templates\4.8.stable.mono\`.

## Run

From the repository root, in Windows PowerShell or PowerShell 7:

```powershell
powershell -ExecutionPolicy Bypass -File tools/build/build-windows.ps1 -Godot C:\path\to\Godot_v4.8-stable_mono_win64.exe -Version 0.1.0
```

`-Godot` defaults to `$env:GODOT`. `-Version` must match `application/product_version` in `game/export_presets.cfg` (change both together). `-SkipGate` skips the format, build and test gate.

The script:

1. Runs `dotnet format --verify-no-changes`, `dotnet build` and `dotnet test` (unless `-SkipGate`).
2. Checks the export templates are installed.
3. Refuses to build if `llm.json`, `speech.json`, `*.key`, `.env`, `*.local.json`, `*secret*` or `openrouter_key.bin` (or a `.bin` under a `user` folder) is anywhere in `game/`, because the export packs every `*.json` there into the exe. It also scans the text files in `game/` for the OpenRouter key marker `sk-or-v1-` (`KeyGuard.ps1`).
4. Imports the project and exports the "Windows Desktop" preset to `build/windows/ConcessionairesCrime.exe`, with the game data and the .NET assemblies embedded, plus `ConcessionairesCrime.console.exe`, a small wrapper that shows the log in a terminal.
5. Copies the three templates (`llm.example.json`, `llm.openrouter.example.json`, `llm.openrouter-free.example.json`), `LICENSE`, `CREDITS.md` (from `game/art/ASSET_CREDITS.md`), `README.txt` (from `tools/build/player-readme.txt`: running the exe, SmartScreen, `llm.json` and what plays without a model) and `HOW-TO-PLAY.md` (from `docs/how-to-play.md`, with its link to `setup.md`, which is not shipped, pointed at `README.txt`, and its screenshots from `docs/media`, also not shipped, left out). Keep `player-readme.txt` in step with the game.
6. Fails if any of those patterns is anywhere in `build/windows`, or if any file there, the exe included, holds `sk-or-v1-` (as ASCII or UTF-16, which is how .NET stores string literals). The tests build such strings, but they are not shipped.
7. Runs the release smoke check twice: headless through the console wrapper, then windowed for 120 frames. Both must exit 0 within 120 s, or the script kills them and fails. The smoke check also quits itself with exit 1 after 90 s.
8. Checks again for forbidden files, and that `build/windows` holds exactly the nine player files.
9. Writes `build/ConcessionairesCrime-<Version>-win64.zip` and its `.sha256`.

It exits 0 on success. On failure it prints one line starting `BUILD FAILED:` and exits 1. `build/` is ignored by Git.

If Godot ever writes a `data_*` folder beside the exe, the script warns and ships it inside the zip; it must stay next to the exe.

### Shader baking

Godot can bake shaders into an export (`shader_baker/enabled` in the preset), but these builds leave it off. Measured on 27 December 2026 with an RTX 5070 Laptop, from an empty user folder and an empty driver cache:

| | Without baking | With baking |
| --- | --- | --- |
| Prologue, first load | 40.0 s | 35.4 s |
| Investigation, first load | 20.5 s | 19.7 s |
| Peak memory (reserved) | 9.3 GB | 9.0 GB |
| Size of the exe | 1,012 MB | 1,074 MB |
| Export time | 124 s | 190 s |

Most of the wait is the graphics driver building its own pipelines, which cannot be baked. Baking also needs an export with a graphics window, not `--headless`.

## Smoke check

Any build of the game runs the smoke check when started with `--smoke` after `--`:

```powershell
.\ConcessionairesCrime.console.exe --headless -- --smoke
```

After `--smoke-frames=N` frames (default 60) it prints `SMOKE OK` or `SMOKE FAIL` with one line per check, and exits 0 or 1. It checks the main menu loaded, the autoloads, the audio buses, the translations, the fonts, the case template, the agents' files, the model setup (offline passes) and the voice manifest when there is one. Its last line names the renderer the run got (method, driver and GPU; a headless run names no GPU), and says so when Godot fell back from Forward+ to the Compatibility renderer because Vulkan was missing.

## Documentation media

`tools/docs/capture-media.ps1` records gameplay for the [README](../../README.md) and the [player guide](../../docs/how-to-play.md). It uses the prologue and the offline Game Development Tutorial. You need the Godot .NET editor and `ffmpeg` on `PATH`. The game needs no model or API key for these captures.

```powershell
powershell -ExecutionPolicy Bypass -File tools/docs/capture-media.ps1 -Godot C:\path\to\Godot_v4.8-stable_mono_win64_console.exe
```

Use `-Only` with a comma-separated list to refresh part of the set. For example, `-Only prologue,investigation,clip,conversation` refreshes all three videos and their matching images.

| Selection | Output in `docs/media/` |
| --- | --- |
| `prologue` | Nadia overhears a table in `prologue.mp4` and `prologue-hall.jpg`. |
| `investigation` | The Examine prompt, books and puzzle cards in three stills. |
| `clip` | The same investigation take in `gameplay.mp4` and the shorter `gameplay.gif`. |
| `conversation` | Samir answers a question in `samir.mp4` and `samir.jpg`. |
| `menu`, `picker`, `loading`, `board` | English and Arabic menus, Tutorial picker, loading card and a sample evidence board, respectively. |

Raw recordings and logs stay in `build/media-capture/`. Use `-ReuseTake` to re-encode existing recordings. The investigation cut accepts `-ClipStart`, `-ClipLength`, `-GifStart` and `-GifLength` in seconds. Record again if you need a longer take. Leave the game windows alone during capture and review the stills, subtitles and cuts before committing.

The script does not make three of the pictures. `villa-night.jpg` is the start of the arrival scene, and `hands-on-puzzle.jpg` comes from a test drive with `--hand-only` (see [setup](../../docs/setup.md#6-command-line-flags-and-headless-runs)). The cast strip is a separate studio render. For `cast.jpg`, arrange five Godot portraits in the order Gamal, Samir, Nawal, Fouad and Yassin, in one row 1600 pixels wide.

# Linux build (experimental)

`build-linux.ps1` makes the packaged Linux x86_64 release: one binary, `ConcessionairesCrime.x86_64`, with the game data and the .NET assemblies embedded, in a reproducible `.tar.gz`. It runs on Linux in PowerShell 7: natively, in WSL, or in the container below. There is no ARM build.

## Requirements

- Godot 4.8 .NET for Linux (`Godot_v4.8-stable_mono_linux.x86_64`, from `Godot_v4.8-stable_mono_linux_x86_64.zip`).
- The .NET SDK (for the gate and the C# build) and PowerShell 7.
- The Godot 4.8 .NET export templates, from the same `.tpz` as for Windows (check it against `SHA512-SUMS.txt`). Install them with Editor > Manage Export Templates > Install From File, or unzip at least `templates/linux_release.x86_64`, `templates/linux_debug.x86_64` and `templates/version.txt` to `~/.local/share/godot/export_templates/4.8.stable.mono/`.
- GNU `tar` and `gzip`.

## Run

From the repository root:

```sh
pwsh tools/build/build-linux.ps1 -Godot ~/godot/Godot_v4.8-stable_mono_linux.x86_64 -Version 0.4.0
```

`-Godot` defaults to `$GODOT`; `-Version` must match `application/product_version` in `game/export_presets.cfg`; `-SkipGate` skips the gate. `-WindowedSmoke Auto` (the default) runs the windowed smoke check when `DISPLAY` or `WAYLAND_DISPLAY` is set and fails the build if it fails; `Optional` only warns (for software rendering); `Skip` leaves it out.

The script:

1. Runs the gate (unless `-SkipGate`).
2. Checks the Linux export templates are installed.
3. Refuses to build if a model or speech settings file, key file or OpenRouter key marker is in `game/`, as for Windows.
4. Imports the project and exports the "Linux" preset (x86_64, embedded pck, S3TC/BPTC textures) to `build/linux/ConcessionairesCrime.x86_64`.
5. Copies the player files as for Windows, with `README.txt` from `tools/build/player-readme-linux.txt`, and checks the folder for forbidden files and key markers, the binary included.
6. Runs the smoke check headless, then windowed when there is a display; each must exit 0 within 120 s.
7. Writes `MANIFEST.txt`, every shipped file's SHA-256 in `sha256sum` format.
8. Checks again, and that `build/linux` holds exactly the expected files.
9. Packs `build/ConcessionairesCrime-<Version>-linux-x86_64.tar.gz`: one top folder of the same name, names sorted, owner `0:0`, every time set to the commit's (or `SOURCE_DATE_EPOCH`), modes 0755 for the binary and folders and 0644 for the rest, gzip without a timestamp. The same commit and tools give the same bytes. It checks the binary is in the archive at mode 0755.
10. Writes the `.sha256` beside it, in `sha256sum` format, so `sha256sum -c` checks it.

It exits 0 on success; on failure it prints one line starting `BUILD FAILED:` and exits 1.

`BuildCommon.ps1` holds the steps the two builds share. `build-windows.ps1` still carries its own copies of them; the Windows and Linux v0.4.0 packages use the same version.

## In Docker

`tools/linux/run-in-docker.ps1` runs the whole Linux build and its tests in an Ubuntu 24.04 container, from Windows (Docker Desktop) or Linux:

```powershell
powershell -ExecutionPolicy Bypass -File tools/linux/run-in-docker.ps1 -Downloads C:\path\to\godot-4.8 -Version 0.4.0
```

`-Downloads` is a folder with the official `Godot_v4.8-stable_mono_linux_x86_64.zip`, `Godot_v4.8-stable_mono_export_templates.tpz` and `SHA512-SUMS.txt` from the [4.8-stable release](https://github.com/godotengine/godot/releases/tag/4.8-stable). The script checks both files against the sums, builds the image from `tools/linux/Dockerfile` (Ubuntu 24.04, the .NET SDKs, PowerShell 7, Godot, Xvfb with Mesa's lavapipe, D-Bus and gnome-keyring), and runs `tools/linux/container-run.sh` on the committed tree of `-Ref` (default `HEAD`):

1. **gate**: format, build and test on Linux.
2. **package**: `build-linux.ps1` under Xvfb, with the headless smoke check (blocking) and a windowed one on lavapipe (non-blocking).
3. **fallback**: a windowed smoke run with no Vulkan driver, which must report the fallback to the Compatibility renderer (non-blocking).
4. **keyring**: `tools/linux/keyring-tests.sh`, against a throwaway gnome-keyring: save, read, replace and forget a key while it is unlocked, then the locked and absent cases, each also checked through the game's own log. It never touches a real keyring.

`-Steps gate,keyring` runs a subset. The work tree and the NuGet cache stay in the named volumes `concessionaire-linux-work` and `concessionaire-linux-nuget`, so later runs reuse the import; `docker volume rm` them to start clean. Results (`summary.txt`, a log per step, the archive and its `.sha256`) go to `build/linux-docker/` or `-Out`. The script refuses to start with less than 6 GB of free RAM, and limits the container to `-Memory` (6 GB by default).

The container has no GPU, so it cannot test real drivers, mouse capture, controllers, audio or input methods. Those need Linux hardware.
