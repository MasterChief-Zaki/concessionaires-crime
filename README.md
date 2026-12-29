# Concessionaire's Crime

A first-person learning mystery for Godot 4 (.NET, C#). You type any topic you want to understand. A language model turns it into a murder investigation in an old villa in Zamalek, Cairo. You solve the case by explaining ideas from that topic in your own words. An AI evaluator judges what you mean, not how you phrase it, and every idea you grasp unlocks a piece of evidence. Many puzzles also give you something to work with your hands first. You question two suspects driven by a language model (Gamal and Samir) and three scripted witnesses (Nawal, Fouad and Yassin), then make one accusation and face the debrief. Each case picks one of the two suspects at random. The game opens with a prologue: you are Nadia, a waitress at a rainy New Year's Eve party at the villa.

## Meet the cast

![Gamal in a grey suit, Samir in green, Nawal in pearls, Fouad in round glasses and Yassin in a black bow tie](docs/media/cast.jpg)

From left to right, **Gamal** and **Samir** are the suspects. **Nawal**, **Fouad** and **Yassin** are the witnesses.

## Gameplay videos

| [Overhear Gamal at the party](docs/media/prologue.mp4) | [Examine the first clue](docs/media/gameplay.mp4) | [Question Samir](docs/media/samir.mp4) |
| :---: | :---: | :---: |
| [<img src="docs/media/prologue-hall.jpg" width="320" alt="Nadia listens at a table near the grand staircase">](docs/media/prologue.mp4) | [<img src="docs/media/gameplay.gif" width="320" alt="The investigator examines a stack of books and finds a puzzle">](docs/media/gameplay.mp4) | [<img src="docs/media/samir.jpg" width="320" alt="Samir answers a question about the crash upstairs">](docs/media/samir.mp4) |
| MP4 · 25 s | MP4 · 26 s | MP4 · 23 s |

![The striped front of the villa at night in the rain, seen through the open gate](docs/media/villa-night.jpg)

The investigation clips use the offline **Game Development** Tutorial. See the [illustrated guide](docs/how-to-play.md) for controls and the [villa floor plan](docs/level/villa_layout.md) for room locations.

## Status

This is a prototype. The game plays from the main menu to the end of a case on the current `main` build.

| Part | State |
| --- | --- |
| Main menu, options (five volume sliders), credits, six languages | Built |
| Prologue as Nadia (the overheard conversations, the stumble, the discovery, the sealed house), which can be skipped once it has been played | Built |
| Opening film, and the topic and name screen after the prologue, with a model check before both | Built |
| Case generation from the topic, while you walk up to the villa in the rain or wait on a card | Built |
| Hands-on puzzles: nine kinds, and a lever to try out | Built, but not yet tested by real players or with a real model |
| Rooms: grand hall, two-floor library, office, music room, games room, archive, map room, kitchen, pantry, workshop, winter garden | Built. The topic decides which of them hold the puzzles. |
| Party guests: varied 1940s and 1950s Cairo guests, seated and standing, with idle movement | Built |
| Talking animation and lip movement for the five household characters | Built |
| Loading card between chapters | Built |
| Investigation: puzzle props with an Examine close-up, objects to examine for clues, question menus, free talk with two suspects, evidence board with strings, accusation, the end of the case | Built |
| Pause card (Esc) and controller support | Built |
| Autosave, and Continue from Campaign or Tutorial | Built |
| Offline Tutorial cases, "Game Development" and "Simple Machines" | Built |
| Packaged Windows build | v0.4.0 for Windows x64, including OpenRouter sign-in and the offline Tutorial. See [setup](docs/setup.md) for installation. |
| Packaged Linux build (x86_64) | v0.4.0 experimental build for Linux x86_64. See [setup](docs/setup.md) for requirements and installation. |

[docs/how-to-play.md](docs/how-to-play.md) describes the whole experience, with controls.

### Planned

Not built yet:

- voice acting beyond a few lines in the opening film, the prologue and the scene at the office door;
- the investigator's first-person arms.

## Features

- First-person exploration of Metwally's two-floor villa in Zamalek, lit by lamps and window light, with a garden and street outside, and scanned marble, brass, terrazzo and plaster.
- A prologue in which you overhear the party's conversations table by table, as Nadia the waitress, in a hall full of guests.
- Any topic, turned into a case with puzzles ordered from foundations to the deepest ideas.
- Clue props shown in a close-up before their puzzle, so you can study them.
- Hands-on puzzles: move the cards or set the machine, see what it does, then explain it in your own words.
- An evidence board on which you place cards freely and tie strings between them.
- Free-text answers judged by meaning, with unlimited tries and hints that get more direct each time.
- Two LLM-driven suspects who talk freely, and three scripted witnesses with a shared question menu.
- One accusation with a typed explanation, then the end of the case, with a recap of the topic.
- Connect with OpenRouter, or paste a key, and Campaign starts with a built-in budget model (about $0.13 a case, an estimate). Any other OpenAI-compatible endpoint, hosted or local (Ollama), works through `llm.json`. Campaign needs a model; the Tutorial does not.
- English (`en_GB`), Egyptian Arabic (`ar_EG`, right to left, Eastern Arabic numerals), French (`fr`), Spanish (`es`), Russian (`ru`) and Simplified Chinese (`zh_CN`), switchable in game.
- Offline Tutorial cases on "Game Development" and "Simple Machines" that need no model, no API key and no network.
- Keyboard and mouse, or a gamepad.
- Windows x64 and Linux x86_64 (experimental), packaged as v0.4.0. See [what your computer needs](docs/setup.md#what-your-computer-needs).

## Quick start

Requirements:

- Godot 4.8 .NET (the "Mono" build, not the standard build). The project is set to `Godot.NET.Sdk/4.8.0`.
- The .NET SDK. The projects target `net10.0`, which Godot 4.8 requires; a newer SDK builds them too.
- A model is needed for Campaign only (an OpenRouter key is the quickest way). The menu, options and the whole Tutorial work without one. See [docs/setup.md](docs/setup.md).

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

For Campaign, open Options and choose Connect with OpenRouter (or paste a key); no file is needed, and the Tutorial needs no key. To use another provider or a local model instead, copy `src/Concessionaire.Llm/llm.example.json` to `llm.json`, name a model, and put your API key in an environment variable. The full steps, with hosted and Ollama examples, are in [docs/setup.md](docs/setup.md). Never commit `llm.json` or a key.

## How to play

Choose Campaign from the main menu, or Tutorial for the offline case. Walk with WASD or the arrow keys and look with the mouse. In the prologue you are Nadia: carry your tray to each table and listen to its conversation, until the house is sealed. Then choose what to learn. In Campaign, type a topic and your investigator's name, and walk up to the villa while the case is written; the Tutorial has a list of cases. You play the investigator. Examine clue props (E) and solve their puzzles in your own words to unlock evidence, question the suspects and witnesses, connect the evidence on the board (Tab), then accuse once. Esc pauses. The full guide, with controls, is in [docs/how-to-play.md](docs/how-to-play.md).

## Languages

English, Egyptian Arabic, French, Spanish, Russian and Simplified Chinese. Change the language under Options in the main menu, or during play from the pause card. A Tutorial case follows the language at any time; a Campaign case keeps the one it was written in, and the game says so. The Arabic title is shown only in Egyptian Arabic. The French strapline, the Egyptian Arabic text and all of the Spanish, Russian and Simplified Chinese text are provisional, pending review by human translators. The packaged v0.4.0 is older than this page and has only the first three languages.

| English | Egyptian Arabic |
| --- | --- |
| ![Main menu in English, with the title and options on the left](docs/media/menu-en.jpg) | ![Main menu in Egyptian Arabic, with the Arabic title and options on the right](docs/media/menu-ar.jpg) |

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

- Third-party art (textures and character base meshes, mostly CC0) keeps its own licences and is listed in [game/art/ASSET_CREDITS.md](game/art/ASSET_CREDITS.md).
- Fonts are under their own SIL Open Font License; see the folders in `game/fonts/`.
- The menu music, `game/audio/main_menu/dark_oud.mp3` ("DarkOud"), is the team's own work and is covered by the project licence.
- The party music, `game/audio/prologue/party_oud.mp3`, is the team's own work and is covered by the project licence.
- The discovery music, `game/audio/prologue/discovery_dread.mp3`, is the team's own work and is covered by the project licence.
- The investigation music, `game/audio/investigation/suspense_underscore.mp3`, is the team's own work and is covered by the project licence.
- The music at the end of a case, `game/audio/investigation/closing.ogg`, is the team's own, AI-generated with [ACE-Step 1.5](https://github.com/ace-step/ACE-Step-1.5).
- The recorded Arabic voices are the team's own: nine lines are Omar's own voice, the others are AI-generated with OmniVoice and VoiceStudio. They are not covered by the project licence; see [game/audio/voice/README.md](game/audio/voice/README.md).
- The footsteps and handling sounds are made from public domain (CC0) recordings by Kenney and rubberduck; see [game/audio/foley/README.md](game/audio/foley/README.md).

## Licence

The code and original content are released under the [MIT License](LICENSE). Third-party assets listed above keep their own licences.
