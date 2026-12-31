# Move the workshops out of Main

Status on 2026-12-31: **a proposal. The owner asked for this plan and has not approved it. No code is written.**

## What it is for

The workshops for mountains, craters and tears are development tools. Each shows an empty world with a panel of sliders, and the land follows the sliders. The game uses only the numbers that were chosen there. They start with `--mountain-workshop`, `--crater-workshop` or `--tear-workshop`, and only in debug builds.

[The split of `Main.cs`](2026-12-31-split-main.md) left them inside `Main`. They are 131 lines in `WorkshopWorld.cs`, which is another part of the same class. So the class that runs the game also holds the design files, the search for places and the gray relief of a tool that players never see.

The class `Workshop` has two jobs as well. It holds the design and draws the panel for it.

Nothing changes for the player or in the workshops. Keys, buttons, messages, files and pictures stay the same.

## The parts

| Class | Its one job | What it knows about | Pattern | Takes over |
| --- | --- | --- | --- | --- |
| `Draft` | Remembers the design that is being worked on | `WorkshopKind` | Observer: it raises `Changed` | `Design`, `Seen`, `Compare` and `Use` from `Workshop` |
| `Workshop` | Shows the design with its controls | `Draft` | Observer: it raises an event for each button, as today | Keeps only the panel |
| `DesignStore` | Keeps designs in files | `Draft`, how to tell the player something | None needed. It is the twin of `GameStore` | `SaveDesign`, `OpenDesign` |
| `DesignedLand` | Puts the land of the design into the picture | `Draft`, `ShownLand`, `WorldCamera`, the empty world, the paint of rock | None needed | `Reshape`, `gray`, `ToggleGray` |
| `PlaceSearch` | Finds the next place worth seeing | `Draft`, the land in the picture, the seed | None needed. It calculates and changes nothing else | `place`, `tear` and the search in `NextPlace` |
| `WorkshopVisit` | Runs one visit to a workshop | The classes above, `FileWindow` | Facade: `Main` talks to it alone | `OpenWorkshop`, `CloseWorkshop`, `NextSeed`, `WorkshopInput` |

`Main` holds one `WorkshopVisit`, or none during a game. It still starts the empty world, moves the camera to the place that was found and hides the bars, because those belong to `Main`. The visit asks for them through functions that it gets when it is made. It does not know `Main`.

`Main` also asks in a few places whether a workshop is open: for the widest view, the line of help, the label for paused time, the outlines and the file window. These questions stay, and they ask the visit. A common interface for "game" and "workshop" would be the strategy pattern again. I advise against it, because there are only two cases and a handful of short questions.

`WorkshopWorld.cs` goes away.

## What it brings

`Main` has 1,233 lines in four files. About 110 of them would leave, which is an estimate. `Main.cs` itself stays at about 850 lines, because the workshops are in a file of their own already. The gain is that the game and its development tools no longer share private data.

To make `Main.cs` itself shorter, its cards and the options of the picture would have to move. That is not part of this plan.

## The work

One pull request with two commits, because the whole change is small:

1. Move `Draft`, `DesignStore`, `DesignedLand` and `PlaceSearch` out.
2. Add `WorkshopVisit`, remove `WorkshopWorld.cs` and update the list of files in AGENTS.md and the numbers in [the coding standards](../../CODING_STANDARDS.md).

## What must stay the same

- **Another seed** keeps the panel, the design and the gray relief, and goes to the first place of the new world.
- **Another place** visits the same places in the same order as today for each seed.
- **Changing a number** leaves the camera where it is. Only switching between ranges and craters in the tear workshop moves it.
- **Comparing** shows the mountains of the game and keeps the design of the player. Saving writes that design, not the one it is compared with.
- **Keys.** C compares, G shows gray land and N goes on. The keys for building do nothing. Ctrl+S and Ctrl+O save and open designs.
- **Closing** brings back the bars, the usual paint of rock, the land of the rules and the file window for games.
- **A damaged file** gives a message and changes nothing.

## Checks and a lab

- **Checks.** I assume the same as for the last plan: agents only build the code and read their changes again. The pull request says that it is untested.
- **Lab.** I suggest none. A lab answers a question about a feature or a look, and this plan changes neither.

## What the owner decides

1. Whether to do this at all, given how little shorter `Main.cs` gets. I recommend it, because it is small and touches the game itself only where games start, files open and the picture asks for a workshop.
2. Whether it may go without a lab.
