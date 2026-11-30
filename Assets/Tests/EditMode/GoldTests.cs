using System;
using System.IO;
using NUnit.Framework;
using ThrowingWorld.Core;
using ThrowingWorld.Editor;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ThrowingWorld.Tests
{
    public sealed class GoldTests
    {
        private const string Header = "gold_config,,,gold_value,,,\n" +
            "max_gold,gold_value_id,,gold_value_id,value_1f,value_2f,value_3f\nint,string,,string,float,float,float\n";
        private const string ValidRow = "90,fixture,,fixture,-1.25,0,3";
        private const string CharacterCsv = "character,,,,,,,character_status_by_level,,,,,,status_config,,\n" +
            "character_id,name,initial_level_max_hp,initial_level_max_st,initial_level_recovery_st,initial_gold,," +
            "character_id,level,max_hp,max_stamina,stamina_recovery_per_sec,,max_level_max_hp,max_level_max_st,max_level_recovery_st\n" +
            "string,string,int,int,int,int,,string,int,int,int,float,,int,int,int\n" +
            "hero,Hero,1,1,1,37,,hero,1,50,50,1,,1,1,1\n";

        [TestCase(-10)]
        [TestCase(10)]
        public void GoldDropRollIncludesBothVarianceEndpoints(int amount)
        {
            var rule = new GoldRule { amount = amount, variance = 4 };
            Assert.That(rule.RollAmount((min, _) => min), Is.EqualTo(amount - 4));
            Assert.That(rule.RollAmount((_, max) => max - 1), Is.EqualTo(amount + 4));
        }

        [TestCase(8, 4, 20, 12, 4)]
        [TestCase(8, -3, 20, 5, -3)]
        [TestCase(9998, 10, 9999, 9999, 1)]
        [TestCase(9999, 10, 9999, 9999, 0)]
        [TestCase(5, -10, 20, 0, -5)]
        [TestCase(0, -10, 20, 0, 0)]
        [TestCase(5, 0, 20, 5, 0)]
        [TestCase(int.MaxValue - 1, int.MaxValue, int.MaxValue, int.MaxValue, 1)]
        [TestCase(int.MaxValue, int.MinValue, int.MaxValue, 0, -int.MaxValue)]
        public void CalculatesClampedBalanceAndActualDelta(int balance, int requested, int max, int after, int actual)
        {
            var result = GoldRules.Calculate(balance, requested, max);
            Assert.That((result.Before, result.RequestedDelta, result.After, result.ActualDelta),
                Is.EqualTo((balance, requested, after, actual)));
        }

        [TestCase(-1, 20)]
        [TestCase(21, 20)]
        [TestCase(0, -1)]
        public void InvalidInputIsDistinctFromAnAppliedZeroDelta(int balance, int max) =>
            Assert.Throws<ArgumentOutOfRangeException>(() => GoldRules.Calculate(balance, 0, max));

        [TestCase("", "gold_config")]
        [TestCase("90,fixture", "gold_value")]
        [TestCase("90,,,fixture,1,2,3", "missing gold_value_id")]
        [TestCase("90,other,,fixture,1,2,3", "unknown gold_value_id")]
        [TestCase("-1,fixture,,fixture,1,2,3", "max_gold")]
        [TestCase("10.5,fixture,,fixture,1,2,3", "max_gold")]
        [TestCase("90,fixture,,fixture,1,NaN,3", "value_2f")]
        [TestCase("90,fixture,,fixture,1,2,Infinity", "value_3f")]
        [TestCase("90,fixture,,fixture,1,2", "value_3f")]
        [TestCase("90,fixture,,fixture,1,2,3\n,,,fixture,2,3,4", "duplicate gold_value_id")]
        [TestCase("90,fixture,,fixture,1,2,3\n91,fixture", "exactly one record")]
        public void InvalidGoldRecordsAreRejected(string row, string diagnostic) =>
            Assert.That(Assert.Throws<FormatException>(() => GoldCsvReader.Parse(Header + row)).Message,
                Does.Contain(diagnostic));

        [TestCase("gold_value,,,", ",,,", "missing table")]
        [TestCase("value_1f", "", "value_1f")]
        [TestCase("string,float,float,float", "string,int,float,float", "value_1f")]
        public void RejectsMissingTableColumnOrType(string original, string replacement, string diagnostic) =>
            Assert.That(Assert.Throws<FormatException>(() => GoldCsvReader.Parse(Header.Replace(original, replacement) + ValidRow)).Message,
                Does.Contain(diagnostic));

        [TestCase("")]
        [TestCase("-1")]
        [TestCase("91")]
        [TestCase("2.5")]
        public void RejectsInvalidInitialGold(string field) =>
            Assert.That(Assert.Throws<FormatException>(() =>
                CombatantCsvReader.Parse(CharacterCsv.Replace(",37,,", $",{field},,"), false, 90)).Message,
                Does.Contain("initial_gold"));

        [Test]
        public void CharacterInitialGoldColumnIsRequired() =>
            Assert.That(Assert.Throws<FormatException>(() =>
                CombatantCsvReader.Parse(CharacterCsv.Replace(",initial_gold,", ",,"), false, 90)).Message,
                Does.Contain("initial_gold"));

        [Test]
        public void ReimportUpdatesGoldCatalogInPlaceAndInvalidInputKeepsTheAsset()
        {
            string goldPath = Path.GetTempFileName();
            string characterPath = Path.GetTempFileName();
            string assetPath = AssetDatabase.GenerateUniqueAssetPath("Assets/GoldCatalogImportTest.asset");
            try
            {
                File.WriteAllText(characterPath, CharacterCsv);
                File.WriteAllText(goldPath, Header + ValidRow + "\n,,,other,4,5,6");
                GoldDataImporter.ImportFiles(goldPath, characterPath, assetPath);
                string guid = AssetDatabase.AssetPathToGUID(assetPath);
                var catalog = AssetDatabase.LoadAssetAtPath<GoldCatalog>(assetPath);
                Assert.That(catalog.MaxGold, Is.EqualTo(90));
                Assert.That((catalog.GetFloorValue(1), catalog.GetFloorValue(2), catalog.GetFloorValue(3)),
                    Is.EqualTo((-1.25f, 0f, 3f)));
                Assert.That(catalog.GetValue("other").GetValue(1), Is.EqualTo(4));
                Assert.Throws<ArgumentOutOfRangeException>(() => catalog.GetFloorValue(0));
                Assert.Throws<ArgumentOutOfRangeException>(() => catalog.GetFloorValue(4));

                File.WriteAllText(goldPath, Header + "75,fixture,,fixture,1,2,3");
                GoldDataImporter.ImportFiles(goldPath, characterPath, assetPath);
                Assert.That(AssetDatabase.AssetPathToGUID(assetPath), Is.EqualTo(guid));
                Assert.That(catalog.MaxGold, Is.EqualTo(75));
                Assert.That(catalog.GetFloorValue(1), Is.EqualTo(1));
                var original = File.ReadAllBytes(assetPath);

                File.WriteAllText(goldPath, Header + "36,fixture,,fixture,1,2,3");
                Assert.That(Assert.Throws<FormatException>(() => GoldDataImporter.ImportFiles(goldPath, characterPath, assetPath))
                    .Message, Does.Contain("initial_gold"));
                Assert.That(catalog.MaxGold, Is.EqualTo(75));
                Assert.That(File.ReadAllBytes(assetPath), Is.EqualTo(original));
            }
            finally
            {
                File.Delete(characterPath);
                File.Delete(goldPath);
                AssetDatabase.DeleteAsset(assetPath);
            }
        }

        [Test]
        public void RuntimeCatalogsMatchApprovedCsv()
        {
            var source = GoldCsvReader.ReadFile(GoldDataImporter.CsvPath);
            var gold = GoldCatalog.Load();
            Assert.That(gold, Is.Not.Null);
            Assert.That(gold.MaxGold, Is.EqualTo(source.MaxGold));
            foreach (var value in source.Values)
                for (int floor = 1; floor <= 3; floor++)
                    Assert.That(gold.GetValue(value.Id).GetValue(floor), Is.EqualTo(value.GetValue(floor)));

            var combatants = AssetDatabase.LoadAssetAtPath<CombatantCatalog>(CombatantDataImporter.AssetPath);
            var characters = CombatantCsvReader.ReadFile(CombatantDataImporter.CharacterCsvPath, false, source.MaxGold);
            foreach (var character in characters.Definitions)
                Assert.That(combatants.GetInitialCharacterGold(character.Id), Is.EqualTo(character.InitialGold.Value));
        }

        [TestCase(15)]
        [TestCase(20)]
        public void TakenGoldSurvivesReloadAndCompleteWithoutPayingAgain(int initialGold)
        {
            const int maxGold = 20;
            var gold = ScriptableObject.CreateInstance<GoldCatalog>();
            gold.SetImportedData(maxGold, "fixture", new[] { new GoldValue("fixture", 1, 1, 1) });
            var rewards = ScriptableObject.CreateInstance<RewardCatalog>();
            rewards.gold = new[]
            {
                new GoldRule { id = "small", floor = 1, sequenceType = "battle_normal", amount = 2 },
                new GoldRule { id = "spent", floor = 1, sequenceType = "event", amount = -7 }
            };
            rewards.weapons = Array.Empty<WeaponRule>();
            rewards.entries = Array.Empty<WeaponCandidate>();
            var id = Guid.NewGuid();
            string savePath = Path.Combine(Application.persistentDataPath, "rewards-" + id.ToString("N") + ".json");
            try
            {
                var session = new RewardSession(id, rewards, gold, () => new RewardRun { gold = initialGold, capacity = 1 });
                session.Begin("earn-node", 1, 1, 42);
                session.TakeGold();
                int expected = Math.Min(initialGold + 2, maxGold);
                Assert.That(session.Snapshot.pending.gold, Is.EqualTo(2));
                Assert.That(session.Snapshot.gold, Is.EqualTo(expected));

                session = new RewardSession(id, rewards, gold, () => throw new AssertionException("Expected a saved session."));
                Assert.That(session.Snapshot.pending.goldTaken, Is.True);
                session.TakeGold();
                session.Claim();
                Assert.That(session.Snapshot.gold, Is.EqualTo(expected));
                Assert.That(session.CanChooseEvent(1, "spent", 6), Is.False);
                Assert.That(session.CanChooseEvent(1, "spent", 7), Is.True);
                session.Begin("spend-node", 1, 2, 42, "spent");
                session.SkipRemaining();
                Assert.That(session.Snapshot.gold, Is.EqualTo(expected - 7));
                Assert.Throws<InvalidOperationException>(() => session.Begin("earn-node", 1, 1, 42));
            }
            finally
            {
                File.Delete(savePath);
                File.Delete(savePath + ".tmp");
                Object.DestroyImmediate(rewards);
                Object.DestroyImmediate(gold);
            }
        }
    }
}
