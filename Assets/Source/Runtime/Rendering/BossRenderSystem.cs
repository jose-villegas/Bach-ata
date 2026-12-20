using BachAta.Bosses;
using BachAta.Player;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Rendering;

namespace BachAta.Rendering
{
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    internal partial class BossRenderSystem : SystemBase
    {
        private const int Roles = (int)BossRole.Aimed + 1;
        private const int Ring = Roles;
        private readonly Batch[] batches = new Batch[Roles + 1];
        private Mesh quad;
        private Entity prepared;

        protected override void OnCreate()
        {
            RequireForUpdate<BossBody>();
            RequireForUpdate<BossSettings>();
            RequireForUpdate<LoomLook>();
        }

        protected override void OnUpdate()
        {
            var template = SystemAPI.GetSingleton<LoomLook>().Material;
            if (!template.IsValid())
            {
                return;
            }

            var settings = SystemAPI.GetSingleton<BossSettings>();
            var target = SystemAPI.TryGetSingletonEntity<PlayerTag>(out var ship)
                ? SystemAPI.GetComponent<LocalTransform>(ship).Position.xy : float2.zero;
            foreach (var (body, joints, root) in SystemAPI.Query<RefRO<BossBody>, DynamicBuffer<BossJoint>>().WithEntityAccess())
            {
                if (prepared != root)
                {
                    Prepare(template.Value, body.ValueRO.Seed, settings, joints);
                    prepared = root;
                }

                Draw(body.ValueRO, settings, joints, target);
            }
        }

        protected override void OnStopRunning()
        {
            Release();
            prepared = Entity.Null;
        }

        private void Prepare(Material template, uint seed, in BossSettings settings, DynamicBuffer<BossJoint> joints)
        {
            Release();
            quad ??= Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            batches[0] = new Batch(template, new float3(0.16f, 0.44f, 0.68f), joints.Length * 4);
            batches[Ring] = new Batch(template, settings.Projector.Tint, 40);
            foreach (var joint in joints)
            {
                var index = (int)joint.Role;
                if (batches[index] == null)
                {
                    var module = settings.Module(joint.Role);
                    batches[index] = new Batch(template, module.Tint, joints.Length, new BossOutline(seed, module).Texture());
                }
            }
        }

        private void Release()
        {
            for (var i = 0; i < batches.Length; i++)
            {
                batches[i]?.Release();
                batches[i] = null;
            }
        }

        private void Draw(in BossBody body, in BossSettings settings, DynamicBuffer<BossJoint> joints, float2 target)
        {
            foreach (var joint in joints)
            {
                if (joint.Role != BossRole.Frame && joint.Part == Entity.Null)
                {
                    continue;
                }

                var radius = settings.Module(joint.Role).Radius * body.Scale;
                if (joint.Parent >= 0)
                {
                    var parent = joints[joint.Parent];
                    var inset = settings.Module(parent.Role).Radius * body.Scale;
                    Link(parent.Position, joint, body.Scale, inset, radius);
                }

                if (joint.Brace >= 0)
                {
                    batches[0].Stroke(joints[joint.Brace].Position, joint.Position, body.Scale * 1.6f);
                }

                if (joint.Role != BossRole.Frame)
                {
                    Module(joint, body, radius, target);
                }
            }

            foreach (var batch in batches)
            {
                batch?.Flush(quad);
            }
        }

        private void Link(float2 start, in BossJoint joint, float scale, float inset, float radius)
        {
            var toward = math.normalize(joint.Position - start);
            var end = joint.Position - toward * radius * 0.8f;
            start += toward * inset * 0.8f;
            var width = scale * 3f;
            batches[0].Stroke(start, end, width);
            if (joint.Fin != 0f)
            {
                var tip = math.lerp(start, end, 0.65f) + new float2(-toward.y, toward.x) * (joint.Fin * scale);
                batches[0].Stroke(start, tip, width * 0.7f);
                batches[0].Stroke(tip, end, width * 0.7f);
            }
        }

        private void Module(in BossJoint joint, in BossBody body, float radius, float2 target)
        {
            var rotation = 0f;
            switch (joint.Role)
            {
                case BossRole.Aimed:
                    var aim = target - joint.Position;
                    rotation = math.degrees(math.atan2(aim.x, -aim.y));
                    break;
                case BossRole.Spiral:
                    rotation = body.Phase * 360f;
                    break;
                case BossRole.Core:
                    if (body.Shielded)
                    {
                        Shield(joint.Position, radius * 1.35f, body.Phase);
                    }

                    radius *= 1f + 0.06f * math.sin(10f * math.PI * body.Phase);
                    break;
            }

            batches[(int)joint.Role].Add(joint.Position, rotation, new float2(radius * 2f * BossOutline.Padding));
        }

        private void Shield(float2 centre, float radius, float phase)
        {
            var previous = centre + radius * math.mul(float2x2.Rotate(phase * math.PI * 2f), new float2(1f, 0f));
            for (var k = 1; k <= 40; k++)
            {
                math.sincos((phase + k / 40f) * math.PI * 2f, out var s, out var c);
                var next = centre + radius * new float2(c, s);
                batches[Ring].Stroke(previous, next, radius * 0.06f);
                previous = next;
            }
        }

        private sealed class Batch
        {
            private readonly Matrix4x4[] matrices;
            private readonly Material material;
            private readonly Texture2D texture;
            private int count;

            internal Batch(Material template, float3 tint, int capacity, Texture2D outline = null)
            {
                matrices = new Matrix4x4[capacity];
                material = new Material(template) { hideFlags = HideFlags.HideAndDontSave };
                material.SetColor("_BaseColor", new Color(tint.x, tint.y, tint.z, 1f));
                texture = outline;
                if (outline != null)
                {
                    material.SetTexture("_BaseMap", outline);
                }
            }

            internal void Add(float2 centre, float degrees, float2 size)
            {
                matrices[count++] = Matrix4x4.TRS(new Vector3(centre.x, centre.y), Quaternion.Euler(0, 0, degrees), new Vector3(size.x, size.y, 1f));
            }

            internal void Stroke(float2 start, float2 end, float width)
            {
                // WormBar's bright stroke covers 52 by 4 pixels of its 64-pixel quad.
                var d = end - start;
                Add((start + end) * 0.5f, math.degrees(math.atan2(d.y, d.x)), new float2(math.length(d) * (64f / 52f), width * 16f));
            }

            internal void Flush(Mesh mesh)
            {
                if (count > 0)
                {
                    var draw = new RenderParams(material) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
                    Graphics.RenderMeshInstanced(draw, mesh, 0, matrices, count);
                    count = 0;
                }
            }

            internal void Release()
            {
                Object.Destroy(material);
                if (texture != null)
                {
                    Object.Destroy(texture);
                }
            }
        }
    }
}
