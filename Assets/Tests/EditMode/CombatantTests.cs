using System;
using System.Collections.Generic;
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
        private GameObject root;
        [SetUp] public void SetUp()
        {
            var characters = CombatantCsvReader.ReadFile("Assets/Data/캐릭터.csv", false);
            var monsters = CombatantCsvReader.ReadFile("Assets/Data/몬스터.csv", true);
            catalog = ScriptableObject.CreateInstance<CombatantCatalog>();
            catalog.SetImportedData(characters.Definitions.ToArray(), characters.Levels.ToArray(), monsters.Definitions.ToArray(), monsters.Levels.ToArray());
            root = new GameObject("TestSession");
        }
        [TearDown] public void TearDown()
        { UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(catalog); }

        [Test] public void CsvReadsBothTablesAndKoreanNames()
        {
            Assert.That(catalog.Characters.Count, Is.EqualTo(2));
            Assert.That(catalog.Characters[0].DisplayName, Is.EqualTo("주인공"));
            Assert.That(catalog.Monsters[0].DisplayName, Is.EqualTo("평원 고블린"));
            Assert.That(catalog.LoadCharacter("pc_hero", 5, 12).MaxHp, Is.EqualTo(150));
            Assert.That(catalog.LoadMonster("mon_orc_001", 3).MaxHp, Is.EqualTo(120));
            Assert.That(catalog.LoadMonster("mon_gob_001", 1).PatternId, Is.Empty);
        }
        [TestCase(0)] [TestCase(23)] [TestCase(50)]
        public void CharacterPreservesCurrentHpAndFillsStamina(float hp)
        {
            var state = catalog.LoadCharacter("pc_hero", 1, hp).CreateCombatant();
            Assert.That(state.CurrentHp, Is.EqualTo(hp));
            Assert.That(state.CurrentStamina, Is.EqualTo(100));
            Assert.That(state.StaminaRegenPerSec, Is.EqualTo(50));
        }
        [Test] public void MonsterStartsFullAndInstancesAreIndependent()
        {
            var data = catalog.LoadMonster("mon_orc_001", 2);
            var first = data.CreateCombatant();
            Assert.That(first.CurrentHp, Is.EqualTo(100));
            Assert.That(first.CurrentStamina, Is.EqualTo(60));
            Assert.That(data.CreateCombatant(), Is.Not.SameAs(first));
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
            var initializer = root.AddComponent<BattleSessionInitializer>();
            initializer.SetCatalog(catalog);
            initializer.Initialize("pc_hero", 1, 23, "mon_gob_001", 1);
            Assert.That(root.transform.childCount, Is.EqualTo(2));
            Assert.That(initializer.Character.State.CurrentHp, Is.EqualTo(23));
            Assert.Throws<InvalidOperationException>(() => initializer.Initialize("pc_hero", 1, 23, "mon_gob_001", 1));
            initializer.DisposePartial();
            Assert.That(root.transform.childCount, Is.Zero);
            initializer.Initialize("pc_hero", 2, 60, "mon_orc_001", 3);
            Assert.That(initializer.Monster.State.MaxHp, Is.EqualTo(120));
        }
        [Test] public void InvalidMonsterLeavesNoPartialCharacter()
        {
            var initializer = root.AddComponent<BattleSessionInitializer>();
            initializer.SetCatalog(catalog);
            Assert.Throws<KeyNotFoundException>(() => initializer.Initialize("pc_hero", 1, 23, "missing", 1));
            Assert.That(root.transform.childCount, Is.Zero);
            Assert.That(initializer.Character, Is.Null);
        }

        [Test] public void ReimportPreservesAssetIdentityAndData()
        {
            CombatantDataImporter.Import();
            var guid = AssetDatabase.AssetPathToGUID(CombatantDataImporter.AssetPath);
            var original = AssetDatabase.LoadAssetAtPath<CombatantCatalog>(CombatantDataImporter.AssetPath);
            CombatantDataImporter.Import();
            Assert.That(AssetDatabase.AssetPathToGUID(CombatantDataImporter.AssetPath), Is.EqualTo(guid));
            Assert.That(AssetDatabase.LoadAssetAtPath<CombatantCatalog>(CombatantDataImporter.AssetPath), Is.SameAs(original));
            Assert.That(original.CharacterLevels.Count, Is.EqualTo(5));
            Assert.That(original.MonsterLevels.Count, Is.EqualTo(6));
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
