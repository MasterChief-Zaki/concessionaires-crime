# Setup

How to build and run Concessionaire's Crime, and how to connect a language model.

## Playing the packaged build

The packaged Windows build needs neither Godot nor the .NET SDK. The current download is the [v0.1.0-prototype pre-release](https://github.com/MasterChief-Zaki/concessionaires-crime/releases/tag/v0.1.0-prototype). It predates the investigation. A newer release will follow. To play what is on `main` today, build from source (below).

1. Download `ConcessionairesCrime-<version>-win64.zip` and, if you want to check it, its `.sha256` file. In PowerShell, `Get-FileHash ConcessionairesCrime-<version>-win64.zip` must print the same hash.
2. Extract the zip to a folder of your choice.
3. Run `ConcessionairesCrime.exe`. `ConcessionairesCrime.console.exe` starts the same game with its log in a terminal, which helps when something goes wrong.

The folder also holds `README.txt` (these player notes in short), `HOW-TO-PLAY.md`, `CREDITS.md`, `LICENSE` and `llm.example.json`.

**"Windows protected your PC".** The exe is not code-signed, so SmartScreen may say it comes from an unknown publisher. Choose **More info**, then **Run anyway**. Only do this for a zip whose hash matches the one published with it.

**Connecting a model.** The build ships without `llm.json` and without any key. To connect a model, copy `llm.example.json` to `llm.json`, name a model (see [Configure the model](#4-configure-the-model)), and put it in one of these places. The game uses the first it finds, in this order:

1. `%APPDATA%\Godot\app_userdata\Concessionaire's Crime\llm.json`;
2. next to `ConcessionairesCrime.exe`.

The key always comes from the environment variable named in `apiKeyEnv`, never from the file. Set it system-wide (`setx CONCESSIONAIRE_API_KEY "..."`, then sign out and in) or start the exe from a terminal where it is set. `speech.json`, for voice, follows the same rules when it lands.

**Without `llm.json`** (or with one that names no model, or that cannot be read) the game still starts. Some of it plays offline and some needs a model:

- **Works offline:** the main menu, **Options**, **Credits**, the three languages, the prologue and the whole **Tutorial** (the offline "Game Development" case, with its prepared evaluator and scripted suspects). The Tutorial needs no model, no key and no network.
- **Needs a model:** **Campaign**. Generating the case from your topic, free talk with Gamal and Samir, and the evaluator that judges your answers and your accusation all use it. The topic screen checks the model before the case starts. If the check fails, it shows an error and suggests trying again.

## 1. Install the tools

1. Godot 4.7.2 .NET (the "Mono" build). Download it from the Godot website. The project file names `Godot.NET.Sdk/4.7.2`, so use that version.
2. The .NET SDK. The projects target `net8.0`; any SDK from 8 upward builds them.

Check the SDK:

```sh
dotnet --version
```

## 2. Get the code and build

```sh
git clone https://github.com/MasterChief-Zaki/concessionaires-crime.git
cd <repository-folder>
dotnet build Concessionaire.sln
```

The build must finish with no warnings, because warnings are treated as errors.

## 3. Open and run

Open the `game/` folder in the Godot .NET editor (Import, then choose `game/project.godot`). The first open imports the assets and can take a while. Press Play (F5) to run the main menu.

From a terminal, run the editor binary with the project path:

```sh
godot --path game
```

On Windows, `godot` is your Godot .NET executable, for example the `_console.exe` build if you want log output in the terminal. Replace it with the full path to the executable.

If the C# project does not load, build the solution first (`dotnet build Concessionaire.sln`) or use Build in the editor.

## 4. Configure the model

A model is needed for Campaign: generating cases from a topic, judging answers and accusations, and free talk with the suspects. The menu, the prologue and the Tutorial play without one. The configuration below is what the game reads.

### Where `llm.json` goes

The game looks for `llm.json` in this order and uses the first it finds:

1. The user data folder: `user://llm.json`. On Windows this is `%APPDATA%\Godot\app_userdata\Concessionaire's Crime\llm.json`.
2. Next to the game executable.

If no file is found, or it names no model, there is no model: Campaign cannot start, and the Tutorial still plays. If the file is invalid, the game logs a warning and treats it the same way.

### Example

A template is in `src/Concessionaire.Llm/llm.example.json`. Copy it, name a model, and remove the comments if you like (comments and trailing commas are accepted).

```jsonc
{
  // Base URL of an OpenAI-compatible API. The game appends /chat/completions.
  "baseUrl": "https://example-router.invalid/v1",
  // The model id as your provider names it. Required for Campaign.
  "model": "your-model-id",
  // The NAME of an environment variable that holds your API key. Not the key itself.
  // Use null for a local server that needs no key.
  "apiKeyEnv": "CONCESSIONAIRE_API_KEY",
  // Seconds to wait for one model call before it counts as failed. Default 30.
  "timeoutSeconds": 30,
  // Maximum tokens in one reply. Default 400.
  "maxTokens": 400,
  // Sampling temperature, between 0 and 2. Default 0.7.
  "temperature": 0.7
}
```

All fields are optional. Defaults: `baseUrl` is `http://localhost:11434/v1`, no model, no key.

### Never commit `llm.json` or a key

`llm.json` is in `.gitignore`. Keep it that way, and never put an API key in the file, in the repository, in a screenshot or in an issue. The file holds only the name of the variable that holds the key.

### Hosted provider

Any provider with an OpenAI-compatible `/chat/completions` endpoint works. Set `baseUrl` to the provider's base URL, `model` to its model id, and `apiKeyEnv` to the variable you will set. The key is sent as a bearer token.

Set the variable before starting Godot, in the same terminal.

PowerShell:

```powershell
$env:CONCESSIONAIRE_API_KEY = "paste-your-key-here"
godot --path game
```

To keep it across sessions on Windows:

```powershell
setx CONCESSIONAIRE_API_KEY "paste-your-key-here"
```

Then restart the terminal (and the Godot editor, if it was open).

bash:

```sh
export CONCESSIONAIRE_API_KEY="paste-your-key-here"
godot --path game
```

If you start Godot from a launcher or the desktop rather than a terminal, it does not see variables you set in a terminal. Set the variable system-wide, or start Godot from the terminal.

### Local model with Ollama

Install Ollama, pull a model, and point the game at its OpenAI-compatible endpoint. No key is needed.

```sh
ollama pull <model-name>
```

```json
{
  "baseUrl": "http://localhost:11434/v1",
  "model": "<model-name>",
  "apiKeyEnv": null,
  "timeoutSeconds": 90
}
```

Local models can be slow on modest hardware. Raise `timeoutSeconds` if calls time out, or try a smaller model. Which approach the finished game recommends (local or hosted) has not been decided.

### Environment overrides

These override `llm.json` when set:

| Variable | Overrides |
| --- | --- |
| `CONCESSIONAIRE_LLM_BASE_URL` | `baseUrl` |
| `CONCESSIONAIRE_LLM_MODEL` | `model` |
| `CONCESSIONAIRE_LLM_API_KEY_ENV` | `apiKeyEnv` |
| `CONCESSIONAIRE_LLM_TIMEOUT_SECONDS` | `timeoutSeconds` |
| `CONCESSIONAIRE_LLM_MAX_TOKENS` | `maxTokens` |
| `CONCESSIONAIRE_LLM_TEMPERATURE` | `temperature` |

## 5. Run the tests

```sh
dotnet format Concessionaire.sln --verify-no-changes
dotnet build Concessionaire.sln
dotnet test Concessionaire.sln
```

The tests (xUnit) live in `tests/Concessionaire.Core.Tests` and `tests/Concessionaire.Llm.Tests`. They need no model and no network. To run one project:

```sh
dotnet test tests/Concessionaire.Llm.Tests
```

## 6. Command-line flags and headless runs

Arguments after `--` are passed to the game. They are for developers and are read by the debug capture tool and the smoke check:

| Flag | Effect |
| --- | --- |
| `--shot=PATH` | Save one screenshot of the starting scene to PATH, then quit. Settings apply for that run only. |
| `--locale=ar_EG` | Language for the run (`en_GB`, `ar_EG` or `fr`). |
| `--size=1920x1080` | Window size for the capture. |
| `--panel=options` | Open a menu panel (`options` or `credits`) before capturing. |
| `--stage=2` | Show the interface as it looks in a later act (1 to 3). |
| `--test-drive --shots=DIR --scene=res://scenes/prologue/prologue.tscn` | Debug builds only. A test tool plays the prologue with simulated input, saves captures to DIR, then quits. |
| `--timescale=3` | Run the game that many times faster. |
| `--smoke` | Release smoke check: after `--smoke-frames=N` frames (default 60), print `SMOKE OK` or `SMOKE FAIL` and quit with 0 or 1. Works in exported builds; see [tools/build/README.md](../tools/build/README.md). |

Example:

```sh
godot --path game -- --shot=menu.png --locale=fr --size=1920x1080
```

The test drive is a test tool, not gameplay: nothing in the game moves or steers the player. Its walking routes are written for a particular hall layout, so it may report that the end card did not show when the level changes. Treat its result as a development aid, not a pass or fail gate.

The captures need a display. There is no supported headless play mode; the unit tests are the headless check.

## Troubleshooting

**The topic screen says the model did not answer, or the log says "offline".**
A local model may still be starting: wait a moment and press Begin again. Look at the Godot output for lines starting `[agents] model:` or `[cases] model check:`. They say which model is in use, or why the check failed, for example `offline (no llm.json)` or `offline (llm.json names no model)`. Check that `llm.json` is in the user data folder, that it names a model, and that `baseUrl` is correct and ends at the API root (for example `.../v1`, not `.../v1/chat/completions`). For Ollama, check that it is running (`ollama list`).

**"Ignoring ..." in the log.**
The file could not be read: invalid JSON, a `baseUrl` that is not an absolute http or https URL, or a number out of range (`temperature` must be 0 to 2).

**Calls time out.**
Each call is limited by `timeoutSeconds`. Raise it, use a faster or smaller model, or lower `maxTokens`. Each call logs its duration, so you can see which ones are slow. In the investigation, a failed answer check or accusation check shows an error and can be tried again; a failed accusation check does not use up your accusation.

**Authorisation errors (401 or 403).**
The variable named in `apiKeyEnv` is empty or unset in the environment Godot started in. Set it, then restart Godot. Remember that the editor reads the environment once, when it starts.

**Arabic text shows boxes or joins badly.**
Fonts are bundled in `game/fonts/` (Noto Naskh Arabic, Aref Ruqaa and Rakkas). Let the editor finish its first import, and check that the `.import` files exist next to the fonts. If you changed fonts, reimport. The Arabic title appears only when the language is Egyptian Arabic.

**The build fails on warnings.**
Warnings are errors by design. Fix the warning, or run `dotnet format Concessionaire.sln` to fix style issues.

**Godot cannot find the C# assembly.**
Run `dotnet build Concessionaire.sln` once, and make sure you use the .NET (Mono) edition of Godot.

**No sound in the menu.**
Check Options, Master volume.
