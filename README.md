# Pine Crossing · freight railway prototype

![Godot Forward+ capture of the forest and a timber train](docs/pine-crossing.png)

A locomotive pulls four timber wagons from the sawmill to the depot and pushes them back. Both clients read the same schedule. Each vehicle follows the S bend using its own pair of bogie positions. The 180 m journey takes 18 seconds at 36 km/h, with a 3 second stop at each end. The preview opens at 9 seconds with the train centered. Cargo is visual only. Build straight and curved track alongside the running shuttle. New track lasts until you quit. Routing trains onto it, reservations and the freight economy are still planned.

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
| Z in construction | Undo the last segment |
| Middle drag in construction | Pan |
| Wheel | Zoom around train in follow mode, otherwise at pointer |
| Q / E | Rotate |
| R | Toggle the rail fixture and forest clearance |
| Home | Reset to a fixed camera |

## Build a curve

Press **B** and zoom out. In open space away from the shuttle, click two points at least 8 m apart. Move forward and slightly sideways for the third click. Teal means you can place the track. Red shows a rejected proposal with a reason above the map. Curves need at least 30 m radius. Right-click to finish, then move within 4 m of an open end of your own line to snap to it in gold. Undoing track restores the cleared trees.

## Inspect a specific moment

Use `--at-ms 7000` for the curve in the screenshot. Run `godot --path src/Transport.Client.Godot -- --at-ms 18000` to open paused at the depot. Press Space to resume. The CLI accepts the same elapsed milliseconds. At 18000 the train centre is 234000 mm from the west end and departure is 3000 ms away. Hiding the rail changes only the display.

## Check the prototype

```powershell
dotnet build -c Release
dotnet run -c Release --no-build --project tests/Transport.DeterminismTests
dotnet run -c Release --no-build --project src/Transport.CLI -- 12345
dotnet run -c Release --no-build --project src/Transport.CLI -- --train 18000
```

After configuring the Windows launcher, run `.\Play.cmd --smoke`. Alternatively, after building the desktop client, run `godot --headless --path src/Transport.Client.Godot -- --smoke`. The output should include `Construction and undo True`, `Train arrival and return True` and `584 / 655 / 584, zoom True, reset True`. This checks scene construction and camera state. Inspect the GPU output separately.

See [the roadmap](docs/ROADMAP.md) and [architecture](AGENTS.md).
