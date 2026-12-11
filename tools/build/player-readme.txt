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


Connecting a language model
---------------------------

The suspects Gamal and Samir, and the full case, are driven by a language
model. This build ships without one and without any key. The Tutorial needs
no key and no network.

The quickest way is OpenRouter (openrouter.ai), with no file to edit:

1. Start the game, open Options, and find the OpenRouter section.
2. Choose "Connect with OpenRouter". Your browser opens: sign in to OpenRouter
   and approve. Or choose "Paste a key" and paste a key from the Keys page of
   your OpenRouter account.
3. Add credits on openrouter.ai. The game then uses a built-in budget model,
   which costs about $0.13 a case. That is an estimate, not a measured bill.

The key is kept until you quit. Switch on "Remember on this computer" to keep
it between runs; it is then stored encrypted for your Windows user only.
"Forget key" deletes it. The key is sent only to openrouter.ai.

To revoke a key, sign in at openrouter.ai, open Keys in your account
settings, and delete the key labelled "Concessionaire's Crime".

Free models are an option, but limited to 20 requests a minute and 50 a day
(1000 a day after you have bought 10 credits), and a case needs hundreds of
requests. Copy llm.openrouter-free.example.json to llm.json to try them. To
change the paid models, copy llm.openrouter.example.json instead.

Any other OpenAI-compatible service, or a local Ollama server, works through
llm.json:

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

With no model, the game still starts. That means no OpenRouter key and no
llm.json, or an llm.json that names no model (an llm.json that is found is
always used, so it replaces the built-in OpenRouter model):

- The whole Tutorial plays: the prologue, then the offline "Game
  Development" case, with prepared answers and scripted suspects.
- Campaign needs a model. The topic screen checks for one before the case
  starts, and says so if it finds none.
- Options, Credits and the three languages all work.

With a model, a call that fails in a way that can clear by itself (a server
error, a dropped connection or a slow reply) is tried again on its own. If
the case still cannot be written, the waiting card offers Try again, which
carries on from what was already written.

If llm.json cannot be read, the game ignores it and runs the same way.


Files
-----

ConcessionairesCrime.exe          the game
ConcessionairesCrime.console.exe  the game, with its log in a terminal
llm.example.json                  template for llm.json (any provider)
llm.openrouter.example.json       template for OpenRouter
llm.openrouter-free.example.json  template for OpenRouter free models
HOW-TO-PLAY.md                    controls and how the game works
CREDITS.md                        third-party art and its licences
LICENSE                           the game's licence
