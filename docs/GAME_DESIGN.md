# Reconstruction — game design

Status: living design specification, 2026-12-29. Most of it describes intended gameplay and not implemented features. [Energy, storages and the city](#energy-storages-and-the-city) is implemented and wins where older text disagrees. It replaced barter, steel as payment, contracts, cards, the homestead and People cards on 2026-12-29. Older sections that still speak of them hold ideas and not rules. **Where the game is going, what comes next and what is open is in [the direction of the game](ECONOMY_PLAN.md).** This document consolidates the design discussion; illustrative numbers and explicitly open decisions are not engine restrictions. See [architecture contracts](../AGENTS.md) and [implementation roadmap](ROADMAP.md). The game has no money. Rules marked *proposed* fill a gap in the discussion and still need the owner's agreement.

## 1. Identity and design pillars

A railway logistics and civilization reconstruction game in a grimdark post-collapse industrial world. The player reconnects isolated communities, restores industry and gradually expands the accessible world. The visual contrast between ruined infrastructure and renewed activity is a central reward. The approved look is an inked comic book, described in [the visual style](VISUAL_STYLE.md).

- Transportation: build, operate and optimize railways.
- Reconstruction: enable settlements and industries to recover through material deliveries and investment.
- Discovery: uncover geography, survivors, lost infrastructure and knowledge.
- Autonomy: the world evolves independently of player actions.
- Emergent progression: productive capacity, access and knowledge replace XP. [Cards](#checkpoints-and-cards) from a growing city improve the railway.
- Risk: disruptions, scarcity and hostile actors make logistics consequential.

Short feedback loops include loading, deliveries and visible production; medium loops include repairs, trade and new routes; long loops include regional recovery and industrial specialization. These are design hypotheses to playtest, not claims about measured dopamine. Avoid daily rewards, compulsory mission chains and unnecessary micromanagement.

### System cards

Approved by the project owner on 2026-12-25 as a first iteration. Every system is described on a card with the same fields. The cards are kept in the Systems tab of the [design spreadsheet](https://docs.google.com/spreadsheets/d/1kjMCIFjhXb0mduT4AftapH7gjkTb8waoHTY8QFzDzfE/edit).

| Field | Question |
| --- | --- |
| Name | What do we call it? |
| Part of | Which bigger system does it belong to? |
| Purpose | Why does the game need it? |
| Is | What is it, in one sentence? |
| Begins | What creates it? |
| Has | What does it remember? |
| Does | What happens by itself, and when? |
| Changes | Which number does it change, and in which system? |
| Player | What can the player do with it? |
| Takes | Which resources does it get, and from which system? |
| Gives | Which resources does it pass on, and to which system? |
| Ends | What removes it? |
| Not decided | What is still missing? |

1. One short sentence per line, and at most three lines per field.
2. Does never names a special case, such as "except cities".
3. Every system named on a card has its own card.
4. If one card gives something, another card takes it.
5. If a system changes a number, the other system lists it under Has.

A system without a purpose is removed. One that needs more than three lines in a field is split. One that changes, takes and gives nothing is not connected to the game. In code, Has is what gets saved, Does is what the simulation runs and Player is the list of commands.

From big to small:

- World: Actor (Recipe, Upgrade), Train (Wagon, Upgrade), Track, Deposit
- Player: Warehouse, Card, Contract
- Resource, which moves between them

The owner fills in the cards step by step.

An upgrade shows how the fields work together. A card is dropped on an actor or a train and is gone. The upgrade it creates stays there, changes one number and ends together with its actor or train. It costs nothing besides the card.

The longer texts about actors, cards and industries below are older. A filled card replaces them where they disagree.

## 2. Scenarios and world

A scenario configures a common simulation, not a separate rules implementation. It defines seed, geography parameters, actor instances, initial inventories, equipment, infrastructure, knowledge, access, policies, threats, authored discoveries and milestone objectives.

The introductory reconstruction scenario starts with one known inhabited city, a small visible area, an old locomotive, wagons and basic player-owned resources sufficient for a viable opening. Nearby known opportunities might be a coal mine and a ruined settlement. The player inspects the city's actual condition, production and needs, chooses a first connection and gradually improves the region. Other scenarios can begin with different cities, multiple settlements, existing networks or severe shortages. No city is inherently the starting city in engine rules.

Procedural geography is combined with authored discoveries (e.g. a ruined dam, locomotive works or sealed depot). [Actors are placed](#why-a-place-is-where-it-is) where the land suits them. The first place of every kind stands close to the city and the others [spread out](#cells), because connecting distant places is the game. Unseen actors continue evolving; discovery must not reset or create their economic history. Sparse deterministic generation and scheduled aggregate simulation are preferred; the world has a limited region and a set of actors chosen when the scenario starts. It [changes slowly](#how-the-set-of-actors-changes), so autonomous simulation keeps a known cost. Any future coarse simulation must preserve defined outcomes independently of camera and discovery order.

Discovery, survey knowledge, territorial permission, physical accessibility, security and railway connectivity are independent. Radio restoration, surveys, recovered maps, contacts and contracts may reveal regions or grant rights. Bridges, tunnels and engineering capabilities can constrain actual access. Campaign milestones describe meaningful world changes within an open-ended sandbox, not mandatory levels.

### Land height

Asked for by the owner on 2026-12-30, because the game was too flat. An experiment: the number will be adjusted after playing.

- All land is twice as high as it was designed: mountains, foothills, hills, the plain and ravines. The highest summits now reach about 680, 1,220 and 1,940 m with low, medium and tall mountains, small hills about 50 m, and the plain rises by up to 100 m.
- It is one option of the world in percent, `--land-height`. 200 is the default and 100 the land as it was designed. **All other heights and depths in this document are those at 100**, unless they are limits.
- Craters keep the depth they were designed with. The owner excluded them on 2026-12-31.
- Everything stays at its place on the map. Lakes stay at 0 m.
- All other slopes are twice as steep, and the slopes at which land turns to rock stay. So there is more rock on steep mountains and on the walls of ravines. The height above which all is rock is stretched too.
- The limits of track doubled with the land, because with the old ones hardly any track could be laid. Track lies up to 12 m deep, shaped land may differ by 12 m, and passes are up to 70 m deep. Track climbed 14% at first. The owner approved this on 2026-12-31 and raised the climb to 20% the same day. The steepest pass follows from that limit and is now 14%.
- Places keep their limits. More of them need level ground made for them, and more cells can become wild land.
- The same plants grow as before, because they are worked out from the land at 100. Trees still keep away from steeper land.
- The workshops show land at 100.

### Hills and mountains

Approved by the project owner on 2026-12-25 and implemented.

- Mountains stand in long ranges with crooked crests, side ridges, gaps and passes. Some meet, but they leave whole regions open. Green foothills lie around them. About 40% of the land has neither. The owner approved this on 2026-12-29 in place of the five kinds of mountains that games had before.
- They come only from layered noise. One map, `ranges`, says how close the nearest range is, and everything else that needs to know where mountains are asks for it. The numbers are the owner's from [the mountain workshop](../README.md#try-other-mountains). The highest summits reach about 340, 610 and 970 m with low, medium and tall mountains. Single volcanoes stand among them and are extinct.
- The player chooses the height of the mountains when creating a world: flat, low, medium or tall. Medium is the default. Ranges stand at the same places in every height, and tall ones are meant to be hard.
- **Green land can be built on and rock cannot.** Land turns to rock where it is too steep, and sooner the higher it is. On mountains of medium height that is about 63° at the foot and everything above 290 m. The walls of craters and ravines and the sides of hills on the plain are rock from 30° on. The two always look different.
- Track may climb. The limit is 20% and is an option of the world. It was 7% until the [land became twice as high](#land-height), then 14%. It may be tuned after playtests.
- Track lies at most 12 m below the natural land. Up to 12 m above it is a bank, and higher track stands on a [bridge](#bridges). A cutting or bank appears by itself. Removing the track restores the land.
- An end in open ground lies on the land and a joined end takes the height of the other track. Between its ends track [follows the land](#track-that-follows-the-land) or climbs evenly.
- Tracks at different heights may lie side by side, or pass over each other on a [bridge](#bridges).
- Depots stand level. Distance is measured on the map.
- Mountains can hide track. The player turns the camera.

Later: tunnels. Not decided: rivers.

### Track that follows the land

Approved by the project owner on 2026-12-31 and implemented. Track climbed evenly from end to end before, so it lay on high banks although it may climb steeply.

- **Follow land** is a switch for straight, curved, free and double track, on at the start. Without it a piece climbs evenly, for example for a bridge or a gentle main line.
- The track takes the height of the land and cuts or fills only where the land is steeper than the limit or bends too sharply.
- Track has no corners. The owner rejected the first version on the same day, which joined even slopes of 40 m at hard angles. The slope now changes gradually.
- An end that joins other track keeps its height. Near a raised end the track leaves the land only as far as it needs to.
- Less digging costs less [energy](#earthworks), but more ups and downs slow trains. So the player chooses between a cheap line and a fast one.
- One drawn line stays one track, and undo takes all of it back. Saves keep the heights along it.
- Not included: track that already lies, loops, circles and track beside other track. The last takes the heights of its neighbour.

These details came up while building it. The owner has not confirmed them yet:

- The slope changes over about 40 m. Short pieces and climbs close to the limit have less room and can keep a small corner.
- A new piece goes on with the slope of the track that it joins. An open end has the slope of the land there.
- Where the land is too steep, the track cuts into the top as deep as it fills the foot.
- Two tracks in a bend climb a little less, because the inner one is shorter.
- The track goes down into ravines, and rock then stops it.
- The speed of a full train that new track shows is measured over the length of that train.

### Bridges

Approved by the project owner on 2026-12-30 and implemented.

- **Raise the end.** `Shift` and the wheel move the end of the piece being laid by 1 m a step, up or down. The height stands beside the pointer. The wheel alone zooms.
- **Bridges climb no steeper than other track.** The owner first kept the limit at 7% and raised it to 14% and then 20% for all track on 2026-12-31, together with the [land](#land-height).
- Track up to 12 m above the land lies on a bank and higher track on a bridge with pillars.
- Rock stops only track that would cut into it, so bridges pass the walls of ravines.
- Track passes over other track if it is at least 5 m higher, which is an option of the world. The two share no block, junction or path.
- They cross at 30 degrees or more, but not in a freight yard. A bridge can be built over a line in use.
- Height costs the same energy as earthworks.

These details came up while building it. The owner has not confirmed them yet:

- Track over other track is a bridge at any height, for at least 7 m to each side of the lower track.
- A depot may stand at a raised end of track.

Not included: tunnels, bridges over lakes and choosing the look of a bridge.

### Shaping land

Approved by the project owner on 2026-12-27 and implemented. A brush replaced the first version, which levelled a rectangle.

| Field | |
| --- | --- |
| Part of | World |
| Purpose | Make room on a slope for track and for freight yards between places |
| Is | Land whose height the player has changed |
| Begins | When the player uses the brush |
| Has | The new height of every corner of the land that was moved |
| Changes | The height of land, which Track and Freight yard read |
| Player | Raises, lowers and smooths land with a round brush |
| Takes | [Energy](#energy-storages-and-the-city) every day, as track does |
| Gives | Nothing |
| Ends | When the land has its natural height again |

The player picks **Higher**, **Lower** or **Smooth** and holds the button over the land. One step happens at once and another every half second. The pointer may move meanwhile, and the game may be paused.

- **Strength:** a step moves the land in the middle of the brush by 0.5 m, and less and less towards the edge. All sizes work equally fast.
- **Smooth** moves bumps and hollows towards the height of the land around them, at most as fast as the other two.
- **Size:** 30, 60 or 120 m wide. A freight yard is 80 by 45 m.
- **What stays:** rock, water and land at track, depots and freight yards. The rest below the brush still moves.
- **Places are protected.** The whole [ground of a place](#ground-of-a-place) stays as it is, so that its buildings keep their land. The owner decided this on 2026-12-27. Lines show the border while the player holds a brush. The protection ends with the place. A yard that serves a place stands on that ground, so its land cannot be made level for it.
- **How far:** at most 12 m above or below the natural land, the same limit as that of track. Track on shaped land keeps to it too. The brush never makes a slope steeper than half a metre on every metre.
- **Price:** nothing at once. 20,000 m³ of moved earth use as much [energy](#energy-storages-and-the-city) a day as 1 km of track.
- **No tool puts land back.** The player lowers a hill again and it uses less energy.

These details came up while building it. The owner has not confirmed them yet:

- Moving earth neither makes rock nor takes it away. Heights belong to corners of the land, which are 8 m apart.
- Smoothing looks at the land up to a quarter of the size of the brush away, but at least 12 m. It leaves bumps of 2 cm and less.
- Trees and [scattered buildings](#outskirts) make way for shaped land and come back with the natural land. Buildings of a place stand on its protected ground, so only those at its very border can be affected.

Not included: tunnels, making lakes and blasting rock.

### Gentle hills

Approved by the owner on 2026-12-26, together with [climbing](#climbing) and [earthworks](#earthworks). The shape of the land is the main puzzle when laying track. A short steep line is cheap but slow, and a level line costs energy or distance. All numbers may be tuned after playtests.

| Field | |
| --- | --- |
| Part of | World |
| Purpose | Make the way between two places a puzzle |
| Is | Wide, gentle hills and groups of small, steep ones on the plain |
| Begins | With the world, from its seed |
| Has | The amount, chosen when creating a world |
| Changes | The height of land, which Track and Train read |
| Player | Reads contour lines, then goes around, over or through |
| Ends | Never |

- **Wide hills** are up to 18 m high, whatever the height of the mountains. They come from the workshop, where the owner approved them on 2026-12-29 at 30 m.
- **Small hills** stand on top of them, 150 to 400 m wide and up to about 25 m high. The owner found the plain too flat and approved them from a sketch on 2026-12-31.
  - They stand in groups, alone or joined by low saddles into short ridges. The land between the groups is level, for lines and places.
  - Small valleys run down their sides.
  - Many are too steep for track to climb straight. It goes around, cuts into a saddle or bridges a gap. They are hardly ever steep enough to be rock.
- The player chooses none, few, medium or many. At a [land height](#land-height) of 200, about 100, 50, 33 or 17% of the plain is nearly level, which means below 3%. About 0, 10, 25 or 40% is steeper than 14%, which was the limit of track then. These are estimates from the sketch, without mountains, ravines and craters. Medium is the default.
- Hills run out before shores and go over into the foothills of the ranges. Craters and ravines are cut into them.
- Places stand on the plain or on hills. The land below their middle may differ by 9 m, and [is made level](#a-spot-in-every-cell) when the world is created. [The buildings around it](#outskirts) follow the hill.
- Hills, mountains, ravines, lakes and craters may all lie between the first places of a new game. The owner approved this on 2026-12-28, and ravines on 2026-12-29.
- Pine Crossing stays flat.

### Gentle ground

Approved by the owner on 2026-12-29.

- The plain rises from the lakes towards the mountains, by up to 50 m. Lakes and their shores stay at 0 m.
- It climbs about 1% on average and about 4% at most, so track can follow it. At a [land height](#land-height) of 200 it is twice as steep. [Climbing](#climbing) slows a train, so many lines are slower uphill than on level land.
- Hills, mountains, craters and ravines keep their shape and stand on this ground. Rules that ask how high a hill or mountain is count from it.
- Worlds without mountains and Pine Crossing have none.

### Buildable land

Approved by the owner on 2026-12-27.

| Field | |
| --- | --- |
| Part of | World |
| Purpose | Give everything that builds the same answer about the land |
| Is | One map that says how easy each place is to build on |
| Begins | With the world, from the finished land |
| Has | Nothing that is saved |
| Changes | Nothing. Rules that are to use it need their own approval |
| Player | Looks at it in gray |
| Ends | Never |

- Rock and water are black. Nobody can build there.
- Level land is white. The steeper the land, the darker it is.
- It shows only the natural land. [Shaped land](#shaping-land), track, yards and places change during a game and are asked separately.
- It has no direction. Along a hillside is easy and straight up is not, so whoever looks for a way also compares heights.

### Lakes and swamps

Approved by the owner on 2026-12-26.

- **Water lies in the lowest places.** The land falls from the lines of the mountain ranges into basins between them. Every world is measured once from its seed, and its lowest places become lakes, so each one has the chosen amount. All lakes have one level. Basins above it stay dry. Lakes end where a mountain begins and may lie between foothills. Approved by the owner on 2026-12-29 in place of a separate map of water.
- Nothing can be built on water: no track, depots, signals, freight yards or places. Track may reach the shore. There are no banks through shallow water.
- The player chooses the amount when creating a world: none, few, medium or many, about 0, 2, 5 or 10% of the plain. Medium is the default.
- Swamps are a look, like forests. They lie on the lowest and [wettest](#vegetation) land, often beside lakes. They do not affect the game, and anything can be built there.
- Open water always means that nobody can build there, and mud always means that everybody can.

Not included: rivers, bridges over lakes, ships, fishing, water as a cargo and lakes in mountains.

### Vegetation

Approved by the owner on 2026-12-29. It replaces the old map of moisture, which was noise. [The research and the sketches](land/README.md) are kept.

| Field | |
| --- | --- |
| Part of | World |
| Purpose | Give every plant and every patch of ground a cause that the player can see in the land |
| Is | Two maps that follow from the land: how wet a place is and how much grows there |
| Begins | With the world, from the natural land |
| Has | Nothing that is saved |
| Changes | Nothing during a game |
| Player | Sees green around lakes and in hollows, and bare high ground |
| Ends | Never |

- The world is barren. About 40% of the land is bare soil, 35% dry grass, 15% meadow and 10% forest.
- Four causes decide how much grows. It is more near water and on low land, more in hollows than on tops, more on slopes in the shade than on sunny ones, and less where it is steep.
- Noise only makes borders uneven. Forests thin out over a wide edge, first to groups and then to single trees.
- Low land and hollows are wet and high land is dry. Swamps, reeds, sand, fertile land and oil wells ask how wet it is. Everything else asks how much grows.
- On mountains, forests stand in hollows and on the shaded side.
- Craters do not count as hollows, because they are too many. About a quarter of the old ones are green, and only where the land around them is.
- Plants are a look and never affect the game. Farms and oil wells are placed by how wet the land is.

### Craters

Approved by the owner on 2026-12-26, with the numbers the owner chose in the workshop.

- Every new world has craters 65 to 400 m wide, close together on old battlefields and rare elsewhere. The player chooses none, few, medium or many. Medium is the default, few is half and many is one and a half times as many.
- They lie where the workshop has them, but mountains, ravines and lakes take precedence. A crater runs out at the foot of a mountain, at a ravine and at a shore. It may lie between foothills. Pine Crossing has craters too, and its railway crosses them on banks and in cuttings.
- They are real land, and building follows the same rules as on hills. Steep walls are rock, track climbs at most 20% and lies at most 12 m below the land.
- Places stand on level ground.
- Small craters of 4 to 36 m are painted on the ground and never affect the game.

Not included: water or wrecks in craters and new impacts during a game.

### Ravines

Approved by the owner on 2026-12-29. The numbers may be tuned after playtests.

| Field | |
| --- | --- |
| Part of | World |
| Purpose | Make a way across the plain a choice between two ends |
| Is | A deep cut that leads from the foot of the mountains into the plain |
| Begins | With the world, from its seed |
| Has | The amount, chosen when creating a world |
| Changes | The height of land, which Track reads |
| Player | Lays track around its ends |
| Ends | Never |

- **Ravines never change a mountain.** They begin at its foot, where it is about 1.5 m high, and lead away from it. They end before the next one.
- They wind for up to 3.6 km and are mostly 30 to 50 m deep. About half of them fork.
- Grooves run down the walls and notch the rim, up to about 70 m back into the plain. The owner found the first edges too smooth on 2026-12-29. Rocks stand side by side along the walls. They and the steeper wall behind them are only a look, and both disappear near track and shaped land.
- They are real land with the usual rules. Their walls are mostly rock, so track goes around the ends or over them on a [bridge](#bridges). Trees and ferns on the floor are only a look.
- The player chooses none, few, medium or many. Medium is the default. A world with fewer has some of the same ravines and no others. Flat worlds and Pine Crossing have none.
- They end before lakes. Craters and places keep clear of them. The check that every place [can be reached](#cells) sees them like any other land.

Not included: water in ravines and a level way along the floor.

### Chasms and ravines

**No game has these yet**, apart from the ravines [of the plain](#ravines). The owner approved the rules for craters on 2026-12-28 as a starting point, together with a [workshop](../README.md#try-chasms-and-ravines) to choose the numbers.

Around craters:

- Only craters wider than about 250 m can have ravines, and only some of them do. Each has 2 to 5.
- Ravines are real land with the usual rules for building. Their thick vegetation is only a look, like forests.
- They end before lakes, mountains and the ground of places.
- They belong to the amount of craters, so there is no option of their own.

In mountains, by an idea of the owner whose sketch the owner found good: a long range bent by one warp, with crests that meet at its peaks. Chasms and ravines follow the same lines and end about half way up.

Proposals that the owner has not decided: such a range as a sixth kind of mountain, how many of its tears are chasms, and that nothing can be built in a chasm. The owner may later want an actor that lives in a ravine.

### Beaches and dunes

Approved by the owner on 2026-12-26.

- There is one kind of sand. It lies where it is dry, and a shore needs less dryness. So dune patches lie on the driest land and beaches only on some shores.
- Dune patches are flat, about 100 to 300 m across, and cover about 8% of the plain. Beaches are up to 25 m wide and lie on about a third of the shores. A dune patch and a beach that meet are one stretch of sand.
- Sand is a look, like forests and swamps. It does not affect the game, and anything can be built there. Hills have none.

Not included: raised dunes, blowing sand, sand as a cargo and a choice of the amount.

### Rifts

**Switched off since 2026-12-29.** The owner wants them back later with exotic fuel. The code is only in the history of the repository. The text below describes the former version, with cards and barter. Cells and their spots still exist.

Approved by the owner on 2026-12-28, who asked to build as much as possible at once and to judge it by playing. All of it is in the engine, the command line and the desktop game, and was tested on 2026-12-28 with scripts and pictures. **Nobody has played it yet.** All numbers are starting values. Rules that the owner has not seen are listed under [chosen while building](#chosen-while-building).

**Story.** Titans were far too heavy to walk. Ichor let them ignore the laws of nature. In the last battle they pushed too hard, the laws broke, and the land cracked like a pane of glass. All Titans stopped on that day. A **Rift** is a piece of land where the laws are still broken.

**Shape.** The world is divided into [cells](#cells). In a new world with a medium amount seven of them are Rifts, more often on old battlefields. The straight way from the homestead to its closest coal mine never crosses one.

Every Rift is in one of three states:

1. **Raw.** Nobody controls it, and it only does harm.
2. **Controlled.** It has a station with supplies and works for the player.
3. **Out of supplies.** It acts like a raw Rift again. The station stays, and the next delivery restarts it.

| Rift | Raw | Controlled | Supplied with |
| --- | --- | --- | --- |
| Swift | Trains go at half speed | Trains go at double speed | Coal |
| Changing | Coal and iron ore become scrap | They become [strange goods](#strange-goods) | Food |
| Leaden | Loaded trains crawl | Hills no longer slow trains down | Skyiron |
| Silent | No track can be built | Track can be built, and the land inside is open | Black glass |
| Twin | No way through | A portal joins it to a second Rift | Ichor |

#### Rift station

| Field | |
| --- | --- |
| Part of | Place |
| Purpose | Turn a dangerous part of the map into something useful |
| Is | A post at the edge of a Rift |
| Begins | When a People card is dropped on a raw Rift |
| Has | An amount of supplies |
| Does | Uses supplies every day |
| Changes | What the Rift does to trains or goods |
| Player | Drops the card and brings supplies through a freight yard |
| Takes | Supplies from trains |
| Gives | Nothing |
| Ends | Never |

- A station uses 5 t a day and stores 100 t.
- A portal that closes acts like a red signal. Trains inside leave safely and others wait in front of it. Nothing is destroyed.
- A train inside a Silent Rift whose supplies run out leaves safely, and others wait at the edge.
- One card opens both ends of a Twin Rift, and only one end needs supplies.
- `--rifts` chooses how many a new world has: none, few (six), medium (seven) or many (ten). Each world has at least one of each kind if the land has room. The region of the places grew from 6 by 6 to 8 by 8 km for this.

#### Cells

- Every point belongs to the cell whose middle is closest, so cells have straight sides and sharp corners.
- **Each place has a cell of its own**, for example a mine or a city. Tracks, freight yards and depots can be built in any cell.
- Some cells are empty.
- Cells differ in size. Two middles are at least 800 m apart, so none is tiny. Chance moves many farther apart, up to 1500 m.
- Cells are laid first, and then every cell gets [a spot for a place](#a-spot-in-every-cell). That spot can be anywhere in the cell. The places of a new world are put on such spots.
- **Places spread out.** Approved by the owner on 2026-12-28. The city gets a cell with good land close to the middle of the region. The first place of each kind takes a cell close to the city that suits it. Then each kind in turn looks at the half of the free cells that lies farthest from all places so far and takes the one [that suits it best](#why-a-place-is-where-it-is).
- The middles are saved with the world. The sides follow from them.
- [Lines on the land](VISUAL_STYLE.md#region-lines) show the sides. Approved by the owner on 2026-12-28.

#### A spot in every cell

Approved by the owner on 2026-12-28. All numbers may be tuned after playtests.

| Field | |
| --- | --- |
| Name | A spot in every cell |
| Part of | Cells |
| Purpose | Give every place level ground and a way there |
| Is | Level ground for a place in each cell, with room for a freight yard and a way there for track |
| Begins | With the world, once |
| Has | A point in the cell. The world keeps a list of the ground that was moved |
| Changes | The natural land |
| Player | Finds a place there |
| Ends | Never |

- **The spot can be anywhere in the cell**, at least 100 m from its sides. The spots of two cells are at least 520 m apart, so the grounds of two places never meet.
- The world tries random spots. The city takes the first good one and every other cell the one [that the land suits best](#why-a-place-is-where-it-is). A good one differs by at most 9 m over the 90 m below the middle of a place and has nearly level land for a freight yard beside it.
- **A cell without a good spot is repaired.** The land is made level where that moves the least earth, for a place and one yard.
- **Every spot can be reached from the city.** The world checks that on a grid of 40 m for all cells at once. Where no track could climb, it makes a pass: a gentle valley along the easiest way, at most 14% steep, 70 m deep and 3 km long. Steepness and depth follow from the limits of track.
- The ground below every place is level. The hill is cut on its high side and filled on its low side, and eases into the land around it.
- **Nothing shows that land was moved.** Outlines and slopes are uneven, never a circle or a square. Grass, trees and colors stay as they were. There is no brown earth.
- It is real land. Track, freight yards and the picture all read it. Spots are ready from the start, so land never moves below track.
- Each cell is repaired only once, so making a world always ends. If that does not help, the cell is **wild land**: a high mountain or land behind one. No place stands there. Track can still cross it.
- Water stays where it is, and so does its shore. No spot that needs work lies there.
- The grid is an estimate. Some cells still need a clever track.
- Chosen while building, for the owner to review: no spot lies more than 70 m above the plain, the limits of a pass, and that the search for an [old road](#old-roads) gives up after a fixed number of steps. A place can stay without an old road because of that.

Not included: tunnels and moving a place later. Making a world does not count on [bridges](#bridges), which came later.

#### Places of the player

Switched off with the Rifts.

- A click on the spot of an empty cell offers a farm (60 t of steel), a coal or iron mine (100 t), an oil well (120 t) or a steelworks (250 t). "Empty cell" is written there.
- **Mines need coal or iron in the ground below them, and wells need oil.** Farms and steelworks can stand in any empty cell. The panel shows what the ground holds. Approved by the owner on 2026-12-28.
- It stands on that spot, which is level from the start. Land that the player shaped there, track or freight yards can be in the way.
- It works like every other place of its kind. It trades, uses supplies, takes cards and can offer contracts.
- It cannot be removed.

#### Strange goods

Goods change because of the way a train takes. Each trip through a controlled Changing Rift moves them one step.

| Good | Made from | Used for | Wagon |
| --- | --- | --- | --- |
| Black glass | Coal | Silent Rifts, and cities from step 11 on | Open |
| Cold light | Black glass and raw oil on the same train | Cities from step 14 on, and holding the Wanderer | Open |
| Skyiron | Iron ore | Leaden Rifts and better locomotives | Open |
| Raw oil | Oil wells, which need food like mines | Cold light | Tank |
| Ichor | Titan wrecks in Silent Rifts, and the Wanderer | Twin Rifts and the best locomotive | Tank |

- Cold light needs raw oil, so that a loop of track with nothing but coal cannot make it. The trip uses up 1 t of oil for each tonne of black glass.
- One trip too many turns cold light and skyiron into scrap. Black glass without enough raw oil becomes scrap too.
- All other goods pass through unchanged.

#### New places

- A **Titan wreck** is the station of a Silent Rift. It uses black glass and gives 2 t of ichor for each tonne. It never runs out. The wrecks outside Rifts give only scrap.
- The **engine works** keeps the steel, skyiron and ichor that trains bring and builds a locomotive when the player orders it. The locomotive joins the spare parts.

| Locomotive | Costs | Better at |
| --- | --- | --- |
| Skyiron engine | 30 t of steel and 30 t of skyiron | 4 more wagons, and hills slow it half as much |
| Ichor engine | 30 t of skyiron and 20 t of ichor | One and a half times as fast |

- All of them burn coal. The diesel from steel and petrol is left out, because petrol does not exist yet.

#### The Wanderer

A house on legs that gives ichor for food and changes its place. It appears when a Silent Rift gets its first supplies.

- It only gives. It never damages track or stops trains, and it is never needed to win.
- It moves to one of the four closest empty cells every 60 days. The map shows the next cell 10 days ahead.
- Cold light holds it for 30 more days. The first time costs 20 t, the second 40 t and so on. That starts again after it has moved.
- There is one on a map.

#### Chosen while building

These rules were needed to finish the work. **The owner has not seen them.** Each can be changed.

- An effect counts while any part of a train is inside. Speeds multiply with the slope, and no train is slower than a tenth of its top speed. A loaded train in a raw Leaden Rift goes at a quarter of its speed.
- Goods change when the front of the train leaves the Rift, so once on each trip. A raw Changing Rift leaves skyiron, black glass and cold light alone.
- A closed Rift stops a train at the edge or in front of the portal. One that can no longer brake drives in. A waiting train may already occupy the block in front of it.
- Track goes through a portal if it ends within 10 m of the middle of both Rifts. Both ends then belong to one block. No other track can join there and no depot fits.
- The station stands about 60 m inside the Rift, at a level place chosen with the world. A Titan wreck stands only 20 m inside with level ground beyond the edge, because its freight yard has to be outside. Trains cannot bring supplies into a closed Silent Rift. Only a People card builds it, and that card counts for the goal. Track there has to be removed first.
- One card is enough for ever. A station takes no other cards and offers no contracts.
- The city needs strange goods only after step 10, so the usual goal of ten can be reached without Rifts.
- The Wanderer can stand on track of the player without harm. The player cannot build a place in the cell where it goes next.
- Prices of places and locomotives.

Not included: Rifts that grow, move or appear during a game, more than one pair of Twin Rifts, a warning before supplies run out, and removing a station.

## 3. Map actors and ownership

A Map Actor is a persistent world entity with identity, spatial location or extent, and composable state/behavior. Examples: city, mine, farm, steelworks, salvage site, mobile raider band. A depot is a railway building and not an actor, because it has no people, stock or needs. A map actor may own inventories, facilities, assets, production processes, needs, projects, agreements, relationships and contract offers. Not every actor has every capability. A location can contain multiple actors or facilities; ownership is distinct from location. Avoid a rigid type hierarchy.

The player controls a railway organization, its infrastructure, vehicles and resources, and may invest in municipal or independent actors. Investment does not automatically transfer ownership. Municipalities autonomously allocate resources, maintain services, assess needs, initiate projects and trade. Industrial actors operate and expand according to their own state. Aggregate rule-based decisions are sufficient initially.

Use the same validated actions for player and autonomous organizations. Competing railway AI is optional future scope, not required for a living world. No tactical RTS or individual citizen simulation is required.

### How actors live

**Older ideas.** [Energy, storages and the city](#energy-storages-and-the-city) decides how places and cities work now. This and the following subsections up to the evolution of cities are kept for later industries.

This and the following subsections were approved by the project owner on 2026-12-25 as a first version to iterate on. Nothing here is implemented. All numbers are starting values for balancing.

The owner defines actors, their statistics and cards in the [design spreadsheet](https://docs.google.com/spreadsheets/d/1kjMCIFjhXb0mduT4AftapH7gjkTb8waoHTY8QFzDzfE/edit), which needs the owner's permission to open. The tables in this document are a copy from 2026-12-25. If a number differs, the spreadsheet is right. The rules are defined here.

**An actor survives alone and thrives when connected.** Every living actor has a base level that it keeps forever without deliveries. It feeds itself, keeps its condition and produces a little. Supplies only add to that. If they stop, it returns to its base level. Neglect never closes an actor.

All actors share one model and differ only in a table of values.

| Stat | Meaning |
| --- | --- |
| Kind, name, place | Fixed when the world is created |
| Footprint and reach | The ground it covers, where no track can go, and [the ground](#ground-of-a-place) on which a freight yard can serve it |
| People | Those who live and work there |
| Stock | Amount of each good, with a storage limit |
| Condition | 0 to 100%, from ruined to restored |
| Deposit | What is left in the ground, only where it can run out |

Needs, surplus and the reason for slow work are derived from these and never stored.

Once per game day every actor eats, works and maintains itself, in that order. Actors are spread over the day by number.

```text
output = base + (full - base) * condition * scarcest supply
```

The scarcest supply is the lowest share, from 0 to 1, of the people, food and materials that full output needs. Supplies are used up in proportion to the output above the base level. Example: a coal mine has a base of 1 t, a full output of 10 t and a condition of 60%. Food for half the crew and enough timber give 1 + 9 * 0.6 * 0.5 = 3.7 t a day.

Supplies are needed continuously. An actor can store enough for 10 days of full output. When one runs out, the actor falls back to its very low base level, or stops if it has none, and everything that depends on its goods soon does the same.

Condition does not wear down. Delivered tools raise it. Only trains move goods. Actors never carry goods to each other.

### Living and dormant actors

A **living** actor works from the start. A **dormant** actor has no people and produces nothing until the player wakes it. The player can see and inspect it, builds a freight yard within its reach, starts a salvage project and delivers the workers, food and tools it asks for. It then works while it has workers and food, until its deposit is empty. What it produces belongs to the player, because nobody lives there and the player started the project. Living actors keep their own goods and barter.

### How the set of actors changes

- Cities and factories never close. Without supplies they stay at their base level.
- Coal mines, iron mines, quarries and oil wells have a limited deposit. When it is empty they close for good and leave a ruin that can be salvaged for scrap.
- The player finds new resources with [prospecting cards](#upgrades-and-cards).
- A new actor can also appear on its own. This is a rare event. How rare is not decided.
- The player can build industries. Each one needs a [card](#upgrades-and-cards).

### Industries built by the player

The player plays an industry card, chooses a place, connects it by rail and delivers the building materials. Mines and wells need a deposit. Factories can stand anywhere. The goods belong to the player at once. In exchange there is no base level: without supplies the industry stops. Its workers come from cities. The materials and the number of workers are not decided. The spreadsheet has suggestions.

### Chains and first actors

Chains have three tiers. Basic industries take goods from the land or need one step. Advanced ones combine basic goods. Complex ones need goods from advanced ones. Tonnes per game day:

| Actor | Tier | Base | Full | Supplies used at full output |
| --- | --- | ---: | ---: | --- |
| Farm | Basic | 2 food | 20 | 0.5 tools |
| Coal mine, 5,000 t | Basic | 1 coal | 10 | 2 food, 2 timber, 0.25 tools |
| Sawmill | Basic | 1 timber | 8 | 1 food, 0.25 tools |
| Iron mine, 6,000 t | Basic | 1.2 ore | 12 | 2 food, 2 timber, 0.25 tools |
| Quarry, 6,000 t | Basic | 1.2 stone | 12 | 1 food, 0.25 tools |
| Oil well, 7,500 t | Basic | 1.5 oil | 15 | 1 food, 0.25 tools |
| Water pump | Basic | 3 water | 30 | 0.25 tools |
| Power plant | Basic | 2 power | 20 | 10 coal |
| Steelworks | Advanced | 0.5 steel | 8 | 8 scrap and ore in any mix, 4 coal, 2 food, 0.25 tools |
| Refinery | Advanced | 0.8 fuel | 8 | 10 oil, 5 power |
| Concrete works | Advanced | 1 concrete | 10 | 8 stone, 4 water, 2 coal |
| Toolworks | Advanced | 0.8 tools | 8 | 4 steel, 4 timber |
| Machine works | Complex | 0.4 machine parts | 4 | 4 steel, 2 tools, 2 fuel, 10 power |
| Relic works | Complex | 0.1 relic parts | 1 | 2 machine parts, 1 ichor, 20 power |
| Locomotive works | Complex | | New locomotives | Steel, machine parts, fuel |
| City | | 0.2 tools | 2, with a workshop | 1 steel, 1 timber |
| Old battlefield, dormant, 800 t | | 0 | 10 scrap | 20 workers, 1 food |
| Titan wreck, dormant, 5,000 t | | 0 | 25 scrap | 80 workers, 4 food |

Living actors start at a condition of 40 to 70%. One tonne of tools repairs 2 points. The amount of forest near a sawmill sets its output once, when the world is created. The trees do not run out. A Titan is a giant war machine.

**Fluids** are water, oil, fuel and ichor. They travel in tank wagons and are counted in tonnes. There are no pipelines, because they would replace trains. Ichor is an exotic fluid, the thick black blood of dead Titans. It is pumped from their wrecks and runs out.

**Electricity** is not cargo and cannot be stored. A power plant supplies all actors within 3 km. If they need more than it makes, all get the same share.

The basic tier will be built first. Raiders, outposts, refugee camps and unique discoveries each need their own description.

### How cities evolve

A city starts with 200 people who feed themselves. Every 100 further people use 5 t of food, 3 t of water, 1 t of timber, 0.5 t of steel, 0.5 t of concrete, 0.4 t of fuel and 0.1 t of machine parts a day. A growing city needs food and water first, then timber, steel and concrete, and finally fuel and machine parts. The size at which each need begins is not decided. A city builds amenities from delivered materials, one at a time and in a fixed order. It decides by itself. The player influences it only through deliveries.

| Amenity | Cost | Effect |
| --- | --- | --- |
| Housing | 60 timber | Room for 400 people |
| Heating | 40 steel, 40 timber | Room for 600 people, burns 5 coal a day |
| Workshop | 40 steel, 20 timber | Up to 2 tools a day |

An amenity stays once built. Without supplies it stands idle and the additional people slowly leave, down to the first 200.

### Why a place is where it is

Approved by the owner on 2026-12-28 as the first of three stages. All numbers may be tuned after playtests.

| Field | |
| --- | --- |
| Name | Riches |
| Part of | World |
| Purpose | Give every place a reason to be where it is |
| Is | Coal, iron, oil and fertile land in the ground |
| Begins | With the world, from its seed |
| Has | Nothing that is saved |
| Changes | Where places stand |
| Player | Reads in the panel of a place why it stands there |
| Ends | Never |

The land comes first and places follow. Riches cover larger areas than the places, so there is also iron without a mine.

**The ground does not show riches yet.** The owner rejected the first paint on 2026-12-28: fields looked like bricks, black spots for coal were messy, and all of it was too strong. A subtler way needs its own approval.

| Place | Looks for |
| --- | --- |
| Coal mine | Coal, and a slope |
| Iron mine | Iron, and a slope |
| Farm | Fertile land, and level land |
| Sawmill | Forest |
| Quarry | A slope, and damp land |
| Brick kiln, steel mill | Ruined land, and level land |
| City | Good land close to the middle of the region |

- Every kind gives a piece of land a score from 0 to 1 by the same formula. Only the weights differ.
- If nothing suits well, the best of what is there counts. Every world still gets all its places.
- Iron is more common near ranges of mountains. Fertile land is moist and low, never on rich coal or iron, and forests end there.
- The panel of a place shows its reason, such as "Iron vein at the foot of a hill".

Chosen while building, for the owner to review:

- Each kind of riches covers about a fifth of the land.
- Every cell has only one spot. Coal, iron and fertile land decide where it is, and ruins, slopes and forest only where there are none of them.
- A cell whose land has to be repaired still takes the spot that needs the least work.

Next stages, which the owner has seen but which each need their own approval: small rocky hills where iron is rich, then wider fields around farms and mines that face away from their hill. Not included: deposits that run out, output that depends on the land, and new kinds of places.

### How actors are generated

**[Why a place is where it is](#why-a-place-is-where-it-is) replaces the rules for placing below.**

Actors are placed once from the world seed and then saved. The first scenario was planned with about 5 cities and 25 other sites in 10 by 10 km, which a scenario can change. The new chains need about 50 other sites, so the size of the region has to be decided again. Cities are at least 2.5 km apart and prefer ruined land. Every other site tries several random places and takes the best one: farms on moist open land, sawmills by forest, steelworks in ruins. Only a minimum distance between actors is kept. Names and starting stats are drawn within a range for each kind. Empty worlds without actors stay available.

### Outskirts

Approved by the owner on 2026-12-27. All numbers may be tuned after playtests.

| Field | |
| --- | --- |
| Name | Outskirts |
| Part of | Actor |
| Purpose | Make places large and fit them to the land |
| Is | Buildings around the middle that follow the height of the land |
| Begins | With the world, from its seed |
| Has | Nothing of its own. It reads the kind and size of the actor |
| Changes | Nothing. It is only a look |
| Player | Builds over it |
| Ends | With the actor |

- The middle of a place is 90 m across and holds its landmark. No track can cross it.
- Around it lie plots of 16 m. A place takes those that are easiest to reach from its middle, where 1 m up or down counts as much as 20 m on the level. It leaves out rock, water and its own roads and slag.
- On a slope a place is long and narrow and bends with the hill.
- A place is never a neat circle. Some ground is easier to cross than other ground, which gives it arms and bays. Buildings stand close together near the middle and get rarer farther out, with single ones at the edge. The owner asked for this on 2026-12-27.
- On slopes buildings stand in rows on steps 3 m high, with walls and stairs between them. Only the picture shows these steps. The level ground below the middle is [real land](#a-spot-in-every-cell).
- Track, freight yards, depots and signals may stand on outskirts. The buildings in the way disappear, which costs nothing, and return when the track is removed. Production does not change.
- The layout is fixed when the world begins and is never saved. A city has [fields](#land-of-the-city) instead.

The sizes are rough, because the edge is uneven and single buildings stand farther out.

| Place | Size on level land | Outskirts |
| --- | --- | --- |
| City | Its own [fields](#land-of-the-city) | Its own buildings |
| Coal mine | 180 m | Miners' rows, coal heaps, timber yards, carts |
| Iron mine | 180 m | Red heaps, carts, workshops, huts |
| Steelworks | 200 m | Brick halls, pipes, scrap yards, workers' houses |
| Farm | 240 m | Fields along the slope, hedges, orchards, a few cottages |
| Sawmill | 180 m | Logs, stacks of boards, huts, cottages |
| Quarry | 180 m | Red heaps, carts, workshops, huts |
| Brick kiln | 180 m | Brick halls, heaps, carts, workers' houses |

Not included: streets that affect the game, damage to buildings and people walking around.

### Ground of a place

Approved by the owner on 2026-12-27. All numbers may be tuned after playtests.

| Field | |
| --- | --- |
| Name | Ground of a place |
| Part of | Actor |
| Purpose | Show what a place is and where a freight yard serves it |
| Is | The land that is close enough to the middle of the place |
| Begins | With the world, from its seed and the natural land |
| Has | Nothing that is saved |
| Changes | Which place a freight yard serves, and where land [cannot be shaped](#shaping-land) |
| Player | Places freight yards on it. Track and buildings may stand on it as anywhere else |
| Ends | With the actor |

- A freight yard serves a place if the middle of the yard stands on its ground.
- The ground reaches about 200 m on level land and never more than 260 m. A metre up or down counts as much as 10 m on the level, and some land is harder to cross than other land. So the ground has an uneven shape and is shorter up and down a hill.
- It never leads across rock or water and bends around them.
- Every kind of place has its own paint. It gets thinner towards the border and ends there without a line. The freight yard tool shows the exact border.
- About a quarter of the trees and plants on it are left.
- Grounds never meet, because places are at least 520 m apart. The middles of their [cells](#cells) are at least 800 m apart.

### Land of the city

Approved by the owner on 2026-12-30 with three pictures of a study made outside the game. On 2026-12-31 the owner chose a newer study, in which the city grows along main roads as on maps of real cities. All numbers may be tuned after playtests.

| Field | |
| --- | --- |
| Name | Land of the city |
| Part of | Actor, only the city |
| Purpose | Make the city really grow, and show where it will grow |
| Is | Fields around the city that it takes one after another |
| Begins | With the world, from its seed, the natural land, the places and the old roads |
| Has | Nothing that is saved. The number of people says how many fields are taken |
| Changes | Nothing. It is only a look so far |
| Player | Sees where the city will grow and builds anywhere on it, as before |
| Ends | With the city |

- **A field holds 200 people** and is about 155 m wide. Fields are uneven, like the large cells of the map. 20,000 people need 100 of them, which is about 2 km across.
- **Five fields make a district** of 1,000 people. The village is the first field of the centre.
- **Main roads come first.** They leave the city in about eight directions, wander, fork, and pieces of rings join them. All of them can be seen from the start and end 1,400 m from the middle.
- **The city grows along its main roads**, in arms with open land between them. A new district begins right beside the city. It takes the closest land, where land at a main road seems closer and land that is hard to cross farther away.
- Main roads lead around rock, water and the ground of other places and climb at most 12%. Like [old roads](#old-roads) they block nothing, and track ignores them. Trees and outer buildings keep off them.
- **Each district after the centre leaves a park beside it.** No houses ever stand there.
- Fields leave out rock, water and the ground of other places. They can cross the sides of the large cells.
- A district has one main kind: centre, old town, brick quarter, garden suburb, industry or flats. The game chooses them in a fixed order. Industry is the first one that begins at 5,000 people. It makes and needs nothing.
- If the city shrinks, it gives up its last fields first.
- [Lines on the land](VISUAL_STYLE.md#fields-of-the-city) show all of this.

Buildings in the fields, approved together with this and built on 2026-12-31:

- **The centre is the highest part.** Crooked towers of stacked boxes stand there, steeply higher towards the middle. All of them rise with the whole city, up to about 250 m. The water tower and huts of the village make room for towers at 800 people.
- The other kinds are lower: small joined houses with a church in the old town, long tenements around yards in brick quarters, flats of 4 to 10 floors in rows, halls with chimneys, tanks and goods in industry, and single houses in gardens.
- About a quarter to a third of the blocks in a district come from other kinds or are small green squares. Blocks of the centre are never mixed. About one field in five has a church or a hall with a dome.
- **Every field has small streets of its own** that follow the closest main road.
- Houses fill the youngest field bit by bit, first along main roads. The youngest fields keep gaps, so the city gets sparse towards its edge.
- Parks have groups of trees and often a pond, and never houses.
- **Up to six small villages** stand at main roads farther out. They are only a look, have no people and need nothing. The city swallows them.
- Buildings make room for track, freight yards and land that the player moved, and return when it is gone. They can be higher than track beside them and hide trains.

Not included: districts that make or need goods, more than 20,000 people, a choice of districts by the player and losing people to track.

Chosen while building, for the owner to review:

- A city without enough free land keeps the fields it has, and further people need none.
- The buildings change with every 50 people.
- A building stands level on a slope with a deep foot. There are no steps in the land as around other places.
- Villages stand beside main roads, not exactly at their forks.
- Old roads close to the city are its first main roads and stay in good order there. New ones leave only in directions that have none.

### Old roads

Approved by the owner on 2026-12-27. All numbers may be tuned after playtests.

| Field | |
| --- | --- |
| Name | Old roads |
| Part of | World |
| Purpose | Show that the places of the old world belonged together |
| Is | Cracked roads that join the places and have partly disappeared |
| Begins | With the world, from its seed, the land and the places |
| Has | Its line and a condition from 0 to 100% for every 20 m |
| Changes | Nothing. It is only a look so far |
| Player | Looks at it and builds over it |
| Ends | Never |

- Roads join all places. They form the shortest network that joins them all, with about 3 more links that make loops.
- A road takes the easiest way over [buildable land](#buildable-land) and avoids going up and down. It never crosses rock or water. A place that cannot be reached has no road.
- Existing road is cheaper than new road, so roads merge and part at junctions.
- Roads are 6 m wide, bend with a radius of at least 15 m and climb at most 12%. They begin where the dirt tracks of a place end.
- Roads are more worn on ruined land. About a quarter of them cannot be seen at first. Only the picture reads the condition. The road below is always complete.
- Trees and outer buildings keep off the road that can be seen. Trees grow where it has faded.
- Roads and track ignore each other, and roads block nothing.
- Roads and their condition are saved.

Not included: trucks, repairs, a road tool, bridges and traffic.

These details were chosen during the work and not discussed with the owner beforehand:

- A metre on existing road costs 0.6 of a new one. A metre up or down costs as much as 10 m on the level.
- Loops go where they save the longest way round. At least half of a loop has to be new road.
- Roads stay 80 m from the middle of every place, also of scrap piles and wrecks. They reach at most 600 m beyond the outermost places.
- Chance and the ruin of the land count the same for the condition.
- Trees keep 6 m from the middle of a visible road and buildings 13 m.
- Roads are not on the small map.

### Energy, storages and the city

Approved by the project owner on 2026-12-29 and implemented as [sprint 4](ROADMAP.md#sprint-4). The owner worked it out in an economy laboratory, a small simulation in the browser. All numbers may be tuned after playtests.

| Field | |
| --- | --- |
| Part of | World |
| Purpose | Make a railway that has to grow with the city and pay for itself |
| Is | Goods in storages that keep trains running and a city growing |
| Begins | With a new game: a village, a storage with 100 energy, an old steam engine and about 300 m of old track towards the closest coal mine |
| Has | An amount of every good in each storage, the people of the city and how well it was supplied in the last days |
| Changes | The speed of trains, the size of places and of the city |
| Player | Builds track, places storages, buys locomotives and gives trains their routes |
| Takes | Goods that trains bring |
| Gives | Energy for trains, track, locomotives and storages, and goods for the city |
| Ends | Never. There is no overall goal yet |

**Energy.** All fuel in all storages together is the energy of the player. 1 t of coal is one energy and 1 t of lumber half of it. Coal is used first.

- It buys locomotives and storages, anywhere on the map. Removing them gives everything back.
- Running trains use it every day, also when they wait at a signal. Stopped and parked trains use none.
- Track costs nothing to lay and 0.2 energy per kilometre a day. [Cuttings, banks](#earthworks) and [shaped land](#shaping-land) count as more track.
- Without energy trains crawl at a quarter of their speed and never stand still, so a player can always fetch more coal.

**Storages.** A [freight yard](#freight-yards) on the ground of a place only loads and unloads there and is free. Anywhere else, also on the ground of the city, it is a storage. That costs 200 energy and holds up to 1,000 t of every good.

**The city** takes what it needs from storages in its reach, each good from the one that has the most. The reach is measured from the middle of the city and grows with it, by a decision of the owner on 2026-12-30. The city grows through twelve [checkpoints](#checkpoints-and-cards).

| From people | Name | Reach | Needs |
| ---: | --- | ---: | --- |
| 200 | Village | 800 m | 100% food |
| 450 | Village | 800 m | 80% food, 20% lumber |
| 1,000 | Town | 1,000 m | 60% food, 20% lumber, 20% bricks |
| 5,000 | Industrial town | 1,400 m | 45% food, 15% lumber, 15% bricks, 25% steel |

- All needs together are 15, 50, 200 and 500 t a day for 200, 1,000, 5,000 and 20,000 people.
- The city grows if it gets more than 70% of everything together, by up to 5% a day, and shrinks by up to 3% a day if it gets less. Supplies are averaged over 5 days.
- It passes a checkpoint only if it gets 80% of every single good. It never falls below the last one that it passed.
- It stops at 20,000 people for now.

**Places.** Each good comes from one kind of place.

| Place | Makes | From |
| --- | --- | --- |
| Coal mine, farm, sawmill, quarry, iron mine | Coal, food, lumber, clay, iron ore | The land |
| Brick kiln | 1 t of bricks | 2 t of clay |
| Steel mill | 1 t of steel | 1 t of coal and 1 t of iron ore |

- Goods are free to take. A place makes 40 t a day at first and holds what it makes in four days.
- It grows while it works and trains take its goods away, by 5% a day at first and more slowly the larger it is. One that is full stops and slowly shrinks, down to 40 t. A place that takes from the land makes at most 100 t a day, or more with cards. The others have no limit besides the goods they get.

**Locomotives** differ in weight, power and price. [Their speed](#climbing) follows from that and from the weight of the train.

| Locomotive | Pulls well | Weight | Power | Energy a day | Price | People |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Old steam engine | 3 wagons | 45 t | 150 kW | 1.2 | 40 | |
| Steam engine | 5 wagons | 60 t | 260 kW | 1.8 | 120 | 1,000 |
| Heavy steam engine | 8 wagons | 100 t | 500 kW | 3 | 250 | 5,000 |

- The number of wagons is advice and no limit. A train that is too heavy barely moves.
- Better locomotives stay available once the city has had enough people.
- **Every resource has a wagon of its own.** Wagons are free, hold 20 t and weigh 8 t.

Chosen while building, for the owner to review:

- What does not fit at a place or storage stays on the train.
- Energy that comes back lies in the storages as coal. The last storage cannot be removed, and neither can one with goods.
- No energy is kept back for trains, so a purchase can use up all of it.
- 20,000 m³ of moved earth count as 1 km of track.
- The first place of every kind stands close to the city and the others spread out.
- Nobody can build in empty cells.
- For testing, a button adds 100 t of everything to the first storage. It must be removed before the final game.

### Checkpoints and cards

Approved by the project owner on 2026-12-30. The numbers may be tuned after playtests.

| Field | |
| --- | --- |
| Part of | World |
| Purpose | Always have a next goal close by, and make each one a decision |
| Is | A card that the player chooses when the city passes a checkpoint and uses on the railway |
| Begins | When the city passes a checkpoint |
| Has | A kind |
| Changes | Nothing until it is used |
| Player | Chooses one of three cards and drops it on a place, a storage or a train |
| Takes | Nothing |
| Gives | An improvement that stays |
| Ends | When it is used |

**Checkpoints** are at 300, 450, 700, 1,000, 1,500, 2,200, 3,300, 5,000, 7,000, 10,000, 14,000 and 20,000 people. The city passes one only if it gets 80% of every good that it needed so far, and never falls below it again. So every checkpoint gives exactly one card, also when the city shrinks and grows again.

**Choosing.** Three different cards are offered. They follow from the seed and the number of the checkpoint, so opening a save again never changes them. The choice can wait. If several wait, the oldest comes first.

**Using.** A card is gone when it is used and its effect stays. The same card can be used again and adds up. There is no limit on cards that wait and they never expire.

| Card | Used on | Effect |
| --- | --- | --- |
| Deeper shaft | A mine, farm, sawmill or quarry | It can grow by 100 t a day more |
| Second good | A mine, farm, sawmill or quarry | It makes another good too |
| Bigger storage | A storage | It holds 1,000 t more of every good |
| Longer reach | A storage | The city takes goods from it 400 m farther away |
| Better boilers | Any train | All locomotives get 10% more power |
| Bigger wagons | Any train | All wagons hold 2 t more |

**The second good** is iron ore for a coal mine, coal for an iron mine or a quarry, lumber for a farm and food for a sawmill. The owner confirmed this on 2026-12-30.

In the desktop game a window in the middle of the screen offers the cards and time stands still while it is open. It waits until the player has put down a tool. [Cards lie at the right edge](VISUAL_STYLE.md#interface).

Chosen while building, for the owner to review:

- A place can have only one second good, and makes as much of it as of its own. It grows while trains take one of them away and shrinks only when it is full of both.
- Removing a storage loses the cards that were used on it.
- Percent of power count from the original locomotive, so ten cards double it.
- The plan view hides the cards, because it only shows the railway.

The next steps, with what is decided and what was only tried in the lab, are in [the direction of the game](ECONOMY_PLAN.md#steps).

## 4. Railway traffic

Approved by the project owner on 2026-12-24. Track, signals, blocks, depots and trains are [implemented](ROADMAP.md#traffic-model). Freight yards and repeating routes are part of [sprint 1](ROADMAP.md#sprint-1). Full orders, wreckage and the game log are not implemented. The block and signal principles follow OpenTTD.

### Trains and depots

- A depot is already on the map, or the player builds it. It is a railway building, not a map actor.
- The player creates a train in a depot as an abstract object, then adds or removes locomotives and wagons. Trains can be changed and upgraded only in a depot.
- A train has at most one locomotive for now.
- A train without a locomotive still exists but cannot leave the depot.
- Locomotives differ in statistics such as speed, acceleration and power. A more powerful one can pull more tonnes of cargo. [Their speed](#climbing) follows from power, pull and weight.
- The window of a train shows every vehicle and what is in it, approved on 2026-12-27. The game stores only how much a train carries of each resource. For the picture, wagons for one resource fill from front to back. This never affects the game, and the map shows the same.
- A depot stands at an open end of track and holds any number of trains. It can be removed only when empty. Depots and wagons cost nothing. Locomotives [cost energy](#energy-storages-and-the-city).
- A train inside a depot occupies no track. It leaves when the first block is free. It always leaves front first, so a depot at the end of a line also lets trains turn round.

### Track, blocks and signals

- **Track** is a map of connections between junctions, freight yards and depots. It changes only through construction. There is no stored list of every possible route, because the number of routes doubles with each passing loop in a row.
- Junctions and ends divide track into parts. The player removes a whole part, or only a stretch of track. The signals on it go with it, also when the player undoes track, as approved on 2026-12-29. A depot protects what it stands on, and [claimed track](#building-while-trains-run) cannot be changed.
- A **block** is all connected track, including junctions, up to the nearest signals. It is either free or occupied, and only [path signals](#path-signals) let trains share it. Track without signals is one block. A signal in the middle of a line divides it into two.
- A **signal** is a boundary between blocks. It is green when the block behind it is free and red otherwise. It makes no decisions.
- A **one-way signal** is the same signal, but trains cannot pass it from the other side.
- Track and signals can be changed [while trains run](#building-while-trains-run).
- The player can [lay track beside other track](ROADMAP.md#track-beside-track) or two tracks at once. The result is ordinary track.
- The player can keep new track on a [grid](../README.md#grid-and-snapping) of 10 m, approved on 2026-12-30. Showing the grid and snapping to it are separate switches, both on at the start. With snapping, straight and curved track runs along the grid or at 45 degrees, because only then does every piece end on a point of it. A joint on existing track lies on that track and on the grid at once, as the owner asked on 2026-12-30: at a point of the grid, or else where the track crosses a line of it. Ends of track and junctions come first. The result is ordinary track, and saves know nothing about the grid.
- Track and signals are the only building tools. Passing loops, turning loops and larger layouts are not separate objects. The player makes them from track and signals.

### Path signals

Approved by the owner on 2026-12-29. They follow OpenTTD.

| Field | |
| --- | --- |
| Part of | Track |
| Purpose | Let trains use separate tracks of one block at the same time |
| Is | A signal that asks for a free path instead of a free block |
| Begins | When the player places it, facing one direction |
| Has | Its place, the direction it faces and whether it is one-way |
| Does | Lets a train in when its whole path is free |
| Player | Places, turns and removes it |
| Ends | When the player removes it |

1. A train takes the shortest way to its destination whose path is free. If there is none, it waits.
2. A path leads to the next signal that faces the train, its stop in a yard or a depot. The train claims all of it or nothing.
3. Two paths conflict if they share a piece of track or a junction, in any direction. Pieces end at junctions, crossings, signals and ends of yards.
4. Each piece becomes free once the last wagon has left it.
5. A train that goes on from a stop inside such a block claims the rest of its path in the same way.

- Trains pass a path signal from behind as if it were not there, and their path leads on. They cannot pass a one-way path signal from behind.
- A train that enters by an ordinary signal or from a depot needs the whole block empty and keeps all others out until it has left. A path signal just outside a depot helps.
- A path signal is green only while a train has a path through it, until its last wagon has passed. Its board has a different shape.
- A train that cannot brake in time passes it at red, as at any signal.
- A train waits where its path ends, even across a junction. Where to place signals is up to the player.
- Every path through a junction or over a [crossing](#crossings) conflicts with every other one there. Path signals help where tracks have separate junctions.
- Entry, exit and combined signals, priorities and automatic placement are not part of this.

### Crossings

Approved by the owner on 2026-12-29.

| Field | |
| --- | --- |
| Part of | Track |
| Purpose | Let two tracks cross, for example in an X between parallel tracks |
| Is | A place where one track runs over another at the same height |
| Begins | When the player lays track across other track |
| Player | Lays and removes the tracks |
| Ends | When one of the tracks is removed |

1. Trains go straight over and cannot change to the other track there.
2. Both tracks belong to one block.
3. Two paths over the same crossing conflict. A train waits at its path signal and goes once the last wagon of the other has passed everything they share.
4. Trains that meet on a crossing crash.
5. Tracks cross at 30 degrees or more and at the same height, but not in a freight yard, on a junction or at a signal.

- The rule holds everywhere, not only in an X. The game finds crossings from the shapes of the tracks, also in older worlds.
- Track that trains have claimed cannot be crossed, and track that crosses it cannot be removed, because this divides or joins its pieces.
- On a junction or at a signal means closer than 1 m to it, or to the end of a track.
- Track that passes at least 5 m above is a [bridge](#bridges) and no crossing.

### Building while trains run

Approved by the owner on 2026-12-27.

A change is refused only if it touches track that a train has claimed, or if it would put two trains in the same block.

- **Claimed track** is the track under a train and the track it has already committed to, up to a junction, a signal, a stop or an end of track. It consists of whole pieces between junctions, signals and ends of yards. The junctions and signals along it and at its ends belong to it. A line without any of them is claimed as a whole.
- Behind ordinary signals trains still occupy whole blocks, and claimed track matters only for building. Behind [path signals](#path-signals) it is the path.
- The rule is the same for track, signals, freight yards and depots. A freight yard touches the track that crosses its short ends.
- New track may join the far end of claimed track. This changes nothing that the train has claimed, and the player can build on for a train at a dead end. A signal or depot there still has to be removed first.
- Removing a signal or laying track cannot join two blocks that different trains occupy.
- A new signal can appear too close for a train to stop. The train passes it at red, as it does when blocks are too short, and a collision is the player's loss.
- A train whose way is gone drives to the end of its claimed track and stops there.
- Stopped, waiting and crashed trains keep their claimed track.
- The game names the train that is in the way.

Signals on claimed track are not part of this.

### Train movement

A train knows its destination and the blocks it occupies. It knows nothing about other trains.

1. It asks whether the block behind the next signal is free, or at a [path signal](#path-signals) whether a path is. If so, it occupies the block and continues. Otherwise it brakes to stop before the signal.
2. At a junction it takes the shortest free way that leads to its destination, however long. If no way is free, it waits before the junction.
3. It frees a block once its last wagon has left. A long train can occupy several blocks.
4. It only moves forward and never reverses. Track must be laid so that trains can turn round. The simplest way is a turning loop at the end of the line.

Trains are processed one after another in order of their number. If two ask for the same block on the same tick, the first occupies it and the second finds it occupied. There is no priority for waiting longer, so a train can wait a long time in heavy traffic.

Trains accelerate and brake gradually. If blocks are too short for a train to stop in time, it passes the red signal and can collide with another train. That is the result of the player's track layout. The game does not prevent it.

A collision destroys the trains and their cargo and leaves wreckage. The player has to clear it with the tool for removing objects and gets nothing in return, so a collision is always a loss.

Until wreckage is implemented, trains that collide stop for good and block the track until the player removes them.

The player can stop a train at any moment and start it again with a button. A waiting train shows which block it is waiting for and for how long.

### Climbing

Approved by the owner on 2026-12-29. It replaced a fixed loss of speed for each percent of slope.

| Field | |
| --- | --- |
| Part of | Train |
| Purpose | Make power, weight and a level line matter |
| Is | The top speed of a train where it is now |
| Begins | When the train moves |
| Changes | The speed of the Train |
| Player | Chooses the locomotive, the number of wagons, the load and the line |
| Ends | When the train stops |

- A train goes as fast as its locomotive can pull it: its pull equals the rolling resistance, the slope and the drag of the air.
- **Trains feel only 15% of a slope.** The owner found on 2026-12-30 that they reacted too strongly and asked for even less on 2026-12-31, when it was a third. This share is an option of the world in percent, `--slope-weight`. 15 is the default, chosen by an agent, and at 100 a slope pulls as in nature. It will be adjusted after playing.
- The slope is the height difference between front and rear, divided by the length of the train.
- Downhill a train is at most one and a half times as fast as on level land. An empty train needs up to 260 m to brake there, so signals that are closer together can be passed at red.
- A train that is too heavy still moves at 1 m/s, so it never gets stuck.
- Without energy it goes at a quarter of its speed.
- Speed changes gradually, at the rate the train accelerates.

| Locomotive with its wagons | Full | Empty | Full, 5% uphill | Full, 20% uphill |
| --- | ---: | ---: | ---: | ---: |
| Old steam engine, 3 | 31 km/h | 39 km/h | 22 km/h | 11 km/h |
| Steam engine, 5 | 37 km/h | 49 km/h | 25 km/h | 12 km/h |
| Heavy steam engine, 8 | 43 km/h | 55 km/h | 30 km/h | 14 km/h |

### Routes

Approved by the owner on 2026-12-30.

| Field | |
| --- | --- |
| Part of | Player |
| Purpose | Give several trains the same orders and show what a line demands |
| Is | A named list of stops that trains share |
| Begins | When the player creates it |
| Has | Its name and its stops with their orders |
| Changes | The stops of its trains |
| Player | Names it, changes its stops and moves trains to it |
| Ends | When the player removes it |

- It is called after its first and last stop, such as "City > Coal mine", until the player names it. A second one with the same name gets a number.
- A change of its stops counts for all its trains at once.
- *Unspecified* is a special route without any data. It only holds the trains that have no route, and new trains begin there.
- When the player removes a route, all its trains become unspecified.
- The player drags trains from one route to another. If a train cannot go to a route, a message says so and nothing changes. That is so if no way leads the train to the stop that it would head for, or if it has crashed.
- An unspecified train brakes to a stop where it is. One on its way to a depot still goes there.
- The window of a route shows its numbers, a graph of its slopes and its stops. The graph covers the whole round on the shortest way, back to the first stop, with the depots where trains turn round.

Not included: measured travel times, the energy that a route uses and slopes on finished track.

### Orders

- A train follows the list of orders of its [route](#routes) and can visit many freight yards.
- An order says how much to load and how long to wait. The train can wait for a full load or for a set time.
- Each stop has one of three ways to leave, approved on 2026-12-27. *When loaded* leaves after the usual time. *Full load* leaves once every wagon that can carry the chosen goods is full, other kinds do not count. It can wait forever and blocks the track. It needs something to load. *Set time* leaves after 10 to 300 seconds with what it has.
- A train that waits goes on unloading and loading once a second.
- A route repeats from its last stop to its first.
- The last order wins. Sending a train to a depot puts its route on hold. Starting it or giving it a route cancels the trip to the depot. A new route starts the train at once. It keeps heading for the same yard if the new route has it, and otherwise starts from the first stop.
- Loading time is a variable that depends on the cargo type, the actor and global upgrades.
- The player can order a train to return to a depot. It tries to get there.
- If no track leads to the destination, because the track was changed or the destination was demolished, the train logs this, goes to the nearest freight yard and stops there. The same rule applies to a yard and to a depot.
- If it cannot reach any yard either, it stops and logs an error.
- A train stopped for lack of a way does not resume by itself, even if a way exists again. The player starts it with the button.
- A train ignores freight yards where it has no order to stop and passes through them.

### Freight yards

Approved by the project owner on 2026-12-27 and implemented. They replace stations, which looked like stops for passengers and served only one track.

| Freight yard | |
| --- | --- |
| Part of | Railway |
| Purpose | Load and unload trains, and bring several lines to one place |
| Is | A level area of 80 x 45 m with room for three tracks. It serves a place, or is a [storage](#energy-storages-and-the-city) of the player |
| Begins | When the player clicks beside a track. The goods lie on the side of the click |
| Changes | The cargo of trains that stop there and its own stock |
| Takes | What trains unload |
| Gives | What trains load, energy and goods for the city |
| Ends | When the player removes it. A storage must be empty, and no route may use it |

1. It serves every track that enters at one short end and leaves at the other. Junctions must be outside.
2. A train stops with its front at the far end, so its wagons stand beside the goods.
3. An order names the yard and not a track. The train takes the shortest free way to any of its tracks, as at every junction.
4. It needs nearly level ground, and its tracks lie on that ground. "Nearly" means 2 m.
5. Its tracks are ordinary track and can be removed like any other. The yard and its goods stay.

- It loads and unloads at the actor on whose [ground](#ground-of-a-place) its middle stands. All buildings of a place stand on that ground. Without an actor, and on the ground of the city, it is a storage.
- Lines that never touch can use the same yard. If all of its tracks are taken, a train waits.
- For more than three tracks the player builds a second yard. Every storage has its own stock.
- The longest trains stick out of the yard and still load completely.
- A yard on the ground of a place costs nothing and a storage 200 energy. New track cannot cross its goods.
- The marks where trains stop follow from the track. The player never places them.

### Areas of effect

Every actor has an area of effect and can act within it. A sawmill with trees in its area can produce wood. A freight yard built by the player within reach of that sawmill can accept its wood for loading.

### Game log

The game keeps a list of messages for the player, each with a level: info, warning or error. All systems report through it.

### Passing loops and blocked trains

A passing loop is an ordinary layout of track and signals. It needs signals at both ends of both tracks. Otherwise the junctions join the two tracks into one block and only one train can enter.

Trains can block each other. This follows from the track layout and is for the player to solve. The game does not detect, predict or prevent it, does not warn about it and does not limit the number of trains.

As a temporary solution, the player can remove a train from the map together with its cargo. This is to be replaced by something better. See the idea of slow reversing below.

### Not decided

Ask the project owner before implementing any of these.

- What replaces removing a train that is blocked head-on. The leading idea is that trains can reverse very slowly, back to the previous yard, so the player can build a way around. This would change the forward-only rule.
- Whether wreckage keeps its blocks occupied until it is cleared, and whether a collision damages the track.
- Whether a train can later have more than one locomotive.
- How trees that a sawmill uses are represented and whether they run out. Forests are decoration today.

Ideas for later:

- An order that waits for another train to unload before loading. Waiting until the yard has the cargo would give a similar result without trains knowing about each other.

## 5. Resources, inventories and storage

Goods move only by train. The exceptions are energy, which is taken from the [storages](#energy-storages-and-the-city) wherever it is used, and the city, which takes from those in its reach. A warehouse here is any place that stores goods. A depot is the place where [trains are assembled](#trains-and-depots). Every quantity has a type, a unit, an owner and a physical place. An aggregate overview is a query, not a storage location.

### Who owns what

The place decides the owner. There is no separate record of somebody else's cargo on a player's train.

| What happens | Who owns it afterwards |
| --- | --- |
| The player loads cargo into a train | The player |
| The player unloads into their own warehouse | Still the player |
| The player unloads into a map actor's warehouse | That actor. The player cannot use or take it back |
| Cargo is destroyed or stolen on the way | Nobody, or the thief. The player has lost it |

**Loading** goods that a place makes is free since 2026-12-29. Loading from the player's own warehouse needs nothing.

**Unloading** into an actor's warehouse is possible only when the actor allows it. It allows a cargo when it needs the cargo to operate. An actor that has no use for a cargo refuses it. The refusal must say why.

Delivered cargo cannot be collected again and delivered twice, because it has changed owner.

### Wagons and the cost of track

Decided by the owner on 2026-12-29: every resource has a wagon of its own, and a wagon carries nothing else. Food travels in covered wagons, coal and iron ore between high and low iron walls, clay in tubs, bricks between low boards, lumber between stakes and steel on flat wagons.

Laying track is free. It uses 0.2 energy per kilometre a day, see [energy](#energy-storages-and-the-city).

#### Earthworks

Approved by the owner on 2026-12-26, and on 2026-12-29 with energy instead of steel.

| Field | |
| --- | --- |
| Part of | Track |
| Purpose | Make flattening the land a decision |
| Is | More energy for track that lies away from the land |
| Begins | When track is built |
| Changes | The energy that Track uses in a day |
| Takes | Energy from the [storages](#energy-storages-and-the-city), like track |
| Gives | Nothing |
| Ends | With its track |

- Every metre above or below the land adds 50% to the length that counts. The first metre is free, so that many tiny pieces are not the cheapest way. 100 m of track 3 m deep count as 200 m.
- Depots are free and level.

### No reserved goods

Goods are never reserved. A stockpile holds an amount and whoever validly takes from it first gets it. Several takers in one tick are served in the fixed command and actor order. A promise is not stock: goods on the way and goods promised to someone are shown as information and block nothing. An actor may refuse to trade below the amount it wants to keep. That is a decision of the actor, not a mark on the goods.

Occupying [blocks of track](#track-blocks-and-signals) is something else and follows the railway rules.

### Storage

Inventories have finite, configurable capacity. Construction projects can upgrade it. Capacity may be shared or resource-specific, with explicit units. Begin with simple capacity. Specialized tanks, spoilage and loading equipment can follow when useful. Containers include producer yards, municipal and player warehouses, wagons and construction stockpiles. Player warehouses can grow into hubs with sidings, transfer, maintenance and security. No mandatory hub levels.

Operations are load, unload, transfer, consume, produce and lose. Each needs physical access, enough stock, room at the destination and permission. Each happens completely or not at all for the amount moved.

When a warehouse is full, the train unloads what fits. The rest stays aboard and the train leaves with it (*proposed*), so one full warehouse does not block a yard. Production slows or stops when its output does not fit. Nothing is silently thrown away. A capacity reduction must say what happens to the excess.

Example: the player loads 100 t of coal at a mine. The coal is now the player's. They unload 80 t at a steel mill that has no room for more. Those 80 t now belong to the mill. The other 20 t stay aboard and can go to a storage of the player.

Stock, capacity, production and consumption rates, forecast depletion, accepted cargo and what an actor offers for trade must be inspectable.

Trains load and unload in [freight yards](#freight-yards).

## 6. Unified operational supply and production

**Older ideas.** [Energy, storages and the city](#energy-storages-and-the-city) decides how places, goods and the city work now, and [the direction of the game](ECONOMY_PLAN.md) what comes next. Do not build from this section without asking the owner.

Use one data-driven operational process model rather than separate production engines for raw materials, workforce, energy or industrial support. A process defines input requirements, output quantities/rates, capacity, condition, operating modes, availability and time. Requirements can be consumed, retained/allocated while operating, or supplied as a local flow; these are properties of the same model, not distinct production subsystems.

A process may have zero inputs, one or multiple inputs and one or multiple outputs. Baseline and enhanced operating modes can coexist with explicit shared capacity and allocation rules. Actual output depends on available operational supplies, output storage, equipment condition and other configured constraints. Do not assume every missing supply causes complete shutdown: the process definition specifies fallback rates or stopping behavior.

Examples (numbers illustrative):

| Process | Operational supplies | Output |
| --- | --- | --- |
| Coal mine at its base level | None | 1 t coal/day |
| Coal mine with supplies | Food eaten by the crew | Up to 10 t total coal/day |
| Steelworks | Ore and other configured supplies consumed | Steel |
| Salvage operation | People at the site, food consumed over time, finite recoverable material | Scrap |
| Coal power plant | Coal consumed over time | Electricity supplied locally |
| Workshop | Scrap, electricity and configured supplies | Machine parts |

Food enables enhanced extraction and is gradually depleted. The mine falls back toward its baseline when food runs out. The [formula for output](#how-actors-live) sets how quickly. Electricity production continues only while required coal and other operating conditions are available. Electricity is an operational supply represented by generation and allocation rates, not a stockpile of freight unless a storage technology explicitly exists.

### People and animals as passengers

Withdrawn by the owner on 2026-12-26. No train carries people. They are a [number of the city](#energy-storages-and-the-city). Older text that speaks of workers and passengers needs a new decision before anything is built from it. Animals are not decided.

Work slows or stops when workers or food are missing or the salvage is exhausted.

A process cannot consume nonexistent supplies, use the same worker or energy twice, or exceed storage. Resource extraction draws down finite deposits where configured; salvage is finite by default. Transformation recipes account for consumed inputs and produced outputs; conservation applies to transfers and explicit source/sink accounting, not equality of masses for arbitrary recipes. Specify how competing processes allocate scarce supplies and how partial batches are handled.

Production/consumption should be calculated over simulation time with explicit units and rounding. A game day lasts about one minute at normal speed, 1,200 ticks (*proposed*), so "1 t/day" is something a player can watch. The day is a scenario setting. Trains keep their speed.

Trains [use energy](#energy-storages-and-the-city). Without it they crawl, so a player can always fetch more.

Settle elapsed activity before changing rates or inventories; preserve fractional remainders. Schedule depletion, capacity, delivery and other relevant boundaries instead of polling every actor each frame. A query must not mutate authoritative state.

## 7. Needs, autonomy and settlement development

**Older ideas.** [Energy, storages and the city](#energy-storages-and-the-city) decides how places, goods and the city work now, and [the direction of the game](ECONOMY_PLAN.md) what comes next. Do not build from this section without asking the owner.

Actors derive needs from operating processes, population, wanted stock levels, projects and opportunities. Desired stock is distinct from actual stock and consumption. An actor can have several needs and products simultaneously. Expose both current shortages and potential gains from supplying a need.

Settlements use the same actor/process/inventory model as other sites, with aggregate population, housing and municipal services. They independently choose priorities and initiate projects. Shortages limit growth and advanced capabilities. They can take a settlement back to its [base level](#how-actors-live) and never below it. No mandatory survival countdown.

Player investment supplies resources, equipment or services to another actor, potentially in exchange for future output or access. Natural consequences (e.g. coal enables electricity, electricity enables workshop output) are not scripted rewards.

## 8. Barter and trade

**Older ideas, not in the game since 2026-12-29.** Goods are free to take and [energy](#energy-storages-and-the-city) pays for everything.

No universal currency or disguised global trade credits. Actors exchange physical resources, equipment, services, access or information. Local valuation depends on their own stock, the stock level they want to keep, production needs and opportunities. Exact valuation/negotiation algorithm is open; start with understandable configured offers before introducing dynamic negotiation. Respect diminishing utility and capacity.

Trade offers advertise willingness to exchange. Accepted trade agreements establish quantities, parties, timing, ownership transfer and delivery conditions. Support direct barter, recurring exchanges, deferred payment where allowed, investment for future output, salvage rights and voluntary assistance. Initial player assets and contract rewards provide bootstrap resources; scenarios must not rely on free coal or a circular impossible exchange.

Persistent agreements and standing freight instructions avoid negotiation per wagon. Ordinary trade, voluntary deliveries, storage, construction and investment remain available without public contracts.

## 9. Contracts

**Older ideas, not in the game since 2026-12-29.** Nothing asks for deliveries except the [city](#energy-storages-and-the-city).

A contract is an optional offered commitment to achieve an outcome in exchange for specified compensation or world changes. Contracts are not the economy and must not be required for ordinary economic activity. The economy must operate when contract generation is disabled.

Separate trade offers, accepted exchange agreements, contracts, transportation orders and train routes. A contract describes what is required; a transportation order specifies cargo movement; a route specifies vehicle movement. Multiple sources, orders, trains and partial deliveries can satisfy one contract. A route may carry cargo for several contracts and independent trades.

### Procurement responsibility

- Procurement: a city requests 80 t coal. The player chooses suppliers, acquires coal under their terms, pays in resources/services and delivers it. The city need not know or prescribe the source unless the objective explicitly requires it.
- Transportation: a customer has coal at one place and wants it at another. The contract allows the player to load it there. From then on it is the player's coal, like any other. The duty is to deliver the agreed amount to the agreed place, not those exact tonnes.
- Sponsored procurement: the issuer supplies some acquisition resources or equipment to the player as an advance. They become the player's and count against the reward.

These are configurable terms of the same contract model, not hardcoded scenario exceptions. A player with no coal may acquire it from a mine by barter, use salvage, combine suppliers or draw from their own warehouse. A mine may request food to increase production and offer coal in exchange. The player may do this even if no contract exists.

### Lost cargo and failed contracts

If the player loses cargo on the way, it is their loss. The contract stays as it was: the full amount must still arrive. The player can buy the missing part elsewhere, take it from their own warehouse or salvage it. If they do not deliver in time, the contract fails and they pay the penalty.

Example: a city asks the player to move 80 t of coal from its mine. Raiders take 30 t. The player delivers 50 t and still owes 30 t. They trade food for 30 t at another mine and fulfil the contract.

The penalty is agreed before acceptance and shown with the offer. *Proposed:* it is paid in goods, in trust with that actor or in lost access, because there is no money. Loading goods and keeping them must cost more than it brings, so the penalty for a transportation contract is worth at least the cargo that was handed over and not delivered. If the player cannot pay, the debt stays and that actor refuses new contracts until it is settled. A failure should hurt without ending the game.

### Contract definition and lifecycle

A contract has issuer, eligible parties, objectives, procurement terms, compensation, optional deadline, acceptance/expiry conditions, progress, failure/cancellation policy and completion effects. Objectives are composable: deliver a quantity, sustain a supply, transport equipment, construct/restore infrastructure, survey territory, achieve a production threshold or resolve a threat. Define whether all/any conditions are required and whether a condition must remain true for a duration.

Offered -> accepted -> active -> completed, failed or cancelled. Unaccepted offers may expire or be updated; accepted terms cannot silently change. Track cumulative eligible deliveries, not merely current destination stock (consumption must not erase completed delivery progress). Each unloaded amount counts for one contract only. *Proposed:* the player names the contract in the train's orders, otherwise the oldest open one that accepts the cargo gets it. The issuer pays from the stock it has when payment is due. Whatever it lacks remains an open debt that the player can see. Settlement and completion must be idempotent under replay. Partial compensation and deadlines are configurable. See the penalty rules above.

### Generation and rewards

System-generated contracts arise from actor needs, projected shortages, surplus, projects and available compensation. Before asking for more, an actor takes into account what accepted contracts should already bring. Authored contracts use the same lifecycle/objective/effect framework for unique discoveries and narratives.

Rewards may include physical resources, locomotive parts, vehicles, workshop access, favorable future trade, knowledge, maps, regional visibility, territorial permission or explicit world changes. Material rewards must have an identified source and physical destination with capacity; no magical global inventory. Authored scenario grants and [basic cards](#upgrades-and-cards) may explicitly create assets as accounted sources.

Example: a governor requests delivery of security equipment to an outpost. Delivery can restore its capability and cause raiders to retreat through normal threat behavior. An authored outcome may instead explicitly defeat/remove a designated threat or danger zone if the narrative warrants it. The governor grants access to a new region and reveals survey information. These are separate effects from the physical delivery.

## 10. Projects and capabilities

**Older ideas.** [Energy, storages and the city](#energy-storages-and-the-city) decides how places, goods and the city work now, and [the direction of the game](ECONOMY_PLAN.md) what comes next. Do not build from this section without asking the owner.

Construction, restoration, expansion and modernization require materials and simulation time. Projects specify location, owner, a construction stockpile, required capabilities, work capacity, stages and completion effects. Deliver materials to local stockpiles; consume them according to defined stages. Construction may pause for shortages. When a project is cancelled, unused materials stay in its stockpile and belong to the project's owner. Consumed materials are gone.

Rail construction can advance from reachable supply points using an aggregate local construction service; exact reach and transport rules remain open. No individual construction workers/trucks required initially. Storage upgrades are ordinary projects.

Capabilities arise from operational infrastructure, knowledge, installed equipment and access. Distinguish knowing how to perform an activity, having the capacity to perform it and having current supplies. Capabilities may be local or network-scoped and can be lost when supporting infrastructure fails.

### Upgrades and cards

**Older ideas, not in the game since 2026-12-29.** The [cards of today](#checkpoints-and-cards) come from checkpoints of the city and have other effects.

Approved by the project owner on 2026-12-25 as a first version to iterate on. On 2026-12-26 the owner made cards rarer. They then came only from contracts and cities. Numbers are starting values and have not been tested.

Supplies decide how well a place works. Cards decide what it can become, and they are the only source of improvements and new kinds of work. Upgrades have no maximum and there is no limit on how many an actor, the player or a scenario can have. The railway is the natural limit, because a stronger place needs more deliveries. The system should be rewarding first.

The player chooses one card from three each time one of these happens:

- The first delivery to an actor.
- A completed contract. Larger contracts give rarer cards.
- A completed city amenity.
- Half of the deposit of a dormant site has been salvaged. This always offers a blueprint.

The player may decline all three for some additional goods, and can keep any number of cards for later.

| Tier | Cards |
| --- | --- |
| Basic, common | A direct gift: 100 free tracks, a free wagon for a random resource, or an amount of a resource added at once to an actor |
| Advanced, uncommon | An improvement of one actor or of all trains |
| Rare | A blueprint or a new type of locomotive |

An **improvement** works at once and costs nothing. The player chooses the actor. The same improvement can be used again and again.

| Improvement | Effect of each one |
| --- | --- |
| Output | +30% of the original full output and of the original supplies used |
| Efficiency | Supplies last 25% longer. After n of them the actor uses 1 / (1 + 0.25 n) of the original amount |
| Storage | +50% of the original storage |
| Train speed | +15% of the original speed for all trains |
| Train length | One more wagon for all trains |

Higher speed lengthens braking and more wagons need longer passing loops, so both ask for changes to the track.

A **blueprint** adds a new kind of work to an actor and never replaces what it does already. The player chooses a suitable actor that meets the requirement and delivers about 80 t of steel and 40 t of timber. The work starts once they have arrived. An actor can have any number of blueprints, including the same one twice. Tonnes per game day at full output:

| Blueprint | Goes on | Requires | Uses | Gives |
| --- | --- | --- | --- | --- |
| Railworks | Steelworks | Condition 80% | 6 steel, 2 timber | 8 track parts |
| Deep mine | Coal mine | Condition 80% | 5 food, 1 tools | 25 coal |
| Greenhouses | Farm | Condition 70% | 5 coal, 1 tools | 45 food |
| Charcoal kiln | Sawmill | None | 1 food | 6 coal |
| Titan forge | Emptied Titan wreck | 80 workers | 15 scrap, 8 coal, 4 food | 15 steel |
| Power plant | City | 400 people | 10 coal | 20 power for actors within 3 km |
| Recycling yard | City | 400 people | 1 tools | 5 scrap |
| Tool factory | City | Workshop | 3 steel, 3 timber | 6 tools |
| Ichor pump | Titan wreck | None | 0.25 tools | 2 ichor |

An **industry card** lets the player build [one industry](#industries-built-by-the-player) of the kind on the card. Every new industry needs one, including basic ones. The tiers of these cards are not decided.

A **prospecting card** is dragged from the hand and dropped on a place on the map. It marks any new deposits it finds around that place. Its tier, the size of the area, how many deposits it can find and whether it can find nothing are not decided.

Waiting for the card one is looking for is part of the idea of random rewards. The draw never helps a player who lacks a certain card, for example by offering a mine more often once a deposit is known.

Rules of the draw:

- The draw is partly random. Every card can appear in every scenario, but the seed makes some more common than others, so scenarios play differently.
- All cards are played in one way: the player drags a card from the place that stores them and drops it on its target. There are no exceptions.
- The draw is saved, so reloading does not change it.
- Cards do not carry over to other scenarios.

Repairs, amenities and ordinary locomotives stay available through barter, so contracts remain optional.

The chance of each tier, for every single card on offer:

| Reason for the draw | Basic | Advanced | Rare |
| --- | ---: | ---: | ---: |
| First delivery to an actor, small contract | 70% | 25% | 5% |
| City amenity, medium contract | 50% | 38% | 12% |
| Large contract | 20% | 50% | 30% |

Not decided: the length of one free track, the size of a resource gift, what makes a contract small, medium or large, and the other two cards offered at a dormant site.

| Locomotive | Speed | Wagons | Character |
| --- | ---: | ---: | --- |
| Old shunter, at the start | 36 km/h | 5 | Short and simple |
| Heavy hauler | 27 km/h | 10 | Few trains, but needs long passing loops |
| Express | 72 km/h | 4 | Frees the track quickly |
| Relic engine | 54 km/h | 8 | Rare find |

A wagon carries 20 t. A rough calculation of one connected region suggested that transport cards help while trains are short and output cards help once there are enough. It also showed that demand for steel and timber stops when cities have their amenities, so track and blueprints cost materials. The calculation left out track, traffic and workers.

## 11. Events and decisions

A shared event framework supports systemic, narrative and physical occurrences. Authored definitions specify eligibility, context, evaluation interval or trigger, state-dependent probability, severity, cooldown, choices, effects and follow-ups. Scheduled random events use simulation time and reproducible random streams; physical encounters may be triggered by spatial conditions instead.

Example: refugees arrive at a city suffering labor shortages. The responsible actor can accept, assist or refuse them; effects change actual population, food, housing and relationships. Player choices apply only where the player has authority or a meaningful investment decision; other actors resolve events autonomously. Events must persist through saves and have defined behavior if unanswered, including pause/deadline policy (open). Avoid popup spam and arbitrary disasters. Events and contracts may create one another but remain separate systems.

## 12. Threats, damage and defense

Roaming raider bands and other threat sources are persistent map actors with position, mobility, awareness, strength, objectives and behavior. Encounters become eligible through proximity and other configured conditions, not arbitrary spawning beside trains. Threats can move, retreat, be defeated or change regional risk. Floods, landslides and accidents can use the same event/effect framework where appropriate.

Train condition is generic: wear and discrete damage can affect locomotive performance, wagon capacity, cargo, availability or immobilization. Damage, repair and recovery use the economy; parts and suitable facilities are required. Damage cannot release occupied track or silently delete cargo. Cargo loss is an explicit inventory transaction. Keep train movement analytical and retain occupancy until physical clearance.

Defense options include armor, security wagons, escorts, safer routes, local security facilities and negotiated passage. Protection costs resources, capacity, weight or time. Resolve encounters abstractly using configured capabilities and seeded outcomes; no tactical combat or individual soldiers initially. Detailed damage, detection, combat resolution and recovery rules remain open.

## 13. Player experience and progression

**Older ideas.** Where this section speaks of contracts, barter, trade or cards, it is not in the game since 2026-12-29. [Energy, storages and the city](#energy-storages-and-the-city) decides how the game works now, and [the direction of the game](ECONOMY_PLAN.md) what comes next.

The map is the main interface. Regional views show actors, trade, shortages, threats and opportunities; local views show stockpiles, facilities, freight and visible reconstruction; entity inspection explains rates, bottlenecks, accepted cargo, contract terms and available actions. Show why a train waits, a factory stops or a contract cannot progress. Avoid requiring a spreadsheet to understand the world.

A player may follow contracts or independently identify opportunities, trade, construct, distribute resources and observe consequences. Both are valid. Progress naturally moves from salvage to sustainable production, regional integration and advanced reconstruction, with different regions at different stages. Campaign milestones may include first connection, restored services, new territory, second settlement, sustainable manufacturing and a major infrastructure restoration. They are illustrative, not mandatory gates. Late-game constraints arise from finite production, storage, transport capacity and competing investments rather than artificial scaling.

## 14. Implementation boundaries and approach

**Older ideas.** Where this section speaks of contracts, barter, trade or cards, it is not in the game since 2026-12-29. [Energy, storages and the city](#energy-storages-and-the-city) decides how the game works now, and [the direction of the game](ECONOMY_PLAN.md) what comes next.

The selected approach is a shared autonomous simulation with optional contracts layered over it. A mission-only economy would undermine sandbox freedom; a global inventory/currency would undermine physical logistics; separate bespoke production systems would increase solo-development cost. Use composable data-driven processes and actor policies, without committing to a particular class hierarchy or ECS.

Keep the existing deterministic C# headless engine, CLI-first workflow, immutable views, command validation, integer simulation time, sparse world and analytical rail movement. Do not introduce rendering dependencies or camera-driven simulation. Player and AI actions use the same validation. Persist actor state, inventories and their owners, passengers, process remainders, agreements, contract progress, projects, events, random streams, threats and access rights. Define stable ordering and atomic transfers. No hardcoded demo coordinates, production rates, storage capacities or scenario restrictions in generic engine rules.

The existing roadmap remains an engineering sequence, not evidence that these gameplay systems exist. Before implementation, update affected architecture/roadmap details explicitly.

## 15. Incremental validation scope

**Older ideas.** Where this section speaks of contracts, barter, trade or cards, it is not in the game since 2026-12-29. [Energy, storages and the city](#energy-storages-and-the-city) decides how the game works now, and [the direction of the game](ECONOMY_PLAN.md) what comes next.

1. Generic actors and finite inventories: freight yards, loading and unloading, ownership by place, permission to unload, capacity, conservation.
2. Unified processes: baseline/enhanced mine, food depletion, steel transformation, finite salvage and local energy; people and animals as passengers.
3. Barter and transport: player yard, multiple suppliers, lost cargo, partial loading/unloading.
4. Contracts: procurement and transportation, partial delivery, replacement of lost cargo, failure and penalty, physical reward, access reward; run identical economy with contracts disabled.
5. Autonomous settlement needs, projects and gradual decline/recovery.
6. Discovery, authored objectives, event choices and persistent consequences.
7. Mobile threats, abstract encounters, damage, repair and defense.
8. Optional competitor AI only after core gameplay is proven.

Each gameplay increment must expose configurable CLI commands and read-only queries before Godot integration. Test invalid inputs, alternate scenarios, nonzero-tick save/load, split advances, deterministic replay and headless execution. Required cases include full output storage, exhausted food, several takers for the last tonne, conservation of people, multiple-source 80 t procurement, refused unloading, no access to goods after delivery, a transportation contract completed with replacement cargo, a failed contract with its penalty, reward exactly once, no-contract play, unseen actor evolution, and damage without premature block release. Use the repository verification commands when implementing code.

## 16. Open decisions and scope limits

**Older ideas.** Where this section speaks of contracts, barter, trade or cards, it is not in the game since 2026-12-29. [Energy, storages and the city](#energy-storages-and-the-city) decides how the game works now, and [the direction of the game](ECONOMY_PLAN.md) what comes next.

Confirmed direction: grimdark reconstruction; autonomous scenario-independent world; hybrid railway ownership/municipal investment; barter without universal currency; actors that live at a base level without supplies; deposits that run out; industries built by the player with a card; basic, advanced and complex chains with fluids; dormant salvage sites; upgrades without limits and only through cards; procedural world plus authored discoveries; material/time construction; sandbox milestones; optional contracts; unified operational supply; ownership decided by place; no reserved goods; lost cargo is the player's loss and does not reduce the contract; penalties for failed contracts; people and animals as passengers; people as a city resource; capped upgradeable stockpiles; basic starting resources; events and roaming threats with damage/defense.

Proposed details to validate: everything marked *proposed* above, actor-specific barter utility, storage compatibility, construction service reach, exact contract cancellation/reward settlement, energy allocation, production response curves, offscreen simulation optimization, event pause policy, threat resolution and difficulty tuning. All example names, quantities and milestones are illustrative. Competing railway AI, individual citizens, commuting and passengers who choose their own route, tactical combat and advanced politics are deferred or excluded from initial scope.

This is a design document only. No gameplay implementation or performance claims are made.
