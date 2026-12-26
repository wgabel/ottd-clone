# Agent skills

The 13 imported skill directories are pinned in [the source manifest](agent-skill-sources.json). Preserve their supporting files, executable modes and licenses in .agents/vendor-licenses and find-skills/LICENSE. The five transport-* skills are local guidance inspired by Loomwork's motion, interface review, visual direction, polish and design system workflows. They use this repository's requirements.

Read the relevant .agents/skills/<name>/SKILL.md and its task-specific references. These resources are development aids. They do not ship with the game. No native hooks are installed. Optional Impeccable live tools require a compatible external binary. Review optional scripts before execution.

| Task | Skills |
| --- | --- |
| New behavior or architectural change | brainstorming, writing-plans, executing-plans |
| Generation, geometry, saves or regressions | property-based-testing, test-driven-development, systematic-debugging |
| Review and handoff | requesting-code-review, receiving-code-review, verification-before-completion |
| Interfaces and camera | impeccable and applicable transport-* guides |
| Look of the world, models and shaders | [Visual style](VISUAL_STYLE.md) first, then transport-visual-direction and transport-polish |
| Schematic network diagrams | node-link-and-diagram-layout |
| Skill maintenance | find-skills, writing-skills |

## Review the data and presentation boundary

Use the [ownership rules](../AGENTS.md#dependency-and-ownership-rules) and [separation checks](../AGENTS.md#separation-checks) when reviewing world, simulation or client work. Report gameplay determinism, visual reproducibility and client performance separately.

## Verify the current prototype

On Linux, run everything below and the scene smoke check with one command. It takes about a minute.

```sh
tools/check-linux.sh
```

If `dotnet` or `godot` is missing, run `tools/setup-linux.sh` first. It installs the pinned versions of .NET and Godot and a software graphics driver, in about half a minute. A cloud environment can run it as its setup script, so that sessions start with everything installed. Update the versions and checksums in it when the project moves to a newer .NET or Godot.

To see the game without a graphics card, draw some frames to PNG files. This takes about a minute. Replace `--train-demo` with any arguments from `Demos.cs`.

```sh
mkdir -p /tmp/frames
xvfb-run -a -s "-screen 0 1280x720x24" godot --path src/Transport.Client.Godot --resolution 1280x720 --write-movie /tmp/frames/f.png --fixed-fps 10 --quit-after 10 -- --train-demo
```

Never judge the frame rate from these pictures, because the processor draws them. Do not pass `--import` to Godot. It is not needed and leaves `.uid` files in the project.

To run the checks one by one, work from the root with .NET 11. The tests use an executable runner. A successful build alone does not run the checks.

```sh
dotnet build -c Release
dotnet run -c Release --no-build --project tests/Transport.DeterminismTests
dotnet run -c Release --no-build --project src/Transport.CLI -- 12345
dotnet run -c Release --no-build --project src/Transport.CLI -- --script examples/passing-loop.rail
dotnet run -c Release --no-build --project src/Transport.CLI -- --script examples/turning-loop.rail
dotnet run -c Release --no-build --project src/Transport.CLI -- --script examples/two-trains.rail
dotnet run -c Release --no-build --project src/Transport.CLI -- --script examples/hills.rail
dotnet run -c Release --no-build --project src/Transport.CLI -- --script examples/lakes.rail
dotnet run -c Release --no-build --project src/Transport.CLI -- --script examples/craters.rail
dotnet run -c Release --no-build --project src/Transport.CLI -- --script examples/game.rail
dotnet run -c Release --no-build --project src/Transport.CLI -- --script examples/growing-city.rail
dotnet run -c Release --no-build --project src/Transport.CLI -- --script examples/change-line.rail
dotnet run -c Release --no-build --project src/Transport.CLI -- --script examples/curves.rail
python3 tests/cli_sessions.py
```

The CLI suite uses Python 3 standard library only. On Windows use `py -3 tests/cli_sessions.py`. It launches the Release CLI in separate processes and checks persistence, script errors, route selection and rejected saves.

Record failures with the seed and smallest reproducer. Compare the preview before construction and after demolition. The suite checks procedural scenery and line geometry. It compares individual records and independent geometric expectations. It checks track, signals, blocks and ways on small layouts worked out by hand, then on 150 random railways against slower independent calculations. Every random railway is saved and reloaded. The suite takes about a minute. It plays whole games with a simple automatic player that has up to one, two or three trains, with and without reloading. Run only those with the argument `industry`, or only the trains with `trains`. It does not measure renderer performance.

Build the Godot client separately and run the [scene smoke check](../README.md#check-the-prototype) after client changes. Verify the `Smoke check passed` marker and process exit code. The executable tests also check direct assembly dependencies. The smoke check also saves and opens a game through the shared session library.
