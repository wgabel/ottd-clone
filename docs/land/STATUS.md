# Status

| Step | State |
| --- | --- |
| 1 Lowland map and lakes | Built. `Lowland.cs`. Measured from the seed, so nothing had to be saved |
| 2 Vegetation | Built. `Growth.cs` and `Planting.cs`. Mountain forests follow hollows and shade too, because the old rule covered whole ranges |
| 3 Ground textures | Built. `terrain.gdshaderinc` and the way downhill in `Growth.cs`. Streaks are noise along twelve fixed ways of which two blend, because following the slope for each pixel costs more |
| 4 Gentle ground | Built. `Relief.Plain`. 50 m, because 60 m gave slopes of up to 5.7%. Six worlds have 1.0 to 1.4% on average and 3.0 to 4.7% at most |

No automated tests were run, as the owner decided. It was built, the numbers above were measured in a handful of worlds, and pictures of the game were compared with the sketches.

![A lake shore with a farm](built-shore.jpg)
![Dry grass and a wet hollow](built-plain.jpg)
![Forests in the hollows of a mountain](built-mountains.jpg)

## Chosen while building, for the owner to review

- Worlds without mountains stay level, because the land falls from the ranges.
- The land rises by 50 m and not 60 m, to keep slopes at about 4% at most.
- Forests on mountains stand only in hollows and on the shaded side. The rule before covered whole ranges and would have made a quarter of the land forest.
- The green country has pale earth where it is bare. Its textures were all green.
- Beaches follow only the map of sand, because all shores are wet now.

## Open

- The frame time has to be checked on a computer with a graphics card. In software one frame of a wide view took about 15% longer than before.
- Saving, loading and playing for a longer time were not tried.
- Track and trains on the gentle ground were not tried.

## For pictures

Only Autumn steppe has textures, so pass `--style AutumnSteppe`. Other styles show the comic look, which does not use `terrain.gdshaderinc`.
