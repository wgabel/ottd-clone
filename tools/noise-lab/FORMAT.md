# File format of the noise node lab

**Save noise** writes a JSON file. It holds the nodes and wires, not a picture, so the noise can be worked out at any place and in any detail. `NoiseGraph.cs` in Transport.World reads it: `NoiseGraph.Read(text).At(x, y)` gives the value at a place in metres. The detail lab shows one such noise as land. No game uses it yet.

```json
{
  "format": "noise-graph", "version": 1, "name": "Sharp ridges",
  "nodes": [
    { "id": 1, "type": "noise", "x": 0, "y": 0, "res": 256, "in": [],
      "p": { "kind": "perlin", "scale": 2000, "octaves": 1, "persistence": 0.5, "lacunarity": 2, "seed": 777, "ox": 0, "oy": 0 } },
    { "id": 2, "type": "one", "x": 330, "y": 0, "res": 256, "in": [1], "p": { "how": "abs", "by": 0 } },
    { "id": 3, "type": "out", "x": 660, "y": 0, "res": 512, "in": [2], "p": {} }
  ],
  "pins": [3, null]
}
```

- `in` lists the nodes that lead into this one, or `null` for an open input. Exactly one node has the type `out`, and wires never lead in a circle.
- `x`, `y`, `res` and `pins` are only for the lab.

| Type | Inputs | Numbers in `p` |
| --- | --- | --- |
| `noise` | None | `kind` is `perlin`, `simplex`, `value`, `cells`, `edges`, `corners`, `sides`, `tree`, `fold`, `julia` or `today`. `scale` is in metres. `ox` and `oy` say how far the noise was dragged, in metres. `cells` is how far the nearest point is, `edges` how much further the second nearest is and `corners` how far the nearest line from a corner of a cell to its point is. It adds 0.1 × `fade` at the inner end of a line and evenly less towards the border. `sides` is twice the distance to lines from the middle of a side, at a right angle to it. They are `reach` times as long as the point is far from that side, or end where they would leave the cell. It adds 0.3 × `fade` × the square of how far along the line is, from 0 at the border to 1 at the inner end. `fade` is 0 and `reach` 0.8 if they are missing. All of these are in `scale`s. `today` reads only these two and `seed`. `tree` is the noise of branching ridges, from 0 to 1. It ignores `octaves`, `persistence` and `lacunarity` and has `levels`, `wind`, `drop`, `more`, `side` and `round` instead. Slopes are heights lost over one `scale`. `tree` also has `summit`, which divides the height of main ridges by 1 + `summit` × the way from their summit in `scale`s, and `uneven`, how much chance changes branches, from 0 to 1. Both are 0 if they are missing. `fold` reads the same other numbers as `tree` and gives folded ridges. `julia` is the fractal z = z² + c and reads `scale`, `ox`, `oy`, `repeats`, and `cx` and `cy` for c. Its values go from 0 far away to just below 1 in the figure. `NoiseGraph.cs` reads `fold` with the same result as the lab, from `FoldedRidges.cs`, and `tree` from `BranchingRidges.cs`, where the land between the lines is exact and the lab guesses a little. It cannot read `julia` yet and says so |
| `one` | The noise | `how` is `norm`, `abs`, `invert`, `times`, `plus`, `power`, `cut`, `step`, `share`, `root`, `sine`, `cosine`, `tangent`, `asin`, `atan`, `exp`, `over`, `floor` or `rest`. All but `norm`, `abs`, `invert`, `root` and `asin` use `by`. `cut` gives everything lower than `by` the value `to`, which is 0 if it is missing. `step` rises smoothly from 0 at `by` to 1 at `to`, and falls if `to` is lower. `norm` stretches the noise so that the lowest value of the map becomes 0 and the highest 1, measured every 32 m. What lies outside of that is cut off. `share` turns the lowest `by` percent of the map into 0 and gives the rest its height above them. The map is 8,192 m wide with 0, 0 in its middle and is measured every 64 m. `sine` is sin(2π × noise × `by`), and `cosine` and `tangent` work alike. `asin` is the arcsine of the noise and `atan` the arctangent of noise × `by`, both × 2/π so that they lie between -1 and 1. `exp` is e to the power of noise × `by`, `over` is `by` ÷ noise, `floor` rounds down to a multiple of `by` and `rest` is what that leaves |
| `two` | A, B | `how` is `add`, `sub`, `mul`, `max`, `min`, `diff`, `mix`, `div`, `pow`, `rest`, `hypot`, which is √(A² + B²), or `angle`, which is atan2(B, A) in turns from -0.5 to 0.5. `amount` is 0 for A alone and 1 for the full effect |
| `bend` | The noise, the one that bends it | `far` is how many metres the noise is moved where the other one is 1. `straight` is 0 for a smooth bend, also if it is missing. Otherwise the second noise is read only at the corners of a net of equal triangles with sides of so many metres, and changes evenly in between, which keeps lines straight inside each of them. With `centered` the mean of the second noise over the map, measured every 64 m, is taken away first, for each of the two directions on its own, so that the noise bends without moving as a whole. The lab always sets it, and files without it do not have it |
| `grow` | The noise, the one that says where it grows | Both are measured as `norm` does, which gives `u` and `v` from 0 to 1. The result is the noise + its height from lowest to highest × `strength` × `step`(`v`, `from`, `to`) × `u` to the power of `peaks`. Without a second noise the first one passes unchanged |
| `out` | The noise | None |
| `shade` | The noise | A picture of the land in the lab, with no output and no effect. `high` is how many metres high 1 is, `flip` turns the heights over and `light` is the side the light comes from: `n`, `ne`, `e`, `se`, `s`, `sw`, `w` or `nw` |
| `box` | The noise | A block of the land in the lab, with no output and no effect. `high`, `flip` and `light` are as in `shade`. `wide` is how many metres it cuts out, `ox` and `oy` where its middle lies, and `turn` and `tilt` from where it is seen, in degrees. `way` (`e`, `w`, `s` or `n`) and `speed` in metres per second are for playing it |
| `tint` | The noise | Colors for the lab. The output is the noise, unchanged. `keys` is a list of up to 16 pairs such as `[0.45, "#8a6f4d"]`, where 0 is the lowest value of the map and 1 the highest |
| `dial` | None | A slider of the lab that sets others, with no effect of its own. Nodes that it sets name it in `led`, such as `"led": {"scale": 12}`, and have its `value` in their own `p` too. A reader can ignore both |
| `text` | None | `text` is an explanation. It has no output and no effect |

Roots and powers keep the sign of the noise. Dividing by 0 gives 0. Values have no unit. In `today`, 1 is 1,000 m. A new operation or kind of noise can be added to both without a new `version`. A change to an existing formula or to this format needs one in both the lab and `NoiseGraph.cs`.
