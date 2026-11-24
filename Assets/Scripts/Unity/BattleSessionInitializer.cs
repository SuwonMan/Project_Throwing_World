using System;
using System.Collections.Generic;
using ThrowingWorld.Core;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    public sealed partial class BattleSessionInitializer : MonoBehaviour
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
        private MonsterSkillPattern decisions;
        private CharacterSkillManager monsterCooldowns;
        private ResolvedMonsterSkill[] monsterSlots;
        private int monsterStep;
        private Func<int, bool> useMonsterSlot;
        private int projectileResumeFrame = -1;
        private SkillDefinition[] equippedSkills;
        private BoxCollider2D characterHitbox;
        private BoxCollider2D monsterHitbox;
        private readonly HashSet<BattleProjectile> projectiles = new();

        internal CharacterSkillLoadout DefaultSkillLoadout => characterSkillLoadout;
        internal CombatantCatalog Catalog => catalog;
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

        // 런에서 확정한 장착만 읽습니다. 보상 화면의 미리보기는 전투에 전달하지 않습니다.
        public void Initialize(string characterId, int characterLevel, float currentHp, string monsterId,
            int monsterLevel, RunSkillData runSkills)
        {
            EnsureNoSession();
            Validate();
            if (runSkills == null || runSkills.mainSlots < 3 || runSkills.mainSlots > 5 ||
                runSkills.subSlots < 3 || runSkills.subSlots > 5)
                throw new ArgumentException("Invalid run skill slot count.", nameof(runSkills));
            if (characterSkillLoadout == null || characterSkillLoadout.Catalog == null || projectileCatalog == null)
                throw new InvalidOperationException("A skill and projectile catalog is required.");
            var skills = new SkillDefinition[runSkills.mainSlots];
            for (int main = 0; main < skills.Length; main++)
                skills[main] = SkillCombination.Resolve(runSkills, main, characterSkillLoadout.Catalog, projectileCatalog);
            StartSession(catalog.FindCharacter(characterId), characterLevel, currentHp,
                catalog.FindMonster(monsterId), monsterLevel, skills);
        }

        public void InitializePreview(RewardRun run) =>
            Initialize(catalog.FindCharacter(previewCharacter).Id, 1, run.hp,
                catalog.FindMonster(previewMonster).Id, 1, run);

        internal void InitializeTestBattle(CombatantLevel hero, CombatantLevel enemy, SkillDefinition[] loadout)
        {
            EnsureNoSession();
            Validate();
            StartSession(catalog.FindCharacter(hero.Id), hero.Level, hero.MaxHp,
                catalog.FindMonster(enemy.Id), enemy.Level, loadout);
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
            effectsPaused = paused;
            if (!paused && regenPhase == RegenPhase.Paused)
                projectileResumeFrame = Time.frameCount;
            if (regenPhase != RegenPhase.Inactive)
                regenPhase = paused ? RegenPhase.Paused : RegenPhase.Running;

            CharacterSkills?.SetPaused(paused, Time.frameCount);
            if (skillUI != null) skillUI.Refresh();
        }

        public SkillUseResult TryUseCharacterSkill(int slotId)
        {
            if (resolved) return Character == defeated ? SkillUseResult.OwnerDead : SkillUseResult.BattleInactive;
            var skills = CharacterSkills;
            if (skills == null) return SkillUseResult.BattleInactive;

            BattleProjectile prepared = null;
            var activated = false;
            try
            {
                var result = skills.TryUseSkill(slotId, Time.frameCount,
                    () => TryPrepareProjectile(equippedSkills[slotId - 1], out prepared));
                if (result != SkillUseResult.Success) return result;
                // A synchronous stamina listener can end or replace the session.
                if (CharacterSkills != skills || resolved) return SkillUseResult.BattleInactive;

                var attack = AttackForLane(prepared.LaneId);
                prepared.Activate();
                activated = true;
                Events.PublishAttack(Character.UnitId, attack);
                return SkillUseResult.Success;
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
            if (projectileCatalog == null || projectileResourceCatalog == null ||
                !projectileCatalog.TryGetProjectile(skill.ProjectileId, out var definition) ||
                !projectileResourceCatalog.TryGetResource(skill.ProjectileId, out var resource)) return false;
            return TryPrepareProjectile(false, skill, definition, projectileResourceCatalog.GetProjectileSpriteOrDefault(skill.ProjectileId),
                resource.ProjectileSize, out projectile);
        }

        private bool TryPrepareProjectile(bool enemy, SkillDefinition skill, ProjectileDefinition definition,
            Sprite sprite, float size, out BattleProjectile projectile)
        {
            projectile = null;
            if (skill.LaneId < 1 || skill.LaneId > 3 || sprite == null || !(size > 0f && float.IsFinite(size)) ||
                !(definition.ProjectileArrivalTime > 0f && float.IsFinite(definition.ProjectileArrivalTime)) ||
                !(definition.ProjectileRotationSpeed >= 0f && float.IsFinite(definition.ProjectileRotationSpeed)) ||
                !IsActiveHitbox(characterHitbox) || !IsActiveHitbox(monsterHitbox)) return false;

            Physics2D.SyncTransforms();
            var source = (enemy ? monsterHitbox : characterHitbox).bounds;
            var hitbox = enemy ? characterHitbox : monsterHitbox;
            var target = hitbox.bounds;
            if (source.size.x <= 0f || source.size.y <= 0f || target.size.x <= 0f || target.size.y <= 0f)
                return false;

            var start = new Vector2(source.max.x, source.center.y);
            var end = new Vector2(target.max.x, target.center.y);
            var height = skill.LaneId switch { 1 => upperLaneHeight, 2 => middleLaneHeight, _ => 0f };
            projectile = BattleProjectile.Prepare(this, enemy ? Monster : Character, enemy ? Character : Monster, hitbox, skill, definition,
                sprite, size, start, end, height);
            projectiles.Add(projectile);
            return true;
        }

        private static bool IsActiveHitbox(BoxCollider2D hitbox) =>
            hitbox != null && hitbox.isActiveAndEnabled && hitbox.isTrigger;

        internal bool CanAdvanceProjectile =>
            regenPhase == RegenPhase.Running && Time.frameCount != projectileResumeFrame;

        internal void FinishProjectile(BattleProjectile projectile, Vector2? contact)
        {
            if (!projectiles.Remove(projectile)) return;
            try
            {
                if (!contact.HasValue) return;
                var enemyHit = projectile.Owner == Monster && projectile.Target == Character;
                if (enemyHit || (projectile.Owner == Character && projectile.Target == Monster))
                {
                    var target = projectile.Target;
                    target.State.ApplyDamage(projectile.AttackPower);
                    if (target != Character && target != Monster) return;
                    NewFeedback(target.transform).ShowDamage(projectile.AttackPower, this);
                    Events.PublishProjectileHit(projectile, contact.Value);
                    if (target != Character && target != Monster || resolved) return;
                    if (target.State.CurrentHp <= 0f) Events.PublishDeath(target.UnitId);
                    else Events.PublishHit(target.UnitId);
                }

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
            if (Monster != monster || !CanTickRegen) return;
            monsterCooldowns.TickCooldowns(Time.fixedDeltaTime, ++monsterStep);
            decisions.Tick(Time.fixedDeltaTime, monster.State, monsterCooldowns, useMonsterSlot);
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
            if (feedbackPrefab == null) throw new InvalidOperationException("Battle requires a feedbackPrefab.");
            if (heroSlot == enemySlot)
                throw new InvalidOperationException($"{HeroSlotName} and {EnemySlotName} must be different Transforms.");
        }

        private void StartSession(CombatantDefinition character, int characterLevel, float? currentHp,
            CombatantDefinition monster, int monsterLevel, SkillDefinition[] testLoadout = null)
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

            var definitions = testLoadout ?? characterSkillLoadout?.ResolveSkills();

            try
            {
                resolved = false;
                defeated = null;
                effectsPaused = false;
                sequence = 0;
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

                InitializeMonsterDecisions(pattern, slots, enemyState);
                regenPhase = RegenPhase.Running;
            }
            catch
            {
                DisposePartial();
                throw;
            }
        }

        private void InitializeMonsterDecisions(MonsterPattern pattern, IReadOnlyDictionary<string, ResolvedMonsterSkill> resolved, Combatant owner)
        {
            var slots = pattern.Slots;
            var settings = new SkillSlotSettings[slots.Count];
            monsterSlots = new ResolvedMonsterSkill[slots.Count];
            for (var i = 0; i < slots.Count; i++)
            {
                var slot = slots[i];
                var entry = monsterSlots[i] = resolved[slot.SlotId];
                settings[i] = new SkillSlotSettings(entry.Skill.StaminaCost, entry.Skill.MaxCooldownSec);
            }
            decisions = pattern.CreateDecisions(new System.Random());
            monsterCooldowns = new CharacterSkillManager(owner, settings);
            monsterStep = 0;
            monsterCooldowns.StartBattle(monsterStep);
            useMonsterSlot = TryUseMonsterSlot;
        }

        private bool TryUseMonsterSlot(int index)
        {
            var entry = monsterSlots[index];
            if (!CanTickRegen || Monster.State.CurrentStamina < entry.Skill.StaminaCost) return false;
            var owner = Monster;
            BattleProjectile shot = null;
            var result = monsterCooldowns.TryUseSkill(index + 1, monsterStep,
                () => TryPrepareProjectile(true, entry.Skill, entry.Projectile, entry.Sprite, entry.Size, out shot));
            if (result != SkillUseResult.Success || owner != Monster || resolved)
            {
                if (shot != null && projectiles.Remove(shot)) Release(shot.gameObject);
                return false;
            }
            shot.Activate();
            Events.PublishAttack(owner.UnitId, AttackForLane(shot.LaneId));
            return true;
        }

        private static BattleAttack AttackForLane(int lane) => lane switch
        {
            1 => BattleAttack.Magic,
            2 => BattleAttack.Slash,
            3 => BattleAttack.Shoot,
            _ => throw new InvalidOperationException("Prepared projectile has an invalid lane.")
        };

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
            monsterCooldowns?.Stop();
            monsterCooldowns = null;
            monsterSlots = null;
            decisions = null;
            useMonsterSlot = null;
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

        private void OnAttacked(string unitId, BattleAttack attack) => FindView(unitId)?.PlayAttack(attack, Monster != null && unitId == Monster.UnitId);
        private void OnHit(string unitId)
        {
            if (!resolved) FindView(unitId)?.PlayHit();
        }
        private void OnDied(string unitId)
        {
            var view = FindView(unitId);
            if (view == null || resolved) return;
            resolved = true;
            defeated = view;
            if (view == Monster) CharacterSkills?.Stop();
            foreach (var shot in projectiles) if (shot != null) Release(shot.gameObject);
            projectiles.Clear();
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
