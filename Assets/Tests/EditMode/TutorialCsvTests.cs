using System;
using System.IO;
using NUnit.Framework;
using ThrowingWorld.Core;
using ThrowingWorld.Editor;
using ThrowingWorld.Unity;
using UnityEditor;

namespace ThrowingWorld.Tests
{
    public sealed class TutorialCsvTests
    {
        private const string TempFolder = "Assets/Tests/TutorialTemp";

        private const string Header =
            "tutorial_battle,,,,,,,,,,,,,,tutorial_step,,,,,,,,,,\n" +
            "character_id,monster_id,monster_level,character_max_hp,character_max_stamina," +
            "character_stamina_recovery_per_sec,monster_max_hp,slot_1_skill_id,slot_1_cooldown_sec," +
            "slot_2_skill_id,slot_count,monster_skill_id,reward_skill_id,,step_id,step_order,speaker,portrait_id," +
            "text,time_mode,target_id,completion,entry_action,entry_arg,entry_delay_sec\n" +
            "string,string,int,int,int,float,int,string,float,string,int,string,string,,string,int,string,string," +
            "string,string,string,string,string,string,float\n";

        private const string ValidBattle = "pc_hero,mon_gob_default,1,50,10,5,20,SK_A,4,SK_B,3,SK_C,SK_D";
        private const string FirstStep = "a,1,,,t,pause,player_stamina,tap,,,0";
        private const string LastStep = "b,2,,,t,keep,reward_claim,reward_claimed,,,0";

        // Records are '|'-separated; the i-th battle record shares a line with the i-th step record.
        private static string Csv(string battles, string steps)
        {
            var battleRows = battles.Length == 0 ? new string[0] : battles.Split('|');
            var stepRows = steps.Length == 0 ? new string[0] : steps.Split('|');
            var text = Header;
            for (var i = 0; i < Math.Max(battleRows.Length, stepRows.Length); i++)
            {
                var battle = i < battleRows.Length ? battleRows[i] : ",,,,,,,,,,,,";
                var step = i < stepRows.Length ? stepRows[i] : "";
                text += battle + ",," + step + "\n";
            }
            return text;
        }

        private static string BattleWith(int index, string value)
        {
            var fields = ValidBattle.Split(',');
            fields[index] = value;
            return string.Join(",", fields);
        }

        private static string ValidCsv() => Csv(ValidBattle, FirstStep + "|" + LastStep);

        [Test]
        public void RepositoryCsvParsesTenStepsInAscendingOrderAndConfigValues()
        {
            var data = TutorialCsvReader.ReadFile("Assets/Data/Tutorial.csv");
            Assert.That(data.Steps.Length, Is.EqualTo(10));
            Assert.That(data.Steps[0].StepId, Is.EqualTo("explain_stamina"));
            Assert.That(data.Steps[9].StepId, Is.EqualTo("claim"));
            Assert.That(data.Steps[9].Completion, Is.EqualTo("reward_claimed"));
            for (var i = 0; i < data.Steps.Length; i++)
            {
                var step = data.Steps[i];
                Assert.That(step.StepOrder, Is.EqualTo(i + 1));
                Assert.DoesNotThrow(() => TutorialStepParser.ParseTime(step.TimeMode));
                Assert.DoesNotThrow(() => TutorialStepParser.ParseCompletion(step.Completion));
                Assert.DoesNotThrow(() => TutorialStepParser.ParseAction(step.EntryAction));
            }
            Assert.That(data.Steps[2].EntryAction, Is.EqualTo("fire_enemy"));
            Assert.That(data.Steps[2].EntryDelaySec, Is.EqualTo(0.3f));
            Assert.That(data.Steps[6].EntryAction, Is.EqualTo("show_reward"));
            Assert.That(data.Steps[6].EntryDelaySec, Is.EqualTo(1.5f));
            Assert.That(data.Steps[7].Completion, Is.EqualTo("equip_slot_chosen:3"));

            Assert.That(data.Battle.CharacterId, Is.EqualTo("pc_hero"));
            Assert.That(data.Battle.MonsterId, Is.EqualTo("mon_gob_default"));
            Assert.That(data.Battle.MonsterMaxHp, Is.EqualTo(20));
            Assert.That(data.Battle.Slot1CooldownSec, Is.EqualTo(4f));
            Assert.That(data.Battle.CharacterMaxStamina, Is.EqualTo(20));
            Assert.That(data.Battle.CharacterStaminaRecoveryPerSec, Is.EqualTo(4f));
            Assert.That(data.Battle.RewardSkillId, Is.EqualTo("SK_OLDCLUB"));
            Assert.That(data.Battle.SlotCount, Is.EqualTo(3));
        }

        [Test]
        public void ReaderTrimsCellsBeforeParsing()
        {
            var data = TutorialCsvReader.Parse(Csv(" " + ValidBattle,
                "a,1,,,t, pause , player_stamina , tap , ,,0 |" + LastStep));
            Assert.That(data.Steps[0].TimeMode, Is.EqualTo("pause"));
            Assert.That(data.Steps[0].TargetId, Is.EqualTo("player_stamina"));
            Assert.That(data.Steps[0].Completion, Is.EqualTo("tap"));
            Assert.That(data.Battle.CharacterId, Is.EqualTo("pc_hero"));
        }

        [Test]
        public void ValidMinimalCsvParses()
        {
            var data = TutorialCsvReader.Parse(ValidCsv());
            Assert.That(data.Steps.Length, Is.EqualTo(2));
        }

        [Test]
        public void MissingStepTableIsRejected() =>
            Assert.That(Assert.Throws<FormatException>(() =>
                TutorialCsvReader.Parse(ValidCsv().Replace("tutorial_step", ""))).Message, Does.Contain("tutorial_step"));

        [Test]
        public void MissingBattleTableIsRejected() =>
            Assert.That(Assert.Throws<FormatException>(() =>
                TutorialCsvReader.Parse(ValidCsv().Replace("tutorial_battle", ""))).Message, Does.Contain("tutorial_battle"));

        [Test]
        public void ZeroBattleRecordsAreRejected() =>
            Assert.That(Assert.Throws<FormatException>(() =>
                TutorialCsvReader.Parse(Csv("", FirstStep + "|" + LastStep))).Message,
                Does.Contain("tutorial_battle").And.Contain("missing"));

        [Test]
        public void TwoBattleRecordsAreRejected() =>
            Assert.That(Assert.Throws<FormatException>(() =>
                TutorialCsvReader.Parse(Csv(ValidBattle + "|" + ValidBattle, FirstStep + "|" + LastStep))).Message,
                Does.Contain("exactly one record"));

        [TestCase(0, "", "character_id")]
        [TestCase(1, "", "monster_id")]
        [TestCase(2, "0", "monster_level")]
        [TestCase(3, "0", "character_max_hp")]
        [TestCase(3, "-5", "character_max_hp")]
        [TestCase(4, "0", "character_max_stamina")]
        [TestCase(5, "0", "character_stamina_recovery_per_sec")]
        [TestCase(5, "-1", "character_stamina_recovery_per_sec")]
        [TestCase(6, "0", "monster_max_hp")]
        [TestCase(7, "", "slot_1_skill_id")]
        [TestCase(8, "-1", "slot_1_cooldown_sec")]
        [TestCase(8, "NaN", "slot_1_cooldown_sec")]
        [TestCase(9, "", "slot_2_skill_id")]
        [TestCase(10, "1", "slot_count")]
        [TestCase(11, "", "monster_skill_id")]
        [TestCase(12, "", "reward_skill_id")]
        public void InvalidBattleValuesAreRejected(int column, string value, string diagnostic) =>
            Assert.That(Assert.Throws<FormatException>(() =>
                TutorialCsvReader.Parse(Csv(BattleWith(column, value), FirstStep + "|" + LastStep))).Message,
                Does.Contain(diagnostic));

        [TestCase("a,1,,,t,pause,,tap,,,0|a,2,,,t,keep,,reward_claimed,,,0", "duplicate step_id")]
        [TestCase("a,1,,,t,pause,,tap,,,0|b,1,,,t,keep,,reward_claimed,,,0", "step_order")]
        [TestCase("a,2,,,t,pause,,tap,,,0|b,1,,,t,keep,,reward_claimed,,,0", "step_order")]
        [TestCase("a,x,,,t,pause,,tap,,,0|b,2,,,t,keep,,reward_claimed,,,0", "step_order")]
        [TestCase("a,1,,,t,fast,,tap,,,0|b,2,,,t,keep,,reward_claimed,,,0", "time mode")]
        [TestCase("a,1,,,t,,,tap,,,0|b,2,,,t,keep,,reward_claimed,,,0", "time mode")]
        [TestCase("a,1,,,t,pause,,jump,,,0|b,2,,,t,keep,,reward_claimed,,,0", "completion")]
        [TestCase("a,1,,,t,pause,,tap:1,,,0|b,2,,,t,keep,,reward_claimed,,,0", "no argument")]
        [TestCase("a,1,,,t,pause,,,,,0|b,2,,,t,keep,,reward_claimed,,,0", "Completion")]
        [TestCase("a,1,,,t,pause,player_hp,tap,,,0|b,2,,,t,keep,,reward_claimed,,,0", "unknown target_id")]
        [TestCase("a,1,,,t,pause,skill_slot_4,tap,,,0|b,2,,,t,keep,,reward_claimed,,,0", "unknown target_id")]
        [TestCase("a,1,,,t,pause,,tap,explode,,0|b,2,,,t,keep,,reward_claimed,,,0", "entry action")]
        [TestCase("a,1,,,t,pause,,tap,,,-1|b,2,,,t,keep,,reward_claimed,,,0", "entry_delay_sec")]
        [TestCase("a,1,,,t,pause,,tap,,,NaN|b,2,,,t,keep,,reward_claimed,,,0", "entry_delay_sec")]
        [TestCase("a,1,,,t,pause,,tap,,,0", "reward_claimed")]
        [TestCase("a,1,,,t,pause,,tap,,,0|b,2,,,t,keep,,reward_claimed+tap,,,0", "reward_claimed")]
        public void InvalidStepsAreRejectedWithDiagnostics(string steps, string diagnostic) =>
            Assert.That(Assert.Throws<FormatException>(() => TutorialCsvReader.Parse(Csv(ValidBattle, steps))).Message,
                Does.Contain(diagnostic));

        [Test]
        public void MissingStepRecordsAreRejected() =>
            Assert.That(Assert.Throws<FormatException>(() => TutorialCsvReader.Parse(Csv(ValidBattle, ""))).Message,
                Does.Contain("tutorial_step").And.Contain("missing"));

        [Test]
        public void ImportCreatesTheAssetOnceAndReimportKeepsItsGuid()
        {
            var csvPath = Path.GetTempFileName();
            var assetPath = TempFolder + "/Import.asset";
            try
            {
                EnsureTempFolder();
                File.WriteAllText(csvPath, ValidCsv());
                TutorialDataImporter.ImportFiles(csvPath, assetPath);
                var guid = AssetDatabase.AssetPathToGUID(assetPath);
                Assert.That(guid, Is.Not.Empty);
                var asset = AssetDatabase.LoadAssetAtPath<TutorialData>(assetPath);
                Assert.That(asset.CreateSteps().Count, Is.EqualTo(2));
                Assert.That(asset.CreateSteps()[1].Completion[0].Kind, Is.EqualTo(TutorialSignalKind.RewardClaimed));
                Assert.That(asset.Battle.MonsterMaxHp, Is.EqualTo(20));

                File.WriteAllText(csvPath, Csv(BattleWith(6, "35"),
                    FirstStep + "|b,2,,,t,keep,,tap,,,0|c,3,,,t,keep,reward_claim,reward_claimed,,,0"));
                TutorialDataImporter.ImportFiles(csvPath, assetPath);
                Assert.That(AssetDatabase.AssetPathToGUID(assetPath), Is.EqualTo(guid));
                Assert.That(AssetDatabase.LoadAssetAtPath<TutorialData>(assetPath), Is.SameAs(asset));
                Assert.That(asset.CreateSteps().Count, Is.EqualTo(3));
                Assert.That(asset.Battle.MonsterMaxHp, Is.EqualTo(35));
            }
            finally
            {
                File.Delete(csvPath);
                AssetDatabase.DeleteAsset(TempFolder);
            }
        }

        [Test]
        public void FailedImportLeavesTheExistingAssetUntouched()
        {
            var csvPath = Path.GetTempFileName();
            var assetPath = TempFolder + "/Failed.asset";
            try
            {
                EnsureTempFolder();
                File.WriteAllText(csvPath, ValidCsv());
                TutorialDataImporter.ImportFiles(csvPath, assetPath);
                var asset = AssetDatabase.LoadAssetAtPath<TutorialData>(assetPath);
                var original = File.ReadAllBytes(assetPath);

                File.WriteAllText(csvPath, Csv(BattleWith(6, "35"), FirstStep + "|b,1,,,t,keep,,reward_claimed,,,0"));
                Assert.Throws<FormatException>(() => TutorialDataImporter.ImportFiles(csvPath, assetPath));
                Assert.That(asset.Battle.MonsterMaxHp, Is.EqualTo(20));
                Assert.That(asset.CreateSteps().Count, Is.EqualTo(2));
                Assert.That(File.ReadAllBytes(assetPath), Is.EqualTo(original));
            }
            finally
            {
                File.Delete(csvPath);
                AssetDatabase.DeleteAsset(TempFolder);
            }
        }

        private static void EnsureTempFolder()
        {
            if (!AssetDatabase.IsValidFolder(TempFolder)) AssetDatabase.CreateFolder("Assets/Tests", "TutorialTemp");
        }
    }
}
