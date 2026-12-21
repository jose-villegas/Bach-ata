using BachAta.Bosses;
using BachAta.Combat;
using BachAta.Looms;
using BachAta.Player;
using BachAta.Simulation;
using BachAta.Weapons;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Effects
{
    /// <summary>
    /// Steps the background grid. It lives in <see cref="GameplaySystemGroup"/>, so at game over or
    /// victory it freezes with the rest of the scene behind the result dialog. Three parallel Burst jobs: explosions and the ship's wake push points, springs pull them
    /// toward their neighbours and their rest, then points move. Runs after collisions and lost
    /// lives, so it sees this step's <see cref="ExplosionEvent"/>s before <see cref="ExplosionSystem"/> clears them.
    /// Behind the start menu it runs too, scrolling as <see cref="GridCruise"/> says with the ship's
    /// <see cref="GridWake"/> behind it, and settles to its own speed once the round starts.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(GameplaySystemGroup))]
    [UpdateAfter(typeof(CollisionSystem))]
    [UpdateAfter(typeof(PlayerLifeSystem))]
    [UpdateAfter(typeof(BossVictorySystem))]
    [UpdateAfter(typeof(BossSwarmSystem))]
    public partial struct GridSystem : ISystem
    {
        // The hold's limits before lines cross: at -1 every point near the centre lands on it, and
        // past 1.25 a bulge pushes points out faster than they spread.
        internal const float MinHoldStrength = -0.99f;
        internal const float MaxHoldStrength = 1.2f;

        private const int BatchSize = 64;

        private EntityQuery holeQuery;
        private EntityQuery foldQuery;
        private EntityQuery releasingQuery;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            holeQuery = SystemAPI.QueryBuilder().WithAll<GridHole>().Build();
            foldQuery = SystemAPI.QueryBuilder().WithAll<LoomFold>().WithDisabled<Dead>().Build();
            releasingQuery = SystemAPI.QueryBuilder().WithAny<BossDebris, LoomDissolve>().Build();
            state.RequireForUpdate<Grid>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var deltaTime = SystemAPI.Time.DeltaTime;
            var grid = SystemAPI.GetSingletonRW<Grid>();
            var speed = grid.ValueRO.ScrollSpeed;
            var cruising = 0f;
            var wakeStrength = 0f;
            var ready = false;
            if (SystemAPI.TryGetSingletonRW<GridCruise>(out var cruise) && cruise.ValueRO.Blend > 0f)
            {
                // Only until the grid has settled, a second or so into the first round: the phase is
                // written by jobs (shockwave, collisions), so reading it waits for them.
                state.EntityManager.CompleteDependencyBeforeRO<GameState>();
                ready = SystemAPI.TryGetSingleton<GameState>(out var game) && game.Phase == GamePhase.Ready;
                cruise.ValueRW.Blend = Settle(cruise.ValueRO, ready, deltaTime);
                cruising = cruise.ValueRO.Weight;
                wakeStrength = cruise.ValueRO.WakeStrength;
                speed = math.lerp(speed, cruise.ValueRO.ScrollSpeed, cruising);
            }

            var scrolled = grid.ValueRO.Scroll + speed * deltaTime;
            var wrapped = scrolled >= grid.ValueRO.Spacing;
            grid.ValueRW.Scroll = scrolled % grid.ValueRO.Spacing;
            if (wrapped)
            {
                grid.ValueRW.Wraps = (grid.ValueRO.Wraps + 1) % grid.ValueRO.Rows;
            }

            var gridEntity = SystemAPI.GetSingletonEntity<Grid>();
            var displacement = SystemAPI.GetBuffer<GridDisplacement>(gridEntity).Reinterpret<float2>().AsNativeArray();
            var velocity = SystemAPI.GetBuffer<GridVelocity>(gridEntity).Reinterpret<float2>().AsNativeArray();
            var settings = grid.ValueRO;
            var hasArm = SystemAPI.TryGetSingletonEntity<BossArm>(out var boss);
            var flat = !hasArm && holeQuery.IsEmptyIgnoreFilter && foldQuery.IsEmptyIgnoreFilter;
            // Debris and dissolving threads can still kick the mesh after their owners are gone.
            var protect = !flat || !releasingQuery.IsEmptyIgnoreFilter;
            SystemAPI.TryGetSingletonEntity<ScreenShake>(out var effects);
            var waves = SystemAPI.GetComponentLookup<Shockwave>(true);

            // On wrap every point jumps up one row, so move each row's state down one to keep ripples in place.
            var dependency = wrapped
                ? new ShiftRowsJob
                {
                    Columns = settings.Columns, Displacement = displacement, Velocity = velocity,
                    ExtendEdge = protect, Waves = waves, Effects = effects,
                }.Schedule(state.Dependency)
                : state.Dependency;

            SystemAPI.TryGetSingletonEntity<PlayerTag>(out var player);
            var pushed = new ImpulseJob
            {
                Grid = settings,
                Displacement = displacement,
                Velocity = velocity,
                Events = SystemAPI.GetBufferLookup<ExplosionEvent>(true),
                Effects = effects,
                Transforms = SystemAPI.GetComponentLookup<LocalTransform>(true),
                Player = player,
                DeltaTime = deltaTime,
                Waves = waves,
                Wave = SystemAPI.TryGetSingleton<ShockwaveSettings>(out var wave) ? wave : default,
            }.Schedule(settings.Count, BatchSize, dependency);

            // Single-threaded: each bullet writes to four shared points. A few operations per
            // bullet, so tens of thousands still fit in a fraction of a millisecond.
            var shot = new BulletJob
            {
                Grid = settings,
                Velocity = velocity,
                Strength = settings.BulletStrength * deltaTime,
                Levels = SystemAPI.GetComponentLookup<WeaponLevel>(true),
                Player = player,
            }.Schedule(pushed);

            if (cruising > 0f && SystemAPI.HasBuffer<GridWake>(gridEntity))
            {
                shot = new WakeJob
                {
                    Grid = settings,
                    Velocity = velocity,
                    Wake = SystemAPI.GetBuffer<GridWake>(gridEntity),
                    Clocks = SystemAPI.GetComponentLookup<GridWakeClock>(),
                    Weapons = SystemAPI.GetComponentLookup<Weapon>(true),
                    Stats = SystemAPI.GetBufferLookup<WeaponLevelStats>(true),
                    Transforms = SystemAPI.GetComponentLookup<LocalTransform>(true),
                    GridEntity = gridEntity,
                    Player = player,
                    DeltaTime = deltaTime,
                    Weight = cruising * wakeStrength,
                    Firing = ready,
                }.Schedule(shot);
            }

            // Where each point is held, worked out once: the springs read it five times per point.
            var tuned = SystemAPI.TryGetSingleton<BossSettings>(out var bossSettings);
            var held = CollectionHelper.CreateNativeArray<float2>(flat ? 0 : settings.Count, state.WorldUpdateAllocator);
            if (held.Length > 0)
            {
                var loads = CollectionHelper.CreateNativeArray<float3>(hasArm ? settings.Count : 0, state.WorldUpdateAllocator,
                    NativeArrayOptions.ClearMemory);
                var weighed = state.Dependency;
                if (hasArm && tuned)
                {
                    // Rams and mines add momentum to the same springs as the bullets and the ship.
                    weighed = new BossWeightJob { Grid = settings, Settings = bossSettings, Loads = loads, Velocity = velocity }.Schedule(shot);
                }

                var holes = holeQuery.ToComponentDataListAsync<GridHole>(state.WorldUpdateAllocator, shot, out var gathered);
                var folds = foldQuery.ToComponentDataListAsync<LoomFold>(state.WorldUpdateAllocator, shot, out var pulled);
                shot = new HoldJob
                {
                    Grid = settings,
                    Holes = holes,
                    Held = held,
                    Folds = folds,
                    Boss = boss,
                    Arms = SystemAPI.GetComponentLookup<BossArm>(true),
                    Loads = loads,
                    Velocity = velocity,
                }.Schedule(settings.Count, BatchSize, JobHandle.CombineDependencies(gathered, pulled, weighed));
            }

            var sprung = new SpringJob
            {
                Grid = settings,
                Displacement = displacement,
                Velocity = velocity,
                Held = held,
                DeltaTime = deltaTime,
                Decay = math.exp(-settings.Damping * deltaTime),
                MinSpacing = math.saturate(bossSettings.Weight.MinSpacingFraction),
                Protect = protect,
                Effects = effects,
                Waves = waves,
            }.Schedule(settings.Count, BatchSize, shot);

            state.Dependency = new MoveJob { Displacement = displacement, Velocity = velocity, DeltaTime = deltaTime }
                .Schedule(settings.Count, BatchSize, sprung);
            if (hasArm)
            {
                new WebJob { Grid = settings, Displacement = displacement }.Schedule();
            }
        }

        [BurstCompile]
        private partial struct WebJob : IJobEntity
        {
            public Grid Grid;
            [ReadOnly] public NativeArray<float2> Displacement;

            private void Execute(ref WebOutline outline, in BossSpecial special)
            {
                outline.Trace(special, Grid, Displacement);
            }
        }

        /// <summary>The cruise's blend after a step: held at 1 behind the menu, falling to 0 over the settle time once the round runs.</summary>
        internal static float Settle(in GridCruise cruise, bool ready, float deltaTime)
        {
            return ready
                ? math.min(1f, cruise.Blend + deltaTime / math.max(cruise.RiseSeconds, 1e-3f))
                : math.max(0f, cruise.Blend - deltaTime / math.max(cruise.SettleSeconds, 1e-3f));
        }

        /// <summary>A bullet's push at a weapon level: player bullets grow by <paramref name="growth"/> per level, enemy bullets never.</summary>
        internal static float BulletPush(float strength, float growth, int level, bool playerBullet)
        {
            return playerBullet ? strength * math.pow(growth, level) : strength;
        }

        /// <summary>Radial push: 1 at the centre, easing to 0 at the edge.</summary>
        internal static float2 Push(float2 point, float2 centre, float radius, float strength)
        {
            var offset = point - centre;
            var distance = math.length(offset);
            if (distance >= radius || distance < 1e-4f)
            {
                return float2.zero;
            }

            var falloff = 1f - distance / radius;
            return offset / distance * (strength * falloff * falloff);
        }

        /// <summary>
        /// The shape the grid is held in, seen from above: a point at distance r from the centre is
        /// moved to r × (1 + strength × f) and turned by twist × f, where f = (1 - (r/radius)²)². A
        /// negative strength pulls points in (a hole: the closer to the centre, the further they
        /// fall), a positive one pushes them out (a bulge), and the twist swirls lines into it. Both
        /// fade to nothing at the radius with no slope, so the edge blends into the flat grid. Between
        /// <see cref="MinHoldStrength"/> and <see cref="MaxHoldStrength"/> points keep their distance
        /// order, and turning each ring is one-to-one, so lines never cross.
        /// </summary>
        internal static float2 Hold(float2 point, float2 centre, float radius, float strength, float twist = 0f)
        {
            var offset = point - centre;
            var x2 = math.lengthsq(offset) / (radius * radius);
            if ((strength == 0f && twist == 0f) || x2 >= 1f)
            {
                return float2.zero;
            }

            var falloff = (1f - x2) * (1f - x2);
            var moved = offset * (1f + strength * falloff);
            math.sincos(twist * falloff, out var sin, out var cos);
            return new float2(moved.x * cos - moved.y * sin, moved.x * sin + moved.y * cos) - offset;
        }

        [BurstCompile]
        private struct HoldJob : IJobParallelFor
        {
            public Entity Boss;
            [ReadOnly] public ComponentLookup<BossArm> Arms;
            [ReadOnly] public NativeArray<float3> Loads;
            public NativeArray<float2> Velocity;
            [ReadOnly] public NativeList<LoomFold> Folds;
            public Grid Grid;
            [ReadOnly] public NativeList<GridHole> Holes;
            [WriteOnly] public NativeArray<float2> Held;

            public void Execute(int index)
            {
                var point = Grid.Rest(index) - new float2(0f, Grid.Scroll);
                var held = float2.zero;
                foreach (var fold in Folds)
                {
                    held += fold.Pull(point);
                }

                foreach (var hole in Holes)
                {
                    held += Hold(point, hole.Position, hole.Radius, hole.Strength, hole.Twist);
                }

                if (Boss != Entity.Null)
                {
                    var velocity = Velocity[index];
                    held += ArmPressure(Arms[Boss], point, ref velocity, BossWeightJob.Offset(Loads[index]));
                    Velocity[index] = velocity;
                }

                Held[index] = held;
            }
        }

        internal static float2 ArmPressure(in BossArm arm, float2 point, ref float2 velocity, float2 body = default)
        {
            if (arm.Intent == ArmIntent.None || arm.Action.PullRadius <= 0f)
            {
                return body;
            }

            var offset = arm.Offset(point);
            var radius = arm.Action.PullRadius;
            var falloff = math.saturate(1f - math.lengthsq(offset) / (radius * radius));
            if (arm.Landed)
            {
                // One impulse on contact. The normal springs carry the wave past the footprint.
                velocity += offset / radius * (arm.Action.Impact * falloff * falloff);
            }

            var grip = math.clamp(arm.Action.PullStrength, 0f, -MinHoldStrength);
            var load = math.smoothstep(0f, 1f, arm.Charge) * (1f - arm.Return);
            if (arm.Intent == ArmIntent.Strike && arm.UntilContact <= 0f)
            {
                load = -load;
            }

            // At full contact the hand owns the centre of its footprint. Keep the
            // silhouette outside it without doubling the pinch where they overlap.
            var pressure = grip * load * falloff * falloff;
            return body * (1f - math.abs(pressure)) - offset * pressure;
        }

        [BurstCompile]
        private struct ImpulseJob : IJobParallelFor
        {
            public Grid Grid;
            [ReadOnly] public NativeArray<float2> Displacement;
            public NativeArray<float2> Velocity;
            [ReadOnly] public BufferLookup<ExplosionEvent> Events;
            public Entity Effects;
            [ReadOnly] public ComponentLookup<LocalTransform> Transforms;
            public Entity Player;
            public float DeltaTime;
            [ReadOnly] public ComponentLookup<Shockwave> Waves;
            public ShockwaveSettings Wave;

            public void Execute(int index)
            {
                // Explosions happen in world space; the grid is scrolled down by Scroll.
                var point = Grid.Rest(index) + Displacement[index] - new float2(0f, Grid.Scroll);
                var kick = float2.zero;
                if (Events.HasBuffer(Effects))
                {
                    foreach (var explosion in Events[Effects])
                    {
                        var trauma = explosion.Explosion.Trauma;
                        var radius = Grid.ExplosionRadius + Grid.ExplosionRadiusPerTrauma * trauma;
                        kick += Push(point, explosion.Position, radius, Grid.ExplosionKickPerTrauma * trauma);
                    }
                }

                if (Transforms.HasComponent(Player))
                {
                    kick += Push(point, Transforms[Player].Position.xy, Grid.WakeRadius, Grid.WakeStrength * DeltaTime);
                }

                Velocity[index] += kick + RingKick(point);
            }

            // Points near the shockwave's ring are shoved outward, so the grid rolls with the wave.
            private float2 RingKick(float2 point)
            {
                if (!Waves.HasComponent(Effects) || !Waves[Effects].Active || Wave.GridBand <= 0f)
                {
                    return float2.zero;
                }

                var wave = Waves[Effects];
                var offset = point - wave.Origin;
                var distance = math.length(offset);
                var band = math.abs(distance - wave.Radius);
                if (band >= Wave.GridBand || distance < 1e-4f)
                {
                    return float2.zero;
                }

                return offset / distance * (Wave.GridKick * DeltaTime * (1f - band / Wave.GridBand));
            }
        }

        // Pushes the four points around each bullet away from it, weighted by how close each is.
        // The push is set per chunk: player and enemy bullets never share one, so it costs nothing per bullet.
        [BurstCompile]
        [WithAny(typeof(PlayerBulletTag), typeof(EnemyBulletTag))]
        private partial struct BulletJob : IJobEntity, IJobEntityChunkBeginEnd
        {
            public Grid Grid;
            public NativeArray<float2> Velocity;
            public float Strength;
            [ReadOnly] public ComponentLookup<WeaponLevel> Levels;
            public Entity Player;
            private float chunkStrength;

            public bool OnChunkBegin(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                var level = Levels.HasComponent(Player) ? Levels[Player].Level : 0;
                chunkStrength = BulletPush(Strength, Grid.PlayerBulletGrowth, level, chunk.Has<PlayerBulletTag>());
                return true;
            }

            public void OnChunkEnd(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask, bool chunkWasExecuted)
            {
            }

            private void Execute(in LocalTransform transform)
            {
                Nudge(Grid, Velocity, transform.Position.xy, chunkStrength);
            }
        }

        /// <summary>A bullet's push on the four grid points around <paramref name="world"/>: each is shoved away from it, the nearest hardest.</summary>
        private static void Nudge(in Grid grid, NativeArray<float2> velocity, float2 world, float strength)
        {
            var cell = grid.ToGrid(world);
            var corner = (int2)math.floor(cell);
            var fraction = cell - corner;
            NudgeCorner(grid, velocity, corner, fraction, new int2(0, 0), (1f - fraction.x) * (1f - fraction.y) * strength);
            NudgeCorner(grid, velocity, corner, fraction, new int2(1, 0), fraction.x * (1f - fraction.y) * strength);
            NudgeCorner(grid, velocity, corner, fraction, new int2(0, 1), (1f - fraction.x) * fraction.y * strength);
            NudgeCorner(grid, velocity, corner, fraction, new int2(1, 1), fraction.x * fraction.y * strength);
        }

        private static void NudgeCorner(in Grid grid, NativeArray<float2> velocity, int2 corner, float2 fraction, int2 offset, float strength)
        {
            var point = corner + offset;
            if (math.any(point < 0) || point.x >= grid.Columns || point.y >= grid.Rows)
            {
                return;
            }

            velocity[point.y * grid.Columns + point.x] += math.normalizesafe((float2)offset - fraction) * strength;
        }

        // The ship's wake while it cruises: the max-level gun's volley fired backward from its tail with
        // no shots. Each point streams away at the bullets' speed and pushes the grid as a max-level
        // bullet would, scaled by the cruise's wake strength and fading with the cruise. It fires only behind the menu, so the ship
        // flying home never runs into its own volley. Single-threaded, like the bullets.
        [BurstCompile]
        private struct WakeJob : IJob
        {
            private const float Down = -math.PI / 2f;

            public Grid Grid;
            public NativeArray<float2> Velocity;
            public DynamicBuffer<GridWake> Wake;
            public ComponentLookup<GridWakeClock> Clocks;
            [ReadOnly] public ComponentLookup<Weapon> Weapons;
            [ReadOnly] public BufferLookup<WeaponLevelStats> Stats;
            [ReadOnly] public ComponentLookup<LocalTransform> Transforms;
            public Entity GridEntity;
            public Entity Player;
            public float DeltaTime;
            public float Weight;
            public bool Firing;

            public void Execute()
            {
                Advance();
                if (!Weapons.HasComponent(Player) || !Transforms.HasComponent(Player) || !Stats.HasBuffer(Player) || Stats[Player].Length == 0)
                {
                    return;
                }

                var top = Stats[Player].Length - 1;
                if (Firing)
                {
                    Fire(Stats[Player][top]);
                }

                var strength = BulletPush(Grid.BulletStrength * DeltaTime, Grid.PlayerBulletGrowth, top, true) * Weight;
                for (var i = 0; i < Wake.Length; i++)
                {
                    Nudge(Grid, Velocity, Wake[i].Position, strength);
                }
            }

            private void Advance()
            {
                for (var i = Wake.Length - 1; i >= 0; i--)
                {
                    var point = Wake[i];
                    point.Position += point.Velocity * DeltaTime;
                    var cell = Grid.ToGrid(point.Position);
                    if (math.any(cell < 0f) || cell.x > Grid.Columns - 1 || cell.y > Grid.Rows - 1)
                    {
                        Wake.RemoveAtSwapBack(i);
                    }
                    else
                    {
                        Wake[i] = point;
                    }
                }
            }

            private void Fire(WeaponLevelStats gun)
            {
                var clock = Clocks.HasComponent(GridEntity) ? Clocks[GridEntity] : default;
                clock.Timer -= DeltaTime;
                if (clock.Timer <= 0f)
                {
                    clock.Timer += math.max(gun.Interval, DeltaTime);
                    var weapon = Weapons[Player];
                    var tail = Transforms[Player].Position.xy - new float2(0f, weapon.MuzzleOffset);
                    for (var i = 0; i < gun.Count; i++)
                    {
                        math.sincos(Down + EmitterPatterns.FanOffset(i, gun.Count, gun.SpreadRadians), out var sin, out var cos);
                        Wake.Add(new GridWake { Position = tail, Velocity = new float2(cos, sin) * weapon.BulletSpeed });
                    }
                }

                if (Clocks.HasComponent(GridEntity))
                {
                    Clocks[GridEntity] = clock;
                }
            }
        }

        // Springs act on each point's offset from where it is held, not from rest, so the grid
        // settles into the holes and ripples ride on them. The border is pinned: a missing neighbour counts as
        // a point where it is held.
        [BurstCompile]
        private struct SpringJob : IJobParallelFor
        {
            public Grid Grid;
            [ReadOnly] public NativeArray<float2> Displacement;
            public NativeArray<float2> Velocity;

            /// <summary>Where each point is held; empty while nothing holds the grid.</summary>
            [ReadOnly] public NativeArray<float2> Held;
            public float DeltaTime;
            public float Decay;
            public float MinSpacing;
            public bool Protect;
            public Entity Effects;
            [ReadOnly] public ComponentLookup<Shockwave> Waves;

            public void Execute(int index)
            {
                var column = index % Grid.Columns;
                var row = index / Grid.Columns;
                var self = Deviation(column, row);
                var neighbours = Deviation(column - 1, row) + Deviation(column + 1, row)
                    + Deviation(column, row - 1) + Deviation(column, row + 1);
                var force = Grid.Stiffness * (neighbours - 4f * self) - Grid.Anchor * self;
                var speed = (Velocity[index] + force * DeltaTime) * Decay;
                var limit = Protect || (Waves.HasComponent(Effects) && Waves[Effects].Active);
                Velocity[index] = limit && MinSpacing > 0f && DeltaTime > 0f ? LimitCompression(index, column, row, speed) : speed;
            }

            private float2 LimitCompression(int index, int column, int row, float2 speed)
            {
                // A diving body and a guard can pinch the same springs. Both ends can
                // spend half the free space without needing to read the other's velocity.
                var room = Grid.Spacing * (1f - MinSpacing);
                var centre = Displacement[index];
                var lower = new float2(
                    column > 0 ? Displacement[index - 1].x - centre.x - room : float.MinValue,
                    row > 0 ? Displacement[index - Grid.Columns].y - centre.y - room : float.MinValue);
                var upper = new float2(
                    column + 1 < Grid.Columns ? Displacement[index + 1].x - centre.x + room : float.MaxValue,
                    row + 1 < Grid.Rows ? Displacement[index + Grid.Columns].y - centre.y + room : float.MaxValue);
                var step = math.clamp(speed * DeltaTime, lower * 0.5f, upper * 0.5f);
                return LimitShear(index, column, row, step) / DeltaTime;
            }

            private float2 LimitShear(int index, int column, int row, float2 step)
            {
                // A blast can turn a triangle inside out even when both axes keep their spacing.
                // Walk the same six triangles around this vertex as GridRenderSystem.Triangles.
                var right = column + 1 < Grid.Columns;
                var up = row + 1 < Grid.Rows;
                var x = new float2(Grid.Spacing, 0f);
                var y = new float2(0f, Grid.Spacing);
                var centre = Displacement[index];
                var east = right ? x + Displacement[index + 1] - centre : default;
                var north = up ? y + Displacement[index + Grid.Columns] - centre : default;
                var west = column > 0 ? Displacement[index - 1] - centre - x : default;
                var south = row > 0 ? Displacement[index - Grid.Columns] - centre - y : default;
                var scale = math.max(Approach(step, east, north), Approach(step, west, south));
                if (column > 0 && up)
                {
                    var diagonal = y - x + Displacement[index + Grid.Columns - 1] - centre;
                    scale = math.max(scale, math.max(Approach(step, north, diagonal), Approach(step, diagonal, west)));
                }

                if (row > 0 && right)
                {
                    var diagonal = x - y + Displacement[index - Grid.Columns + 1] - centre;
                    scale = math.max(scale, math.max(Approach(step, south, diagonal), Approach(step, diagonal, east)));
                }

                var room = 0.5f * (1f - MinSpacing);
                return scale > room ? step * (room / scale) : step;
            }

            private float Approach(float2 step, float2 a, float2 b)
            {
                // In the triangle's own basis, each vertex can spend just under half the
                // distance toward its neighbours. Motion away from them stays unrestricted.
                var area = a.x * b.y - a.y * b.x;
                if (area <= 0f)
                {
                    return 0f;
                }

                var alongA = step.x * b.y - step.y * b.x;
                var alongB = a.x * step.y - a.y * step.x;
                // Reserve the area of a fully compressed cell. Without it, a sustained
                // squeeze can shrink the triangle below floating-point precision.
                var min = MinSpacing * Grid.Spacing;
                var room = math.max(1e-6f, area - min * min);
                return (math.max(0f, alongA) + math.max(0f, alongB)) / room;
            }

            private float2 Deviation(int column, int row)
            {
                var inside = column >= 0 && column < Grid.Columns && row >= 0 && row < Grid.Rows;
                if (!inside)
                {
                    return float2.zero;
                }

                var index = row * Grid.Columns + column;
                return Held.Length == 0 ? Displacement[index] : Displacement[index] - Held[index];
            }
        }

        [BurstCompile]
        private struct ShiftRowsJob : IJob
        {
            public int Columns;
            public bool ExtendEdge;
            public Entity Effects;
            [ReadOnly] public ComponentLookup<Shockwave> Waves;
            public NativeArray<float2> Displacement;
            public NativeArray<float2> Velocity;

            public void Execute()
            {
                var last = Displacement.Length - Columns;
                var extend = last >= Columns && (ExtendEdge || (Waves.HasComponent(Effects) && Waves[Effects].Active));
                NativeArray<float2>.Copy(Displacement, Columns, Displacement, 0, last);
                NativeArray<float2>.Copy(Velocity, Columns, Velocity, 0, last);
                for (var i = last; i < Displacement.Length; i++)
                {
                    // A boss wave can lift the old edge past the incoming row. Extend its
                    // displacement so the two new triangles start with positive area.
                    Displacement[i] = extend ? Displacement[i - Columns] : float2.zero;
                    Velocity[i] = float2.zero;
                }
            }
        }

        [BurstCompile]
        private struct MoveJob : IJobParallelFor
        {
            public NativeArray<float2> Displacement;
            [ReadOnly] public NativeArray<float2> Velocity;
            public float DeltaTime;

            public void Execute(int index)
            {
                Displacement[index] += Velocity[index] * DeltaTime;
            }
        }
    }
}
