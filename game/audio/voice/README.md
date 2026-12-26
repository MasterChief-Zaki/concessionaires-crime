# Recorded voices

The team's own recordings, spoken by AI voices made with [OmniVoice](https://github.com/k2-fsa/OmniVoice) in [VoiceStudio](https://github.com/debpalash/VoiceStudio).

**Licence.** The clips in this folder are not covered by the project's MIT licence. OmniVoice's model weights are licensed CC BY-NC (non-commercial), so use the clips only non-commercially, and credit OmniVoice and VoiceStudio.

**Files.** `manifest.json` lists every clip: the line it says (`lineId`, a key of `game/content/strings.csv`), its language, a hash of the text it was recorded from, its length and the voice. A clip with `"everyLocale": true` is heard in every language, under translated captions. When a line's text changes, its hash no longer matches: the tests fail, and the game leaves the line silent until it is recorded again.

The clips are mono Ogg Vorbis at 24 kHz, levelled to -17 LUFS.
