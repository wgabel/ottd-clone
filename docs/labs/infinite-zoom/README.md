# Infinite zoom lab

**Question:** Can land show new detail for as long as the player zooms in, with the same small cost at every zoom and without the ground moving visibly? The idea fails if new detail pops in, if marked places move noticeably or if close views look empty or like a repeated pattern.

Open `index.html` in a browser. It needs WebGL 2, and no server or build step. The game does not use it.

## How it works

Height = shape + detail.

- **Shape** is Perlin noise with 2 octaves, squared so that mountains stand in calm land. It does not depend on the zoom.
- **Detail** is Perlin noise, one row of octaves without an end. Each octave is finer and weaker than the last by a fixed step. A level shows two of them, a **large** and a **small** one.
- **The small octave of a level is the large octave of the next level.** It is the same noise with the same seed, so nothing moves when the level changes. The owner asked for this after a first version, whose levels had nothing in common.
- Beside those two, the **old** octave fades out once its hills are wider than the view, and a **new** one fades in. The shape fades out between levels 2 and 3. So there are never more than 6 octaves, and 4 from level 3 on.
- The graphics card measures everything in widths of the view from the middle of the screen, where the height is always 0. Its numbers are therefore the same size at every level.
- The processor keeps the exact place of the middle as a whole number that gets more digits with the zoom. The card gets only the cell there and the place inside it. Zooming out again therefore shows the same land.

The table shows the height of the marked point with all levels so far. **Lines of each octave** draws where an octave is 0, in a color that it keeps while you zoom. The owner chose Perlin noise in place of cells. Cells and cell edges are still in the list **Kind**, and there the lines are the borders of cells. All numbers are sliders and none of them is decided.

## Limits

- The picture leaves out the slope of levels that have faded out. Kept slopes of hundreds of levels could add up to a wall.
- After 4,294,967,296 cells in one direction a level repeats.
- **Weaker by** keeps bumps equally steep only if it equals **Finer by**. Lower numbers make deep levels spiky and higher ones make them smooth.
- It does not show how this looks or how fast it runs in Godot, and the rules of the game cannot use heights that depend on the zoom.

## Tried

In Chromium with a simulated graphics card on 2027-01-02: pictures at six zooms from the start to level 200 with Perlin noise, and the picture just before and after levels 1, 4 and 152 begin, which differed by less than 0.02 of 255 on average. After zooming to level 301 and back the picture was the same in every pixel. The first version, with cells, also worked at level 2,000. Not tried: a real graphics card and its time per frame, other browsers and touch.

## Result

Waiting for the owner.
