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
        [SerializeField] private string previewMonsterId;
        [SerializeField] private CharacterSkillLoadout characterSkillLoadout;
        [SerializeField] private UIManager skillUI;
        [SerializeField] private ProjectileCatalog projectileCatalog;
        [SerializeField] private ProjectileResourceCatalog projectileResourceCatalog;
        [SerializeField, Min(0.01f)] private float upperLaneHeight = 3f;
        [SerializeField, Min(0.01f)] private float middleLaneHeight = 1.5f;

        [SerializeField] private BattleProjectile projectilePrefab;
        [SerializeField] private BattleFeedback feedbackPrefab;
        public BattleManager Manager { get; private set; }
        internal BattleProjectile ProjectilePrefab => projectilePrefab;
        private ProjectileCatalog sessionProjectiles;
        internal bool TryResolveProjectile(string id, out ProjectileDefinition definition, out Sprite sprite, out float size)
        {
            definition = default;
            sprite = null;
            size = 0f;
            var shots = sessionProjectiles != null ? sessionProjectiles : projectileCatalog;
            if (shots == null || projectileResourceCatalog == null ||
                !shots.TryGetProjectile(id, out definition) ||
                !projectileResourceCatalog.TryGetResource(id, out var resource)) return false;
            sprite = projectileResourceCatalog.GetProjectileSpriteOrDefault(id);
            size = resource.ProjectileSize;
            return true;
        }

        internal SkillResourceCatalog SkillResources => skillUI != null ? skillUI.SkillResources : null;
        internal ProjectileResourceCatalog ProjectileResources => projectileResourceCatalog;
        private BattleEffectPlayer effectPlayer;
        internal BattleEffectPlayer EffectPlayer => effectPlayer != null ? effectPlayer : effectPlayer = BattleEffectPlayer.Create(this);

        internal float UpperLaneHeight => upperLaneHeight;
        internal float MiddleLaneHeight => middleLaneHeight;
        internal BattleFeedback NewFeedback(Transform parent) => Instantiate(feedbackPrefab, parent);
        internal void RefreshUI() { if (skillUI != null) skillUI.Refresh(); }

        internal UIManager BattleUI => skillUI;
        internal CharacterSkillLoadout DefaultSkillLoadout => characterSkillLoadout;
        internal CombatantCatalog Catalog => catalog;
        public CombatantView Character => Manager?.Character;
        public CombatantView Monster => Manager?.Monster;
        public SkillManager CharacterSkills => Manager?.CharacterSkills;
        public MonsterPattern MonsterPattern => Manager?.MonsterPattern;
        public IReadOnlyDictionary<string, ResolvedMonsterSkill> MonsterSkills => Manager?.MonsterSkills;
        public BattleViewEvents Events { get; } = new();

        private void Start()
        {
            var runManager = GameManager.Instance;
            var scene = gameObject.scene;
            bool isRunArena = runManager != null && runManager.IsRunArena(scene);
            PrototypeBackgroundView.ShowInBattle(scene, isRunArena ? runManager.CurrentRun?.Floor ?? 1 : 1);

            if (isRunArena || Manager != null || (previewCharacter == null && previewMonster == null && string.IsNullOrWhiteSpace(previewMonsterId)))
                return;

            Validate();
            var hero = catalog.FindCharacter(previewCharacter);
            StartConfiguredSession(hero, catalog.GetInitialCharacterStatLevels(hero.Id), null,
                FindPreviewMonster(), 1);
        }

        public void Initialize(string characterId, CharacterStatLevels levels, float? currentHp, string monsterId, int monsterLevel)
        {
            EnsureNoSession();
            Validate();
            StartConfiguredSession(catalog.FindCharacter(characterId), levels, currentHp,
                catalog.FindMonster(monsterId), monsterLevel);
        }

        // 런에서 확정한 장착만 읽습니다. 보상 화면의 미리보기는 전투에 전달하지 않습니다.
        public void Initialize(string characterId, int characterLevel, float currentHp, string monsterId,
            int monsterLevel, RunSkillData runSkills, RewardCatalog rewards = null)
        {
            EnsureNoSession();
            Validate();
            if (runSkills == null || runSkills.mainSlots < 3 || runSkills.mainSlots > 5 ||
                runSkills.subSlots < 3 || runSkills.subSlots > 5)
                throw new ArgumentException("Invalid run skill slot count.", nameof(runSkills));
            var loadout = rewards != null ? rewards.startingLoadout : characterSkillLoadout;
            var shots = rewards != null ? rewards.projectiles : projectileCatalog;
            if (loadout == null || loadout.Catalog == null || shots == null)
                throw new InvalidOperationException("A skill and projectile catalog is required.");
            StartSession(catalog.FindCharacter(characterId), catalog.LoadCharacter(characterId, new CharacterStatLevels(characterLevel, characterLevel, characterLevel), currentHp),
                catalog.FindMonster(monsterId), monsterLevel, ResolveCombination(runSkills, loadout.Catalog, shots), shots: shots);
        }

        private static SkillDefinition[] ResolveCombination(RunSkillData runSkills, SkillCatalog definitions, ProjectileCatalog shots)
        {
            // 계층이 올라 늘어난 빈 메인 칸은 전투 스킬 버튼으로 만들지 않습니다.
            var skills = new List<SkillDefinition>(runSkills.mainSlots);
            for (int main = 0; main < runSkills.mainSlots; main++)
                if (!string.IsNullOrEmpty(runSkills.At(main)))
                    skills.Add(SkillCombination.Resolve(runSkills, main, definitions, shots));
            return skills.ToArray();
        }

        private CombatantDefinition FindPreviewMonster() => string.IsNullOrWhiteSpace(previewMonsterId)
            ? catalog.FindMonster(previewMonster)
            : catalog.FindMonster(previewMonsterId);

        public void InitializePreview(RewardRun run, RewardCatalog rewards = null) =>
            Initialize(catalog.FindCharacter(previewCharacter).Id, 1, run.hp,
                FindPreviewMonster().Id, 1, run, rewards);
        // 튜토리얼 런에서는 패배하지 않습니다. 피해를 받아도 체력은 이 값까지만 내려갑니다.
        private const float HeroMinHpInTutorial = 1f;

        // 튜토리얼 런의 전투입니다. 저장된 런 값 위에 CSV의 덮어쓰기를 적용하고 시작 쿨타임을 0으로 둡니다.
        internal void InitializeTutorialRun(BattleStartData entry, RewardCatalog rewards, TutorialRunBattle battle,
            Func<BattleResult, Action, bool> acceptResult)
        {
            EnsureNoSession();
            Validate();
            if (entry?.Character == null || entry.Loadout == null || battle == null)
                throw new InvalidOperationException("Tutorial battle requires saved run stats and equipment.");
            var saved = entry.Character;
            var hero = new CharacterData(saved.CharacterId, saved.MaxHp, saved.CurrentHp,
                battle.characterMaxStamina > 0 ? battle.characterMaxStamina : saved.MaxStamina,
                battle.characterStaminaRecoveryPerSec >= 0f ? battle.characterStaminaRecoveryPerSec : saved.StaminaRegenPerSec);
            var loadout = ResolveCombination(entry.Loadout, rewards.startingLoadout.Catalog, rewards.projectiles);
            if (battle.slot1CooldownSec >= 0f)
            {
                var first = loadout[0];
                loadout[0] = new SkillDefinition(first.Id, first.DisplayName, first.AttackPower, first.InitialDurability,
                    first.LaneId, battle.slot1CooldownSec, first.StaminaCost, first.ProjectileId)
                {
                    ArrivalTimeOverride = first.ArrivalTimeOverride
                };
            }
            SkillDefinition extra = null;
            if (!string.IsNullOrEmpty(battle.extraMonsterSkillId) &&
                !rewards.startingLoadout.Catalog.TryGetSkill(battle.extraMonsterSkillId, out extra))
                throw new InvalidOperationException("Unknown tutorial monster skill: " + battle.extraMonsterSkillId);
            StartSession(catalog.FindCharacter(hero.CharacterId), hero, catalog.FindMonster(entry.MonsterId), entry.MonsterLevel,
                loadout, entry, acceptResult, shots: rewards.projectiles,
                tutorial: new TutorialBattleOptions
                {
                    MonsterMaxHp = battle.monsterMaxHp, ExtraMonsterSkill = extra, HeroMinHp = HeroMinHpInTutorial
                });
        }

        // 패턴의 칸 뒤에 지시용 무기 칸을 하나 더합니다. AI는 패턴의 칸 번호만 고릅니다.
        private void AddMonsterSlot(SkillDefinition skill, ref ResolvedMonsterSkill[] slots, ref SkillSlotSettings[] settings)
        {
            if (!TryResolveProjectile(skill.ProjectileId, out var definition, out var sprite, out var size))
                throw new InvalidOperationException("Missing projectile for monster skill: " + skill.Id);
            Array.Resize(ref slots, slots.Length + 1);
            Array.Resize(ref settings, settings.Length + 1);
            slots[slots.Length - 1] = new ResolvedMonsterSkill(skill, definition, sprite, size);
            settings[settings.Length - 1] = new SkillSlotSettings(skill.StaminaCost, skill.MaxCooldownSec);
        }

        internal void InitializeRun(BattleStartData entry, RewardCatalog rewards, Func<BattleResult, Action, bool> acceptResult)
        {
            EnsureNoSession();
            Validate();
            if (entry?.Character == null) throw new InvalidOperationException("Run battle requires saved character stats.");
            // 결과가 받아들여지면 일시정지를 끝냅니다(전투 일시정지 설계 문서). 판정 로직은 바꾸지 않습니다.
            BattlePauseControl pause = null;
            StartSession(catalog.FindCharacter(entry.Character.CharacterId), entry.Character,
                catalog.FindMonster(entry.MonsterId), entry.MonsterLevel,
                entry.Loadout == null ? ResolveSlots(entry.Slots, rewards.startingLoadout.Catalog) :
                    ResolveCombination(entry.Loadout, rewards.startingLoadout.Catalog, rewards.projectiles),
                entry, BattlePauseControl.WrapResult(acceptResult, () => pause), shots: rewards.projectiles);
            pause = BattlePauseControl.Attach(this);
        }

        internal void InitializeRunTest(RunData run, SkillCatalog skills, Action<BattleManager, bool, float> onResult, ProjectileCatalog shots = null)
        {
            EnsureNoSession();
            Validate();
            if (run?.IsActive != true || run.Character == null)
                throw new InvalidOperationException("Run test battle requires active run character stats.");
            StartSession(catalog.FindCharacter(run.Character.CharacterId), run.Character,
                FindPreviewMonster(), 1, ResolveSlots(run.Slots, skills),
                onPrepared: manager => manager.Result += onResult, shots: shots);
        }

        private static SkillDefinition[] ResolveSlots(IReadOnlyList<SkillInstanceData> slots, SkillCatalog skills)
        {
            var definitions = new List<SkillDefinition>(slots.Count);
            foreach (var slot in slots)
            {
                if (string.IsNullOrEmpty(slot.SkillId)) continue;   // 늘어난 빈 메인 칸
                if (!skills.TryGetSkill(slot.SkillId, out var definition))
                    throw new InvalidOperationException($"Unknown run skill: {slot.SkillId}");
                definitions.Add(definition);
            }
            return definitions.ToArray();
        }

        internal void InitializeTestBattle(CharacterData hero, CombatantLevel enemy, SkillDefinition[] loadout,
            GameObject monsterPreviewPrefab)
        {
            EnsureNoSession();
            Validate();
            StartSession(catalog.FindCharacter(hero.CharacterId), hero, catalog.FindMonster(enemy.Id), enemy.Level,
                loadout, monsterPreviewPrefab: monsterPreviewPrefab);
        }

        // 튜토리얼 전투: 몬스터 HP 덮어쓰기, 시작 쿨타임 0, 몬스터 AI 끔. 발사는 Manager.TryFireMonsterSkill로 지시합니다.
        public void InitializeTutorial(TutorialBattleOptions options, Action<BattleManager, bool, float> onResult)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            if (options.Hero == null) throw new ArgumentNullException(nameof(options), "Tutorial battle requires a hero.");
            if (options.Loadout == null) throw new ArgumentNullException(nameof(options), "Tutorial battle requires a loadout.");
            if (options.Projectiles == null)
                throw new ArgumentNullException(nameof(options), "Tutorial battle requires a projectile catalog.");
            if (options.Loadout.Length == 0 || Array.IndexOf(options.Loadout, null) >= 0)
                throw new ArgumentException("Tutorial loadout must contain at least one skill and no empty entries.", nameof(options));
            if (!(options.MonsterMaxHp > 0f && float.IsFinite(options.MonsterMaxHp)))
                throw new ArgumentException("Tutorial monster max HP must be positive.", nameof(options));
            if (options.DisplaySlotCount != 0 && options.DisplaySlotCount < options.Loadout.Length)
                throw new ArgumentException("Tutorial display slot count must be 0 or at least the loadout size.", nameof(options));

            EnsureNoSession();
            Validate();
            StartSession(catalog.FindCharacter(options.Hero.CharacterId), options.Hero,
                catalog.FindMonster(options.MonsterId), options.MonsterLevel, options.Loadout,
                onPrepared: manager =>
                {
                    manager.SetMonsterAiEnabled(false);
                    manager.Result += onResult;
                },
                shots: options.Projectiles, tutorial: options);
        }

        public void Initialize(BattleCharacterData character, CharacterStatLevels levels, float? currentHp,
            BattleMonsterData monster, int monsterLevel)
        {
            EnsureNoSession();
            Validate();
            StartConfiguredSession(catalog.FindCharacter(character), levels, currentHp,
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

        public void SetPaused(bool paused) => Manager?.SetPaused(paused);
        public SkillUseResult TryUseCharacterSkill(int slotId) =>
            Manager?.TryUseCharacterSkill(slotId) ?? SkillUseResult.BattleInactive;

        private void FixedUpdate() => Manager?.TickFixed();
        private void Update() => Manager?.TickProjectiles();
        private void LateUpdate()
        {
            Manager?.TickCharacterCooldowns();
            RefreshUI();
        }

        private void OnValidate()
        {
            if (!(middleLaneHeight >= 0.01f && middleLaneHeight < float.MaxValue / 8f)) middleLaneHeight = 1.5f;
            if (!(upperLaneHeight > middleLaneHeight && upperLaneHeight <= float.MaxValue / 4f))
                upperLaneHeight = Mathf.Max(3f, middleLaneHeight * 2f);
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

        private void StartConfiguredSession(CombatantDefinition character, CharacterStatLevels levels, float? currentHp,
            CombatantDefinition monster, int monsterLevel) =>
            StartSession(character, catalog.LoadCharacter(character.Id, levels, currentHp), monster, monsterLevel);

        private void StartSession(CombatantDefinition character, CharacterData characterData,
            CombatantDefinition monster, int monsterLevel, SkillDefinition[] testLoadout = null,
            BattleStartData entry = null, Func<BattleResult, Action, bool> acceptResult = null,
            Action<BattleManager> onPrepared = null, ProjectileCatalog shots = null, GameObject monsterPreviewPrefab = null,
            TutorialBattleOptions tutorial = null)
        {
            var heroContext = $"{catalog.Describe(CombatantCatalog.CharactorsList, character.Id)} / {HeroSlotName}";
            var enemyContext = $"{catalog.Describe(CombatantCatalog.MonstersList, monster.Id)} / {EnemySlotName}";
            var heroPrefab = ValidateView(character, character.BattleViewPrefab, heroContext);
            var enemyPrefab = ValidateView(monster, monsterPreviewPrefab != null ? monsterPreviewPrefab : monster.BattleViewPrefab,
                enemyContext);
            if (character.Id == monster.Id)
                throw new InvalidOperationException($"{heroContext} and {enemyContext} share a unit ID.");

            var heroState = characterData.CreateCombatant();
            if (tutorial != null && tutorial.HeroMinHp > 0f)
                heroState.SetDamageFloor(Math.Min(tutorial.HeroMinHp, heroState.MaxHp));
            var monsterData = catalog.LoadMonster(monster, monsterLevel);
            if (tutorial != null && tutorial.MonsterMaxHp > 0)
                monsterData = new MonsterData(monsterData.MonsterId, monsterData.PatternId, tutorial.MonsterMaxHp,
                    monsterData.MaxStamina, monsterData.StaminaRegenPerSec);
            var enemyState = monsterData.CreateCombatant();
            if (catalog.MonsterPatterns == null)
                throw new InvalidOperationException($"Monster.csv [{monster.Id}]: missing MonsterPatternCatalog.");
            var pattern = catalog.MonsterPatterns.Find(monsterData);
            var slots = catalog.MonsterPatterns.ResolveSkills(pattern);
            if (skillUI != null && testLoadout == null && characterSkillLoadout == null)
                throw new InvalidOperationException("Battle skill UI requires a CharacterSkillLoadout.");

            var definitions = testLoadout ?? characterSkillLoadout?.ResolveSkills();
            CombatantView hero = null;
            CombatantView enemy = null;
            try
            {
                if (skillUI != null) skillUI.AlignCombatantSlotsToGround(heroSlot, enemySlot);
                hero = CreateView(heroPrefab, character.AppearanceData, heroSlot, heroState, faceRight: false);
                enemy = CreateView(enemyPrefab, monster.AppearanceData, enemySlot, enemyState, faceRight: true);
                SkillManager skills = null;
                if (definitions != null)
                {
                    skills = new SkillManager(heroState, Array.ConvertAll(definitions,
                        skill => new SkillSlotSettings(skill.StaminaCost, skill.MaxCooldownSec)), startReady: tutorial != null);
                }
                var aiSlots = ResolveMonsterSlots(pattern, slots, out var settings);
                sessionProjectiles = shots;
                if (tutorial?.ExtraMonsterSkill != null) AddMonsterSlot(tutorial.ExtraMonsterSkill, ref aiSlots, ref settings);
                var cooldowns = new SkillManager(enemyState, settings, startReady: tutorial != null);
                Manager = new BattleManager(this, hero, enemy, skills, definitions, pattern, slots,
                    aiSlots, cooldowns, pattern.CreateDecisions(new System.Random()), entry, acceptResult);
                if (skillUI != null)
                    skillUI.Bind(heroState, character.DisplayName, enemyState, monster.DisplayName, skills, definitions, this,
                        tutorial?.DisplaySlotCount ?? 0);
                onPrepared?.Invoke(Manager);
                Manager.Begin();
            }
            catch
            {
                if (Manager != null) DisposePartial();
                else
                {
                    if (hero != null) Release(hero.gameObject);
                    if (enemy != null) Release(enemy.gameObject);
                }
                throw;
            }
        }

        private static ResolvedMonsterSkill[] ResolveMonsterSlots(MonsterPattern pattern,
            IReadOnlyDictionary<string, ResolvedMonsterSkill> resolved, out SkillSlotSettings[] settings)
        {
            var slots = pattern.Slots;
            settings = new SkillSlotSettings[slots.Count];
            var monsterSlots = new ResolvedMonsterSkill[slots.Count];
            for (var i = 0; i < slots.Count; i++)
            {
                var slot = slots[i];
                var entry = monsterSlots[i] = resolved[slot.SlotId];
                settings[i] = new SkillSlotSettings(entry.Skill.StaminaCost, entry.Skill.MaxCooldownSec);
            }
            return monsterSlots;
        }

        internal static CombatantView ValidateView(CombatantDefinition definition, GameObject prefab, string context)
        {
            if (prefab == null)
                throw new InvalidOperationException($"{context}: missing Battle View Prefab.");
            if (!prefab.TryGetComponent<CombatantView>(out var view))
                throw new InvalidOperationException($"{context}, prefab '{prefab.name}': missing root CombatantView.");

            var issue = view.FindPrefabIssue();
            if (issue != null)
                throw new InvalidOperationException($"{context}, prefab '{prefab.name}': {issue}");
            // SPUM 외형은 AppearanceData가 필요 없습니다. Pixem은 카탈로그나 프리팹 중 한 곳에 있어야 합니다.
            if (definition.AppearanceData == null && prefab.TryGetComponent<PixemSaveCharacter>(out var pixem) &&
                pixem.CharacterData == null)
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
            var current = Manager;
            if (current == null) return;
            Manager = null;
            current.Dispose();
            if (skillUI != null) skillUI.Unbind();
        }

        private void EnsureNoSession()
        {
            if (Character != null || Monster != null)
                throw new InvalidOperationException("Dispose the existing session before initializing again.");
        }

        private void OnDisable() => DisposePartial();

        internal static void Release(GameObject instance)
        {
            instance.SetActive(false);
            if (Application.isPlaying) Destroy(instance);
            else DestroyImmediate(instance);
        }
    }
}
