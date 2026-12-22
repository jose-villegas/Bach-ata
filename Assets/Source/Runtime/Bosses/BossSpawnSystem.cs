using BachAta.Combat;
using BachAta.Effects;
using BachAta.Enemies;
using BachAta.Pickups;
using BachAta.Player;
using BachAta.Rules;
using BachAta.Simulation;
using BachAta.Weapons;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace BachAta.Bosses
{
    internal struct BossRequest : IComponentData
    {
        internal static void Post(EntityCommandBuffer commands, in GameState game)
        {
            if (game.Practice != BossGoal.None)
            {
                commands.AddComponent<BossRequest>(commands.CreateEntity());
            }
        }
    }

    [BurstCompile]
    [UpdateInGroup(typeof(InitializationSystemGroup))]
    [UpdateAfter(typeof(RestartSystem))]
    [UpdateAfter(typeof(ContinueSystem))]
    [UpdateBefore(typeof(QuitSystem))]
    internal partial struct BossSpawnSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<BossRequest>();
            state.RequireForUpdate<BossSettings>();
            state.RequireForUpdate<BossPlating>();
            state.RequireForUpdate<GameState>();
            state.RequireForUpdate<Playfield>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            if (SystemAPI.HasSingleton<GamePause>())
            {
                return;
            }

            var commands = new EntityCommandBuffer(Allocator.Temp);
            var root = SystemAPI.GetSingletonEntity<BossRequest>();
            var game = SystemAPI.GetSingleton<GameState>();
            var settings = SystemAPI.GetSingleton<BossSettings>();
            var plating = SystemAPI.GetSingleton<BossPlating>();
            var field = SystemAPI.GetSingleton<Playfield>();
            var prefabs = SystemAPI.GetSingletonBuffer<EnemyPrefabElement>(true);
            var joints = commands.AddBuffer<BossJoint>(root);
            var seed = settings.FirstSeed + (game.Stage.Active ? game.Stage.SeedOffset : (uint)game.Wins);
            var body = BossGenerator.Build(seed, game.Objective, field.HalfExtents, settings, joints, game.Stage.Major);
            var entrance = BossEntrance.Begin(body, game.Stage, settings.Entrance, joints, field.HalfExtents.y);
            if (entrance.Active)
            {
                body.Entrance = entrance;
                entrance.Animate(ref body, joints, settings.Entrance);
            }

            var gun = 0;
            var pods = 0;
            var mounted = 0;
            for (var i = 0; i < joints.Length; i++)
            {
                var joint = joints[i];
                if (joint.Role == BossRole.Frame)
                {
                    continue;
                }

                joint.Part = Mount(commands, joint, settings, body.Scale, game.Stage);
                pods += joint.Role == BossRole.Brood ? 1 : 0;
                mounted++;
                joints[i] = joint;
                Equip(ref state, commands, joint, settings, prefabs, ref gun);
            }

            var index = 0;
            foreach (var joint in joints)
            {
                if (joint.Role == BossRole.Brood)
                {
                    commands.AddComponent(joint.Part, BossBrood.Create(seed, index++, pods, settings.Swarm));
                }
            }

            if (game.Stage.Major)
            {
                Arrive(ref state, body.Origin);
                settings.Specials.Patterns.Opening = pods > 0 && game.Objective == BossGoal.Dismantle
                    ? SpecialKind.Pincers : SpecialKind.ShockRing;
            }

            SystemAPI.GetSingletonRW<GameState>().ValueRW.BossRemaining = game.Objective == BossGoal.Core
                ? game.Stage.Health(settings.Core.Health) : mounted;
            BossPlateLayout.Build(body, joints, settings, plating, commands.AddBuffer<BossPlate>(root));
            var link = new PlateSample(seed, PlateKind.Arm, plating.Profile(PlateKind.Arm));
            commands.RemoveComponent<BossRequest>(root);
            body.Route.Clock = -settings.Routes.FirstMove;
            commands.AddComponent(root, body);
            commands.AddComponent(root, Loot(ref state, prefabs));
            commands.AddComponent(root, BossSpecial.Create(seed, settings.Specials));
            commands.AddComponent<MineBurst>(root);
            commands.AddComponent<WebOutline>(root);
            commands.AddComponent(root, new BossArm { Age = -settings.Arms.FirstMove, Width = link.Width * body.Scale });
            commands.AddComponent<Dead>(root);
            commands.SetComponentEnabled<Dead>(root, false);
            // The first gameplay tick must already see the body and suppress ordinary waves.
            commands.Playback(state.EntityManager);
            commands.Dispose();
        }

        // The roster shares one set of pickups. Repeated roster slots must not weight the prizes.
        private BossLoot Loot(ref SystemState state, DynamicBuffer<EnemyPrefabElement> prefabs)
        {
            var loot = new BossLoot();
            foreach (var slot in prefabs)
            {
                if (loot.Spark == Entity.Null && SystemAPI.HasComponent<Explosion>(slot.Prefab))
                {
                    loot.Spark = SystemAPI.GetComponent<Explosion>(slot.Prefab).SparkPrefab;
                }

                if (SystemAPI.HasComponent<Drop>(slot.Prefab))
                {
                    var drop = SystemAPI.GetComponent<Drop>(slot.Prefab);
                    if (loot.Heart == Entity.Null)
                    {
                        loot.Heart = drop.HealthPrefab;
                    }

                    Include(ref loot, drop.HealthPrefab);
                    Include(ref loot, drop.PowerPrefab);
                    Include(ref loot, drop.ShieldPrefab);
                }
            }

            return loot;
        }

        private static void Include(ref BossLoot loot, Entity prefab)
        {
            if (prefab != Entity.Null && !loot.Choices.Contains(prefab) && loot.Choices.Length < loot.Choices.Capacity)
            {
                loot.Choices.Add(prefab);
            }
        }

        private void Arrive(ref SystemState state, float2 origin)
        {
            if (SystemAPI.TryGetSingletonRW<Shockwave>(out var wave))
            {
                wave.ValueRW = Shockwave.At(origin);
                wave.ValueRW.Entrance = true;
            }
        }

        private static Entity Mount(EntityCommandBuffer commands, in BossJoint joint, in BossSettings settings, float scale, in BossStage stage)
        {
            var part = commands.CreateEntity();
            var module = settings.Module(joint.Role);
            var health = stage.Health(module.Health);
            commands.AddComponent(part, new BossPart { Role = joint.Role });
            if (stage.Active)
            {
                commands.AddComponent<BossForming>(part);
            }

            commands.AddComponent<EnemyTag>(part);
            commands.AddComponent(part, LocalTransform.FromPosition(new float3(joint.Position, 0)));
            commands.AddComponent(part, new Health { Value = health, Max = health });
            commands.AddComponent(part, new CircleCollider { Radius = scale * module.Radius });
            commands.AddComponent(part, new ContactDamage { Value = settings.ContactDamage });
            commands.AddComponent<Dead>(part);
            commands.SetComponentEnabled<Dead>(part, false);
            if (joint.Role == BossRole.Core)
            {
                // BossVictorySystem totals the core and unpaid modules after all hits have resolved.
                commands.AddComponent(part, new Invulnerability { Remaining = 1f });
            }
            else
            {
                commands.AddComponent(part, new ScoreValue { Value = settings.ScorePerHealth * health });
            }

            return part;
        }

        private void Equip(ref SystemState state, EntityCommandBuffer commands, in BossJoint joint, in BossSettings settings, DynamicBuffer<EnemyPrefabElement> prefabs, ref int gun)
        {
            // Borrow projectile speed, bullet art and hit sparks from the existing roster.
            foreach (var slot in prefabs)
            {
                if (!SystemAPI.HasComponent<Emitter>(slot.Prefab))
                {
                    continue;
                }

                if (SystemAPI.HasComponent<Explosion>(slot.Prefab))
                {
                    commands.AddComponent(joint.Part, SystemAPI.GetComponent<Explosion>(slot.Prefab));
                }

                if (joint.Role >= BossRole.Fan)
                {
                    var emitter = SystemAPI.GetComponent<Emitter>(slot.Prefab);
                    emitter.Pattern = joint.Role == BossRole.Aimed ? EmitterPattern.Aimed :
                        joint.Role == BossRole.Spiral ? EmitterPattern.Spiral : EmitterPattern.Fan;
                    emitter.Count = joint.Role == BossRole.Aimed ? 1 :
                        math.max(1, joint.Role == BossRole.Spiral ? settings.SpiralCount : settings.FanCount);
                    emitter.Timer = settings.FirstShot + gun++ * settings.Stagger;
                    emitter.SinceFired = float.MaxValue;
                    emitter.Interval = math.max(0.1f, settings.VolleyInterval);
                    emitter.SpreadRadians = math.radians(settings.SpreadDegrees);
                    emitter.SpinRadians = math.radians(settings.SpinDegrees);
                    commands.AddComponent(joint.Part, emitter);
                }

                return;
            }
        }
    }
}
