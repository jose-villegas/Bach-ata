# Dodge analysis

Open [DodgeExperiment.html](DodgeExperiment.html) locally. Set B to 30° and move the delay from 150 to 183 ms. The same 12 shots go from clear to contact on a straight dodge.

## What we can conclude

- **A in the demo:** the expanded set of possible positions empties at 400 ms. A hit is forced from that corner against those shots.
- **`DodgeOptions`:** try waiting, then holding one of eight directions at normal or focus speed, or staying still. Discard paths that would hit a wall and need to slide. Check continuous circle separation, including the wait.
- **A surviving input** clears the modeled threats during the window. **Zero inputs** leaves open the possibility of turning, moving earlier or sliding along a wall.

## Repeatable corner study

`DodgeOptionsTests.OverlappingVolleys_MeasureHowOftenTheLastSampledDodgeDisappears` logs counts for 512 synthetic formations (seed 1942). Each starts at the lower-left movement limit. Compare the first two volleys with all eight at once.

- Shooter positions: 1.6–3.5 units away, uniformly sampled angle from 0° to 90° and uniform distance. Half Scout, quarter Turret, quarter Gunship in expectation. First volleys only, no enemy bodies.
- Ship: wait 150 ms, predict through 400 ms, reserve 0.05 units beyond the combined radii. Seven inputs fit at the corner.
- Baseline: **43/512** formations lost all sampled dodges after two volleys; **371/512** after eight.

These are deliberately crowded snapshots. They measure overlap under controlled conditions. Live frequencies depend on entry lanes, kills, aim, movement and timing.
