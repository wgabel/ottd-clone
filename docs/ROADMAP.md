# Transport implementation roadmap

Read [the direction of the game](ECONOMY_PLAN.md) first. It says what the owner wants, what comes next and what is open.

**First playable goal** (from before sprint 1, kept as background) — Build a freight line between a sawmill and a depot. Dispatch two trains, see why one waits, add a passing loop and observe whether the extra goods repay the materials spent on construction. Reload mid-trip and get the same outcome. This is a proposed test of the game design, not a commitment to a specific industry or balance.

## Scenario independence

Verify each construction milestone in an empty open world and an explicitly bounded scenario. Keep Pine Crossing as a reproducible example. A map window controls presentation only. Include a long alignment outside the example and compare the command results before and after reload.

## Starting point

The CLI runs the headless `Transport.Persistence.Session` with one tick clock and one save format. The [traffic model](#traffic-model) with blocks, signals and path signals is built. The Godot client shows and builds track, signals and blocks. It places depots, assembles and sends trains, and shows them between ticks. It draws trees and rails in 256 m tiles that workers prepare, so moving the camera does not rebuild the scene. Worlds have [gentle hills](GAME_DESIGN.md#gentle-hills) and [mountains](GAME_DESIGN.md#hills-and-mountains). Track may climb, which slows trains, and earthworks cost energy. How fast mountains are drawn has not been measured on a real graphics card. Benchmark the linear clearance scan and rebuilding the whole map after each edit before scaling the world. The [sprints](#sprints) say what the game has. Windows export verification remains open. The 16-byte straight line remains a storage baseline. Spatial index, cubic curve and curved grade comparisons remain pending.

**Platform** — Windows desktop first. Godot 4 .NET with Forward+ is the selected graphical client. No browser build. Keep the simulation, CLI and text renderer independent of Godot.

**Scope** — Freight. No train carries people. No money: [energy](GAME_DESIGN.md#energy-storages-and-the-city) from coal pays for everything. No individual citizens. Keep persistent geometry compact, derive visible details on demand and measure the memory cost of indexes and caches separately.

Keep the [architecture contracts](../AGENTS.md). Persist seeds, meaningful edits and active state. A camera never controls simulation detail. Give every experiment a comparison, a failure condition and a stop point. Keep the simplest solution that passes. The extreme scale targets are separate stress tests, not blockers for the first playable route.

## Traffic model

The [approved rules](GAME_DESIGN.md#4-railway-traffic) replace the former model, which reserved track up to the next refuge, reversed trains and limited their number. That code was removed in stage 1. Each stage needs its own [approval](../AGENTS.md#approval-before-implementation).

1. **Track, signals and blocks.** Implemented headlessly, in the CLI and in the Godot client. `Railway` holds two lists, track and signals. A track keeps its shape and the places where its ends join earlier track, so a junction never splits stored geometry. `RailMap` is an immutable view derived from both lists. It holds connections and blocks and finds the shortest way for a train that never reverses. It is rebuilt after each edit and never saved.
2. **Trains and depots (2a).** Approved on 2026-12-24. Implemented headlessly, in the CLI and in the Godot client. A train stores the pieces of track from its last wagon to its next decision. Its blocks and signal lights are derived from them. Every moving train is visited on every tick, in order of its number, which is the simple reference model of the first milestone. Nothing runs while no train moves or can change its mind.
3. **Path signals.** [Approved](GAME_DESIGN.md#path-signals) on 2026-12-29. Implemented headlessly, in the CLI and in the Godot client, and used by many layouts of the [track lab](TRACK_LAB.md). The cost with many trains in shared blocks is not measured. A path is the way that a train already stored, now up to the next signal that faces it. Saved ways tell which pieces hold their block whole. Until 2026-12-29 removing track anywhere made trains forget this.
4. **Wreckage and damage (2b).** Not described or approved yet. Until then crashed trains hold the track until the player removes them.

New track is a straight, an arc or two arcs that meet smoothly.


One rough measurement on 2026-12-24 (one core of a Xeon at 2.10 GHz, Release, .NET 11, 50 and 200 trains of nine vehicles on separate 20 km lines with a signal every 500 m) took 50 to 140 ns per train and tick and allocated about 10 bytes per train and tick. It did not cover congestion or dense junctions. One tick and picture update in the Godot client took about 2.5 ms for 100 trains of ten vehicles (same machine, Debug, no display).

Open: dense traffic measurements.

## Sprints

Decided by the owner on 2026-12-25. The game is built in short increments. The first one is a complete game as early as possible, with barebones systems and some systems missing. Each later sprint adds to it.

- The owner plays the result of every sprint and decides what to keep, change, drop or add. Later sprints are not fixed in advance.
- Each sprint needs its own [approved description](../AGENTS.md#approval-before-implementation).
- The [design of actors, upgrades and cards](GAME_DESIGN.md#how-actors-live) is a collection of ideas for these sprints, not a list of work for the first one.
- Sprints come before the sequence below where the two disagree.

### Toolbar

Approved on 2026-12-25 and implemented in the Godot client. Every action has an icon in one row at the bottom, without words, and a hint while the mouse is over it. Keys are shortcuts. There is no separate mode for building: the player builds while holding a tool.

### Straight and curved track

Approved on 2026-12-26 and implemented headlessly, in the CLI and in the Godot client. The player chooses between straight, curved and [free track](../README.md#lay-track). Straight and curved track follows guiding lines in steps of 10 m and 15 degrees. A bend always turns by 90 degrees and is a quarter of an ellipse, which is a circle when both lines are equally long. The same decision replaced the limit of 30 m within which a branch had to leave its track. Joined tracks may now stay close until they have separated.

### Track beside track

Approved on 2026-12-26 and implemented headlessly, in the CLI and in the Godot client. **Beside** follows existing track at a distance of 10 m, and **double** lays two straight or curved tracks at once. The distance is a rule of the world. Both make [ordinary track](../README.md#lay-track). The owner also decided that freight yards connected to the followed track pay for the new one, because it often begins in open ground.

Ideas for later, each of which needs its own approval: a tool that places signals at even distances, and stamps for one-way roundabouts with their exits.

### Mirrored track

Approved on 2026-12-27 and implemented headlessly, in the CLI and in the Godot client, but the dotted lines in the client have not been looked at yet. Free track that starts at a junction can repeat the [shape of the tracks that join there](../README.md#lay-track), mirrored across the line, along it or both. The guides start only at a shared junction, so that all connections meet in one point and trains can go from every track to every other. The result is ordinary track. A stamp for the whole junction and signals placed with it are not included.

### Crossings, loops and circles

Approved on 2026-12-29 and implemented headlessly, in the CLI and in the Godot client, but never run yet: neither the [example](../examples/crossing-loop-circle.rail) nor the picture has been looked at.

- Mirror images appear before the first click, near every connection, with rings where they start and end. A connection between parallel tracks can be repeated [exactly opposite](../README.md#lay-track), which completes an X.
- Tracks can [cross](GAME_DESIGN.md#crossings). `RailMap` finds crossings from the shapes, so saves did not change. For paths and collisions a crossing counts as a junction.
- **Loop** lays an even turning loop between two parallel open ends, and **Circle** a circle, also touching other track. Both are ordinary track. Exits of a roundabout and its signals are left to the player.

### Chevrons on track

Approved on 2026-12-29 and implemented in the CLI and in the Godot client, but never run yet. The colored lines of blocks became [chevrons](VISUAL_STYLE.md#chevrons-on-track) that show where one-way signals let trains go.

### Freight yards

Approved on 2026-12-27 and implemented headlessly, in the CLI and in the Godot client. [Freight yards](GAME_DESIGN.md#freight-yards) replaced the stations of sprint 1. Several tracks and separate lines can use one yard, and saves changed to format 20.

### Train window and waiting

Approved on 2026-12-27 after the owner tried several versions of the window as a clickable page. Implemented headlessly, in the CLI and in the Godot client, but not tested yet. The [rules](GAME_DESIGN.md#orders) say how a train waits and which order wins. The window shows what the train does, the orders to stop, run and go to a depot, and the stops on a line that leads back to the first one. Freight yards and depots are chosen on the map. A combined wait for a full load with a time limit and one route shared by several trains are not included.

### Routes and slopes

Approved on 2026-12-30. Implemented headlessly, in the CLI and in the Godot client, but not run yet. [Routes](GAME_DESIGN.md#routes) are shared by trains, have a window with a graph of their slopes, and trains can be dragged between them. New track shows how steep it is while it is laid. Saves changed to format 34.

### Train picture

Approved on 2026-12-27. Implemented in the CLI with `train show` and in the Godot client. The window of a train shows its locomotive and wagons [with their contents](GAME_DESIGN.md#4-railway-traffic). The same picture in the window of a depot, and removing or moving single wagons in it, are not included.

### Old roads

Approved on 2026-12-27. Implemented headlessly, in the CLI with `road list` and `map render`, and in the Godot client, but not tested yet. [Old roads](GAME_DESIGN.md#old-roads) join the places of a new world and are only a look. Saves changed to format 24. Trucks, repairs, a road tool, bridges and traffic are not included.

### Bridges and the track lab

Approved on 2026-12-30. Implemented headlessly, in the CLI with `--height`, `--start-height` and `track bridges`, and in the Godot client with `Shift` and the wheel. The [rules](GAME_DESIGN.md#bridges) were checked in the CLI. Placing a raised end with the mouse was tried once in the client. Saves changed to format 35. The [track lab](TRACK_LAB.md) is a map with 32 layouts for heavy traffic. Tunnels and bridges over lakes are not included.

### Higher land and lighter slopes

Asked for by the owner on 2026-12-30 as an experiment. [All land is twice as high](GAME_DESIGN.md#land-height) and trains feel [only a part of a slope](GAME_DESIGN.md#climbing). Both are options of the world, implemented headlessly, in the CLI and in the options that start the Godot client. The owner then could hardly lay track, because the land was too steep, and doubled the limits of track to 14% and 12 m on 2026-12-31. The climb became 20% the same day. Then [track that follows the land](GAME_DESIGN.md#track-that-follows-the-land) was approved and built, because even slopes needed high banks, and trains feel 15% of a slope instead of a third. Agents only built it and did not run it. Craters were taken out of the change the same day. Saves changed to format 40.

[Small hills](GAME_DESIGN.md#gentle-hills) in groups on the plain were approved from a sketch the same day. They are built but not run yet, and the sketch did not use the game. The numbers wait for the owner to play.

### Sprint 1

Approved on 2026-12-25. Implemented headlessly, in the CLI and in the Godot client. [Sprint 2](#sprint-2) replaced its trade, contracts and goal. It asked whether it is fun to connect places and choose cards that let you connect more. Build a line, deliver, choose a card, build further.

| System | In this sprint |
| --- | --- |
| Resource | Coal, iron and steel |
| Actor | Coal mine, iron mine, steelworks and a city that uses steel |
| Freight yard | Built beside track. A train there loads from and unloads to the actor next to it. |
| Train | Repeats its route between freight yards by itself. One kind of wagon carries everything. |
| Contract | Each steelworks and city always asks for an amount of something, and for more each time |
| Card | A completed contract lets the player choose one of three. It is dragged onto its target. |
| Goal | Deliver 500 t of steel to the city. The game shows how long it took. |

The player starts with 5 km of track, one locomotive and three wagons and gets more only from cards. Goods are free to take. Any track can be removed and returns to the supply. 

Left out on purpose: supplies for mines, condition, tools, trust, warehouses, deposits, growth of cities, people, fluids, electricity, prospecting, own industries, blueprints, rarity and new kinds of wagon.

These choices were made while building:

- A day lasts one minute.
- A train stops for 5 seconds and does not wait for a full load.
- Actors take any amount of what they use. With a limit, a train that carries only iron would wait for good at a steelworks without coal. Only what an actor makes has a limit of 200 t.
- Mines begin with 60 t, so the first train finds something.
- A freight yard serves the nearest actor within 120 m. Since 2026-12-27 it serves the actor on whose [ground](GAME_DESIGN.md#ground-of-a-place) it stands.
- Trains turn round in depots on their way.

The numbers should let a game last 30 to 60 minutes and are not tuned. A simple automatic player with one locomotive needed 72, 90 and 150 minutes of game clock on three maps at normal speed. Its first card came after 3 to 6 minutes.

### Supplies of places

Approved on 2026-12-27. Replaced by [sprint 4](#sprint-4). Mines and farms keep what they are given in trade and use it up to make twice as much, as the steelworks already did, and every place shows [how long its supplies last](GAME_DESIGN.md#energy-storages-and-the-city). Saves changed to format 26. The numbers are not tuned. The results of automatic players for the sprints are from before this change.

### Sprint 2

Approved on 2026-12-26. Implemented headlessly, in the CLI and in the Godot client. **The owner has not played it yet.** Sprint 1 gave cards too often and goods for nothing. Now every load is bought with another one, steel pays for track and wagons, and contracts are rare. The [design](GAME_DESIGN.md#energy-storages-and-the-city) holds the approved rules and the [README](../README.md#rebuild-the-land) all numbers.

These choices were made while building and wait for the owner's opinion:

- Track cards, wagon cards and what is left of a started tonne of steel become spare parts, which are used before steel.
- Steel from removed track and wagons went to a connected freight yard. Since 2026-12-27 the [homestead](GAME_DESIGN.md#energy-storages-and-the-city) pays for everything and gets everything back.
- Freight yards, depots and signals cost nothing. Yards store any amount and can stand anywhere on nearly level ground. One that holds goods cannot be removed.
- At a stop a train first unloads and trades, then the locomotive takes coal and then the wagons are loaded.
- At most three contracts wait to be accepted. The first comes after 3 to 7 minutes and the others about 10 minutes apart. They ask for 60 to 120 t, and only for goods that never run out.
- Trains reach 72 km/h instead of 36, because the first test games took five hours. 1 t of coal lasts 3 km, because trains ran out at 2.
- Your homestead makes 4 t of food a day. A train has at most 8 wagons.
- A new world has 13 places. The first ones formed a chain from your homestead to the city. Since 2026-12-28 all places [spread out](GAME_DESIGN.md#cells).

The numbers should let a game last 30 to 60 minutes and are not tuned. A simple automatic player with one train needed 126, 126 and 128 minutes of game clock at normal speed on three flat maps and completed one to three contracts. A person with several trains should be faster, but nobody has tried. [Sprint 3](#sprint-3) replaced its city and the way to get locomotives.

### Sprint 3

Approved on 2026-12-26. Implemented headlessly, in the CLI and in the Godot client. **The owner has not played it yet.** In sprint 2 one train on one line won the game and nothing changed after the first ten minutes. Now a second train can be bought with steel and the city asks for more kinds of goods as it grows. [Sprint 4](#sprint-4) replaced both.

The sprint should show that several trains win clearly faster than one. An automatic player played three maps with up to one, two and three trains on one line, first without craters and then with the usual amount. The table shows minutes of game clock at normal speed until the goal.

| Map | One train | Two trains | Three trains |
| --- | ---: | ---: | ---: |
| Seed 1, no craters | 257 | 225 | 218 |
| Seed 12345, no craters | 305 | 235 | 248 |
| Seed 12, no craters | 297 | 305 | 299 |
| Seed 1 | 261 | 272 | 320 |
| Seed 12345 | 323 | 329 | 337 |
| Seed 12 | 264 | 289 | 283 |

**The goal is not reached.** Without craters more trains save 39 and 70 minutes on two maps and nothing on the third. With craters, which every new game has, one train is the fastest on all three. The player buys its second train only after 72 to 86 minutes, and a game takes about twice as long as in sprint 2.

Two likely causes have not been tested alone. One chain may yield too little steel, because a steelworks makes 4 t a day by itself. The player also needs 640 m of straight track for a passing loop. With craters it built one loop on each map, and without them up to three. It builds a single line and one chain and spends its steel in a fixed order, so a person may do better. Whether decisions stay interesting after minute 30 needs a person to play.

These things came up while building and wait for the owner's opinion:

- Goods that the city does not need yet stay in the player's freight yard beside it, as with every other place. The city does not take them later by itself. A train must load them and bring them back.
- Usual orders are fixed when a stop is added. A new need of the city does not change a route, but a message tells the player.
- Ten steps of growth change how the city looks. After that it stays the same.


### Sprint 4

Approved on 2026-12-29. Implemented headlessly, in the CLI and in the Godot client. The owner began to play it the same day, see [what they reported](ECONOMY_PLAN.md#what-the-owner-reported). Steel was first too scarce and then worthless, and nothing asked for a larger railway. The owner reworked the economy in a laboratory in the browser. Now coal is [energy](GAME_DESIGN.md#energy-storages-and-the-city) that trains and track use every day, and a city grows with what it gets. Trade, contracts, cards, steel as payment, the homestead, places of the player and Rifts are gone from the code. Saves changed to format 32.

A simple automatic player, which is not in the repository, played about 30 random maps. A day lasts one minute at normal speed.

| People | Day |
| --- | --- |
| 500 | About 45 to 63 |
| 1,000 | About 56 to 77 |
| 5,000 | Mostly 100 to 132, once 202, and not at all on a few maps |

- It got stuck between 5,000 and 12,700 people, because it seldom manages to supply steel. **It never reached 20,000.** On paper the places of a map make enough for that, but only just enough coal and clay.
- Its trains collided while its signals stood 130 m apart, and no longer with 200 m or more.
- On one map it ran out of energy after its coal trains got lost.
- Six games of 110 days were the same after saving and loading, and still 3,000 ticks later.

The next steps are in [the direction of the game](ECONOMY_PLAN.md#steps): power and industry, land of the city, and Rifts. Each needs its own approved description.

### Checkpoints and cards

Approved on 2026-12-30. Implemented headlessly, in the CLI with `card` and in the Godot client. The [rules](GAME_DESIGN.md#checkpoints-and-cards) give the city twelve checkpoints instead of two, and each gives one of three cards. All commands, saving and continuing a save were tried by hand in the CLI, and the window and the cards at the edge in the Godot client. Nobody has played a whole game with them, so how fast cards come and which ones are worth choosing is not known. **The owner has not played it yet.**

## Workshops

Development tools for trying land and models. New features get [a lab](../AGENTS.md#a-lab-before-the-game) first. Each workshop needs a separate decision by the owner before it changes a game.

- **Mountains.** A new way to make them with one main shape. The owner sent a design on 2026-12-27 and asked for much larger peaks beside the usual ones, so the workshop can add giants. Green land with trees climbs its mountains up to a tree line, which the owner asked to try the same day. The owner also approved six kinds of mountains for the workshop: alpine, old, tables, towers, domes and volcanoes. All read the same maps, and each part of a world has one kind. There is no lava, ice or sea. The owner tried them and removed domes and the steps ridges, crags, ledges and table land, and asked for smaller and more divided tables. Games used the design the owner chose from 2026-12-27 until the new ranges replaced it on 2026-12-29. What is green can be built on. [Shaping land](GAME_DESIGN.md#shaping-land) is implemented headlessly, in the CLI and in the Godot client, and saves changed to format 22. A place for all goods of the player changed them to format 23 and the homestead to format 25. **Before the final game**, remove the button and command that add goods for testing, see `Railway.TestGoods` in `Economy.cs`. They are the highest parts of the same mountains, by a decision of the owner. See the [README](../README.md#try-other-mountains).
- **New ranges.** On 2026-12-28 and 2026-12-29 the owner found the high peaks of the game bad and old mountains good, gave shaded relief maps as the example, and rejected simulated erosion as too heavy. The land should come from layered noise worked out on grayscale maps. Mountains should stand in strips with some bunching, continue into the plain as hills, and leave regions usable. No crest may be one even line. The owner approved building this into the mountain workshop on 2026-12-29. `Ranges.cs` makes it. The owner chose the numbers on 2026-12-29: a design of their own from the workshop, made lower, with more gaps and smaller hills, because track could hardly get through the first one. The owner approved it for games the same day, together with [ravines](GAME_DESIGN.md#ravines) in the plain. Games use both from save format 29 on. The kinds above are now only in the workshop.

  Measured on 2026-12-29 in 8 worlds, 14 by 14 km each, medium height, one point every 40 m, with the rules by which `Access.cs` finds where track can go: at most 6% climb, at most 5 m of digging and no rock. "Game" is the land that games had before, with medium hills. There are no lakes, craters or ravines. Detours are compared with a direct way over the same grid, between places more than 4 km apart.

  | Average, with the lowest and highest world | Game | The owner's first design | New ranges |
  | --- | --- | --- | --- |
  | Land that rises less than 6% | 59% (50 to 66) | 38% (33 to 47) | 65% (55 to 74) |
  | Land that one network can reach | 83% (74 to 92) | 53% (38 to 75) | 87% (73 to 93) |
  | Detour | 10% (2 to 25) | 31% (6 to 67) | 16% (1 to 41) |

  Lower ranges helped most. Smaller hills alone gave more gentle land, but one network still reached only 54%. Flat valleys between hills and passes cut through ranges were tried outside the repository and are not needed with these numbers.

  Twelve complete games with seeds 1 to 12 and all usual options, on 2026-12-29 (4 cores of a cloud machine, Release, .NET 11, one run). Every world got all its 15 actors.

  | Together in 12 worlds | Before | Ranges and ravines |
  | --- | --- | --- |
  | Cells that nobody can use | 37 | 39 |
  | Passes dug | 17 | 8 |
  | Spots made level | 643 | 637 |
  | Rock, share of the inner 8 by 8 km | 9.7% | 1.7% |
  | Time to create a world | 6.4 s | 7.4 s |

  The frame rate has not been measured, and nobody has laid track there.
- **Craters.** Approved on 2026-12-26. The owner chose the numbers in the workshop, and all new games have them. See the [README](../README.md#build-around-craters). Open: whether water or wrecks lie inside.
- **Cliffs.** Rocks from 8 stitched parts stand along all ravines since 2026-12-29, see [the plan](superpowers/plans/2026-12-29-stitched-cliffs.md). The owner has to look at the frame rate and decide about the bare ground at their foot. Mountains and craters may follow.
- **Chasms and ravines.** The owner approved [the rules](GAME_DESIGN.md#chasms-and-ravines) and this workshop on 2026-12-28. It shows long mountain ranges with tears and ravines around large craters, see the [README](../README.md#try-chasms-and-ravines). It was built without being run, so nobody has seen its pictures yet. Before games use this land, the owner has to choose the numbers. Lakes, hills, craters and the check that every cell can be reached must learn about it.
- **Detail lab.** Approved on 2026-12-31 and built. A [separate scene](../README.md#try-procedural-detail) with simple land that gets more vertices and finer noise as the view comes closer. Fine detail is only for the picture, and the owner decided not to store land. One run on 2026-12-31 (cloud machine without a graphics card, Debug, .NET 11, 1280 x 720, triangles of 8 pixels, seed 12345) drew 255,000 to 370,000 triangles at every view height from 6,000 to 10 m. A worker needed 0.2 to 0.5 ms for a tile. The picture lay up to 1.4 m away from land with a corner every 8 m. The first version stopped at 0.5 m between vertices, and the owner found the closest views bad. It now goes down to 3 cm. The frame rate on a graphics card has not been noted yet. Before games can use it, track, buildings and trees need an answer to that distance, and rock must not depend on the level, because finer land is steeper. On 2026-12-31 the owner asked for a checkbox for every trick and for the ones that other studios use: textures with a fine second copy, hidden repeats, blending by height, projection from the side, texture heights that move the vertices, and bent, ridged and worn land. In the same setting a tile then took a worker 0.6 to 1.5 ms, the views had 260,000 to 475,000 triangles and the picture lay up to 6 m away from land with a corner every 8 m, because the new mountains are much steeper. Then the owner sent a picture of worn mountains and approved gullies, valley floors and large mountains to come closer to it, but not a view in plain clay. The gullies are a formula and no simulated erosion. With seed 777 a tile took a worker 1.0 to 3.6 ms, with other runs on the same 4 cores, and the picture lay up to 21 m away from land with a corner every 8 m. The owner saw that small triangles matter only in middle and far views, so their size now follows the zoom, from 4 pixels far away to 12 close up, and distant land gets fewer. Seed 777, 1280 x 720: 369,000 instead of 690,000 triangles from 6,000 m, 291,000 instead of 486,000 (one size) or 566,000 (even distance) from 1,000 m, and 525,000 instead of 877,000 (one size) from 10 m. The first gullies cut through ridges from both sides, which gave these sawtooth edges. The owner approved new rules: gullies begin below the ridges, small ones belong to the sides of larger ones, and none is narrower than 16 m. Two other ways were tried outside the lab. Waves with one direction for each cell lost the clear lines downhill, and lines that drain from point to point took four times as long and left seams.
- **Noise node lab.** On 2026-12-31 the owner found the mountain tops of the detail lab too flat and asked for a [lab](../README.md#try-noise-nodes) where they can combine noises into one greyscale map. They found the first version, a list of layers, too full of special settings and asked for the standard values of each noise and a canvas with nodes. Both are built. On 2027-01-01 the owner made ridges of cell noise there that stay detailed at every zoom, and approved them for the detail lab behind a checkbox. Each level of detail leaves out the octaves that its corners cannot show and counts them with their mean. In one run (cloud machine without a graphics card, 4 cores shared by two runs, Debug, 1600 x 900, seed 12345, views from 6,000 to 15 m) a tile took a worker 3.9 to 4.8 ms, against 1.8 to 2.7 ms for the other land, with 295,000 to 602,000 triangles. The picture lay up to 30 m away from land with a corner every 8 m. No game has this land. The owner then missed the folds that they saw in the noise lab. The heights were the same, but light was worked out only at the corners of triangles and the rock pattern hid the rest. Every tile now has a picture of how it leans, with four places for each corner. In the same setting, 1280 x 900, that took a worker 33 to 53 ms for a tile instead of 2.4 to 3.7 ms. They also asked for a slider for the height and for a 3D box in the noise lab, which are built.
- **Models concept tool.** Approved on 2026-12-28 and built. The owner named it and wants it for all kinds of models, not only actors. A [separate scene](../README.md#design-a-model) for concepts made of simple shapes, with [a skill](../.agents/skills/transport-models-concept-tool/SKILL.md) for agents. The owner makes the final models in Blender, so games never read these. It makes random places, which are actors, in six styles and colors layers by hand. More styles can follow. [Export to Blender](../README.md#export-a-model-to-blender) was approved on 2026-12-29 and built. It joins all shapes into one model without overlaps. The owner has not opened an exported file in Blender yet.

One rough measurement of craters on 2026-12-26 (one core of a cloud machine, Release, .NET 11, 16 tiles of 256 m, median of four runs) took 12 ms to prepare the land and trees of one tile on a battlefield. The empty plain took 3 ms and the mountains the game had then 19 ms. The present ones have not been measured. A battlefield tile had 2,500 triangles on average and one with mountains 14,100. The frame rate on a real graphics card has not been measured.

## Paused

### Fading between levels of detail

Reported by the owner and paused on 2026-12-26. The description below is a proposal. It is **not approved**, so ask before starting.

Trees, the colors of the ground and mountains jump when the view zooms or moves. These causes were read in the code and have not been watched in motion:

| What | Cause | Where |
| --- | --- | --- |
| Trees and plants | Each kind loses all its pen strokes at one exact zoom, trees at 330 m. New tiles of 256 m appear whole. | `SceneryTiles.cs` |
| Ground colors | The sheet of numbers around the camera is replaced by one half as detailed in a single frame. | `GroundSheet.cs` |
| Mountains | A fine and a coarse mesh change places at a view height of 500 m. | `LandTiles.cs` |

Proposed rule: when only the camera moves, nothing switches in a single frame.

- Pen strokes thin out over a range of zoom.
- Trees, plants, mountains and new tiles dissolve in or out in about 0.3 seconds, in the shape of brush dabs.
- The ground blends from the old sheet to the new one in the same time.
- Switching back needs a slightly larger zoom, so that detail does not flip around a limit.
- What the player builds or removes changes at once. Trains, track and signals never fade. A new or opened map appears complete.

Open: the shape and length of the fade, and whether it can be switched off. The recommendation is brush dabs, 0.3 seconds and no switch. Land and trees are drawn twice during a fade, so measure the frame rate on a real graphics card. Megatextures would not help, because the ground is calculated and not streamed.

## Separation required at every step

Follow the [ownership rules](../AGENTS.md#dependency-and-ownership-rules) and [separation checks](../AGENTS.md#separation-checks). Keep world records independent of the simulation clock. The simulation validates commands and publishes immutable state. Clients independently derive text, 2D and 3D views. Verify each gameplay step with no client attached before adding presentation.

## Sequence and decisions

This is the original engineering plan. Steps 2, 3, 4, 7 and 8 were overtaken by the [sprints](#sprints), which decide what is built next. Step 5 is still open.

| Step | Working result | Experiment and decision |
| --- | --- | --- |
| 1a. Local world queries | The scenery probe can prepare multiple windows from one immutable input. Headless gameplay never needs those windows. | Compare direct, batched and sparse indexed queries using the [first plan](superpowers/plans/2026-12-23-world-queries.md). Stop after one bounded comparison. Proceed to geometry even if the index loses. |
| 1b. Lightweight rail geometry | One pair of endpoints describes a 100 km straight line. The simulation samples authoritative distance. Clients derive visual positions from immutable path and movement descriptions. | Run the [geometry experiment](superpowers/plans/2026-12-23-rail-geometry.md). Compare distance accuracy, sampling cost and storage for lines, arcs and cubic Béziers. Keep the simplest primitives needed for step 2. |
| 2. First moving train | Two stations and one train run headlessly. A text client can inspect distance, speed and arrival tick. | Start on one straight path with integer distance and time. Add a curve once its distance mapping passes the geometry checks. Sample wagon offsets across a junction using actual history. Replay at different display rates, including no renderer. Require identical positions at common ticks and exact endpoint arrival. No physics engine. |
| 3. Two trains and one conflict | Two opposing services negotiate a shared block and passing loop. Text inspection explains each wait. | Start with a fixed-tick bulk reference. Compare exclusive single-block requests with reserving a safe path to the next stopping point. Force simultaneous arrivals, long consists, mid-block stops and failed edits. Reject any premature rear release. Reject double occupancy unless a train could not brake before a red signal. Under the approved rules trains may block each other or collide because of the track layout, and the game does not prevent it. |
| 4. Stations and one delivery | A producer supplies cargo at a station. A train loads it, travels and unloads it at a town that accepts it. The town gives goods in return. Save and resume while waiting or loading. | Start with stations, inventories and ownership by place. Test refused unloading, a full warehouse, a lost load and that delivered goods cannot be taken back. Use hand-computed cases for conservation and for a reward given exactly once. Compare terminal state and intermediate stocks with uninterrupted runs. |
| 5. Scheduling decision | A repeatable CLI run reports throughput, tail latency, memory and identical outcomes for competing schedulers. | Compare the reference with event-driven and hybrid processing. Replay long lines, congested junctions, synchronized departures and mass reroutes at 100, 1,000 then 10,000 trains. Discard divergent results. Prefer the reference if alternatives do not deliver a repeatable advantage. Test timing wheels, SIMD or workers only after profiling. |
| 6. Godot 2D laboratory | Pan, zoom and select locally. Inspect snapshots. Send build, remove and dispatch commands through the same interface as the CLI. Replay only gameplay commands. | Prototype free placement with snapping versus a visible construction grid over continuous coordinates. Observe first-time builders. Record invalid attempts, undo count and whether players can explain a stopped train. Keep a single tool if it supports both use cases. |
| 7. First playable route | Players can compare the cost of a passing loop with another train or doing nothing. | Replay the same demand and time horizon. Measure deliveries, idle time, materials spent and goods gained. If one strategy always wins, vary demand and spacing before adding more industries. Verify a player can diagnose the bottleneck without developer overlays. |
| 8. Godot Forward+ 3D client | A rotating orthographic miniature railway builds its own scene from the same immutable world and simulation records as the text and 2D clients. | Compare graphics presets on the same recorded scene and camera path. Measure p95 frame time, peak memory, chunk stalls and implementation effort. Check signal visibility, route continuity, tree clearance and train silhouettes at station, network and overview scales. Replay must match headless state. |

**Next Godot experiment after step 2.** Test wagon path history through a switch and compare the two-station reference with a route containing a branch. Check an exported Windows build, compare headless replay and verify input cannot change simulation state.

Replay a recorded journey across a bridge and through a forest into a station. Compare orthographic camera angles and true-scale versus exaggerated vehicles at station, network and overview zoom. Test shadows and ambient occlusion first, then antialiasing on moving rails and wires, subtle glow on lights and optional miniature blur. Check that UI and construction remain sharp. Log CPU and GPU frame times, p95 spikes during chunk streaming and memory use with effects off and on. Confirm the same commands produce identical simulation results with no client.

**After the first route.** Let playtests choose between richer terrain, network expansion and additional economic choices. Add road transport only after proving which network contracts transfer. Defer multiplayer, GPU vegetation and million-vehicle workloads until a measured need justifies each.

## Evidence from the first experiment

This measures client-side scenery preparation only. It does not measure simulation throughput. These historical results precede the immutable snapshot migration. Rerun the probe before comparing changes. A 512 m square with seed 12345 produced the same 5,762 tree records in every configuration. All tracks were at least 5 km east of the origin. Direct generation filters the entire track array in each window. The experimental batch filters once for the viewport before calling the unchanged generator.

| Distant tracks | Windows covering the same area | Direct ms | Batch ms |
| ---: | ---: | ---: | ---: |
| 0 | 64 | 0.243 | 0.241 |
| 10,000 | 64 | 5.720 | 0.313 |
| 100,000 | 1 | 1.023 | 1.028 |
| 100,000 | 4 | 3.466 | 1.028 |
| 100,000 | 16 | 13.055 | 1.027 |
| 100,000 | 64 | 52.543 | 1.047 |

Reported times are medians of three process medians, rounded to milliseconds with three decimals. Each process warmed each case 10 times and measured 41 full passes on one thread. Windows build 26300, AMD64 family 25 model 68, 16 logical processors, SDK 11.0.100, runtime 11.0.0, Release, tiered compilation disabled. The machine was not isolated. Repeat on the reference PC before adopting budgets.

The batch includes filtering and temporary allocations. Both cases exclude world creation, correctness comparisons, rendering and simulation. The batch discarded every corridor in this synthetic case. It still scans all tracks once. The result justifies testing batched queries with mixed local edits. It cannot establish the best chunk size, index or frame rate.

Run from the root in PowerShell with .NET 11. The probe is a standalone experiment outside the production solution.

```powershell
dotnet build -c Release
$env:DOTNET_TieredCompilation = '0'
dotnet build benchmarks/WorldProbe -c Release
1..3 | ForEach-Object { dotnet benchmarks/WorldProbe/bin/Release/net11.0/WorldProbe.dll }
```

Record the commit, seed, environment, median and p95, bytes allocated, failed invariants and resulting decision for every follow-up.
