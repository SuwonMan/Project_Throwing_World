using System;
using ThrowingWorld.Core;
using UnityEngine;
using UnityEngine.UI;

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
        private GameObject[] emptySlots;
        private Func<int, SkillUseResult> requestSkill;

        private const string EmptySlotName = "EmptySlot";
        private static readonly Color EmptySlotColor = new(0.2f, 0.2f, 0.2f, 0.5f);

        internal void Bind(SkillManager manager, SkillDefinition[] definitions,
            Func<int, SkillUseResult> request, BattlePresentation presentation, int displaySlots = 0)
        {
            group = (RectTransform)transform;
            if (buttonPrefab == null) throw new InvalidOperationException("Character skill UI needs a button prefab.");

            skills = manager;
            requestSkill = request;
            buttons = new BattleSkillButton[definitions.Length];
            var slotCount = Math.Max(buttons.Length, displaySlots);
            var buttonSize = presentation.SkillButtonSize;
            var groupWidth = presentation.SkillGroupWidth(slotCount);
            group.sizeDelta = new Vector2(groupWidth, buttonSize.y);
            Vector2 SlotPosition(int index) => new(
                (buttonSize.x - groupWidth) / 2f + index * (buttonSize.x + presentation.SkillButtonGap), 0f);
            for (var i = 0; i < buttons.Length; i++)
            {
                var view = Instantiate(buttonPrefab, group);
                GameFont.Apply(view.gameObject);
                buttons[i] = view;
                var rect = (RectTransform)view.transform;
                rect.sizeDelta = buttonSize;
                rect.anchoredPosition = SlotPosition(i);
                var skill = definitions[i];
                var sprite = skillResourceCatalog != null && skillResourceCatalog.TryGetResource(skill.Id, out var resource)
                    ? resource.ProjectileSprite : null;
                // The projectile fallback is a black block, never a button icon.
                if (sprite != null && sprite == skillResourceCatalog.DefaultProjectileSprite) sprite = null;
                SkillSpriteSilhouette silhouette = null;
                if (sprite != null) skillResourceCatalog.TryGetSilhouette(sprite, out silhouette);
                view.Bind(i + 1, skill, sprite, silhouette, presentation, HandleClick);
            }

            // 스킬이 없는 표시 칸은 누를 수 없는 빈 틀로만 보여줍니다.
            emptySlots = new GameObject[slotCount - buttons.Length];
            var frameSource = buttonPrefab.GetComponent<Image>();
            for (var i = 0; i < emptySlots.Length; i++)
            {
                var frame = new GameObject(EmptySlotName, typeof(RectTransform), typeof(Image));
                emptySlots[i] = frame;
                frame.layer = gameObject.layer;
                var rect = (RectTransform)frame.transform;
                rect.SetParent(group, false);
                rect.sizeDelta = buttonSize;
                rect.anchoredPosition = SlotPosition(buttons.Length + i);
                var image = frame.GetComponent<Image>();
                if (frameSource != null)
                {
                    image.sprite = frameSource.sprite;
                    image.type = frameSource.type;
                }
                image.color = EmptySlotColor;
                image.raycastTarget = false;
            }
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
            if (emptySlots != null)
            {
                foreach (var frame in emptySlots)
                    if (frame != null) Release(frame);
                emptySlots = null;
            }
            if (buttons == null) return;

            foreach (var view in buttons)
            {
                if (view == null) continue;
                view.Unbind();
                Release(view.gameObject);
            }

            buttons = null;
        }

        private static void Release(GameObject instance)
        {
            instance.SetActive(false);
            if (Application.isPlaying) Destroy(instance);
            else DestroyImmediate(instance);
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
