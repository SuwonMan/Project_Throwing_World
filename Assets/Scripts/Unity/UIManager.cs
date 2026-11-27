using System;
using ThrowingWorld.Core;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    public sealed class UIManager : MonoBehaviour
    {
        [SerializeField] private RectTransform safeArea;
        [SerializeField] private CharacterSkillUI characterSkillUI;
        [SerializeField] private CombatantResourceUI characterResources;
        [SerializeField] private CombatantResourceUI monsterResources;

        internal SkillResourceCatalog SkillResources => characterSkillUI != null ? characterSkillUI.SkillResources : null;

        private BattleSessionInitializer session;
        private Rect lastSafeArea;
        private Vector2Int lastScreenSize;

        internal void Bind(Combatant character, Combatant monster, SkillManager manager,
            SkillDefinition[] definitions, BattleSessionInitializer battleSession)
        {
            if (safeArea == null || characterSkillUI == null || characterResources == null ||
                monsterResources == null || characterResources == monsterResources)
                throw new InvalidOperationException("Battle UI needs a Safe Area, character skill UI and two resource panels.");

            Unbind();
            session = battleSession;
            BindResources(characterResources, character);
            BindResources(monsterResources, monster);
            characterSkillUI.Bind(manager, definitions, RequestSkillUse);
            Refresh();
        }

        public SkillUseResult RequestSkillUse(int slotId)
        {
            var result = session?.TryUseCharacterSkill(slotId) ?? SkillUseResult.BattleInactive;
            if (characterSkillUI != null) characterSkillUI.Refresh();
            return result;
        }

        internal void Refresh()
        {
            if (session == null) return;
            RefreshSafeArea();
            characterSkillUI.FitToWidth(safeArea.rect.width);
            characterSkillUI.Refresh();
        }

        internal void Unbind()
        {
            session = null;
            if (characterSkillUI != null) characterSkillUI.Unbind();
            UnbindResources(characterResources);
            UnbindResources(monsterResources);
        }

        private static void BindResources(CombatantResourceUI panel, Combatant state)
        {
            panel.gameObject.SetActive(true);
            panel.Bind(state);
        }

        private static void UnbindResources(CombatantResourceUI panel)
        {
            if (panel == null) return;
            panel.Unbind();
            panel.gameObject.SetActive(false);
        }

        private void RefreshSafeArea()
        {
            var size = new Vector2Int(Screen.width, Screen.height);
            if (size.x <= 0 || size.y <= 0) return;

            var area = Screen.safeArea;
            if (lastSafeArea == area && lastScreenSize == size) return;

            lastSafeArea = area;
            lastScreenSize = size;
            safeArea.anchorMin = new Vector2(area.xMin / size.x, area.yMin / size.y);
            safeArea.anchorMax = new Vector2(area.xMax / size.x, area.yMax / size.y);
            safeArea.offsetMin = Vector2.zero;
            safeArea.offsetMax = Vector2.zero;
        }
    }
}
