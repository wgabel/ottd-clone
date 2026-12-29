# Status

| Step | State |
| --- | --- |
| 1 Lowland map and lakes | Built. `Lowland.cs`. Measured from the seed, so nothing had to be saved |
| 2 Vegetation | Built. `Growth.cs` and `Planting.cs`. Mountain forests follow hollows and shade too, because the old rule covered whole ranges |
| 3 Ground textures | Built. `terrain.gdshaderinc` and the way downhill in `Growth.cs`. Streaks are noise along twelve fixed ways of which two blend, because following the slope for each pixel costs more |
| 4 Gentle ground | Built. `Relief.Plain`. 50 m, because 60 m gave slopes of up to 5.7%. Six worlds have 1.0 to 1.4% on average and 3.0 to 4.7% at most |

No automated tests were run, as the owner decided. Numbers and pictures come from a handful of worlds. The sketches cover four worlds (seeds 12345, 1, 2 and 3), 12 x 12 km each.

All steps go into one pull request, with a commit for each.

Open: the frame time of step 3 has to be checked on a computer with a graphics card.
