using BachAta.Bosses;
using BachAta.Effects;
using BachAta.Looms;
using BachAta.Player;
using BachAta.Rules;
using BachAta.Simulation;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Combat
{
    /// <summary>
    /// Circle-vs-circle collision on a uniform spatial hash. Targets (enemies, a few dozen) are hashed;
    /// bullets (thousands) each read the 3x3 cells around them in parallel. Hits are queued and applied
    /// by one job, so no two threads ever write the same entity and every kill scores exactly once.
    /// The player's <see cref="Shield"/>, while it holds points, is met first: enemy bullets and
    /// bodies inside its radius hit it instead of the ship.
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(GameplaySystemGroup))]
    [UpdateAfter(typeof(MovementSystem))]
    public partial struct CollisionSystem : ISystem
    {
        // At least twice the largest hitbox radius, so any overlap lies within the 3x3 neighbourhood.
        internal const float CellSize = 2f;

        // Ramming kills standalone enemies outright. Boss parts survive contact with the bare ship.
        private const int RamDamage = 1_000_000;

        private EntityQuery enemyQuery;
        private EntityQuery foldQuery;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            foldQuery = SystemAPI.QueryBuilder().WithAll<LoomFold>().Build();
            enemyQuery = SystemAPI.QueryBuilder()
                .WithAll<EnemyTag, LocalTransform, CircleCollider>()
                .WithNone<BossForming>()
                .WithDisabled<Dead>()
                .Build();
            state.RequireForUpdate<GameState>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            // Unfiltered count: an upper bound for capacity that needs no sync on the Dead bits.
            var hasArm = SystemAPI.TryGetSingletonEntity<BossArm>(out var boss);
            var capacity = math.max(1, enemyQuery.CalculateEntityCountWithoutFiltering() + (hasArm ? 1 : 0));
            var grid = new NativeParallelMultiHashMap<int, Target>(capacity, state.WorldUpdateAllocator);
            var hits = new NativeQueue<Hit>(state.WorldUpdateAllocator);

            SystemAPI.TryGetSingletonEntity<PlayerTag>(out var player);
            var transforms = SystemAPI.GetComponentLookup<LocalTransform>(true);
            var colliders = SystemAPI.GetComponentLookup<CircleCollider>(true);
            var invulnerability = SystemAPI.GetComponentLookup<Invulnerability>(true);
            var shields = SystemAPI.GetComponentLookup<Shield>(true);

            var guard = hasArm ? new GuardJob { Grid = grid }.Schedule(state.Dependency) : state.Dependency;
            var hashed = new HashTargetsJob { Grid = grid.AsParallelWriter() }
                .ScheduleParallel(enemyQuery, guard);

            var playerBullets = new PlayerBulletsJob { Grid = grid, Hits = hits.AsParallelWriter() }
                .ScheduleParallel(hashed);

            // The player is read once per step here, not once per enemy bullet in the jobs below.
            var playerSnapshot = new NativeReference<PlayerSnapshot>(state.WorldUpdateAllocator);
            var resolved = new ResolvePlayerJob
            {
                Player = player,
                Transforms = transforms,
                Colliders = colliders,
                Invulnerability = invulnerability,
                Shields = shields,
                Snapshot = playerSnapshot,
            }.Schedule(state.Dependency);

            // Chained, not concurrent: both bullet jobs write Dead bits, and job safety is per component type.
            var enemyBullets = new EnemyBulletsJob { Player = playerSnapshot, Hits = hits.AsParallelWriter() }
                .ScheduleParallel(JobHandle.CombineDependencies(playerBullets, resolved));

            var rams = new EnemyRamJob { Player = playerSnapshot, Hits = hits.AsParallelWriter() }
                .ScheduleParallel(enemyBullets);

            SystemAPI.TryGetSingleton<Stress>(out var stress);
            SystemAPI.TryGetSingleton<WinRules>(out var rules);
            state.Dependency = new ApplyHitsJob
            {
                Boss = boss,
                Arms = SystemAPI.GetComponentLookup<BossArm>(),
                Specials = SystemAPI.GetComponentLookup<BossSpecial>(),
                // Only entity IDs are needed here. Check the Dead bits after the shots land.
                Diamonds = foldQuery.ToEntityArray(state.WorldUpdateAllocator),
                Folds = SystemAPI.GetComponentLookup<LoomFold>(),
                Snapshot = playerSnapshot,
                ScoreBonusPerRound = rules.ScoreBonusPerRound,
                ScoreStep = rules.ScoreStep,
                Hits = hits,
                ResolveDamage = !stress.IsActive,
                Health = SystemAPI.GetComponentLookup<Health>(),
                Owners = SystemAPI.GetComponentLookup<HealthOwner>(true),
                Dead = SystemAPI.GetComponentLookup<Dead>(),
                Scores = SystemAPI.GetComponentLookup<ScoreValue>(true),
                Invulnerability = SystemAPI.GetComponentLookup<Invulnerability>(),
                GameState = SystemAPI.GetComponentLookup<GameState>(),
                GameStateEntity = SystemAPI.GetSingletonEntity<GameState>(),
                Explosions = SystemAPI.GetComponentLookup<Explosion>(true),
                Transforms = transforms,
                Events = SystemAPI.GetBufferLookup<ExplosionEvent>(),
                Popups = SystemAPI.GetBufferLookup<ScorePopup>(),
                Scars = SystemAPI.GetComponentLookup<DeathScar>(true),
                ScarMarks = SystemAPI.GetBufferLookup<ScarMark>(),
                Effects = SystemAPI.TryGetSingletonEntity<ScreenShake>(out var effects) ? effects : Entity.Null,
                Player = player,
                Shields = SystemAPI.GetComponentLookup<Shield>(),
                ShieldScars = SystemAPI.GetComponentLookup<ShieldScar>(true),
            }.Schedule(rams);
        }

        internal static int CellKey(int2 cell)
        {
            return (int)math.hash(cell);
        }

        internal static int2 CellOf(float2 position)
        {
            return (int2)math.floor(position / CellSize);
        }

        private static bool Within(float2 a, float2 b, float reach)
        {
            return math.distancesq(a, b) <= reach * reach;
        }

        private struct Target
        {
            public Entity Entity;
            public float2 Position;
            public float Radius;
        }

        /// <summary>
        /// The player as this step's collision target: <see cref="Valid"/> is false when absent or
        /// invulnerable, <see cref="Shielded"/> while its shield holds points (invulnerable or not).
        /// </summary>
        private struct PlayerSnapshot
        {
            public bool Valid;
            public bool Shielded;
            public float ShieldRadius;
            public Target Target;

            public readonly bool InPlay => Valid || Shielded;
        }

        /// <summary>Reads the player through lookups inside a job, so nothing waits on the main thread.</summary>
        [BurstCompile]
        private struct ResolvePlayerJob : IJob
        {
            public Entity Player;
            [ReadOnly] public ComponentLookup<LocalTransform> Transforms;
            [ReadOnly] public ComponentLookup<CircleCollider> Colliders;
            [ReadOnly] public ComponentLookup<Invulnerability> Invulnerability;
            [ReadOnly] public ComponentLookup<Shield> Shields;
            public NativeReference<PlayerSnapshot> Snapshot;

            public void Execute()
            {
                if (!Transforms.HasComponent(Player) || !Colliders.HasComponent(Player))
                {
                    Snapshot.Value = default;
                    return;
                }

                // Invulnerable players are ghosts: bullets and enemy bodies pass through the ship,
                // nothing is spent. A shield still takes what reaches it.
                var ghost = Invulnerability.HasComponent(Player) && Invulnerability[Player].Remaining > 0f;
                var shielded = Shields.HasComponent(Player) && Shields[Player].Points > 0;
                Snapshot.Value = new PlayerSnapshot
                {
                    Valid = !ghost,
                    Shielded = shielded,
                    ShieldRadius = shielded ? Shields[Player].Radius : 0f,
                    Target = new Target
                    {
                        Entity = Player,
                        Position = Transforms[Player].Position.xy,
                        Radius = Colliders[Player].Radius,
                    },
                };
            }
        }

        [BurstCompile]
        private partial struct GuardJob : IJobEntity
        {
            public NativeParallelMultiHashMap<int, Target> Grid;

            private void Execute(in BossArm arm)
            {
                if (arm.Active && arm.Intent == ArmIntent.Guard)
                {
                    // A second hitbox for the same projector: intercepts still cost it health.
                    Grid.Add(CellKey(CellOf(arm.Target)), new Target
                    {
                        Entity = arm.Owner,
                        Position = arm.Target,
                        Radius = arm.Action.Radius,
                    });
                }
            }
        }

        [BurstCompile]
        private partial struct HashTargetsJob : IJobEntity
        {
            public NativeParallelMultiHashMap<int, Target>.ParallelWriter Grid;

            private void Execute(Entity entity, in LocalTransform transform, in CircleCollider collider)
            {
                // A worm link can exist below the surface before it has a hitbox.
                if (collider.Radius <= 0f)
                {
                    return;
                }

                var position = transform.Position.xy;
                Grid.Add(CellKey(CellOf(position)), new Target { Entity = entity, Position = position, Radius = collider.Radius });
            }
        }

        [BurstCompile]
        [WithAll(typeof(PlayerBulletTag))]
        // An EnabledRefRW<Dead> parameter alone would match only entities where Dead is already enabled.
        [WithPresent(typeof(Dead))]
        private partial struct PlayerBulletsJob : IJobEntity
        {
            [ReadOnly] public NativeParallelMultiHashMap<int, Target> Grid;
            public NativeQueue<Hit>.ParallelWriter Hits;

            private void Execute(in LocalTransform transform, in CircleCollider collider, in ContactDamage damage, EnabledRefRW<Dead> dead)
            {
                if (dead.ValueRO || !TryFindTarget(transform.Position.xy, collider.Radius, out var target))
                {
                    return;
                }

                Hits.Enqueue(new Hit { Target = target, Damage = damage.Value, Position = transform.Position.xy });
                dead.ValueRW = true;
            }

            // Any overlap lies in the bullet's own cell or one of its 8 neighbours (CellSize >= 2x radius).
            private bool TryFindTarget(float2 position, float radius, out Entity target)
            {
                var cell = CellOf(position);
                for (var y = -1; y <= 1; y++)
                {
                    for (var x = -1; x <= 1; x++)
                    {
                        if (TryFindInCell(CellKey(cell + new int2(x, y)), position, radius, out target))
                        {
                            return true;
                        }
                    }
                }

                target = Entity.Null;
                return false;
            }

            private bool TryFindInCell(int key, float2 position, float radius, out Entity target)
            {
                target = Entity.Null;
                if (!Grid.TryGetFirstValue(key, out var candidate, out var iterator))
                {
                    return false;
                }

                do
                {
                    var reach = candidate.Radius + radius;
                    if (math.distancesq(candidate.Position, position) <= reach * reach)
                    {
                        target = candidate.Entity;
                        return true;
                    }
                }
                while (Grid.TryGetNextValue(out candidate, ref iterator));

                return false;
            }
        }

        [BurstCompile]
        [WithAll(typeof(EnemyBulletTag))]
        [WithPresent(typeof(Dead))]
        private partial struct EnemyBulletsJob : IJobEntity, IJobEntityChunkBeginEnd
        {
            [ReadOnly] public NativeReference<PlayerSnapshot> Player;
            public NativeQueue<Hit>.ParallelWriter Hits;

            // No hittable player: skip whole chunks instead of visiting every bullet.
            public bool OnChunkBegin(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                return Player.Value.InPlay;
            }

            public void OnChunkEnd(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask, bool chunkWasExecuted)
            {
            }

            private void Execute(in LocalTransform transform, in CircleCollider collider, in ContactDamage damage, EnabledRefRW<Dead> dead)
            {
                if (dead.ValueRO)
                {
                    return;
                }

                var player = Player.Value;
                var position = transform.Position.xy;
                if (player.Shielded && Within(player.Target.Position, position, player.ShieldRadius + collider.Radius))
                {
                    Hits.Enqueue(new Hit { Target = player.Target.Entity, Damage = 1, Position = position, Kind = HitKind.ShieldBullet });
                    dead.ValueRW = true;
                    return;
                }

                if (player.Valid && Within(player.Target.Position, position, player.Target.Radius + collider.Radius))
                {
                    Hits.Enqueue(new Hit { Target = player.Target.Entity, Damage = damage.Value, Position = position });
                    dead.ValueRW = true;
                }
            }
        }

        [BurstCompile]
        [WithAll(typeof(EnemyTag))]
        [WithNone(typeof(BossForming))]
        [WithDisabled(typeof(Dead))]
        private partial struct EnemyRamJob : IJobEntity, IJobEntityChunkBeginEnd
        {
            [ReadOnly] public NativeReference<PlayerSnapshot> Player;
            public NativeQueue<Hit>.ParallelWriter Hits;
            private bool boss;

            public bool OnChunkBegin(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
            {
                boss = chunk.Has<BossPart>();
                return Player.Value.InPlay;
            }

            public void OnChunkEnd(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask, bool chunkWasExecuted)
            {
            }

            private void Execute(Entity entity, in LocalTransform transform, in CircleCollider collider, in ContactDamage damage)
            {
                if (collider.Radius <= 0f)
                {
                    return;
                }

                var player = Player.Value;
                var position = transform.Position.xy;
                if (player.Shielded && Within(player.Target.Position, position, player.ShieldRadius + collider.Radius))
                {
                    Hits.Enqueue(new Hit { Target = entity, Position = position, Kind = HitKind.ShieldRam });
                    return;
                }

                if (player.Valid && Within(player.Target.Position, position, player.Target.Radius + collider.Radius))
                {
                    Hits.Enqueue(new Hit { Target = player.Target.Entity, Damage = damage.Value, Position = player.Target.Position });
                    if (!boss)
                    {
                        Hits.Enqueue(new Hit { Target = entity, Damage = RamDamage, Position = position });
                    }
                }
            }
        }

        [BurstCompile]
        private struct ApplyHitsJob : IJob
        {
            public Entity Boss;
            public ComponentLookup<BossArm> Arms;
            public ComponentLookup<BossSpecial> Specials;
            [ReadOnly] public NativeArray<Entity> Diamonds;
            public ComponentLookup<LoomFold> Folds;
            [ReadOnly] public NativeReference<PlayerSnapshot> Snapshot;
            public NativeQueue<Hit> Hits;
            public bool ResolveDamage;
            public float ScoreBonusPerRound;
            public int ScoreStep;
            public ComponentLookup<Health> Health;
            [ReadOnly] public ComponentLookup<HealthOwner> Owners;
            public ComponentLookup<Dead> Dead;
            [ReadOnly] public ComponentLookup<ScoreValue> Scores;
            public ComponentLookup<Invulnerability> Invulnerability;
            public ComponentLookup<GameState> GameState;
            public Entity GameStateEntity;
            [ReadOnly] public ComponentLookup<Explosion> Explosions;
            [ReadOnly] public ComponentLookup<LocalTransform> Transforms;
            public BufferLookup<ExplosionEvent> Events;
            public BufferLookup<ScorePopup> Popups;
            [ReadOnly] public ComponentLookup<DeathScar> Scars;
            public BufferLookup<ScarMark> ScarMarks;
            public Entity Effects;
            public Entity Player;
            public ComponentLookup<Shield> Shields;
            [ReadOnly] public ComponentLookup<ShieldScar> ShieldScars;

            public void Execute()
            {
                // Stress mode: every overlap was still found and every hitting bullet marked dead;
                // only the outcome is skipped, so nothing dies and the load stays steady.
                var gameState = GameState.GetRefRW(GameStateEntity);
                if (!ResolveDamage)
                {
                    // Survived for free, so the run no longer counts, even once damage is back on.
                    gameState.ValueRW.Assisted = true;
                    Hits.Clear();
                    return;
                }

                while (Hits.TryDequeue(out var hit))
                {
                    Apply(hit, gameState);
                }

                if (Boss != Entity.Null)
                {
                    ResolveArm(ref Arms.GetRefRW(Boss).ValueRW, gameState);
                    if (Specials.HasComponent(Boss))
                    {
                        ResolveSpecial(ref Specials.GetRefRW(Boss).ValueRW, gameState);
                    }
                }

                // A shot on the crossing tick releases just that diamond's side before contact.
                foreach (var diamond in Diamonds)
                {
                    if (!Dead.IsComponentEnabled(diamond) && CrossFold(Folds[diamond], gameState))
                    {
                        SpendPass();
                        break;
                    }
                }
            }

            private void ResolveSpecial(ref BossSpecial special, RefRW<GameState> gameState)
            {
                if (special.Kind == SpecialKind.None || special.Spent)
                {
                    return;
                }

                // Shots resolve first. A destroyed tentacle releases only its side of the gate.
                for (var i = 0; i < special.Mounts.Length; i++)
                {
                    var mount = special.Mounts[i];
                    if (!Dead.HasComponent(mount.Part) || Dead.IsComponentEnabled(mount.Part))
                    {
                        mount.Part = Entity.Null;
                        special.Mounts[i] = mount;
                    }
                }

                var player = Snapshot.Value;
                var position = player.Target.Position;
                if (player.Shielded && special.Touches(position, player.ShieldRadius) && SpendShield(1, gameState) > 0)
                {
                    special.Spent = true;
                }
                else if (player.Valid && special.Touches(position, player.Target.Radius))
                {
                    DamageTarget(new Hit { Target = Player, Damage = 1, Position = position }, gameState);
                    special.Spent = true;
                }
            }

            private void ResolveArm(ref BossArm arm, RefRW<GameState> gameState)
            {
                if (arm.Intent == ArmIntent.None)
                {
                    return;
                }

                if (!Dead.HasComponent(arm.Owner) || Dead.IsComponentEnabled(arm.Owner))
                {
                    arm.Cancel(arm.Retract);
                    return;
                }

                var player = Snapshot.Value;
                var position = player.Target.Position;
                if (player.Shielded && arm.Touches(position, player.ShieldRadius) && SpendShield(1, gameState) > 0)
                {
                    arm.Spent = true;
                }
                else if (player.Valid && arm.Touches(position, player.Target.Radius))
                {
                    DamageTarget(new Hit { Target = Player, Damage = 1, Position = position }, gameState);
                    arm.Spent = true;
                }
            }

            private void SpendPass()
            {
                // One hit per sweep, even if a large shield reaches both diamonds.
                foreach (var diamond in Diamonds)
                {
                    if (!Dead.IsComponentEnabled(diamond))
                    {
                        Folds.GetRefRW(diamond).ValueRW.Spent = true;
                    }
                }
            }

            private bool CrossFold(in LoomFold fold, RefRW<GameState> gameState)
            {
                var player = Snapshot.Value;
                var position = player.Target.Position;
                if (player.Shielded && fold.Touches(position, player.ShieldRadius) && SpendShield(1, gameState) > 0)
                {
                    return true;
                }

                if (!player.Valid || !fold.Touches(position, player.Target.Radius))
                {
                    return false;
                }

                DamageTarget(new Hit { Target = Player, Damage = 1, Position = position }, gameState);
                return true;
            }

            private void Apply(Hit hit, RefRW<GameState> gameState)
            {
                if (hit.Kind == HitKind.ShieldBullet)
                {
                    SpendShield(1, gameState);
                    return;
                }

                if (hit.Kind == HitKind.ShieldRam)
                {
                    RamShield(hit, gameState);
                    return;
                }

                if (Owners.HasComponent(hit.Target))
                {
                    ApplyToOwner(hit, Owners[hit.Target].Value, gameState);
                    return;
                }

                DamageTarget(hit, gameState);
            }

            private void DamageTarget(Hit hit, RefRW<GameState> gameState)
            {
                var target = hit.Target;
                if (!Health.HasComponent(target) || IsImmune(target))
                {
                    return;
                }

                var health = Health.GetRefRW(target);
                if (target == Player && hit.Damage > 0 && health.ValueRO.Value > 0)
                {
                    gameState.ValueRW.PlayerHits++;
                }

                health.ValueRW.Value -= hit.Damage;
                if (health.ValueRO.Value > 0)
                {
                    Spark(hit);
                    if (Dead.HasComponent(target))
                    {
                        gameState.ValueRW.EnemyHits++;
                    }

                    return;
                }

                // No Dead tag (the player): PlayerLifeSystem owns that death and its burst.
                if (!Dead.HasComponent(target))
                {
                    return;
                }

                Dead.SetComponentEnabled(target, true);
                Explode(target);
                if (Scores.HasComponent(target))
                {
                    Score(Scores[target], Transforms[target].Position.xy, gameState);
                }
            }

            // A part's hit lands on its owner (a worm's link on the worm), whose own system plays
            // the death out, so here it is only damage, sparks and the score. A ram kills a lone
            // enemy outright but not a body of many parts: it only hurts the player.
            private void ApplyToOwner(Hit hit, Entity owner, RefRW<GameState> gameState)
            {
                if (hit.Damage >= RamDamage || !Health.HasComponent(owner) || Health[owner].Value <= 0)
                {
                    return;
                }

                var health = Health.GetRefRW(owner);
                health.ValueRW.Value -= hit.Damage;
                Spark(hit);
                if (health.ValueRO.Value > 0)
                {
                    gameState.ValueRW.EnemyHits++;
                    return;
                }

                Score(Scores.HasComponent(owner) ? Scores[owner] : default, hit.Position, gameState);
            }

            // An enemy body against the shield: each side loses what they hold in common, the
            // shield its points and the enemy (or the body it is part of) as much health, which
            // kills it when the shield held as much.
            private void RamShield(Hit hit, RefRW<GameState> gameState)
            {
                var body = Owners.HasComponent(hit.Target) ? Owners[hit.Target].Value : hit.Target;
                if (!Health.HasComponent(body) || (Dead.HasComponent(body) && Dead.IsComponentEnabled(body)))
                {
                    return;
                }

                var spent = SpendShield(Health[body].Value, gameState);
                if (spent > 0)
                {
                    Apply(new Hit { Target = hit.Target, Damage = spent, Position = hit.Position }, gameState);
                }
            }

            // Takes up to that many points off the shield (what it has, at most) and returns how many
            // it took; a hit leaves the shield's outline on the grid, at most once a ScarInterval.
            private int SpendShield(int points, RefRW<GameState> gameState)
            {
                if (!Shields.HasComponent(Player))
                {
                    return 0;
                }

                var shield = Shields.GetRefRW(Player);
                var spent = ShieldMath.Spend(ref shield.ValueRW, points);
                if (spent <= 0)
                {
                    return 0;
                }

                var now = gameState.ValueRO.ElapsedSeconds;
                shield.ValueRW.LastHitAt = now;

                // Run dry: ShieldBreakSystem leaves its outlines, growing, where the ship was.
                if (shield.ValueRO.Level == 0 && Transforms.HasComponent(Player))
                {
                    shield.ValueRW.BrokeAt = now;
                    shield.ValueRW.BrokeWhere = Transforms[Player].Position.xy;
                    shield.ValueRW.BrokeRotation = Transforms[Player].Rotation;
                    shield.ValueRW.BreakScarsLeft = shield.ValueRO.BreakScars;
                }

                if (now >= shield.ValueRO.NextScarAt && ShieldScars.HasComponent(Player) && Transforms.HasComponent(Player) && ScarMarks.HasBuffer(Effects))
                {
                    shield.ValueRW.NextScarAt = now + shield.ValueRO.ScarInterval;
                    var scar = ShieldScars[Player];
                    var transform = Transforms[Player];
                    transform.Scale = shield.ValueRO.Size;
                    ScarMark.Post(ScarMarks[Effects], new DeathScar { Shape = scar.Shape, Color = scar.Color }, transform);
                }

                return spent;
            }

            private void Score(in ScoreValue award, float2 position, RefRW<GameState> gameState)
            {
                var score = WinConditions.KillScore(award.Value, gameState.ValueRO.RoundsCleared, ScoreBonusPerRound, ScoreStep);
                gameState.ValueRW.Score += score;
                gameState.ValueRW.Kills++;
                if (Popups.HasBuffer(Effects))
                {
                    ScorePopup.Post(Popups[Effects], position, score, award.Popup);
                }
            }

            // Kills only: a culled enemy leaves quietly, and stress mode resolves no hits at all.
            private void Explode(Entity target)
            {
                if (Explosions.HasComponent(target) && Events.HasBuffer(Effects))
                {
                    Events[Effects].Add(new ExplosionEvent { Position = Transforms[target].Position.xy, Explosion = Explosions[target] });
                }

                if (Scars.HasComponent(target) && ScarMarks.HasBuffer(Effects))
                {
                    ScarMark.Post(ScarMarks[Effects], Scars[target], Transforms[target]);
                }
            }

            // A hit that doesn't kill: a few of the target's sparks where the bullet landed.
            private void Spark(Hit hit)
            {
                if (Explosions.HasComponent(hit.Target) && Events.HasBuffer(Effects) && Explosions[hit.Target].HitSparkCount > 0)
                {
                    Events[Effects].Add(new ExplosionEvent { Position = hit.Position, Explosion = Explosions[hit.Target].Hit() });
                }
            }

            // Already dead (killed earlier in this queue), or inside i-frames. A hit that lands on a
            // vulnerable target starts its i-frames, so a second hit in the same step is absorbed.
            private bool IsImmune(Entity target)
            {
                if (Dead.HasComponent(target) && Dead.IsComponentEnabled(target))
                {
                    return true;
                }

                if (!Invulnerability.HasComponent(target))
                {
                    return false;
                }

                var invulnerability = Invulnerability.GetRefRW(target);
                if (invulnerability.ValueRO.Remaining > 0f)
                {
                    return true;
                }

                invulnerability.ValueRW.Remaining = invulnerability.ValueRO.OnHit;
                return false;
            }
        }
    }
}
