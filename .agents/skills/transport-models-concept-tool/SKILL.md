---
name: transport-models-concept-tool
description: Use when asked to design, recreate from a picture, change, color or draw a concept of a 3D model, such as a building, factory, base, vehicle, machine or prop, or when working with a .concept.json file.
---

# Transport models concept tool

The models concept tool makes concepts of any kind of 3D model out of simple shapes. They are finished in Blender and the game never reads them. [The README](../../../README.md#design-a-model) explains the tool for people.

Agents write a small Python script with [the kit](scripts/concept_kit.py), which works in metres and writes a `.concept.json` file. The tool draws that file from six sides, and the owner can open it and change everything with sliders.

## Steps

1. Study the picture or the request. List the masses, the parts that repeat, the materials and what hangs over. Decide what the unseen sides look like, because a picture shows only one or two.
2. Write the script in the scratchpad, starting with the large masses. Give every layer a name.
3. Build the client once with `dotnet build src/Transport.Client.Godot`. Without it the old version of the tool runs.
4. Draw it: `bash .agents/skills/transport-models-concept-tool/scripts/draw.sh my.concept.json my.png`. Look at the PNG and compare it with the picture side by side.
5. Correct the largest difference first, then draw again. Save one part with `only=["gate"]` and draw it alone to see it up close.
6. If the owner wants the model in Blender, export it: `bash .agents/skills/transport-models-concept-tool/scripts/export.sh my.concept.json my.glb`. It joins all shapes and says how many triangles there were before and after. If there are more than before, add `--smoothing 0.1` or a higher number of metres up to 1.
7. Send the owner the picture and the `.concept.json` file. Say which parts you guessed, what you left out and what differs.

Do not save models in the repository unless the owner asks. Changing the tool itself is a feature and [needs approval](../../../AGENTS.md#approval-before-implementation).

## Example

```python
import sys
sys.path.insert(0, "/full/path/to/.agents/skills/transport-models-concept-tool/scripts")
from concept_kit import *

hall = ground(box("hall", 12, 6, 8), 0, 0, 0)                  # middle x, foot, middle z
stand(hall, roof("hall roof", 13, 3, 9), 0, 6, 0)              # its foot is 6 m above the foot of the hall
row(hall, box("window", 1, 1.6, .2), 5, 0, 2.5, 4.05, dx=2.2)  # five in a row, from foot 2.5 m
gate = stand(hall, arch("gate", 3, 4, .6, opening=70), 6.1, 0, 0, turn=(0, 90, 0))
stand(hall, box("dark opening", .2, 3.6, 2.4), 5.95, 0, 0)
chimney = ground(drum("chimney", 2, 14, taper=25), 9, 0, -2)
stand(chimney, drum("furnace glow", 1.2, .2), 0, 14, 0)
lattice(hall, -4, 9, 0, 1.4, 6, 1.4, 4)

save("/full/path/to/forge.concept.json",
     paint={"hall": "8f8c88", "hall roof": "7a4436", "window": "202228", "dark opening": "202228", "gate": "a9a59d",
            "chimney": "7a4436", "furnace glow": "ff7a26", "lattice": "46454a"},
     lights={"furnace glow": 80})
```

## How shapes hold together

X goes right, Y up and Z to the front. Each function in the kit says what it does. What surprises most often:

| What happens | What to do |
| --- | --- |
| A copy of a layer carries everything glued to it | Build one window, bay or tower with its details and repeat that |
| A child keeps to the surface of its parent. On a roof, a tapered box or a rounded shape it slides along the slope and can vanish inside | Glue it to the plain box beside or below. `sloped` lays a panel on a slope that way |
| A row or circle has 2 to 40 copies | The kit makes one shape without a pattern for 1 and refuses more than 40 |
| Offsets end at 400 percent, so a thin parent cannot hold something far away | Give it a thicker parent. The kit warns about it |
| Nothing bends along a path | Build curves from short straight pieces, or change the plan |
| An arch opens to the front | Turn it by 90 degrees for a side wall |
| Two surfaces in the same place flicker | Let details stand out by 2 cm or more |
| A color passes on to the layers glued to it, light does not | Name lights on their own |

Everything else, with the names and ranges of all numbers, is in `Concept.cs` under `Dial.All`. Any of them can be given to a shape by name, such as `StraySize=12` or `Roundness=20`.

## What makes it look good

- Give it one shape that is recognized from far away. The view named Outline shows whether it works.
- Repeat a small form in several sizes, and use three sizes of detail: masses, parts and small things.
- An actor of the game is a place with a style and a history. Add something newer, something broken and something repaired. Too much order looks generated.
- Use few colors: one main material, one dark for frames and openings, and one or two accents. Light sources are small.
- Openings need depth. Put a dark panel in a frame that stands out.
- Finish the back, the roofs and the ground around it. The game shows models from every side.

## Limits

| What | Number |
| --- | --- |
| Triangles, refused above | 150,000 |
| Reach from the middle that random places keep to | 41 m. Other models have no such limit |
| Size of two worked models with full detail | 800 to 1,200 shapes, about 20,000 triangles |
