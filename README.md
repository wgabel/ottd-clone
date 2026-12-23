# Pine Crossing · freight railway prototype

![Godot Forward+ capture of the forest and a timber train](docs/pine-crossing.png)

A locomotive pulls four timber wagons from the sawmill to the depot and pushes them back. Both clients read the same schedule. Each vehicle follows the S bend using its own pair of bogie positions. The 180 m journey takes 18 seconds at 36 km/h, with a 3 second stop at each end. The preview opens at 9 seconds with the train centered. Cargo is visual only. Build straight and curved track alongside the running shuttle. Godot construction lasts until you quit. CLI sessions can be saved. You can dispatch a single train on your own track or a pair on a passing loop. In the CLI, several numbered trains can share a line with block reservations. The freight economy is still planned.

## Play from the terminal

From the repository root with .NET 11, run a scenario and reopen the same session in an interactive shell. Godot is optional.

```powershell
dotnet run --project src/Transport.CLI -- --session demo.rail.json --script examples/signals.rail
dotnet run --project src/Transport.CLI -- --session demo.rail.json shell
```

The [example](examples/signals.rail) creates a fresh world and leaves red waiting at 18,000 ms. Type these commands at the shell prompt. Two signals should change to CLEAR.

```text
train list
signal list
simulation advance 4750
signal list
map render 0 210 420
world save "released.rail.json"
exit
```

New CLI worlds start empty. Both axes are open within signed 32-bit whole-metre coordinates. Godot starts with the Pine Crossing scenery and timber shuttle. Use `world create --pine-crossing` in the CLI for that setup. Add `--width 1200 --height 960` only if you want the old centered test boundaries. Each dimension is optional.

```text
world create --cars 2 --loop-straight 50
track build -80 1500 80 1500
track loop 0 1502
train dispatch --pair
world status
```

Use `help world create` for track geometry, speed and dwell options. `world status` reports the active limits. A route must fit the whole train plus one millisecond of travel. A loop needs a safe parallel section, four bends and end margins. The required straight varies with the train and track settings. Version 2 saves include these settings. Version 1 saves replay with their original bounded map, timber line and fixed layout.

To build from scratch, run `dotnet run --project src/Transport.CLI -- shell`. Time advances only on command. Type `help` for the full command reference with parameters, units, defaults and examples. Use `help track` for a group, `help train dispatch` for one command or `help track preview loop` for a nested command. You can also append `--help` or `-h` to a command.

To look up a command directly from PowerShell without opening the shell, run `dotnet run --project src/Transport.CLI -- help train dispatch`.

```text
world create --seed 12345
track build -180 200 180 200
track loop 0 202
train dispatch --pair
simulation advance 18000
train list
signal list
map render
world save test.json
```

| Command | Behavior |
| --- | --- |
| `world create [--seed N] [OPTIONS]`, `world status` | Reset to tick zero or inspect the current world. The default seed is 12345. |
| `world save FILE`, `world load FILE` | Write or restore the current state of the game as versioned JSON, including rules, clock, track and trains. Saving replaces the named file. |
| `track build X Y X2 Y2`, `track turnout X Y X2 Y2`, `track loop X Y` | Place track in integer metres using the same snapping and clearance rules as Godot. Extend from an open end to curve. |
| `track preview build X Y X2 Y2` | Check a placement without committing. Also accepts turnout and loop with their usual coordinates. |
| `track list`, `track undo` | List segments or remove the last edit if the track is free. |
| `route list`, `route select N`, `route next` | Inspect paths and choose a one-based route before dispatch. |
| `train add [--at start\|end] [--delay-ms N]`, `train remove N` | Run any number of trains the selected line can hold. See [several trains](#run-several-trains). |
| `block list` | Show each track section used by numbered trains and which train holds it. |
| `train dispatch [--pair [--delay-ms N]]`, `train recall` | Send a single train or a pair on a standalone loop. The optional delay applies to blue. Recall removes player services. |
| `simulation advance MS`, `train list`, `signal list` | Advance by a nonnegative number of milliseconds or inspect current state. |
| `map render [X Y WIDTH]` | Draw the default view or a window centered on the given coordinates. Width is in metres. |

Use `--session FILE` before a command, shell or script to open a save and write changes on successful completion. For example, `dotnet run --project src/Transport.CLI -- --session demo.rail.json train list` reads the last saved state. Use one writer per file. Without this option, only explicit saves persist. Godot cannot yet load CLI saves, although the session code is now in a library it can use. Saves use format 4. Older formats are rejected while the game is in early development.

Scripts contain one command per line, double quotes for paths with spaces and # for comments. Use `--script -` for standard input. A failed script reports its line number and returns code 2 without committing the session. Explicit saves already issued remain on disk. Existing numeric seeds and preset snapshot flags still work separately.

## Run several trains

`train dispatch` runs one train, or two on a single loop. `train add` puts numbered trains on a main line with any number of passing loops. Each train reserves the track up to its next stopping place, waits if another train holds it, and frees each section once its last wagon has left. CLI only for now.

```powershell
dotnet run --project src/Transport.CLI -- --script examples/traffic.rail
```

The [example](examples/traffic.rail) runs three trains over two loops. At 30,000 ms `train list` explains each wait, for example `reason="loop1-loop2 held by train 1"`.

- A line without a loop takes one train. With K loops it takes 2K + 1, which leaves one free place so the trains cannot block each other for good. The CLI rejects one more and says why.
- A train that cannot enter yet is `Queued` and has no position. `next_ms=unknown` means the next change depends on another train.
- Leave at least a train length between each end of the line and its nearest loop. Branches are not supported.
- Recall or remove the trains before editing their line. Other lines stay editable.
- Trains are simulated every millisecond. Advancing by days takes a while. Loading a save does not depend on how long you have played.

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
| Space | Pause or resume playback |
| F | Toggle train follow |
| Left drag | Pan and leave follow mode outside construction |
| B | Enter or leave construction |
| Left click in construction | Pick a start, place a straight, then extend from its tangent |
| Right click / Esc | End the chain. Esc again leaves construction |
| L in construction | Preview a passing loop on a straight |
| Shift+P in construction | Dispatch the pair with an eight-second delay for blue at each departure |
| P in construction | Dispatch two opposing trains on a selected standalone loop |
| J in construction | Pick a straight segment for a turnout |
| C in construction | Cycle through routes while the extra train is recalled |
| T | Dispatch on the highlighted route in construction mode, or recall all player trains |
| Z in construction | Undo the last segment |
| Middle drag in construction | Pan |
| Wheel | Zoom around train in follow mode, otherwise at pointer |
| Q / E | Rotate |
| R | Toggle the rail fixture and forest clearance |
| M | Fit the original demo area on screen and leave follow mode |
| Home | Reset to a fixed camera |

## Explore the world

Press **B** for construction, then **M** for an overview of the original 1,200 × 960 m demo area. You can pan and build beyond it. Zoom in with the wheel over the open ground to the right of the original railway. Middle-drag to pan while building. **Home** returns to the original close-up. The first time you enter construction, the camera pulls back to give you room to lay longer track.

## Build a curve

Press **B** and zoom out. In open space away from the shuttle, click two points at least 8 m apart. Move forward and slightly sideways for the third click. Teal means you can place the track. Red shows a rejected proposal with a reason above the map. Curves need at least 30 m radius. Right-click to finish, then move within 4 m of an open end of your own line to snap to it in gold. Undoing track restores the cleared trees.

## Run your own train

In build mode, build a continuous line longer than the train (66 m is enough with the default settings). The readout shows the length of the highlighted route. Press **T** to dispatch a second train and follow it. The 65 m train runs at 36 km/h and waits three seconds before reversing at each end. Space pauses both services.

Press **T** again to recall your train. You can extend a running line, but the train keeps its original route until you recall and dispatch it again. Undo stops at track in use. The original timber shuttle stays on its own line.

To try a ready-made curved route, pass `-- --dispatch-demo` to Godot after the project path. For a text snapshot of the same route 1.5 seconds after dispatch, run `dotnet run --project src/Transport.CLI -- --built-train 1500`.

## Watch two trains pass

From the repository root, run `.\Play.cmd --loop` for a ready-made example. The camera follows the red train as it approaches the blue one. Press **Space** to pause.

![Red and blue timber trains passing in Godot](docs/passing-loop.png)

1. Press **B** and build a single straight segment at least 182 m long with the default settings. Leave about 25 m of clear space beside it.
2. Press **L** and hover over the straight. Move a little to either side of the rail to flip the preview. Click once to place both turnouts and the 90 m parallel section. **Z** undoes the entire loop.
3. Press **P** while the loop is selected. The red train uses the detour and the blue train takes the straight. **T** recalls both.

The loop is centered on the segment. Paired dispatch requires a standalone straight so that trains meet in the middle on every trip. The first train to arrive waits inside the loop until the other train has cleared the shared approach. For longer chains, use **C** and **T** to run a single train. The two approach blocks use a fixed pair of routes. General network reservations are still planned.

Run `dotnet run --project src/Transport.CLI -- --loop 15000` to print both positions 15 seconds after dispatch.

## Watch a train wait at a signal

Run `.\Play.cmd --signals` to open a ready-made loop shortly before the blue train arrives. For your own loop, use **Shift+P** instead of **P**. This adds eight seconds to each blue departure. **T** recalls both trains.

![Red train waiting for blue to clear the shared track](docs/loop-signals.png)

A horizontal arm and red lamp mean stop. Once both trains are fully inside their separate tracks, the two exit arms rise and their lamps turn green. Each returns to red after the last wagon passes. The top panel names the waiting train and counts down to release.

Compare `dotnet run --project src/Transport.CLI -- --signals 18000` and `dotnet run --project src/Transport.CLI -- --signals 22750`. Red has 4,750 ms left to wait at the first tick. At the second, both trains can leave in opposite directions.

## Add a turnout

![Selected branch in the Godot client](docs/turnout.png)

1. Press **B** and build a long straight of your own. Try 130 m in a clearing away from the original railway.
2. Press **J**, then click near the middle of the straight. Stay at least 8 m from either segment end.
3. Move about 40 m along the track and 20 m to one side. Click when the preview turns teal. The first 30 m of the curve must diverge by at least 6.25 m. You can extend the new branch like any open end.
4. Press **C** to cycle between routes. The gold line and rings mark the selected path and its endpoints. Press **T** to dispatch. Recall with **T** before changing routes or adding another turnout.

Branches start on straight sections of player-built main lines. Manually placed branches cannot yet split again or rejoin another track. Use **L** for a complete passing loop. To open this example, pass `-- --turnout-demo` after the Godot project path. Compare the train at the same tick on each route in the CLI.

```powershell
dotnet run --project src/Transport.CLI -- --through 4700
dotnet run --project src/Transport.CLI -- --branch 4700
```

## Inspect a specific moment

Use `--at-ms 7000` for the curve in the screenshot. Run `godot --path src/Transport.Client.Godot -- --at-ms 18000` to open paused at the depot. Press Space to resume. The CLI accepts the same elapsed milliseconds. At 18000 the train centre is 234000 mm from the west end and departure is 3000 ms away. Hiding the rail changes only the display.

## Check the prototype

```powershell
dotnet build -c Release
dotnet run -c Release --no-build --project tests/Transport.DeterminismTests
dotnet run -c Release --no-build --project src/Transport.CLI -- 12345
dotnet run -c Release --no-build --project src/Transport.CLI -- --train 18000
```

After configuring the Windows launcher, run `.\Play.cmd --smoke`. Alternatively, after building the desktop client, run `godot --headless --path src/Transport.Client.Godot -- --smoke`. The output should include `Signal stop and release True`, `Passing loop and opposing trains True`, `Built line dispatch True`, `Construction and undo True`, `Turnout selection and dispatch True`, `Train arrival and return True`, `Map overview and long track True` and `3092 / 3163 / 3092, zoom True, reset True`. This checks scene construction and camera state. Inspect the GPU output separately.

See [the roadmap](docs/ROADMAP.md) and [architecture](AGENTS.md).
