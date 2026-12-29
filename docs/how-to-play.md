# How to play

Concessionaire's Crime is a first-person mystery in which you learn a topic by investigating a murder. This guide describes the current game; the v0.4.0 package is older and lacks some of it, such as the walk to the villa, the hands-on puzzles and the strings on the board. A few things are planned but not built, and they are listed at the end. For installation, see [setup.md](setup.md).

## Controls

| Action | Keyboard and mouse | Gamepad |
| --- | --- | --- |
| Walk | W, A, S, D, or the arrow keys | Left stick |
| Look | Mouse | Right stick |
| Examine a prop or talk to a person | E | X |
| Evidence board (investigation) | Tab | Back |
| Put the puzzle cards aside to look at the prop, and back | Tab | Y |
| Turn a puzzle paper over to its cards or machine, and back | F2 | X |
| Put an examined prop down | Esc | B |
| Pause card | Esc | Start |
| Skip the walk to the villa, or the prologue once you have finished it before | Hold Enter | Hold Y |
| Hurry the end of a case along, where a line in the corner names the key | Hold Enter | Hold Y |
| Submit a puzzle answer, or go on from an accusation explanation | Ctrl+Enter | Start |

There is no jump or sprint key. Nothing in the game moves or turns you: you always control where you go and where you look. Mouse sensitivity is set under Options.

In the investigation, aim at a prop or a person within arm's reach and press the interact key. A prompt shows what it will do (Examine or Talk). Enter writes a new line in an answer box, so use Ctrl+Enter, or the pad's Start, to submit. While a puzzle is open, Tab (Y on a gamepad) puts its cards aside instead of opening the board; the hint bar at the bottom shows "Look at it", then "Back to the puzzle".

In menus:

| Action | Keys |
| --- | --- |
| Move between entries | Up and down arrows (or the left stick or d-pad) |
| Select | Enter, click, or A on a gamepad |
| Back | Esc, right-click, or B on a gamepad |
| Adjust an option | Left and right arrows |

## The flow

### 1. Main menu

![The main menu: the title over the dark hall, with Campaign, Tutorial, Options, Credits and Quit game, and the Enter and Esc hints](media/menu-en.jpg)

The entries are Campaign, Tutorial, Options, Credits and Quit Game. Options holds the language, five volume sliders (Master volume, Music, Ambience, Voices and Effects), the display mode (windowed or fullscreen), the view from the windows, mouse sensitivity and Reduced motion. The view is the full garden or a simple one; choose Simple on a weak graphics card. With Reduced motion on, the view and the cards cut or fade instead of moving; it is off to begin with. Options are saved between sessions.

### 2. Campaign

Campaign starts the full case: first the prologue, then you choose what to learn, then the investigation. It needs a language model (see [setup.md](https://github.com/MasterChief-Zaki/concessionaires-crime/blob/main/docs/setup.md)). The quickest way is an OpenRouter key: in Options, choose Connect with OpenRouter, or paste a key. With a key and no `llm.json`, the game uses a built-in budget model, which costs about $0.13 a case (an estimate, from the model's published prices). Free models are an option with limits. The Tutorial needs no key.

- **Model check.** When you choose Campaign, the game first checks that the model answers, so you never play the prologue for a case that cannot be written. If it does not answer, a card says why and offers Try again, Options (where your key goes) and Back.
- **Prologue.** A new case opens with a short film; a short press of Esc, Enter, Space or E, a click, or a main gamepad button skips it. You are Nadia, a waitress at a rainy New Year's Eve party in Metwally's villa in Zamalek. The grand hall is full of party guests in 1940s and 1950s Cairo dress, seated and standing. Carry your tray through the hall and stand near the tables of guests to overhear their conversations. There are four conversations to hear. Each table has its own murmur, so you can find it by ear, and its lines show as subtitles while you are within earshot.
  - A table waits for you. Until you come near, the guests only pass the time. When you arrive, they tell you what you have missed, in story order, so nothing is lost if you wander off.
  - A line counts once you have heard about 80% of it. A short step away in the middle of a line is forgiven.
  - Where two tables are in earshot, you hear the nearer one.
  - The order card in the top corner stamps each line you hear. It counts the conversations you have heard through, with a pip for each that fills line by line and turns crimson when that conversation is complete.

  ![Nadia holds her tray beside Gamal's table. The first circle on her order card is partly filled as he speaks.](media/prologue-hall.jpg)

  [Watch Nadia overhear Gamal's table (MP4, 25 s)](media/prologue.mp4). Look for the first circle to turn crimson and the count to change to 1/4.

  When you have heard them all, the stair opens, and you go up. At the head of the stair you reach the office door. A short cutscene follows, you discover three people dead, and the house is sealed. No one leaves before morning.
- **Skipping the prologue.** Once you have played the prologue to its end, in Campaign or Tutorial, a small line in the bottom corner names the key to skip it: hold Enter, or Y on a gamepad, for a second. The line shows while the prologue loads, through the film and for your first few seconds in the hall, then goes by itself. Nothing stops while it is there, and you can ignore it. The hold also works later in the prologue, and the pause card has a Skip prologue entry. Skipping loses nothing from the case: the suspects still remember what was said at the party.
- **Topic and name.** After the prologue, a screen asks "What do you want to learn?" and what your investigator is called. Type any topic, from a historical period to how a piece of technology works, and press Begin. The game checks the model once more. If it does not answer, the screen says why and keeps what you typed: wait a moment, then press Begin again. Back returns to the menu.
- **The arrival.** While your case is written, you stand at the villa's gate in the rain as the investigator. Walk where you like: the street, the forecourt, the garden, the terrace. The lamp over the front door comes on when the case is ready; press E at the door to go in. Before that, the door tells you how far the writing is. Hold Enter (Y on a gamepad) to skip the walk and wait on a card instead. The Tutorial has nothing to wait for, so it goes straight to the investigation. With the simple window view there is no walk, only the card.

  ![The striped front of the villa at night in the rain, seen through the open gate](media/villa-night.jpg)
- **Waiting card.** Writing can take a few minutes. The card shows how far it is and how long you have waited, and the investigation opens by itself when the case is ready. Back stops the writing and returns to your topic. If a model call fails in a way that can clear by itself (a server error, a dropped connection or a slow reply), the game tries it again on its own. If the case still could not be written, the card says so and offers Try again, which carries on from what was already written, Change the topic and Back to menu.
- Press Esc in the prologue to open the pause card. It has Resume, Options, Skip prologue (once you have finished it before) and Back to menu. Back to menu abandons the run, because nothing is saved before the investigation.

**Loading card.** When the game moves between chapters (the menu, the prologue and the investigation), a painted title card names the chapter while it loads, and fills its pips as the loading goes on. The first time on a computer a chapter can take most of a minute, and the card says so; after that it takes a few seconds.

![The loading card: "Tutorial" painted on a crimson band over black, with "Lighting the lamps" and three pips beneath](media/loading-card.jpg)

### 3. The investigation

You play the investigator you named, in first person, in the sealed villa. The villa is lit by its lamps and the window light, and its rooms are finished in marble, brass, terrazzo and old plaster.

**Where the puzzles are.** The grand hall and the office hold a puzzle in every case with a topic the game recognises. The topic decides the other rooms:

| Topic | Main rooms |
| --- | --- |
| History, languages | Library |
| Business, law | Archive and library |
| Art, music, film | Music room |
| Maths, logic, games | Games room |
| Computing | Games room and workshop |
| Physics, engineering | Workshop |
| Chemistry, food | Kitchen and pantry |
| Biology, medicine | Winter garden |
| Geography, astronomy | Map room |

A puzzle or two may lie in a room next door. Any other topic uses the hall, the library, the office and the upper landing. All rooms are open to walk in, whatever the topic. The winter garden has a hidden door: look for it in the library. The roof terrace is locked.

**Saving.** The game saves your case as you play: when you find evidence, when an answer is judged, when you close a conversation or the evidence board, and every two minutes while you explore. A small "Saved" tag shows in the corner. If a save fails, the tag says "Not saved" instead, and the game tries again after half a minute of exploring, and every half minute after that until a save works. The tag does not come back for each failed try. Nothing is saved while you make your accusation. Once it is judged the save stays until the case has been told to its end: leave before that, from the pause card or by closing the window, and Continue takes you back to where you were, never back into the house. Press Esc to open the pause card: Resume, Options (the same settings as the main menu) and Save and return to menu. If saving fails, the card says so and keeps your case, so you can resume and try again.

**Continue.** When a saved case exists, Campaign opens a card with Continue and New case, and Tutorial a list of the saved cases, each with such a card, and New case. Continue shows your investigator, the topic, how many puzzles you have solved and when the case was saved, then puts you back where you were, with your evidence, your board and any puzzle cards you had moved. Saves from older versions still open. A Campaign case checks the model first. New case starts again from the prologue. The game asks you to confirm before a new case replaces a saved one (in the Tutorial, when you choose the case), and the saved case stays until the new investigation begins. If a save is damaged, comes from a newer version of the game, or points to a case file that is missing, the card says so and offers New case.

- **Examining a prop.** Aim at a clue prop and press E (X on a gamepad). The view moves in and frames the prop alone, then the puzzle cards slide in over it; press Enter or E, or click, to bring them in sooner. Press Tab (Y) to put the cards aside and look at the prop, and Tab again to bring them back; what you have typed is kept. Press Esc (B) to put the prop down, and the view returns exactly where you were standing and looking.

  | Find the prompt | Examine the books | Read the clue |
  | --- | --- | --- |
  | ![The Examine prompt appears over the books on a table between Gamal and Samir](media/villa-room.jpg) | ![A close-up of the stack of books](media/examine-closeup.jpg) | ![An instruction card on the left and a question with an empty answer box on the right](media/puzzle-card.jpg) |

  [Watch the first puzzle in Game Development (MP4, 26 s)](media/gameplay.mp4). The investigator gives a partial answer and gets a hint.

- **Topic puzzles.** Puzzles are placed in rooms, easiest first. The cards show you something to read, or items to put in order or to pair up, and ask a question. You answer in your own words; there is no menu of choices and no fixed phrase to find. An AI evaluator judges the meaning of what you wrote. A correct answer gives you a piece of evidence.
- **Hands-on puzzles.** On many papers, choose Use the cards or Use the machine (F2, or X on a gamepad) to turn the paper over. Drag the cards, or move them with the arrows and Enter, then work the object and see what it does. If it does not settle, a card gives you a clue, and after a few misses you may be offered an easier one. Then write your answer: only the answer opens the evidence, and you can write it without using the cards at all.

  ![A hands-on puzzle: six cards beside the empty shelves of a lift, a peg and a crank, with the question on the right](media/hands-on-puzzle.jpg)

  | Puzzle | What you do | Where it appears |
  | --- | --- | --- |
  | The Run | Put steps on a lift's shelves in the order they need each other | Game Development, Campaign |
  | The Two Trays | Find the rule that divides two trays, and file the cards | Game Development, Campaign |
  | The Hanging Slats | Find the false slat of a sign, and hang the repair | Game Development, Campaign |
  | Take One Away | Say what happens to a result without each of its causes | Game Development, Campaign |
  | In Your Own Words | Join your own earlier answers to explain something new | Game Development, Campaign |
  | The Three Sheets | Mark what a change kept, altered or removed | Campaign |
  | The Notched Cards | Predict which cards pass every test, then lift the rods | Campaign |
  | The Knight's Errand | Predict where a chess knight will stand, then make the jumps | Campaign |
  | The Long Arm | Place a pivot, predict how far each end moves, then push | Campaign |
  | Two Taps and a Drain | Set the taps, predict where the water settles, then let it run | Campaign |
  | The One-Way Water | Turn the valves, predict where a bead goes, then squeeze | Campaign |
  | The Growing Shadow | Chalk how tall a shadow will be, then slide the bird towards the lamp | Campaign |
  | The Slow Record | Predict how a record sounds when it turns slower, then play it and count the waves | Campaign |
  | The Pin Drum | Pin a flag to a pattern, predict the drum's second turn, then crank it twice | Campaign |
  | The Height of a Star | Predict how high the Pole Star stands over a place, then travel there | Campaign |
  | The lever | Slide the block under a beam and push | Simple Machines |

  In the Tutorial they need no AI. In the Campaign the model writes them for your topic, so a case has only those that suit it. They are new: no real player and no real AI model has tested them yet.
- **Things to examine.** Some objects in the house hold evidence without a puzzle. Examine one, then turn it, move it or open it until the detail shows. Hold Q (Y on a gamepad) if you need help.
- **Hints and retries.** If your answer is close but incomplete, you get a hint and try again. If it shows a misunderstanding, a short in-world explanation follows and the puzzle comes back from another angle. There is no limit on tries. Each retry gives more direct help, but you always have to put the idea into your own words to move on. If the evaluator cannot be reached, the panel says so and you can try again.

#### Questioning people

![From left to right, the two suspects Gamal and Samir, then the three witnesses Nawal, Fouad and Yassin](media/cast.jpg)

Walk up to someone, look them in the face and press **E** (**X** on a gamepad) when the Talk prompt lights up. The view stays where you left it while you talk, so the prompt stays dim until their whole head is in sight.

- **Gamal** and **Samir** are the suspects, on the left. In Campaign, you can ask them questions in your own words. Each case randomly picks one of them as the killer. Both can help, mislead or accuse each other.
- **Nawal**, **Fouad** and **Yassin** are the witnesses, on the right. Choose a question from the menu. Their answers depend on what you have found, and each witness carries one idea from your topic.

In the Tutorial you also choose questions from a menu when talking to suspects. [Watch Samir answer a question about the crash upstairs (MP4, 23 s)](media/samir.mp4).

![Samir Dawoud beside his reply, with the available question and the Leave option below](media/samir.jpg)

#### Reviewing evidence

Press **Tab** to open the evidence board. New evidence is pinned for you. Drag a card to put it anywhere, and pull a string from its pin to another pin to connect the two. The strings are your own notes: the game does not judge them. Choose **Accuse** when you are ready.

| Action | Keyboard | Gamepad |
| --- | --- | --- |
| Choose a card | Arrow keys | D-pad |
| Tie a string | Enter | A |
| Move a card | M | X |
| Mark a contradiction between two cards | C | Y |
| Cut a string | Delete | RB |
| Pin a portrait or a line you overheard | P | LB |

![The evidence board with notes and two portraits pinned to it, joined by red strings](media/evidence-board.jpg)

### 4. The accusation

You have one accusation. Choose a suspect, then explain in your own words how the evidence connects. The evaluator judges both your choice and your explanation. The name decides how the case ends: the right one solves it, a wrong one closes it wrongly. Your explanation gets an answer of its own. If the evaluator cannot be reached, the accusation is not used, and you can try again.

### 5. The end of the case

The case is told to its end: who the killer was, the evidence that proves it, marked where you did not find it, and what came after for the hidden pieces, Dr Fouad and the old report on the quarry. The killer's own account can be there too. Then comes what you learned: the ideas from your topic, with the ones you left unsolved marked. Enter (or A) goes on, and so does a click on the next page of a book. Where something runs by itself, a line in the corner names the key to hold. Esc (or Start) opens the pause card.

## Tutorial

The Tutorial entry starts the prologue, then asks what you want to learn, with a list of offline cases. Today it holds two: "Game Development", and "Simple Machines", on how levers, pulleys, ramps and screws trade force for distance. An offline case is a full case, with the same six puzzles, evidence and accusation as the Campaign, but it needs no model, no API key and no network, so it is the quickest way to learn the controls and the shape of a case. It has the same investigation, board, accusation and end. Everything in it is written in advance: the evaluator checks your answers against prepared content, and the suspects answer from a menu of questions instead of free talk.

![The Tutorial picker lists Game Development and Simple Machines, with Game Development highlighted](media/tutorial-picker.jpg)

- **Either suspect may be the killer.** Each new run picks Gamal or Samir at random, and the evidence, the suspects' answers and the accusation all follow that choice. Playing again may give you the other one.
- **Each case keeps its own save.** With a saved case, the Tutorial entry lists your saved cases first: choose one for its card with Continue and New case, or New case for the prologue and the full list. Choosing a case that has a save asks you to choose it again, because a new start replaces that save.
- **The accusation waits for the evidence.** Accuse opens only once you have explained away the false lead and found at least two pieces that point at the same suspect. Before that, the board says what is missing, and nothing is used up. In the accusation, only evidence you have found counts toward your explanation.
- **Coaching.** The first time each comes up, a small card explains it: examining a prop, looking at the prop under the puzzle cards, the evidence board, the witness questions that new evidence opens, and the accusation. The cards fade by themselves and never stop play.

The Egyptian Arabic, French, Spanish, Russian and Simplified Chinese text of the Tutorial's cases and of these cards is provisional, pending review by human translators.

## Language

Open Options and change Language to cycle between English, Egyptian Arabic, French, Spanish, Russian and Simplified Chinese. All of the Spanish, Russian and Simplified Chinese text is provisional, pending review by human translators. The text, the interface layout (mirrored for Arabic) and the numerals change with it (Arabic uses Eastern Arabic digits). Fixed dialogue is translated; in free conversation the suspects answer in your language, and you should write your puzzle answers in it too.

You can change the language in the main menu, or during play from the pause card (Esc). A Tutorial case follows you: when you put the pause card down, its puzzles, questions, evidence and earlier verdicts and conversations are in the new language, and your progress stays. A saved Tutorial case also goes on in the language you have chosen. What you typed yourself, and what a suspect said freely, stays as it was said.

A Campaign case exists only in the language it was written in. If you change the language during one, the menus, names, evidence and conversations follow, but the topic, the puzzles, the questions about it and its explanations keep their language. A line under Language in Options, and on the Continue card, says so. On the way to the villa you can still choose Change the topic on the pause card to have a case written in the new language.

## Tips

- Take your time in the prologue, and listen to every conversation to the end. Follow the murmur to find a table. The suspects also remember what was said at the party.
- Before you answer a puzzle, put the cards aside (Tab) and look at the prop.
- Explore every room before you commit to an answer.
- Write puzzle answers as you would explain the idea to a friend. Reciting a definition is not the aim; showing you understand it is.
- A wrong answer costs nothing. Read the explanation, then try again.
- Ask both suspects about the same event and compare what they say.
- Look at what the witnesses say alongside the evidence you have unlocked.
- Save your accusation for when the evidence connects. You only get one.

## Planned

These are not built yet:

- voice acting beyond a few lines in the opening film, the prologue and the scene at the office door;
- the investigator's first-person arms.
