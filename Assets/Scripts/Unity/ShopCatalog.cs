using System;
using System.Collections.Generic;
using ThrowingWorld.Core;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    [Serializable]
    public sealed class ShopSkillAlias
    {
        public string skillId;
        public string sourceSkillId;
        public string displayName;
    }

    public sealed class ShopCatalog : ScriptableObject
    {
        public const string ResourceName = "ShopCatalog";
        [SerializeField] private ShopCandidate[] candidates = Array.Empty<ShopCandidate>();
        [SerializeField] private ShopSkillAlias[] aliases = Array.Empty<ShopSkillAlias>();
        [SerializeField] private ShopPrice[] weaponPrices = Array.Empty<ShopPrice>();
        [SerializeField] private ShopPrice[] statPrices = Array.Empty<ShopPrice>();

        public static ShopCatalog Load() => Resources.Load<ShopCatalog>(ResourceName);

        public ShopRules CreateRules(GoldCatalog gold, System.Random random) =>
            new ShopRules(candidates, weaponPrices, statPrices, gold.GetFloorValue, random);

        internal ShopSkillAlias FindAlias(string id) => Array.Find(aliases, alias => alias.skillId == id);

#if UNITY_EDITOR
        public IReadOnlyList<ShopSkillAlias> Aliases => Array.AsReadOnly(aliases);

        public void SetImportedData(ShopCandidate[] pool, ShopSkillAlias[] skills, ShopPrice[] weapons, ShopPrice[] stats)
        {
            candidates = pool;
            aliases = skills;
            weaponPrices = weapons;
            statPrices = stats;
        }
#endif
    }
}
