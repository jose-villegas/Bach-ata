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
- With the guard: **512/512** retained a sampled dodge. **3,430/4,096** volleys fired (83.7%). The test replays accepted shots and checks that their surviving inputs match the guard.

These are deliberately crowded snapshots. They measure overlap under controlled conditions. Live frequencies depend on entry lanes, kills, aim, movement and timing.

## In the game

`PlayerAuthoring` → **Enemy volley guard** sets the horizon (0.4 s, zero disables), reaction delay (0.15 s) and extra clearance (0.05 units). Stress and benchmark arenas bypass the guard.

1. After player movement, gather on-screen guns due this step. Predict bullets and enemies with velocity one step forward to match the instant new shots appear. Visible worm links use their current positions; their future curved motion and growth are outside the prediction. For the Loom, test the moving core and keep paths within the gap throughout their crossing. Only the time after the warning counts.
2. Remove sampled inputs they threaten. If none remain, fire normally: the guard cannot establish that the new shots took away a dodge.
3. Consider each due volley in ECS query order. Keep it if a sampled dodge survives it and every previously accepted volley. Otherwise skip that firing interval, with no firing pulse or pattern rotation.

The check assumes the ship can stop now. It cannot guarantee survival across successive decisions, newly entering enemies, or unseen future fire. It never steers the player, changes drops or removes a shot already in flight.
