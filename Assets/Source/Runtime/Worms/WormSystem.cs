using BachAta.Bosses;
using BachAta.Combat;
using BachAta.Effects;
using BachAta.Enemies;
using BachAta.Looms;
using BachAta.Pickups;
using BachAta.Player;
using BachAta.Rules;
using BachAta.Simulation;
using BachAta.Weapons;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Worms
{
    /// <summary>
    /// Opens holes in the grid in waves once enough rounds are cleared. Through each wave
    /// (<see cref="WormSettings.WaveDuration"/>) it keeps a number of worms alive, more as the wave
    /// goes on, making up a missing one sooner and sooner; holes never open closer together than
    /// <see cref="WormSettings.Separation"/>. When the wave ends, every worm still out goes back down its
    /// hole and the hole closes, until the next wave. Each hole eases open where it appears and stays there;
    /// a worm spirals out of it, the spiral turning as it comes, and once its head reaches the rim
    /// the spiral stops and the worm crawls off around the field in a weave, every link following
    /// the head's trail. It never lets go of its hole: new links keep coming out of the centre as
    /// it crawls, so it grows for as long as it lives (up to <see cref="WormSettings.MaxLinks"/>,
    /// where it stops). When its links' hits (landing on the hole's <see cref="Health"/> through
    /// <see cref="HealthOwner"/>) bring it down, the links burst one by one from the head back
    /// toward the hole, and the hole lets go with a spring that overshoots into a bulge before it
    /// settles flat and is removed. A <see cref="Shockwave"/> never touches a worm: when its ring is
    /// about to reach any part of one, the worm's links sink into the grid (out of reach of shots too)
    /// and are gone, and once the ring has passed its hole it comes out again from nothing, growing as
    /// it did at first, its health as it was. No hole opens while a wave runs.
    /// Two single-threaded jobs, as a handful of worms share state:
    /// one steps the holes and heads, the next places and bursts the links. Before collisions, so
    /// hits are tested where the links are drawn; they reach the worm's health on the next step.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(GameplaySystemGroup))]
    [UpdateAfter(typeof(MovementSystem))]
    [UpdateBefore(typeof(CollisionSystem))]
    public partial struct WormSystem : ISystem
    {
        // How close a head comes to the edge of the field before it turns back, in units.
        private const float EdgeMargin = 0.9f;

        // Seconds before another try at a hole that found no room.
        private const float PlaceRetry = 0.25f;

        private EntityQuery holeQuery;
        private EntityQuery gunshipQuery;
        private EntityQuery turretQuery;
        private EntityQuery foldQuery;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            holeQuery = SystemAPI.QueryBuilder().WithAll<WormHole, GridHole, WormTrail>().Build();
            gunshipQuery = SystemAPI.QueryBuilder().WithAll<GunshipTag>().Build();
            turretQuery = SystemAPI.QueryBuilder().WithAll<TurretTag>().Build();
            foldQuery = SystemAPI.QueryBuilder().WithAll<LoomFold>().Build();
            state.RequireForUpdate<WormSettings>();
            state.RequireForUpdate<WormSpawner>();
            state.RequireForUpdate<GameState>();
            state.RequireForUpdate<Playfield>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            if (SystemAPI.HasSingleton<BossBody>() && holeQuery.IsEmptyIgnoreFilter)
            {
                return;
            }

            var settings = SystemAPI.GetSingleton<WormSettings>();
            SystemAPI.TryGetSingleton<BossStages>(out var stages);
            SystemAPI.TryGetSingleton<Stress>(out var stress);
            var halfExtents = SystemAPI.GetSingleton<Playfield>().HalfExtents;
            var holes = holeQuery.ToEntityListAsync(state.WorldUpdateAllocator, state.Dependency, out var listed);
            SystemAPI.TryGetSingletonEntity<PlayerTag>(out var player);
            SystemAPI.TryGetSingletonEntity<ScreenShake>(out var effects);
            SystemAPI.TryGetSingletonEntity<Shockwave>(out var wave);
            SystemAPI.TryGetSingleton<WinRules>(out var rules);
            var onBoard = new NativeReference<int>(state.WorldUpdateAllocator);
            var counted = new CountPickupsJob { Count = onBoard }.Schedule(state.Dependency);

            var stepped = new HoleJob
            {
                BossInterval = stress.IsActive ? 0 : stages.EveryRounds,
                Settings = settings,
                GunshipsPresent = !gunshipQuery.IsEmptyIgnoreFilter,
                FoldPresent = !foldQuery.IsEmptyIgnoreFilter,
                TurretsPresent = !turretQuery.IsEmptyIgnoreFilter,
                Bounds = halfExtents,
                Holes = holes,
                GridHoles = SystemAPI.GetComponentLookup<GridHole>(),
                Worms = SystemAPI.GetComponentLookup<WormHole>(),
                Trails = SystemAPI.GetBufferLookup<WormTrail>(),
                Health = SystemAPI.GetComponentLookup<Health>(true),
                Levels = SystemAPI.GetComponentLookup<WeaponLevel>(true),
                LevelStats = SystemAPI.GetBufferLookup<WeaponLevelStats>(true),
                Rules = rules,
                OnBoard = onBoard,
                Spawners = SystemAPI.GetComponentLookup<WormSpawner>(),
                Spawner = SystemAPI.GetSingletonEntity<WormSpawner>(),
                GameStates = SystemAPI.GetComponentLookup<GameState>(),
                GameState = SystemAPI.GetSingletonEntity<GameState>(),
                Transforms = SystemAPI.GetComponentLookup<LocalTransform>(true),
                Player = player,
                Waves = SystemAPI.GetComponentLookup<Shockwave>(true),
                Wave = wave,
                HoleMin = new float2(-1f, -1f) * halfExtents + settings.HoleRadius + new float2(0f, settings.BottomMargin),
                HoleMax = halfExtents - settings.HoleRadius,
                HeadBounds = math.max(halfExtents - EdgeMargin, 0f),
                Commands = SystemAPI.GetSingleton<EndFixedStepSimulationEntityCommandBufferSystem.Singleton>()
                    .CreateCommandBuffer(state.WorldUnmanaged),
                DeltaTime = SystemAPI.Time.DeltaTime,
            }.Schedule(JobHandle.CombineDependencies(listed, counted));

            state.Dependency = new LinkJob
            {
                Settings = settings,
                GridHoles = SystemAPI.GetComponentLookup<GridHole>(true),
                Worms = SystemAPI.GetComponentLookup<WormHole>(true),
                Trails = SystemAPI.GetBufferLookup<WormTrail>(true),
                Explosions = SystemAPI.GetComponentLookup<Explosion>(true),
                Events = SystemAPI.GetBufferLookup<ExplosionEvent>(),
                Scars = SystemAPI.GetComponentLookup<DeathScar>(true),
                ScarMarks = SystemAPI.GetBufferLookup<ScarMark>(),
                Effects = effects,
            }.Schedule(stepped);
        }

        [BurstCompile]
        private struct HoleJob : IJob
        {
            // How far ahead of an edge a head starts to turn, in units.
            private const float LookAhead = 1.5f;

            // Over how many links' length from the rim the weave comes in.
            private const float WeaveRampLinks = 3f;

            // How far either side of the field's middle a head may leave its hole facing.
            private static readonly float ExitSpread = math.radians(30f);

            // The most the path turns over one link's length: past it, neighbouring links come apart
            // on the outside of the bend.
            private static readonly float MaxBendPerLink = math.radians(30f);

            public WormSettings Settings;
            public int BossInterval;
            public bool GunshipsPresent;
            public bool FoldPresent;
            public bool TurretsPresent;
            public float2 Bounds;
            [ReadOnly] public NativeList<Entity> Holes;
            public ComponentLookup<GridHole> GridHoles;
            public ComponentLookup<WormHole> Worms;
            public BufferLookup<WormTrail> Trails;
            [ReadOnly] public ComponentLookup<Health> Health;
            [ReadOnly] public ComponentLookup<WeaponLevel> Levels;
            [ReadOnly] public BufferLookup<WeaponLevelStats> LevelStats;
            public WinRules Rules;
            public NativeReference<int> OnBoard;
            public ComponentLookup<WormSpawner> Spawners;
            public Entity Spawner;
            public ComponentLookup<GameState> GameStates;
            public Entity GameState;
            [ReadOnly] public ComponentLookup<LocalTransform> Transforms;
            public Entity Player;
            [ReadOnly] public ComponentLookup<Shockwave> Waves;
            public Entity Wave;
            public float2 HoleMin;
            public float2 HoleMax;
            public float2 HeadBounds;
            public EntityCommandBuffer Commands;
            public float DeltaTime;
            private Shockwave wave;

            public void Execute()
            {
                var game = GameStates[GameState];
                // EnemySpawnSystem can finish a round before BossStageSystem reserves the next one.
                var retiring = game.Objective != BossGoal.None || BossStages.Due(game.RoundsCleared, BossInterval);
                GameStates.GetRefRW(GameState).ValueRW.WormDropsThisStep = 0;
                wave = Waves.HasComponent(Wave) ? Waves[Wave] : default;
                var holes = new NativeArray<float2>(Holes.Length, Allocator.Temp);
                var heads = new NativeArray<float2>(Holes.Length, Allocator.Temp);
                for (var i = 0; i < Holes.Length; i++)
                {
                    holes[i] = GridHoles[Holes[i]].Position;
                    var trail = Trails[Holes[i]];
                    heads[i] = trail.Length > 0 ? trail[trail.Length - 1].Position : holes[i];
                }

                var withdraw = retiring || Advance();
                for (var i = 0; i < Holes.Length; i++)
                {
                    Step(Holes[i], heads, i, withdraw);
                }

                if (retiring)
                {
                    return;
                }

                if (Spawners[Spawner].LoomTurn)
                {
                    SpawnFold();
                }
                else if (!GunshipsPresent && !FoldPresent)
                {
                    Spawn(holes);
                }
            }

            // Moves the waves on; true once this wave is over, while its worms go back down.
            private bool Advance()
            {
                var spawner = Spawners.GetRefRW(Spawner);
                if (GameStates[GameState].RoundsCleared < Settings.FirstRound)
                {
                    return false;
                }

                spawner.ValueRW.Cycle += DeltaTime;
                var cycle = spawner.ValueRO.Duration(Settings) + Settings.WaveBreak;
                if (spawner.ValueRO.Cycle >= cycle)
                {
                    spawner.ValueRW.Cycle -= cycle;
                    spawner.ValueRW.Timer = 0f;
                    spawner.ValueRW.LoomTurn = !spawner.ValueRO.LoomTurn && Settings.Loom.Passes > 0;
                    spawner.ValueRW.LoomPass = 0;
                }

                // Waiting for the outgoing roster extends the break, preserving every pass.
                var blocked = spawner.ValueRO.LoomTurn ? TurretsPresent || Holes.Length > 0 : GunshipsPresent || FoldPresent;
                if (blocked && spawner.ValueRO.Cycle >= 0f && spawner.ValueRO.Cycle < spawner.ValueRO.Duration(Settings))
                {
                    spawner.ValueRW.Cycle = 0f;
                }

                return spawner.ValueRO.LoomTurn || spawner.ValueRO.Cycle >= Settings.WaveDuration;
            }

            private void SpawnFold()
            {
                ref var clock = ref Spawners.GetRefRW(Spawner).ValueRW;
                if (FoldPresent || clock.Cycle <= 0f || clock.LoomPass >= Settings.Loom.Passes || clock.Cycle < clock.LoomPass * Settings.Loom.Interval)
                {
                    return;
                }

                // Destruction releases the row for the rest of the pass. A shockwave skips it outright.
                clock.LoomPass++;
                if (wave.Active)
                {
                    return;
                }

                clock.LoomSide = clock.LoomSide == 0f ? 1f : -clock.LoomSide;
                var playerY = Transforms.HasComponent(Player) ? Transforms[Player].Position.y : 0f;
                var offset = clock.LoomSide * clock.Random.NextFloat(0.25f, 0.75f);
                LoomFold.SpawnPair(Commands, Settings.LoomPrefab, Settings.Loom, Bounds, playerY, offset);
            }

            private void Step(Entity entity, NativeArray<float2> heads, int index, bool withdraw)
            {
                var hole = GridHoles.GetRefRW(entity);
                var worm = Worms.GetRefRW(entity);
                worm.ValueRW.Age += DeltaTime;
                worm.ValueRW.Clock += DeltaTime;
                var dead = ShotDown(entity, hole.ValueRO.Position, worm.ValueRO.Phase);
                switch (worm.ValueRO.Phase)
                {
                    case WormPhase.Opening:
                        hole.ValueRW.Strength = WormMath.OpenStrength(worm.ValueRO.Age, Settings.OpenTime, Settings.Depth);
                        if (worm.ValueRO.Age >= Settings.OpenTime * 0.5f)
                        {
                            Crawl(entity, hole.ValueRO, ref worm.ValueRW, heads, index);
                        }

                        if (!Leave(ref worm.ValueRW, dead, withdraw) && worm.ValueRO.Age >= Settings.OpenTime)
                        {
                            Enter(ref worm.ValueRW, WormPhase.Open);
                        }

                        break;
                    case WormPhase.Open:
                        Crawl(entity, hole.ValueRO, ref worm.ValueRW, heads, index);
                        LeaveOrHide(entity, hole.ValueRO, ref worm.ValueRW, dead, withdraw);
                        break;
                    case WormPhase.Hiding:
                        Hide(entity, hole.ValueRO, ref worm.ValueRW, dead, withdraw);
                        break;
                    case WormPhase.Withdrawing:
                        Withdraw(hole.ValueRO, ref worm.ValueRW);
                        if (!Leave(ref worm.ValueRW, dead, false) && worm.ValueRO.Emerged <= 0f)
                        {
                            Enter(ref worm.ValueRW, WormPhase.Releasing);
                        }

                        break;
                    case WormPhase.Dissolving:
                        // One interval after the tail's burst, so the last link is gone before the hole lets go.
                        if (worm.ValueRO.Age >= worm.ValueRO.Links * WormMath.BurstInterval(worm.ValueRO.Links, Settings.BurstInterval))
                        {
                            Enter(ref worm.ValueRW, WormPhase.Releasing);
                        }

                        break;
                    case WormPhase.Releasing:
                        WormMath.ReleaseStep(ref hole.ValueRW.Strength, ref worm.ValueRW.StrengthVelocity, DeltaTime, Settings.ReleaseStiffness, Settings.ReleaseDamping);
                        if (WormMath.Settled(hole.ValueRO.Strength, worm.ValueRO.StrengthVelocity))
                        {
                            Commands.DestroyEntity(entity);
                        }

                        break;
                }

                hole.ValueRW.Twist = WormMath.Twist(hole.ValueRO.Strength, Settings.Depth, Settings.Twist);
                if (worm.ValueRO.Phase <= WormPhase.Open)
                {
                    Grow(entity, hole.ValueRO.Position, ref worm.ValueRW);
                }
            }

            // A new link waits in the centre, unseen, until the one ahead of it has come out.
            private void Grow(Entity entity, float2 position, ref WormHole worm)
            {
                while (WormMath.Grows(worm.Emerged, worm.Links, Settings.LinkStep, Settings.MaxLinks))
                {
                    var link = Commands.Instantiate(worm.Links % 2 == 0 ? Settings.LoopPrefab : Settings.BarPrefab);
                    Commands.SetComponent(link, new HealthOwner { Value = entity });
                    Commands.SetComponent(link, new WormLink { Hole = entity, Index = worm.Links });
                    Commands.SetComponent(link, LocalTransform.FromPositionRotationScale(new float3(position, 0f), quaternion.identity, 0f));
                    worm.Links++;
                }
            }

            // Inside the hole the head winds out along the turning spiral. At the rim the spiral
            // stops, and the head sets off the way the spiral ran, leaving a trail the body follows.
            // A worm at its full length stays where it is: going on would pull its tail out of the hole.
            private void Crawl(Entity entity, GridHole hole, ref WormHole worm, NativeArray<float2> heads, int index)
            {
                if (worm.Links >= Settings.MaxLinks && WormMath.LinkTheta(worm.Emerged, worm.Links - 1, Settings.LinkStep) >= 0f)
                {
                    return;
                }

                var end = WormMath.SpiralEnd(Settings.Turns);
                var rim = hole.Radius * Settings.RimFraction;
                var trail = Trails[entity];
                if (worm.Emerged < end)
                {
                    var emerged = math.min(worm.Emerged + Settings.EmergeRate * DeltaTime, end);
                    worm.Spin += WormMath.SpinFor(emerged - worm.Emerged, Settings.Spin, Settings.EmergeRate);
                    worm.Emerged = emerged;
                    if (worm.Emerged < end)
                    {
                        return;
                    }

                    // Out at the rim: the trail starts here, and the head takes its first step at once,
                    // so a link past the rim always has a trail to lie along.
                    var exit = hole.Position + WormMath.SpiralPoint(end, rim, Settings.Turns, worm.Spin, out worm.Heading);
                    trail.Add(new WormTrail { Position = exit, Distance = 0f });
                }

                var last = trail[trail.Length - 1];
                var steer = WormMath.Avoid(last.Position, HeadBounds, LookAhead, heads, index, Settings.HoleRadius);
                if (math.lengthsq(steer) > 1e-6f)
                {
                    worm.Heading = WormMath.TurnToward(worm.Heading, math.atan2(steer.y, steer.x), Settings.TurnRate * DeltaTime);
                }

                // The weave comes in from nothing, so the head leaves the rim the way the spiral ran.
                var weave = math.saturate(last.Distance / (WeaveRampLinks * Settings.LinkStep * rim));
                var heading = worm.Heading + weave * Settings.WeaveAmplitude * math.sin(Settings.WeaveFrequency * worm.Clock);
                var step = Settings.Speed * DeltaTime;
                if (trail.Length > 1)
                {
                    var travel = last.Position - trail[trail.Length - 2].Position;
                    if (math.lengthsq(travel) > 1e-8f)
                    {
                        heading = WormMath.TurnToward(math.atan2(travel.y, travel.x), heading, MaxBendPerLink * step / (Settings.LinkStep * rim));
                    }
                }

                math.sincos(heading, out var sin, out var cos);
                // Held in the field, but never pulled in: a hole by the edge can put its rim outside,
                // and a jump inward would part the head from the link behind it.
                var position = math.clamp(last.Position + new float2(cos, sin) * step, math.min(-HeadBounds, last.Position), math.max(HeadBounds, last.Position));
                var moved = math.distance(position, last.Position);
                heads[index] = position;
                if (moved < 1e-6f)
                {
                    return;
                }

                // As far as it went, so links don't bunch up where an edge holds the head back.
                trail.Add(new WormTrail { Position = position, Distance = last.Distance + moved });
                worm.Emerged += moved / rim;
            }

            // Back the way it came: the head runs back along its trail and the spiral, winding the
            // other way, and the links behind it go into the centre.
            private void Withdraw(GridHole hole, ref WormHole worm)
            {
                var end = WormMath.SpiralEnd(Settings.Turns);
                var rim = hole.Radius * Settings.RimFraction;
                var emerged = math.max(worm.Emerged - Settings.WithdrawSpeed / rim * DeltaTime, 0f);
                worm.Spin -= WormMath.SpinFor(math.min(worm.Emerged, end) - math.min(emerged, end), Settings.Spin, Settings.EmergeRate);
                worm.Emerged = emerged;
            }

            // Shot down or its wave over, it leaves; with a shockwave coming, it hides.
            private void LeaveOrHide(Entity entity, GridHole hole, ref WormHole worm, bool dead, bool withdraw)
            {
                if (!Leave(ref worm, dead, withdraw) && WaveComing(entity, hole, worm))
                {
                    Enter(ref worm, WormPhase.Hiding);
                }
            }

            // Its links sink for HideTime, then go at once (the link job drops every link past the
            // worm's count). It stays down at least a step after, so no old link is left to mix with
            // the new ones, and until the ring has passed the hole.
            private void Hide(Entity entity, GridHole hole, ref WormHole worm, bool dead, bool withdraw)
            {
                if (Leave(ref worm, dead, withdraw) || worm.Age < Settings.HideTime)
                {
                    return;
                }

                if (worm.Links > 0)
                {
                    StartOver(entity, hole.Position, ref worm);
                }
                else if (WavePassed(hole))
                {
                    Enter(ref worm, WormPhase.Open);
                }
            }

            // A wave's ring is about to reach some part of the worm, or has reached it.
            private bool WaveComing(Entity entity, GridHole hole, in WormHole worm)
            {
                if (WavePassed(hole))
                {
                    return false;
                }

                var end = WormMath.SpiralEnd(Settings.Turns);
                var rim = hole.Radius * Settings.RimFraction;
                var tail = (WormMath.LinkTheta(worm.Emerged, worm.Links - 1, Settings.LinkStep) - end) * rim;
                var nearest = WormMath.Nearest(wave.Origin, hole.Position, rim, Trails[entity].AsNativeArray(), tail);
                return nearest - wave.Radius <= Settings.LinkRadius + Settings.HideLead;
            }

            // The ring is past the whole hole, or the wave is over.
            private bool WavePassed(GridHole hole)
            {
                return !wave.Active || math.distance(hole.Position, wave.Origin) < wave.Radius - hole.Radius;
            }

            // Back to how it was as it first came out: no links, no trail, the spiral turned so the
            // head comes out facing into the field again.
            private void StartOver(Entity entity, float2 position, ref WormHole worm)
            {
                Trails[entity].Clear();
                var inward = math.atan2(-position.y, -position.x) + Spawners.GetRefRW(Spawner).ValueRW.Random.NextFloat(-ExitSpread, ExitSpread);
                worm.Spin = WormMath.StartSpin(inward, Settings.Turns, Settings.Spin, Settings.EmergeRate);
                worm.Emerged = 0f;
                worm.Links = 0;
                worm.Clock = 0f;
                worm.Heading = 0f;
            }

            // Out of health. As it starts to burst, it leaves its pickup.
            private bool ShotDown(Entity entity, float2 position, WormPhase phase)
            {
                var dead = Health.HasComponent(entity) && Health[entity].Value <= 0;
                if (dead && phase < WormPhase.Dissolving)
                {
                    DropPickup(position);
                }

                return dead;
            }

            // A heart or a power-up, at even odds with the enemies' pity rules applied (DropPity.Chances):
            // the drop always comes unless the board holds the most pickups allowed, so only the
            // heart's share of the two decides which.
            private void DropPickup(float2 position)
            {
                if (Rules.MaxPickups > 0 && OnBoard.Value >= Rules.MaxPickups)
                {
                    return;
                }

                var state = GameStates[GameState];
                var needs = DropSystem.Needs(Player, Health, Levels, LevelStats, state, Rules.PowerPaceRounds);
                var chances = DropPity.Chances(0.5f, 0.5f, needs.x, needs.y, state, Rules);
                var heartShare = chances.x / math.max(chances.x + chances.y, 1e-6f);
                var heart = Spawners.GetRefRW(Spawner).ValueRW.Random.NextFloat() < heartShare;
                var powerReady = state.ElapsedSeconds >= state.NextPowerDropAt && Settings.PowerPickup != Entity.Null;
                var prefab = !powerReady || (heart && Settings.HealthPickup != Entity.Null) ? Settings.HealthPickup : Settings.PowerPickup;
                if (prefab == Entity.Null || !Transforms.HasComponent(prefab))
                {
                    return;
                }

                PickupsOnBoard.TryTake(OnBoard, Rules.MaxPickups);
                var game = GameStates.GetRefRW(GameState);
                game.ValueRW.WormDropsThisStep++;
                if (prefab == Settings.PowerPickup)
                {
                    game.ValueRW.NextPowerDropAt = state.ElapsedSeconds + Rules.PowerDropCooldown;
                }

                var transform = Transforms[prefab];
                transform.Position.xy = position;
                Commands.SetComponent(Commands.Instantiate(prefab), transform);
            }

            // Worms still coming out, crawling or hiding: not those withdrawing, bursting or gone.
            private int Alive()
            {
                var alive = 0;
                foreach (var hole in Holes)
                {
                    alive += Worms[hole].Phase <= WormPhase.Hiding ? 1 : 0;
                }

                return alive;
            }

            // Shot down, it bursts; once its wave is over, it goes back down. True when it went either way.
            private static bool Leave(ref WormHole worm, bool dead, bool withdraw)
            {
                if (dead)
                {
                    Enter(ref worm, WormPhase.Dissolving);
                    return true;
                }

                if (withdraw)
                {
                    Enter(ref worm, WormPhase.Withdrawing);
                    return true;
                }

                return false;
            }

            private static void Enter(ref WormHole worm, WormPhase phase)
            {
                worm.Phase = phase;
                worm.Age = 0f;
            }

            // A wave keeps its worms up to its count, which rises as it goes on, and makes up a
            // missing one after an interval, which shortens as it goes on.
            private void Spawn(NativeArray<float2> holes)
            {
                var spawner = Spawners.GetRefRW(Spawner);
                var cycle = spawner.ValueRO.Cycle;
                if (GameStates[GameState].RoundsCleared < Settings.FirstRound || cycle < 0f || cycle >= Settings.WaveDuration || wave.Active)
                {
                    return;
                }

                var progress = cycle / Settings.WaveDuration;
                var interval = WormMath.WaveInterval(progress, Settings.FirstInterval, Settings.LastInterval);
                if (Alive() >= WormMath.WaveWorms(progress, Settings.FirstWorms, Settings.LastWorms))
                {
                    spawner.ValueRW.Timer = interval;
                    return;
                }

                spawner.ValueRW.Timer -= DeltaTime;
                if (spawner.ValueRO.Timer > 0f)
                {
                    return;
                }

                spawner.ValueRW.Timer = interval;
                var player = Transforms.HasComponent(Player) ? Transforms[Player].Position.xy : new float2(float.MaxValue);
                if (!WormMath.TryPlace(ref spawner.ValueRW.Random, HoleMin, HoleMax, holes, Settings.Separation, player, Settings.PlayerClearance, out var position))
                {
                    // No room this time (the field is tight for five): look again soon.
                    spawner.ValueRW.Timer = math.min(interval, PlaceRetry);
                    return;
                }

                // Turned so the head comes out facing into the field, not at the edge the hole is near.
                var inward = math.atan2(-position.y, -position.x) + spawner.ValueRW.Random.NextFloat(-ExitSpread, ExitSpread);
                var spin = WormMath.StartSpin(inward, Settings.Turns, Settings.Spin, Settings.EmergeRate);
                var hole = Commands.CreateEntity();
                Commands.AddComponent(hole, new GridHole { Position = position, Radius = Settings.HoleRadius });
                Commands.AddComponent(hole, new WormHole { Phase = WormPhase.Opening, Spin = spin });
                Commands.AddBuffer<WormTrail>(hole);
                Commands.AddComponent(hole, new Health { Value = Settings.Health, Max = Settings.Health });
                Commands.AddComponent(hole, new ScoreValue { Value = Settings.Score });
            }
        }

        [BurstCompile]
        [WithPresent(typeof(Dead))]
        private partial struct LinkJob : IJobEntity
        {
            public WormSettings Settings;
            [ReadOnly] public ComponentLookup<GridHole> GridHoles;
            [ReadOnly] public ComponentLookup<WormHole> Worms;
            [ReadOnly] public BufferLookup<WormTrail> Trails;
            [ReadOnly] public ComponentLookup<Explosion> Explosions;
            public BufferLookup<ExplosionEvent> Events;
            [ReadOnly] public ComponentLookup<DeathScar> Scars;
            public BufferLookup<ScarMark> ScarMarks;
            public Entity Effects;

            private void Execute(Entity entity, ref LocalTransform transform, ref CircleCollider collider, in WormLink link, EnabledRefRW<Dead> dead)
            {
                if (dead.ValueRO)
                {
                    return;
                }

                if (!Worms.HasComponent(link.Hole))
                {
                    dead.ValueRW = true;
                    return;
                }

                var worm = Worms[link.Hole];
                if (link.Index >= worm.Links)
                {
                    // The worm started over without it.
                    dead.ValueRW = true;
                    return;
                }

                var hole = GridHoles[link.Hole];
                var end = WormMath.SpiralEnd(Settings.Turns);
                var rim = hole.Radius * Settings.RimFraction;
                var theta = WormMath.LinkTheta(worm.Emerged, link.Index, Settings.LinkStep);
                float heading;
                float scale;
                if (theta <= end)
                {
                    transform.Position.xy = hole.Position + WormMath.SpiralPoint(math.max(theta, 0f), rim, Settings.Turns, worm.Spin, out heading);
                    scale = WormMath.LinkScale(theta, Settings.Turns, Settings.LinkScale);
                }
                else
                {
                    transform.Position.xy = WormMath.TrailPoint(Trails[link.Hole].AsNativeArray(), (theta - end) * rim, out heading);
                    scale = Settings.LinkScale;
                }

                // Back down in the hole for good.
                if (worm.Phase == WormPhase.Withdrawing && theta < 0f)
                {
                    dead.ValueRW = true;
                    return;
                }

                if (worm.Phase == WormPhase.Hiding)
                {
                    scale *= 1f - math.saturate(worm.Age / Settings.HideTime);
                }

                transform.Rotation = quaternion.RotateZ(heading);
                transform.Scale = scale;
                collider.Radius = Settings.LinkRadius * scale / Settings.LinkScale;

                // Head first, back down the chain toward the hole. Links still inside it go without a burst.
                if (worm.Phase >= WormPhase.Dissolving && worm.Age >= link.Index * WormMath.BurstInterval(worm.Links, Settings.BurstInterval))
                {
                    dead.ValueRW = true;
                    if (scale > 0f)
                    {
                        Burst(entity, transform);
                    }
                }
            }

            // Its explosion, and its outline left on the grid as a killed enemy's is.
            private void Burst(Entity entity, in LocalTransform transform)
            {
                if (Explosions.HasComponent(entity) && Events.HasBuffer(Effects))
                {
                    Events[Effects].Add(new ExplosionEvent { Position = transform.Position.xy, Explosion = Explosions[entity] });
                }

                if (Scars.HasComponent(entity) && ScarMarks.HasBuffer(Effects))
                {
                    ScarMark.Post(ScarMarks[Effects], Scars[entity], transform);
                }
            }
        }
    }
}
