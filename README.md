# Freight railway prototype

A railway simulation that runs without graphics. The player builds with two tools, track and signals. Junctions, passing loops and turning loops are ways of laying track, not separate objects.

> **This version has no trains and no desktop client.** The traffic model is being replaced in stages. This is stage 1, with track, signals and blocks. Trains, depots and stations come next, then the Godot client. The client in `src/Transport.Client.Godot` still expects the former model and does not build here. The earlier playable version is on `main` until trains work again.

See [the game design](docs/GAME_DESIGN.md#4-railway-traffic) for the approved rules.

## Play from the terminal

From the repository root with .NET 11, run an example or open an interactive session.

```powershell
dotnet run --project src/Transport.CLI -- --script examples/passing-loop.rail
dotnet run --project src/Transport.CLI -- --script examples/turning-loop.rail
dotnet run --project src/Transport.CLI -- --session demo.rail.json shell
```

Type `help` for the full reference, `help signal` for a group or `help track build` for one command.

| Command | Behavior |
| --- | --- |
| `world create [--seed N] [OPTIONS]`, `world status` | Start again at tick zero or inspect the world. `--pine-crossing` starts with a railway through a forest. |
| `world save FILE`, `world load FILE` | Write or restore the current state as versioned JSON. |
| `track build X Y X2 Y2` | Lay track in whole metres. |
| `track preview X Y X2 Y2` | Check track without placing it. |
| `track list`, `track undo` | List track or remove the latest piece. |
| `signal add X Y [--towards X2 Y2]` | Place a two-way signal, or a one-way signal for trains heading to the side of X2 Y2. |
| `signal remove X Y`, `signal list` | Remove the nearest signal or list all of them. |
| `block list` | List the blocks that track and signals make. |
| `route find X Y X2 Y2 [--towards X3 Y3]` | Show the shortest way for a train that only moves forward. |
| `simulation run TICKS` | Advance the clock. 20 ticks are one second. |
| `map render [X Y WIDTH]` | Draw the map. |

Use `--session FILE` before a command, shell or script to open a save and write changes on success. A failed script reports its line number, returns code 2 and leaves the session unchanged. Saves use format 6. Older formats are rejected while the game is in early development.

## Lay track

Either end of new track can lie in open ground, at the end of other track or anywhere along it. Points within 4 m of track snap to it, and to its end first. Joining track in the middle makes a junction. The game bends the new track so that it meets existing track smoothly.

- Curves need a radius of at least 30 m and track needs a length of at least 8 m.
- Track keeps 6.25 m from other track. Joined tracks may run closer within 30 m of their junction, so a branch has to curve away by then.
- `track undo` removes track in reverse order. Remove the signals on it first.

The limits are options of `world create`.

## Divide track into blocks

A block is all connected track, including junctions, up to the nearest signals. A signal in the middle of a line makes two blocks. The game sets no minimum distance between signals. A signal cannot stand exactly on a junction or at an end of track.

A passing loop needs a signal at both ends of both tracks, as in the [example](examples/passing-loop.rail). Without them the junctions join both tracks into one block.

## Turn trains round

Trains only move forward. `route find` therefore never reverses. In the [turning loop example](examples/turning-loop.rail) a train heading right from x = 50 reaches x = 10 behind it after going round the loop.

## Check the prototype

```powershell
dotnet build -c Release
dotnet run -c Release --no-build --project tests/Transport.DeterminismTests
dotnet run -c Release --no-build --project src/Transport.CLI -- 12345
python3 tests/cli_sessions.py
```

On Windows use `py -3 tests/cli_sessions.py`.

See [the roadmap](docs/ROADMAP.md) and [architecture](AGENTS.md).
