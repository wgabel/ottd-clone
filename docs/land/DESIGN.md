# Design

Directions approved by the owner on 2026-12-29 from sketches. On the same day the owner asked for all four steps to be built.

**Problem.** Noise decides moisture, and moisture decides plants and textures. The land is ignored, so patches cross hills at random.

**Idea.** Every patch of ground has a cause that can be seen. Water lies lowest, green gathers around it and high ground is bare. The world feels barren. Placement is logical in middle and far views, and the ground is also interesting in close ones.

## Step 1: lowland map and lakes
- A new map says how low a place lies. It uses the crest lines of `ranges` without an end to their reach, without gaps and without small bends, plus smaller basins of 3 to 4 km. `ranges` itself and the mountains do not change.
- It is normalised for each world. The world is measured once when it is created and the result is saved.
- The lowest places become lakes, all at one level. The player's amounts stay: about 0, 2, 5 or 10%. Uneven shores come from smaller noise.
- It replaces the noise map of water. Water still cannot be built on.
- Basins above the water level stay dry. That is accepted.

## Step 2: vegetation
- Four causes: near the water, hollow or top compared with about 350 m around, shaded or sunny side by the sun of the game, and steepness. Noise only roughens borders.
- One scale: bare soil, dry grass, meadow, forest, about 40, 35, 15 and 10% of the land.
- The map gives the chance of a tree. Forests thin out into groups and single trees. Small clearings stay.
- About a quarter of the old craters are green, only where the land around is moist. The causes ignore the shape of craters.
- The map of moisture is removed. Trees, plants, flowers and textures read vegetation. Swamps, sand, reeds, the kind of rock, fertile land (farms) and dry land (oil wells) read wetness, which is the first two causes.
- Farms and oil wells stand elsewhere in new worlds. The owner accepted this.

## Step 3: ground textures
- Textures follow the same scale and only neighbors on it may touch.
- Streaks run downhill and fade out on tops and in hollows, where they would meet in a star.
- Ash lies only in small patches at ruins. Salt lies only on level ground in the driest areas.
- The two countries keep their own families of textures.

## Step 4: gentle ground
- The land rises by up to 60 m from the lakes to the high ground. Lakes stay at 0 m.
- Slopes are about 1% on average and about 4% at most. Track may climb 7%. Full trains lose 10% of their speed for each 1%, so many lines get slower.
- The owner was told that this would be asked again after steps 1 to 3, and then asked for all steps to be built.

## Not included
Rivers, bridges, new textures, and changes to mountains, ravines and the shape of craters. Old saves stop working.

## Rejected or replaced on the way
- Vegetation as noise that leans on wetness: still too random.
- One fixed water level for all worlds: 21 of 40 worlds had no water in the middle 10 x 10 km, and one was 70% water.
- Simulated erosion, by an earlier decision of the owner.
