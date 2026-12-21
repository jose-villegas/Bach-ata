using System;
using Unity.Entities;
using Unity.Mathematics;

namespace BachAta.Rendering
{
    internal enum PlateKind
    {
        Spar,
        Blade,
        Shell,
        Ridge,
        Mantle,
        Arm,
    }

    [Serializable]
    internal struct PlateProfile
    {
        public int2 Symmetry;
        public float2 Radial;
        public float2 Curvature;
        public float2 Width;
        public float2 Taper;
        public float2 Bend;

        internal PlateProfile(int2 symmetry, float2 radial, float2 curvature, float2 width, float2 taper, float2 bend)
        {
            Symmetry = symmetry;
            Radial = radial;
            Curvature = curvature;
            Width = width;
            Taper = taper;
            Bend = bend;
        }
    }

    [Serializable]
    internal struct BossPlating : IComponentData
    {
        public PlateProfile Spar;
        public PlateProfile Blade;
        public PlateProfile Shell;
        public PlateProfile Ridge;
        public PlateProfile Mantle;
        public float3 Tint;

        internal static BossPlating Default => new()
        {
            Tint = new float3(0.1f, 0.41f, 0.91f),
            Spar = new PlateProfile(new int2(4, 6), new float2(3, 5), new float2(2.6f, 4), new float2(16, 23), 0.18f, 0f),
            Blade = new PlateProfile(new int2(2, 4), new float2(1.05f, 1.65f), new float2(1.05f, 1.48f),
                new float2(35, 54), new float2(0.32f, 0.59f), new float2(0.18f, 0.4f)),
            Shell = new PlateProfile(new int2(3, 6), new float2(1.7f, 3.2f), new float2(1.12f, 1.75f),
                new float2(52, 69), new float2(0.1f, 0.36f), new float2(0.02f, 0.2f)),
            Ridge = new PlateProfile(new int2(4, 7), new float2(1.5f, 2.2f), new float2(1.05f, 1.4f),
                new float2(35, 48), new float2(0f, 0.24f), 0f),
            Mantle = new PlateProfile(new int2(5, 9), new float2(1.4f, 2.8f), new float2(0.92f, 1.3f),
                new float2(126, 158), 0f, 0f),
        };

        internal readonly PlateProfile Profile(PlateKind kind)
        {
            return kind switch
            {
                PlateKind.Spar => Spar,
                PlateKind.Blade => Blade,
                PlateKind.Shell => Shell,
                PlateKind.Mantle => Mantle,
                _ => Ridge,
            };
        }
    }
}
