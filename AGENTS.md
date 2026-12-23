# Agent guide for the transport simulation

Build an original transport management game inspired by OpenTTD. Start with a data-oriented, headless simulation that can handle large maps. Make the cost of advancing time depend primarily on what changes in the world. The same saved world, seed and command stream must produce identical outcomes in a terminal, a 2D map, a cartoon 3D view and a run with no display.

This document describes the intended architecture. The commands, project layout and performance targets below are proposals. Check the repository for actual implementations before claiming that anything works. Keep this guide current as decisions are tested.

## Rules for every change

- Keep authoritative simulation code independent of graphics engines, scene objects, cameras, audio, input devices and wall-clock frame times. Headless runs must work without graphics initialization.
- Use commands for mutations and read-only views for consumers. Route player, CLI and AI actions through the same validation and scheduling code.
- Use integer simulation ticks. Define units, rounding and tie-breaking explicitly. Seed randomness reproducibly. Reading state or changing the camera must never change outcomes.
- Use no train physics. Represent movement along tracks analytically. Resolve conflicts through track occupancy and reservations. Keep wagons out of the movement update loop.
- Prefer scheduling work at decision points and batching operations on relevant data. Avoid polling every vehicle or copying the entire world each frame.
- Preserve correctness under fast-forward, save/load, infrastructure edits and different worker counts. Include a reproducible scenario when fixing a simulation bug.
- Measure performance claims. Record workload, hardware, runtime, configuration and before/after results. Distinguish estimates from observations.

## First milestone

Build a CLI simulation laboratory before investing in graphics. Start with a small seeded rail network, two stations, a shared block, a passing loop and competing trains. Include cargo production, loading, delivery and payment. Show the same run in text and headless modes.

1. Implement a simple fixed-tick bulk reference model with explicit traffic rules.
2. Run an event-driven version and a hybrid version against identical inputs. Reuse shared rules and fixtures.
3. Compare canonical state at common ticks, including intermediate occupancy, deliveries and balances. Resolve disagreements before comparing speed.
4. Scale to long routes, dense junctions and large sparse worlds. Run a century headlessly as a long-run test. Keep short deterministic cases suitable for regular test runs.
5. Choose the production strategy from results. The leading candidate is event-driven travel plus batch processing for dense interactions and analytical position sampling.

Proposed CLI examples, with generated world state carried between commands via a common save or session:

```sh
transport generate --size 4096 --seed 12345
transport spawn --trains 100000
transport simulate --years 10 --headless
transport benchmark --scenario dense-junctions
transport render --mode ascii
```

## Boundaries and code organization

Use C# and .NET as the initial implementation choice. Keep the simulation usable as a standalone library. Godot, Unity and a custom 3D client remain options. Defer engine selection until the headless contract is usable. ECS is optional. Choose storage by access pattern.

Proposed responsibilities under src/ (logical modules can share a project initially):

| Module | Responsibility |
| --- | --- |
| Transport.Core | IDs, ticks, units, deterministic arithmetic and random streams |
| Transport.Contracts | Commands, query types, snapshots, deltas and movement descriptions |
| Transport.World | Terrain, sparse layers, construction and spatial indexes |
| Transport.Networks | Topology, geometry, blocks, signals and reservations |
| Transport.Pathfinding | Routing, route sharing and invalidation |
| Transport.Simulation | Clock, scheduler, vehicle state, jobs and commit order |
| Transport.Economy | Industries, passengers, cargo, town growth and transactions |
| Transport.Persistence | Versioned saves, loading and command replay |
| Transport.CLI | Generation, scripted commands, headless runs and diagnostics |
| Transport.Renderer.Text, Transport.Renderer.2D, Transport.Renderer.3D | Interchangeable consumers of the same contracts |

Use tests/ for Transport.UnitTests, Transport.IntegrationTests, Transport.PropertyTests and Transport.DeterminismTests. Use benchmarks/ for Transport.Benchmarks, Transport.StressTests and Transport.Scenarios. BenchmarkDotNet is a candidate for microbenchmarks. Use complete seeded runs for end-to-end comparisons.

## Time, events and parallel work

Maintain a command buffer ordered by simulation tick and stable sequence. At each relevant tick:

1. Validate and apply due commands in a documented order. Invalidate affected plans.
2. Collect due events, reject stale records and group compatible operations.
3. Compute independent route queries, movement proposals, production and financial calculations from a consistent view. Partition jobs by data ownership.
4. Resolve conflicts such as simultaneous requests for one block using stable ordering and an explicit waiting policy. Commit changes deterministically.
5. Schedule follow-up work and publish changed records. Define same-tick phases so a release can wake a waiting train without an infinite rescheduling loop.

Start with a single-threaded implementation. Parallelize measured bottlenecks. Worker completion order, dictionary iteration and thread counts must never decide who gets a track. Keep a reproducible single-worker mode.

A compact event can hold a long due tick, entity handle including generation, plan revision, event kind and stable sequence. Increment the revision on reroute, cancellation or order changes. Discard obsolete events safely even if IDs are reused. Monitor stale entries and queue growth. Compare a priority queue with a hierarchical timing wheel under both sparse and bursty loads.

Skip empty intervals during fast-forward only up to the earliest pending command, event, periodic deadline or requested stop tick. Save enough state to restore ordering, pending work, reservations, randomness and partial production exactly. Test replay from a mid-journey save. These contracts also support future network clients.

## Rail movement without physics

Separate the construction grid, routing graph, block graph, geometric paths and spatial index. Compress uninterrupted runs of tiles into graph edges. A 500-tile run can be one edge when it has no relevant internal decisions. Preserve internal speed changes, stopping points and block boundaries as explicit metadata or splits. Store distance, allowed directions, speed limits, connections, geometry references and links to occupied or reserved sections.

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

## World storage

Experiment with 64 by 64 tile chunks. A candidate four-byte terrain record contains a 16-bit height, an 8-bit terrain type and 8 bits of flags. Verify actual size. Allocate roads, rail, signals, buildings, vegetation, utilities, ownership and network data independently where present. Index nearby objects by chunk. Rebuild dirty chunks and affected neighbors only.

An 8192 by 8192 map contains 67,108,864 tiles. Dense payload costs before indexes, metadata, snapshots or allocator overhead:

| Bytes per tile | Memory |
| ---: | ---: |
| 4 | 256 MiB |
| 8 | 512 MiB |
| 16 | 1 GiB |
| 32 | 2 GiB |
| 64 | 4 GiB |

At 16384 by 16384 even four bytes per tile consume 1 GiB. Measure resident memory and peak temporary copies during generation, saves and edits.

## Economy

For constant production, derive stock from the last settled amount plus elapsed ticks times rate, capped at capacity. Preserve fractional remainders consistently and define behavior at capacity. Settle the prior interval before changing a rate, transferring cargo or changing capacity. A UI query may project stock without settling it. Schedule thresholds when other systems depend on them.

Use scheduled production and consumption batches for factories, passenger batches, distributed town growth deadlines, aggregate maintenance, time-based depreciation, cargo age formulas and a transaction ledger. Ensure simultaneous pickups cannot spend the same stock twice. Test conservation of cargo, capacity limits, rounding and exactly-once payments.

## Presentation

Publish a consistent read-only baseline plus versioned deltas for changed chunks, entity creation and removal, movement records and shared geometry. Define buffer lifetimes. A consumer that misses deltas must be able to resynchronize. Avoid full-world copies per frame. Keep simulation time independent of render frequency. UI statistics can refresh around 4 to 10 Hz while graphics may run at 30 to 240 FPS. Schedule autosaves separately.

Aim for a miniature European railway diorama with an orthographic rotating camera, smooth zoom, chunky oversized vehicles, softly beveled tiled terrain, colorful towns, distinctive industries and a compact toolbar. Keep signals, junctions and routes legible at network scale. Use frustum culling, chunk meshes, GPU instancing and level of detail. Sample visible wagon transforms in the client. Smoke, pedestrians, machinery and water effects are cosmetic. Culling never suspends simulation.

## Performance experiments

Treat every number below as an unverified engineering goal. Measure dimensions independently before attempting a combined stress test. Use an i3-10100 with 16 GB RAM as the proposed lower-end reference machine.

| Metric | Initial goal | Stretch goal |
| --- | ---: | ---: |
| Map side in tiles | 4096 | 16384 |
| Trains | 10,000 | 100,000 |
| Road vehicles | 50,000 | 1,000,000 |
| Industries | 10,000 | 100,000 |
| Towns | 1,000 | 10,000 |
| Normal-speed simulation CPU budget per reference frame | 4 ms | 2 ms |
| Steady-state managed allocations in simulation hot paths | 0 B/tick | 0 B/tick |
| Headless speed relative to normal time | 100x | 1000x |

Define normal game time and a reference frame interval before reporting results. Also report elapsed time per simulated day, peak memory, allocation rate, event counts, queue depth, route cache hits, worker utilization and p50/p95/p99 processing times. Use release builds, warm up, repeat runs and report variation. Separate startup, steady state, rendering and save costs.

Exercise long uninterrupted lines, congested stations, shared routes, simultaneous releases, blocked trains, mass rerouting, sparse terrain, synchronized industry deadlines and fast-forward. Check that no two incompatible movements occupy a block, stale events cannot revive deleted vehicles, a stopped long train retains its track, and terminal, 2D, 3D and headless runs agree at the same tick. Compare authoritative state in stable ID order, excluding visual state and implementation-specific caches.
