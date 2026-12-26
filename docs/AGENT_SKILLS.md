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

Run from the root with .NET 11. The tests use an executable runner. A successful build alone does not run the checks.

```sh
dotnet build -c Release
dotnet run -c Release --no-build --project tests/Transport.DeterminismTests
dotnet run -c Release --no-build --project src/Transport.CLI -- 12345
dotnet run -c Release --no-build --project src/Transport.CLI -- --script examples/passing-loop.rail
dotnet run -c Release --no-build --project src/Transport.CLI -- --script examples/turning-loop.rail
dotnet run -c Release --no-build --project src/Transport.CLI -- --script examples/two-trains.rail
dotnet run -c Release --no-build --project src/Transport.CLI -- --script examples/hills.rail
dotnet run -c Release --no-build --project src/Transport.CLI -- --script examples/steel.rail
dotnet run -c Release --no-build --project src/Transport.CLI -- --script examples/change-line.rail
dotnet run -c Release --no-build --project src/Transport.CLI -- --script examples/curves.rail
python3 tests/cli_sessions.py
```

The CLI suite uses Python 3 standard library only. On Windows use `py -3 tests/cli_sessions.py`. It launches the Release CLI in separate processes and checks persistence, script errors, route selection and rejected saves.

Record failures with the seed and smallest reproducer. Compare the preview before construction and after demolition. The suite checks procedural scenery and line geometry. It compares individual records and independent geometric expectations. It checks track, signals, blocks and ways on small layouts worked out by hand, then on 150 random railways against slower independent calculations. Every random railway is saved and reloaded. The suite takes about 10 seconds. It plays whole games of steel with a simple automatic player, with and without reloading. Run only those with the argument `industry`. It does not measure renderer performance.

Build the Godot client separately and run the [scene smoke check](../README.md#check-the-prototype) after client changes. Verify the `Smoke check passed` marker and process exit code. The executable tests also check direct assembly dependencies. The smoke check also saves and opens a game through the shared session library.
