# Where the work touches the game

| Place | Today | Step |
| --- | --- | --- |
| `Transport.World/Ranges.cs`, `Both`, `Range`, `Near` | Crest lines and closeness. `Flowing` in `sketch/Ranges.patch`, way 1, is the lowland formula | 1 |
| `Transport.World/WorldMaps.cs` | All maps. A map ranks its values from 0 to 1 for the average of all worlds, not for one world | 1, 2 |
| `Transport.World/Water.cs`, `Level` | Lakes from the map `water` | 1 |
| `Transport.World/Riches.cs`, `Fertile` | Reads moisture | 2 |
| `Transport.Simulation/Siting.cs`, `Trait.Dry` | Reads moisture | 2 |
| `Transport.Presentation/Planting.cs` | All rules for plants, swamps and sand | 2 |
| `Transport.Presentation/Surface.cs` | Numbers for the shader. Red of `soil` is moisture | 2, 3 |
| `Transport.Client.Godot/shaders/terrain.gdshaderinc`, `textured_ground` | Chooses the textures | 3 |
| `Transport.World/Relief.cs`, `Millimetres`, `Keep` | Adds up the height | 4 |
| `Transport.Persistence/Session.cs`, `SaveVersion` | 29 at the start. Raise it with every change of the format | 1, 4 |

## Traps
- `Relief` knows only the seed and the shape of the land, not the size of the world. Normalising needs an area and a saved result.
- Moisture is also the main map of most sublayers, and `wet land` is the region of clearings and fertile land.
- Bare earth uses the chance of a splat as an amount of ground. That is why ash and clay cover so much today.
- `Relief.At` calls a place water only at a height of exactly 0. `Earthworks.cs` skips land at height 0, because one flat plane draws it. `ground.gdshader` tests `at.y != 0.0`. Step 4 breaks all three.
- Craters, ravines, hills and spots for places assume a plain at 0 m. Spots may lie at most 70 m above it.
- `Surface.cs` and the shader must agree about what the ground is made of.
- Rules of the simulation use only basic arithmetic on doubles.
- Streaks need several samples for each pixel. Their cost is not measured.
- The scripts in `sketch/` have paths of the machine they ran on. They use a blur over a grid for hollows, which the game cannot copy directly.

## Numbers of the sketch
Vegetation = 0.55 near water + 0.22 hollow + 0.13 shade - 0.35 steep + 0.05 shore. Hollow is full at 8 m below the mean of the surroundings, shade at a slope of 12%, and steep runs from 12 to 37%. Trees begin at 0.80 of the scale and are dense from 0.97. See `far.py`, `pic.py` and `close.py`.
