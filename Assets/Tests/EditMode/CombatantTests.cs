using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ThrowingWorld.Core;
using ThrowingWorld.Editor;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace ThrowingWorld.Tests
{
    public sealed class CombatantTests
    {
        private const int FixtureMaxGold = 200;
        private CombatantCatalog catalog;
        private CombatantCatalog battleCatalog;
        private GameObject root;
        [SetUp] public void SetUp()
        {
            var characters = CombatantCsvReader.ReadFile(CombatantDataImporter.CharacterCsvPath, false,
                GoldCsvReader.ReadFile(GoldDataImporter.CsvPath).MaxGold);
            var monsters = CombatantCsvReader.ReadFile(CombatantDataImporter.MonsterCsvPath, true);
            catalog = ScriptableObject.CreateInstance<CombatantCatalog>();
            catalog.SetImportedData(characters.Definitions.ToArray(), characters.Levels.ToArray(),
                characters.CharacterStatCaps, monsters.Definitions.ToArray(), monsters.Levels.ToArray());
            root = new GameObject("TestSession");
        }
        [TearDown] public void TearDown()
        {
            root.GetComponent<BattleSessionInitializer>()?.DisposePartial();
            UnityEngine.Object.DestroyImmediate(root);
            UnityEngine.Object.DestroyImmediate(catalog);
            UnityEngine.Object.DestroyImmediate(battleCatalog);
        }

        [Test]
        public void FractionalDamageChangesHpOnceAndStopsAtZero()
        {
            var target = new Combatant("test", 50f, 3f, 5f, 0f);
            int notifications = 0;
            target.HpChanged += _ => notifications++;
            target.ApplyDamage(2.5f);
            Assert.That(target.CurrentHp, Is.EqualTo(0.5f));
            target.ApplyDamage(20f);
            target.ApplyDamage(20f);
            Assert.That(target.CurrentHp, Is.Zero);
            Assert.That(notifications, Is.EqualTo(2));
        }

        [Test] public void CsvReadsBothTablesAndKoreanNames()
        {
            Assert.That(catalog.Characters.Count, Is.EqualTo(2));
            Assert.That(catalog.Characters[0].DisplayName, Is.EqualTo("주인공"));
            Assert.That(catalog.Monsters[0].DisplayName, Is.EqualTo("고블린"));
            Assert.That(catalog.LoadCharacter("pc_hero", new CharacterStatLevels(5, 5, 5), 12).MaxHp, Is.EqualTo(150));
            Assert.That(catalog.LoadMonster("mon_devilsl_default", 1).MaxHp, Is.EqualTo(180));
            Assert.That(catalog.LoadMonster("mon_gob_default", 1).PatternId, Is.EqualTo("pat_gob_a"));
        }

        [Test]
        public void CharacterGrowthSettingsAreLoadedFromCsvAndSavedInTheCatalog()
        {
            Assert.That(LevelTuple(catalog.GetInitialCharacterStatLevels("pc_hero")), Is.EqualTo((1, 1, 1)));
            Assert.That(LevelTuple(catalog.GetMaxCharacterStatLevels()), Is.EqualTo((5, 5, 5)));

            var saved = AssetDatabase.LoadAssetAtPath<CombatantCatalog>(CombatantDataImporter.AssetPath);
            Assert.That(LevelTuple(saved.GetInitialCharacterStatLevels("pc_hero")), Is.EqualTo((1, 1, 1)));
            Assert.That(LevelTuple(saved.GetMaxCharacterStatLevels()), Is.EqualTo((5, 5, 5)));
        }

        [Test]
        public void MixedLevelsSelectOnlyTheirOwnStatAndStartAtFullHp()
        {
            var mixed = catalog.LoadCharacter("pc_hero", new CharacterStatLevels(1, 2, 3));
            Assert.That(StatTuple(mixed), Is.EqualTo((50f, 60f, 14f)));
            Assert.That(mixed.CurrentHp, Is.EqualTo(50f));

            var injured = catalog.LoadCharacter("pc_hero", new CharacterStatLevels(1, 2, 3), 23.5f);
            Assert.That(StatTuple(injured), Is.EqualTo((50f, 60f, 14f)));
            Assert.That(injured.CurrentHp, Is.EqualTo(23.5f));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                catalog.LoadCharacter("pc_hero", new CharacterStatLevels(1, 2, 3), 51f));
        }

        [TestCase(2, 2, 3, 75f, 60f, 14f)]
        [TestCase(1, 3, 3, 50f, 70f, 14f)]
        [TestCase(1, 2, 4, 50f, 60f, 16f)]
        public void ChangingOneLevelOnlyChangesItsStat(int hp, int stamina, int regen,
            float expectedHp, float expectedStamina, float expectedRegen)
        {
            var updated = catalog.LoadCharacter("pc_hero", new CharacterStatLevels(hp, stamina, regen));
            Assert.That(StatTuple(updated), Is.EqualTo((expectedHp, expectedStamina, expectedRegen)));
            Assert.That(StatTuple(catalog.LoadCharacter("pc_hero", new CharacterStatLevels(1, 2, 3))),
                Is.EqualTo((50f, 60f, 14f)));
        }

        [Test]
        public void MinimumAndMaximumCharacterStatLevelsAreUsable()
        {
            var initial = catalog.LoadCharacter("pc_hero", catalog.GetInitialCharacterStatLevels("pc_hero"));
            var maximum = catalog.LoadCharacter("pc_hero", catalog.GetMaxCharacterStatLevels());
            Assert.That(StatTuple(initial), Is.EqualTo((50f, 50f, 10f)));
            Assert.That(StatTuple(maximum), Is.EqualTo((150f, 90f, 18f)));
        }

        [TestCase(0, 1, 1, "max_hp", 0)]
        [TestCase(1, 6, 1, "max_stamina", 6)]
        [TestCase(1, 1, -1, "stamina_recovery_per_sec", -1)]
        public void IndependentLookupRejectsOutOfRangeLevels(int hp, int stamina, int regen, string stat, int level)
        {
            var error = Assert.Throws<ArgumentOutOfRangeException>(() =>
                catalog.LoadCharacter("pc_hero", new CharacterStatLevels(hp, stamina, regen)));
            Assert.That(error.Message, Does.Contain("pc_hero").And.Contain(stat));
            Assert.That(error.ActualValue, Is.EqualTo(level));
        }

        [Test]
        public void IndependentLookupReportsTheMissingStatAndLevel()
        {
            var serialized = new SerializedObject(catalog);
            // Simulate an incomplete serialized catalog independently of CSV validation.
            var stats = serialized.FindProperty("characterLevels");
            stats.DeleteArrayElementAtIndex(1);
            serialized.ApplyModifiedPropertiesWithoutUndo();

            var error = Assert.Throws<KeyNotFoundException>(() =>
                catalog.LoadCharacter("pc_hero", new CharacterStatLevels(1, 2, 3)));
            Assert.That(error.Message, Does.Contain("pc_hero").And.Contain("max_stamina").And.Contain("level 2"));
        }

        [TestCase("pc_hidden")]
        [TestCase("unknown")]
        public void IndependentLookupRejectsCharactersWithoutStatsOrDefinitions(string id)
        {
            Assert.Throws<KeyNotFoundException>(() => catalog.GetInitialCharacterStatLevels(id));
            Assert.Throws<KeyNotFoundException>(() => catalog.LoadCharacter(id, new CharacterStatLevels(1, 1, 1)));
        }

        private static (int, int, int) LevelTuple(CharacterStatLevels levels) =>
            (levels.MaxHpLevel, levels.MaxStaminaLevel, levels.StaminaRegenLevel);

        private static (float, float, float) StatTuple(CharacterData data) =>
            (data.MaxHp, data.MaxStamina, data.StaminaRegenPerSec);

        private const string MasterCsv = "Assets/Data/Battle/Pattern.csv";
        private const string SlotCsv = "Assets/Data/Battle/PatternSlot.csv";
        private const string TransitionCsv = "Assets/Data/Battle/PatternTransition.csv";

        // file: 蹂寃쏀븷 ?뚯씪(slot | transition), before/after: ?대떦 ?뚯씪 ?띿뒪??移섑솚
        [TestCase("transition", "pat_gob_a,START,30,70,,,", "pat_gob_a,START,0,0,,,", "sum is zero")]
        [TestCase("transition", "pat_gob_a,START,30,70,,,", "", "missing START")]
        [TestCase("transition", "pat_kinggob_a,slot_03,10,10,10,70,", "pat_kinggob_a,slot_99,10,10,10,70,", "undefined")]
        [TestCase("transition", "pat_kinggob_a,slot_03,10,10,10,70,", "pat_kinggob_a,slot_03,10,10,,70,", "missing weight")]
        [TestCase("transition", "pat_gob_a,START,30,70,,,", "pat_gob_a,START,30,70,5,,", "not a slot")]
        [TestCase("transition", "pat_gob_a,START,30,70,,,", "pat_gob_a,START,NaN,70,,,", "finite")]
        [TestCase("transition", "pat_gob_a,START,30,70,,,", "pat_gob_a,START,30,70,,,\npat_gob_a,START,30,70,,,", "duplicate from_state")]
        [TestCase("slot", "pat_gob_a,slot_02,SK_RUSTYSWORD", "pat_gob_a,slot_01,SK_RUSTYSWORD", "duplicate slot_id")]
        [TestCase("slot", "SK_RUSTYSWORD", "SK_UNKNOWN", "missing skill")]
        [TestCase("slot", "pat_gob_a,slot_02,SK_RUSTYSWORD", "pat_gob_a,slot_13,SK_RUSTYSWORD", "slot_id must be one of")]
        [TestCase("slot", "pat_lizardman_a,slot_01,SK_TAINTEDCRYSTAL,", "pat_lizardman_a,slot_01,,", "blank for")]
        [TestCase("transition", "pat_sandworm_b,slot_02,5,0,5,90,0,", "pat_sandworm_b,slot_02,0,0,0,0,0,", "sum is zero")]
        public void InvalidPatternReimportPreservesSavedCatalog(string file, string before, string after, string cause)
        {
            var path = Path.GetTempFileName();
            try
            {
                var source = File.ReadAllText(file == "slot" ? SlotCsv : TransitionCsv);
                Assert.That(source, Does.Contain(before));
                File.WriteAllText(path, source.Replace(before, after));
                var original = File.ReadAllBytes(MonsterPatternImporter.AssetPath);
                var error = Assert.Throws<FormatException>(() =>
                {
                    if (file == "slot") MonsterPatternImporter.ImportFiles(MasterCsv, path, TransitionCsv);
                    else MonsterPatternImporter.ImportFiles(MasterCsv, SlotCsv, path);
                });
                Assert.That(error.Message, Does.Contain(path).And.Contain(cause));
                Assert.That(File.ReadAllBytes(MonsterPatternImporter.AssetPath), Is.EqualTo(original));
            }
            finally { File.Delete(path); }
        }
        [Test]
        public void RepeatedMonsterSkillImportsAndAITracksTheSelectedSlot()
        {
            var path = Path.GetTempFileName();
            var patterns = AssetDatabase.LoadAssetAtPath<MonsterPatternCatalog>(MonsterPatternImporter.AssetPath);
            var combatants = AssetDatabase.LoadAssetAtPath<CombatantCatalog>(CombatantDataImporter.AssetPath);
            var originalPatterns = EditorJsonUtility.ToJson(patterns);
            var originalCombatants = EditorJsonUtility.ToJson(combatants);
            try
            {
                var source = File.ReadAllText(SlotCsv);
                File.WriteAllText(path, source.Replace("pat_gob_a,slot_02,SK_RUSTYSWORD", "pat_gob_a,slot_02,SK_RUSTYDAGGER"));
                MonsterPatternImporter.ImportFiles(MasterCsv, path, TransitionCsv);
                var pattern = patterns.Patterns.Single(p => p.Id == "pat_gob_a");
                var slots = patterns.ResolveSkills(pattern);
                Assert.That(slots.Keys, Is.EquivalentTo(new[] { "slot_01", "slot_02" }));
                Assert.That(slots["slot_01"].Skill, Is.SameAs(slots["slot_02"].Skill));
                var definition = slots["slot_01"].Skill;
                Assert.That(definition.MaxCooldownSec, Is.GreaterThan(0));
                var owner = new Combatant("test", 1f, 1f, 100f, 0f);
                var skills = new SkillManager(owner, pattern.Slots.Select(s =>
                    new SkillSlotSettings(slots[s.SlotId].Skill.StaminaCost, slots[s.SlotId].Skill.MaxCooldownSec)).ToArray());
                skills.StartBattle(0);
                skills.TickCooldowns(definition.MaxCooldownSec, 1);
                var ai = pattern.CreateDecisions(new System.Random(1));
                ai.Tick(4, owner, skills, i => skills.TryUseSkill(i + 1, 2) == SkillUseResult.Success);
                var selected = ai.LastSuccess;
                Assert.That(selected, Is.InRange(0, 1));
                Assert.That(skills.GetRemainingCooldown(selected + 1), Is.EqualTo(definition.MaxCooldownSec));
                Assert.That(skills.GetRemainingCooldown(2 - selected), Is.Zero);
                Assert.That(owner.CurrentStamina, Is.EqualTo(100f - definition.StaminaCost));
                // The first slot is still cooling, so the next weighted choice must use the other slot.
                ai.Tick(4, owner, skills, i => skills.TryUseSkill(i + 1, 3) == SkillUseResult.Success);
                Assert.That(ai.LastSuccess, Is.EqualTo(1 - selected));
                Assert.That(skills.GetRemainingCooldown(1), Is.EqualTo(definition.MaxCooldownSec));
                Assert.That(skills.GetRemainingCooldown(2), Is.EqualTo(definition.MaxCooldownSec));
                Assert.That(owner.CurrentStamina, Is.EqualTo(100f - 2f * definition.StaminaCost));
            }
            finally
            {
                EditorJsonUtility.FromJsonOverwrite(originalPatterns, patterns);
                EditorJsonUtility.FromJsonOverwrite(originalCombatants, combatants);
                EditorUtility.SetDirty(patterns);
                EditorUtility.SetDirty(combatants);
                AssetDatabase.SaveAssetIfDirty(patterns);
                AssetDatabase.SaveAssetIfDirty(combatants);
                File.Delete(path);
            }
        }

        [Test] public void SessionResolvesMonsterPatternsAndBothWeightBlocks()
        {
            var session = CreateSession(out _, out _);
            session.Initialize("pc_hero", new CharacterStatLevels(1, 1, 1), 23, "mon_gob_default", 1);
            Assert.That(session.MonsterPattern.Id, Is.EqualTo("pat_gob_a"));
            Assert.That(session.MonsterSkills.Count, Is.EqualTo(2));
            Assert.That(session.Monster.Data, Is.Null, "SPUM monsters do not use Pixem appearance data.");
            var state = session.Monster.State;
            Assert.That(state.MaxHp, Is.EqualTo(80));
            state.ApplyDamage(10);
            state.TrySpendStamina(10);
            var pattern = session.MonsterPattern;
            Assert.That(pattern.Slots.Select(s => s.InitialWeight), Is.EqualTo(new[] { 30f, 70f }));
            Assert.That(pattern.Transitions.Select(t => t.Weight), Is.EqualTo(new[] { 30f, 70f, 30f, 70f }));
            var first = session.MonsterSkills["slot_01"];
            var second = session.MonsterSkills["slot_02"];
            Assert.That((first.Skill.Id, first.Skill.LaneId, first.Projectile.Id), Is.EqualTo(("SK_RUSTYDAGGER", 3, "PR_RUSTYDAGGER")));
            Assert.That((second.Skill.Id, second.Skill.LaneId, second.Projectile.Id), Is.EqualTo(("SK_RUSTYSWORD", 2, "PR_RUSTYSWORD")));
            Assert.That((pattern.MinSelectionIntervalSeconds, pattern.MaxSelectionIntervalSeconds), Is.EqualTo((1f, 4f)));
            Assert.That((pattern.RecoveryEnterRatio, pattern.RecoveryExitRatio), Is.EqualTo((0.2f, 0.4f)));
            session.DisposePartial();
            session.Initialize("pc_hero", new CharacterStatLevels(1, 1, 1), 23, "mon_kinggob_default", 1);
            Assert.That(session.Monster.name, Is.EqualTo("SPUM_Goblin_King(Clone)"));
            Assert.That(session.Monster.State, Is.Not.SameAs(state));
            Assert.That(session.Monster.State.CurrentHp, Is.EqualTo(220));
            Assert.That(session.Monster.State.CurrentStamina, Is.EqualTo(60));
            Assert.That(session.MonsterPattern.Id, Is.EqualTo("pat_kinggob_a"));
            Assert.That(session.MonsterSkills.Count, Is.EqualTo(4));
        }

        [TestCase(0)] [TestCase(23)] [TestCase(50)]
        public void CharacterPreservesCurrentHpAndFillsStamina(float hp)
        {
            var state = catalog.LoadCharacter("pc_hero", new CharacterStatLevels(1, 1, 1), hp).CreateCombatant();
            Assert.That(state.CurrentHp, Is.EqualTo(hp));
            Assert.That(state.CurrentStamina, Is.EqualTo(50));
            Assert.That(state.StaminaRegenPerSec, Is.EqualTo(10));
        }
        [Test] public void MonsterStartsFullAndInstancesAreIndependent()
        {
            var data = catalog.LoadMonster("mon_kinggob_default", 1);
            var first = data.CreateCombatant();
            Assert.That(first.CurrentHp, Is.EqualTo(220));
            Assert.That(first.CurrentStamina, Is.EqualTo(60));
            Assert.That(data.CreateCombatant(), Is.Not.SameAs(first));
        }
        [Test]
        public void StaminaRecoveryAppliesElapsedIntervalsAndDiscardsTimeAtMaximum()
        {
            var state = new Combatant("hero", 50f, 50f, 10f, 2f);
            var changes = new List<float>();
            state.StaminaChanged += combatant => changes.Add(combatant.CurrentStamina);

            state.TickRegen(4f);
            Assert.That(changes, Is.Empty);
            Assert.That(state.TrySpendStamina(3f), Is.True);
            state.TickRegen(1.6f);
            Assert.That(state.CurrentStamina, Is.EqualTo(10f));

            Assert.That(state.TrySpendStamina(0.5f), Is.True);
            state.TickRegen(0.4f);
            Assert.That(state.CurrentStamina, Is.EqualTo(9.5f));
            state.TickRegen(0.1f);
            Assert.That(state.CurrentStamina, Is.EqualTo(10f));
            Assert.That(changes, Is.EqualTo(new[] { 7f, 10f, 9.5f, 10f }));
        }

        [Test]
        public void FractionalRateKeepsPartialTimeAfterSpendingAndRecoveringBelowMaximum()
        {
            var state = new Combatant("monster", 50f, 50f, 10f, 0.5f);
            Assert.That(state.TrySpendStamina(2f), Is.True);

            state.TickRegen(1.5f);
            Assert.That(state.CurrentStamina, Is.EqualTo(8f));
            Assert.That(state.TrySpendStamina(1.25f), Is.True);
            state.TickRegen(0.5f);
            Assert.That(state.CurrentStamina, Is.EqualTo(7.75f));

            state.TickRegen(2.5f);
            Assert.That(state.CurrentStamina, Is.EqualTo(8.75f));
            state.TickRegen(1.5f);
            Assert.That(state.CurrentStamina, Is.EqualTo(9.75f));
        }

        [Test]
        public void ZeroRateDeadCombatantsAndInvalidElapsedTimeDoNotRecoverStamina()
        {
            var zeroRate = new Combatant("zero", 50f, 50f, 10f, 0f);
            var dead = new Combatant("dead", 50f, 0f, 10f, 2f);
            foreach (var state in new[] { zeroRate, dead })
            {
                Assert.That(state.TrySpendStamina(1f), Is.True);
                state.StaminaChanged += _ => Assert.Fail("Stamina recovered while recovery was disabled.");
                state.TickRegen(100f);
                Assert.That(state.CurrentStamina, Is.EqualTo(9f));
            }

            var alive = new Combatant("alive", 50f, 50f, 10f, 2f);
            Assert.That(alive.TrySpendStamina(1f), Is.True);
            alive.TickRegen(0.25f);
            foreach (var deltaTime in new[] { 0f, -1f, float.NaN, float.PositiveInfinity })
                alive.TickRegen(deltaTime);
            Assert.That(alive.CurrentStamina, Is.EqualTo(9f));
            alive.TickRegen(0.25f);
            Assert.That(alive.CurrentStamina, Is.EqualTo(10f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new Combatant("invalid", 50f, 50f, 10f, -1f));
        }

        [Test] public void UnknownOrMissingLevelFailsWithoutFallback()
        {
            Assert.Throws<KeyNotFoundException>(() => catalog.LoadCharacter("pc_hidden", new CharacterStatLevels(1, 1, 1), 1));
            Assert.Throws<KeyNotFoundException>(() => catalog.LoadCharacter("unknown", new CharacterStatLevels(1, 1, 1), 1));
            Assert.Throws<KeyNotFoundException>(() => catalog.LoadMonster("mon_gob_default", 4));
        }
        [TestCase(-1)] [TestCase(51)] [TestCase(float.NaN)] [TestCase(float.PositiveInfinity)]
        public void InvalidCurrentHpIsRejected(float hp)
        { Assert.Throws<ArgumentOutOfRangeException>(() => catalog.LoadCharacter("pc_hero", new CharacterStatLevels(1, 1, 1), hp)); }

        [Test] public void InitializationCreatesTwoObjectsAndCanBeDisposedAndRepeated()
        {
            var initializer = CreateSession(out var heroSlot, out var enemySlot);
            initializer.Initialize("pc_hero", new CharacterStatLevels(1, 1, 1), 23, "mon_gob_default", 1);
            Assert.That(initializer.Character.transform.parent, Is.SameAs(heroSlot));
            Assert.That(initializer.Monster.transform.parent, Is.SameAs(enemySlot));
            Assert.That(initializer.Character.Data, Is.SameAs(initializer.Character.GetComponent<PixemSaveCharacter>().CharacterData));
            Assert.That(initializer.Character.State.CurrentHp, Is.EqualTo(23));
            Assert.Throws<InvalidOperationException>(() => initializer.Initialize("pc_hero", new CharacterStatLevels(1, 1, 1), 23, "mon_gob_default", 1));
            initializer.DisposePartial();
            Assert.That(heroSlot.childCount, Is.Zero);
            Assert.That(enemySlot.childCount, Is.Zero);
            initializer.Initialize("pc_hero", new CharacterStatLevels(2, 2, 2), 60, "mon_devilsl_default", 1);
            Assert.That(initializer.Monster.State.MaxHp, Is.EqualTo(180));
        }
        [Test] public void InvalidMonsterLeavesNoPartialCharacter()
        {
            var initializer = CreateSession(out var heroSlot, out var enemySlot);
            var error = Assert.Throws<KeyNotFoundException>(() => initializer.Initialize("pc_hero", new CharacterStatLevels(1, 1, 1), 23, "missing", 1));
            Assert.That(error.Message, Does.Contain(battleCatalog.name).And.Contain("Monsters").And.Contain("missing"));
            Assert.That(heroSlot.childCount, Is.Zero);
            Assert.That(enemySlot.childCount, Is.Zero);
            Assert.That(initializer.Character, Is.Null);
        }

        [Test] public void InvalidLoadoutReportsActiveSlotsAndDoesNotStartTheSession()
        {
            var initializer = CreateSession(out var heroSlot, out var enemySlot);
            var loadout = ScriptableObject.CreateInstance<CharacterSkillLoadout>();
            try
            {
                var data = new SerializedObject(loadout);
                data.FindProperty("catalog").objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<SkillCatalog>(SkillDataImporter.AssetPath);
                var ids = data.FindProperty("skillIds");
                ids.GetArrayElementAtIndex(0).stringValue = "SK_CARROT";
                ids.GetArrayElementAtIndex(1).stringValue = "SK_MISSING";
                data.ApplyModifiedPropertiesWithoutUndo();
                initializer.SetSkillLoadout(loadout);

                var error = Assert.Throws<InvalidOperationException>(
                    () => initializer.Initialize("pc_hero", new CharacterStatLevels(1, 1, 1), 23, "mon_gob_default", 1));
                Assert.That(error.Message, Does.Contain("Slot 2 (skill_id 'SK_MISSING')")
                    .And.Contain("Slot 3 (skill_id '')").And.Not.Contain("Slot 4"));
                Assert.That(initializer.CharacterSkills, Is.Null);
                Assert.That(heroSlot.childCount, Is.Zero);
                Assert.That(enemySlot.childCount, Is.Zero);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(loadout);
            }
        }

        private BattleSessionInitializer CreateSession(out Transform heroSlot, out Transform enemySlot)
        {
            heroSlot = new GameObject("HeroSlot").transform;
            heroSlot.SetParent(root.transform);
            enemySlot = new GameObject("EnemySlot").transform;
            enemySlot.SetParent(root.transform);

            var initializer = root.AddComponent<BattleSessionInitializer>();
            var savedCatalog = AssetDatabase.LoadAssetAtPath<CombatantCatalog>(CombatantDataImporter.AssetPath);
            battleCatalog = UnityEngine.Object.Instantiate(savedCatalog);
            initializer.SetCatalog(battleCatalog);
            initializer.SetSlots(heroSlot, enemySlot);
            var serialized = new SerializedObject(initializer);
            serialized.FindProperty("feedbackPrefab").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<BattleFeedback>("Assets/Prefabs/BattleFeedback.prefab");
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return initializer;
        }

        [Test] public void SavedCatalogMatchesAllMonsterCsvDefinitionsStatsAndSlots()
        {
            var saved = AssetDatabase.LoadAssetAtPath<CombatantCatalog>(CombatantDataImporter.AssetPath);
            var serialized = new SerializedObject(saved);
            Assert.That(serialized.FindProperty("charactors").displayName, Is.EqualTo("Charactors"));
            Assert.That(serialized.FindProperty("monsters").displayName, Is.EqualTo("Monsters"));

            var savedHero = saved.Characters.Single(entry => entry.Id == "pc_hero");
            Assert.That(AssetDatabase.GetAssetPath(savedHero.BattleViewPrefab), Is.EqualTo("Assets/Prefabs/Hero_1.prefab"));
            Assert.That(savedHero.AppearanceData,
                Is.SameAs(savedHero.BattleViewPrefab.GetComponent<PixemSaveCharacter>().CharacterData));
            Assert.That(saved.Monsters.Select(d => d.Id), Is.EqualTo(catalog.Monsters.Select(d => d.Id)));
            Assert.That(saved.Monsters.Count, Is.EqualTo(23));
            var rows = File.ReadLines(SlotCsv).Skip(3).Select(row => row.Split(',')).ToArray();
            foreach (var expected in catalog.Monsters)
            {
                var monster = saved.Monsters.Single(entry => entry.Id == expected.Id);
                Assert.That((monster.DisplayName, monster.PatternId, monster.PrefabId),
                    Is.EqualTo((expected.DisplayName, expected.PatternId, expected.PrefabId)), expected.Id);
                AssertCatalogLink(monster, expected.PrefabId);
                var level = monster.Id.EndsWith("_lv2") ? 2 : 1; // 3계층 Lv.2 몬스터는 2레벨 행만 가진다.
                var stats = saved.LoadMonster(monster.Id, level);
                var expectedStats = catalog.LoadMonster(monster.Id, level);
                Assert.That((stats.MaxHp, stats.MaxStamina, stats.StaminaRegenPerSec),
                    Is.EqualTo((expectedStats.MaxHp, expectedStats.MaxStamina, expectedStats.StaminaRegenPerSec)), monster.Id);
                var pattern = saved.MonsterPatterns.Find(stats);
                Assert.That(pattern.Slots.Select(slot => (slot.SlotId, slot.SkillId)),
                    Is.EqualTo(rows.Where(row => row[0] == pattern.Id).Select(row => (row[1], row[2]))));
                Assert.That(saved.MonsterPatterns.ResolveSkills(pattern).Count, Is.EqualTo(pattern.Slots.Count));
            }
            var prefab = GetCatalogEntry(serialized, "charactors", "pc_hero").FindPropertyRelative("battleViewPrefab");
            Assert.That(prefab.displayName, Is.EqualTo("Battle View Prefab"));
        }

        [Test] public void ChangingOnlyCatalogPrefabChangesSpawnWhilePreservingUnitData()
        {
            var initializer = CreateSession(out _, out var enemySlot);
            var savedMonster = battleCatalog.Monsters.Single(entry => entry.Id == "mon_devilsl_default");
            var goblinPrefab = battleCatalog.Monsters.Single(entry => entry.Id == "mon_gob_default").BattleViewPrefab;
            SetMonsterPrefab("mon_devilsl_default", goblinPrefab);

            initializer.Initialize("Hero_1", new CharacterStatLevels(1, 1, 1), 23f, "mon_devilsl_default", 1);

            var enemy = initializer.Monster;
            Assert.That(enemy.transform.parent, Is.SameAs(enemySlot));
            Assert.That(enemy.name, Is.EqualTo("SPUM_Goblin_Default(Clone)"));
            Assert.That(enemy.UnitId, Is.EqualTo(savedMonster.Id));
            Assert.That(enemy.State.MaxHp, Is.EqualTo(180));
            Assert.That(enemy.Data, Is.Null);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void InvalidMonsterPrefabIsDiagnosedBeforeEitherSlotSpawns(bool missingView)
        {
            var initializer = CreateSession(out var heroSlot, out var enemySlot);
            var invalidPrefab = missingView ? new GameObject("MissingViewPrefab") : null;
            if (invalidPrefab != null) invalidPrefab.transform.SetParent(root.transform);
            SetMonsterPrefab("mon_devilsl_default", invalidPrefab);

            var error = Assert.Throws<InvalidOperationException>(
                () => initializer.Initialize("pc_hero", new CharacterStatLevels(1, 1, 1), 23, "mon_devilsl_default", 1));

            Assert.That(error.Message, Does.Contain(battleCatalog.name)
                .And.Contain("Monsters").And.Contain("mon_devilsl_default")
                .And.Contain(missingView ? "missing root CombatantView" : "missing Battle View Prefab"));
            Assert.That(heroSlot.childCount, Is.Zero);
            Assert.That(enemySlot.childCount, Is.Zero);
        }

        [Test] public void ReimportPreservesAssetIdentityAndHeroLinksAndRestoresCsvMonsterLinks()
        {
            var path = AssetDatabase.GenerateUniqueAssetPath("Assets/CombatantCatalogImportTest.asset");
            Assert.That(AssetDatabase.CopyAsset(CombatantDataImporter.AssetPath, path), Is.True);
            var csvPath = Path.GetTempFileName();
            try
            {
                WriteCharacterCsv(csvPath, csv => csv
                    .Replace(",1,1,1,37,,pc_hero,1,", ",2,1,3,37,,pc_hero,1,")
                    .Replace(",,5,5,5", ",,3,2,4"));
                var guid = AssetDatabase.AssetPathToGUID(path);
                var stored = AssetDatabase.LoadAssetAtPath<CombatantCatalog>(path);
                var serialized = new SerializedObject(stored);
                var hero = stored.Characters.Single(entry => entry.Id == "pc_hero");
                var testPrefab = stored.Monsters.Single(entry => entry.Id == "mon_devilsl_default").BattleViewPrefab;
                var goblin = stored.Monsters.Single(entry => entry.Id == "mon_gob_default");
                var expectedPrefab = goblin.BattleViewPrefab;
                var patterns = stored.MonsterPatterns;
                var monsterEntry = GetCatalogEntry(serialized, "monsters", goblin.Id);
                monsterEntry.FindPropertyRelative("battleViewPrefab").objectReferenceValue = testPrefab;
                monsterEntry.FindPropertyRelative("appearanceData").objectReferenceValue = null;
                var heroOverrides = serialized.FindProperty("charactors").GetArrayElementAtIndex(0);
                heroOverrides.FindPropertyRelative("battleKey").stringValue = "ManualHero";
                heroOverrides.FindPropertyRelative("initialGold").intValue = 19;
                heroOverrides.FindPropertyRelative("hasInitialGold").boolValue = true;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                Assert.That(stored.GetInitialCharacterGold("ManualHero"), Is.EqualTo(19));

                LogAssert.Expect(LogType.Warning, $"{csvPath}: character_status_by_level [pc_hidden]: no level stats; this ID cannot be spawned.");
                CombatantDataImporter.ImportFiles(csvPath, CombatantDataImporter.MonsterCsvPath, path, FixtureMaxGold);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

                Assert.That(AssetDatabase.AssetPathToGUID(path), Is.EqualTo(guid));
                var imported = AssetDatabase.LoadAssetAtPath<CombatantCatalog>(path);
                Assert.That(imported.CharacterLevels.Count, Is.EqualTo(catalog.CharacterLevels.Count));
                Assert.That(imported.MonsterLevels.Count, Is.EqualTo(catalog.MonsterLevels.Count));
                Assert.That(imported.MonsterPatterns, Is.SameAs(patterns));
                var importedHero = imported.Characters.Single(entry => entry.Id == hero.Id);
                Assert.That(importedHero.BattleViewPrefab, Is.SameAs(hero.BattleViewPrefab));
                Assert.That(importedHero.AppearanceData, Is.SameAs(hero.AppearanceData));
                Assert.That(importedHero.BattleKey, Is.EqualTo("ManualHero"));
                Assert.That(imported.GetInitialCharacterGold("ManualHero"), Is.EqualTo(37));
                var importedGoblin = imported.Monsters.Single(entry => entry.Id == goblin.Id);
                Assert.That(importedGoblin.BattleViewPrefab, Is.SameAs(expectedPrefab));
                Assert.That(importedGoblin.AppearanceData, Is.Null);
                Assert.That(importedGoblin.PrefabId, Is.EqualTo("SPUM_Goblin_Default"));

                var initial = imported.GetInitialCharacterStatLevels("ManualHero");
                Assert.That(LevelTuple(initial), Is.EqualTo((2, 1, 3)));
                Assert.That(LevelTuple(imported.GetMaxCharacterStatLevels()), Is.EqualTo((3, 2, 4)));
                Assert.That(StatTuple(imported.LoadCharacter("ManualHero", initial)), Is.EqualTo((75f, 50f, 14f)));
                Assert.That(StatTuple(imported.LoadCharacter("ManualHero", imported.GetMaxCharacterStatLevels())),
                    Is.EqualTo((100f, 60f, 16f)));
                Assert.Throws<ArgumentOutOfRangeException>(() =>
                    imported.LoadCharacter("ManualHero", new CharacterStatLevels(1, 3, 1)));
                Assert.Throws<ArgumentOutOfRangeException>(() =>
                    imported.LoadCharacter("ManualHero", new CharacterStatLevels(5, 2, 4), 12));
            }
            finally
            {
                File.Delete(csvPath);
                AssetDatabase.DeleteAsset(path);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FailedCombatantImportLeavesTheCatalogIntact(bool invalidMonster)
        {
            var path = AssetDatabase.GenerateUniqueAssetPath("Assets/CombatantCatalogImportTest.asset");
            Assert.That(AssetDatabase.CopyAsset(CombatantDataImporter.AssetPath, path), Is.True);
            var characterPath = Path.GetTempFileName();
            var monsterPath = Path.GetTempFileName();
            try
            {
                WriteCharacterCsv(characterPath, csv => csv.Replace(",1,1,1,37,,pc_hero,1,",
                    invalidMonster ? ",2,1,3,37,,pc_hero,1," : ",6,1,1,37,,pc_hero,1,"));
                File.WriteAllText(monsterPath, "invalid monster CSV");
                var invalidPath = invalidMonster ? monsterPath : characterPath;
                var stored = AssetDatabase.LoadAssetAtPath<CombatantCatalog>(path);
                var original = EditorJsonUtility.ToJson(stored);
                var originalBytes = File.ReadAllBytes(path);

                var error = Assert.Throws<FormatException>(() => CombatantDataImporter.ImportFiles(characterPath,
                    invalidMonster ? monsterPath : CombatantDataImporter.MonsterCsvPath, path, FixtureMaxGold));

                Assert.That(error.Message, Does.Contain(invalidPath));
                Assert.That(EditorJsonUtility.ToJson(stored), Is.EqualTo(original));
                Assert.That(File.ReadAllBytes(path), Is.EqualTo(originalBytes));
            }
            finally
            {
                File.Delete(characterPath);
                File.Delete(monsterPath);
                AssetDatabase.DeleteAsset(path);
            }
        }

        [Test]
        public void GeneralImportStillProtectsRemovedMonsterIds()
        {
            var monsterPath = Path.GetTempFileName();
            try
            {
                var original = File.ReadAllBytes(CombatantDataImporter.AssetPath);
                var encoding = Encoding.GetEncoding(28591);
                var csv = File.ReadAllText(CombatantDataImporter.MonsterCsvPath, encoding);
                File.WriteAllText(monsterPath, Regex.Replace(csv, @"(?m)^mon_kinggob_default,.*\n", ""), encoding);
                var error = Assert.Throws<InvalidOperationException>(() => CombatantDataImporter.ImportFiles(
                    CombatantDataImporter.CharacterCsvPath, monsterPath, CombatantDataImporter.AssetPath, FixtureMaxGold));
                Assert.That(error.Message, Does.Contain("Removed CSV ID").And.Contain("mon_kinggob_default"));
                Assert.That(File.ReadAllBytes(CombatantDataImporter.AssetPath), Is.EqualTo(original));
            }
            finally { File.Delete(monsterPath); }
        }

        [TestCase("pat_gob_a", "pat_missing", "missing pattern")]
        [TestCase("SPUM_Goblin_Default", "MissingPrefab_1", "prefab not found")]
        [TestCase("SPUM_Goblin_Default", "Goblin_1", "prefab not found")]
        public void BrokenMonsterReferencesPreserveBothCatalogs(string source, string replacement, string cause)
        {
            var monsterPath = Path.GetTempFileName();
            try
            {
                var originalCombatants = File.ReadAllBytes(CombatantDataImporter.AssetPath);
                var originalPatterns = File.ReadAllBytes(MonsterPatternImporter.AssetPath);
                var encoding = Encoding.GetEncoding(28591);
                var csv = File.ReadAllText(CombatantDataImporter.MonsterCsvPath, encoding);
                File.WriteAllText(monsterPath, csv.Replace(source, replacement), encoding);
                var error = Assert.Throws<FormatException>(() => CombatantDataImporter.ImportFiles(
                    CombatantDataImporter.CharacterCsvPath, monsterPath, CombatantDataImporter.AssetPath, FixtureMaxGold));
                Assert.That(error.Message, Does.Contain(monsterPath).And.Contain("mon_gob_default").And.Contain(cause));
                Assert.That(File.ReadAllBytes(CombatantDataImporter.AssetPath), Is.EqualTo(originalCombatants));
                Assert.That(File.ReadAllBytes(MonsterPatternImporter.AssetPath), Is.EqualTo(originalPatterns));
            }
            finally { File.Delete(monsterPath); }
        }

        private static void WriteCharacterCsv(string path, Func<string, string> update)
        {
            // Preserve the source bytes outside the ASCII fields being varied by the tests.
            var encoding = Encoding.GetEncoding(28591);
            var original = File.ReadAllText(CombatantDataImporter.CharacterCsvPath, encoding);
            var fixture = Regex.Replace(original, @"(?m)^(pc_hero,[^,]*,1,1,1,)[0-9]+,", "${1}37,");
            fixture = Regex.Replace(fixture, @"(?m)^(pc_hidden,[^,]*,1,1,1,)[0-9]+,", "${1}61,");
            var updated = update(fixture);
            Assert.That(updated, Is.Not.EqualTo(original));
            File.WriteAllText(path, updated, encoding);
        }

        private void SetMonsterPrefab(string id, GameObject prefab)
        {
            var serialized = new SerializedObject(battleCatalog);
            GetCatalogEntry(serialized, "monsters", id).FindPropertyRelative("battleViewPrefab").objectReferenceValue = prefab;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static SerializedProperty GetCatalogEntry(SerializedObject catalogData, string list, string id)
        {
            var entries = catalogData.FindProperty(list);
            for (var i = 0; i < entries.arraySize; i++)
            {
                var entry = entries.GetArrayElementAtIndex(i);
                if (entry.FindPropertyRelative("id").stringValue == id)
                    return entry;
            }

            throw new AssertionException($"Missing {list} entry '{id}'.");
        }

        private static void AssertCatalogLink(CombatantDefinition definition, string prefabName)
        {
            Assert.That(AssetDatabase.GetAssetPath(definition.BattleViewPrefab), Is.EqualTo(ThrowingWorld.Editor.MonsterPrefabLocator.Find(prefabName)));
            Assert.That(definition.BattleViewPrefab.GetComponent<CombatantVisual>(), Is.Not.Null);
            Assert.That(definition.AppearanceData, Is.Null);
        }

        private const string Header = "character,,,,,,,character_status_by_level,,,,,,status_config,,\n" +
            "character_id,name,initial_level_max_hp,initial_level_max_st,initial_level_recovery_st,initial_gold,," +
            "character_id,level,max_hp,max_stamina,stamina_recovery_per_sec,,max_level_max_hp,max_level_max_st,max_level_recovery_st\n" +
            "string,string,int,int,int,int,,string,int,int,int,float,,int,int,int\n";
        private const string ValidRow = "hero,Hero,1,1,1,17,,hero,1,50,100,1,,1,1,1";

        [TestCase(false)]
        [TestCase(true)]
        public void EmptyCharacterLevelTableFailsBeforeCreatingOrUpdatingTheCatalog(bool existing)
        {
            var path = AssetDatabase.GenerateUniqueAssetPath("Assets/CombatantCatalogImportTest.asset");
            var characterPath = Path.GetTempFileName();
            try
            {
                if (existing) Assert.That(AssetDatabase.CopyAsset(CombatantDataImporter.AssetPath, path), Is.True);
                var original = existing ? File.ReadAllBytes(path) : null;
                WriteCharacterCsv(characterPath, _ => Header + "pc_hero,Hero,1,1,1,37,,,,,,,,1,1,1\npc_hidden,Hidden,1,1,1,61");

                var error = Assert.Throws<FormatException>(() =>
                    CombatantDataImporter.ImportFiles(characterPath, CombatantDataImporter.MonsterCsvPath, path, FixtureMaxGold));
                Assert.That(error.Message, Does.Contain("character_status_by_level").And.Contain("empty stats table"));
                if (existing) Assert.That(File.ReadAllBytes(path), Is.EqualTo(original));
                else Assert.That(AssetDatabase.LoadMainAssetAtPath(path), Is.Null);
            }
            finally
            {
                File.Delete(characterPath);
                if (existing) AssetDatabase.DeleteAsset(path);
            }
        }

        [Test] public void ParserSupportsQuotedNamesAndInvariantFractions()
        {
            var table = CombatantCsvReader.Parse(Header + "hero,\"A, \"\"hero\"\"\",1,1,1,17,,hero,1,50,100,0.5,,1,1,1\n", false, FixtureMaxGold);
            Assert.That(table.Definitions[0].DisplayName, Is.EqualTo("A, \"hero\""));
            Assert.That(table.Levels[0].StaminaRegenPerSec, Is.EqualTo(0.5f));
        }

        [TestCase("hero,1,50", "missing,1,50", "[missing]", "unknown stat reference")]
        [TestCase("hero,1,50", "hero,0,50", "[hero]", "level '0'")]
        [TestCase("hero,1,50", "hero,1,0", "[hero] level 1", "max_hp '0'")]
        [TestCase("100,1,,", "100,NaN,,", "[hero] level 1", "stamina_recovery_per_sec 'NaN'")]
        [TestCase("100,1,,", "100,-1,,", "[hero] level 1", "stamina_recovery_per_sec '-1'")]
        [TestCase("Hero", "\"Broken", "line 4", "Unterminated CSV quote")]
        [TestCase("Hero,1,1,1", "Hero,0,1,1", "[hero]", "initial_level_max_hp '0'")]
        [TestCase("Hero,1,1,1", "Hero,1,1.5,1", "[hero]", "initial_level_max_st '1.5'")]
        [TestCase("Hero,1,1,1", "Hero,1,1,2", "[hero]", "initial_level_recovery_st 2 exceeds its cap of 1")]
        [TestCase(",,1,1,1", ",,0,1,1", "status_config", "max_level_max_hp '0'")]
        [TestCase(",,1,1,1", ",,1,no,1", "status_config", "max_level_max_st 'no'")]
        [TestCase(",,1,1,1", ",,1,1", "status_config", "max_level_recovery_st ''")]
        [TestCase(",,1,1,1", "", "status_config", "missing required record")]
        [TestCase(",,1,1,1", ",,1,2,1", "[hero]", "missing max_stamina at level 2")]
        [TestCase(",,1,1,1", ",,1,1,3", "[hero]", "missing stamina_recovery_per_sec at level 2")]
        [TestCase(",,1,1,1", ",,3,1,1\n,,,,,,,hero,3,75,60,2", "[hero]", "missing max_hp at level 2")]
        public void InvalidCharacterCsvReportsWhatFailed(string source, string replacement, string context, string cause)
        {
            var error = Assert.Throws<FormatException>(() => CombatantCsvReader.Parse(Header + ValidRow.Replace(source, replacement), false, FixtureMaxGold));
            Assert.That(error.Message, Does.Contain(context).And.Contain(cause));
        }

        [TestCase("hero,Other,1,1,1", "character row 5 [hero]", "duplicate ID")]
        [TestCase(",,,,,,,hero,1,60,100,1", "[hero] level 1", "duplicate ID/level")]
        [TestCase(",,,,,,,,,,,,,1,1,1", "status_config row 5", "exactly one record")]
        public void DuplicateCsvRecordsAreRejected(string row, string context, string cause)
        {
            var error = Assert.Throws<FormatException>(() => CombatantCsvReader.Parse(Header + ValidRow + "\n" + row, false, FixtureMaxGold));
            Assert.That(error.Message, Does.Contain(context).And.Contain(cause));
        }

        [Test]
        public void CharacterConfigTableIsRequired()
        {
            var error = Assert.Throws<FormatException>(() =>
                CombatantCsvReader.Parse(Header.Replace("status_config", "") + ValidRow, false, FixtureMaxGold));
            Assert.That(error.Message, Does.Contain("status_config").And.Contain("missing table"));
        }

        [Test]
        public void MonsterCsvSupportsSharedPrefabsWithoutPlayerGrowthSettings()
        {
            var table = CombatantCsvReader.Parse(MonsterHeader +
                "goblin,Goblin,pat_gob_a,Goblin_1,,goblin,1,50,50,10\n" +
                "king,King,pat_kinggob_a,Goblin_1,,king,2,100,70,14\n", true);
            Assert.That(table.Definitions.Select(d => (d.Id, d.PatternId, d.PrefabId)), Is.EqualTo(new[]
            {
                ("goblin", "pat_gob_a", "Goblin_1"), ("king", "pat_kinggob_a", "Goblin_1")
            }));
            Assert.That(table.Levels.Select(row => row.Level), Is.EqualTo(new[] { 1, 2 }));
        }

        [Test]
        public void DamageFloorStopsHealthAtTheFloorWithoutRaisingIt()
        {
            var state = new Combatant("hero", 100f, 100f, 10f, 1f);
            state.SetDamageFloor(1f);
            state.ApplyDamage(30f);
            Assert.That(state.CurrentHp, Is.EqualTo(70f));
            state.ApplyDamage(9999f);
            Assert.That(state.CurrentHp, Is.EqualTo(1f));

            var wounded = new Combatant("hero", 100f, 0.5f, 10f, 1f);
            wounded.SetDamageFloor(1f);
            wounded.ApplyDamage(10f);
            Assert.That(wounded.CurrentHp, Is.EqualTo(0.5f), "A floor must not heal.");

            var normal = new Combatant("hero", 100f, 100f, 10f, 1f);
            normal.ApplyDamage(9999f);
            Assert.That(normal.CurrentHp, Is.Zero);
            Assert.Throws<ArgumentOutOfRangeException>(() => normal.SetDamageFloor(101f));
        }

        private const string MonsterHeader =
            "monster,,,,,monster_status_by_level,,,,\n" +
            "monster_id,name,pattern_id,prefab_id,,monster_id,level,max_hp,max_stamina,stamina_recovery_per_sec\n" +
            "string,string,string,string,,string,int,int,int,float\n";

        [TestCase("goblin,Goblin,pat_gob_a,,,goblin,1,50,50,10", "prefab_id")]
        [TestCase("goblin,Goblin,,Goblin_1,,goblin,1,50,50,10", "pattern_id")]
        [TestCase("goblin,Goblin,pat_gob_a,Goblin_1.prefab,,goblin,1,50,50,10", "prefab_id")]
        [TestCase("goblin,Goblin,pat_gob_a,Goblin_1,,goblin,1,50,50,10\ngoblin,King,pat_gob_a,Goblin_1", "duplicate ID")]
        public void MonsterCsvRejectsInvalidRequiredData(string row, string cause)
        {
            var error = Assert.Throws<FormatException>(() => CombatantCsvReader.Parse(MonsterHeader + row, true));
            Assert.That(error.Message, Does.Contain("[goblin]").And.Contain(cause));
        }
    }
}
