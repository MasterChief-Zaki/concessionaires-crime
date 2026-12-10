# Concessionaire's Crime

A first-person learning mystery for Godot 4 (.NET, C#). You type any topic you want to understand. A language model turns it into a murder investigation in an old villa in Zamalek, Cairo. You solve the case by explaining ideas from that topic in your own words. An AI evaluator judges what you mean, not how you phrase it, and every idea you grasp unlocks a piece of evidence. You question two suspects driven by a language model (Gamal and Samir, one of whom is the killer) and three scripted witnesses (Nawal, Fouad and Yassin), then make one accusation and face the debrief. The game opens with a prologue: you are Nadia, a waitress at a rainy New Year's Eve party at the villa.

## Status

The game is in development. This is what the current `main` build contains.

| Part | State |
| --- | --- |
| Main menu, options, credits, three languages | Built |
| Prologue as Nadia (the villa's grand hall, overheard conversations, progress card, stair) | Built; ends on a placeholder end card |
| Case engine in `Concessionaire.Core` (topic analysis, case generation, answer evaluation, conversation seam, agent loop) | Built and unit-tested; not yet wired to the game screens |
| Topic screen, investigation scenes, puzzle panel, evidence board, accusation, debrief | In development |
| Tutorial case (offline, "Game Development") | In development, on its own branch |

[docs/how-to-play.md](docs/how-to-play.md) describes both what you can do today and the intended full experience, and marks each part that is not built yet.

## Features

- First-person exploration of a two-floor Zamalek villa.
- Any topic, turned into a case with puzzles ordered from foundations to the deepest ideas (in development).
- Free-text answers judged by meaning, with hints and retries (in development).
- Two LLM-driven suspects who talk freely, and three scripted witnesses with a shared question menu.
- One accusation, then a debrief that recaps the topic (in development).
- Works with any OpenAI-compatible endpoint, hosted or local (Ollama). Without a model, the agents fall back to an offline scripted mode.
- English (`en_GB`), Egyptian Arabic (`ar_EG`, right to left, Eastern Arabic numerals) and French (`fr`), switchable in game.
- An offline Tutorial case on "Game Development" that needs no AI (in development).

## Screenshots

None yet. The villa floor plan is in [docs/level/villa_layout.md](docs/level/villa_layout.md).

## Quick start

Requirements:

- Godot 4.7.2 .NET (the "Mono" build, not the standard build). The project is set to `Godot.NET.Sdk/4.7.2`.
- The .NET SDK. The projects target `net8.0`; a newer SDK builds them too.
- A model is optional for the prologue, and required for the full game once the investigation lands. See [docs/setup.md](docs/setup.md).

```sh
git clone https://github.com/MasterChief-Zaki/concessionaires-crime.git
cd <repository-folder>
dotnet build Concessionaire.sln
```

Open the `game/` folder as a project in the Godot .NET editor, let it import the assets, and press Play (F5). The main scene is the main menu. From a terminal:

```sh
godot --path game
```

Use your Godot .NET executable in place of `godot`.

To set up a model, copy `src/Concessionaire.Llm/llm.example.json` to `llm.json`, name a model, and put your API key in an environment variable. The full steps, with hosted and Ollama examples, are in [docs/setup.md](docs/setup.md). Never commit `llm.json` or a key.

## How to play

Choose Campaign from the main menu. Walk with WASD or the arrow keys and look with the mouse. In the prologue, move among the guests and listen to their conversations; a card in the corner counts how many you have heard. When you have heard them all, the stair opens and you go up. After that the case begins: solve topic puzzles to unlock evidence, question the suspects and witnesses, then accuse. The full guide, with controls, is in [docs/how-to-play.md](docs/how-to-play.md).

## Languages

English, Egyptian Arabic and French. Change the language under Options in the main menu. The Arabic title is shown only in Egyptian Arabic. The French strapline and the Egyptian Arabic text are provisional, pending review by a translator.

## Project structure

```
src/Concessionaire.Core   Plain C#, no Godot or HTTP: conversation seam, world state,
                          static dialogue, agent loop, case generation and evaluation,
                          prologue session, settings, localisation
src/Concessionaire.Llm    OpenAI-compatible chat client and llm.json options
game/                     The Godot project; the only place Godot types are used
  content/                strings.csv (translations), prologue and investigation content
  levels/villa/           The villa scenes
  scenes/, scripts/, ui/  Scenes, C# scripts and the UI theme
  fonts/, audio/, art/    Fonts, audio and art
tests/                    xUnit tests for Core and Llm
docs/                     Documentation
```

## Running the tests

```sh
dotnet build Concessionaire.sln
dotnet format Concessionaire.sln --verify-no-changes
dotnet test Concessionaire.sln
```

Warnings are treated as errors.

## Credits and third-party assets

- Third-party art (textures and character base meshes, mostly CC0) is listed in [game/art/ASSET_CREDITS.md](game/art/ASSET_CREDITS.md).
- Fonts are under their own SIL Open Font License; see the folders in `game/fonts/`.
- The menu music, `game/audio/main_menu/dark_oud.mp3` ("DarkOud"), is the team's own work and is covered by the project licence.

## Licence

The code and original content are released under the [MIT License](LICENSE). Third-party assets listed above keep their own licences.
