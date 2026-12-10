# How to play

Concessionaire's Crime is a first-person mystery in which you learn a topic by investigating a murder. This guide describes the whole intended experience. Parts that are not built yet are marked **(in development)**, so you can tell what the current build does. For installation, see [setup.md](setup.md).

## Controls

Moving and looking use these bindings in the prologue and, when they land, the investigation scenes.

| Action | Keyboard and mouse | Gamepad |
| --- | --- | --- |
| Walk | W, A, S, D, or the arrow keys | Left stick |
| Look | Mouse | Right stick |
| Release the mouse | Esc | |
| Capture the mouse again | Click in the game window | |

There is no jump, sprint or interact key in the current build. Nadia carries a tray and walks at a careful pace. Nothing in the game moves or turns you: you always control where you go and where you look. Mouse sensitivity is set under Options.

In menus:

| Action | Keys |
| --- | --- |
| Move between entries | Up and down arrows (or the left stick or d-pad) |
| Select | Enter, or click |
| Back | Esc, right-click, or B on a gamepad |
| Adjust an option | Left and right arrows |

## The flow

### 1. Main menu

The entries are Campaign, Tutorial, Options, Credits and Quit Game. Options holds the language, master volume, window mode (windowed or fullscreen) and mouse sensitivity. Options are saved between sessions.

### 2. Campaign

Campaign starts the full case.

- **Topic and name (in development).** A screen asks "What do you want to learn?" and what your investigator is called. Type any topic, from a historical period to how a piece of technology works. The game checks that the model is reachable before it goes on, and starts building your case in the background. Today, Campaign skips this screen and starts the prologue directly.
- **Prologue.** You are Nadia, a waitress at a rainy New Year's Eve party in the Sabri villa. Carry your tray through the grand hall and stand near groups of guests to overhear their conversations. A small card in the top corner counts the conversations you have fully overheard. Stay close and hear a conversation through. When you have heard them all, the stair opens, and you go up. Today, the prologue ends on a short end card that returns you to the menu. In the finished game the prologue leads straight on to the investigation, with a waiting card if your case is still being built (in development).

### 3. The investigation (in development)

You play the investigator you named, in first person, in the villa.

- **Topic puzzles.** Puzzles are placed in rooms, easiest first. Each shows you something to read or examine and asks a question. You answer in your own words; there is no menu of choices and no fixed phrase to find. An AI evaluator judges the meaning of what you wrote. A correct answer opens the lock and gives you a piece of evidence.
- **Hints and retries.** If your answer is close but incomplete, you get a hint and try again. If it shows a misunderstanding, a short in-world explanation follows and the puzzle comes back from another angle. There is no limit on tries. Each retry gives more direct help, but you always have to put the idea into your own words to move on.
- **Witnesses.** Three scripted witnesses (Nawal, Fouad and Yassin) answer from a menu of questions. Their answers depend on what you have already found, and each carries one idea from your topic.
- **Suspects.** Two suspects, Gamal and Samir, are driven by a language model. Talk to them freely, in your own language. One of them is the killer and will conceal it. They can help, mislead, or accuse each other.
- **Evidence board.** Pin the evidence you collect and link the pieces that belong together.

### 4. The accusation (in development)

You have one accusation. Name the killer and explain how the evidence connects. The evaluator judges both your choice and your explanation. A correct choice with a sound explanation gives the solved ending. Anything else gives a "closed wrongly" ending.

### 5. The debrief (in development)

Either ending ends with the debrief: the real killer is revealed, followed by a recap of the ideas from your topic in the order you found them.

## Tutorial

The Tutorial entry is a shorter offline case on "Game Development". It needs no model and no network, so it is the quickest way to learn the controls and the shape of a case (in development). Today, the entry shows a placeholder card saying the chapter is not written yet; Back returns to the menu.

## Language

Open Options and change Language to cycle between English, Egyptian Arabic and French. The text, the interface layout (mirrored for Arabic) and the numerals change with it (Arabic uses Eastern Arabic digits). Choose the language before you start a case: changing it in the middle of a scene has not been tested. Fixed dialogue is translated; in free conversation the suspects answer in your language, and you should write your puzzle answers in it too.

## Tips

- Take your time in the prologue, and listen to every conversation to the end. The suspects also remember what was said at the party.
- Explore every room before you commit to an answer.
- Write puzzle answers as you would explain the idea to a friend. Reciting a definition is not the aim; showing you understand it is.
- A wrong answer costs nothing. Read the explanation, then try again.
- Ask both suspects about the same event and compare what they say.
- Look at what the witnesses say alongside the evidence you have unlocked.
- Save your accusation for when the evidence connects. You only get one.
