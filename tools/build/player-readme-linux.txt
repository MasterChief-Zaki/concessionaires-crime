Concessionaire's Crime (Linux, experimental)
============================================

A first-person learning mystery set in an old villa in Zamalek, Cairo.
This is an early build. HOW-TO-PLAY.md explains the controls and the game,
and marks the parts that are still in development.

The Linux build is experimental: it is built and smoke-tested in a container,
but has had little testing on real Linux hardware. Please report problems,
with the log from a terminal run (below).


Running the game
----------------

1. Check the archive, in the folder that holds it and its .sha256 file:

       sha256sum -c ConcessionairesCrime-<version>-linux-x86_64.tar.gz.sha256

2. Extract it:

       tar -xzf ConcessionairesCrime-<version>-linux-x86_64.tar.gz

3. Run the game. You do not need Godot or .NET:

       cd ConcessionairesCrime-<version>-linux-x86_64
       ./ConcessionairesCrime.x86_64

Started from a terminal, the game prints its log there, which helps if
something goes wrong. "sha256sum -c MANIFEST.txt" in the extracted folder
checks every file.

Requirements: a 64-bit x86 PC (no ARM), a desktop session (X11 or Wayland
through XWayland), and a GPU with Vulkan 1.0 drivers (Mesa RADV or ANV, or
the NVIDIA driver). Without Vulkan the game falls back to OpenGL 3.3: it still
runs, but without some lighting effects (global illumination, volumetric fog
and screen-space reflections), so rooms look flatter.


Connecting a language model
---------------------------

The suspects Gamal and Samir, and the full case, are driven by a language
model. This build ships without one and without any key. The Tutorial needs
no key and no network.

The quickest way is OpenRouter (openrouter.ai), with no file to edit:

1. Start the game, open Options, and find the OpenRouter section.
2. Choose "Connect with OpenRouter". Your browser opens (through xdg-open):
   sign in to OpenRouter and approve. Or choose "Paste a key" and paste a key
   from the Keys page of your OpenRouter account.
3. Add credits on openrouter.ai. The game then uses a built-in budget model,
   which costs about $0.13 a case. That is an estimate, not a measured bill.

The key is kept until you quit. If your desktop keyring (GNOME Keyring,
KWallet or another Secret Service) is unlocked, "Remember on this computer"
appears: switch it on to keep the key in the keyring between runs. With no
keyring, or a locked one, the option is hidden and the key is kept for the
session only. "Forget key" deletes it. The key is sent only to openrouter.ai.

Or set the key in the environment, for example in ~/.profile:

    export OPENROUTER_API_KEY="paste-your-key-here"

then sign out and back in. A file in ~/.config/environment.d/ (a line
OPENROUTER_API_KEY=...) works too on systemd desktops.

To revoke a key, sign in at openrouter.ai, open Keys in your account
settings, and delete the key labelled "Concessionaire's Crime".

Free models are an option, but limited to 20 requests a minute and 50 a day
(1000 a day after you have bought 10 credits), and a case needs hundreds of
requests. Copy llm.openrouter-free.example.json to llm.json to try them. To
change the paid models, copy llm.openrouter.example.json instead.

Any other OpenAI-compatible service, or a local Ollama server, works through
llm.json:

1. Copy llm.example.json to a file named llm.json (lower case: Linux file
   names are case-sensitive).
2. Fill in "baseUrl" (any OpenAI-compatible API, or a local Ollama server)
   and "model" (the model id your provider uses).
3. Put llm.json in one of these places. The game uses the first it finds:
     1) ~/.local/share/godot/app_userdata/Concessionaire's Crime/llm.json
     2) next to ConcessionairesCrime.x86_64

Never put your API key in llm.json. "apiKeyEnv" holds only the NAME of an
environment variable, for example CONCESSIONAIRE_API_KEY, and the key goes in
that variable, set as above. A local server that needs no key uses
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

If llm.json cannot be read, the game ignores it and runs the same way.


Files
-----

ConcessionairesCrime.x86_64       the game
llm.example.json                  template for llm.json (any provider)
llm.openrouter.example.json       template for OpenRouter
llm.openrouter-free.example.json  template for OpenRouter free models
HOW-TO-PLAY.md                    controls and how the game works
CREDITS.md                        third-party art and its licences
LICENSE                           the game's licence
MANIFEST.txt                      SHA-256 of every file, for sha256sum -c

Settings, saves and the log live in
~/.local/share/godot/app_userdata/Concessionaire's Crime/
