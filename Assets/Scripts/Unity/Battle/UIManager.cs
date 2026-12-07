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
        [SerializeField] private BattlePresentation presentation;
        [SerializeField] private Camera battleCamera;
        [SerializeField] private RectTransform leftBar, rightBar, bottomBar, topBar;

        internal SkillResourceCatalog SkillResources => characterSkillUI != null ? characterSkillUI.SkillResources : null;

        private BattleSessionInitializer session;
        private Canvas canvas;
        private Rect lastSafeArea;
        private Vector2Int lastScreenSize;
        private Rect viewport;
        private float scale;
        private Canvas testCanvas;
        private RectTransform testArea;

        internal RectTransform BattleArea => safeArea;
        // 튜토리얼 컨트롤러가 영웅 스태미나 영역을 강조 대상으로 등록할 때 씁니다.
        internal CombatantResourceUI CharacterResources => characterResources;

        private void Awake()
        {
            canvas = GetComponent<Canvas>();
            RefreshBattleArea();
        }

        private void LateUpdate() => RefreshBattleArea();

        internal void AlignCombatantSlotsToGround(Transform heroSlot, Transform enemySlot)
        {
            if (presentation == null || battleCamera == null) return;

            heroSlot.position = presentation.AlignToGround(battleCamera, heroSlot.position);
            enemySlot.position = presentation.AlignToGround(battleCamera, enemySlot.position);
        }

        internal void Bind(Combatant character, string characterName, Combatant monster, string monsterName,
            SkillManager manager, SkillDefinition[] definitions, BattleSessionInitializer battleSession, int displaySlots = 0)
        {
            if (presentation == null || battleCamera == null || safeArea == null || characterSkillUI == null ||
                characterResources == null || monsterResources == null || characterResources == monsterResources)
                throw new InvalidOperationException("Battle UI needs a presentation, camera, battle area, skill UI and two resource panels.");

            Unbind();
            session = battleSession;
            BindResources(characterResources, character, characterName);
            BindResources(monsterResources, monster, monsterName);
            characterSkillUI.Bind(manager, definitions, RequestSkillUse, presentation, displaySlots);
            Refresh();
        }

        // 스킬 버튼 요청의 칸 번호와 결과입니다. 결과를 얻은 직후 호출됩니다.
        public event Action<int, SkillUseResult> SkillRequested;

        public SkillUseResult RequestSkillUse(int slotId)
        {
            var result = session?.TryUseCharacterSkill(slotId) ?? SkillUseResult.BattleInactive;
            SkillRequested?.Invoke(slotId, result);
            if (characterSkillUI != null) characterSkillUI.Refresh();
            return result;
        }

        internal void Refresh()
        {
            if (session != null) characterSkillUI.Refresh();
        }

        internal void Unbind()
        {
            session = null;
            if (characterSkillUI != null) characterSkillUI.Unbind();
            UnbindResources(characterResources);
            UnbindResources(monsterResources);
        }

        internal void SetTestOverlay(Canvas overlay, RectTransform area)
        {
            testCanvas = overlay;
            testArea = area;
            if (testCanvas != null && scale > 0f) ApplyOverlay(testCanvas, testArea);
        }

        private static void BindResources(CombatantResourceUI panel, Combatant state, string displayName)
        {
            panel.gameObject.SetActive(true);
            panel.Bind(state, displayName);
        }

        private static void UnbindResources(CombatantResourceUI panel)
        {
            if (panel == null) return;
            panel.Unbind();
            panel.gameObject.SetActive(false);
        }

        private void RefreshBattleArea()
        {
            var size = new Vector2Int(Screen.width, Screen.height);
            var area = Screen.safeArea;
            if (presentation == null || battleCamera == null || size.x <= 0 || size.y <= 0 ||
                area.width <= 0f || area.height <= 0f || (lastSafeArea == area && lastScreenSize == size))
                return;

            lastSafeArea = area;
            lastScreenSize = size;
            var pixelRect = presentation.FitToSafeArea(area, out scale);
            viewport = new Rect(pixelRect.x / size.x, pixelRect.y / size.y,
                pixelRect.width / size.x, pixelRect.height / size.y);
            battleCamera.rect = viewport;
            battleCamera.aspect = presentation.Aspect;
            ApplyOverlay(canvas, safeArea);
            if (testCanvas != null) ApplyOverlay(testCanvas, testArea);

            // Opaque overlay quads cover the portions the camera no longer clears.
            SetBounds(leftBar, Vector2.zero, new Vector2(viewport.xMin, 1f));
            SetBounds(rightBar, new Vector2(viewport.xMax, 0f), Vector2.one);
            SetBounds(bottomBar, new Vector2(viewport.xMin, 0f), new Vector2(viewport.xMax, viewport.yMin));
            SetBounds(topBar, new Vector2(viewport.xMin, viewport.yMax), new Vector2(viewport.xMax, 1f));
        }

        private void ApplyOverlay(Canvas overlay, RectTransform area)
        {
            // The Canvas accounts for all scaling. Normalized anchors locate the logical area.
            overlay.scaleFactor = scale;
            SetBounds(area, viewport.min, viewport.max);
        }

        private static void SetBounds(RectTransform rect, Vector2 min, Vector2 max)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
    }
}
