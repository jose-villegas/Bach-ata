using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace BachAta.Weapons
{
    /// <summary>The player's gun: the fields are level 0; each power pickup moves one step down <c>upgrades</c>.</summary>
    public class WeaponAuthoring : MonoBehaviour
    {
        [SerializeField] private GameObject bulletPrefab;
        [SerializeField] private float fireInterval = 0.08f;
        [SerializeField] private float bulletSpeed = 16f;
        [SerializeField] private int bulletsPerShot = 2;
        [SerializeField] private float spreadDegrees = 6f;
        [SerializeField] private float muzzleOffset = 0.5f;

        [Tooltip("Weapon levels after the starting gun, in order. A lost life drops one level.")]
        [SerializeField] private List<Upgrade> upgrades = new();

        [Serializable]
        private struct Upgrade
        {
            public int bulletsPerShot;
            public float spreadDegrees;
            public float fireInterval;
        }

        private class Baker : Baker<WeaponAuthoring>
        {
            public override void Bake(WeaponAuthoring authoring)
            {
                if (authoring.bulletPrefab == null)
                {
                    return;
                }

                var entity = GetEntity(TransformUsageFlags.Dynamic);
                AddComponent(entity, new Weapon
                {
                    BulletPrefab = GetEntity(authoring.bulletPrefab, TransformUsageFlags.Dynamic),
                    Interval = authoring.fireInterval,
                    BulletSpeed = authoring.bulletSpeed,
                    Count = math.max(1, authoring.bulletsPerShot),
                    SpreadRadians = math.radians(authoring.spreadDegrees),
                    MuzzleOffset = authoring.muzzleOffset,
                });

                AddComponent<WeaponLevel>(entity);
                var levels = AddBuffer<WeaponLevelStats>(entity);
                levels.Add(new WeaponLevelStats
                {
                    Count = math.max(1, authoring.bulletsPerShot),
                    SpreadRadians = math.radians(authoring.spreadDegrees),
                    Interval = authoring.fireInterval,
                });
                foreach (var upgrade in authoring.upgrades)
                {
                    levels.Add(new WeaponLevelStats
                    {
                        Count = math.max(1, upgrade.bulletsPerShot),
                        SpreadRadians = math.radians(upgrade.spreadDegrees),
                        Interval = upgrade.fireInterval,
                    });
                }
            }
        }
    }
}
