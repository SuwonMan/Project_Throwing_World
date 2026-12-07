using System;
using System.Collections.Generic;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    [Serializable]
    public sealed class ProjectileDefinition
    {
        [SerializeField] private string id;
        [SerializeField] private float projectileArrivalTime;
        [SerializeField] private float projectileRotationSpeed;

        public string Id => id;
        /// <summary>CSV arrival time in seconds.</summary>
        public float ProjectileArrivalTime => projectileArrivalTime;
        /// <summary>CSV revolutions/second, clockwise on screen for both teams. Zero means no self rotation.</summary>
        public float ProjectileRotationSpeed => projectileRotationSpeed;

        public ProjectileDefinition(string id, float projectileArrivalTime, float projectileRotationSpeed)
        {
            this.id = id;
            this.projectileArrivalTime = projectileArrivalTime;
            this.projectileRotationSpeed = projectileRotationSpeed;
        }
    }

    public sealed class ProjectileCatalog : ScriptableObject
    {
        [SerializeField] private ProjectileDefinition[] projectiles = Array.Empty<ProjectileDefinition>();

        public IReadOnlyList<ProjectileDefinition> Projectiles => Array.AsReadOnly(projectiles);

        public bool TryGetProjectile(string projectileId, out ProjectileDefinition definition)
        {
            if (!string.IsNullOrWhiteSpace(projectileId))
            {
                foreach (var projectile in projectiles)
                {
                    if (projectile != null && projectile.Id == projectileId)
                    {
                        definition = projectile;
                        return true;
                    }
                }
            }
            definition = null;
            return false;
        }

#if UNITY_EDITOR
        public void SetImportedData(ProjectileDefinition[] definitions)
        {
            projectiles = (ProjectileDefinition[])definitions.Clone();
        }
#endif
    }
}
