# Pine Crossing · freight railway prototype

![Godot Forward+ capture of the forest and a timber train](docs/pine-crossing.png)

The first desktop preview renders a static locomotive and four timber wagons inside the same seeded forest as the terminal preview. The train is a visual scale reference. Movement, construction commands and the freight economy are still planned.

## Run on Windows

Use the .NET 11 SDK and [Godot 4.8 .NET](https://godotengine.org/download/windows/). The Godot project is deliberately outside the headless solution. From the repository root, build the client and run it with your Godot .NET executable.

```powershell
$client = 'src/Transport.Client.Godot'
dotnet build $client
godot --path $client
```

If Godot is outside PATH, replace `godot` with `& 'C:\path\to\Godot_v4.8-stable_mono_win64.exe'` or import the client's project.godot in the .NET editor and press F5.

| Control | Action |
| --- | --- |
| Left drag | Pan |
| Wheel | Zoom at the pointer |
| Q / E | Rotate |
| R | Toggle the rail fixture and forest clearance |
| Home | Reset the camera |

## Check the prototype

```powershell
dotnet build -c Release
dotnet run -c Release --no-build --project tests/Transport.DeterminismTests
dotnet run -c Release --no-build --project src/Transport.CLI -- 12345
```

After building the desktop client, run `godot --headless --path src/Transport.Client.Godot -- --smoke`. The output should include `579 / 655 / 579, zoom True, reset True`. This checks scene construction and camera state. Inspect the GPU output separately.

See [the roadmap](docs/ROADMAP.md) and [architecture](AGENTS.md).
