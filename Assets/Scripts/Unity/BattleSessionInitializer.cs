using System;
using ThrowingWorld.Core;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    public sealed class BattleSessionInitializer : MonoBehaviour
    {
        private const string HeroSlotName = "HeroSlot";
        private const string EnemySlotName = "EnemySlot";

        [SerializeField] private CombatantCatalog catalog;
        [SerializeField] private Transform heroSlot;
        [SerializeField] private Transform enemySlot;
        [SerializeField] private BattleCharacterData previewCharacter;
        [SerializeField] private BattleMonsterData previewMonster;

        public CombatantView Character { get; private set; }
        public CombatantView Monster { get; private set; }
        public BattleViewEvents Events { get; } = new();

        private void Start()
        {
            if (Character != null || Monster != null || (previewCharacter == null && previewMonster == null))
                return;

            // The scene preview starts at level one with full HP. Live sessions supply the run's HP.
            Validate();
            StartSession(catalog.FindCharacter(previewCharacter), 1, null, catalog.FindMonster(previewMonster), 1);
        }

        public void Initialize(string characterId, int characterLevel, float currentHp, string monsterId, int monsterLevel)
        {
            EnsureNoSession();
            Validate();
            StartSession(catalog.FindCharacter(characterId), characterLevel, currentHp,
                catalog.FindMonster(monsterId), monsterLevel);
        }

        public void Initialize(BattleCharacterData character, int characterLevel, float currentHp,
            BattleMonsterData monster, int monsterLevel)
        {
            EnsureNoSession();
            Validate();
            StartSession(catalog.FindCharacter(character), characterLevel, currentHp,
                catalog.FindMonster(monster), monsterLevel);
        }

        public void SetCatalog(CombatantCatalog value)
        {
            EnsureNoSession();
            catalog = value != null ? value : throw new ArgumentNullException(nameof(value));
        }

        public void SetSlots(Transform hero, Transform enemy)
        {
            EnsureNoSession();
            heroSlot = hero;
            enemySlot = enemy;
        }

        public void Validate()
        {
            if (catalog == null) throw new InvalidOperationException("A converted CombatantCatalog is required.");
            if (heroSlot == null || !heroSlot.gameObject.activeInHierarchy)
                throw new InvalidOperationException($"{HeroSlotName} must reference an active Transform.");
            if (enemySlot == null || !enemySlot.gameObject.activeInHierarchy)
                throw new InvalidOperationException($"{EnemySlotName} must reference an active Transform.");
            if (heroSlot == enemySlot)
                throw new InvalidOperationException($"{HeroSlotName} and {EnemySlotName} must be different Transforms.");
        }

        private void StartSession(CombatantDefinition character, int characterLevel, float? currentHp,
            CombatantDefinition monster, int monsterLevel)
        {
            var heroContext = $"{catalog.Describe(CombatantCatalog.CharactorsList, character.Id)} / {HeroSlotName}";
            var enemyContext = $"{catalog.Describe(CombatantCatalog.MonstersList, monster.Id)} / {EnemySlotName}";
            var heroPrefab = ValidateView(character, heroContext);
            var enemyPrefab = ValidateView(monster, enemyContext);
            if (character.Id == monster.Id)
                throw new InvalidOperationException($"{heroContext} and {enemyContext} share a unit ID.");

            var heroState = catalog.LoadCharacter(character, characterLevel, currentHp).CreateCombatant();
            var enemyState = catalog.LoadMonster(monster, monsterLevel).CreateCombatant();

            try
            {
                Character = CreateView(heroPrefab, character.AppearanceData, heroSlot, heroState, faceRight: false);
                Monster = CreateView(enemyPrefab, monster.AppearanceData, enemySlot, enemyState, faceRight: true);
                Events.Attacked += OnAttacked;
                Events.Hit += OnHit;
                Events.Died += OnDied;
                Events.BattleEnded += DisposePartial;
            }
            catch
            {
                DisposePartial();
                throw;
            }
        }

        private static CombatantView ValidateView(CombatantDefinition definition, string context)
        {
            var prefab = definition.BattleViewPrefab;
            if (prefab == null)
                throw new InvalidOperationException($"{context}: missing Battle View Prefab.");
            if (!prefab.TryGetComponent<CombatantView>(out var view))
                throw new InvalidOperationException($"{context}, prefab '{prefab.name}': missing root CombatantView.");

            var issue = view.FindPrefabIssue();
            if (issue != null)
                throw new InvalidOperationException($"{context}, prefab '{prefab.name}': {issue}");
            if (definition.AppearanceData == null)
                throw new InvalidOperationException($"{context}: missing Appearance Data.");
            return view;
        }

        private static CombatantView CreateView(CombatantView prefab, PixemCharacterData_SO data, Transform slot,
            Combatant state, bool faceRight)
        {
            var instance = Instantiate(prefab, slot.position, slot.rotation, slot);
            try
            {
                instance.Initialize(state, data, faceRight);
                return instance;
            }
            catch
            {
                Release(instance.gameObject);
                throw;
            }
        }

        public void DisposePartial()
        {
            Events.Attacked -= OnAttacked;
            Events.Hit -= OnHit;
            Events.Died -= OnDied;
            Events.BattleEnded -= DisposePartial;

            if (Character != null) Release(Character.gameObject);
            if (Monster != null) Release(Monster.gameObject);
            Character = null;
            Monster = null;
        }

        private void EnsureNoSession()
        {
            if (Character != null || Monster != null)
                throw new InvalidOperationException("Dispose the existing session before initializing again.");
        }

        private CombatantView FindView(string unitId)
        {
            if (Character != null && Character.UnitId == unitId) return Character;
            if (Monster != null && Monster.UnitId == unitId) return Monster;
            return null;
        }

        private void OnAttacked(string unitId, BattleAttack attack) => FindView(unitId)?.PlayAttack(attack);
        private void OnHit(string unitId) => FindView(unitId)?.PlayHit();
        private void OnDied(string unitId) => FindView(unitId)?.PlayDeath();
        private void OnDisable() => DisposePartial();

        private static void Release(GameObject instance)
        {
            instance.SetActive(false);
            if (Application.isPlaying) Destroy(instance);
            else DestroyImmediate(instance);
        }
    }
}
