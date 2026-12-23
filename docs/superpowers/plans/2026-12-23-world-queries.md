# Local world queries implementation plan

**Goal** — Determine whether batching alone is enough for the first interactive map.

**Architecture** — Keep ForestGenerator.Sample as the reference. Compare alternative candidate selection against the same final clearance and tree generation code. The probe measures optional presentation work. Bind disposable indexes to an immutable snapshot revision. No simulation step may depend on a visible region, generated trees or these indexes.

**Stack** — C# on .NET 11, existing executable checks and the standalone WorldProbe. Follow the [roadmap](../../ROADMAP.md) and [agent guide](../../../AGENTS.md). Use executing-plans when available. Run each failing test before the implementation, then rerun the suite and commit the passing slice.

## 1. Make the benchmark representative

- [ ] In benchmarks/WorldProbe/Program.cs add a mixed workload containing surface, bridge, tunnel, overlapping and zero-length tracks. Include one 100 km diagonal from (-30000, -40000) to (30000, 40000) metres crossing the view with both endpoints outside, a corridor touching a chunk edge, planted forests, negative coordinates and a remote-only control.
- [ ] Compute expected full records with a direct whole-window call on the same edited world. Compare counts and complete sets for every mode. Intentionally omit a crossing surface track to prove the fixture detects missed candidates, then restore it.
- [ ] Add cases for a stationary view, a pan exposing a single strip and repeated demolition and reconstruction. Separate cold build, query and edit costs. Emit median, p95, candidate count and allocated bytes. Commit the harness separately.

- [ ] Query windows inside the diagonal’s bounding box but far from the line. Compare whole bounds with derived distance intervals. Measure false positives, interval count, index bytes and rebuild time. Verify one source record survives every subdivision and the exact clearance test still decides inclusion.

## 2. Try one filter per dirty area

- [ ] Add tests in tests/Transport.DeterminismTests/Program.cs for arbitrary splits, changed bounds, restoration after the last overlapping track is removed and a stale result arriving after an edit.
- [ ] In benchmarks/WorldProbe/SceneryQuery.cs prototype Prepare(ScenerySnapshot snapshot, Window bounds) returning a bounded set of descriptors preserving original order. Copy the fixture into immutable records before timing. Use pure world-space intersection math. Keep camera filtering and decorative generation in the probe, then move them to Transport.Presentation if retained. Reject or requery windows outside the prepared area. Never mutate the source arrays.
- [ ] Reuse that selection across neighboring dirty windows. Carry revision IDs with requests and discard superseded responses. Check equality against fresh samples after each edit. Verify a delayed batch cannot overwrite a newer view or write to the source records. Commit the batch path with passing tests.

## 3. Decide whether to retain an index

- [ ] In benchmarks/WorldProbe/SparseGrid.cs compare a sparse grid against the batch. Vary bucket size independently of render windows. Deduplicate IDs, floor negative coordinates and bound memory for long diagonals. Include update costs and peak memory.
- [ ] Run the commands in the roadmap on identical seeds. Compare three fresh processes for each workload. Reject any candidate that changes output. Prefer batching unless indexing consistently lowers mixed-workload p95 including edit maintenance at acceptable measured memory cost. If the results disagree, retain batching and document the uncertainty.
- [ ] Record the decision and raw measurements in docs/experiments/world-queries.md. Close the experiment and proceed to the [geometry experiment](2026-12-23-rail-geometry.md) before the two-station train scenario. Do not introduce persistent tiles or serialize index state.
