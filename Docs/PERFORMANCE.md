# Performance

Classic GameObjects against ECS with Burst and jobs: the same bullet workload on the same machine, in the same Windows build.

| Objects on screen | Classic GameObjects | ECS + Burst + jobs |
|---|---|---|
| 57 | 1.7 ms | 1.5 ms |
| 199 | 1.6 ms | 0.9 ms |
| 797 | 2.5 ms | 0.9 ms |
| 3,186 | **118.9 ms** | 1.0 ms |
| 12,692 | **1,484 ms** | 1.4 ms |
| 50,165 | not run (already unplayable) | 4.1 ms |

Frame time, release build, vsync off. The classic version (pooled GameObjects, `SpriteRenderer`, Physics2D triggers) breaks down in the physics broadphase. ECS stays around 4 ms at 50,000 objects.

To reproduce, [build the Windows player](../README.md#build) and run
`Tools/benchmark-windows.sh` from Git Bash. It runs `Builds/Windows/Bach-ata.exe` twice
and combines the logs in `Logs/benchmark/`. Use `Tools/benchmark-windows.sh --merge`
to compare the existing logs again.
