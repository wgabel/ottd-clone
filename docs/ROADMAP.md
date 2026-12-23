# Transport implementation roadmap

**First playable goal** — Build a freight line between a sawmill and a depot. Dispatch two trains, see why one waits, add a passing loop and observe whether extra deliveries repay construction. Reload mid-trip and get the same outcome. This is a proposed test of the game design, not a commitment to a specific industry or balance.

## Scenario independence

Verify each construction milestone in an empty open world and an explicitly bounded scenario. Keep Pine Crossing as a reproducible example. A map window controls presentation only. Include a long alignment outside the example and compare the command results before and after reload.

## Starting point

The [Pine Crossing preview](../README.md) runs in Godot 4.8 .NET with Forward+ and .NET 11. The CLI and desktop client share one immutable scenery fixture. The preview renders a moving timber shuttle, batched trees and track with directional shadows, SSAO, glow and 4x MSAA. The camera and track toggle are local to the client. The 288 m alignment combines two 90 m straights and two 54 m circular arcs of radius 72 m. Both clients use the same path and timetable. The CLI supports custom commands, scripts and versioned session replay. Godot offers session-only placement and undo using headless line and tangent arc validation. Benchmark the current linear clearance scan and full scene rebuild before scaling the map. One extra shuttle can use a through route or a diverging branch from a straight main line. The simulation stores a turnout as a host segment and offset, with direction. Dispatch fixes the selected route until recall. A centered passing loop also supports two opposing trains on an isolated straight, with two approach blocks. The early arrival waits for both trains to clear their approaches. The CLI and Godot can delay blue departures by eight seconds. Release times are computed directly for this fixed layout. Test arbitrary delays, multiple loops and conflicting requests before generalizing the interlocking. Loading CLI saves in Godot (the shared `Transport.Persistence` library is ready), nested branches, arbitrary merges, network-wide reservations, the economy and Windows export verification remain open. The 16-byte straight line remains a storage baseline. Spatial index, cubic curve and grade comparisons remain pending.

**Platform** — Windows desktop first. Godot 4 .NET with Forward+ is the selected graphical client. No browser build. Keep the simulation, CLI and text renderer independent of Godot.

**Scope** — Freight only. Passenger simulation is excluded. Keep persistent geometry compact, derive visible details on demand and measure the memory cost of indexes and caches separately.

Keep the [architecture contracts](../AGENTS.md). Persist seeds, meaningful edits and active state. A camera never controls simulation detail. Give every experiment a comparison, a failure condition and a stop point. Keep the simplest solution that passes. The extreme scale targets are separate stress tests, not blockers for the first playable route.

## Fixed-tick traffic reference

`Transport.Simulation.RailTraffic` is the bulk reference for step 3. One tick is one millisecond. Each tick moves trains, releases blocks behind the last wagon, then grants departures by longest wait and lowest train number. A train reserves the single track ahead and its next refuge together, or nothing. Trains keep to one track per direction, so they circulate around the terminals and refuges of a line. Admitting one train fewer than there are places prevents deadlock.

With the timetable's release policy the model equals `LoopInterlocking` in position, speed, signals and waiting at every millisecond of seven scenarios. Normal traffic releases track earlier, so its meets are shorter than the timetable's. Further checks cover hour-long runs of three trains on one loop, three and five trains on two loops, tied requests, 60 seeded networks, split advances and reload mid-journey.

On one Linux container (.NET 11, Release, one unrepeated run, machine not isolated) a simulated day of three trains took 5.9 s. This is an observation for planning, not a benchmark. Saves replay from tick zero, so loading costs the same as playing. Store state snapshots or adopt event-driven processing before supporting long games.

Open: branches and networks shared by several lines, choosing the track at a loop dynamically, editing a line in service, and numbered trains in Godot. `train dispatch` and Godot still use the timetable.

## Separation required at every step

Follow the [ownership rules](../AGENTS.md#dependency-and-ownership-rules) and [separation checks](../AGENTS.md#separation-checks). Keep world records independent of the simulation clock. The simulation validates commands and publishes immutable state. Clients independently derive text, 2D and 3D views. Verify each gameplay step with no client attached before adding presentation.

## Sequence and decisions

| Step | Working result | Experiment and decision |
| --- | --- | --- |
| 1a. Local world queries | The scenery probe can prepare multiple windows from one immutable input. Headless gameplay never needs those windows. | Compare direct, batched and sparse indexed queries using the [first plan](superpowers/plans/2026-12-23-world-queries.md). Stop after one bounded comparison. Proceed to geometry even if the index loses. |
| 1b. Lightweight rail geometry | One pair of endpoints describes a 100 km straight line. The simulation samples authoritative distance. Clients derive visual positions from immutable path and movement descriptions. | Run the [geometry experiment](superpowers/plans/2026-12-23-rail-geometry.md). Compare distance accuracy, sampling cost and storage for lines, arcs and cubic Béziers. Keep the simplest primitives needed for step 2. |
| 2. First moving train | Two stations and one train run headlessly. A text client can inspect distance, speed and arrival tick. | Start on one straight path with integer distance and time. Add a curve once its distance mapping passes the geometry checks. Sample wagon offsets across a junction using actual history. Replay at different display rates, including no renderer. Require identical positions at common ticks and exact endpoint arrival. No physics engine. |
| 3. Two trains and one conflict | Two opposing services negotiate a shared block and passing loop. Text inspection explains each wait. | Start with a fixed-tick bulk reference. Compare exclusive single-block requests with reserving a safe path to the next stopping point. Force simultaneous arrivals, long consists, mid-block stops and failed edits. Reject any double occupancy, premature rear release or avoidable deadlock. A genuinely impossible route must report why. |
| 4. One paid delivery | A producer supplies cargo, a train loads, travels and unloads, the company gets paid. Save and resume while waiting or loading. | Add a deterministic transaction ledger and serialized command replay. Use hand-computed cases for cargo conservation and payment exactly once. Compare terminal state and intermediate ledgers with uninterrupted runs. |
| 5. Scheduling decision | A repeatable CLI run reports throughput, tail latency, memory and identical outcomes for competing schedulers. | Compare the reference with event-driven and hybrid processing. Replay long lines, congested junctions, synchronized departures and mass reroutes at 100, 1,000 then 10,000 trains. Discard divergent results. Prefer the reference if alternatives do not deliver a repeatable advantage. Test timing wheels, SIMD or workers only after profiling. |
| 6. Godot 2D laboratory | Pan, zoom and select locally. Inspect snapshots. Send build, remove and dispatch commands through the same interface as the CLI. Replay only gameplay commands. | Prototype free placement with snapping versus a visible construction grid over continuous coordinates. Observe first-time builders. Record invalid attempts, undo count and whether players can explain a stopped train. Keep a single tool if it supports both use cases. |
| 7. First playable route | Players can compare the cost of a passing loop with another train or doing nothing. | Replay the same demand and time horizon. Measure deliveries, idle time, capital cost and profit. If one strategy always wins, vary demand and spacing before adding more industries. Verify a player can diagnose the bottleneck without developer overlays. |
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
dotnet run -c Release --no-build --project tests/Transport.DeterminismTests
$env:DOTNET_TieredCompilation = '0'
dotnet build benchmarks/WorldProbe -c Release
1..3 | ForEach-Object { dotnet benchmarks/WorldProbe/bin/Release/net11.0/WorldProbe.dll }
```

Record the commit, seed, environment, median and p95, bytes allocated, failed invariants and resulting decision for every follow-up. Promote reproducible failures into the executable tests.
