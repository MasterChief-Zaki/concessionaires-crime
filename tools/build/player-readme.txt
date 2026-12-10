Concessionaire's Crime
======================

A first-person learning mystery set in an old villa in Zamalek, Cairo.
This is an early build. HOW-TO-PLAY.md explains the controls and the game,
and marks the parts that are still in development.


Running the game
----------------

1. Extract the whole zip to a folder of your choice.
2. Double-click ConcessionairesCrime.exe. You do not need Godot or .NET.

ConcessionairesCrime.console.exe starts the same game with its log in a
terminal window, which helps if something goes wrong.

"Windows protected your PC"
The exe is not code-signed, so Windows SmartScreen may say it comes from an
unknown publisher. Click "More info", then "Run anyway". Only do this for a
zip whose SHA-256 matches the one published with it. To check it, run this in
PowerShell in the folder that holds the zip:

    Get-FileHash ConcessionairesCrime-<version>-win64.zip


Connecting a language model (llm.json)
--------------------------------------

The suspects Gamal and Samir, and the full case, are driven by a language
model. This build ships without one and without any key.

1. Copy llm.example.json to a file named llm.json.
2. Fill in "baseUrl" (any OpenAI-compatible API, or a local Ollama server)
   and "model" (the model id your provider uses).
3. Put llm.json in one of these places. The game uses the first it finds:
     1) %APPDATA%\Godot\app_userdata\Concessionaire's Crime\llm.json
     2) next to ConcessionairesCrime.exe

Never put your API key in llm.json. "apiKeyEnv" holds only the NAME of an
environment variable, for example CONCESSIONAIRE_API_KEY, and the key goes in
that variable:

    setx CONCESSIONAIRE_API_KEY "paste-your-key-here"

Then sign out and back in (or restart the terminal you start the game from)
so the game can see it. A local server that needs no key uses
"apiKeyEnv": null.


Without a model
---------------

With no llm.json, or one that names no model, the game still starts:

- Campaign plays the prologue. Gamal and Samir run on an offline stand-in:
  they keep to their scripted lines instead of talking freely.
- Tutorial shows a card saying the chapter is not written yet; Back returns
  to the menu.
- Options, Credits and the three languages all work.

If llm.json cannot be read, the game ignores it and runs the same way.


Files
-----

ConcessionairesCrime.exe          the game
ConcessionairesCrime.console.exe  the game, with its log in a terminal
llm.example.json                  template for llm.json
HOW-TO-PLAY.md                    controls and how the game works
CREDITS.md                        third-party art and its licences
LICENSE                           the game's licence
