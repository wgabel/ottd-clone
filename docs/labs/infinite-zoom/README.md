# Infinite zoom lab

**Question:** Can land show new detail for as long as the player zooms in, with the same small cost at every zoom and without the ground moving visibly? The idea fails if new detail pops in, if marked places move noticeably or if close views look empty or like a repeated pattern.

Open `index.html` in a browser. It needs WebGL 2, and no server or build step. The game does not use it.

## How it works

Height = shape + detail.

- **Shape** is Perlin noise with 2 octaves, squared so that mountains stand in calm land. It does not depend on the zoom.
- **Detail** is Perlin noise, one row of octaves without an end. Each octave is finer and weaker than the last by a fixed step. A level shows two of them, a **large** and a **small** one.
- **What the player has seen stays.** The owner asked for this: a zoom only adds finer detail to the shape that is there. The small octave of a level is the large octave of the next one, with the same seed, and the shape always counts.
- **Fading follows the size of the bumps on the screen, not the level.** A new octave begins when its bumps are 1 point of the screen wide and is complete at 32. An old one turns into a plane with the same slope while its hills grow from 16 to 64 times the width of the view. A plane costs the card nothing. Its slope gets 3% weaker with every doubling of the zoom, because the slopes of hundreds of octaves could add up to a wall.
- The card works out about 8 octaves of detail and 2 of the shape at any zoom.
- The graphics card measures everything in widths of the view from the middle of the screen, where the height is always 0. Its numbers are therefore the same size at every level.
- The processor keeps the exact place of the middle as a whole number that gets more digits with the zoom. The card gets only the cell there and the place inside it. Zooming out again therefore shows the same land.

The table shows the height of the marked point with all levels so far. **Lines of each octave** draws where an octave is 0, in a color that it keeps while you zoom. The owner chose Perlin noise in place of cells. Cells and cell edges are still in the list **Kind**, and there the lines are the borders of cells. All numbers are sliders and none of them is decided.

## Limits

- After 4,294,967,296 cells in one direction a level repeats.
- **Weaker by** keeps bumps equally steep only if it equals **Finer by**. Lower numbers make deep levels spiky and higher ones make them smooth.
- It does not show how this looks or how fast it runs in Godot, and the rules of the game cannot use heights that depend on the zoom.

## Tried

![Six zooms on the same place. The white box is what the next picture shows](zoom.jpg)

In Chromium with a simulated graphics card on 2027-01-02, with Perlin noise:

- Pictures at nine zooms from the start to level 200. The red line is as high as the marked point. It keeps its course from 2,000 to 63 m and only gets finer.
- Just before and after levels 1, 4 and 152 begin, the pictures differ by less than 0.1 of 255 on average.
- After zooming to level 301 and back the picture was the same in every pixel.
- How much fading alone changes the picture in one wheel step of 1/4 doubling, at 10 zooms and 800 x 500 points:

| Version | Mean change of 255 | Clearly changed points |
| --- | ---: | ---: |
| Levels share an octave, fades of one level | 10.9 | 30% |
| New bumps from 1 to 4 points, old ones become planes | 6.5 | 14% |
| New bumps from 1 to 32 points, planes lose 3% | 2.6 | 3% |
| The same with octaves 2 instead of 4 times finer, 16 octaves | 3.8 | 6% |

Most of the visible fading came from old octaves that took their slope with them, not from new bumps. More levels did not help.

A version with the octaves in the edge of a cliff was tried and removed, because the owner had meant the cliff only as an example.

Not tried: a real graphics card and its time per frame, how the fading looks in motion, other browsers and touch.

## Result

Waiting for the owner.
