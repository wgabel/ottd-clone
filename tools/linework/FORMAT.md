# Drawing files of the linework tool

A drawing is a JSON file. The [linework tool](index.html) writes it with **Save drawing** and reads it with **Open**. Everything but `format`, `version`, `layers` and the points of a line can be left out. The same text can be pasted into the tool with `Ctrl+V`, where a click places it. A file with a mistake is refused with a message that names the layer, and the open drawing stays as it is.

```json
{
 "format": "linework",
 "version": 1,
 "style": { "color": "#b5765f", "width": 2 },
 "layers": [
  { "name": "Fan", "kids": [
   { "name": "Ray", "line": { "pts": [{ "x": 0, "y": 0 }, { "x": 60, "y": -100 }] } },
   { "name": "Bow", "line": { "dots": "both", "pts": [
    { "x": -50, "y": 0, "o": { "x": 0, "y": -28 } },
    { "x": 50, "y": 0, "i": { "x": 0, "y": -28 } }
   ] } }
  ] }
 ]
}
```

- X grows to the right and Y **down**. The mirror axes of the tool cross at 0, 0. One unit is one pixel at 1×.
- `style` holds settings for all lines that do not have their own. When the tool saves, it leaves out settings that have their default.
- Layers run from the back to the front, the other way round than in the list of the tool.

| Layer | |
| --- | --- |
| `name` | Text |
| `hidden` | `true` leaves it and its children out of the picture |
| `line` | The line. A layer without one is empty |
| `kids` | Layers inside this one, drawn in front of its line |

| Line | Default | |
| --- | --- | --- |
| `pts` | | Two or more points with `x` and `y`. `i` and `o` are the handles before and after the point, **relative to it**. A piece without handles is straight |
| `closed` | `false` | Joins the last point with the first one. Needs three points |
| `color`, `width` | `#b5765f`, 2 | Colors are always `#` and six digits |
| `grad`, `color2`, `dir` | `false`, `#f3cdb4`, `along` | Gradient from `color` to `color2`. `along` runs from start to end, `x` left to right, `y` top to bottom and `edge` from the edge to the middle |
| `border`, `bcolor` | 0, `#1a0f0b` | Thickness on each side |
| `bevel`, `depth` | 0, 60 | Size of the lit edge, and its strength from 0 to 100 |
| `cap`, `join` | `butt`, `miter` | Ends are `butt`, `square` or `round`. Corners are `miter`, `bevel` or `round` |
| `dots`, `dot` | `none`, 4 | Dots at the `start`, the `end` or `both`, and how wide they are. Closed lines have none |
| `fill`, `fcolor` | `false`, `color` | Fills a closed line |

Mirror images are ordinary lines. The tool finds them by the places of their points, so write both sides with the same order of points.
