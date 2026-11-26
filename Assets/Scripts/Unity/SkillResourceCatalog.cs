using System;
using System.Collections.Generic;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    [Serializable]
    public sealed class SkillResourceEntry
    {
        [SerializeField] private string skillId;
        [SerializeField] private string projectileSpriteId;
        [SerializeField] private string skillCastSoundId;
        [SerializeField] private string skillCastEffectId;
        [SerializeField] private string skillUnlockDescription;
        [SerializeField] private string skillDescription;
        [SerializeField] private Sprite projectileSprite;

        public string SkillId => skillId;
        public string ProjectileSpriteId => projectileSpriteId;
        public string SkillCastSoundId => skillCastSoundId;
        public string SkillCastEffectId => skillCastEffectId;
        public string SkillUnlockDescription => skillUnlockDescription;
        public string SkillDescription => skillDescription;
        public Sprite ProjectileSprite => projectileSprite;

        public SkillResourceEntry(string skillId, string projectileSpriteId, string skillCastSoundId,
            string skillCastEffectId, string skillUnlockDescription, string skillDescription, Sprite projectileSprite)
        {
            this.skillId = skillId;
            this.projectileSpriteId = projectileSpriteId;
            this.skillCastSoundId = skillCastSoundId;
            this.skillCastEffectId = skillCastEffectId;
            this.skillUnlockDescription = skillUnlockDescription;
            this.skillDescription = skillDescription;
            this.projectileSprite = projectileSprite;
        }
    }

    public sealed class SkillResourceCatalog : ScriptableObject
    {
        [SerializeField] private SkillResourceEntry[] entries = Array.Empty<SkillResourceEntry>();
        [SerializeField] private Sprite defaultProjectileSprite;

        public IReadOnlyList<SkillResourceEntry> Entries => Array.AsReadOnly(entries);
        public Sprite DefaultProjectileSprite => defaultProjectileSprite;

        public bool TryGetResource(string skillId, out SkillResourceEntry entry)
        {
            if (!string.IsNullOrWhiteSpace(skillId))
            {
                foreach (var resource in entries)
                {
                    if (resource != null && resource.SkillId == skillId)
                    {
                        entry = resource;
                        return true;
                    }
                }
            }
                var alias = ShopCatalog.Load()?.FindAlias(skillId);
                if (alias != null && TryGetResource(alias.sourceSkillId, out var source))
                {
                    entry = new SkillResourceEntry(alias.skillId, source.ProjectileSpriteId, source.SkillCastSoundId,
                        source.SkillCastEffectId, source.SkillUnlockDescription, source.SkillDescription, source.ProjectileSprite);
                    return true;
                }

            entry = null;
            return false;
        }

        public Sprite GetProjectileSpriteOrDefault(string skillId)
        {
            return TryGetResource(skillId, out var entry) && entry.ProjectileSprite != null
                ? entry.ProjectileSprite
                : defaultProjectileSprite;
        }

#if UNITY_EDITOR
        public void SetImportedData(SkillResourceEntry[] resources, Sprite defaultSprite)
        {
            entries = (SkillResourceEntry[])resources.Clone();
            defaultProjectileSprite = defaultSprite;
        }
#endif
    }
}
