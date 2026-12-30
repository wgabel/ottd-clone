# Color principles

These rules add to the [visual style](VISUAL_STYLE.md).

The project owner approved these principles on 2026-12-25. Parts marked *planned* are agreed as a direction but not built. They need a described and approved feature first.

Color is a budget and the player's attention is what it buys. Every strong color says "look here".

## Principles

1. **Brightness first, then saturation, then hue.** Every view must be readable in grayscale. Forests and shade are dark, land is in the middle, clearings and track are light.
2. **Few hue families.** A map uses one family for land, one cooler family for shade and one small accent. A new object picks from the palette. A new hue needs a reason.
3. **About 70% quiet ground, 25% supporting objects, 5% accents.** A screen full of accents has failed.
4. **Saturation follows importance.** From weakest to strongest: land, scenery, buildings, trains, things that need attention, signals.
5. **One color, one meaning.** Red is stop or impossible, green is go or allowed, amber is waiting. This holds everywhere, also while building. The one exception is the graph of a [route](GAME_DESIGN.md#routes), where red is uphill and green downhill, approved on 2026-12-30. Nothing in the scenery may look like a signal.
6. **Never color alone.** Each state also needs a shape, icon or position.
7. **Remove before you add.** If something is hard to see, first quiet what surrounds it.
8. **Shade is another color, not a darker one.** It is always cooler than the sunlit side.
9. **Color shows recovery.** Ruins are gray and dusty. Revived places subtly gain cleaner paint, richer greens and warm windows. *Planned.*

## Zoom

| Level | Question it answers | Show | Drop |
| --- | --- | --- | --- |
| Near, up to about 130 m | What is it like here? | Paint, ink, rust, flowers | Nothing |
| Mid, about 130 to 500 m | How does this area work? | Track, signals, trains as clear shapes, forests as dark masses | Flowers, small texture, most inner ink |
| Far, above about 500 m | How is my network doing? | A map drawn in the same palette with symbols of a minimum size | Single trees, shadows, grain. *The drawn map is planned.* |

## One palette

All maps have the same colors: olive and straw land, cool blue shade and rust as the accent. The owner removed the other map styles on 2026-12-29. New ones need textures and an approval.

`Palette.cs` holds the colors by role. `Textured` is for land with textures. `Comic` is for the comic look, and for models in both looks. Never write such a color anywhere else. Shaders receive theirs from it.

## Check a change of color

Look at near, mid and far views of both looks in color, in grayscale and in a simulation of color blindness. Track, trains and signals must stand out in each. `F1` switches between the looks in the desktop game.
