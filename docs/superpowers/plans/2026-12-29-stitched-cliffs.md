# Cliffs from stitched rocks

Status on 2026-12-29: **all ravines of the game have the rocks**, and the owner is still changing the look.

![Above, a ravine as it was before. Below, the same ravine with the first rocks](../../cliffs.jpg)

## What it is for

The owner dislikes the walls of [ravines](../../GAME_DESIGN.md#ravines). They are one land mesh with fine folds, and every fold throws a long shadow over the next, so the wall looks like crumpled cloth. The example is a cliff in Humankind: upright rock slabs side by side in a zigzag, with large flat faces, a warm light side, a cool shaded side, and dark only in the cracks.

## What the owner approved

- About 12 rock parts and corners. The client follows the edge of a ravine and sets them side by side. Which part, its height and its place vary with the map. Seams are hidden, because parts overlap and stand partly in the land.
- Grass runs up to the top edge, and rubble and a few bushes lie at the foot.
- The large grooves of the land stay. Fine gullies and nicks on ravine walls go, with the code and text that only served them.
- Cliffs are only a look. They never change where anybody can build, stand only on rock, and nothing is saved.
- Rocks disappear where the player shapes land or lays track.
- From high up a simpler version is shown.
- Ravines only. Mountains and craters may follow once the owner likes the result.

## What the owner decided while seeing it

| Decision | |
| --- | --- |
| **One wall from the edge to the floor** | The first idea, two rows with a ledge between them, was approved in words and rejected in the picture. Do not bring it back |
| **No bevels in the shapes** | They were a large part of the triangles. Normal maps or textures may fake them. At the distance of the game the difference can hardly be seen, so nothing fakes them yet |
| **Soft textures made from those of the game** | The owner asked for them and found the pictures good |

## What is built

| Place | What it does |
| --- | --- |
| `tools/cliffs/parts.py` | Describes the 13 parts and the cliff of the example with the kit of the [models concept tool](../../../README.md#design-a-model) |
| `tools/cliffs/solids.py` | Makes solids of them, and the land that hides their backs |
| `tools/cliffs/build.py` | Optimizes the parts with Blender, lays out the texture and writes `*.rock` for the game |
| `tools/cliffs/textures.py` | Makes the soft textures from `terrain/` |
| `src/Transport.Client.Godot/cliffs/` | The parts and textures that the game loads |
| `CliffLand.cs` in Transport.Presentation | The drawn wall as one steep drop, which `Earthworks.cs` uses, and where each rock stands. No Godot |
| `SceneryTiles.cs` | Asks for the rocks of each tile on a worker and draws them in batches |
| `Cliffs.cs`, `shaders/cliff.gdshader` | Load the parts and paint them |

```sh
pip install bpy numpy manifold3d pillow
python tools/cliffs/textures.py
python tools/cliffs/parts.py           # tools/cliffs/out/*.concept.json, to open in the models concept tool
python tools/cliffs/build.py --blend   # the parts for the game, and tools/cliffs/out/cliffs.blend
godot --path src/Transport.Client.Godot -- --cliffs limestone
```

The game always has limestone. The option opens the view at the ravine closest to the middle of the map and can try other rock. Instead of `limestone` there are `basalt`, `slate`, `oxide` and `plain` without a texture. On Windows, `Play.cmd --cliffs` does it with limestone on a random map.

## What we learned

- **Hidden faces.** A face stays only if the camera (48.5° down) or the sun (34.5°) can reach it from one of 48 directions. Joining the rocks into one skin first gives more triangles, because it cuts faces wherever rocks cross. So rocks in the parts overlap a little.
- **Triangles** of the 13 parts together: 4,532 with bevels, 2,698 without hidden faces, **1,430** without bevels too. The cliff of the example went from 11,412 to 2,707.
- **Texture layout.** Each face is laid out flat, 14 m for one texture, with up on the rock up in the picture. Each rock and each placed part has another piece of the texture, so repeats do not show.
- **Soft textures** keep cracks and small bumps, lose large light and dark areas, and are almost gray. The color comes from the rock. Limestone is the calmest. Basalt is rougher. Slate and oxide have slanted lines that compete with the shapes.
- **The rocks must be light.** The sun stands behind the walls that face the camera, so upright rock there gets little light. The first gray rocks looked almost black. `dye` in `Cliffs.cs` makes them lighter and warmer.
- **The wall of the rules leans about 48°**, and rocks lean 12°. Upright rocks need a drawn wall that is steeper than the land of the rules. `CliffLand` lets it drop right below the edge and adds a slope of rubble at the foot. The picture is up to about 30 m lower there than the land of the rules. The rules stay as they are.
- **Tiles.** Each tile of 256 m follows the edge only inside its own borders. The edge crosses a border at the same place for both tiles, and the rocks of each piece become a little wider or narrower to fill it. So tiles fit together in any order and nothing is stored.
- **Track and shaped land.** Up to 14 m from them the picture is the land of the rules, and from 40 m on it is the cliff. No rock stands in between where the drawn wall is much lower. Shallow ends below 8 to 16 m of depth fade out in the same way.
- **From high up** the same rocks are drawn. The widest view of a game, 1.5 km, had 1,165 rocks with 143,000 triangles. Views above 1.6 km, which only the workshop has, show land without rocks.
- **Loading** took 19.2 s with rocks and 19.3 s before, on the cloud machine with seed 777. One picture each, after a first one to warm up.
- Checked by eye in pictures: seeds 12345 and 777, all three map styles, the comic look, the widest view, and track and shaped land at an edge.

## Open

Questions for the owner:

1. May the picture differ from the land of the rules this much? It lies on rock where nobody can build, but track may lie up to 6 m from the land.
2. The ground between the foot and the trees is bare now. Proposal: scree, bushes and single trees. The approved description asks for rubble and a few bushes. Only the rubble is there.
3. The frame rate. The cloud machine has no graphics card, so the owner has to look at it.

Not done: parts for corners. `prow` and `fold` exist, but corners have narrow parts.
