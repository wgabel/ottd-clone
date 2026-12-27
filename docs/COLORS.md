# Color principles

These rules add to the [visual style](VISUAL_STYLE.md).

The project owner approved these principles and the three map styles on 2026-12-25. Parts marked *planned* are agreed as a direction but not built. They need a described and approved feature first.

Color is a budget and the player's attention is what it buys. Every strong color says "look here".

## Principles

1. **Brightness first, then saturation, then hue.** Every view must be readable in grayscale. Forests and shade are dark, land is in the middle, clearings and track are light.
2. **Few hue families.** A map uses one family for land, one cooler family for shade and one small accent. A new object picks from the palette. A new hue needs a reason.
3. **About 70% quiet ground, 25% supporting objects, 5% accents.** A screen full of accents has failed.
4. **Saturation follows importance.** From weakest to strongest: land, scenery, buildings, trains, things that need attention, signals.
5. **One color, one meaning.** Red is stop or impossible, green is go or allowed, amber is waiting. This holds everywhere, also while building. Nothing in the scenery may look like a signal.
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

## One style per map

![The same place in Autumn steppe, Cold valley and Violet desert](map-styles.jpg)

| Style | Land | Shade | Accent |
| --- | --- | --- | --- |
| Autumn steppe | Olive and straw | Blue-violet | Rust |
| Cold valley | Moss and gray-green | Deep teal | Dull orange |
| Violet desert | Peach and sand | Purple | Violet, with blue-green trees |

The seed picks the style with equal chances. `world create --style` overrides it. The style is saved with the map and never changes the game.

- A style changes the ground, earth, water, mud, sand, concrete, asphalt, plants, trees, stones, track bed, depots, haze and shade.
- A style never changes signals, colors of waiting and problems, tools, rails, sleepers, trains or the interface.
- `Palette.cs` holds one list of colors per style, named by role. Never write a color that a style changes anywhere else. Shaders receive theirs from it.

## Check a change of color

Look at near, mid and far views of all three styles in color, in grayscale and in a simulation of color blindness. Track, trains and signals must stand out in each. `F10` switches between the styles in the desktop game.
