using System.Collections;
using System.Collections.Generic;
using UnityEngine.SceneManagement;
using System.Linq;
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
        [SerializeField] private Dropdown character;
        [SerializeField] private Dropdown characterLevel;
        [SerializeField] private Dropdown monster;
        [SerializeField] private Dropdown monsterLevel;

        private CombatantDefinition[] characters;
        private CombatantDefinition[] monsters;
        private CombatantLevel[] heroLevels;
        private CombatantLevel[] enemyLevels;

        private IEnumerator Start()
        {
            var canvas = GetComponentInParent<Canvas>();
            canvas.enabled = false;
            var battle = SceneManager.GetSceneByPath(BattleScenePath);
            if (!battle.isLoaded)
            {
                var loading = SceneManager.LoadSceneAsync(BattleScenePath, LoadSceneMode.Additive);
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
            if (session == null || session.Character == null || session.Monster == null)
            {
                Debug.LogError("BattleTest requires an initialized session in " + BattleScenePath, this);
                yield break;
            }
            canvas.enabled = true;
            characters = PopulateUnits(character, catalog.Characters, catalog.CharacterLevels, session.Character.UnitId);
            monsters = PopulateUnits(monster, catalog.Monsters, catalog.MonsterLevels, session.Monster.UnitId);
            heroLevels = PopulateLevels(characterLevel, catalog.CharacterLevels, characters[character.value].Id, 1);
            enemyLevels = PopulateLevels(monsterLevel, catalog.MonsterLevels, monsters[monster.value].Id, 1);
            character.onValueChanged.AddListener(ChangeCharacter);
            monster.onValueChanged.AddListener(ChangeMonster);
            characterLevel.onValueChanged.AddListener(Restart);
            monsterLevel.onValueChanged.AddListener(Restart);
        }

        private void OnDestroy()
        {
            if (Application.isPlaying && ownedScene.isLoaded && SceneManager.sceneCount > 1)
                SceneManager.UnloadSceneAsync(ownedScene);
        }

        private static CombatantDefinition[] PopulateUnits(Dropdown field, IReadOnlyList<CombatantDefinition> definitions,
            IReadOnlyList<CombatantLevel> levels, string current)
        {
            var entries = definitions.Where(d => d.AppearanceData != null && d.BattleViewPrefab != null &&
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

        private void ChangeCharacter(int index)
        {
            heroLevels = PopulateLevels(characterLevel, catalog.CharacterLevels, characters[index].Id, heroLevels[characterLevel.value].Level);
            Restart(0);
        }

        private void ChangeMonster(int index)
        {
            enemyLevels = PopulateLevels(monsterLevel, catalog.MonsterLevels, monsters[index].Id, enemyLevels[monsterLevel.value].Level);
            Restart(0);
        }

        private void Restart(int _)
        {
            var hero = heroLevels[characterLevel.value];
            var enemy = enemyLevels[monsterLevel.value];
            session.Events.EndBattle();
            session.Initialize(hero.Id, hero.Level, hero.MaxHp, enemy.Id, enemy.Level);
        }
    }
}
