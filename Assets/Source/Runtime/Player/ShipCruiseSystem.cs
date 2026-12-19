using LunarDeploy.Simulation;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace LunarDeploy.Player
{
    /// <summary>
    /// Flies the ship while it is <see cref="Cruising"/>. Behind the start menu
    /// (<see cref="GamePhase.Ready"/>, when <see cref="GameplaySystemGroup"/> runs only this, the
    /// trail and the grid) it chases <see cref="Wander"/>'s point around the playfield; once the round
    /// starts it flies back to its spawn and turns cruising off, handing the ship to the player. A
    /// quit to the menu turns cruising on again from wherever the ship is (<c>QuitSystem</c>).
    /// </summary>
    [BurstCompile]
    [UpdateInGroup(typeof(GameplaySystemGroup))]
    [UpdateBefore(typeof(PlayerMovementSystem))]
    public partial struct ShipCruiseSystem : ISystem
    {
        private EntityQuery cruisingQuery;

        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            cruisingQuery = SystemAPI.QueryBuilder().WithAll<Cruising>().Build();
            state.RequireForUpdate<Playfield>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            // Nothing to do once the ship is the player's; until then the phase is read on the main
            // thread, which waits for the jobs that write it.
            if (cruisingQuery.IsEmpty)
            {
                return;
            }

            state.EntityManager.CompleteDependencyBeforeRO<GameState>();
            new CruiseJob
            {
                Ready = SystemAPI.TryGetSingleton<GameState>(out var game) && game.Phase == GamePhase.Ready,
                HalfExtents = SystemAPI.GetSingleton<Playfield>().HalfExtents,
                DeltaTime = SystemAPI.Time.DeltaTime,
            }.Schedule();
        }

        /// <summary>
        /// The point the ship chases <paramref name="clock"/> seconds into its cruise: a slow figure
        /// sweeping <see cref="ShipCruise.Reach"/> around <see cref="ShipCruise.Centre"/>, kept inside
        /// <paramref name="limit"/>.
        /// </summary>
        internal static float2 Wander(in ShipCruise cruise, float clock, float2 limit)
        {
            var phase = 2f * math.PI * clock / math.max(cruise.Periods, 0.01f);
            return math.clamp(cruise.Centre + cruise.Reach * math.sin(phase), -limit, limit);
        }

        /// <summary>The warm-up after a step: climbing to 1 over <see cref="ShipCruise.WarmupSeconds"/>.</summary>
        internal static float WarmUp(in ShipCruise cruise, float deltaTime)
        {
            return math.min(1f, cruise.Warmup + deltaTime / math.max(cruise.WarmupSeconds, 1e-3f));
        }

        [BurstCompile]
        [WithAll(typeof(PlayerTag), typeof(Cruising))]
        private partial struct CruiseJob : IJobEntity
        {
            public bool Ready;
            public float2 HalfExtents;
            public float DeltaTime;

            private void Execute(ref LocalTransform transform, ref PlayerMovement movement, ref ShipCruise cruise, in PlayerSpawn spawn, EnabledRefRW<Cruising> cruising)
            {
                var position = transform.Position.xy;
                if (Ready)
                {
                    cruise.Clock += DeltaTime;
                    cruise.Warmup = WarmUp(cruise, DeltaTime);
                    var speed = cruise.Speed * math.smoothstep(0f, 1f, cruise.Warmup);
                    var target = Wander(cruise, cruise.Clock, HalfExtents - movement.BoundsMargin);
                    PlayerMovementSystem.Steer(ref transform, ref movement, PlayerMovementSystem.StepToward(position, target, speed * DeltaTime), DeltaTime);
                    return;
                }

                var home = spawn.Position.xy;
                var next = PlayerMovementSystem.StepToward(position, home, cruise.ReturnSpeed * DeltaTime);
                PlayerMovementSystem.Steer(ref transform, ref movement, next, DeltaTime);
                if (next.Equals(home))
                {
                    cruising.ValueRW = false;
                }
            }
        }
    }
}
