# Split Main.cs

Status on 2026-12-31: **the owner approved all six steps and rejected the checks. All six steps are built and untested.**

## What it is for

`Main` is the class that runs the Godot client. It has 1,558 lines in `Main.cs` and about 380 more in `Launch.cs`, `Loading.cs` and `WorkshopWorld.cs`, and it uses 225 other types. `Main.cs` is also the file that changes most often. The camera, the tools for building, messages and files all share the same private fields. For example, moving the camera has to clear the last place of the pointer, so that the preview of new track is drawn again. Whoever changes one part has to know all the others.

The player notices nothing. The game looks and works as before, with the same keys, messages and saves. Every step that would change something stops and goes to the owner first.

## The parts

Each part becomes a class of its own in the Godot client. `Main` creates them, connects them and passes on input.

| New class | Its one job | Gets from outside | Takes from `Main` |
| --- | --- | --- | --- |
| `Playback` | Turns real time into whole ticks | Nothing | `clock`, `fraction`, `paused`, `speed` and the arithmetic of `Elapse` |
| `Notices` | Holds the message to the player and how long it shows | Nothing | `notice`, `noticeUntil`, `Tell` |
| `ShownLand` | Knows the shape of the land in the picture | The land of the rules or of a workshop, track, what stands on the land | `LandHeight` and the search in `OnLand` |
| `CityLook` | Plans how the city looks as it grows | The game, `ShownRoads` | `Planned`, `growing` |
| `ShownRoads` | Holds the roads that can be seen | The game | `roads` |
| `ShownPlaces` | Gathers what stands on the land | The game, the land in the picture, `ShownRoads`, `CityLook` | `Around`, `plots` |
| `WorldCamera` | Places the camera | `ShownLand`, the highest and lowest land from `SceneryTiles` | `zoom`, `yaw`, `lean`, `focus`, `perspective`, `PositionCamera`, `Face` |
| `CameraSteering` | Moves the camera the way the player drags | `WorldCamera`, `Pointing`, `ShownLand`, `PlanSwitch` | `pivot`, `grabbed`, `DragCamera`, `ZoomAt`, `Turn` |
| `Sunlight` | Fits the shadows of the sun to the picture | `WorldCamera` | `sun` |
| `Pointing` | Finds what is under a point on the screen | `WorldCamera`, `ShownLand`, track | `Ground`, `Sight`, `OnLand`, `OnRails`, `GroundPoint` |
| `PlanSwitch` | Moves between the usual view and the plan view | `WorldCamera`, `Pointing` | `planned`, `swing`, `perspectiveLater`, `TogglePlan`, `Swing` |
| `BegunTrack` | Remembers the piece of track that was begun | Nothing | `anchor`, `corner`, `raised`, `laying`, `twice`, `snapping`, `following` |
| `TrackPreview` | Shows how a piece would lie | `BegunTrack`, `Railway` to read, `BuildOverlay` | All previews of track |
| `TrackOrders` | Turns clicks into orders for track | `BegunTrack`, `Railway` to read, `Apply` | `ClickTrack` |
| `ToolHand` | Holds the tool of the player | The tools as `ITool`, `Pointing`, `BuildOverlay` | `tool`, `BuildInput`, `Take`, `PutDown` |
| `SignalTool`, `DepotTool`, `YardTool`, `RemovalTool`, `BrushTool` | Each is one tool: what it shows and what a click does | `Railway` to read, `Apply`, `BuildOverlay` | `paths`, `cut`, `stroke`, `brush` and the methods of each tool |
| `FileWindow` | Asks the player for a file | Nothing | `files`, `AskForFile` |
| `GameStore` | Keeps games in files | The game, how to tell the player something | `SaveGame` and the reading in `ReadGame` |
| `ReportWriter` | Writes a report about a problem | The game, what the player sees, how to tell them something | `WriteReport` |

The owner approved on 2026-12-31 that no class mixes jobs. The first version of this table had `WorldView`, `TrackLaying`, `Builder` and `GameFiles`, which did.

`Main` keeps the current game, `Assemble`, `Refresh`, `_Process`, the order in which input is offered, cards and the options of the picture. It was estimated to end at about 500 lines and has 854 after the last step.

`Launch.cs`, `Loading.cs` and `WorkshopWorld.cs` stay parts of `Main` in this plan. They only call the new classes. Workshops could follow later.

## How the parts talk

- No new class knows `Main` or another tool window. What they need comes in through the constructor or a method.
- The game changes when another one is opened, so classes ask for it each time and never keep a `Railway`.
- Only `Apply` in `Main` sends orders. It still calls `Session.Apply`.
- `WorldCamera` raises `Moved` before the camera is placed and `Placed` after it. `Main` tells the scenery, the models, the preview of the tool and `Sunlight`, in the order of today.
- `ToolHand.Renew()` replaces the places that touched `lastCursor`. It says that the preview has to be drawn again.
- There are no interfaces and no framework for passing dependencies. Each class has only one version, so they would add text and no use.

The tools are an exception to the last point. There are several of them, and `Main` asks in many places which one the player holds. With one common interface, `ToolHand` passes the pointer and clicks to whichever tool it holds, and a new tool is a new class. This is the pattern called strategy. The owner approved it on 2026-12-31.

## Steps

Each step is one pull request that builds and leaves a working game. They go from small and safe to large. The owner can stop after any of them.

1. **Time, messages and one rule.** Add `Playback` and `Notices`. Add `Railway.FreeEnds`, the open ends of track without a depot, which `Main.cs` works out in two places today. Print them in the CLI with `depot ends`, because each query needs one there.
2. **The land, roads, the city and places.** Add `ShownLand`, `ShownRoads`, `CityLook` with the worker that plans the next look of the city, and `ShownPlaces`. The first version had all of this in `ShownLand`. The owner rejected that on 2026-12-31, because the land must not control actors.
3. **The camera.** Add `WorldCamera`, `Pointing`, `CameraSteering`, `PlanSwitch` and `Sunlight`. The review of responsibilities added `CameraSteering` and `Sunlight` to the approved list. This is the riskiest step for the picture, because the plan view, perspective and shadows depend on each other.
4. **Track.** Add `BegunTrack`, `TrackPreview` and `TrackOrders`, still called from `Main`.
5. **The other tools.** Add `ToolHand` and one class for each tool, all behind the interface `ITool`. `TrackTool` joins the three classes for track. This is the riskiest step for input.
6. **Files.** Add `FileWindow`, `GameStore` and `ReportWriter`. Update the numbers in [the coding standards](../../CODING_STANDARDS.md) and the list of files in AGENTS.md.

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

The owner decided on 2026-12-31 that nothing is checked. Agents only build the code and read their changes again. They do not run the game, draw pictures or compare saves, and each pull request says that its step is untested. The list above says what could have broken if something behaves differently.

## Not part of this

New features, other looks, other keys, namespaces for the client, `Railway`, `Session` and the other large classes.

## When

One step after another, each merged before the next begins. It is best while no other large change of the client is open, because both would touch `Main.cs`.
