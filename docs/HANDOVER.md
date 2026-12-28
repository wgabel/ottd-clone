# Handover: reasons for places and the oil painting look

For the next agent who continues this work. State on 2026-12-28, after pull requests [#90](https://github.com/wgabel/ottd-clone/pull/90) and [#93](https://github.com/wgabel/ottd-clone/pull/93) were merged. Check git and the open pull requests first, because several agents work here at once. Update this file when a step is approved, built or rejected, and delete it when the work is finished.

[AGENTS.md](../AGENTS.md) comes first. Two of its rules decide how this work goes:

- **Nothing is built before the owner approves a description of it.** A question or a comment is not approval. Each step below needs its own.
- **No tests without approval**, and drawing pictures of the game counts as one. Say what, why and how long. Building is allowed.

## What the owner wants

1. **Places should have a reason to be where they are.** The owner asked why a farm stands in an empty spot and a mine on a flat plain.
2. **The game should look like Humankind.** In the owner's words, the textures there are "kind of painterly, but more of a concept art painterly, like oil paintings". Age of Wonders: Planetfall is the second example. The comic look may go: "If this will require us to ditch the comic look so be it".

## Where it stands

| Part | State |
| --- | --- |
| Placement 1: the land decides where places stand | Approved, built, merged |
| Placement 2: small rocky hills where iron is rich | Idea the owner has seen. Not approved |
| Placement 3: wider fields around farms, mines that face away from their hill | Idea the owner has seen. Not approved |
| Look 1: land, rock, light and water in oil | Approved, built, merged. **The owner has not judged the result** |
| Look 2: shapes of cliffs, dense forests | Not described in detail. Not approved |
| Look 3: hedged fields, ground of places, subtle signs of coal and iron | Not approved |
| Look 4: trains and buildings without ink, then the comic look is removed | Not approved |

**Next action:** ask the owner whether look 1 is the right direction, unless they have already said so. The question was open when this was written. Then describe look 2 and wait for approval.

## How it works

### Placement

The rules and the choices that wait for the owner's review are in [the game design](GAME_DESIGN.md#why-a-place-is-where-it-is).

| File | What it does |
| --- | --- |
| `src/Transport.World/WorldMaps.cs`, `Riches.cs` | Maps of coal, iron, oil and fertile land, and how much the ground holds |
| `src/Transport.Simulation/Siting.cs` | One table of what each kind of place wants, its score and its reason |
| `src/Transport.Simulation/Layout.cs` | Picks the spot in each cell and deals the places to cells |

In the terminal, look at `stands_on` in `actor list` and `ground` in `cell list` and `land show`.

### Oil painting

The rules are in [the visual style](VISUAL_STYLE.md#oil-painting).

| File in `src/Transport.Client.Godot` | What it does |
| --- | --- |
| `OilStrokes.cs` | Bakes one repeating picture of strokes: the tone of each stroke and the thickness of its paint |
| `shaders/oil.gdshaderinc` | Turns the strokes along the land and paints meadow, rock, water and light |
| `shaders/ground.gdshader` | Chooses between oil and comic with `oiled` |
| `Palette.cs` | `Painted` gives the oil colors of a style, or nothing if it has none |
| `Ink.cs`, `Main.cs` | `Ink.Wear` and `Main.Tint` switch the look, its colors and the height of the sun |

- `V` switches the look in the game. `--look comic` starts with the old one.
- Only Autumn steppe has oil colors. The other styles keep the comic look, and the seed picks the style, so add `--style autumnsteppe` to see the oil.
- Height lines show only while a tool is in hand. `L` changes that.

## Decisions

Decided by the owner:

- The first paint for coal, iron, oil and fertile land is rejected: "very bad", like "a brick pattern", with "messy" black spots. Anything new there has to be more subtle.
- Look 1 as described: strokes that follow the land, a low warm sun, colored shadows, no ink on rock, height lines only while building, Autumn steppe first, and a key to compare.
- Strokes on flat land are never bent, because they look like hills.

Open, with the recommendation given to the owner:

- **Is the world still ruined?** Recommended: yes, with brighter and greener land, and ruins and rust as the contrast. Step 1 was built this way.
- **Should distant things look smaller?** The examples have perspective and the game has none. To be decided after step 1. It affects the camera, clicking, and craters, which are drawn in front of the plain with a trick that needs a camera without perspective.
- **Do the other two styles stay?** Recommended: give them oil colors once the owner likes Autumn steppe.

## Known weak spots of the new look

- Trees, buildings and trains still have ink and stand out against the soft land.
- The ground of places, Rifts and old roads keep their old patterns. The iron mine is still flat red-brown blots.
- Table mountains have regular vertical stripes. The planes of rock are much weaker than in the examples.
- Flat land in very wide views has little variety.

## What was checked

With the owner's approval:

- 20 worlds were created without an error. 40 of 40 iron mines stand on iron, 36 of 40 coal mines on coal, 37 of 40 farms on fertile land and 19 of 19 oil wells on oil.
- Pictures of a lake, a mountain, a wide view, a farm and an iron mine were drawn in both looks, without shader errors. See [the comparison](oil.jpg).

**Untested:** playing with the new look, pressing `V` and `L`, moving trains, building a mine, the panels, saves, and the frame rate. The owner was asked to compare the frame rate of both looks on their computer and has not answered yet.

## Practical hints

- [Build and look](AGENT_SKILLS.md#build-and-look) has the commands. A picture takes about a minute without a graphics card, and three can run at once.
- Godot sometimes hangs when it exits after `--write-movie`, although all frames are written. Stop only your own process.
- For pictures use `--actor KIND HEIGHT`, `--overview` or `--view X Z HEIGHT`. Find the place on that map first, because every map is random.
- All keys from `F1` to `F12` are taken.
- A pull request may be merged while you still work on it. Check its state before you push, and open a new one if it is closed.
- Open pull requests at the time of writing: [#87](https://github.com/wgabel/ottd-clone/pull/87) remakes the workshop mountains and also changes `ground.gdshader`, `LandTiles.cs` and `Relief.cs`. Read it before you describe look 2. [#84](https://github.com/wgabel/ottd-clone/pull/84) is a tool for concepts of models and [#88](https://github.com/wgabel/ottd-clone/pull/88) adds painted icons of goods.

## Reference pictures

The owner supplied these files in [`references/`](references). They are screenshots of commercial games and belong to their publishers: Humankind by Amplitude Studios and Age of Wonders: Planetfall by Triumph Studios. Use them only to study the look. Never put them or parts of them into the game.

Paint like Humankind, with the mood of Planetfall. The last column is what the agent read from the pictures, not the owner's words.

| File | What to learn from it |
| --- | --- |
| [humankind-01-first-example.webp](references/humankind-01-first-example.webp) | The first example. Calm ochre meadows, green fields divided by hedges, cliffs with a crisp edge to the grass, dense groups of trees |
| [humankind-02-desert-cliffs.webp](references/humankind-02-desert-cliffs.webp) | Calm sand with long level strokes, rock cut into upright slabs, long green-blue shadows |
| [humankind-03-desert-city.webp](references/humankind-03-desert-city.webp) | Mountains made of broad planes, a dense city, haze in the distance |
| [humankind-04-coast.webp](references/humankind-04-coast.webp) | Deep blue-green water, a band of sand, broken foam, pale cliffs |
| [humankind-05-meadow-strokes.jpg](references/humankind-05-meadow-strokes.jpg) | The best one for strokes. Look at it enlarged: level on flat land, down the slopes, olive, ochre and cream mixed |
| [humankind-06-reef-coast.avif](references/humankind-06-reef-coast.avif) | Shallows and deep water, red earth beside green, forests as masses |
| [humankind-07-same-as-first.avif](references/humankind-07-same-as-first.avif) | The same picture as the first one, supplied again |
| [planetfall-01-forests.jpg](references/planetfall-01-forests.jpg) | Dense forests of different colors, pale rock |
| [planetfall-02-plains-regions.jpg](references/planetfall-02-plains-regions.jpg) | Patches of different ground that run into each other, borders of regions |
| [planetfall-03-red-mesas.jpg](references/planetfall-03-red-mesas.jpg) | Table mountains with layers and rounded ledges |
| [planetfall-04-ruins-crater.jpg](references/planetfall-04-ruins-crater.jpg) | The mood of a ruined world: scattered ruins, craters, dark haze |
| [planetfall-05-haze-ridges.jpg](references/planetfall-05-haze-ridges.jpg) | Ridges with strokes down the slope, light against dark sides |
| [planetfall-06-delta-desert.jpg](references/planetfall-06-delta-desert.jpg) | Lush land right beside desert, roads that stay readable |
| [planetfall-07-lava-mountain.jpg](references/planetfall-07-lava-mountain.jpg) | A mountain with warm and cool planes, a forest with a clear edge |
