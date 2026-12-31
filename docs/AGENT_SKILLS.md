# Agent skills

The 16 imported skill directories are pinned in [the source manifest](agent-skill-sources.json). Preserve their supporting files, executable modes and licenses in .agents/vendor-licenses and find-skills/LICENSE. Six transport-* skills are local. transport-models-concept-tool explains the models concept tool of this repository. The other five are guidance inspired by Loomwork's motion, interface review, visual direction, polish and design system workflows. They use this repository's requirements.

Read the relevant .agents/skills/<name>/SKILL.md and its task-specific references. These resources are development aids. They do not ship with the game. No native hooks are installed. Optional Impeccable live tools require a compatible external binary. Review optional scripts before execution.

| Task | Skills |
| --- | --- |
| New behavior or architectural change | [A lab](../AGENTS.md#a-lab-before-the-game) before the game, brainstorming, writing-plans, executing-plans |
| Generation, geometry, saves or regressions | property-based-testing, test-driven-development, systematic-debugging |
| Refactoring | [Coding standards](CODING_STANDARDS.md) first, then csharp-refactoring, codebase-design, improve-codebase-architecture |
| Review and handoff | requesting-code-review, receiving-code-review, verification-before-completion |
| Interfaces and camera | impeccable and applicable transport-* guides |
| Look of the world, models and shaders | [Visual style](VISUAL_STYLE.md) first, then transport-visual-direction and transport-polish |
| Concepts of 3D models | transport-models-concept-tool |
| Schematic network diagrams | node-link-and-diagram-layout |
| Skill maintenance | find-skills, writing-skills |

## Limits of the refactoring skills

The three skills are unchanged copies. Where they differ from this repository, the following applies.

- They expect tests. Ask the owner first, as [the rule about tests](../AGENTS.md#tests-need-approval) says. Without approval, build the code and say plainly that the behavior was not compared.
- They read GLOSSARY.md and docs/adr. This repository has neither. Read [the game design](GAME_DESIGN.md) and [the direction of the game](ECONOMY_PLAN.md) instead, and do not create those files.
- They call the skills grilling, domain-modeling, dotnet-upgrade and dotnet-breaking-changes, which are not installed. Ask the owner directly. Nothing outside this repository uses its assemblies, so public members can be renamed together with all their callers.
- They start several agents. Do so only if the owner asked for it.
- The report of improve-codebase-architecture loads two scripts from the internet when it is opened. A plain text answer does as well.

## Review the data and presentation boundary

Use the [ownership rules](../AGENTS.md#dependency-and-ownership-rules) and [separation checks](../AGENTS.md#separation-checks) when reviewing world, simulation or client work. Report gameplay determinism, visual reproducibility and client performance separately.

## Build and look

The project has no automated tests. Read [the rule about tests](../AGENTS.md#tests-need-approval) before testing anything. The skills about testing and verification give way to it.

```sh
dotnet build -c Release
dotnet build src/Transport.Client.Godot
```

If `dotnet` or `godot` is missing, run `tools/setup-linux.sh` first. It installs the pinned versions of .NET and Godot and a software graphics driver, in about half a minute. A cloud environment can run it as its setup script. Update the versions and checksums in it when the project moves to a newer .NET or Godot.

To see the game without a graphics card, draw some frames to PNG files. The processor draws them, so a round of 3 or 4 pictures takes about two minutes. Replace `--seed 12345` with any arguments from `Launch.cs`.

```sh
mkdir -p /tmp/frames
xvfb-run -a -s "-screen 0 1280x720x24" godot --path src/Transport.Client.Godot --resolution 1280x720 --write-movie /tmp/frames/f.png --fixed-fps 10 --quit-after 10 -- --seed 12345
```

Never judge the frame rate from these pictures. Do not pass `--import` to Godot. It is not needed and leaves `.uid` files in the project.
