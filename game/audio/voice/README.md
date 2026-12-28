# Recorded voices

The team's own recordings. Nine are a person's voice; the others are spoken by AI voices made with [OmniVoice](https://github.com/k2-fsa/OmniVoice) in [VoiceStudio](https://github.com/debpalash/VoiceStudio).

**Licence.** No clip in this folder is covered by the project's MIT licence.

- **Spoken by Omar**, in his own voice and with no AI: `glasses.hello`, `glasses.look`, `glasses.remember`, `glasses.proof`, `glasses.curious`, `glasses.win`, `glasses.focus`, `glasses.lost` and `glasses.wait`. They are his own; ask him before using them anywhere else.
- **All the others**, `glasses.time` among them (OmniVoice, after Omar's voice): OmniVoice's model weights are licensed CC BY-NC (non-commercial), so use these clips only non-commercially, and credit OmniVoice and VoiceStudio.

**Files.** `manifest.json` lists every clip: the line it says (`lineId`, a key of `game/content/strings.csv`), its language, a hash of the text it was recorded from, its length and the voice. A clip with `"everyLocale": true` is heard in every language, under translated captions. When a line's text changes, its hash no longer matches: the tests fail, and the game leaves the line silent until it is recorded again.

The clips are mono Ogg Vorbis at 24 kHz, levelled to -17 LUFS.
