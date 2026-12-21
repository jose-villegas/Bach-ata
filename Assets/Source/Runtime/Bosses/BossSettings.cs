using System;
using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Bosses
{
    [Serializable]
    internal struct BossModule
    {
        public int Health;
        public float Radius;
        public int2 Symmetry;
        public float2 Radial;
        public float2 Curvature;
        public float2 Aspect;
        public float3 Tint;
        public float Neck;
        public float Flare;
        public float Curl;
        public float Bend;

        internal BossModule(int health, float radius, int2 symmetry, float2 radial, float2 curvature, float2 aspect, float3 tint)
        {
            Health = health;
            Radius = radius;
            Symmetry = symmetry;
            Radial = radial;
            Curvature = curvature;
            Aspect = aspect;
            Tint = tint;
            Neck = 0f;
            Flare = 0f;
            Curl = 0f;
            Bend = 0f;
        }
    }

    [Serializable]
    internal struct BossWeight
    {
        public float SettleSeconds;
        public float Spread;
        public float Sag;
        public float Pull;
        public float Armor;
        public float Modules;
        public float Arms;
        public float MinSpacingFraction;
        public float Pulse;
        public float RamKick;
        public float RamHalfWidth;
        public float RamBand;
    }

    [Serializable]
    internal struct BossBias
    {
        public float Halo;
        public float Spine;
        public float Pincer;
        public float Comet;
        public float Wing;
        public float Carrier;
        public float Octopus;
        public float Spider;
        public float Focus;

        internal readonly float Weight(BossTrait trait)
        {
            return trait switch
            {
                BossTrait.Halo => Halo,
                BossTrait.Spine => Spine,
                BossTrait.Pincer => Pincer,
                BossTrait.Comet => Comet,
                BossTrait.Wing => Wing,
                BossTrait.Carrier => Carrier,
                BossTrait.Octopus => Octopus,
                BossTrait.Spider => Spider,
                _ => 1f,
            };
        }
    }

    [Serializable]
    internal struct BossSettings : IComponentData
    {
        public uint FirstSeed;
        public BossBias Bias;
        public float Period;
        public float Travel;
        public float DriveShare;
        public float2 OpenFraction;
        public int ScorePerHealth;
        public int ContactDamage;
        public float VolleyInterval;
        public float FirstShot;
        public float Stagger;
        public int FanCount;
        public int SpiralCount;
        public float SpreadDegrees;
        public float SpinDegrees;
        public EntranceSettings Entrance;
        public CoreBeatSettings Heartbeat;
        public BreakupSettings Breakup;
        public RewardSettings Rewards;
        public BossWeight Weight;
        public RouteSettings Routes;
        public SpecialSettings Specials;
        public ArmSettings Arms;
        public SwarmSettings Swarm;
        public BossModule Core;
        public BossModule Projector;
        public BossModule Drive;
        public BossModule Brood;
        public BossModule Fan;
        public BossModule Spiral;
        public BossModule Aimed;

        internal readonly BossModule Module(BossRole role)
        {
            return role switch
            {
                BossRole.Core => Core,
                BossRole.Projector => Projector,
                BossRole.Drive => Drive,
                BossRole.Brood => Brood,
                BossRole.Fan => Fan,
                BossRole.Spiral => Spiral,
                BossRole.Aimed => Aimed,
                _ => default,
            };
        }
    }
}
