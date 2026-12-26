# Freight railway prototype

A railway simulation that runs without graphics. The player builds with two tools, track and signals. Junctions, passing loops and turning loops are ways of laying track, not separate objects.

> **There are no stations or cargo yet.** Trains run between depots, and each trip is sent by hand.

![Two trains pass each other on a loop](docs/two-trains.png)

See [the game design](docs/GAME_DESIGN.md#4-railway-traffic) for the approved rules.

## Play on the desktop

On Windows, install .NET 11 and Godot 4.8 .NET, then run `Play.cmd`. It asks for the Godot executable once. `Play.cmd --trains` starts with two trains on a passing loop. `Play.cmd --loop` opens the loop without trains. `Play.cmd --crowd` sends fifty trains at once, to see how fast your computer draws a busy place. `Play.cmd --mountains` opens a [map with mountains](#build-in-hills-and-mountains) and a line over a hill. Add `low` or `tall` for another height. There is no menu for a new game yet.

To run your first train:

1. Press `B` and click twice to lay track.
2. Press `D`. Rings mark the open ends of track. Click two of them to place depots.
3. Press `B` to stop building, then click a depot and choose **New train**.
4. Add a locomotive and wagons, choose the other depot and press **Go**.

| Input | Action |
| --- | --- |
| `B` | Start or stop building. Each block has its own color while you build. |
| Left click | Choose where track starts, then where it ends. The next piece continues from there. Green can be built and red shows why not. |
| `S` | Switch between laying track and placing signals. |
| Left click with signals | Place a two-way signal. Click it again to make it one-way, to turn it round and to remove it. |
| `D` | Switch between laying track and placing depots. Click a depot to remove it. |
| Right click, `Esc` | Cancel the piece, then the tool. `Esc` then stops building. |
| Left click while not building | Open a depot or a train, to change, send, stop or remove it. |
| `Z` | Remove the latest track. Remove the signals and depots on it first. |
| Drag, wheel, `Q`, `E` | Pan, zoom and rotate. Use the middle button to pan while building. |
| `M`, `Home`, `R` | Show the whole map, reset the view, hide the railway. |
| `Space`, `1` to `4` | Pause and choose the speed. |
| `F1`, `F2`, `F4`, `F5` | Switch the paint, ambient occlusion, grain or wind off or on. Without paint there are no brush marks, patches, flowers or rubble. Turn off ambient occlusion first if the game runs slowly. |
| `F3` | Next strength of the ink outlines: full, medium, off. |
| `F6` | Switch soft light, meaning haze, the shadows of drifting clouds and the glow around lamps, off or on. |
| `F7` | Next kind of anti-aliasing: off, SMAA, MSAA 4x, both, supersampling. The game starts with both. |
| `F8` | Switch highlights on metal and glass off or on. |
| `F9` | Color the ground by the next map of the land, for example moisture or ruin. Sand is low and blue is high. The last step shows none. |
| `F10` | Preview the next map style. The map keeps its own style, which returns when you open a game. |
| `Ctrl+S`, `Ctrl+O` | Save and open. The terminal uses the same files. |

The meter above the playback buttons shows frames per second, the time for one frame and the time the graphics card needs for it.

Each lamp on a signal hangs on the side of the block it describes. Green means free. The number above a train turns orange while it waits and red after a crash or when it has no way.

## Map styles

![The same place in Autumn steppe, Cold valley and Violet desert](docs/map-styles.jpg)

Every map has one of three styles: `autumn-steppe`, `cold-valley` or `violet-desert`. The seed picks it, and the same seed always gives the same style. Choose one yourself with `world create --style cold-valley`. `world status` shows it. A style changes only colors, never the game. The desktop game starts in Autumn steppe. See the [color principles](docs/COLORS.md).

## Play from the terminal

From the repository root with .NET 11, run an example or open an interactive session.

```powershell
dotnet run --project src/Transport.CLI -- --script examples/passing-loop.rail
dotnet run --project src/Transport.CLI -- --script examples/turning-loop.rail
dotnet run --project src/Transport.CLI -- --script examples/two-trains.rail
dotnet run --project src/Transport.CLI -- --script examples/hills.rail
dotnet run --project src/Transport.CLI -- --session demo.rail.json shell
```

Type `help` for the full reference, `help signal` for a group or `help track build` for one command.

| Command | Behavior |
| --- | --- |
| `world create [--seed N] [OPTIONS]`, `world status` | Start again at tick zero or inspect the world. `--pine-crossing` starts with a railway through a forest. `--style` chooses the look of the map, otherwise the seed does. `--mountains` is `flat`, `low`, `medium` or `tall`. |
| `world save FILE`, `world load FILE` | Write or restore the current state as versioned JSON. |
| `track build X Y X2 Y2` | Lay track in whole metres. |
| `track preview X Y X2 Y2` | Check track without placing it. Shows how much it climbs and how deep it lies in a cutting or how high on a bank. |
| `land show X Y` | Show the height of the land, how steep it is and whether it is rock. |
| `track list`, `track undo` | List track or remove the latest piece. |
| `signal add X Y [--towards X2 Y2]` | Place a two-way signal, or a one-way signal for trains heading to the side of X2 Y2. |
| `signal turn X Y` | Change the nearest signal from two-way to one-way, then to the other direction, then back. |
| `signal remove X Y`, `signal list` | Remove the nearest signal or list all of them with their lights. |
| `block list` | List the blocks and the trains that occupy them. |
| `depot add X Y`, `depot remove N`, `depot list` | Place a depot at an open end of track, remove an empty one or list all. |
| `train create DEPOT` | Create an empty train in a depot. |
| `train attach N locomotive\|wagon [COUNT]`, `train detach ...` | Change a train parked in a depot. |
| `train send N DEPOT` | Send a parked train to another depot. |
| `train stop N`, `train start N` | Brake to a stop, or continue. |
| `train remove N` | Take a train off the map. |
| `train list` | Show each train, its speed and blocks, and what it waits for. |
| `route find X Y X2 Y2 [--towards X3 Y3]` | Show the shortest way for a train that only moves forward. |
| `simulation run TICKS` | Advance the clock. 20 ticks are one second. |
| `map render [X Y WIDTH]` | Draw the map. |

Use `--session FILE` before a command, shell or script to open a save and write changes on success. A failed script reports its line number, returns code 2 and leaves the session unchanged. Saves use format 9. Older formats are rejected while the game is in early development.

## Lay track

Either end of new track can lie in open ground, at the end of other track or anywhere along it. Points within 4 m of track snap to it, and to its end first. Joining track in the middle makes a junction. The game bends the new track so that it meets existing track smoothly.

- Curves need a radius of at least 30 m and track needs a length of at least 8 m.
- Track keeps 6.25 m from other track. Joined tracks may run closer within 30 m of their junction, so a branch has to curve away by then.
- `track undo` removes track in reverse order. Remove the signals and depots on it first.
- Track and signals in a block that a train occupies cannot be changed.

The limits are options of `world create`.

## Build in hills and mountains

![Mountains in Autumn steppe, Cold valley and Violet desert](docs/mountains.jpg)

About 60% of a new world is flat. The rest has hills and mountains of several kinds that blend into each other. Choose their height with `world create --mountains flat`, `low`, `medium` or `tall`. Without the option a new world has medium mountains. Pine Crossing is always flat.

You can see where you can build. **Grass can be built on and bare rock cannot.** Land is rock where it is steeper than about 30° or higher than 40 m above the plain. Lay track around it.

![A train on a line over a hill, with cuttings and banks](docs/hills.jpg)

- Track climbs at most 7%, which is 7 m on 100 m. It climbs evenly from one end of a piece to the other.
- An end in open ground lies on the land. An end that joins other track takes the height of that track.
- Between its ends, track may lie at most 6 m below or above the land. The cutting or bank appears by itself, and the land comes back when you remove the track.
- Short pieces follow the land more closely than one long piece.
- A depot stands level. Trains keep their speed on slopes for now.
- Track cannot cross other track, also not at another height. There are no tunnels or bridges yet.

The [example](examples/hills.rail) shows each refusal and runs a train over a hill. Change the limits with `--max-slope`, `--max-digging`, `--rock-height` and `--rock-slope`.

### Try other mountains

The mountain workshop is a development tool, not a part of the finished game. Start it with `Play.cmd --mountain-workshop`, followed by `low` or `tall` for another height than medium. It opens an empty world with a panel that lists the steps in which mountains are made.

- Switch a step off to see what it adds. Click its name to open its sliders. A star marks a step that differs from the game.
- Land is made again when you release a slider, first where you look. Paint changes at once.
- `C` compares your design with the game. `N` goes to other mountains and `Shift+N` to another world.
- `Ctrl+S` saves the design as a small text file and `Ctrl+O` opens one. The game itself keeps its own numbers until somebody puts new ones into the code.

Peaks that are large and close together end in a wall where a region of mountains meets the plain, because nothing rises on the plain.

## Divide track into blocks

A block is all connected track, including junctions, up to the nearest signals. A signal in the middle of a line makes two blocks. The game sets no minimum distance between signals. A signal cannot stand exactly on a junction or at an end of track.

![A passing loop with four signals. Each color is one block](docs/passing-loop.png)

A passing loop needs a signal at both ends of both tracks, as in the [example](examples/passing-loop.rail). Without them the junctions join both tracks into one block.

## Turn trains round

Trains only move forward. `route find` therefore never reverses. In the [turning loop example](examples/turning-loop.rail) a train heading right from x = 50 reaches x = 10 behind it after going round the loop.

## Run trains

A train belongs to a depot, which stands at an open end of track. Give the train a locomotive and any number of wagons, then send it to another depot. Each trip is sent by hand. The [example](examples/two-trains.rail) runs two trains past each other.

- The locomotive reaches 36 km/h in 20 seconds and stops within 50 m. Each vehicle takes up 13 m.
- A train asks for the block behind a signal at the last moment it can still brake. If the block is occupied, it stops at the signal.
- At a junction it takes the shortest way whose next block is free and occupies that block at once. If there is none, it waits before the junction.
- A block is free once the last wagon has left it. When several trains want one block, the lowest number gets it.
- If the way to the destination is gone, the train stops and reports `lost`. Use `train start` once there is a way again.
- If a block is shorter than the braking distance, a train can pass a red signal. Trains that touch have crashed. They stay on the track until you remove them.
- Trains can block each other. Remove one to clear the way.

## Check the prototype

```powershell
dotnet build -c Release
dotnet run -c Release --no-build --project tests/Transport.DeterminismTests
dotnet run -c Release --no-build --project src/Transport.CLI -- 12345
python3 tests/cli_sessions.py
```

On Linux, `tools/setup-linux.sh` installs what is needed and `tools/check-linux.sh` runs all the checks at once.

On Windows use `py -3 tests/cli_sessions.py`. Check the desktop game with `.\Play.ps1 -Smoke`. It plays through the building tools without a window and ends with `Smoke check passed`.

See [the roadmap](docs/ROADMAP.md), [the visual style](docs/VISUAL_STYLE.md) and [architecture](AGENTS.md).
