using System;
using System.Collections.Generic;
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
        [SerializeField] private CharacterSkillLoadout characterSkillLoadout;
        [SerializeField] private UIManager skillUI;
        [SerializeField] private ProjectileCatalog projectileCatalog;
        [SerializeField] private ProjectileResourceCatalog projectileResourceCatalog;
        [SerializeField, Min(0.01f)] private float upperLaneHeight = 3f;
        [SerializeField, Min(0.01f)] private float middleLaneHeight = 1.5f;

        private enum RegenPhase { Inactive, Running, Paused }

        private RegenPhase regenPhase;
        private int projectileResumeFrame = -1;
        private SkillDefinition[] equippedSkills;
        private BoxCollider2D characterHitbox;
        private BoxCollider2D monsterHitbox;
        private readonly HashSet<BattleProjectile> projectiles = new();

        public CombatantView Character { get; private set; }
        public CombatantView Monster { get; private set; }
        public CharacterSkillManager CharacterSkills { get; private set; }
        public MonsterPattern MonsterPattern { get; private set; }
        public IReadOnlyDictionary<string, ResolvedMonsterSkill> MonsterSkills { get; private set; }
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

        public void SetSkillLoadout(CharacterSkillLoadout value)
        {
            EnsureNoSession();
            characterSkillLoadout = value != null ? value : throw new ArgumentNullException(nameof(value));
        }

        public void SetPaused(bool paused)
        {
            if (!paused && regenPhase == RegenPhase.Paused)
                projectileResumeFrame = Time.frameCount;
            if (regenPhase != RegenPhase.Inactive)
                regenPhase = paused ? RegenPhase.Paused : RegenPhase.Running;

            CharacterSkills?.SetPaused(paused, Time.frameCount);
            if (skillUI != null) skillUI.Refresh();
        }

        public SkillUseResult TryUseCharacterSkill(int slotId)
        {
            var skills = CharacterSkills;
            if (skills == null) return SkillUseResult.BattleInactive;

            BattleProjectile prepared = null;
            var activated = false;
            try
            {
                var result = skills.TryUseSkill(slotId, Time.frameCount,
                    () => TryPrepareProjectile(equippedSkills[slotId - 1], out prepared));
                // A synchronous stamina listener can end or replace the session.
                if (result == SkillUseResult.Success && CharacterSkills == skills)
                {
                    prepared.Activate();
                    activated = true;
                }
                return result;
            }
            finally
            {
                if (!activated && prepared != null && projectiles.Remove(prepared))
                    Release(prepared.gameObject);
            }
        }

        private bool TryPrepareProjectile(SkillDefinition skill, out BattleProjectile projectile)
        {
            projectile = null;
            if (skill.LaneId < 1 || skill.LaneId > 3 || projectileCatalog == null || projectileResourceCatalog == null ||
                !projectileCatalog.TryGetProjectile(skill.ProjectileId, out var definition) ||
                !(definition.ProjectileArrivalTime > 0f && float.IsFinite(definition.ProjectileArrivalTime)) ||
                !(definition.ProjectileRotationSpeed >= 0f && float.IsFinite(definition.ProjectileRotationSpeed)) ||
                !projectileResourceCatalog.TryGetResource(skill.ProjectileId, out var resource) ||
                !(resource.ProjectileSize > 0f && float.IsFinite(resource.ProjectileSize)) ||
                !IsActiveHitbox(characterHitbox) || !IsActiveHitbox(monsterHitbox))
                return false;

            var sprite = projectileResourceCatalog.GetProjectileSpriteOrDefault(skill.ProjectileId);
            if (sprite == null) return false;

            Physics2D.SyncTransforms();
            var source = characterHitbox.bounds;
            var target = monsterHitbox.bounds;
            if (source.size.x <= 0f || source.size.y <= 0f || target.size.x <= 0f || target.size.y <= 0f)
                return false;

            var start = new Vector2(source.max.x, source.center.y);
            var end = new Vector2(target.max.x, target.center.y);
            var height = skill.LaneId switch { 1 => upperLaneHeight, 2 => middleLaneHeight, _ => 0f };
            projectile = BattleProjectile.Prepare(this, Character, Monster, monsterHitbox, skill, definition,
                sprite, resource.ProjectileSize, start, end, height);
            projectiles.Add(projectile);
            return true;
        }

        private static bool IsActiveHitbox(BoxCollider2D hitbox) =>
            hitbox != null && hitbox.isActiveAndEnabled && hitbox.isTrigger;

        internal bool CanAdvanceProjectile =>
            CharacterSkills?.IsRunning == true && Time.frameCount != projectileResumeFrame;

        internal void FinishProjectile(BattleProjectile projectile, Vector2? contact)
        {
            if (!projectiles.Remove(projectile)) return;
            try
            {
                if (contact.HasValue && projectile.Owner == Character && projectile.Target == Monster)
                    Events.PublishProjectileHit(projectile, contact.Value);
            }
            finally
            {
                Release(projectile.gameObject);
            }
        }

        private void OnValidate()
        {
            if (!(middleLaneHeight >= 0.01f && middleLaneHeight < float.MaxValue / 8f)) middleLaneHeight = 1.5f;
            if (!(upperLaneHeight > middleLaneHeight && upperLaneHeight <= float.MaxValue / 4f))
                upperLaneHeight = Mathf.Max(3f, middleLaneHeight * 2f);
        }

        private bool CanTickRegen =>
            regenPhase == RegenPhase.Running && Character != null && Monster != null &&
            Character.State.CurrentHp > 0f && Monster.State.CurrentHp > 0f;

        private void FixedUpdate()
        {
            if (!CanTickRegen) return;

            var monster = Monster;
            Character.State.TickRegen(Time.fixedDeltaTime);
            if (Monster == monster && CanTickRegen)
                monster.State.TickRegen(Time.fixedDeltaTime);
        }

        private void LateUpdate()
        {
            CharacterSkills?.TickCooldowns(Time.deltaTime, Time.frameCount);
            if (skillUI != null) skillUI.Refresh();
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
            var monsterData = catalog.LoadMonster(monster, monsterLevel);
            var enemyState = monsterData.CreateCombatant();
            if (catalog.MonsterPatterns == null)
                throw new InvalidOperationException($"Monster.csv [{monster.Id}]: missing MonsterPatternCatalog.");
            var pattern = catalog.MonsterPatterns.Find(monsterData);
            var slots = catalog.MonsterPatterns.ResolveSkills(pattern);
            if (skillUI != null && characterSkillLoadout == null)
                throw new InvalidOperationException("Battle skill UI requires a CharacterSkillLoadout.");

            var definitions = characterSkillLoadout != null ? characterSkillLoadout.ResolveSkills() : null;

            try
            {
                MonsterPattern = pattern;
                MonsterSkills = slots;
                Character = CreateView(heroPrefab, character.AppearanceData, heroSlot, heroState, faceRight: false);
                Monster = CreateView(enemyPrefab, monster.AppearanceData, enemySlot, enemyState, faceRight: true);
                characterHitbox = Character.GetComponent<BoxCollider2D>();
                monsterHitbox = Monster.GetComponent<BoxCollider2D>();
                Events.Attacked += OnAttacked;
                Events.Hit += OnHit;
                Events.Died += OnDied;
                Events.BattleEnded += DisposePartial;
                if (definitions != null)
                {
                    equippedSkills = definitions;
                    CharacterSkills = new CharacterSkillManager(heroState, Array.ConvertAll(definitions,
                        skill => new SkillSlotSettings(skill.StaminaCost, skill.MaxCooldownSec)));
                    CharacterSkills.StartBattle(Time.frameCount);
                    if (skillUI != null) skillUI.Bind(Character.State, Monster.State, CharacterSkills, definitions, this);
                }

                regenPhase = RegenPhase.Running;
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
            regenPhase = RegenPhase.Inactive;

            Events.Attacked -= OnAttacked;
            Events.Hit -= OnHit;
            Events.Died -= OnDied;
            Events.BattleEnded -= DisposePartial;

            CharacterSkills?.Stop();
            CharacterSkills = null;
            equippedSkills = null;
            MonsterSkills = null;
            MonsterPattern = null;
            characterHitbox = null;
            monsterHitbox = null;
            projectileResumeFrame = -1;
            foreach (var projectile in projectiles)
                if (projectile != null) Release(projectile.gameObject);
            projectiles.Clear();
            if (skillUI != null) skillUI.Unbind();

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
        private void OnDied(string unitId)
        {
            var view = FindView(unitId);
            if (view == null) return;
            regenPhase = RegenPhase.Inactive;
            if (view == Character)
            {
                CharacterSkills?.MarkOwnerDefeated();
                if (skillUI != null) skillUI.Refresh();
            }
            view.PlayDeath();
        }
        private void OnDisable() => DisposePartial();

        private static void Release(GameObject instance)
        {
            instance.SetActive(false);
            if (Application.isPlaying) Destroy(instance);
            else DestroyImmediate(instance);
        }
    }
}
