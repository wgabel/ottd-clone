# Split Main.cs

Status on 2026-12-31: **a proposal. The owner has not approved it and nothing is built.**

## What it is for

`Main` is the class that runs the Godot client. It has 1,558 lines in `Main.cs` and about 380 more in `Launch.cs`, `Loading.cs` and `WorkshopWorld.cs`, and it uses 225 other types. `Main.cs` is also the file that changes most often. The camera, the tools for building, messages and files all share the same private fields. For example, moving the camera has to clear the last place of the pointer, so that the preview of new track is drawn again. Whoever changes one part has to know all the others.

The player notices nothing. The game looks and works as before, with the same keys, messages and saves. Every step that would change something stops and goes to the owner first.

## The parts

Each part becomes a class of its own in the Godot client. `Main` creates them, connects them and passes on input.

| New class | Its one job | Gets from outside | Takes from `Main` |
| --- | --- | --- | --- |
| `Playback` | Turns real time into whole ticks | Nothing | `clock`, `fraction`, `paused`, `speed` and the arithmetic of `Elapse` |
| `Notices` | Holds the message to the player and how long it shows | Nothing | `notice`, `noticeUntil`, `Tell` |
| `ShownLand` | Knows the land in the picture with track and places, how high it is and where a line of sight meets it | The game, the land of a workshop | `Around`, `Planned`, `plots`, `growing`, `LandHeight` and the search in `OnLand` |
| `WorldView` | Places the camera and turns pixels into places | `ShownLand`, the highest and lowest land from `SceneryTiles` | `zoom`, `yaw`, `lean`, `focus`, `perspective`, the plan view, `PositionCamera`, `ZoomAt`, `Turn`, `Ground`, `Sight` |
| `TrackLaying` | Previews and lays track of every shape | `Railway` to read, `Apply`, `BuildOverlay` | `anchor`, `corner`, `raised`, `laying`, `twice`, `snapping`, `following` and all previews of track |
| `Builder` | Holds the tool of the player and passes clicks to it | `TrackLaying`, `WorldView`, `Railway` to read, `Apply`, `BuildOverlay` | `tool`, `cut`, `stroke`, `brush`, `paths`, `BuildInput`, `Take`, `PutDown` and the other tools |
| `GameFiles` | Asks for a file, saves the game and writes reports | The game, `Notices` | `files`, `AskForFile`, `SaveGame`, `WriteReport` |

`Main` keeps the current game, `Assemble`, `Refresh`, `_Process`, the order in which input is offered, cards and the options of the picture. It should end at about 500 lines, which is an estimate.

`Launch.cs`, `Loading.cs` and `WorkshopWorld.cs` stay parts of `Main` in this plan. They only call the new classes. Workshops could follow later.

## How the parts talk

- No new class knows `Main` or another tool window. What they need comes in through the constructor or a method.
- The game changes when another one is opened, so classes ask for it each time and never keep a `Railway`.
- Only `Apply` in `Main` sends orders. It still calls `Session.Apply`.
- `WorldView` raises `Moved` when the camera was placed. `Main` tells the scenery, the models and the builder, in the order of today.
- `Builder.Renew()` replaces the 20 places that touch `lastCursor`. It says that the preview has to be drawn again.
- There are no interfaces and no framework for passing dependencies. Each class has only one version, so they would add text and no use.

## Steps

Each step is one pull request that builds and leaves a working game. They go from small and safe to large. The owner can stop after any of them.

1. **Time, messages and one rule.** Add `Playback` and `Notices`. Add `Railway.FreeEnds`, the open ends of track without a depot, which `Main.cs` works out in two places today. Print them in the CLI with `depot ends`, because each query needs one there.
2. **The land.** Add `ShownLand`. The worker that plans the next look of the city moves with it.
3. **The camera.** Add `WorldView`. This is the riskiest step for the picture, because the plan view, perspective and shadows depend on each other.
4. **Track.** Add `TrackLaying`, still called from `Main`.
5. **The other tools.** Add `Builder` with signals, depots, freight yards, removal and the brushes for land. This is the riskiest step for input.
6. **Files.** Add `GameFiles`. Update the numbers in [the coding standards](../../CODING_STANDARDS.md) and the list of files in AGENTS.md.

Code is moved first and only then made simpler, in separate commits. That way a reviewer can see that a move changed nothing.

## What must stay the same

- **The order of input.** Choosing a card comes first, then the workshop, time, building, windows and the camera.
- **A held button** belongs to the camera until it goes up, also above panels. The land stays still while the left button removes track or shapes land.
- **Escape and the right button** go back one step each: the corner of a curve, the piece that was begun, then the tool.
- **What a tool forgets.** Taking a tool clears the piece that was begun and its height. Undo clears the piece and keeps the height.
- **The first tool** of a session widens a close view to 230 m, once.
- **The plan view** lets nobody build and brings perspective back afterwards.
- **Paused time** still updates the windows, and a frame never makes up for more than a quarter of a second.

## How to check it

The project has no tests, and a successful build does not show that input and pictures are the same. The owner decides about each of these.

1. **Compare pictures, recommended for every step.** Draw the same map before and after with the options of `Launch.cs`: the usual view, `--overview`, `--plan`, `--tool track` and `--look comic`. Then compare the pixels. First draw the old version twice, to see whether two runs are the same at all. A round of 3 or 4 pictures takes about two minutes. Nothing is saved in the repository.
2. **Play for five minutes, recommended after steps 3 and 5.** Only a person can judge how dragging, zooming and building feel. The list above says what to try.

Saves need no comparison after most steps, because the engine does not change. Step 1 adds one query to it that changes nothing.

## Not part of this

New features, other looks, other keys, namespaces for the client, `Railway`, `Session` and the other large classes.

## Decisions for the owner

| Question | Recommendation |
| --- | --- |
| Go through all six steps, or only the first? | Approve all, and merge them one by one |
| Compare pictures in each step? | Yes |
| When? | While no other large change of the client is open, because both would touch `Main.cs` |
