using System;
using ThrowingWorld.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ThrowingWorld.Unity
{
    public sealed class GameManager : MonoBehaviour
    {
        public const string Lobby = "RunTest";
        public const string Arena = "RunTestBattle";
        public static GameManager Instance { get; private set; }
        public RunData CurrentRun { get; private set; }
        public bool CanEnter => !transitioning && battle == null && CurrentRun?.IsActive == true;
        public bool CanStart => !transitioning && battle == null;

        private bool transitioning;
        private BattleManager battle;
        private SkillCatalog skillCatalog;

        private void Awake()
        {
            if (Instance != null) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            SceneManager.sceneLoaded += SceneLoaded;
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= SceneLoaded;
            if (Instance == this) Instance = null;
        }

        public void StartRun(CombatantCatalog catalog, BattleCharacterData hero, CharacterSkillLoadout loadout)
        {
            if (!CanStart) return;
            var stats = catalog.LoadCharacter(catalog.FindCharacter(hero), 1, null);
            CurrentRun = new RunData(stats, 1, Array.ConvertAll(loadout.ResolveSkills(), skill => skill.Id));
            skillCatalog = loadout.Catalog;
        }

        public void EnterBattle()
        {
            if (!CanEnter) return;
            Load(Arena);
        }

        private void Load(string scene)
        {
            transitioning = true;
            try { SceneManager.LoadSceneAsync(scene); }
            catch { transitioning = false; throw; }
        }

        private void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!transitioning) return;
            if (scene.name == Arena)
            {
                BattleSessionInitializer initializer = null;
                foreach (var root in scene.GetRootGameObjects())
                {
                    initializer = root.GetComponentInChildren<BattleSessionInitializer>();
                    if (initializer != null) break;
                }
                if (initializer == null) throw new InvalidOperationException("RunTestBattle needs a battle initializer.");
                initializer.InitializeRun(CurrentRun, skillCatalog);
                battle = initializer.Manager;
                battle.Result += HandleResult;
            }
            transitioning = false;
        }

        private void HandleResult(BattleManager session, bool victory, float hp)
        {
            if (battle != session || transitioning) return;
            battle.Result -= HandleResult;
            battle = null;
            CurrentRun.ApplyBattleResult(victory, hp);
            Load(Lobby);
        }
    }
}
