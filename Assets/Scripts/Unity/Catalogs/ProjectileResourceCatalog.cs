using System;
using System.Collections.Generic;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    [Serializable]
    public sealed class ProjectileResourceEntry
    {
        [SerializeField] private string projectileId;
        [SerializeField] private string projectileSpriteId;
        [SerializeField] private float projectileSize;
        [SerializeField] private string collisionEffectId;
        [SerializeField] private string flightSoundId;
        [SerializeField] private string collisionSoundId;
        [SerializeField] private Sprite projectileSprite;

        public string ProjectileId => projectileId;
        public string ProjectileSpriteId => projectileSpriteId;
        /// <summary>Visual scale relative to 1 x 1 world units; independent of the Sprite's pixels per unit.</summary>
        public float ProjectileSize => projectileSize;
        public string CollisionEffectId => collisionEffectId;
        public string FlightSoundId => flightSoundId;
        public string CollisionSoundId => collisionSoundId;
        public Sprite ProjectileSprite => projectileSprite;

        public ProjectileResourceEntry(string projectileId, string projectileSpriteId, float projectileSize,
            string collisionEffectId, string flightSoundId, string collisionSoundId, Sprite projectileSprite)
        {
            this.projectileId = projectileId;
            this.projectileSpriteId = projectileSpriteId;
            this.projectileSize = projectileSize;
            this.collisionEffectId = collisionEffectId;
            this.flightSoundId = flightSoundId;
            this.collisionSoundId = collisionSoundId;
            this.projectileSprite = projectileSprite;
        }
    }

    public sealed class ProjectileResourceCatalog : ScriptableObject
    {
        [SerializeField] private ProjectileResourceEntry[] entries = Array.Empty<ProjectileResourceEntry>();
        [SerializeField] private Sprite defaultProjectileSprite;

        public IReadOnlyList<ProjectileResourceEntry> Entries => Array.AsReadOnly(entries);
        public Sprite DefaultProjectileSprite => defaultProjectileSprite;

        public bool TryGetResource(string projectileId, out ProjectileResourceEntry entry)
        {
            if (!string.IsNullOrWhiteSpace(projectileId))
            {
                foreach (var resource in entries)
                {
                    if (resource != null && resource.ProjectileId == projectileId)
                    {
                        entry = resource;
                        return true;
                    }
                }
            }
            entry = null;
            return false;
        }

        public Sprite GetProjectileSpriteOrDefault(string projectileId)
        {
            return TryGetResource(projectileId, out var entry) && entry.ProjectileSprite != null
                ? entry.ProjectileSprite : defaultProjectileSprite;
        }

#if UNITY_EDITOR
        public void SetImportedData(ProjectileResourceEntry[] resources, Sprite defaultSprite)
        {
            entries = (ProjectileResourceEntry[])resources.Clone();
            defaultProjectileSprite = defaultSprite;
        }
#endif
    }
}
