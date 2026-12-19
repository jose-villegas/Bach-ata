using LunarDeploy.Player;
using LunarDeploy.Simulation;
using Unity.Entities;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Rendering;

namespace LunarDeploy.Rendering
{
    /// <summary>
    /// Draws the player's <see cref="Shield"/> while it holds any points: one quad of its
    /// <see cref="Shield.Size"/> on the ship, turned and leaning with it, in its
    /// <see cref="ShieldLook"/> material, told the shield's level (its thickness), how much of the
    /// most it holds is left (how far it covers the ship, its colour, how faint) and how long since
    /// its last hit (the glitch's flare).
    /// </summary>
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class ShieldRenderSystem : SystemBase
    {
        private static readonly int LevelId = Shader.PropertyToID("_Level");
        private static readonly int HitAgeId = Shader.PropertyToID("_HitAge");
        private static readonly int LeftId = Shader.PropertyToID("_Left");

        private Mesh quad;
        private MaterialPropertyBlock properties;

        protected override void OnCreate()
        {
            RequireForUpdate<PlayerTag>();
            RequireForUpdate<GameState>();
        }

        protected override void OnUpdate()
        {
            var player = SystemAPI.GetSingletonEntity<PlayerTag>();
            if (!SystemAPI.HasComponent<Shield>(player) || !SystemAPI.HasComponent<ShieldLook>(player))
            {
                return;
            }

            var shield = SystemAPI.GetComponent<Shield>(player);
            var look = SystemAPI.GetComponent<ShieldLook>(player);
            if (shield.Points <= 0 || !look.Material.IsValid())
            {
                return;
            }

            quad ??= Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            properties ??= new MaterialPropertyBlock();
            properties.SetFloat(LevelId, shield.Level);
            properties.SetFloat(LeftId, ShieldMath.Left(shield));
            properties.SetFloat(HitAgeId, SystemAPI.GetSingleton<GameState>().ElapsedSeconds - shield.LastHitAt);

            var ship = SystemAPI.GetComponent<LocalToWorld>(player);
            var matrix = Matrix4x4.TRS(ship.Position, ship.Rotation, Vector3.one * shield.Size);
            var renderParams = new RenderParams(look.Material.Value)
            {
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
                matProps = properties,
            };
            Graphics.RenderMesh(renderParams, quad, 0, matrix);
        }
    }
}
