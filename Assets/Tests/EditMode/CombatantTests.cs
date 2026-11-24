using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using NUnit.Framework;
using ThrowingWorld.Core;
using ThrowingWorld.Editor;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEngine;

namespace ThrowingWorld.Tests
{
    public sealed class CombatantTests
    {
        private CombatantCatalog catalog;
        private CombatantCatalog battleCatalog;
        private GameObject root;
        [SetUp] public void SetUp()
        {
            var characters = CombatantCsvReader.ReadFile(CombatantDataImporter.CharacterCsvPath, false);
            var monsters = CombatantCsvReader.ReadFile(CombatantDataImporter.MonsterCsvPath, true);
            catalog = ScriptableObject.CreateInstance<CombatantCatalog>();
            catalog.SetImportedData(characters.Definitions.ToArray(), characters.Levels.ToArray(), monsters.Definitions.ToArray(), monsters.Levels.ToArray());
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
            Assert.That(catalog.Monsters[0].DisplayName, Is.EqualTo("평원 고블린"));
            Assert.That(catalog.LoadCharacter("pc_hero", 5, 12).MaxHp, Is.EqualTo(150));
            Assert.That(catalog.LoadMonster("mon_orc_001", 3).MaxHp, Is.EqualTo(120));
            Assert.That(catalog.LoadMonster("mon_gob_001", 1).PatternId, Is.EqualTo("pat_gob_a"));
        }
        [TestCase("pat_default,slot_01,slot_01,100", "pat_default,slot_01,slot_01,0", "sum is zero")]
        [TestCase("pat_default,slot_01,slot_01,100", "", "missing transition")]
        [TestCase("pat_default,slot_01,slot_01,100", "pat_default,slot_01,slot_02,100", "undefined")]
        [TestCase("pat_orc_a,slot_02,30,SK_FRYINGPAN", "pat_orc_a,slot_01,30,SK_FRYINGPAN", "duplicate slot_id")]
        [TestCase("SK_FRYINGPAN", "SK_UNKNOWN", "missing skill")]
        [TestCase("slot_02,30,SK_FRYINGPAN", "slot_02,NaN,SK_FRYINGPAN", "finite")]
        public void InvalidWeightReimportPreservesSavedCatalog(string before, string after, string cause)
        {
            var path = Path.GetTempFileName();
            try
            {
                var source = File.ReadAllText("Assets/Data/Pattern_Weight.csv");
                File.WriteAllText(path, source.Replace(before, after));
                var original = File.ReadAllBytes(MonsterPatternImporter.AssetPath);
                var error = Assert.Throws<FormatException>(() =>
                    MonsterPatternImporter.ImportFiles("Assets/Data/Pattern_Master.csv", path));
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
                var source = File.ReadAllText("Assets/Data/Pattern_Weight.csv");
                File.WriteAllText(path, source.Replace("pat_orc_a,slot_02,30,SK_FRYINGPAN", "pat_orc_a,slot_02,30,SK_CARROT"));
                MonsterPatternImporter.ImportFiles("Assets/Data/Pattern_Master.csv", path);
                var pattern = patterns.Patterns.Single(p => p.Id == "pat_orc_a");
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
                ai.Tick(2, owner, skills, i => skills.TryUseSkill(i + 1, 2) == SkillUseResult.Success);
                var selected = ai.LastSuccess;
                Assert.That(selected, Is.InRange(0, 1));
                Assert.That(skills.GetRemainingCooldown(selected + 1), Is.EqualTo(definition.MaxCooldownSec));
                Assert.That(skills.GetRemainingCooldown(2 - selected), Is.Zero);
                Assert.That(owner.CurrentStamina, Is.EqualTo(100f - definition.StaminaCost));
                // The first slot is still cooling, so the next weighted choice must use the other slot.
                ai.Tick(2, owner, skills, i => skills.TryUseSkill(i + 1, 3) == SkillUseResult.Success);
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
            session.Initialize("pc_hero", 1, 23, "mon_gob_001", 1);
            Assert.That(session.MonsterPattern.Id, Is.EqualTo("pat_gob_a"));
            Assert.That(session.MonsterSkills.Count, Is.EqualTo(1));
            Assert.That(session.MonsterPattern.Transitions.Single().NextSlotId, Is.EqualTo("slot_01"));
            session.DisposePartial();
            session.Initialize("pc_hero", 1, 23, "mon_orc_001", 1);
            var orc = session.MonsterPattern;
            Assert.That(orc.Id, Is.EqualTo("pat_orc_a"));
            Assert.That(orc.Slots.Select(s => s.InitialWeight), Is.EqualTo(new[] {70f, 30f}));
            Assert.That(orc.Transitions.OrderBy(t => t.PreviousSlotId).ThenBy(t => t.NextSlotId).Select(t => t.Weight),
                Is.EqualTo(new[] {50f, 50f, 70f, 30f}));
            var first = session.MonsterSkills["slot_01"];
            var second = session.MonsterSkills["slot_02"];
            Assert.That((first.Skill.Id, first.Skill.LaneId, first.Projectile.Id), Is.EqualTo(("SK_CARROT", 3, "PR_CARROT")));
            Assert.That((second.Skill.Id, second.Skill.LaneId, second.Projectile.Id), Is.EqualTo(("SK_FRYINGPAN", 2, "PR_FRYINGPAN")));
            Assert.That((orc.MinSelectionIntervalFrames, orc.MaxSelectionIntervalFrames), Is.EqualTo((30, 60)));
            Assert.That((orc.RecoveryEnterRatio, orc.RecoveryExitRatio), Is.EqualTo((0.2f, 0.4f)));
            var patterns = battleCatalog.MonsterPatterns;
            var troll = patterns.Patterns.Single(p => p.Id == "pat_troll_a");
            Assert.That((troll.Slots.Count, troll.Transitions.Count), Is.EqualTo((3, 9)));
            var fallback = patterns.Find(new MonsterData("test", "", 1, 1, 0));
            Assert.That(fallback.Id, Is.EqualTo("pat_default"));
            var transition = fallback.Transitions.Single();
            Assert.That((transition.PreviousSlotId, transition.NextSlotId), Is.EqualTo(("slot_01", "slot_01")));
        }

        [TestCase(0)] [TestCase(23)] [TestCase(50)]
        public void CharacterPreservesCurrentHpAndFillsStamina(float hp)
        {
            var state = catalog.LoadCharacter("pc_hero", 1, hp).CreateCombatant();
            Assert.That(state.CurrentHp, Is.EqualTo(hp));
            Assert.That(state.CurrentStamina, Is.EqualTo(50));
            Assert.That(state.StaminaRegenPerSec, Is.EqualTo(10));
        }
        [Test] public void MonsterStartsFullAndInstancesAreIndependent()
        {
            var data = catalog.LoadMonster("mon_orc_001", 2);
            var first = data.CreateCombatant();
            Assert.That(first.CurrentHp, Is.EqualTo(100));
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
            Assert.Throws<KeyNotFoundException>(() => catalog.LoadCharacter("pc_hidden", 1, 1));
            Assert.Throws<KeyNotFoundException>(() => catalog.LoadCharacter("unknown", 1, 1));
            Assert.Throws<KeyNotFoundException>(() => catalog.LoadMonster("mon_gob_001", 4));
        }
        [TestCase(-1)] [TestCase(51)] [TestCase(float.NaN)] [TestCase(float.PositiveInfinity)]
        public void InvalidCurrentHpIsRejected(float hp)
        { Assert.Throws<ArgumentOutOfRangeException>(() => catalog.LoadCharacter("pc_hero", 1, hp)); }

        [Test] public void InitializationCreatesTwoObjectsAndCanBeDisposedAndRepeated()
        {
            var initializer = CreateSession(out var heroSlot, out var enemySlot);
            initializer.Initialize("pc_hero", 1, 23, "mon_gob_001", 1);
            Assert.That(initializer.Character.transform.parent, Is.SameAs(heroSlot));
            Assert.That(initializer.Monster.transform.parent, Is.SameAs(enemySlot));
            Assert.That(initializer.Character.Data, Is.SameAs(initializer.Character.GetComponent<PixemSaveCharacter>().CharacterData));
            Assert.That(initializer.Character.State.CurrentHp, Is.EqualTo(23));
            Assert.Throws<InvalidOperationException>(() => initializer.Initialize("pc_hero", 1, 23, "mon_gob_001", 1));
            initializer.DisposePartial();
            Assert.That(heroSlot.childCount, Is.Zero);
            Assert.That(enemySlot.childCount, Is.Zero);
            initializer.Initialize("pc_hero", 2, 60, "mon_orc_001", 3);
            Assert.That(initializer.Monster.State.MaxHp, Is.EqualTo(120));
        }
        [Test] public void InvalidMonsterLeavesNoPartialCharacter()
        {
            var initializer = CreateSession(out var heroSlot, out var enemySlot);
            var error = Assert.Throws<KeyNotFoundException>(() => initializer.Initialize("pc_hero", 1, 23, "missing", 1));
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
                    () => initializer.Initialize("pc_hero", 1, 23, "mon_gob_001", 1));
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

        [Test] public void SavedCatalogHasInspectorLinksForHeroAndBothMonsters()
        {
            var saved = AssetDatabase.LoadAssetAtPath<CombatantCatalog>(CombatantDataImporter.AssetPath);
            var serialized = new SerializedObject(saved);
            Assert.That(serialized.FindProperty("charactors").displayName, Is.EqualTo("Charactors"));
            Assert.That(serialized.FindProperty("monsters").displayName, Is.EqualTo("Monsters"));

            AssertCatalogLink(saved.Characters.Single(entry => entry.Id == "pc_hero"), "Hero_1");
            AssertCatalogLink(saved.Monsters.Single(entry => entry.Id == "mon_orc_001"), "Orc_1");
            AssertCatalogLink(saved.Monsters.Single(entry => entry.Id == "mon_gob_001"), "Goblin_1");
            var prefab = GetBattleViewPrefabProperty(serialized, "charactors", "pc_hero");
            Assert.That(prefab.displayName, Is.EqualTo("Battle View Prefab"));
        }

        [Test] public void ChangingOnlyCatalogPrefabChangesSpawnWhilePreservingUnitData()
        {
            var initializer = CreateSession(out _, out var enemySlot);
            var savedOrc = battleCatalog.Monsters.Single(entry => entry.Id == "mon_orc_001");
            var goblinPrefab = battleCatalog.Monsters.Single(entry => entry.Id == "mon_gob_001").BattleViewPrefab;
            SetMonsterPrefab("mon_orc_001", goblinPrefab);

            initializer.Initialize("Hero_1", 1, 23f, "Orc_1", 1);

            var enemy = initializer.Monster;
            Assert.That(enemy.transform.parent, Is.SameAs(enemySlot));
            Assert.That(enemy.name, Is.EqualTo("Goblin_1(Clone)"));
            Assert.That(enemy.UnitId, Is.EqualTo("mon_orc_001"));
            Assert.That(enemy.State.MaxHp, Is.EqualTo(80));
            Assert.That(enemy.Data, Is.SameAs(savedOrc.AppearanceData));
            Assert.That(enemy.GetComponent<PixemSaveCharacter>().CharacterData, Is.SameAs(savedOrc.AppearanceData));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void InvalidMonsterPrefabIsDiagnosedBeforeEitherSlotSpawns(bool missingView)
        {
            var initializer = CreateSession(out var heroSlot, out var enemySlot);
            var invalidPrefab = missingView ? new GameObject("MissingViewPrefab") : null;
            if (invalidPrefab != null) invalidPrefab.transform.SetParent(root.transform);
            SetMonsterPrefab("mon_orc_001", invalidPrefab);

            var error = Assert.Throws<InvalidOperationException>(
                () => initializer.Initialize("pc_hero", 1, 23, "mon_orc_001", 1));

            Assert.That(error.Message, Does.Contain(battleCatalog.name)
                .And.Contain("Monsters").And.Contain("mon_orc_001")
                .And.Contain(missingView ? "missing root CombatantView" : "missing Battle View Prefab"));
            Assert.That(heroSlot.childCount, Is.Zero);
            Assert.That(enemySlot.childCount, Is.Zero);
        }

        [Test] public void ReimportPreservesAssetIdentityAndManualLinks()
        {
            var path = AssetDatabase.GenerateUniqueAssetPath("Assets/CombatantCatalogImportTest.asset");
            Assert.That(AssetDatabase.CopyAsset(CombatantDataImporter.AssetPath, path), Is.True);
            try
            {
                var guid = AssetDatabase.AssetPathToGUID(path);
                var stored = AssetDatabase.LoadAssetAtPath<CombatantCatalog>(path);
                var serialized = new SerializedObject(stored);
                var orcPrefab = stored.Monsters.Single(entry => entry.Id == "mon_orc_001").BattleViewPrefab;
                var goblin = stored.Monsters.Single(entry => entry.Id == "mon_gob_001");
                GetBattleViewPrefabProperty(serialized, "monsters", goblin.Id).objectReferenceValue = orcPrefab;
                serialized.ApplyModifiedPropertiesWithoutUndo();

                stored.SetImportedData(catalog.Characters.ToArray(), catalog.CharacterLevels.ToArray(),
                    catalog.Monsters.ToArray(), catalog.MonsterLevels.ToArray());
                EditorUtility.SetDirty(stored);
                AssetDatabase.SaveAssetIfDirty(stored);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

                Assert.That(AssetDatabase.AssetPathToGUID(path), Is.EqualTo(guid));
                var imported = AssetDatabase.LoadAssetAtPath<CombatantCatalog>(path);
                Assert.That(imported.CharacterLevels.Count, Is.EqualTo(catalog.CharacterLevels.Count));
                Assert.That(imported.MonsterLevels.Count, Is.EqualTo(catalog.MonsterLevels.Count));
                var importedGoblin = imported.Monsters.Single(entry => entry.Id == goblin.Id);
                Assert.That(importedGoblin.BattleViewPrefab, Is.SameAs(orcPrefab));
                Assert.That(importedGoblin.AppearanceData, Is.SameAs(goblin.AppearanceData));
                Assert.That(importedGoblin.BattleKey, Is.EqualTo("Goblin_1"));
            }
            finally
            {
                AssetDatabase.DeleteAsset(path);
            }
        }

        private void SetMonsterPrefab(string id, GameObject prefab)
        {
            var serialized = new SerializedObject(battleCatalog);
            GetBattleViewPrefabProperty(serialized, "monsters", id).objectReferenceValue = prefab;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static SerializedProperty GetBattleViewPrefabProperty(SerializedObject catalogData, string list, string id)
        {
            var entries = catalogData.FindProperty(list);
            for (var i = 0; i < entries.arraySize; i++)
            {
                var entry = entries.GetArrayElementAtIndex(i);
                if (entry.FindPropertyRelative("id").stringValue == id)
                    return entry.FindPropertyRelative("battleViewPrefab");
            }

            throw new AssertionException($"Missing {list} entry '{id}'.");
        }

        private static void AssertCatalogLink(CombatantDefinition definition, string prefabName)
        {
            Assert.That(AssetDatabase.GetAssetPath(definition.BattleViewPrefab), Is.EqualTo($"Assets/Prefabs/{prefabName}.prefab"));
            Assert.That(definition.AppearanceData, Is.SameAs(definition.BattleViewPrefab.GetComponent<PixemSaveCharacter>().CharacterData));
        }

        private const string Header = "character,,,,character_status_by_level,,,,\ncharacter_id,name,,,character_id,level,max_hp,max_stamina,stamina_recovery_per_sec\nstring,string,,,string,int,int,int,float\n";
        [Test] public void ParserSupportsQuotedNamesAndInvariantFractions()
        {
            var table = CombatantCsvReader.Parse(Header + "hero,\"A, \"\"hero\"\"\",,,hero,1,50,100,0.5\n", false);
            Assert.That(table.Definitions[0].DisplayName, Is.EqualTo("A, \"hero\""));
            Assert.That(table.Levels[0].StaminaRegenPerSec, Is.EqualTo(0.5f));
        }
        [TestCase("hero,Hero,,,missing,1,50,100,1")]
        [TestCase("hero,Hero,,,hero,0,50,100,1")]
        [TestCase("hero,Hero,,,hero,1,0,100,1")]
        [TestCase("hero,Hero,,,hero,1,50,100,NaN")]
        [TestCase("hero,Hero,,,hero,1,50,100,-1")]
        [TestCase("hero,Hero,,,hero,1,50,100,1\nhero,Other,,,hero,2,60,100,1")]
        [TestCase("hero,Hero,,,hero,1,50,100,1\n,,,,hero,1,60,100,1")]
        [TestCase("hero,\"Broken,,,hero,1,50,100,1")]
        public void InvalidCsvIsRejected(string rows)
        { Assert.Throws<FormatException>(() => CombatantCsvReader.Parse(Header + rows, false)); }
    }
}
