# Pine Crossing · freight railway prototype

![Godot Forward+ capture of the forest and a timber train](docs/pine-crossing.png)

A locomotive pulls four timber wagons from the sawmill to the depot and pushes them back. Both clients read the same schedule. Each vehicle follows the S bend using its own pair of bogie positions. The 180 m journey takes 18 seconds at 36 km/h, with a 3 second stop at each end. The preview opens at 9 seconds with the train centered. Cargo is visual only. Track construction, reservations and the freight economy are still planned.

## Run on Windows

Use the .NET 11 SDK and [Godot 4.8 .NET](https://godotengine.org/download/windows/). The Godot project is deliberately outside the headless solution. From the repository root, run the launcher in PowerShell.

```powershell
.\Play.ps1
```

It builds the current checkout. If Godot is missing from PATH, select the Godot .NET executable in the file picker. The launcher remembers it under the ignored client .godot directory. Use `-GodotPath` to change it or `-Smoke` for automated verification after setup.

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
| Left drag | Pan and leave follow mode |
| Wheel | Zoom around train in follow mode, otherwise at pointer |
| Q / E | Rotate |
| R | Toggle the rail fixture and forest clearance |
| Home | Reset to a fixed camera |

## Inspect a specific moment

Use `--at-ms 7000` for the curve in the screenshot. Run `godot --path src/Transport.Client.Godot -- --at-ms 18000` to open paused at the depot. Press Space to resume. The CLI accepts the same elapsed milliseconds. At 18000 the train centre is 234000 mm from the west end and departure is 3000 ms away. Hiding the rail changes only the display.

## Check the prototype

```powershell
dotnet build -c Release
dotnet run -c Release --no-build --project tests/Transport.DeterminismTests
dotnet run -c Release --no-build --project src/Transport.CLI -- 12345
dotnet run -c Release --no-build --project src/Transport.CLI -- --train 18000
```

After building the desktop client, run `godot --headless --path src/Transport.Client.Godot -- --smoke`. The output should include `Train arrival and return True` and `584 / 655 / 584, zoom True, reset True`. This checks scene construction and camera state. Inspect the GPU output separately.

See [the roadmap](docs/ROADMAP.md) and [architecture](AGENTS.md).
