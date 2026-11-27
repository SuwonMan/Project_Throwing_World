using System;
using ThrowingWorld.Core;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    public sealed class CharacterSkillUI : MonoBehaviour
    {
        [SerializeField] private BattleSkillButton buttonPrefab;
        [SerializeField] private SkillResourceCatalog skillResourceCatalog;

        internal SkillResourceCatalog SkillResources => skillResourceCatalog;

        private RectTransform group;
        private SkillManager skills;
        private BattleSkillButton[] buttons;
        private Func<int, SkillUseResult> requestSkill;

        internal void Bind(SkillManager manager, SkillDefinition[] definitions,
            Func<int, SkillUseResult> request)
        {
            group = (RectTransform)transform;
            if (buttonPrefab == null || !(buttonPrefab.transform is RectTransform prefabRect) ||
                prefabRect.rect.width <= 0f || group.rect.width <= 0f)
                throw new InvalidOperationException("Character skill UI needs a valid group and button prefab.");

            skills = manager;
            requestSkill = request;
            buttons = new BattleSkillButton[definitions.Length];
            var buttonWidth = prefabRect.rect.width;
            var groupWidth = group.rect.width;
            var gap = (groupWidth - buttons.Length * buttonWidth) / (buttons.Length - 1);
            for (var i = 0; i < buttons.Length; i++)
            {
                var view = Instantiate(buttonPrefab, group);
                GameFont.Apply(view.gameObject);
                buttons[i] = view;
                ((RectTransform)view.transform).anchoredPosition =
                    new Vector2((buttonWidth - groupWidth) / 2f + i * (buttonWidth + gap), 0f);
                var skill = definitions[i];
                var sprite = skillResourceCatalog != null ? skillResourceCatalog.GetProjectileSpriteOrDefault(skill.Id) : null;
                view.Bind(i + 1, skill, sprite, HandleClick);
            }
        }

        internal void FitToWidth(float availableWidth)
        {
            if (group == null) return;
            var scale = Mathf.Clamp01(availableWidth / group.rect.width);
            var targetScale = new Vector3(scale, scale, 1f);
            if (group.localScale != targetScale) group.localScale = targetScale;
        }

        internal void Refresh()
        {
            if (buttons == null) return;
            for (var i = 0; i < buttons.Length; i++)
                RefreshButton(i + 1);
        }

        internal void Unbind()
        {
            skills = null;
            requestSkill = null;
            if (buttons == null) return;

            foreach (var view in buttons)
            {
                if (view == null) continue;
                view.Unbind();
                view.gameObject.SetActive(false);
                if (Application.isPlaying) Destroy(view.gameObject);
                else DestroyImmediate(view.gameObject);
            }

            buttons = null;
        }

        private void HandleClick(int slotId)
        {
            if (skills == null || !skills.IsInputReady(slotId)) return;
            var view = buttons[slotId - 1];
            if (!view.TryLockRequest()) return;

            var manager = skills;
            var result = SkillUseResult.BattleInactive;
            try
            {
                result = requestSkill(slotId);
            }
            finally
            {
                if (skills == manager)
                {
                    view.ReceiveResult(result);
                    RefreshButton(slotId);
                }
            }
        }

        private void RefreshButton(int slotId) =>
            buttons[slotId - 1].Refresh(skills.GetRemainingCooldown(slotId), skills.IsInputReady(slotId));
    }
}
