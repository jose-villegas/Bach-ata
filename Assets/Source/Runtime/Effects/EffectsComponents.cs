using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Effects
{
    /// <summary>
    /// How an entity bursts when it dies (a ring of sparks and a kick of screen shake), and the
    /// smaller burst when a hit doesn't kill it.
    /// </summary>
    public struct Explosion : IComponentData
    {
        public Entity SparkPrefab;
        public int SparkCount;
        public float SparkSpeed;
        public float Trauma;
        public int HitSparkCount;
        public float HitSparkSpeed;
        public float HitTrauma;

        /// <summary>The burst for a hit that doesn't kill: same sparks, fewer and slower.</summary>
        public Explosion Hit()
        {
            return new Explosion
            {
                SparkPrefab = SparkPrefab,
                SparkCount = HitSparkCount,
                SparkSpeed = HitSparkSpeed,
                Trauma = HitTrauma,
            };
        }
    }

    /// <summary>
    /// Singleton buffer: explosions requested this step, by whatever killed something (collision,
    /// a lost life). <see cref="ExplosionSystem"/> turns them into sparks and shake, then clears it.
    /// </summary>
    public struct ExplosionEvent : IBufferElementData
    {
        public float2 Position;
        public Explosion Explosion;
    }

    /// <summary>
    /// Singleton buffer: the latest presentation events (kill scores, heals, power-ups), a ring of the
    /// last <see cref="Capacity"/>. The HUD's floating labels and the sound cues each keep their own
    /// cursor on <see cref="Sequence"/>, so neither ever writes back into the simulation to clear it.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct ScorePopup : IBufferElementData
    {
        public const int Capacity = 32;

        public float2 Position;
        public int Value;
        public int Sequence;
        public PopupKind Kind;

        /// <summary>Appends with the next sequence number and drops the oldest past <see cref="Capacity"/>.</summary>
        public static void Post(DynamicBuffer<ScorePopup> popups, float2 position, int value, PopupKind kind)
        {
            var sequence = popups.Length > 0 ? popups[popups.Length - 1].Sequence + 1 : 1;
            popups.Add(new ScorePopup { Position = position, Value = value, Sequence = sequence, Kind = kind });
            if (popups.Length > Capacity)
            {
                popups.RemoveRange(0, popups.Length - Capacity);
            }
        }
    }

    public enum PopupKind : byte
    {
        Score,
        Heal,
        PowerUp,
        MaxPower,
        ShieldUp,
        MaxShield,
    }

    /// <summary>
    /// A short-lived glowing streak: slows down, shrinks, then is destroyed. Self-contained (its
    /// own velocity, no Dead tag), so it keeps playing when gameplay freezes at game over.
    /// </summary>
    public struct Spark : IComponentData
    {
        public float2 Velocity;
        public float Life;
        public float MaxLife;
        public float StartScale;
    }

    /// <summary>
    /// Sheds sparks behind a moving entity, Geometry Wars style: one every <see cref="Spacing"/>
    /// units travelled, in the entity's own spark colour (<see cref="Explosion.SparkPrefab"/>).
    /// </summary>
    public struct Trail : IComponentData
    {
        public float Spacing;
        public float Speed;
        public float Life;

        /// <summary>Fraction of the spark prefab's size.</summary>
        public float Scale;
        public float SpreadRadians;

        /// <summary>A steady climb added to the real movement, units per second: the ship trails exhaust while hovering over the scrolling field.</summary>
        public float Cruise;

        /// <summary>Extra sparks per unit/s the velocity changes in a step: starts, turns and stops throw a puff.</summary>
        public float Kick;

        /// <summary>Where sparks leave, in the entity's local space (the ship's exhaust, not its centre).</summary>
        public float2 Offset;

        /// <summary>Seconds for <see cref="Heat"/> to build to full; 0 = always full.</summary>
        public float RampSeconds;

        /// <summary>Speed plus velocity change (units/s) that counts as full stress.</summary>
        public float FullStressSpeed;

        /// <summary>0 to 1: how hard the entity has been pushed lately; scales how many sparks it sheds.</summary>
        public float Heat;

        public float2 LastPosition;
        public float2 LastVelocity;
        public float Travelled;
        public bool Started;
    }

    /// <summary>An enemy's outline: its vertex-to-vertex lines (x1, y1, x2, y2) in the sprite quad's local space.</summary>
    public struct ScarShape
    {
        public BlobArray<float4> Segments;
    }

    /// <summary>What an enemy, enemy bullet or pickup leaves on the grid: its outline, in its colour.</summary>
    public struct DeathScar : IComponentData
    {
        public BlobAssetReference<ScarShape> Shape;
        public float4 Color;
    }

    /// <summary>
    /// Singleton buffer: outlines left this step (dead enemies, bullets the shockwave cleared,
    /// pickups collected or passed over), with their transform at the time. The grid scar system
    /// maps them into the grid's mesh space and clears it; producers stop at
    /// <see cref="Capacity"/> (a wave crossing a dense volley), so nothing grows without a consumer.
    /// </summary>
    [InternalBufferCapacity(0)]
    public struct ScarMark : IBufferElementData
    {
        public const int Capacity = 512;

        public float2 Position;
        public quaternion Rotation;
        public float Scale;
        public BlobAssetReference<ScarShape> Shape;
        public float4 Color;

        /// <summary>How long it lasts, in multiples of the map's fade: it's painted at this strength and fades at the usual rate.</summary>
        public float Life;

        public static void Post(DynamicBuffer<ScarMark> marks, in DeathScar scar, in Unity.Transforms.LocalTransform transform, float life = 1f)
        {
            if (marks.Length >= Capacity || !scar.Shape.IsCreated)
            {
                return;
            }

            marks.Add(From(scar, transform, life));
        }

        public static ScarMark From(in DeathScar scar, in Unity.Transforms.LocalTransform transform, float life)
        {
            return new ScarMark
            {
                Position = transform.Position.xy,
                Rotation = transform.Rotation,
                Scale = transform.Scale,
                Shape = scar.Shape,
                Color = scar.Color,
                Life = life,
            };
        }
    }

    /// <summary>
    /// Singleton: the board-clearing wave. A ring grows from <see cref="Origin"/>; every enemy and
    /// enemy bullet its edge reaches explodes. Started on a lost life and on continuing after a victory.
    /// </summary>
    public struct Shockwave : IComponentData
    {
        public float2 Origin;
        public float Radius;
        public bool Active;
        internal bool Entrance;

        public static Shockwave At(float2 origin)
        {
            return new Shockwave { Origin = origin, Active = true };
        }
    }

    /// <summary>The player's wave tuning and its ring's look.</summary>
    public struct ShockwaveSettings : IComponentData
    {
        public float Speed;
        public float MaxRadius;

        /// <summary>Grid points within this distance of the ring are pushed outward.</summary>
        public float GridBand;

        /// <summary>The ring's push on the grid, per second.</summary>
        public float GridKick;

        public float RingThickness;
        public UnityObjectRef<UnityEngine.Material> RingMaterial;

        /// <summary>Scars of enemies the ring destroys last this many times as long.</summary>
        public float ScarLife;

        /// <summary>Enemies the ring destroys burst with this fraction of their sparks: a full board dies at once.</summary>
        public float SparkScale;
    }

    /// <summary>
    /// Singleton, 0 to 1. Explosions add to it and it decays over time; the camera shakes by
    /// trauma squared, so small hits barely register and big ones stack into a jolt.
    /// </summary>
    public struct ScreenShake : IComponentData
    {
        public float Trauma;
    }
}
