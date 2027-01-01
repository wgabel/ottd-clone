# Visual style

Read this before you change how anything looks in the desktop client. It says what the picture should look like, why, and how the code does it. The owner approved the direction on 2026-12-24 and chose the details by comparing versions in the game.

The world is grimdark: ruined, rusty and overgrown, seen through **an inked comic book**. It should look drawn by hand with a pen and a brush, not rendered. Grimdark comes from the subject and the muted colors, not from a dark picture or a dirty filter.

All maps share the same colors. The [color principles](COLORS.md) say how to choose them. Many pictures here are older. They show the comic look, and some have colors of map styles that were removed on 2026-12-29.

![Mixed forest, a clearing, ruined land, dry land, a large forest and the map of moisture](visual-style.jpg)

The last picture is a map on `F9`, not the normal look. This map of moisture no longer exists.

**The look is changing.** On 2026-12-28 the owner gave pictures of Humankind and Age of Wonders: Planetfall as the example and said that the comic look may go. The new look comes in steps, and each needs its own approval:

1. Land, rock, light and water. Approved and built with textures, see [Textured land](#textured-land). A first version as an oil painting was rejected.
2. Shapes of cliffs, and dense forests. All ravines have [cliffs from stitched rocks](superpowers/plans/2026-12-29-stitched-cliffs.md). The owner is still changing them.
3. Fields with hedges, places, and subtle signs of coal and iron.
4. Trains and buildings without ink. Built on 2026-12-29 with smooth light and simple patterns, but without textures of their own.

**One switch.** On 2026-12-29 the owner decided that textures are the default on every map and that everything of the comic look sits behind one switch: `F1`, or **Look** in the options. The comic look means ink outlines, brush marks, torn edges of shadows, two hard tones, paper grain, drawn highlights and painted land. In shaders the switch is `textured`. Never add a separate switch for a part of it. The owner also removed the map styles Cold valley and Violet desert.

The rules below about ink, paint, grain and highlights hold only for the comic look. The ground of places, old roads, burnt earth and small craters is still painted in both looks, because it has no textures yet.

## The five principles

1. **Hide the hard edge of 3D.** Models are simple. Pen strokes, brushed borders and uneven shapes make them look organic.
2. **The pattern belongs to the thing.** Brush marks, ink and shade are fixed to a surface. They never slide over it and never stick to the screen.
3. **The network comes first.** Track, trains and signals stay readable at every zoom. The land gets calmer as the view gets wider.
4. **Few objects, much paint.** The ground shader paints detail. Real objects only add a few accents.
5. **Everything is a layer.** Each effect can be switched off, and none of them can change the game.

## Rules

### Ink

- Outlines are short separate strokes with their own width, bend and gaps. Never draw a continuous straight line along the edge of a mesh.
- Outer edges are heavy. Inner ones are thin or missing.
- Ink is a dark, strong shade of the color it belongs to. Only the rims of signals are black.
- Strokes come from the edges of the model, not from a filter over the screen, so they do not crawl when the camera moves.
- Fine strokes disappear first when the view gets wider.

### Color and light

- Paint is flat and has two main tones, one for the sun and always a different, cooler color for the shade. A brushed border divides them. Never use smooth shading.
- Gradients are made of brush dabs.
- Ambient occlusion is painted in steps of the shade color, never as a soft gray blur.
- Pure red and green mean stop and go, in signals and in tools. Scenery takes its colors from the palette of the map.
- Soft light puts thin cold haze and the shadows of drifting clouds over the land. Light is warm in the openings and cold under clouds. Strong glow belongs only to lamps, lit windows and the molten slag of steelworks.
- Chimneys in the industry of a city smoke, and so do those of mines, steelworks and the large farm. The smoke is a row of flat inked lumps in the color of footings that rise, drift and shrink. It disappears in wide views.
- Clouds drift at about 6 m/s with the wind. Like wind they ignore pause and game speed. Land, plants and vehicles share one shadow, and things keep their own shadows under clouds.
- Clouds get weaker when the view gets very wide, so that the regions of the land stay readable.
- Paint never gets brighter than white, or it would start to glow.
- Paper grain is fixed to surfaces and stays about one pixel wide.

### Highlights

- Highlights are cream pen strokes and hard dry brush marks, never soft spots.
- Only metal, rust, rails and glass have them, and never in shadow or under a cloud.
- The angle to the sun decides how many marks show. It never moves them.

### Things that move

- Brush marks, ambient occlusion and the edges of shadows travel with a vehicle. Take their pattern from the coordinates of the model, never from the map or the screen.
- Wind bends plants in the shader only. Paint and ink must use the same function, or outlines come off. Wind ignores pause and game speed.

### Land

- Grass, earth and concrete each have their own colors and brushwork. Inside a patch the paint is a quiet wash with only a few crisp strokes on top.
- The border between two kinds of ground carries most of the look. It has ragged blades of grass, a thin broken dark line and dry dabs around it.
- Flowers grow in drifts of mostly one color: pale, warm or violet, in the shades of the map's palette. Never on earth or concrete.
- At most one flower clump, edge tuft or piece of rubble stands on every 50 square metres on average.
- Everything decorative follows the [maps of the land](../AGENTS.md#maps-of-the-land). Never place something with its own private noise.
- Trees, plants and objects keep clear of track and come back when it is removed.
- Trees differ in size, which the owner asked for on 2026-12-27. Forests have old parts with tall trees and young parts with low ones, about 110 m across, and neighbors differ too. Edges and clearings are mostly saplings with a few tall trees between them. On green mountains they get smaller and rarer towards the tree line.
- The floor of a forest gets dark as the view gets wider, because the shadows between trees are lost there. It follows the same map as the trees, so forests stay dark masses with light clearings. Close views do not change.

### Textured land

![The edge of two countries, a farm, a meadow at a forest and table mountains of the workshop](textures.jpg)

Approved by the owner on 2026-12-29, who also made the textures. It replaces the oil painting of 2026-12-28, which the owner rejected.

- The land is made of painted textures with bumps, like in large games. `F1` switches to the comic look, and `--look comic` starts with it.
- [How much grows](GAME_DESIGN.md#vegetation) decides what kind of ground a place has. Bare soil, dry grass, meadow and forest follow each other on one scale, and only neighbours on it ever touch. Approved by the owner on 2026-12-29, because textures placed by noise looked random.
- Most land is bare or dry in both countries. Green lies at water and in hollows.
- **Streaks run downhill**, long faint ones in all views and thin ones in close views. They follow the wide shape of the land and fade out on tops and in hollows. They carry each kind of ground a little into the next.
- Ash lies only in small patches at ruins. Salt lies only on level ground in the driest parts.
- Swamps, shores and stones keep textures of their own.
- Each kind is a **family** of textures: a main one, a companion in patches of some 30 m, and small accents. Accents fade out in wide views, so that the network stays readable.
- **Countries** are large parts of the world whose open land has families of its own: golden steppe, and plains with yellow-green grass and turquoise patches. Bare soil in both is pale earth. One country stretches over several regions. The map `country` decides where they lie. Forests, shores and rock are the same in both. Only the picture knows about countries.
- **Textures never meet in a hard line.** Every border is wide and torn by noise of several sizes, and what stands higher in a texture shows first, so grass reaches between stones. From afar textures only fade into each other. The owner asked for this. Never blend with a cut-off.
- Only the border of bare rock stays narrow, because nothing can be built there. The water line is exact.
- Trees never stand on salt or bare earth. Swamps are patches of mud between wet meadows.
- Most mountains are slate or limestone, each over a large area. Tables, which only the mountain workshop still has, have level layers of red rock. Volcanoes are basalt, and alpine summits have pale ash.
- All textures lie in the same light. Red ones are toned down, because red means stop. Bumps on flat land stay small and never look like hills.
- **Shadows are exaggerated.** The owner asked for it on 2026-12-31, with the sun where it is. Shade is a deep blue, about a third as bright as sunlit land. Land that turns away from the sun gets dark faster than in nature, because the sun stands 34° high and gentler hills never cast a shadow. Level land is as bright as before. The colors are `Daytime` in `Palette.cs` and the falloff is `lighted` in `terrain.gdshaderinc`.
- The sun is low and warm, and shade is blue. Blue haze lies over the far side of wide views. Water is turquoise at the shore and blue-green in the deep.
- Ground of places and old roads keep their old patterns for now, with softer edges.

`terrain.gdshaderinc` chooses and mixes the textures for each pixel, so nothing is stored and every random world gets its own mix. `Terrain.cs` lists them with their size and tint and prepares them on a worker while the first world loads. The files are in `terrain/`. Bare earth follows the chance of earth in the soil sheet softly instead of the splats, so it is the one place where the picture does not show exactly what `Surface.cs` says.

To add a texture, put `name.webp` and `name-tilt.webp` with 512 by 512 pixels in `terrain/`. The first holds the color and in alpha the height, with a middle of one half and a spread of 0.16. The second holds the normal map in red and green, with green up. Then add it at the same place in `Terrain.cs` and `terrain.gdshaderinc`. Large drawn shapes repeat visibly, so avoid them. `snow`, `ice`, `mineral-plain` and `anthracite` are not used yet.

### Hills and mountains

![Mountains in the comic look](mountains.jpg)

- Bare rock means that nothing can be built there, and grass means that it can. Never draw one as the other. The border follows the rules of the game and only its edge is brushed.
- Rock looks carved by water. Gullies run down the slope, small ones join large ones, and rounded ridges stand between them. The owner chose the mountains of the game Songs of Silence as the example. Grass hills are round, with pen strokes down the shaded side and light ones towards the sun.
- Ink lies in the bottom of the gullies, in lines that swell and thin out on the way down. Never draw ink along the edges of triangles, and never show the triangles themselves. Brush strokes run down the slope too.
- Tables, towers and volcanoes have rock of their own color, from `Palette.cs`. In games only volcanoes are left of these. The rock of tables lies in level stripes. Where two kinds meet, their colors lie beside each other in dabs. Mountains in games have no ash on their summits, no drawn gullies and only a little ink, like the ranges the owner chose in the workshop.
- Rock is warm where the land is dry and cool where it is wet. The foot of a cliff is darker. The highest summits are covered with pale ash, which reaches farther down on ridges than in gullies.
- Cuttings and banks show bare earth. A steep wall divides neighbouring tracks at different heights.
- Land that the player shaped with the brush looks like the natural ground around it, with the same paint, light and contour lines. Never paint it as bare earth, because large brown patches hid its shape. The owner decided this on 2026-12-27.
- On flat land nothing changes. Strokes that suggest slopes appear only where there is one.

### Contour lines

Approved by the owner on 2026-12-26.

- They are information and not decoration: thin, evenly wide on the screen and never painterly. They are the one exception to the rules for ink, so they have no gaps, no bends and no brushed edges. They bend only where the triangles of the rules do.
- A thin line stands for every 2 m of height and a bold one for every 10 m. Dashed lines lie below the plain. The edge of a hollow has a line 10 cm below the plain.
- The plain, bare rock, water, cuttings and banks have none.
- They are neutral gray, the same in light and shade, and the land shows through. The owner found the first ones, almost black and opaque, too strong on 2026-12-29, and then asked for the gray a little stronger and wider. `L` steps through five versions in `Ink.cs`, so that the owner can choose one. Track, trains and signals lie over them.
- Wide views lose the thin lines first. Thin lines also fade where they would run into each other.
- They show only while the player holds a tool, and in workshops. The owner approved this on 2026-12-28. The options also keep them on or off. `contoured` in `ground.gdshader` draws them from the height of the land.

### Grid for track

Approved by the owner on 2026-12-30, as thin and quiet lines every 10 m and stronger ones every 100 m.

- It shows only while the player holds the track tool. `F3` and the list of the tool switch it.
- Lines follow the relief of the land and are always equally wide on the screen. They are pale, unlike the gray contour lines, and thinner than region lines. Both kinds fade before they run into each other.
- The strength and color are a first version that the owner has not seen yet. `gridded` in `ground.gdshader` draws them.

### Chevrons on track

Approved by the owner on 2026-12-29, who gave a picture of the shape.

- While the player holds a tool, thick chevrons with pointed tips and narrow gaps run along the track. They have the color of the block and a thin dark edge, and never pure red or green.
- They point where trains may go. On track that is open both ways they point each way in turn, with wider gaps. A thin plain line means that no train can pass.
- They have the same size on the screen at every zoom, turn with the track and do not move. A stretch without room for them has a plain line.
- Trains cover them, as the owner asked on 2026-12-29. They lie over the land, trees and buildings.
- `Chevrons.cs` makes them and `lines.gdshader` draws them around the marks that vehicles leave in `carried.gdshader`. `RailMap.Ways` says which ways are open, also for the CLI.

### Slope of new track

Approved by the owner on 2026-12-30.

- New track goes from yellow to deep orange, which is the steepest climb that the world allows. Below 0.5% it counts as level and stays green. Red means only that it cannot be built.
- The first line beside the pointer tells the slope and the climb, with a short stroke that leans the same way.
- Finished track shows no slope. The owner chose the graph of a route for that. `BuildOverlay.cs` has the colors.

### Graph of a route

Approved by the owner on 2026-12-30. `RouteGraph.cs` draws it on the paper of the window.

- A thick line shows the height of the track. Uphill is red and downhill green, from pale to strong at the steepest climb that is allowed. Below 0.5% it has the color of the ink.
- Dashed lines with names mark the stops and short strokes the depots. Words that would overlap are left out.
- Less than 10 m of difference never fills the graph, so that nearly level track does not look like mountains.
- The place under the pointer has a gold ring on the map, in the usual view and in the plan view.

### Plan view

Approved by the owner on 2026-12-30, after the look of the railway signal lab, a web page that replays trains on a map.

- The camera swings straight above the land in half a second. The view lies like the small map and does not turn. It is only another picture of the same game.
- Land is plain beige without textures, plants, buildings, shadows, haze or glow. Lakes are flat pale blue and rock is flat gray, exactly where the rules forbid building.
- Track is a thin dark line. Trains are thick bars of true length that bend with the track, with a dark dot at the front and their number. Their color is that of the goods most wagons are for, and gray without wagons.
- Claimed track ahead of a train is blue. Signals are triangles, path signals diamonds. Only they use pure red and green.
- Places are gray circles, freight yards and depots pale shapes. They have the same names and numbers as in the usual view.
- It is only for looking. The owner decided on 2026-12-30 that nothing can be built or removed there for now, so its tools are switched off. Windows and orders for trains work as usual.
- Where names would overlap, only the first shows: places, then freight yards, then depots.
- A dark version and the time slider of the lab are not part of it.
- `PlanView.cs` draws everything on the land, `planned` in `ground.gdshader` the land and `PlanColors` in `Palette.cs` holds the colors. The owner has not seen the colors of food, coal, iron and steel yet.

### Region lines

Approved by the owner on 2026-12-28, who gave a picture of Humankind as the example.

- A line runs along every side between two [cells](GAME_DESIGN.md#cells), also where the outermost ones end. It is plain and unbroken. The owner rejected dashes and a highlight for one region.
- Sides are straight, exactly as in the rules. The lines follow the relief of the land like contour lines and are always equally wide on the screen.
- They are wide and quiet: about 5 pixels on a screen 1080 pixels high, and the land shows through. The owner found the first ones, thin and opaque, too strong. The owner also rejected a dark edge along them.
- They are pale cream, the same in light and shade. Unlike contour lines they also cross rock, water, cuttings and banks. Track, trains and signals lie over them.
- They are on at the start. `F12` and the options switch them. `bordered` in `ground.gdshader` draws them and `RegionLines.cs` tells it where cells are.

### Fields of the city

Approved by the owner on 2026-12-30. The strength and colors are a first version that the owner has not seen yet.

- Thin pale lines run around the [fields](GAME_DESIGN.md#land-of-the-city) of the city and around those it takes before its next checkpoint.
- The fields of the district that grows now have a bold yellow outline and a weak yellow tint. Parks have a weak muted green, never the pure green of signals.
- Lines show in wide views and fade when the player zooms in. `F12` switches them together with [region lines](#region-lines).
- `FieldLines.cs` says what becomes of each field and `fielded` in `ground.gdshader` draws it.

### Main roads of the city

The [main roads](GAME_DESIGN.md#land-of-the-city) are painted like [old roads](#old-roads), but in good order. They fade over the last 300 m. `OldRoads.Pieces` puts both into one picture.

### Buildings of the city

Approved by the owner on 2026-12-31 as a study made outside the game. Nobody has seen the version in the game yet.

- The [rules](GAME_DESIGN.md#land-of-the-city) say which buildings a district has. Each kind can be told by its roofs from far away: orange tiles in the old town and garden suburb, old blue-green copper in brick quarters, flat tin on flats, and saw teeth with chimneys in industry.
- The centre has teal, rose, ochre and cream towers of stacked boxes, each a little smaller and beside the one below, with balconies, bays and lit windows. Higher towers are lighter. They are few and wide, because many thin ones looked like one lump.
- Buildings are about 70% as large as those around other places.
- Small streets are narrow roads without a line in the middle. The ground between buildings is trodden, and dark and dirty in industry. Flats and gardens keep grass.
- `TownPlan.cs` in Transport.Presentation says what stands where and `Town.cs` what it looks like at the moment. `TownModels.cs` in the client has about 30 models, which are stretched to the size of a building. `trodden` in `ground.gdshader` paints the ground. Colors are in `Palette.cs`.

### Lakes and swamps

![Lakes in the comic look](lakes.jpg)

- Open water means that nothing can be built there, and mud means that it can. Never draw one as the other. Puddles in a swamp stay small and brown.
- Water is clear. The bed is painted on the flat plain below it: sand off a beach, dark earth elsewhere, with stones and weeds. It is clear at the shore, fades in steps made of dabs and is gone after about 30 m. The deep is dark paint. The owner approved this and the waves on 2026-12-26, instead of still, opaque water.
- Even the shallowest water is clearly blue. The border follows the rules of the game, never moves, and only its edge is brushed. Wet earth lies around it.
- Broken strokes of foam roll to every shore, one about every 5 seconds, from about 8 m away. They never form a closed ring and they end at the bank. Keep them calm, so that the network comes first.
- Short strokes and slightly lighter and darker water drift with the wind on open water. The bed never moves.
- Waves belong to the wind. They ignore pause and game speed, stop with its switch and fade out in wide views, where water is flat and quiet.
- Reeds stand up to about 8 m from the shore, irises right at the bank and water lilies farther out. They grow in patches from the map of reedbeds, not on dry shores, and leave most of the water free, so that it still reads as water. They hide with the Paint option and in views wider than 200 m, asked for by the owner on 2026-12-26.
- Water has no mirror reflections, no sun glitter and no smooth gradient.
- A swamp is dark mud with moss on its higher spots, reeds, ferns and dead trees. Few living trees grow in it.

### Beaches and dunes

![Sand in the comic look](sand.jpg)

- Beaches and dunes are the same sand: flat and pale, in three quiet tones, with groups of short straight strokes for ripples. Never bend the ripples, because they would look like hills.
- Sand is clearly paler than the ground around it.
- The edge is torn by dabs and a beach gets wider, narrower and stops. Beside the water the sand is wet and dark.
- Only dry tufts, stones and a few dead trees stand on it. Old concrete shows through.

### Actors

![A coal mine, an iron mine, a steel mill and a scrap pile of an older version](actors.jpg)

The owner chose this look on 2026-12-26 with five example pictures: distinct, detailed and grown into the land.

- Each kind has one landmark that no other has, and it reads from far away. A coal mine has a pit and a tall headframe, an iron mine a mill like a staircase, a steelworks two furnaces with slag, a village a water tower with huts on top, a farm fields and a wind pump, a sawmill a long open shed with saws and logs, a quarry a round pit with an excavator, and a brick kiln three ovens like bottles. The owner has not seen the last three yet.
- Around the landmark stands a crowd of small sheds, awnings, fences, barrels and wires. Never a few large boxes alone.
- An actor changes the land around it. Slag runs out of a steelworks, soot lies around a coal mine, red mud runs from an iron mine, and old fields surround a farm. Roads lead away from most of them.
- The [ground of a place](GAME_DESIGN.md#ground-of-a-place) has the paint and pattern of its kind: paths and gardens around a city, soot drifts at a coal mine, rust-brown mud at an iron mine, grey ash at a steelworks, fields at farms, sawdust at a sawmill, ochre mud at a quarry and broken bricks at a kiln. The colors are `Places` in `Palette.cs`. It gets a little stronger in wide views.
- The ground never ends in a sharp edge or a line. It falls apart into blots and dabs over the outer 80 m, and fields end one by one. The owner asked for this on 2026-12-27. Nothing is painted outside the real border, so a yard on paint always works.
- Slag, soot and mud reach about 100 m and are only paint. The player can build on them. Nothing decorative grows on them.
- Models of the middle stay within 41 m, because track may pass at 45 m. Around it stand smaller buildings in rows along the hill, dense near the middle and scattered farther out, see [outskirts](GAME_DESIGN.md#outskirts). They are as large as buildings are beside a train and never taller than the landmark. Each fits a plot of 16 m and is at most 9 m deep, except fields.
- Actors show their front to where the camera stands when a game begins.
- Molten slag glows orange, never red. It is the only strong glow besides lamps and lit windows.

### Old roads

[Old roads](GAME_DESIGN.md#old-roads) are paint on the ground and never add an object.

The owner rejected the first look, a smooth pale band, on 2026-12-27 and gave pictures of ruined streets as the example.

- The surface is dark asphalt that broke into angular plates. Cracks follow the edges of plates, swell and end. Never draw them as loops.
- A broken line of worn paint runs along the middle and ends before a junction. Its color is a dull straw and never amber, which means waiting.
- Pale dust lies on the asphalt in drifts and along both sides as a shoulder. Loose stones lie in heaps, mostly at the edges.
- The worse the condition, the fewer plates are left and the more the land shows through. At 0 nothing is painted.
- The colors are `Asphalt` and `Marking` in `Palette.cs`. Dust and stones take those of earth and concrete.
- Shoulders are torn by dabs and plates break off at the edge. Never draw a line along a road.
- Stones and cracks disappear first when the view gets wider, then the plates.
- Track comes first. In wide views a road is only a faint line, always weaker than track.

### Trains

- The three locomotives are steam engines with a boiler, a chimney, a cab and coal behind it. The better one is larger, with more wheels and domes, and the largest has plates beside its chimney.
- Every resource has a wagon with a shape of its own, so a train tells from far away what it carries: covered for food, high iron walls for coal, low red ones for ore, tubs for clay, blue boards for bricks, tall stakes for lumber and a flat wagon for steel. What lies on it shows how much it holds.
- Built on 2026-12-29. **The owner has not seen it yet.**

### Freight yards

- A yard is a place of work, never a stop for passengers. It has no platform and no roof over the track.
- A rusty gantry crane spans the tracks, about twice as high as a wagon. Coal, iron ore and clay lie in heaps between low walls, steel, bricks and lumber in stacks and food at a plank shed. Every good has a bay of its own.
- The heaps show the real stock in five steps.
- Every track where trains stop has a loading floor of worn concrete, level with the rails, and a board with dark and cream stripes at both ends. Tracks where trains cannot stop have neither.
- In wide views the floor becomes a pale band over the rails, so that tracks can be counted.

### Interface

The owner asked for one uniform interface on 2026-12-26, gave mockups for it and then corrected the first version. These are the owner's decisions:

- Nothing has rounded corners or a border around it, except the stops of a route while the player edits it. That edge shows that a stop is a block to drag. Round buttons and thin square text buttons are fine.
- The stops of a route hang on a dark red line with their numbers. A small arrow between them shows the way and a dotted line leads from the last one back to the first. The owner asked for this on 2026-12-27 and rejected a schematic map of the line in the train window.
- A window is light paper that fades into the land until nothing is left. It has a large picture at the left and its words at the right. It does not follow the place it is about.
- Text in windows has distinct kinds: a large serif name, a spaced narrow line below it, narrow text for facts and serif italics for remarks.
- The panel of a place that makes goods has little text: a block for production and one for what it needs. Each good has its amount, its change in a day and a bar. The numbers of places are not shown. The owner asked for this on 2026-12-28.
- The middle of the bar at the top is art deco linework in copper on navy: bars with goods on both sides of a round plate for the city, with its title, its level, a half ring for its growth and five small circles for levels. All of it stands on dark ground that hangs from the bar, because the land behind it can have any color. The owner designed it in steps on 2026-12-30 and rejected a first version with thin lines and circles that floated over the land.
- The rest of the bar at the top is a light gray strip with small icons and small text. The one at the bottom is dark mist without an edge.
- The pictures of windows in `pictures/` are placeholders, cut from the mockups. Animated smoke is paused.

How it is built:

- Everything is built from the same parts. If one is missing, extend it instead of making another.
- `Ui.cs` holds the colors, fonts, themes and kinds of text. `Ui.Mist` makes every background that fades. `Ui.Pin` fixes a control to an edge of the screen.
- `Pictures.cs` holds every icon, also those of goods. Name a new one in `Picture` and draw it there. Its tint is also the color of its bars. Icons are made for the dark, so on paper they stand on a dark disc, and goods also in the bar at the top.
- The icons of goods are the owner's line icons, chosen on 2026-12-28. They lie in `pictures/` as white files named `goods-*.webp`, and `Pictures.cs` gives each its tint. Lumber, clay and bricks have none yet and are drawn in `Pictures.cs`, as the bolt for energy is.
- `IconButton.cs` is the only button with an icon: round in bars, square in windows and a row in menus and in the bar at the top. What is chosen or open is gold.
- `LineArt.cs` draws files of the [linework tool](../tools/linework/FORMAT.md) from `linework/` with their curves, so that they are sharp at every size. It leaves out borders, bevels and shapes of ends and corners. `CityPlate.cs` puts the goods and the city on such a drawing. Hidden layers of the file say where words and buttons go, so the layout can be changed in the tool. Keep the names of the layers. The icons in it are part of the drawing.
- `PopupWindow` is every window, menu and message. Set `Title`, `Subtitle` and `Image` and fill `Body`. Paper windows open at the same place, one at a time. Menus and messages are dark mist. All of them fit their content and scroll when they are too tall.
- `RouteList.cs` draws the line of a route and the blocks of its stops. `Ui.Choice` is one of several answers, and `Ui.Strip` the background of what matters most in a window. A window folds its picture away with `ShowsPicture` while the player chooses something on the map.
- `TrainStrip.cs` draws a train from the side in its window. It uses the models of the map in a small world with a sun of its own, and draws them again only when something changes. It shows only what is not scrolled away, because a train can be very long.
- `ScaleBar.cs` shows a round distance in metres or kilometres at the lower left. It follows the zoom. The owner asked for it on 2026-12-28.
- `SlideMenu` is a vertical list of small buttons. The one for track is a horizontal row of pictures without words, just above the bar and with little mist around it. The owner asked for this on 2026-12-30, after a vertical one, so that it hides less of the map. The hint of each button begins with its name and key. A menu with tools stays open while the player holds one of them.
- `SlideBar` is a bar whose buttons slide out menus. It shows one hint where it covers no button.
- `LoadingScreen.cs` covers everything while a world is prepared, at the start, for a new game and for a save. Each step has a line with the time it took and a total stands below them. It closes by itself and writes the times to the log of the game. The owner approved this on 2026-12-27. Pictures made with `--write-movie` skip it.
- Fonts are Barlow Condensed and Alegreya, both under the SIL Open Font License, which lies beside them in `fonts/`. Fonts and pictures are read as plain files. An exported game must include both folders, and `linework/`.

### Guide for agents: art deco interface

The owner asked for this guide on 2026-12-30. The city plate at the top of the screen is the example to follow. Whether the other bars and windows change to this style is not decided, so ask before you restyle one.

What the owner decided:

- Linework is copper on dark navy: straight lines, half circles, diamonds, stepped shapes and small dots at the ends of lines. Both sides mirror each other.
- **Dark ground behind everything.** The land can have any color, so no line, dot or number may float over it.
- **One connected piece.** What belongs together touches. A thin dark bar joins two parts that would otherwise stand apart.
- **Compact.** The interface covers as little of the map as possible. Make parts smaller before you add another one.
- The plate names what the city is, such as a village, and not a name of its own.

How to make a new part:

1. Describe it to the owner and wait for approval, as for every feature.
2. Draw it as a file of the [linework tool](../tools/linework/index.html). Write the file with a function in `tools/linework/designs/make.py`, which mirrors halves for you, and save it with `folder=GAME` if the game draws it. [FORMAT.md](../tools/linework/FORMAT.md) describes the files.
3. Show the owner a picture before you write code for the game. Put it over green, sand, red earth and nearly white land, with the longest words and largest numbers that can appear. `node tools/linework/render.cjs file.json picture.png 4` makes the picture of the lines. Say that it is a mockup.
4. Load it in the client with `LineArt`. Use only what `LineArt` can draw: lines, curves, fills, dots and gradients along a line. Extend it if a design needs more.
5. Give a layer that shows a state a name of its own, like `Progress` or `Lit`, and choose in `LineArt.Draw` how much of it shows. Draw it complete in the file.
6. Add hidden layers in a group `Places` for words and buttons and read them with `LineArt.Bounds`. Never write coordinates of the drawing into C#.
7. Write words with the fonts of `Ui.cs` and use `IconButton` for everything that can be clicked, with a hint. A row with an `Inset` or the shape `Bare` leaves the look to the drawing. Clicks beside the drawing must reach the map.
8. Redraw only after a value has changed. Rules and numbers come from the engine, and the terminal shows them too.

Colors of drawings:

| Role | Color |
| --- | --- |
| Lines | `#b5765f` |
| Icons, numbers and what is lit | `#e3ac8f` |
| Dark ground | `#10141f` |
| Plates with words | `#1b2233` |
| Empty part of a ring or circle | `#2c3448` |
| Quiet lines between or inside parts | `#5a4038` |

Words are `Ui.Text`, and gold `Ui.Lit` marks what is open or under the pointer. Pure red and green stay for stop and go.

**Cards.** Approved by the owner on 2026-12-30. The cards of the city lie at the middle of the right edge with a fifth of each in view, a little tilted and one over the other. A band at the left of a card has its color and its picture, so that this part is enough to tell it. The card below the pointer slides out. On its way over the map it is small, and everything that it fits gets a gold ring. `Cards.cs` in the client draws them.

## Tried and rejected

Do not bring these back without asking the owner.

| Idea | Why it was rejected |
| --- | --- |
| Land as an oil painting with visible brush strokes | The owner rejected it on 2026-12-29 and chose textures instead |
| Black spots for coal, solid red soil for iron and brick-like lines of old fields all over the land | Messy and far too strong. The owner rejected it on 2026-12-28 and wants something more subtle |
| Ground of places that ends at a clear border with a thin line | It looked cut off |
| Brush strokes on the ground that bend and flow | They looked like hills and valleys on flat land |
| Rays of light below openings in the clouds | Two versions did not look good. The owner paused the idea on 2026-12-25 |
| Old roads with objects on them | The objects looked out of place |
| A grunge or dirt effect over the picture | The owner did not like it |
| Blocks of pixels along the edges of models | Several versions did not reach the wanted look. The comic book replaced the idea |
| Strong black outlines on everything | Too heavy. Ink in the color of the model looked best |
| One brushed ground of olive and violet everywhere | Replaced by patches of different ground |
| A city plate with thin lines, a ring and circles that float over the land, and wide gaps between its parts | It did not look good, and the land behind it has many colors. The owner asked for dark ground and a compact shape on 2026-12-30 |

## How it is made

All files are in `src/Transport.Client.Godot`. The simulation knows nothing about them.

| File | What it does |
| --- | --- |
| `Sketch.cs` | Collects the faces of a model and makes pen strokes and glints from its edges |
| `Models.cs` | The models, built in code from boxes, tubes, limbs and strokes |
| `Places.cs` | Puts actors and the labels of actors and freight yards on the map |
| `YardModels.cs` | Freight yards with their goods, loading floors and stop boards |
| `ActorModels.cs` | The drawings of actors and of the buildings around them |
| `ActorGround.cs` | The worn ground around actors, as one small picture for each kind that `ground.gdshader` reads |
| `Workshop.cs` | The panel of all workshops for land. `MountainDesign.cs`, `CraterDesign.cs` and `TearDesign.cs` hold their steps and sliders |
| `DetailLab.cs`, `DetailCamera.cs`, `DetailLight.cs`, `DetailPanel.cs`, `DetailTiles.cs`, `DetailModels.cs`, `DetailPictures.cs`, `DetailTricks.cs`, `DetailSource.cs`, `DetailLift.cs`, `shaders/detail.gdshader` | [The detail lab](../README.md#try-procedural-detail), a scene of its own with simple land that gets finer as the camera comes closer |
| `ModelsConceptTool.cs`, `ConceptPanels.cs`, `Concept.cs`, `ConceptMesh.cs`, `Flow.cs`, `ConceptSheet.cs`, `ActorMaker.cs`, `ActorStyles.cs`, `ConceptPaint.cs`, `ConceptExport.cs` | [The models concept tool](../README.md#design-a-model), a scene of its own for concepts of models. It shows plain colors, or clay without one, and none of the comic look |
| `Ui.cs`, `Pictures.cs`, `IconButton.cs`, `PopupWindow.cs`, `SlideBar.cs`, `RouteList.cs`, `TrainStrip.cs` | The shared parts of the [interface](#interface) |
| `GameBar.cs`, `TopBar.cs` | The two bars |
| `Palette.cs` | The colors of the world by role, for both looks |
| `Ink.cs` | Materials, switches of the layers and the texture of brush dabs |
| `Lens.cs` | Soft light, glow and anti-aliasing |
| `Sky.cs` | The drift of clouds |
| `SceneryTiles.cs` | Puts trees, plants, objects and track into batches for each 256 m tile |
| `GroundSheet.cs` | The ground and the numbers its shader needs |
| `shaders/paint.gdshader` | Two tones, materials and painted highlights |
| `shaders/ink.gdshader`, `glint.gdshader` | Pen strokes and light strokes on metal |
| `shaders/ground.gdshader`, `land.gdshaderinc` | The painted ground |
| `shaders/terrain.gdshaderinc`, `Terrain.cs`, `terrain/` | The land from textures |
| `shaders/contact.gdshader`, `carried.gdshader` | Ambient occlusion of the map and of vehicles |
| `shaders/lines.gdshader` | Lines and chevrons on track, below vehicles |
| `shaders/brush.gdshaderinc` | Noise, paper grain and the light below clouds |
| `shaders/haze.gdshader`, `wind.gdshaderinc` | Haze and wind |

`Scars.cs` in `src/Transport.Presentation` holds the lines of slag, soot, red mud and furrows. The ground is painted from them and plants keep clear of them. `OldRoads.cs` beside it turns old roads into a small picture of distance, condition and the dashes of the line, which `old_road` in `ground.gdshader` paints from. `Planting.cs` and `Surface.cs` in `src/Transport.Presentation` decide what grows and lies where. The ground shader and `Surface.cs` read the same numbers and must give the same answer about what the ground is made of. If you change one, change the other.

Random numbers in the painted shaders come from `hash` in `brush.gdshaderinc`, which takes whole numbers and calculates exactly. Never replace it with arithmetic on fractions. Graphics cards round those differently, and then the ground shows straight cuts.

Layers are drawn in this order: paint, ambient occlusion of vehicles, ambient occlusion of the map, ink, glints, haze, lines on track, lamps. Lamps come last so that nothing hides a signal.

### Draw the land

- `Relief.cs` in Transport.World gives the height and how bare a place is. `Earthworks.cs` in Transport.Presentation adds cuttings and banks and makes the triangles of a tile. Land that can be built on has the same triangles as in the rules. Rock has smaller ones, every 2 m in close views and every 4 m in views wider than 500 m.
- The numbers behind the mountains of the game are in `Ranges.cs` for the land and `RockPaint` in `Workshop.cs`. They are the design that the owner chose in [the mountain workshop](../README.md#try-other-mountains). The older kinds there use `Massifs.cs`, `MountainKinds.cs` and `GullyRecipe` in `Erosion.cs`. Spurs follow the slope in the way of `Erosion.cs`, but belong to the land. The owner found details that ignore the slope unnatural, so ridges, crags, grooves and ledges are gone. New land moves the mountains of every world, so raise the save version.
- `Erosion.cs` in Transport.Presentation carves the gullies. It is a formula of the place, only for pictures, and the rules never read it. Small gullies fade where larger ones have their ridge or bed. The idea is explained in [an article about the erosion filter](https://blog.runevision.com/2026/03/fast-and-gorgeous-erosion-filter.html).
- `LandTiles.cs` turns them into meshes. The shader `ground.gdshader` paints both the flat plane and raised land, and draws rock where the land is barer than 1.
- Craters lie below the plain. The plain is one sheet and must not hide them, so `ground.gdshader` draws it farther away than everything else while a hollow is in view. `LandMesh.Level` draws level ground at its true depth, so that buried parts of buildings stay hidden. The usual camera has no perspective, so it looks the same. A shader that reads the depth of the picture must use `place` in `contact.gdshaderinc`, which takes this back. In games nothing is moved.
- Scorched earth is painted in dabs of the dark earth of the palette with soot in the shade color. Hardly any plant grows there, by the rules in `Planting.cs`. Crater walls have no gullies.
- Craters follow pictures of the moon, but overgrown. The owner found the first ones too even and too rocky. Rims are high in some places and gone in others. Rock is the exception. The wall towards the sun lies in the shade, also where it is not steep, because the shade shows the shape.
- The walls of chasms sink into a very dark shade of the ink in steps made of dabs, with a few pale strokes of mist at the bottom. `Dark` in `Relief.cs` says how far down a place is. Ravines are full of trees and ferns, by `Gorge` in `Planting.cs`. Games have [ravines](GAME_DESIGN.md#ravines) in the plain. Rocks stand side by side along their walls, in one row from the edge to the floor. The owner rejected two rows with a ledge. `CliffLand` says where they stand, and they have the soft textures of `cliffs/`. Ravines have no gullies. Never put a shape smaller than about 30 m into the land of the rules, because too few corners make it jagged. Chasms are only in the tear workshop, and the owner has not seen them yet.
- Craters under 40 m are painted flat, by an idea of the owner. `Dent` in `Craters.cs` and `dented` in `ground.gdshader` must find them with the same whole numbers, so that no living tree stands in one.
- `G` in a workshop shows the land as a gray relief. `relief` in `ground.gdshader` lights it from the upper left of the map and `Ink.Relief` hides the haze.
- The mountain workshop has wider views than the game. Above 1600 m `WideTiles.cs` shows only land, with a corner every 16 or 32 m, exactly on the land of the rules. Forests are dark dabs in the shader. The game stays at 1600 m, because track and trains are too small to see from higher up. The owner has not decided on wider views for it.
- The angle of the camera follows the zoom: 48° above the land when the view is 400 m high or more, down to 30° at 24 m. The player can change it by 10° either way. The owner approved this on 2026-12-29. `Pitch` in `Main.cs` holds it. Never assume a fixed angle, and leave room for the lowest one, 20°, where things reach far up the picture.
- **Perspective** in the options is a trial, approved on 2026-12-29. Its strokes, shadows and haze are not finished. The game starts with it since 2026-12-31, by a decision of the owner, and workshops without it. The field of view is 30° from top to bottom, so the horizon never shows. `PlaceNear` in `Main.cs` keeps the camera above the land. The plain is drawn several times as far away, not moved by a distance, and haze closes where the loaded land ends. A shader finds out which camera draws from `PROJECTION_MATRIX[3][3]`, which is 0 with perspective. Sizes on the screen then depend on the distance.
- The camera and the loaded tiles take the height of the mountains into account. `Skyline.cs` looks for summits that reach into the view, so views without any load no more land than on the plain. A click finds the first land in the line of sight.
- The large shape of rock is a smooth surface through the corners that the rules already have, every 8 m. Never ask the maps for every point of a mesh, because that made mountains appear late.
- Tiles around the view are prepared before the camera gets there, those in the picture first. Views wider than 650 m get no fine rock, grass, flowers or stones.
- The shader draws the ink of the gullies, so the ink switch hides it. Thin lines fade out in wide views.
- Brushed borders of shadows move along the surface and never into it, or slopes would get specks of shadow.

### Add a model

1. Draw it in `Models.cs` with `Sketch`. Scenery takes its colors from `Palette`. Use few faces and chunky, slightly oversized shapes. Set `Own` so that strokes without a color get the right ink.
2. Choose the `Stuff` of each part, for example `Rust`, `Wood` or `Leaf`. It decides the brushwork and whether the part can shine.
3. For scenery, add a piece to `SceneryTiles` with the widest view that still shows its ink. Give only plants a sway.
4. For something that moves, use `Sketch.Both(false)`, so that its paint and shade travel with it.
5. Add a rule to `Planting.cs` if it belongs to the land.

### Keep it cheap

- Prepare tiles on worker threads. Do no work for each plant or object on each frame.
- Draw repeated things in batches. Hide small ones in wide views.
- Bake shapes once at startup and let their place on the map vary them.
- Trees and patches should not become more numerous without a measurement. On the owner's computer the time of a frame was spent almost entirely on the graphics card.
- Keep the near and far planes of the camera tight. They also decide how fine shadows are.

## Check a change

- Compare pictures from the same place before and after: close to a train, a normal view, a forest, a ruined place and the whole map.
- Look at a moving train with the camera still. Nothing on it may slide or flicker.
- Switch every option off and on.
- Look at actors with `--actor KIND HEIGHT`, for example `--actor Steelworks 150`. It finds the first one on any map, so it needs no exact place.
- Look at mountains, at a line over a hill and at two tracks at different heights. `--view X Z HEIGHT` opens a place, which you have to find on that map first. `--look comic` starts with the comic look.
- Look for signals at every zoom, and in both looks with `F1`.
- Software rendering in a container shows how things look but not how fast they are. Say so, and ask the owner for the numbers of the FPS meter.
- Offer several versions on a key when the owner should choose. Remove the ones not chosen afterwards.

## Not decided

- Which anti-aliasing stays. The game starts with MSAA 4x and SMAA together, and `F7` steps through all choices.
