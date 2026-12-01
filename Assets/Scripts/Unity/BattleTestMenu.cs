using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine.SceneManagement;
using System.Linq;
using ThrowingWorld.Core;
using UnityEngine;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    [DefaultExecutionOrder(100)]
    public sealed class BattleTestMenu : MonoBehaviour
    {
        private const string BattleScenePath = "Assets/Scenes/Battle.unity";
        private BattleSessionInitializer session;
        private CombatantCatalog catalog => session.Catalog;
        private Scene ownedScene;
        [SerializeField] private RectTransform battleArea;
        [SerializeField] private Dropdown character;
        [SerializeField] private Dropdown maxHpLevel;
        [SerializeField] private Dropdown maxStaminaLevel;
        [SerializeField] private Dropdown staminaRegenLevel;
        [SerializeField] private Dropdown monster;
        [SerializeField] private Dropdown monsterLevel;
        [SerializeField] private GameObject[] monsterPreviewPrefabs = Array.Empty<GameObject>();

        [SerializeField] private Dropdown slotCount;
        [SerializeField] private Dropdown[] slotSkills;
        [SerializeField] private Text inputError;

        private SkillDefinition[] availableSkills;
        private const int MinimumSlots = 3;

        private CombatantDefinition[] characters;
        private CombatantDefinition[] monsters;
        private CombatantLevel[] enemyLevels;
        private CombatantDefinition previewMonsterData;
        private GameObject[] additionalMonsterPreviews;

        private GameObject SelectedMonsterPreview => monster.value < monsters.Length
            ? null : additionalMonsterPreviews[monster.value - monsters.Length];

        private IEnumerator Start()
        {
            var canvas = GetComponentInParent<Canvas>();
            canvas.enabled = false;
            var battle = SceneManager.GetSceneByPath(BattleScenePath);
            if (!battle.isLoaded)
            {
#if UNITY_EDITOR
                // 테스트 씬은 빌드 목록의 활성 여부와 관계없이 에디터에서 실행할 수 있어야 합니다.
                var loading = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                    BattleScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
#else
                var loading = SceneManager.LoadSceneAsync(BattleScenePath, LoadSceneMode.Additive);
#endif
                loading.completed += _ =>
                {
                    var loadedScene = SceneManager.GetSceneByPath(BattleScenePath);
                    if (this != null) ownedScene = loadedScene;
                    else if (loadedScene.isLoaded && SceneManager.sceneCount > 1)
                        SceneManager.UnloadSceneAsync(loadedScene);
                };
                yield return loading;
                battle = SceneManager.GetSceneByPath(BattleScenePath);
            }

            foreach (var root in battle.GetRootGameObjects())
            {
                session = root.GetComponentInChildren<BattleSessionInitializer>();
                if (session != null) break;
            }
            // Let the original scene start its configured preview before reading its combatants.
            yield return null;
            if (session != null && battleArea != null) session.BattleUI.SetTestOverlay(canvas, battleArea);
            canvas.enabled = true;
            if (session == null || session.Character == null || session.Monster == null)
            {
                inputError.text = "BattleTest requires an initialized Battle scene.";
                yield break;
            }
            if (GameManager.Instance?.IsRunArena(battle) == true)
            {
                inputError.text = "BattleTest controls require a standalone battle.";
                yield break;
            }
            characters = PopulateUnits(character, catalog.Characters, catalog.CharacterLevels, session.Character.UnitId);
            monsters = PopulateUnits(monster, catalog.Monsters, catalog.MonsterLevels, session.Monster.UnitId);
            additionalMonsterPreviews = monsterPreviewPrefabs.Where(prefab => prefab != null &&
                !monsters.Any(definition => definition.BattleViewPrefab == prefab)).Distinct().ToArray();
            if (additionalMonsterPreviews.Length > 0)
            {
                previewMonsterData = catalog.FindMonster(session.Monster.UnitId);
                monster.AddOptions(additionalMonsterPreviews.Select(PreviewLabel).ToList());
            }
            PopulateCharacterLevels();
            enemyLevels = PopulateLevels(monsterLevel, catalog.MonsterLevels, monsters[monster.value].Id, 1);
            BindLoadout(session.DefaultSkillLoadout);
            character.onValueChanged.AddListener(ChangeCharacter);
            monster.onValueChanged.AddListener(ChangeMonster);
            maxHpLevel.onValueChanged.AddListener(Restart);
            maxStaminaLevel.onValueChanged.AddListener(Restart);
            staminaRegenLevel.onValueChanged.AddListener(Restart);
            monsterLevel.onValueChanged.AddListener(Restart);
        }

        private void OnDestroy()
        {
            if (session != null && battleArea != null) session.BattleUI.SetTestOverlay(null, null);
            if (Application.isPlaying && ownedScene.isLoaded && SceneManager.sceneCount > 1)
                SceneManager.UnloadSceneAsync(ownedScene);
        }

        private static string PreviewLabel(GameObject prefab) =>
            prefab.TryGetComponent<PixemSaveCharacter>(out _) ? "[Legacy] " + prefab.name : prefab.name;

        private static CombatantDefinition[] PopulateUnits(Dropdown field, IReadOnlyList<CombatantDefinition> definitions,
            IReadOnlyList<CombatantLevel> levels, string current)
        {
            var entries = definitions.Where(d => d.BattleViewPrefab != null &&
                levels.Any(row => row.Id == d.Id)).ToArray();
            field.ClearOptions();
            field.AddOptions(entries.Select(d => string.IsNullOrWhiteSpace(d.DisplayName) ? d.Id : d.DisplayName).ToList());
            field.SetValueWithoutNotify(System.Array.FindIndex(entries, d => d.Id == current));
            return entries;
        }

        private static CombatantLevel[] PopulateLevels(Dropdown field, IReadOnlyList<CombatantLevel> levels,
            string id, int preferred)
        {
            var entries = levels.Where(row => row.Id == id).GroupBy(row => row.Level)
                .Select(group => group.First()).OrderBy(row => row.Level).ToArray();
            field.ClearOptions();
            field.AddOptions(entries.Select(row => row.Level.ToString()).ToList());
            field.SetValueWithoutNotify(Mathf.Max(0, System.Array.FindIndex(entries, row => row.Level == preferred)));
            return entries;
        }

        private void BindLoadout(CharacterSkillLoadout source)
        {
            availableSkills = source.Catalog.Skills.ToArray();
            var names = availableSkills.Select(skill => skill.DisplayName).ToList();
            slotCount.ClearOptions();
            slotCount.AddOptions(Enumerable.Range(MinimumSlots, slotSkills.Length - MinimumSlots + 1)
                .Select(count => count.ToString()).ToList());
            slotCount.SetValueWithoutNotify(source.SlotCount - MinimumSlots);
            for (int i = 0; i < slotSkills.Length; i++)
            {
                var field = slotSkills[i];
                field.ClearOptions();
                field.AddOptions(names);
                int index = System.Array.FindIndex(availableSkills, skill => skill.Id == source.GetSkillId(i + 1));
                field.SetValueWithoutNotify(Mathf.Max(0, index));
                field.onValueChanged.AddListener(Restart);
            }
            UpdateSlotVisibility();
            slotCount.onValueChanged.AddListener(_ =>
            {
                UpdateSlotVisibility();
                Restart(0);
            });
        }

        private void UpdateSlotVisibility()
        {
            for (int i = 0; i < slotSkills.Length; i++)
                slotSkills[i].transform.parent.gameObject.SetActive(i < MinimumSlots + slotCount.value);
        }

        private void ChangeCharacter(int index)
        {
            PopulateCharacterLevels();
            Restart(0);
        }

        private void PopulateCharacterLevels()
        {
            var initial = catalog.GetInitialCharacterStatLevels(characters[character.value].Id);
            var caps = catalog.GetMaxCharacterStatLevels();
            PopulateLevels(maxHpLevel, initial.MaxHpLevel, caps.MaxHpLevel);
            PopulateLevels(maxStaminaLevel, initial.MaxStaminaLevel, caps.MaxStaminaLevel);
            PopulateLevels(staminaRegenLevel, initial.StaminaRegenLevel, caps.StaminaRegenLevel);
        }

        private static void PopulateLevels(Dropdown field, int initial, int cap)
        {
            field.ClearOptions();
            field.AddOptions(Enumerable.Range(1, cap).Select(level => level.ToString()).ToList());
            field.SetValueWithoutNotify(initial - 1);
        }

        private void ChangeMonster(int _)
        {
            var preview = SelectedMonsterPreview;
            var selected = preview == null ? monsters[monster.value]
                : preview.TryGetComponent<BattlePreviewMonsterSource>(out var source)
                    ? catalog.FindMonster(source.MonsterId)
                    : previewMonsterData;
            enemyLevels = PopulateLevels(monsterLevel, catalog.MonsterLevels, selected.Id, enemyLevels[monsterLevel.value].Level);
            Restart(0);
        }

        private void Restart(int _) =>
            TryRestart(new CharacterStatLevels(maxHpLevel.value + 1, maxStaminaLevel.value + 1, staminaRegenLevel.value + 1));

        public bool TryRestart(CharacterStatLevels levels)
        {
            try
            {
                if (session == null || characters == null || GameManager.Instance?.IsRunArena(session.gameObject.scene) == true)
                    throw new InvalidOperationException("BattleTest controls require a standalone battle.");
                var hero = catalog.LoadCharacter(characters[character.value].Id, levels);
                var enemy = enemyLevels[monsterLevel.value];
                var loadout = new SkillDefinition[MinimumSlots + slotCount.value];
                for (int i = 0; i < loadout.Length; i++)
                    loadout[i] = availableSkills[slotSkills[i].value];
                session.Events.EndBattle();
                session.InitializeTestBattle(hero, enemy, loadout, SelectedMonsterPreview);
                inputError.text = "";
                return true;
            }
            catch (Exception error) when (error is ArgumentException or KeyNotFoundException or InvalidOperationException)
            {
                inputError.text = error.Message;
                return false;
            }
        }
    }
}
