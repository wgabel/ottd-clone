---
name: transport-motion
description: Use for map navigation, camera following, gestures and construction transitions.
---

# Transport motion

Read AGENTS.md and use the supported clients for this change. State which visual checks are unavailable.

Interrupt pan, zoom and follow at 30% and 70% progress. Retarget from the displayed pose. Verify cursor anchoring across zoom, five rapid reversals, reduced motion and final focus. Check that camera input never advances the simulation or writes world state. Record device, visible count, p95 frame time and spikes crossing chunk boundaries.
