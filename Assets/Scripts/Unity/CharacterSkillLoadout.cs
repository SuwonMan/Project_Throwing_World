using System;
using System.Collections.Generic;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    [CreateAssetMenu(menuName = "Throwing World/Character Skill Loadout")]
    public sealed class CharacterSkillLoadout : ScriptableObject
    {
        private enum SlotCountOption
        {
            [InspectorName("3")] Three = 3,
            [InspectorName("4")] Four = 4,
            [InspectorName("5")] Five = 5
        }

        [SerializeField] private SkillCatalog catalog;
        [SerializeField] private SlotCountOption slotCount = SlotCountOption.Three;

        // Keep all five IDs when the active slot count is reduced.
        [SerializeField] private string[] skillIds = new string[5];

        public SkillCatalog Catalog => catalog;
        public int SlotCount => (int)slotCount;

        public string GetSkillId(int slotId) =>
            skillIds != null && slotId >= 1 && slotId <= skillIds.Length ? skillIds[slotId - 1] : null;

        public string GetSlotError(int slotId, out SkillDefinition definition) =>
            GetSlotError(slotId, out definition, validateLane: true);

        private string GetSlotError(int slotId, out SkillDefinition definition, bool validateLane)
        {
            definition = null;
            var id = GetSkillId(slotId);
            var label = $"Slot {slotId} (skill_id '{id ?? ""}')";
            if (string.IsNullOrWhiteSpace(id))
                return $"{label}: assign a skill.";
            if (catalog == null)
                return $"{label}: assign a SkillCatalog.";
            if (!catalog.TryGetSkill(id, out definition))
                return $"{label}: skill was not found in '{catalog.name}'.";
            if (!(definition.MaxCooldownSec >= 0f && definition.MaxCooldownSec < float.PositiveInfinity) ||
                !(definition.StaminaCost >= 0f && definition.StaminaCost < float.PositiveInfinity) ||
                (validateLane && (definition.LaneId < 1 || definition.LaneId > 3)) ||
                string.IsNullOrWhiteSpace(definition.DisplayName))
                return $"{label}: invalid display name, lane, cooldown or stamina cost.";

            return null;
        }

        internal SkillDefinition[] ResolveSkills()
        {
            if (SlotCount < 3 || SlotCount > 5)
                throw new InvalidOperationException($"'{name}' must have 3, 4 or 5 active skill slots.");

            var definitions = new SkillDefinition[SlotCount];
            var errors = new List<string>();
            for (var i = 0; i < definitions.Length; i++)
            {
                var error = GetSlotError(i + 1, out definitions[i], validateLane: false);
                if (error != null) errors.Add(error);
            }

            if (errors.Count > 0)
                throw new InvalidOperationException($"Invalid character skill loadout '{name}':\n{string.Join("\n", errors)}");

            return definitions;
        }
    }
}
