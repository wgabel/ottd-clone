# Lightweight rail geometry experiment

**Goal** — Prove that a single mathematical path can drive freight movement and visual detail without storing geometry per metre. This is a proposed experiment. The existing forest corridor is a reference for decorative tree exclusion only. Gameplay clearance uses explicit infrastructure dimensions and world-space rules.

Read the [agent guide](../../../AGENTS.md) and [roadmap](../../ROADMAP.md). Use the existing .NET 11 executable test approach. Keep the experiment independent of a graphics engine.

## 1. Establish the straight baseline

- [ ] Add failing cases to tests/Transport.DeterminismTests for 10 m and 100 km alignments. Use two signed 32-bit horizontal coordinates per endpoint as the reference layout. Record the 16-byte raw payload separately from identifiers, metadata, saves and indexes. Both straight cases must have the same record count and raw geometry size.
- [ ] Prototype a geometry module under src/Transport.Geometry. Define length, pose at distance, nearest-point projection and conservative interval bounds. A pose supplies world position and tangent. Keep cameras, mesh types and graphics dependencies out of this module. Specify units, rounding, out-of-range behavior and overflow handling. Reject zero-length movement paths without removing point clearance support.
- [ ] Attach signals every kilometre, a junction at 45 km and a speed restriction from 60 to 65 km. Reference geometry ID, interval and travel direction. Check both directions, common endpoints and the exact final stop. No logical edit may subdivide the stored through line.

## 2. Compare curved paths

- [ ] Compare a line, a quarter-circle of known radius and a cubic Bézier with uneven control spacing. Include a straight but nonuniform cubic to expose the error of advancing the parameter uniformly. Reject or explicitly handle cusps and degenerate tangents.
- [ ] Use analytic length and distance sampling for lines and circular arcs. For cubics compare adaptive subdivision and a cumulative arc-length table with bounded refinement. Build reusable tables at construction or load. Keep presentation tessellation independent of authoritative length and arrival ticks.
- [ ] Compare equal-distance samples against an independent high-precision reference. Report maximum longitudinal and lateral error, tangent discontinuity, build time, bytes per curve and repeated sample cost. Set tolerances from the chosen coordinate and tick resolution before selecting a method.
- [ ] Test a level path and a grade. Use horizontal distance for the elevation profile and map actual travel distance back to horizontal position. A 300 m horizontal run with a 400 m rise has a 500 m travel length in this synthetic test.

## 3. Test derived visuals separately from authoritative edits

- [ ] In a client-side test fixture, consume an immutable path snapshot. Generate a polyline and sleeper positions for a 500 m view of the 100 km path. Compare the union of adjacent half-open intervals with a single request. Anchor spacing to a stable path origin. Check sleeper continuity across seams and reversal. Vary tessellation with zoom. Verify authoritative length, cost and timing remain identical when this fixture is disabled.
- [ ] Compare ten collinear extensions with one equivalent line. Preserve property boundaries and stable attachment positions. Test reversal, undo, demolition and reload. Defer automatic merging if identity or occupied-track history cannot be preserved.
- [ ] Verify vegetation clearance at seams and intersections. Reuse the [local query cases](2026-12-23-world-queries.md). Separately test headless topology with no scenery loaded. Only an explicit network connection establishes a junction. A visual crossing has no effect.

## 4. Decision

- [ ] Add a standalone benchmarks/GeometryProbe and record results in docs/experiments/rail-geometry.md. Separate authoritative bytes, derived indexes, sampling tables and temporary mesh buffers. Measure allocations and median and p95 over repeated Release runs. Compare contiguous per-primitive storage with a simple baseline if dispatch cost is material.
- [ ] Advance to the two-station train when the line passes distance, storage and interval tests. Retain curved primitives only where justified by the measurements. Do not block the first train on a general spline editor, mesh pipeline or automatic merging.
