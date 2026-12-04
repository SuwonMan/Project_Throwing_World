using System;
using System.Globalization;
using System.IO;
using System.Text;
using NUnit.Framework;
using ThrowingWorld.Editor;
using ThrowingWorld.Unity;
using UnityEditor;

namespace ThrowingWorld.Tests
{
    public sealed class SkillCatalogImportTests
    {
        private const string MasterHeader = "skill_id,skillI_name,projectile_id\nID,이름,투사체\nstring,string,string\n";
        private const string StatusHeader =
            "skill_id,skill_atk,skill_durability,skill_lane,skill_cooldown,skill_cost,skill_rarity\nID,공격력,내구도,라인,쿨타임,비용,등급\nstring,int,int,int,float,float,int\n";
        private const string MasterRow = "SK_A,당근,PR_CARROT\n";
        private const string StatusRow = "SK_A,10,10,3,1.5,10,1\n";

        private string directory;
        private string masterPath;
        private string statusPath;
        private string assetPath;

        [SetUp]
        public void SetUp()
        {
            directory = Path.Combine(Path.GetTempPath(), $"ThrowingWorldSkills-{Guid.NewGuid():N}");
            Directory.CreateDirectory(directory);
            masterPath = Path.Combine(directory, "Skill_Master.csv");
            statusPath = Path.Combine(directory, "Skill_Status.csv");
            assetPath = AssetDatabase.GenerateUniqueAssetPath("Assets/SkillCatalogImportTest.asset");
        }

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(assetPath);
            File.Delete(masterPath);
            File.Delete(statusPath);
            Directory.Delete(directory);
        }

        [Test]
        public void ImportJoinsByIdAndHeaderAndReadsQuotedUtf8WithInvariantNumbers()
        {
            var master = "projectile_id,skillI_name,skill_id\r\n투사체,이름,ID\r\nstring,string,string\r\n" +
                         "PR_RADISH,\"성스러운, \"\"순무\"\"\r\n이름\",SK_A\r\nPR_CARROT,당근,SK_B\r\n";
            var status = "skill_cost,skill_lane,skill_atk,skill_id,skill_cooldown,skill_durability,skill_rarity\n" +
                         "비용,라인,공격력,ID,쿨타임,내구도,등급\nfloat,int,int,string,float,int,int\n" +
                         "0,3,0,SK_B,0,1,1\n8.25,1,22,SK_A,1.5,20,3\n";
            WriteCsv(masterPath, master);
            WriteCsv(statusPath, status);

            var culture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
                ImportFiles();
            }
            finally
            {
                CultureInfo.CurrentCulture = culture;
            }

            var catalog = AssetDatabase.LoadAssetAtPath<SkillCatalog>(assetPath);
            Assert.That(catalog.Skills.Count, Is.EqualTo(2));
            Assert.That(catalog.Skills[0].Id, Is.EqualTo("SK_A"));
            var skill = FindSkill(catalog, "SK_A");
            Assert.That(skill.DisplayName, Is.EqualTo("성스러운, \"순무\"\r\n이름"));
            Assert.That(skill.AttackPower, Is.EqualTo(22));
            Assert.That(skill.InitialDurability, Is.EqualTo(20));
            Assert.That(skill.LaneId, Is.EqualTo(1));
            Assert.That(skill.MaxCooldownSec, Is.EqualTo(1.5f));
            Assert.That(skill.StaminaCost, Is.EqualTo(8.25f));
            Assert.That(FindSkill(catalog, "SK_B").AttackPower, Is.Zero);
            Assert.That(skill.Rarity, Is.EqualTo(3));
            Assert.That(FindSkill(catalog, "SK_B").Rarity, Is.EqualTo(1));
            Assert.That(catalog.TryGetSkill("sk_a", out var missing), Is.False);
            Assert.That(missing, Is.Null);
            Assert.That(catalog.TryGetSkill(null, out _), Is.False);
        }

        [Test]
        public void ReimportUpdatesDataAndKeepsAssetIdentity()
        {
            ImportValidFiles();
            var original = AssetDatabase.LoadAssetAtPath<SkillCatalog>(assetPath);
            var guid = AssetDatabase.AssetPathToGUID(assetPath);
            WriteCsv(masterPath, MasterHeader + "SK_A,무,PR_CARROT\n");
            WriteCsv(statusPath, StatusHeader + "SK_A,5,20,2,0.5,8,1\n");
            ImportFiles();

            Assert.That(AssetDatabase.LoadAssetAtPath<SkillCatalog>(assetPath), Is.SameAs(original));
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            Assert.That(AssetDatabase.AssetPathToGUID(assetPath), Is.EqualTo(guid));
            var updated = FindSkill(AssetDatabase.LoadAssetAtPath<SkillCatalog>(assetPath), "SK_A");
            Assert.That(updated.DisplayName, Is.EqualTo("무"));
            Assert.That(updated.AttackPower, Is.EqualTo(5));
        }

        [TestCase(true, ",이름,None\n", "line 4, column 'skill_id'")]
        [TestCase(true, "SK_A, ,None\n", "line 4, column 'skillI_name'")]
        [TestCase(true, MasterRow + MasterRow, "line 5, column 'skill_id': Duplicate ID 'SK_A'")]
        [TestCase(true, "SK_A,\"Broken,None\n", "line 4, column 2")]
        [TestCase(false, StatusRow + StatusRow, "line 5, column 'skill_id': Duplicate ID 'SK_A'")]
        [TestCase(false, "SK_B,10,10,3,1,10,1\n", "line 4, column 'skill_id': ID 'SK_B' is missing from Skill_Master.csv")]
        [TestCase(false, "", "missing skill_id 'SK_A'")]
        [TestCase(false, "SK_A,1.2,10,3,1,10,1\n", "line 4, column 'skill_atk'")]
        [TestCase(false, "SK_A,-1,10,3,1,10,1\n", "line 4, column 'skill_atk'")]
        [TestCase(false, "SK_A,10,0,3,1,10,1\n", "line 4, column 'skill_durability'")]
        [TestCase(false, "SK_A,10,10,4,1,10,1\n", "line 4, column 'skill_lane'")]
        [TestCase(false, "SK_A,10,10,3,NaN,10,1\n", "line 4, column 'skill_cooldown'")]
        [TestCase(false, "SK_A,10,10,3,Infinity,10,1\n", "line 4, column 'skill_cooldown'")]
        [TestCase(false, "SK_A,10,10,3,-1,10,1\n", "line 4, column 'skill_cooldown'")]
        [TestCase(false, "SK_A,10,10,3,1,1e50,1\n", "line 4, column 'skill_cost'")]
        [TestCase(false, "SK_A,10,10,3,1,-1,1\n", "line 4, column 'skill_cost'")]
        [TestCase(false, "SK_A,10,10,3,1,10,4\n", "line 4, column 'skill_rarity'")]
        [TestCase(false, "SK_A,10,10,3,1,10,0\n", "line 4, column 'skill_rarity'")]
        public void InvalidRecordPreservesSavedCatalog(bool master, string rows, string detail)
        {
            ImportValidFiles();
            var originalBytes = File.ReadAllBytes(assetPath);
            WriteCsv(master ? masterPath : statusPath, master ? MasterHeader + rows : StatusHeader + rows);

            var error = Assert.Throws<FormatException>(ImportFiles);
            Assert.That(error.Message, Does.Contain(master ? "Skill_Master.csv" : "Skill_Status.csv").And.Contain(detail));
            Assert.That(File.ReadAllBytes(assetPath), Is.EqualTo(originalBytes));
            Assert.That(FindSkill(AssetDatabase.LoadAssetAtPath<SkillCatalog>(assetPath), "SK_A").AttackPower, Is.EqualTo(10));
        }

        [Test]
        public void MissingExactNameHeaderIsRejected()
        {
            WriteCsv(masterPath, MasterHeader.Replace("skillI_name", "skill_name") + MasterRow);
            WriteCsv(statusPath, StatusHeader + StatusRow);

            var error = Assert.Throws<FormatException>(ImportFiles);
            Assert.That(error.Message, Does.Contain("Skill_Master.csv line 1, column 'skillI_name'"));
            Assert.That(File.Exists(assetPath), Is.False);
        }

        [Test]
        public void IdRemovedFromBothSourcesPreservesSavedCatalog()
        {
            ImportValidFiles();
            var originalBytes = File.ReadAllBytes(assetPath);
            var guid = AssetDatabase.AssetPathToGUID(assetPath);
            WriteCsv(masterPath, MasterHeader);
            WriteCsv(statusPath, StatusHeader);

            var error = Assert.Throws<InvalidOperationException>(ImportFiles);
            Assert.That(error.Message, Does.Contain("Skill_Master.csv").And.Contain("Skill_Status.csv").And.Contain("SK_A"));
            Assert.That(File.ReadAllBytes(assetPath), Is.EqualTo(originalBytes));
            Assert.That(AssetDatabase.AssetPathToGUID(assetPath), Is.EqualTo(guid));
            Assert.That(FindSkill(AssetDatabase.LoadAssetAtPath<SkillCatalog>(assetPath), "SK_A").AttackPower, Is.EqualTo(10));
        }

        private void ImportValidFiles()
        {
            WriteCsv(masterPath, MasterHeader + MasterRow);
            WriteCsv(statusPath, StatusHeader + StatusRow);
            ImportFiles();
        }

        private void ImportFiles() => SkillDataImporter.ImportFiles(masterPath, statusPath, assetPath);

        private static void WriteCsv(string path, string content) => File.WriteAllText(path, content, new UTF8Encoding(true));

        private static SkillDefinition FindSkill(SkillCatalog catalog, string id)
        {
            Assert.That(catalog.TryGetSkill(id, out var skill), Is.True, id);
            return skill;
        }
    }
}
