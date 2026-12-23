# Agent skills

The 13 imported skill directories are pinned in [the source manifest](agent-skill-sources.json). Preserve their supporting files, executable modes and licenses in .agents/vendor-licenses and find-skills/LICENSE. The five transport-* skills are local guidance inspired by Loomwork's motion, interface review, visual direction, polish and design system workflows. They use this repository's requirements.

Read the relevant .agents/skills/<name>/SKILL.md and its task-specific references. These resources are development aids. They do not ship with the game. No native hooks are installed. Optional Impeccable live tools require a compatible external binary. Review optional scripts before execution.

| Task | Skills |
| --- | --- |
| New behavior or architectural change | brainstorming, writing-plans, executing-plans |
| Generation, geometry, saves or regressions | property-based-testing, test-driven-development, systematic-debugging |
| Review and handoff | requesting-code-review, receiving-code-review, verification-before-completion |
| Interfaces and camera | impeccable and applicable transport-* guides |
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
dotnet run -c Release --no-build --project src/Transport.CLI -- --script examples/signals.rail
dotnet run -c Release --no-build --project src/Transport.CLI -- --script examples/traffic.rail
python3 tests/cli_sessions.py
```

The CLI suite uses Python 3 standard library only. On Windows use `py -3 tests/cli_sessions.py`. It launches the Release CLI in separate processes and checks persistence, script errors, route selection and rejected saves.

Record failures with the seed and smallest reproducer. Compare the preview before construction and after demolition. The suite checks procedural scenery, line geometry and the reversible shuttle schedule. It compares individual records and independent geometric expectations. It checks the fixed-tick traffic model against the loop timetable, then checks clearance, progress and reloads with more trains. Random games are saved and reloaded after every command and must continue identically. The suite takes about 20 seconds. It does not measure renderer performance or validate branches in scheduled traffic or future economy logic.

Build the Godot client separately and run the [scene smoke check](../README.md#check-the-prototype) after client changes. Verify the success marker and process exit code. The executable tests also check direct assembly dependencies. Save and reload parity is checked for the session library, not for Godot, which does not use it yet.
