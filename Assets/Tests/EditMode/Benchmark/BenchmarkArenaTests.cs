using BachAta.Benchmark;
using BachAta.Combat;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BachAta.Tests.Benchmark
{
    internal class BenchmarkArenaTests
    {
        // The classic arena builds its bullets from these constants; the ECS arena uses the real
        // prefabs. They must agree, or the comparison would test different hitboxes.
        [TestCase("Assets/Prefabs/ScoutBullet.prefab", BenchmarkArena.EnemyBulletRadius)]
        [TestCase("Assets/Prefabs/TurretBullet.prefab", BenchmarkArena.EnemyBulletRadius)]
        [TestCase("Assets/Prefabs/GunshipBullet.prefab", BenchmarkArena.EnemyBulletRadius)]
        [TestCase("Assets/Prefabs/PlayerBullet.prefab", BenchmarkArena.PlayerBulletRadius)]
        public void BulletRadius_MatchesGamePrefab(string prefabPath, float arenaRadius)
        {
            var authoring = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath).GetComponent<BulletAuthoring>();

            Assert.That(authoring.HitboxRadius, Is.EqualTo(arenaRadius));
        }
    }
}
