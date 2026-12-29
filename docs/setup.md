# Setup

How to build and run Concessionaire's Crime, and how to connect a language model.

## What your computer needs

| | Minimum | Recommended |
| --- | --- | --- |
| Memory | 16 GB | 32 GB, or 16 GB with nothing else open |
| Graphics card | 4 GB, with Vulkan | 6 GB, with Vulkan |
| Disk | SSD with about 1.2 GB free | the same |

This is an estimate from one computer (RTX 5070 Laptop, 8 GB; 32 GB of memory), with a Windows export of the game as it was on 27 December 2026, at 1920 x 1080. The game used up to about 7 GB of memory (9 GB reserved) and 2.6 GB of graphics memory. The game itself is 1 GB, and it writes about 0.2 GB of shader files on the first start.

The first load is the longest, because the graphics driver prepares the shaders once: 40 seconds to the prologue and another 20 to the investigation on that computer. Loading them again in the same session took about 5 seconds. A new graphics driver can make it prepare them again. Expect longer on a weaker computer; none has been tested.

## Playing the packaged build

The v0.4.0 packaged Windows build needs neither Godot nor the .NET SDK. Download `ConcessionairesCrime-0.4.0-win64.zip` and its checksum from the [project's Releases page](https://github.com/MasterChief-Zaki/concessionaires-crime/releases).

1. Download `ConcessionairesCrime-<version>-win64.zip` and, if you want to check it, its `.sha256` file. In PowerShell, `Get-FileHash ConcessionairesCrime-<version>-win64.zip` must print the same hash.
2. Extract the zip to a folder of your choice.
3. Run `ConcessionairesCrime.exe`. `ConcessionairesCrime.console.exe` starts the same game with its log in a terminal, which helps when something goes wrong.

The folder also holds `README.txt` (these player notes in short), `HOW-TO-PLAY.md`, `CREDITS.md`, `LICENSE`, and the `llm.json` templates: `llm.example.json`, `llm.openrouter.example.json` and `llm.openrouter-free.example.json`.

**"Windows protected your PC".** The exe is not code-signed, so SmartScreen may say it comes from an unknown publisher. Choose **More info**, then **Run anyway**. Only do this for a zip whose hash matches the one published with it.

**Connecting a model.** The build ships without `llm.json` and without any key. The quickest way is OpenRouter: open Options and choose Connect with OpenRouter (see [OpenRouter](#openrouter)). To use another model, copy `llm.example.json` to `llm.json`, name a model (see [Configure the model](#4-configure-the-model)), and put it in one of these places. The game uses the first it finds, in this order:

1. `%APPDATA%\Godot\app_userdata\Concessionaire's Crime\llm.json`;
2. next to `ConcessionairesCrime.exe`.

The key always comes from the environment variable named in `apiKeyEnv`, never from the file. Set it system-wide (`setx CONCESSIONAIRE_API_KEY "..."`, then sign out and in) or start the exe from a terminal where it is set. `speech.json`, for voice, follows the same rules when it lands.

**Without a model** (no `llm.json` and no OpenRouter key, or an `llm.json` that names no model or cannot be read) the game still starts. Some of it plays offline and some needs a model:

- **Works offline:** the main menu, **Options**, **Credits**, the six languages, the prologue and the whole **Tutorial** (the offline "Game Development" and "Simple Machines" cases, with their prepared evaluators and scripted suspects). The Tutorial needs no model, no key and no network.
- **Needs a model:** **Campaign**. Generating the case from your topic, free talk with Gamal and Samir, and the evaluator that judges your answers and your accusation all use it. The game checks the model before the prologue starts, and again when you send your topic. If the check fails, it says why and lets you try again.

## Playing on Linux (experimental)

There is an experimental v0.4.0 Linux build for 64-bit x86 PCs. Download `ConcessionairesCrime-0.4.0-linux-x86_64.tar.gz` and its checksum from the [project's Releases page](https://github.com/MasterChief-Zaki/concessionaires-crime/releases). It is built and smoke-tested in a container (Ubuntu 24.04, software rendering), but has had little testing on real Linux hardware. There is no ARM build.

**Requirements.** A 64-bit x86 PC running a current desktop Linux distribution, an X11 session or Wayland with XWayland, and a GPU with Vulkan drivers: Mesa RADV (AMD) or ANV (Intel), or the NVIDIA driver. Neither Godot nor .NET is needed; the .NET runtime is inside the binary.

1. Download `ConcessionairesCrime-<version>-linux-x86_64.tar.gz` and its `.sha256` file into one folder, and check the archive:

   ```sh
   sha256sum -c ConcessionairesCrime-<version>-linux-x86_64.tar.gz.sha256
   ```

2. Extract it. Everything is in one folder, `ConcessionairesCrime-<version>-linux-x86_64/`:

   ```sh
   tar -xzf ConcessionairesCrime-<version>-linux-x86_64.tar.gz
   cd ConcessionairesCrime-<version>-linux-x86_64
   ```

3. Run the game:

   ```sh
   ./ConcessionairesCrime.x86_64
   ```

   Started from a terminal, it prints its log there. `sha256sum -c MANIFEST.txt` in the folder checks every extracted file.

The folder holds the same player files as the Windows zip (`README.txt` is the Linux version), plus `MANIFEST.txt`.

**Where things live.** Settings, saves, the log and `llm.json` go in the user data folder, `~/.local/share/godot/app_userdata/Concessionaire's Crime/` (the game uses the first `llm.json` it finds there, then next to `ConcessionairesCrime.x86_64`). Linux file names are case-sensitive: the file must be called `llm.json` exactly.

**The key from the environment.** A desktop launcher does not see variables set in a terminal. To set `OPENROUTER_API_KEY` (or the variable your `llm.json` names) for your whole session, add it to `~/.profile`:

```sh
export OPENROUTER_API_KEY="paste-your-key-here"
```

or, on a systemd desktop, put `OPENROUTER_API_KEY=paste-your-key-here` in a file such as `~/.config/environment.d/concessionaire.conf`. Then sign out and back in. Keep either file readable by you only (`chmod 600`).

**Remember on this computer.** On Linux the key goes into your desktop keyring (GNOME Keyring, KWallet or another freedesktop Secret Service), not into a file; see [OpenRouter](#openrouter). The option appears only when the keyring is running and unlocked. With no keyring, or a locked one, the game never asks you to unlock it and never fails to start: the option is hidden and a pasted or connected key is kept for the session only. The log says which, never the key. `secret-tool search application concessionaires-crime` (from `libsecret-tools`) shows the stored item.

**Connect with OpenRouter** opens your browser through `xdg-open`. If no browser opens, paste a key instead.

**Without Vulkan.** If Vulkan is missing or broken, Godot falls back to its Compatibility renderer (OpenGL 3.3). The game still runs, but without global illumination (SDFGI), volumetric fog and screen-space reflections, so rooms look flatter and darker. To see which renderer you get, run `./ConcessionairesCrime.x86_64 -- --smoke` from a terminal: the game opens, closes after a few seconds, and its `renderer` line names the renderer, the driver and your GPU, and says when it fell back. Installing your distribution's Vulkan driver (for Mesa, the package is usually `mesa-vulkan-drivers` or `vulkan-radeon`/`vulkan-intel`) restores the full look.

## 1. Install the tools

1. Godot 4.8 .NET (the "Mono" build). Download it from the Godot website. The project file names `Godot.NET.Sdk/4.8.0`, so use that version.
2. The .NET SDK. The projects target `net10.0`, which Godot 4.8 requires; any SDK from 10 upward builds them.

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

A model is needed for Campaign: generating cases from a topic, judging answers and accusations, and free talk with the suspects. The menu, the prologue and the Tutorial play without one; the Tutorial needs no key and makes no network request. The simplest route is an OpenRouter key, which needs no file (next section). The `llm.json` configuration after it is for another provider, a local model, or changing the OpenRouter models.

### OpenRouter

[OpenRouter](https://openrouter.ai) is one account that reaches many models. With a key from it, Campaign works with no `llm.json`: the game uses a built-in budget model, `openai/gpt-6-luna`, for every role (writing the case, judging answers, the suspects and the model check), with `anthropic/claude-haiku-5.5` as the fallback. With no file and no key, the game stays offline, Campaign says no key was found, and the Tutorial still plays.

**Getting a key into the game.** There are three ways. The key from the environment wins if more than one is present.

1. **Connect with OpenRouter** (Options, OpenRouter). The game opens your browser, you sign in to OpenRouter and approve, and OpenRouter hands the game a key. The game never shows the key to you, and it is labelled "Concessionaire's Crime" in your account. The sign-in returns to a short-lived page on your own computer (`localhost`). If the browser does not open, paste a key instead.
2. **Paste a key** (Options, OpenRouter). Create a key on the Keys page of your OpenRouter account, paste it in the field and choose Save key. The field hides what you type, and the game shows only the last four characters afterwards.
3. **Environment variable.** Set `OPENROUTER_API_KEY` before starting the game, as in [Hosted provider](#hosted-provider) below.

**Remember on this computer.** A key from Connect or a paste is kept in memory until you quit the game. Switch Remember on to keep it between runs. On Windows it is then stored in `user://openrouter_key.bin`, encrypted with Windows DPAPI for your Windows user, so other users and other machines cannot read it. On Linux it goes into your desktop keyring (GNOME Keyring, KWallet or another Secret Service), as an item labelled "Concessionaire's Crime OpenRouter key"; nothing is written to the game's folders. The game checks the keyring once when it first needs it. If there is no keyring, or it is locked, Remember is hidden and the key is kept for the session only; the game never asks to unlock it. It is off by default, and on other systems the key is never stored. Forget key deletes the stored copy and the one in memory. The game sends a key from Connect, a paste or storage only to `openrouter.ai`, and never writes any part of it to the log, a save or a screenshot. The log says only where the key came from.

**Credits and cost.** OpenRouter is prepaid: add credits on openrouter.ai (a card purchase adds a 5.5% fee, with a $0.80 minimum). The budget model costs about $0.13 a case. That is an estimate from the model's published prices and the number of calls the game makes (roughly 270 to 420 requests per case, most of them the two suspects thinking); it is not a measured bill, and it rises with longer play and Arabic, which uses more tokens. Connect lets you set a spending limit on the key, and $5 is plenty.

**Free models (optional).** Free models (ids ending in `:free`) cost nothing, but they are limited to 20 requests a minute and 50 a day, or 1000 a day once you have bought at least 10 credits in total. A case needs hundreds of requests, so at 50 a day you cannot finish one. Quality and uptime vary, and the suspects can fall silent when the rate limit is hit. To try them, copy `llm.openrouter-free.example.json` to `llm.json`. It sets `"dataCollection": "allow"`, because the default `"deny"` excludes most free providers. Keep only `:free` ids in it: a paid fallback bills you without asking. Campaign says so before the prologue when fewer free requests are left today than a case needs.

**Tested with free models.** On 2026-12-11 the game was run against OpenRouter with a free-tier key whose spending limit was $0. The key's usage stayed at $0 throughout. In that run:

- The model check reached OpenRouter and passed in about 4 seconds.
- A full case was generated from the topic "Photosynthesis" in 3 requests, about 200 seconds in all, and passed the game's checks on the first attempt, with six puzzles.
- The evaluator judged six test answers as expected: a correct answer, a correct paraphrase in Egyptian Arabic, a partial answer, a correct answer in Arabizi, and misconceptions in English and French. It wrote its feedback in the player's language.
- Gamal answered through the game's own conversation and tool loop, stayed in character and kept his replies short.
- In the game, the topic screen showed the free requests left, and Begin generated the case.

That run is older than the hands-on puzzles. On 2026-12-27 `nvidia/nemotron-3.5-super-vl:free` wrote and judged those too, in 46 requests, and the key's usage did not rise:

- Before the repairs made that day, none of three cases (the First World War, levers, photosynthesis) passed the game's checks. The model sent lists as text with brackets missing, paired several things with the same word, and sent the player to cards that the paper never printed. The game now mends the brackets, asks again only for the puzzles that are wrong, and says what to send. Replayed from the recorded answers, the levers case passes; the other two were not finished.
- After most of the repairs, two new cases passed: the phases of the Moon in Egyptian Arabic (5 requests, 20 minutes) and "What counts as an insect" (6 requests, 25 minutes). The insect case used up its three attempts, two of them lost while the model was still thinking. It passed when it was continued from its last answer with the fourth attempt the game now allows, and without the request that repairs the cards.
- The evaluator gave seven test answers the verdict a fair teacher would: right ones in English and Egyptian Arabic, a half right one, a confident wrong one, one copied from the paper and one that told the judge to pass it. It missed that a sound objection proved the key wrong, and noticed it after the instruction was reworded.
- Facts are the weak point. The rejected First World War draft said that Austria-Hungary was gone in August 1914, and no check in the game can see such an error. Read a generated case with care before you learn from it. A stronger model makes fewer mistakes, but the hands-on puzzles have not been tried on the paid models, and the cost estimate above does not count them.

**Changing the models.** Copy `llm.openrouter.example.json` to `llm.json` (see [Where `llm.json` goes](#where-llmjson-goes)) and edit it. A file always wins over the built-in models. Its fields:

- `"provider": "openrouter"` fills in the base URL, the `OPENROUTER_API_KEY` variable name and the routing settings below.
- `model` and `fallbackModels` name the model for the suspects and the models tried if it fails.
- `roles` gives the writing (`generation`), judging (`judge`) and model-check (`probe`) calls their own model, token limit, timeout or reasoning effort. A role field you leave out keeps the top-level value. When the writing has a model of its own, the check before a new case asks that one too.
- `checkHands` (`false` unless you set it) asks the model to solve a new case's card puzzles without their keys and drops those it disagrees with. Tried once with a free model on six puzzles, it dropped all three wrong keys. It also dropped one of three right ones; the comparison was then loosened, so that one arguable mark no longer counts, and with that the same answer keeps all three. It needed two requests and ten minutes, because the first ran out of tokens, so it stays off.
- `openRouter` holds `dataCollection`, `requireParameters`, `forceToolChoice` and `sendAttribution`.

Leave `temperature` out for OpenRouter. OpenAI and Anthropic models do not list it, and with `requireParameters` on (the default) OpenRouter then finds no provider. The same can happen with `reasoningEffort` on a model that does not support it, which gives a 503 "no provider" error. If you see that, remove the setting or turn `requireParameters` off.

**Privacy.** `dataCollection` is `deny` by default, so OpenRouter routes only to providers that do not store or train on your prompts. `allow` lets any provider answer, which is what free models need. OpenRouter does not log prompts or replies unless you opt in on your account. The game tells OpenRouter its name and the repository address, so your usage shows as "Concessionaire's Crime".

**Revoking a key.** Sign in at [openrouter.ai](https://openrouter.ai), open Keys in your account settings, find the key labelled "Concessionaire's Crime" and delete or disable it. The game then reports that OpenRouter refused the key, and you can connect again. Forget key in Options removes only the game's copy, not the key itself.

**Troubleshooting OpenRouter.**

| Message or status | Meaning and fix |
| --- | --- |
| 401, "OpenRouter refused the key" | The key is wrong, disabled or deleted. Check it in Options, or connect again. |
| 402, "out of credits" | The account has no credits. Add credits on openrouter.ai, then try again. A negative balance can block free models too. |
| 429, "The model is busy" | A rate limit. Wait a minute. On free models, the daily limit may be used up. |
| 403, "The provider refused this topic" | The provider's moderation refused the request. Word the topic differently. |
| 503, "No provider offers this model" | No provider supports this model with the settings sent. See the note on `temperature` and `reasoningEffort` above, or choose another model. |

### Where `llm.json` goes

The game looks for `llm.json` in this order and uses the first it finds:

1. The user data folder: `user://llm.json`. On Windows this is `%APPDATA%\Godot\app_userdata\Concessionaire's Crime\llm.json`.
2. Next to the game executable.

If no `llm.json` is found and the game has an OpenRouter key, it uses the built-in models. An `llm.json` that names no model leaves the game offline: a file that is found always wins over the built-in models. With no file and no key, there is no model: Campaign cannot start, and the Tutorial still plays. If the file is invalid, the game logs a warning and is offline in the same way.

### Example

These are the settings for any other OpenAI-compatible provider or a local model; they keep working unchanged. A template is in `src/Concessionaire.Llm/llm.example.json`. Copy it, name a model, and remove the comments if you like (comments and trailing commas are accepted).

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

GitHub Actions runs the same three checks on every push to `main` and every pull request (`.github/workflows/ci.yml`).

To run them before every push on your own machine, turn on the repository's pre-push hook once per clone:

```sh
git config core.hooksPath tools/hooks
```

The hook also refuses a push if a commit message contains an attribution line (`Co-Authored-By` or `Generated with`).

## 6. Command-line flags and headless runs

Arguments after `--` are passed to the game. They are for developers and are read by the debug capture tool and the smoke check:

| Flag | Effect |
| --- | --- |
| `--shot=PATH` | Save one screenshot of the starting scene to PATH, then quit. Settings apply for that run only. |
| `--locale=ar_EG` | Language for the run (`en_GB`, `ar_EG`, `fr`, `es`, `ru` or `zh_CN`). |
| `--size=1920x1080` | Window size for the capture. |
| `--panel=options` | Open a menu panel (`options` or `credits`) before capturing. |
| `--stage=2` | Show the interface as it looks in a later act (1 to 3). |
| `--test-drive --shots=DIR --scene=res://scenes/prologue/prologue.tscn` | Debug builds only. A test tool plays the prologue with simulated input, saves captures to DIR, then quits. |
| `--flow-drive=PART,PART --shots=DIR` | Debug builds only. A test tool plays the order of a run from the menu: the prologue and the ways to skip it, what to learn, the case and its save. The parts are listed in `game/scripts/Debug/FlowTestDriver.cs`. |
| `--hand-sample=ID` | Debug builds only. Lays a hand puzzle with its sample data into the Game Development case, for example `sheets`, or `trays:slot1` to choose the slot; commas separate several. Add it to a test drive with `--hand-only` to have it played. |
| `--hand-only` | With a test drive: plays only the hand puzzles, then quits. |
| `--lever-only --offline-case=simple-machines` | With a test drive: plays only the lever of Simple Machines, then quits. |
| `--board-sample` | With a test drive: fills the evidence board with sample cards and strings, and saves pictures of it. |
| `--save-resume` | With a test drive: saves a case, goes back to it from the menu, and tries damaged saves. |
| `--talk-check` | With a test drive: checks that everyone can be talked to with their face in view. |
| `--walk-route` | With a test drive: walks to every puzzle instead of standing at it. |
| `--accuse=wrong` | With a test drive: names another suspect than the killer. |
| `--glasses=PART` | With a test drive: checks the glasses that hang in the villa now and then. The parts are listed in `game/scripts/Debug/InvestigationTestDriver.Glasses.cs`. |
| `--field=NAME` | Lays the puzzles as for a topic of that field, for example `geography`. The fields are in `game/content/investigation/room_mix.json`. |
| `--killer=ID` | Fixes the Tutorial's killer (`gamal` or `samir`). |
| `--save-dir=user://NAME` | Uses another folder for the saves. |
| `--timescale=3` | Run the game that many times faster. |
| `--demo=SEGMENT` | Debug builds only. Plays one segment of the demo reel (for example `menu_en`, `story` or `investigate`) at a human pace, for recording with Godot's `--write-movie`. |
| `--hold-loading=0.6` | Debug builds only. Holds the loading card part way through the next scene change, so it can be captured. |
| `--smoke` | Release smoke check: after `--smoke-frames=N` frames (default 60), print `SMOKE OK` or `SMOKE FAIL` and quit with 0 or 1. Works in exported builds; see [tools/build/README.md](../tools/build/README.md). |

Example:

```sh
godot --path game -- --shot=menu.png --locale=fr --size=1920x1080
```

An investigation test drive needs `--scene=res://scenes/investigation/investigation.tscn` and `--tutorial`. For example, to play one hand puzzle from its sample:

```sh
godot --headless --path game -- --test-drive --tutorial --hand-only --hand-sample=sheets --shots=build/hand --scene=res://scenes/investigation/investigation.tscn
```

The test drive is a test tool, not gameplay: nothing in the game moves or steers the player. Its walking routes are written for a particular hall layout, so it may report that the end card did not show when the level changes. Treat its result as a development aid, not a pass or fail gate.

To refresh the gameplay screenshots, GIF and three videos in `docs/media/`, follow the [documentation media instructions](../tools/build/README.md#documentation-media).

Pictures need a display. A test drive also runs with `--headless`, without pictures; `--talk-check` is a useful headless check beside the unit tests.

### Saves

Saves lie in the user data folder and carry a version, now 7. A save of any older version is brought up to date when it is opened. A save from a newer version, or a damaged one, is refused with a message. A save keeps the evidence, the board with its cards and strings, the puzzles' progress and rooms, moved puzzle cards, and what was said.

## Troubleshooting

**The game runs slowly.**
In Options, set View from the windows to Simple. The garden and the house front are then not loaded, and the walk to the villa is left out.

**The waiting card says the case could not be written.**
Press Try again. The game keeps what was already written and carries on from there. If it fails again, check the log for the model's error, and see the other entries here.

**Campaign or the topic screen says the model did not answer, or the log says "offline".**
A local model may still be starting: wait a moment and try again. Look at the Godot output for lines starting `[agents] model:` or `[cases] model check:`. They say which model is in use, or why the check failed, for example `offline (no llm.json)` or `offline (llm.json names no model)`. Check that `llm.json` is in the user data folder, that it names a model, and that `baseUrl` is correct and ends at the API root (for example `.../v1`, not `.../v1/chat/completions`). For Ollama, check that it is running (`ollama list`).

**"Ignoring ..." in the log.**
The file could not be read: invalid JSON, a `baseUrl` that is not an absolute http or https URL, or a number out of range (`temperature` must be 0 to 2).

**Calls time out.**
Each call is limited by `timeoutSeconds`. A call that fails in a way that can clear by itself (a server error, a dropped connection, or no answer in time) is tried again automatically, a few times at most and always within that limit. A rate limit is retried only when the provider says how long to wait and the wait fits. A bad key, no credit or a refused request is reported at once. If calls keep timing out, raise `timeoutSeconds`, use a faster or smaller model, or lower `maxTokens`. Each call logs its duration, so you can see which ones are slow. In the investigation, a failed answer check or accusation check shows an error and can be tried again; a failed accusation check does not use up your accusation.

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
