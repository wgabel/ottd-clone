# Ravines: a guide for agents

How ravines work in the code, what the owner decided and what is still open. The rules themselves are in [the game design](GAME_DESIGN.md#ravines) and the look in [the visual style](VISUAL_STYLE.md). If this guide and the code differ, trust the code and correct the guide.

## Status

- Ravines exist only in the tear workshop, a development tool. **No normal game has them, and the owner has not approved that.** Ask before adding them.
- The mountains in the workshop are those of the game. Ravines are cut into them and change nothing else about them.
- The owner has not judged the version that cuts into the mountains of the game yet.

## The three kinds

| Kind | Where | Shape |
| --- | --- | --- |
| Water ravine | From high on a mountain down to the plain | Sharp and narrow at the top, wider downwards, with side ravines. It ends in a dry delta of silt that is level with the plain |
| Crack | From the foot of a mountain out into the plain | Long and winding, with about the same width all along and edges like a crater. Usually about 45 m deep |
| Crater ravine | From the floor of a large crater up to the plain | Small next to its crater. The floor never climbs more than track can |

Each part of the world has water ravines or cracks, by the slow noise behind **Region**. If one of them is switched off, the other is everywhere. Craters are a separate view of the workshop.

## Where the code is

| File | What it does |
| --- | --- |
| `src/Transport.World/MountainRavines.cs` | Water ravines and cracks. `MountainRavineRecipe` holds the numbers and `MountainRavineShapes` makes the land |
| `src/Transport.World/CraterRavines.cs` | Ravines of large craters. Games leave `CraterRecipe.Ravines` empty |
| `src/Transport.World/Cuts.cs` | The walls and rims of all ravines, and the helpers `Luck` and `Lines` |
| `src/Transport.World/Massifs.cs`, `MountainKinds.cs` | The mountains of the game. Ravines only read them |
| `src/Transport.World/Relief.cs` | Turns shapes into land. `Wild`, `Silt` and `Torn` tell clients about ravines |
| `src/Transport.Presentation/Planting.cs` | Plants in ravines (`Gorge`), and silt, which is painted like sand |
| `src/Transport.Client.Godot/TearDesign.cs` | Buttons and sliders of the workshop |
| `src/Transport.Presentation/WideLand.cs` | Shows every corner of the land near ravines in wide views, with the help of `Torn` |

## How ravines in mountains are made

Everything is a formula of the seed and the place. Nothing is saved. Results are kept in `Memory` only to save time.

1. **Begin.** The world is divided into squares of the size **Between**. Each looks for one place to begin. Water takes the highest of 16 random places, if it is above 90 m. A crack slides to the edge of a region of mountains and then goes inwards until the land is above 60 m.
2. **Carve.** If two begin too close together, the one with the higher random rank stays. Cracks need more room than water ravines.
3. **Follow the land.** `Walk` goes down the slope in steps of 70 m. It is pulled out of the mountains more and more, or it would stay in inner hollows. `Wander` leads a crack across the plain and ends it before the next mountain. Both return a line of points.
4. **Floors.** `Bed` gives every point a floor and a width. The floor of a water ravine never rises on the way down. Side ravines end at the floor of the large one, so they always meet.
5. **Delta.** `Fan` splits a channel three times. It stops where land rises and never cuts into a mountain.
6. **Gather.** The pieces of all lines are listed by squares of 400 m, so a place only looks at those around it.
7. **Cut.** `Height` takes the land of the game and subtracts what the pieces close to it remove.

A water ravine that does not reach the plain is left out.

## Rules to keep

- Use only basic arithmetic and square roots in Transport.World. `Math.Sin` and `Math.Pow` may differ between machines. Use `Lines.Way` for directions.
- Take random numbers in the same order whatever the sliders say. Otherwise one slider deals new numbers to the rest of a ravine.
- Do not change `Massifs.cs` or `MountainKinds.cs` for ravines. That moves the land of every game.
- `Beside` must cover everything that a piece changes, and `Far` everything that a ravine reaches. If either is too small, the land gets straight steps.
- The land has a corner every 8 m. Anything finer has to be painted.
- Growth and silt are only a look. No rule of the game reads them.

## What the owner rejected

Do not bring these back.

- Black chasms without a visible bottom.
- Short ravines that are wide in the middle and pointed at both ends.
- Ravines level with the plain. They must clearly cut below it. Only the mouth of a water ravine and its delta are level.
- Ravines at craters that are large compared with their crater.
- Mountains made only for the ravines. They looked like blobs. Commit `c6d66be` keeps one unfinished try, which the next commit undoes.

## See it

```sh
godot --path src/Transport.Client.Godot -- --tear-workshop --seed 7
```

On Windows use `Play.cmd --tear-workshop`. **N** goes to another place and **Shift+N** to another world. F9 steps through the maps, and **height of the land** shows ravines in black. The [README](../README.md#try-ravines) explains the buttons and [the skill index](AGENT_SKILLS.md#build-and-look) how to take pictures without a graphics card. Pictures and timings are tests, so [ask the owner first](../AGENTS.md#tests-need-approval).

## Before games can have them

The owner has to approve ravines in games and choose the numbers. After that, at least the following needs an answer.

- **Lakes, hills, craters and places.** Cracks and deltas lie on the plain, where these stand too. Nothing keeps them apart yet.
- **Height of the mountains.** `Relief` multiplies all heights of a shape with the chosen height of the mountains. That would also make cracks deeper or shallower.
- **Access.** `Layout.cs` and `Access.cs` must still find a way for track to every cell.
- **Saves.** Ravines change the land of a world, so old saves no longer fit. Raise `Session.SaveVersion`.
- **Command line.** The CLI must show the same land.

## Not tested

- The speed on a real graphics card, moving the sliders, opening saved designs and the other map styles.
- Whether track can follow a ravine or cross one.
- How often cracks and deltas still cross each other.
