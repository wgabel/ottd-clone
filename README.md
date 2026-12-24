# Pine Crossing · freight railway prototype

![Godot Forward+ capture of the forest and a timber train](docs/pine-crossing.png)

A locomotive pulls four timber wagons from the sawmill to the depot and pushes them back. Each vehicle follows the S bend using its own pair of bogie positions. The first train is an ordinary one: you can stop it, rebuild the track around it and run others beside it. Trains share a line by reserving track ahead of them. Cargo is visual only. The economy is still planned. The [game design](docs/GAME_DESIGN.md) describes it.

The desktop game and the terminal run the same simulation and use the same save files.

## How time works

The game advances in ticks. There are 20 ticks in a second and everything that happens, happens on a tick. At 36 km/h a train moves half a metre per tick. The desktop game runs ticks while you play and draws the trains smoothly between them. At 10x it runs 200 ticks a second instead of 20. In the terminal nothing moves until you ask for it: `simulation run 200` runs ten seconds of the game at once.

## Play from the terminal

From the repository root with .NET 11, run a scenario and reopen the same session in an interactive shell. Godot is optional.

```powershell
dotnet run --project src/Transport.CLI -- --session demo.rail.json --script examples/signals.rail
dotnet run --project src/Transport.CLI -- --session demo.rail.json shell
```

The [example](examples/signals.rail) creates a fresh world and leaves train 1 waiting at tick 360. Type these commands at the shell prompt. One signal should change to CLEAR.

```text
train list
signal list
simulation run 79
signal list
map render 0 190 420
world save "released.rail.json"
exit
```

New CLI worlds start empty. Both axes are open within signed 32-bit whole-metre coordinates. Godot starts with the Pine Crossing forest, track and train. Use `world create --pine-crossing` in the CLI for that setup. Add `--width 1200 --height 960` for a bounded map. Each dimension is optional.

```text
world create --cars 2 --loop-straight 50
track build -112 1500 112 1500
track loop 0 1502
train add
train add --at end
world status
```

Use `help world create` for track geometry, speed and dwell options. `world status` reports the active limits. A route must fit the whole train plus one tick of travel. A loop needs a safe parallel section, four bends and end margins. The required straight varies with the train and track settings.

To build from scratch, run `dotnet run --project src/Transport.CLI -- shell`. Time advances only on command. Type `help` for the full command reference with parameters, units, defaults and examples. Use `help track` for a group, `help train add` for one command or `help track preview loop` for a nested command. You can also append `--help` or `-h` to a command.

To look up a command directly from PowerShell without opening the shell, run `dotnet run --project src/Transport.CLI -- help train add`.

```text
world create --seed 12345
track build -180 200 180 200
track loop 0 198
train add
train add --at end
simulation run 360
train list
signal list
map render
world save test.json
```

| Command | Behavior |
| --- | --- |
| `world create [--seed N] [OPTIONS]`, `world status` | Reset to tick zero or inspect the current world. The default seed is 12345. |
| `world save FILE`, `world load FILE` | Write or restore the current state of the game as versioned JSON, including rules, clock, track and trains. Saving replaces the named file. |
| `track build X Y X2 Y2`, `track turnout X Y X2 Y2`, `track loop X Y` | Place track in integer metres using the same snapping and clearance rules as Godot. Extend from an open end to curve. Both ends can join existing track. |
| `track preview build X Y X2 Y2` | Check a placement without committing. Also accepts turnout and loop with their usual coordinates. |
| `track list`, `track remove N`, `track undo` | List tracks with their permanent numbers, remove any track, or remove the newest. No train may stand on it or have reserved it. |
| `route list`, `route select N`, `route next` | Inspect paths and choose the one-based route that new trains use. |
| `train add [--at start\|end] [--delay-ticks N]`, `train remove N` | Add a train at an end that is free, or remove one. See [several trains](#run-several-trains). |
| `train stop N\|all`, `train start N\|all` | Stop a train where it stands and let it continue. |
| `train assign N` | Send a train to run on the selected route, for example after a line has grown. |
| `block list` | Show each track section and which train holds it. |
| `train recall [--selected]` | Remove all trains, or only those on the railway of the selected route. |
| `simulation run TICKS` | Run the game for a number of ticks. 20 ticks are one second. |
| `train list`, `signal list` | Inspect trains and signals now. |
| `map render [X Y WIDTH]` | Draw the default view or a window centered on the given coordinates. Width is in metres. |

Use `--session FILE` before a command, shell or script to open a save and write changes on successful completion. For example, `dotnet run --project src/Transport.CLI -- --session demo.rail.json train list` reads the last saved state. Use one writer per file. Without this option, only explicit saves persist. Godot opens and writes the same files. Saves use format 6. Older formats are rejected while the game is in early development.

Scripts contain one command per line, double quotes for paths with spaces and # for comments. Use `--script -` for standard input. A failed script reports its line number and returns code 2 without committing the session. Explicit saves already issued remain on disk. A numeric seed alone prints the forest preview.

## Run several trains

`train add` puts a numbered train on the selected route. Each train reserves the track up to its next stopping place, waits if another train holds it, and frees each section once its last wagon has left. At a loop trains keep right, so trains in opposite directions take different tracks.

```powershell
dotnet run --project src/Transport.CLI -- --script examples/traffic.rail
```

The [example](examples/traffic.rail) runs three trains over two loops. `train list` explains each wait and names the train that holds the track.

- A line without a loop takes one train. The CLI refuses a second and says why.
- Leave a train length between each end of the line and its nearest loop, so that a train at the end does not block the loop.
- `next_ticks=unknown` means the next change depends on another train.
- Trains can serve [branches](examples/branch.rail) while others use the rest of the railway. Select a route, then add the train.
- A train gives way to one that has waited longer for the same track.
- Too many trains can jam a line: each waits for another and none can move. The game shows `jammed=True` and which train is in the way. Add a loop, remove a train or give one new orders. A line with K loops runs well with up to 2K + 1 trains.

## Let a railway grow

You can start with one line, add more later and join them, without removing the trains.

```powershell
dotnet run --project src/Transport.CLI -- --script examples/growing.rail
```

The [example](examples/growing.rail) stops a train, builds a loop ahead of it, lays a second line and joins the two.

1. A moving train protects only the track it stands on and the track it has reserved ahead. Everything else can be changed while it runs.
2. To build closer, stop it with `train stop 1`. It gives back the track ahead and keeps only what is under it.
3. Build. A new piece joins an open end when you point close to it. It can also end on the side of a straight, which makes a switch there.
4. `train start 1` lets it continue. It looks for the best way over the new track and keeps its old destinations. To use the longer line, choose it with `route select` and send the train there with `train assign 1`.

`track remove N` takes away any track by its number. A train that needed it looks for another way. If there is none, it waits and says so.

## Run on Windows

Use the .NET 11 SDK and [Godot 4.8 .NET](https://godotengine.org/download/windows/). The Godot project is deliberately outside the headless solution. After pulling changes in GitHub Desktop, close any running game and double-click **Play.cmd** in the repository root. It builds and starts the desktop client without PowerShell. If prompted, drag the extracted Godot .NET executable into the console and press Enter. The launcher remembers the path in `%APPDATA%\PineCrossing\editor.txt`. Set `GODOT4_MONO` to override it.

The existing `Play.ps1` launcher also supports a file picker, `-GodotPath` and `-Smoke` where PowerShell scripts are enabled.

Alternatively, build the client and launch Godot directly.

```powershell
$client = 'src/Transport.Client.Godot'
dotnet build $client
godot --path $client
```

If Godot is outside PATH, replace `godot` with `& 'C:\path\to\Godot_v4.8-stable_mono_win64.exe'` or import the client's project.godot in the .NET editor and press F5.

| Control | Action |
| --- | --- |
| Space, or the Pause button | Pause or resume |
| 1 / 2 / 3 / 4, or the speed buttons | Run at 1x, 2x, 5x or 10x speed |
| Ctrl+S / Ctrl+O, or Save and Open | Save the game or open a save from Godot or the CLI. An opened game starts paused. The game asks before it discards unsaved changes |
| Tab | Follow the next train |
| F | Toggle train follow |
| Left drag | Pan and leave follow mode outside construction |
| B | Enter or leave construction |
| Left click in construction | Pick a start, place a straight, then extend from its tangent |
| Right click / Esc | End the chain. Esc again leaves construction |
| L in construction | Preview a passing loop on a straight |
| J in construction | Pick a straight segment for a turnout |
| C in construction | Choose the next route |
| S, or the Stop train button | Stop or start the chosen train |
| G in construction | Send the chosen train over the highlighted route |
| Delete in construction | Remove the track under the pointer |
| T / Shift+T in construction | Add a train at the start or the far end of the highlighted route |
| X in construction | Recall the trains on the highlighted railway |
| Z in construction | Undo the last segment |
| Middle drag in construction | Pan |
| Wheel | Zoom around train in follow mode, otherwise at pointer |
| Q / E | Rotate |
| R | Show or hide the railway |
| M | Fit the original demo area on screen and leave follow mode |
| Home | Reset to a fixed camera |

## Explore the world

Press **B** for construction, then **M** for an overview of the original 1,200 × 960 m demo area. You can pan and build beyond it. Zoom in with the wheel over the open ground to the right of the original railway. Middle-drag to pan while building. **Home** returns to the original close-up. The first time you enter construction, the camera pulls back to give you room to lay longer track.

## Build a curve

Press **B** and zoom out. In open space, click two points at least 8 m apart. Move forward and slightly sideways for the third click. Teal means you can place the track. Red shows a rejected proposal with a reason above the map. Curves need at least 30 m radius. Right-click to finish, then move within 4 m of an open end of a line to snap to it in gold. Undoing track restores the cleared trees.

## Run your own train

In build mode, build a continuous line longer than the train (66 m is enough with the default settings). The readout shows the length of the highlighted route. Press **T** to add a train. The 65 m train runs at 36 km/h and waits three seconds before reversing at each end. Leave construction with **B** and use **Tab** to follow it.

To build next to a train, press **S** to stop it, change the track, and press **S** again to let it go. When a line has grown, press **C** until the gold line shows the route you want and **G** to send the train over it. To see a ready-made curved route, pass `-- --dispatch-demo` to Godot after the project path.

## Watch trains pass and wait

From the repository root, run `.\Play.cmd --loop` for two trains approaching a loop, or `.\Play.cmd --signals` for one that has to wait. Press **Space** to pause.

![Two timber trains passing in Godot](docs/passing-loop.png)

1. Press **B** and build a single straight segment at least 340 m long with the default settings. That leaves room for a train at each end. Leave about 25 m of clear space beside it.
2. Press **L** and hover over the straight. Move a little to either side of the rail to flip the preview. Click once to place both turnouts and the 90 m parallel section. **Z** undoes the entire loop.
3. Press **T**, then **Shift+T** to add a train at each end. Add a third with **T** once the first has left the station.

![A train waiting for another to clear the shared track](docs/loop-signals.png)

A horizontal arm and red lamp mean stop. When a train may leave the loop, the arm rises and the lamp turns green. It returns to red after the last wagon passes. The top panel says which train the followed one is waiting for. To see the same situation in the terminal, run `dotnet run --project src/Transport.CLI -- --script examples/signals.rail`.

## Add a turnout

![Selected branch in the Godot client](docs/turnout.png)

1. Press **B** and build a long straight. Try 130 m in a clearing away from the original railway.
2. Press **J**, then click near the middle of the straight. Stay at least 8 m from either segment end.
3. Move about 40 m along the track and 20 m to one side. Click when the preview turns teal. A gentle curve needs a longer straight for its switch. You can extend the new branch like any open end.
4. Press **C** to cycle between routes. The gold line and rings mark the selected path and its endpoints. Press **T** to add a train. You can add more turnouts while it runs, except where it stands or is about to go.

A branch can split again, join another line or rejoin its own. Track cannot cross other track yet. Use **L** for a complete passing loop. To open this example, pass `-- --turnout-demo` after the Godot project path. The [branch example](examples/branch.rail) runs a branch train and a main line train over one loop.

## Inspect a specific moment

Run `godot --path src/Transport.Client.Godot -- --at-tick 446` to open paused as the first train reaches the depot. Press Space to resume. In the CLI, `world create --pine-crossing` followed by `simulation run 446` shows the same moment. Its journey takes 446 ticks and the stop 60. Use `-- --open FILE` to start Godot with a saved game.

## Check the prototype

```powershell
dotnet build -c Release
dotnet run -c Release --no-build --project tests/Transport.DeterminismTests
dotnet run -c Release --no-build --project src/Transport.CLI -- 12345
dotnet run -c Release --no-build --project src/Transport.CLI -- --script examples/growing.rail
```

After configuring the Windows launcher, run `.\Play.cmd --smoke`. Alternatively, after building the desktop client, run `godot --headless --path src/Transport.Client.Godot -- --smoke`. Every check should end with `True`, including `Pause stops every tick`, `Speed controls`, `Several trains, waiting and signals`, `Stop a train, build around it and send it on` and `Save, open and reject a broken file`. The last line should read `3092 / 3163 / 3092, zoom True, reset True`. This checks scene construction and camera state. Inspect the GPU output separately.

See [the game design](docs/GAME_DESIGN.md), [the roadmap](docs/ROADMAP.md) and [architecture](AGENTS.md).
