using BachAta.Effects;
using Unity.Entities;
using UnityEngine;

namespace BachAta.Presentation
{
    /// <summary>
    /// Shakes the camera by the simulation's <see cref="ScreenShake"/> trauma, squared, with smooth
    /// Perlin noise so it rattles rather than jitters. Reads only; the ECS side adds and decays trauma.
    /// </summary>
    public class CameraShake : MonoBehaviour
    {
        [SerializeField] private float maxOffset = 0.35f;
        [SerializeField] private float maxRollDegrees = 3f;
        [SerializeField] private float frequency = 22f;

        private Vector3 restPosition;
        private World world;
        private EntityQuery shakeQuery;

        private void Start()
        {
            restPosition = transform.localPosition;
        }

        private void LateUpdate()
        {
            var trauma = ReadTrauma();
            var shake = trauma * trauma;
            var t = Time.time * frequency;
            transform.localPosition = restPosition + new Vector3(Noise(t, 0f), Noise(t, 10f), 0f) * (maxOffset * shake);
            transform.localRotation = Quaternion.Euler(0f, 0f, Noise(t, 20f) * maxRollDegrees * shake);
        }

        private void OnDestroy()
        {
            if (world != null && world.IsCreated)
            {
                shakeQuery.Dispose();
            }
        }

        // -1 to 1.
        private static float Noise(float t, float seed)
        {
            return Mathf.PerlinNoise(t, seed) * 2f - 1f;
        }

        // The camera lives in the Game scene and can outlive a world, so it binds lazily.
        private float ReadTrauma()
        {
            var current = World.DefaultGameObjectInjectionWorld;
            if (current == null || !current.IsCreated)
            {
                return 0f;
            }

            if (current != world)
            {
                world = current;
                shakeQuery = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<ScreenShake>());
            }

            return shakeQuery.TryGetSingleton(out ScreenShake shake) ? shake.Trauma : 0f;
        }
    }
}
