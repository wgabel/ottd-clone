# Agent guide for the transport simulation

Build an original transport management game inspired by OpenTTD. Start with a data-oriented, headless simulation that can handle large maps. Make the cost of advancing time depend primarily on what changes in the world. The same saved world, seed and command stream must produce identical outcomes in a terminal, a 2D map, a comic book 3D view and a run with no display.

**Start with [the direction of the game](docs/ECONOMY_PLAN.md).** It says what the owner wants, what is built, what comes next, what is open and what was rejected. [The game design](docs/GAME_DESIGN.md) holds the approved rules and [the roadmap](docs/ROADMAP.md) what each sprint did.

This document describes the intended architecture. The commands, project layout and performance targets below are proposals. Check the repository for actual implementations before claiming that anything works. Keep this guide current as decisions are tested.

## Tests need approval

The owner removed all automated tests on 2026-12-26 and decided the following.

- Ask the owner before running tests of any kind. Say what you want to test, why and how long it takes. Building the code is not a test.
- Ask the owner before saving a test in the repository for later runs.
- Trying a feature in [its lab](#a-lab-before-the-game) is approved.
- Without approval, do not test anything else. Say plainly in your report and in the pull request what is untested.

This rule goes before every other place in this repository that asks for tests, checks, verification or test scripts, the imported skills included. Those places describe what could be tested once the owner approves it.

## Every map is random

The map of the final game is random. Never expect a hill, lake, rock, crater or place at exact coordinates, in the game, demos, examples or approved tests. Search the generated world for a place with the needed properties, or create the land explicitly. The owner had the demos and examples from before this decision removed on 2026-12-26. The ones left in `examples/` make flat, empty land first.

## Keep demos out of engine rules

Demo maps, demo coordinates and camera windows belong to the scenario or client that uses them. Never use them as global construction, routing or simulation restrictions. A fresh builder must work without Pine Crossing. Keep presets explicit.

Give each restriction an owner and a reason. Derive geometric and operational limits from the active scenario and train data. Document representation limits separately. Keep the CLI, Godot feedback and validation on the same rules. Persist rules needed for deterministic continuation. Test at least one alternate configuration and both sides of any derived threshold. Include construction beyond the demo view when changing world queries.

## Rules for every change

Consult [the skill index and build commands](docs/AGENT_SKILLS.md) and read the relevant local guides before substantive work. On Linux, `tools/setup-linux.sh` installs missing tools. Follow the project contracts below and [the coding standards](docs/CODING_STANDARDS.md). Report what is untested.

- Keep the simulation lightweight. Trains carry cargo. People are [a number of the city](docs/GAME_DESIGN.md#energy-storages-and-the-city), and no train carries them. Do not simulate individual citizens, commuting or passengers who choose their own route. People drawn as decoration remain client-only.
- The place decides who owns goods. On a train or in a storage they are the player's. Unloaded at a place they belong to it and the player cannot take them back. A place takes only goods that it needs.
- Never reserve goods and never track customer-owned cargo on a train. Lost cargo is the player's loss.
- There is no money. [Energy](docs/GAME_DESIGN.md#energy-storages-and-the-city), which is the fuel in the storages, pays for everything.
- Keep authoritative simulation code independent of graphics engines, scene objects, cameras, audio, input devices and wall-clock frame times. Headless runs must work without graphics initialization.
- Use commands for mutations and read-only views for consumers. Route player, CLI and AI actions through the same validation and scheduling code.
- Use integer simulation ticks at 20 per second (`GameTime.TicksPerSecond`). This is the only game clock. Never add a second one or a formula that moves trains outside it. Define units, rounding and tie-breaking explicitly. Seed randomness reproducibly. Reading state or changing the camera must never change outcomes.
- Use no train physics. Represent movement along tracks analytically. Resolve conflicts through track occupancy and reservations. Keep wagons out of the movement update loop.
- Prefer scheduling work at decision points and batching operations on relevant data. Avoid polling every vehicle or copying the entire world each frame.
- Preserve correctness under fast-forward, save/load, infrastructure edits and different worker counts. Include a reproducible scenario when fixing a simulation bug.
- Measure performance claims. Record workload, hardware, runtime, configuration and before/after results. Distinguish estimates from observations.

## Approval before implementation

Never start coding a new system or gameplay feature until the project owner has approved a description of how it will work.

1. Describe the feature to the owner first, in the language they are using. Assume they do not remember the code or earlier discussions. Give the context: what the game does today, what problem the feature solves, and how it fits [the game design](docs/GAME_DESIGN.md).
2. Explain the behavior from the player's point of view with a concrete example. Cover the rules, edge cases, what is out of scope and any open decisions, each with a recommendation.
3. Stop and wait for explicit approval. A question, a comment or a partial answer is not approval. Revise the description and ask again. Reading code to prepare the description is fine.
4. Build [a lab](#a-lab-before-the-game) of the approved description, show it to the owner and wait for their decision about the game. Skip this step only if the owner agreed that no lab is needed.
5. Implement only what was approved. If the behavior has to change during the work, stop, explain why and get approval for the change.

Never invent rules. If something has not been decided, ask the owner. Mark your own ideas as proposals and do not write them into the documents as decisions. Do not reintroduce ideas the owner has rejected.

Describe every system on a [system card](docs/GAME_DESIGN.md#system-cards). Use few uniform rules without exceptions, and do not add rules that protect the player from bad luck.

Design with the implementation in mind. Keep each system simple, clearly defined and consistent with good programming practice. Tell the owner when a system is too complicated, needs odd exceptions or contradicts its own idea.

This applies to every agent and to changes of existing gameplay behavior. Fixes that restore already approved behavior do not need a new description.

## A lab before the game

Decided by the owner on 2026-12-31. Every new feature is tried in a lab before it goes into the game. So is every change of how the game looks, such as the map. A lab is a small, separate program that shows one feature and nothing else. Fixes that restore approved behavior need none.

Some other changes and features may not need a lab either. If you think so, tell the owner first, with the reason, and wait for their answer before you write any code. Say it in the description of the feature if there is one. Never skip a lab silently.

1. Write down the question that the lab answers and what would make the idea fail.
2. Build the smallest thing that answers it. Take the simplest tools that give an honest answer, and save tokens only where that does not weaken it:

   | Question | Lab |
   | --- | --- |
   | Rules, numbers, balance, controls, interface or a first idea of a look | One web page that opens from disk, without a build step or server |
   | Rules that depend on the real engine | A short CLI script on flat, empty land, or a small console program that uses the engine |
   | A look that depends on our own shaders, meshes or land | A small Godot scene that uses the real code and shows only the part in question |

3. Try the lab yourself. For a look, study its pictures. Then give the owner the lab or pictures of it, and say what you saw and what it cannot show. A web page never proves how something looks or how fast it runs in Godot.
4. Wait for the owner's decision. Approval of the description covers the lab, not the game. If the lab changes the idea, update the description.
5. Then build the feature in the game under all the usual rules, [CLI parity](#mandatory-cli-parity) included.

Keep each lab in `docs/labs/<name>/` with a short README: the question, how to open it, its limits, and the result with the owner's decision. The game never depends on a lab. Code moves into the game only if it meets the rules there.

Building and trying a lab needs no separate approval as a test. Automated tests and tests of the game still [do](#tests-need-approval).

## Finish with a pull request

Whenever you change something on a branch, finish the work by pushing it and opening a pull request to `main` that is ready for review. If one is already open for the branch, update it. State what changed, how it was checked and what is not finished. Include the table from the [review of responsibilities](docs/CODING_STANDARDS.md#review-of-responsibilities) if classes changed their jobs. The owner decides when to merge.

## Mandatory CLI parity

Every gameplay feature must work through the headless engine and the CLI before integrating it into Godot. This applies to actions, parameters, validation, time progression and observable gameplay state. Camera controls, input bindings and decorative rendering are client-specific.

1. Implement rules in the engine, without Godot. Use the same mutations and read-only state for CLI and desktop clients.
2. Expose a command or query that accepts player-selected inputs. A hard-coded demo alone does not establish parity. Keep help, README and the runnable example current.
3. Saves store current state, never a command history. Add new gameplay state to the saved records. Raise Session.SaveVersion on any format change. Compatibility with old saves is not required during early development. Reject them with a clear message.
4. Report any gaps and what is untested in the PR.

## First milestone

The first milestone was the original plan. Trains, signals, cargo and a growing city exist, so [the next steps](docs/ECONOMY_PLAN.md#steps) decide what to build. Comparing an event-driven engine with today's fixed ticks is still open. The rest of this section is kept for that work.

Keep the CLI simulation laboratory independent of the optional [Godot preview](README.md). Start with a small seeded rail network, two stations, a shared block, a passing loop and competing trains. Include cargo production, loading and delivery. Show the same run in text and headless modes.

1. Implement a simple fixed-tick bulk reference model with explicit traffic rules.
2. Run an event-driven version and a hybrid version against identical inputs. Reuse shared rules and fixtures.
3. Compare canonical state at common ticks, including intermediate occupancy, deliveries and inventories. Resolve disagreements before comparing speed.
4. Scale to long routes, dense junctions and large sparse worlds. Run a century headlessly as a long-run test. Keep short deterministic cases suitable for regular test runs.
5. Choose the production strategy from results. The leading candidate is event-driven travel plus batch processing for dense interactions and analytical position sampling.

Use the [current CLI](README.md#play-from-the-terminal) for sessions. The following large-scale benchmark commands are future proposals.

```sh
transport generate --extent-km 100 --seed 12345
transport spawn --trains 100000
transport simulate --years 10 --headless
transport benchmark --scenario dense-junctions
transport render --mode ascii
```

## Boundaries and code organization

Use C# and .NET for the standalone simulation. Use Godot 4 .NET with Forward+ for the desktop graphical client. Target Windows first. Browser support is out of scope. ECS is optional. Choose storage by access pattern.

Proposed responsibilities under src/ (logical modules can share a project initially):

| Module | Responsibility |
| --- | --- |
| Transport.Core | IDs, ticks, units, deterministic arithmetic and random streams |
| Transport.Contracts | Commands, query types, snapshots, deltas and movement descriptions |
| Transport.World | Authoritative world records, terrain queries, sparse edits and gameplay spatial indexes |
| Transport.Geometry | Pure world-space path math, distance sampling, projection onto a path and bounds |
| Transport.Networks | Topology, geometry references, blocks, signals and reservations |
| Transport.Pathfinding | Routing, route sharing and invalidation |
| Transport.Simulation | Clock, scheduler, vehicle state, jobs and commit order |
| Transport.Economy | Production, inventories, energy and the city |
| Transport.Persistence | Versioned saves of current state and loading |
| Transport.CLI | Generation, scripted commands, headless runs and diagnostics |
| Transport.Presentation | Optional client-side derivation of scenery, drawing primitives and visual caches |
| Transport.Renderer.Text | Standalone text view with no Godot dependency |
| Transport.Client.Godot | Desktop host, 2D map, Forward+ 3D view, UI, input and GPU resources |

Use benchmarks/ for Transport.Benchmarks, Transport.StressTests and Transport.Scenarios. BenchmarkDotNet is a candidate for microbenchmarks. Use complete seeded runs for end-to-end comparisons.

### Dependency and ownership rules

Keep the following boundaries even when modules share an assembly.

| Owner | Owns | Must work without |
| --- | --- | --- |
| World and network data | Stable IDs, alignments, terrain facts, topology and construction properties | A running clock, loaded view or graphics engine |
| Simulation | Command validation, committed edits, time, occupancy, inventories and the city | Presentation, renderer callbacks and visual assets |
| Presentation and renderers | Camera, selection, interpolation, decorative instances, meshes and level of detail | Access to mutable world or simulation storage |

- Core modules and persistence must have no direct or transitive dependency on presentation or renderers. Only the host wires clients to the command and snapshot interfaces. A headless host can omit every client, including text.
- Clients consume versioned immutable records through Transport.Contracts. Publish immutable values or read-only memory with guaranteed lifetime. Never expose a mutable array behind a read-only property. Stable IDs and revisions link snapshots to geometry.
- Translate input into commands with world coordinates or stable IDs. The simulation validates against the committed world even if a preview looked valid. Screen coordinates, mesh hits and visible chunks cannot determine construction legality, cost, routes or clearance.
- Keep panning, zooming and selection local. A slow, absent or disconnected client must not delay simulation commits. Discard outdated visual work and request a fresh baseline after a revision gap. Presentation never consumes simulation randomness or schedules events.
- Pure geometry functions can operate on both authoritative data and immutable copies. Clients own screen projection and tessellation. The simulation owns movement distance, time and occupancy. Never infer them from drawn positions, visible wagons or mesh length.

## Time, events and parallel work

Maintain a command buffer ordered by simulation tick and stable sequence. At each relevant tick:

1. Validate and apply due commands in a documented order. Invalidate affected plans.
2. Collect due events, reject stale records and group compatible operations.
3. Compute independent route queries, movement proposals, production and trade calculations from a consistent view. Partition jobs by data ownership.
4. Resolve conflicts such as simultaneous requests for one block using stable ordering. Trains are processed in order of their number. Commit changes deterministically.
5. Schedule follow-up work and publish changed records. Define same-tick phases so a release can wake a waiting train without an infinite rescheduling loop.

Start with a single-threaded implementation. Parallelize measured bottlenecks. Worker completion order, dictionary iteration and thread counts must never decide who gets a track. Keep a reproducible single-worker mode.

A compact event can hold a long due tick, entity handle including generation, plan revision, event kind and stable sequence. Increment the revision on reroute, cancellation or order changes. Discard obsolete events safely even if IDs are reused. Monitor stale entries and queue growth. Compare a priority queue with a hierarchical timing wheel under both sparse and bursty loads.

Skip empty intervals during fast-forward only up to the earliest pending command, event, periodic deadline or requested stop tick. Save enough state to restore ordering, pending work, reservations, randomness and partial production exactly. Test replay from a mid-journey save. These contracts also support future network clients.

## Rail movement without physics

The [approved traffic rules](docs/GAME_DESIGN.md#4-railway-traffic) define trains, depots, blocks, signals and choosing a way at junctions. They take precedence over this section and the scheduling notes above. Trains know nothing about each other and never reverse. Do not add waiting priorities, train limits, detection of blocked trains or protection against collisions caused by the track layout.

Store a straight 100 km alignment as one geometric record with two endpoints, exactly as for 10 m. Geometry storage scales with shape complexity. Signals, stations, speed limits, electrification, switches and reservations reference positions or intervals on stable geometry IDs. Split logical edges where traffic decisions require it. A branch adds its own geometry without duplicating the through line.

Prefer lines, then circular arcs, then cubic Béziers where extra flexibility is useful. Use the authoritative path for movement, gameplay clearance, construction and costs. Publish its immutable description for clients. Sample by distance. Use analytic distance mapping for lines and arcs and a bounded-error distance-to-parameter mapping for Béziers. Keep the vertical profile separate. Define conversion between horizontal chainage and actual distance travelled on grades. The current forest prototype uses integer metres. Changes to precision require explicit units and save compatibility tests.

Render only requested intervals at the appropriate detail level. Anchor repeated details to absolute distance. Spatial indexes may use many derived interval references per path. Never serialize render subdivisions as track geometry. Preserve IDs or remap every dependent reference when coalescing compatible extensions.

Keep the routing graph, block graph, geometric paths and spatial index independent. Compress uninterrupted runs into graph edges regardless of distance. Construction snapping is optional. Preserve internal speed changes, stopping points and block boundaries as explicit metadata or splits. Store distance, allowed directions, speed limits, connections, geometry references and links to occupied or reserved sections.

For each train, plan up to the next decision or constraint. Examples include a station, speed change, junction, end of movement authority or signal. A movement record needs a path version, start and end ticks, start and end distance along that path and plan revision. For constant speed, sample the following function:

```text
elapsed = clamp(tick - startTick, 0, endTick - startTick)
distance = startDistance + roundDefined((endDistance - startDistance) * elapsed / (endTick - startTick))
```

Use a wide intermediate, define the rounding rule and handle zero-duration transitions explicitly. Snap to the exact endpoint on arrival. Use piecewise time-distance functions for optional speed ramps. No rigid bodies, wheel forces, coupler solver or per-frame collision checks. Both simulation queries and renderers can evaluate positions without mutating state.

- Reserve compatible track before entry. Schedule front arrivals and rear clearances separately. A red signal puts the train on a wait list. Wake it when relevant authority changes.
- Represent a consist as one moving unit with total length, capacities, cargo and cumulative wagon offsets. A wagon 24 m behind the locomotive samples the actual traversed path 24 m back. Retain enough path history across switches, curves, bridges, slopes and tunnels until the last wagon clears.
- Keep occupancy until the rear physically clears each section, even when the head stops or changes speed. Replan clearance events as needed. Never release an occupied block just because a plan was cancelled.
- On construction or demolition, protect occupied track, rebuild affected graph regions and invalidate dependent routes and plans. Preserve geometry still needed by existing traversals. Recompute from the position at the edit tick.

For 100,000 trains, scanning at 60 Hz means 6,000,000 visits per second, or 1,000,000 at 10 Hz. One scheduled decision per train every 5 or 30 seconds averages 20,000 or about 3,333 decisions per second respectively. These counts exclude auxiliary events and unequal work per event. They are illustrative, not speedups.

## Bulk operations and routing

Store hot fields contiguously. Consider separate arrays for path IDs, speeds, distances, arrival ticks, cargo amounts, station IDs and states. Keep stable handles separate from dense storage indices. Update mappings after swaps. Separate cold configuration from frequently read fields. Avoid object graphs, virtual per-vehicle updates and steady-state heap allocations in hot loops.

| State | Work trigger |
| --- | --- |
| Travelling or changing speed | Segment boundary or invalidated plan |
| Waiting at signal | Relevant reservation or occupancy change |
| Loading or unloading | Completion or change in available cargo or capacity |
| In depot | Explicit order or scheduled departure |
| Broken down | Recovery deadline |
| Awaiting route | Batch of pending route queries |

Maintain active lists or queues so processing 500 requests does not scan 100,000 vehicles. Batch homogeneous operations such as maintenance, cargo transfers and route requests. Use SIMD only after profiling a suitable contiguous loop. Consider fixed-point units for reproducibility. Defer GPU simulation and custom allocators until measurements justify complexity.

Share immutable route plans between compatible vehicles, including hundreds on one service. Keep progress, orders, timing and reservations individual. Include direction, vehicle restrictions and relevant topology versions in cache validity. Separate temporary signal waits from permanent connectivity changes. Benchmark hierarchical searches for long trips and reverse shortest-path trees for common destinations. Compare cached results with fresh searches after local edits.

## Sparse procedural world

Keep three kinds of authoritative data. Save the facts needed for gameplay and reconstruction of edits. If appearance must persist, store the scenery seed, generator version and decorative edits in a separate optional section. Exclude that section from simulation state comparisons. A headless save round trip must preserve it without generating scenery.

1. World definition including seed, generator version and any environment parameters. Preserve older generator implementations or explicitly migrate saves. Reject unknown versions.
2. Persistent changes including built infrastructure, gameplay feature changes, ownership and local elevation edits.
3. Active simulation state including transport, the city, places, inventories and pending events.

Use integer world coordinates with explicit units. A sampling grid is a generation detail. No authoritative tile array, per-tile simulation or allocation proportional to empty area. Terrain providers can supply flat, procedural or imported heights, or empty space for headless tests. Store local terrain edits sparsely and consolidate dense edit histories into patches if profiling warrants it. Construction rules must query authoritative height and clearance independently of graphics.

### Islands and presentation chunks

An island is a logical feature described by a point or several influence points, extent, seed and parameters. Generate irregular edges deterministically. Forests are static decoration with zero scheduled work. A productive lumber industry is a separate entity. Never split a forest, change its seed or save individual trees when building tracks. A district can similarly combine aggregate demand with generated houses and explicit exceptions for gameplay buildings.

Presentation chunks are disposable spatial windows. Gameplay queries cover arbitrary world bounds regardless of chunk residency. One island can cross many chunks. Generate only the requested portion. Query conservative bounds first, then test precise geometry. For large edit sets compare sparse spatial hashes for local objects with an R-tree or BVH for large regions. Keep routing independent. Rebuild indexes from authoritative records.

Derive candidates from the world seed, feature identity, global sampling coordinates and independent random channels. Never advance a shared random stream per chunk. Use half-open bounds and a halo for features crossing boundaries. Chunk size, request order, worker count and cache eviction must preserve placement and visual variants.

### Layer interactions

Clients derive scenery from world snapshots. Gameplay terrain height and water boundaries must be queryable before any visual generation. Derive decorative exclusion masks from building and infrastructure descriptions. Keep gameplay clearance checks independent of those masks. Filter vegetation during chunk generation, never on a simulation tick or per frame. Respect vertical clearance for bridges, retain trees above tunnels and clear portals and embankments explicitly. Apply all overlapping exclusions. Removing the last exclusion restores exactly the original candidates. Generate sleepers, poles and ballast from path geometry with stable spacing along the path.

Invalidate only windows touching the old or new footprint, including clearance margins. Discard stale asynchronous results after edits. Keep meshes, masks, trees and GPU buffers out of saves. Start with CPU generation, then benchmark instancing, LOD and optional GPU masks. Deleting all visual caches must leave the simulation unchanged.

### Maps of the land

[New land](docs/land/README.md) is work in progress that changes this section: lakes, vegetation, textures and gentle ground from causes instead of noise. Read its status before you touch any of them.

Approved by the owner on 2026-12-25. `WorldMaps.cs` in Transport.World lists the maps and `Planting.cs` in Transport.Presentation the rules that read them.

- A map answers one question about any place with a share of the land from 0 to 1. It is a formula of the seed and the place and nothing is stored. It uses only basic arithmetic on doubles, so that the simulation can rely on it later.
- A main map has large regions. A sublayer has smaller shapes, belongs to one main map and is read only together with it. There are never more than two levels.
- A region is a very large map that a few other maps lean on, so that parts of the world differ from each other. Iron leans on `ranges`, which comes from `Ranges.cs` and is no noise of its own. Rules never read a region themselves. The owner approved this on 2026-12-26.
- Random numbers come from the name of the map. Adding a map never changes another one. Renaming a map or changing its size reshapes every world.
- A map may read only maps listed before it. The order is height, lowland, riches, ruin and then details. A region comes before the maps that lean on it.
- Everything decorative goes through the rules. Never place anything with its own private noise.
- Coal, iron, oil and fertile land are maps too. `Riches.cs` in Transport.World turns them into how much the ground holds, and [the rules for them](docs/GAME_DESIGN.md#why-a-place-is-where-it-is) are approved. `Siting.cs` in Transport.Simulation scores land for each kind of place from one table. Nothing is saved. The ground does not show them yet: the owner rejected the first paint on 2026-12-28 as too strong.
- The map `country` says which [country](docs/VISUAL_STYLE.md#textured-land) open land belongs to. Only the picture reads it.
- `Growth.cs` in Transport.World says how wet a place is and how much grows there. Both follow from the land by [approved rules](docs/GAME_DESIGN.md#vegetation), so they are no noise and not in `WorldMaps.cs`. Ask it through `Planting.Look`, which adds the uneven borders. There is no map of moisture any more.
- How wet the land is, ruin and impacts are visual, with one approved exception: they help to decide [where actors are placed](docs/GAME_DESIGN.md#why-a-place-is-where-it-is) when a world is created. Ruin also decides how worn [old roads](docs/GAME_DESIGN.md#old-roads) are, which only the picture reads. Any other effect on the game needs the owner's approval.
- Hills and mountains are layers of height. `Relief.cs` in Transport.World turns them into land, and [the rules for them](docs/GAME_DESIGN.md#hills-and-mountains) are approved. The natural land is a formula of the seed and is never saved, except for the few places where it was [made level](docs/GAME_DESIGN.md#a-spot-in-every-cell) when the world was created. `Groundwork.cs` holds those, and `Relief.Worked` adds them. Only the heights of track are, and the corners that the player moved. `Ranges.cs` makes the mountains, their foothills and the [gentle hills](docs/GAME_DESIGN.md#gentle-hills) of the plain, with the numbers the owner chose in the mountain workshop, a development tool. Ask its map `ranges` or `RangeShapes.Rise` where mountains are, never another map. `Massifs.cs` and `MountainKinds.cs` make the older kinds, which only the workshop has. Green land can be built on and rock cannot. Rules always read the land of `Relief`, never the cuttings and banks that clients draw. `Railway.Land` is the land as the player [shaped it](docs/GAME_DESIGN.md#shaping-land) and `Railway.Natural` the land before that. Limits of depth and the plan of places follow the natural land. A `Relief` never changes. Shaping makes a new one.
- `RailScenario.LandHeight` stretches all land except craters, 200% by default. Only `Relief` applies it. The shapes behind it, such as `RangeShapes.Rise`, give heights at 100%, and everything that `Relief` returns is stretched.
- The plain itself rises from the lakes by [approved rules](docs/GAME_DESIGN.md#gentle-ground). `Relief.Plain` gives its height. Rules about how high a hill or mountain is must subtract it, as `Relief.Above` does. Only lakes and their shores lie at 0 m.
- Ranges come only from layered noise, by a decision of the owner, never from simulated erosion. Large shapes are laid every 32 m, and the ravines on their slopes are cut at every corner.
- [Ravines](docs/GAME_DESIGN.md#ravines) are cut into the plain by `PlainRavines.cs` in Transport.World. They never change a mountain. Only the amounts of hills and ravines are saved. `CliffLand.cs` in Transport.Presentation draws their walls steeper than the land of the rules and says where the [rocks](docs/superpowers/plans/2026-12-29-stitched-cliffs.md) stand, and Cliffs.cs in the Godot client loads and paints them. Rules never read either.
- Craters are layers of height too. `Craters.cs` in Transport.World makes them with the numbers the owner chose in the crater workshop, and [the rules for them](docs/GAME_DESIGN.md#craters) are approved. They are real land and are cut into the plain, as ravines are. Mountains, ravines and lakes take precedence, see `Free` in `Relief.cs`. Only the amount is saved.
- Chasms and the ravines of craters exist only in the tear workshop. `TornRanges.cs` in Transport.World makes long mountain ranges with tears and `CraterRavines.cs` the ravines of large craters. [Their rules](docs/GAME_DESIGN.md#chasms-and-ravines) say what is approved. Games leave `CraterRecipe.Ravines` empty.
- Lakes fill the lowest places of `Lowland.cs`, a map that is measured once for each seed. `Water.cs` in Transport.World says where, and [the rules for lakes and swamps](docs/GAME_DESIGN.md#lakes-and-swamps) are approved. The water lies at 0 m, and so does the land at its shore, so clients paint it on the ground. Only the amount is saved. Swamps and sand never affect the game. `Planting.Sand` and `ground.gdshader` must add the shore to sand in the same way.
- Places have ground of their own. `PlaceGround.cs` in Transport.World works out its shape from the seed, the land and the map `footing`, and [the rules for it](docs/GAME_DESIGN.md#ground-of-a-place) are approved. It decides which place a freight yard serves. Clients paint it from the same numbers and nothing is saved.
- Buildable land is a map made from the finished land and not from noise, so it is not in `WorldMaps.cs`. `Relief.Buildable` gives it, and [the rules for it](docs/GAME_DESIGN.md#buildable-land) are approved. It is 0 exactly where `Usable` is false. No rule of the game reads it yet.
- Raised dunes would be a layer of height too. Rivers are a special case and will be traced downhill once and kept as lines. Each needs its own approved description, because they affect building.

### Working forest prototype

Run these commands from the repository root with .NET 11. The remaining milestone commands above describe future work.

```sh
dotnet run --project src/Transport.CLI -- 12345
dotnet run --project src/Transport.CLI -- --script examples/passing-loop.rail
dotnet run --project src/Transport.CLI -- --script examples/turning-loop.rail
dotnet run --project src/Transport.CLI -- --script examples/two-trains.rail
dotnet run --project src/Transport.CLI -- --script examples/curves.rail
dotnet run --project src/Transport.CLI -- --script examples/double-track.rail
dotnet run --project src/Transport.CLI -- --script examples/three-tracks.rail
dotnet run --project src/Transport.CLI -- --script examples/shaped-land.rail
dotnet run --project src/Transport.CLI -- --script examples/follow-land.rail
dotnet run --project src/Transport.CLI -- --script examples/path-signals.rail
dotnet run --project src/Transport.CLI -- --script examples/routes.rail
dotnet run --project src/Transport.CLI -- --script examples/crossing-loop-circle.rail
```

Transport.World owns integer corridor containment, bounds, the [maps of the land](#maps-of-the-land), the height of the land in Relief.cs, lakes in Water.cs, the lines of dirt tracks around places in DirtTracks.cs and the record of an old road in Road.cs. Transport.Presentation owns the planting rules, the marks that actors leave on the land in Scars.cs, the buildings around them and the terraces below in Outskirts.cs, what can be seen of old roads in OldRoads.cs, decorative exclusions, Tree, ForestGenerator, Undergrowth, GroundObjects, Surface, the drawn land with its cuttings and banks in Earthworks.cs, gullies in rock in Erosion.cs and immutable ScenerySnapshot records. Launch.cs in the Godot client reads the options for starting it. Playback.cs there turns real time into ticks and Notices.cs holds the message to the player. ShownLand.cs knows the shape of the land in the picture and nothing about what stands on it. ShownRoads.cs holds the roads, CityLook.cs plans how the city looks as it grows, and ShownPlaces.cs gathers what stands on the land. WorldCamera.cs places the camera, Pointing.cs finds what is under a point on the screen, CameraSteering.cs moves the camera as the player drags and zooms, PlanSwitch.cs moves to the plan view and back, and Sunlight.cs fits shadows to the picture. BegunTrack.cs remembers the piece of track that the player is laying, TrackPreview.cs shows how it would lie, and TrackOrders.cs turns clicks into orders for it. ToolHand.cs holds the tool of the player. ITool.cs says what a tool can do, and TrackTool.cs, SignalTool.cs, YardTool.cs, DepotTool.cs, RemovalTool.cs and BrushTool.cs are the tools. A new tool is a new class there. FileWindow.cs asks the player for a file, GameStore.cs keeps games in files and ReportWriter.cs writes reports about problems. WorkshopVisit.cs runs a visit to a workshop, a development tool: Draft.cs remembers the design there, Workshop.cs shows it with its controls, DesignStore.cs keeps designs in files, DesignedLand.cs puts the land of the design into the picture and PlaceSearch.cs finds places worth seeing. Loading.cs opens every world behind LoadingScreen.cs, with pure work on a worker and engine work in small parts. Give each new slow part of loading a step there. Both clients derive scenery from the same Preview.World. The Godot client stays outside Transport.slnx and owns meshes, lighting and input. It sends every player action through the same `Session.Apply` commands as the CLI. Keep tree appearance tests separate from gameplay invariants. The preview samples a world in metres, flat or with mountains, with forests that follow the maps of the land, an explicit forest and straight clearance corridors. The reference implementation scans supplied edits per window. Spatial indexing, other biomes, rendering caches and network operations are future work. Transport.Simulation provides `Railway`, which holds track and signals, and `RailMap`, the connections and blocks derived from them. Trains.cs holds depots and trains and advances them tick by tick. Routes.cs holds the [routes](docs/GAME_DESIGN.md#routes) that trains share and works out the slopes of a whole round. CityFields.cs in Transport.World works out the [land of the city](docs/GAME_DESIGN.md#land-of-the-city), its districts and parks, CityRoads.cs beside it the main roads that it grows along, TownPlan.cs in Transport.Presentation the [buildings and streets](docs/VISUAL_STYLE.md#buildings-of-the-city) there, which TownModels.cs in the client draws, and FieldLines.cs in the Godot client shows them. Industry.cs holds places and what they make, City.cs the city with its needs and checkpoints, and Placement.cs says where the ground is good enough for one. Siting.cs says how well land suits each kind and why. Layout.cs divides a new world into cells, finds or makes a spot in each, and puts the places there. Access.cs tells what track can reach and finds passes. Roads.cs lays the [old roads](docs/GAME_DESIGN.md#old-roads) once for a new world. `Session` keeps and saves them apart from `Railway`, because neither knows about the other. [Rifts](docs/GAME_DESIGN.md#rifts) are switched off and only in the history of the repository. Cells.cs in Transport.World holds the shape of cells. Yards.cs holds freight yards, which connect them with the railway, and `RailMap` finds the tracks where trains can stop in them. Removal.cs takes track away. Shaping.cs raises, lowers and smooths land with a brush. Beside.cs plans track beside other track and pairs of tracks. Mirrored.cs repeats the shape of the tracks at a junction and completes an X. `Railway.Aim` and `Railway.OnGrid` keep track on the grid if a command ends with `--grid`. Whether the player wants that is a switch of the client. A `RailTrack` keeps the places where its slope changes in `Bends`, and `Follow` in Railway.cs finds them for track that [follows the land](docs/GAME_DESIGN.md#track-that-follows-the-land). Never assume that a track climbs evenly. Crossings.cs says where tracks may cross and Loops.cs plans turning loops and circles. Economy.cs holds energy, storages, what trains load and unload, the old track at the start and goods for testing, which must go before the final game. Engines.cs holds the locomotives and works out how fast a train is. Cards.cs holds the [cards](docs/GAME_DESIGN.md#checkpoints-and-cards) that checkpoints of the city give. The Godot client places trains in TrainModels.cs, draws them in Models.cs and sends orders from Inspector.cs. RouteWindow.cs is the part of the inspector for routes and RouteGraph.cs its graph. RouteList.cs draws the stops of a route and TrainStrip.cs the train and its contents. Cards.cs draws the cards at the right edge and the window for choosing one. Places.cs puts actors on the map, YardModels.cs draws freight yards with their goods, floors and stop boards, ActorModels.cs draws actors, ActorGround.cs paints the ground around them and MiniMap.cs the small map. PlanView.cs draws the [plan view](docs/VISUAL_STYLE.md#plan-view) and `planned` in ground.gdshader its land. Chevrons.cs draws the chevrons on track. RegionLines.cs tells ground.gdshader where the sides of cells are, and `bordered` there draws the lines. GameBar.cs is the bar at the bottom with the tools of the player, TopBar.cs the one at the top with time and the menu, CityPlate.cs the goods and the city in the middle of it, LineArt.cs draws files of the linework tool, OptionPanel.cs holds the options of the picture and ScaleBar.cs shows how long a distance is. All of them are built from [the shared parts of the interface](docs/VISUAL_STYLE.md#interface). Never give a control its own colors, boxes, icons or window. Follow the [guide for the art deco interface](docs/VISUAL_STYLE.md#guide-for-agents-art-deco-interface) for new parts of the interface. ErrorLog.cs keeps errors for reports. Every action must be reachable there or in a panel with the mouse. Keys are only shortcuts. Palette.cs owns the colors of the world, Ink.cs the materials, Terrain.cs the textures of the land, Lens.cs soft light and anti-aliasing, Sky.cs drifting clouds, LandTiles.cs hills and mountains, WideTiles.cs the same for very wide views, shaders/ the comic look and FrameMeter.cs the frame rate. Transport.Persistence owns Session, the gameplay command and save entry point shared by clients. Its Report.cs writes the file a player sends about a problem. `report show` and `world load` read it. Never put folders, names or other personal details in it. Transport.Simulation defines the saved records in Snapshots.cs. Use command scripts, not saves, for reproducible scenarios. Use ticks and integer millimetres for movement, and convert to world metres for display. A client turns elapsed real time into whole ticks and uses the remainder only to draw between them. Playback controls stay in the client. RailPath stores connected straight and constant-curvature spans. Sample by distance for the text preview, rail meshes and scenery exclusion. Use the two bogie pivots to place each rigid car. Never advance wagons independently in the simulation.

## Economy

For constant production, derive stock from the last settled amount plus elapsed ticks times rate, capped at capacity. Preserve fractional remainders consistently and define behavior at capacity. Settle the prior interval before changing a rate, transferring cargo or changing capacity. A UI query may project stock without settling it. Schedule thresholds when other systems depend on them.

Use scheduled production and consumption batches for factories, aggregate maintenance, time-based depreciation, cargo age formulas and a record of transfers. Serve simultaneous pickups in a fixed order so that they cannot spend the same stock twice. Test conservation of cargo, capacity limits, rounding, refused unloading and ownership after each transfer.

## Presentation

### Godot desktop client

Keep project.godot, Godot.NET.Sdk, engine types, scenes and shaders inside the client. Keep the headless solution buildable without Godot. Map immutable snapshot values to Godot types at the adapter boundary. The 2D map and 3D scene are independent consumers. Never reconstruct the map by reading the 3D scene tree.

Use the engine for presentation and input. Never run transport rules in node callbacks, derive train movement from physics bodies or use frame delta as the simulation clock. Convert world coordinates to camera-relative floats only for display. Batch repeated scenery by spatial region and material. Keep draw batches independent of persistent path geometry and gameplay entities.

Prioritize clean silhouettes, stable rails in motion and material contrast. One switch changes between textures and the comic look. Keep UI and signal indicators sharp. All quality presets must yield identical gameplay.

### Snapshot delivery and visual direction

Publish a consistent read-only baseline plus versioned deltas for changed world bounds and descriptors, entity creation and removal, movement records and immutable geometry descriptions. Define buffer lifetimes. A consumer that misses deltas must be able to resynchronize. Avoid full-world copies per frame. Keep simulation time independent of render frequency. UI statistics can refresh around 4 to 10 Hz while graphics may run at 30 to 240 FPS. Schedule autosaves separately.

Aim for an inked comic book about a ruined industrial world, with an orthographic rotating camera, smooth zoom, chunky oversized vehicles and a compact toolbar. The owner approved this direction on 2026-12-24. Since 2026-12-28 it is being replaced in steps, first by [textured land](docs/VISUAL_STYLE.md#textured-land), each with its own approval. On 2026-12-29 the owner made textures with smooth light the default for everything, put the comic look behind one switch and removed the map styles. The rules below about ink, paint and brush marks hold only for the comic look.

Read [the visual style](docs/VISUAL_STYLE.md) before changing how anything looks. It holds the rules, the ideas the owner rejected, how the look is made and how to check it. Update it when the owner decides something new. The rules broken most easily are:

- Outlines are short broken pen strokes in a dark shade of the model's color, never continuous lines along mesh edges.
- Paint is flat, warm in the sun and a different, cooler color in the shade. No smooth shading, gray blur or soft highlights.
- All maps share the same colors. `Palette.cs` holds them by role, for the textured look and the comic book. Never write them anywhere else. Follow the [color principles](docs/COLORS.md).
- Pure red and green mean stop and go everywhere, in signals and in tools. Scenery never uses them. Strong glow belongs to lamps, lit windows and molten slag.
- Patterns are fixed to surfaces. On a vehicle they travel with it.
- Never bend the brush strokes of the flat ground, because they look like hills.
- Paint covers the ground and only a few objects stand on it, at most one for every 50 square metres. `Surface.cs` and `land.gdshaderinc` must give the same answer about what the ground is made of.
- The network stays readable at every zoom.

Keep signals, junctions and routes legible at network scale. Use frustum culling, chunk meshes, GPU instancing and level of detail. Sample visible wagon transforms in the client. Smoke, pedestrians, machinery and water effects are cosmetic. Culling never suspends simulation.

### Separation checks

When implementing each boundary, add executable checks for the following cases.

1. Build the headless host without client projects or graphics assets. Check project references transitively. Advance the same seed and tick-stamped commands with no consumer, a recording consumer and each available renderer.
2. Vary display rate, view bounds, zoom, chunk size and detail. Drop snapshots, pause a consumer, clear its caches and reconnect. Verify resynchronization without stalling the simulation or mutating retained snapshots.
3. At common ticks compare canonical world and simulation records, command outcomes, event order, occupancy, cargo, inventories and save/reload continuation. Exclude caches and cosmetic metadata. Measure visual consistency separately.
4. Attempt construction outside the view and through an obsolete preview. The same command against the same committed revision must produce the same result headlessly. Verify that changing only a visual asset or scenery seed leaves gameplay unchanged.

## Performance experiments

Treat every number below as an unverified engineering goal. Measure dimensions independently before attempting a combined stress test. Use an i3-10100 with 16 GB RAM as the proposed lower-end reference machine.

| Metric | Initial goal | Stretch goal |
| --- | ---: | ---: |
| Extra saved records per empty square kilometre | 0 | 0 |
| Trains | 10,000 | 100,000 |
| Road vehicles | 50,000 | 1,000,000 |
| Industries | 10,000 | 100,000 |
| Towns | 1,000 | 10,000 |
| Simulation CPU budget per 1/60 s of normal game time | 4 ms | 2 ms |
| Steady-state managed allocations in simulation hot paths | 0 B/tick | 0 B/tick |
| Headless speed relative to normal time | 100x | 1000x |

Use the fixed 1/60 s reporting window only to normalize CPU measurements. Neither display frames nor this reporting window set the simulation tick rate. Also report elapsed time per simulated day, peak memory, allocation rate, event counts, queue depth, route cache hits, worker utilization and p50/p95/p99 processing times. Use release builds, warm up, repeat runs and report variation. Separate startup, steady state, rendering and save costs.

Exercise long uninterrupted lines, congested stations, shared routes, simultaneous releases, blocked trains, mass rerouting, sparse terrain, synchronized industry deadlines and fast-forward. Check that a train enters an occupied block only when it could not brake before the signal, stale events cannot revive deleted vehicles, a stopped long train retains its track, and terminal, 2D, 3D and headless runs agree at the same tick. Compare authoritative state in stable ID order, excluding visual state and implementation-specific caches.

For world benchmarks vary coordinate extent independently of object count. Record infrastructure kilometres, spatial query latency, candidate counts, chunk generation and eviction costs, edit invalidation area, save size, resident memory and peak memory during edits. Compare seed-only and heavily edited regions. Test negative coordinates, seams, parallel generation, save/load, overlapping corridors, bridge and tunnel clearances and exact restoration after demolition. Keep generator compatibility fixtures when revising algorithms.
