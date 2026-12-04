using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ThrowingWorld.Editor;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace ThrowingWorld.Tests
{
    public sealed class ProjectileImportTests
    {
        private const string DefinitionHeader = "projectile_id,projectile_rotation_speed,projectile_arrival_time\nID,Rotation,Arrival\nstring,float,float\n";
        private const string ResourceHeader = "projectile_Id,projectile_sprite_id,collision_effect_id,flight_sound_id,collision_sound_id,projectile_size\nID,Sprite,Effect,Flight,Collision,Size\nstring,string,string,string,string,float\n";
        private const string DefinitionRow = "PR_OTHER,2.25,0.75\n";
        private const string ResourceRow = "PR_OTHER,SPR_TEST,VFX_HIT,SFX_FLY,SFX_HIT,1.25\n";
        private const string MasterHeader = "skill_id,skillI_name,projectile_id\nID,Name,Projectile\nstring,string,string\n";
        private string folder;
        private string definitionPath;
        private string resourcePath;
        private string catalogPath;
        private string resourceCatalogPath;
        private string skillPath;
        private string masterPath;
        private string statusPath;
        private string spritePath;

        [SetUp]
        public void SetUp()
        {
            folder = "Assets/ProjectileImportTests-" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", Path.GetFileName(folder));
            definitionPath = folder + "/Projectile.csv";
            resourcePath = folder + "/Projectile_Resource.csv";
            catalogPath = folder + "/ProjectileCatalog.asset";
            resourceCatalogPath = folder + "/ProjectileResourceCatalog.asset";
            skillPath = folder + "/SkillCatalog.asset";
            masterPath = folder + "/Skill_Master.csv";
            statusPath = folder + "/Skill_Status.csv";
            spritePath = folder + "/SPR_TEST.png";
            Write(definitionPath, DefinitionHeader + DefinitionRow);
            Write(resourcePath, ResourceHeader + ResourceRow);
            Write(masterPath, MasterHeader + "SK_A,Example,PR_OTHER\n");
            Write(statusPath, "skill_id,skill_atk,skill_durability,skill_lane,skill_cooldown,skill_cost,skill_rarity\n" +
                "ID,Attack,Durability,Lane,Cooldown,Cost,Rarity\nstring,int,int,int,float,float,int\nSK_A,10,20,2,0.5,3,1\n");
            // Reuse the project's existing default PNG rather than generating a second default implementation.
            File.Copy(SkillResourceImporter.SpriteFolder + "/DefaultProjectileSprite.png", folder + "/DefaultProjectileSprite.png");
            var texture = new Texture2D(4, 4);
            try { File.WriteAllBytes(spritePath, texture.EncodeToPNG()); }
            finally { UnityEngine.Object.DestroyImmediate(texture); }
        }

        [TearDown]
        public void TearDown() => AssetDatabase.DeleteAsset(folder);

        [TestCase("SPR_OLDCLUB")]
        [TestCase("SRP_OLDCLUB")]
        public void OldClubProjectileUsesItsOwnArtwork(string sourceName)
        {
            string path = folder + "/" + sourceName + ".png";
            File.Move(spritePath, path);
            Write(resourcePath, ResourceHeader + ResourceRow.Replace("SPR_TEST", "SPR_OLDCLUB"));
            Import();
            var catalog = AssetDatabase.LoadAssetAtPath<ProjectileResourceCatalog>(resourceCatalogPath);
            var expected = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            Assert.That(expected, Is.Not.Null);
            Assert.That(catalog.GetProjectileSpriteOrDefault("PR_OTHER"), Is.SameAs(expected));
        }

        [Test]
        public void ProjectCatalogsMatchSourceCsvValuesAndExistingSkillResources()
        {
            var skills = AssetDatabase.LoadAssetAtPath<SkillCatalog>(SkillDataImporter.AssetPath);
            var projectiles = AssetDatabase.LoadAssetAtPath<ProjectileCatalog>(ProjectileDataImporter.AssetPath);
            var resources = AssetDatabase.LoadAssetAtPath<ProjectileResourceCatalog>(ProjectileDataImporter.ResourceAssetPath);
            var skillResources = AssetDatabase.LoadAssetAtPath<SkillResourceCatalog>(SkillResourceImporter.AssetPath);
            Assert.That(skills, Is.Not.Null);
            Assert.That(projectiles, Is.Not.Null);
            Assert.That(resources, Is.Not.Null);
            Assert.That(resources.DefaultProjectileSprite, Is.SameAs(skillResources.DefaultProjectileSprite));
            var definitionRows = Array.FindAll(File.ReadAllLines(ProjectileDataImporter.ProjectileCsvPath), row => !string.IsNullOrWhiteSpace(row));
            var resourceRows = Array.FindAll(File.ReadAllLines(ProjectileDataImporter.ResourceCsvPath), row => !string.IsNullOrWhiteSpace(row));
            Assert.That(projectiles.Projectiles.Count, Is.EqualTo(definitionRows.Length - 3));
            Assert.That(resources.Entries.Count, Is.EqualTo(resourceRows.Length - 3));
            for (var i = 3; i < definitionRows.Length; i++)
            {
                var values = definitionRows[i].Split(',');
                Assert.That(projectiles.TryGetProjectile(values[0], out var definition), Is.True);
                Assert.That(definition.ProjectileRotationSpeed, Is.EqualTo(float.Parse(values[1], CultureInfo.InvariantCulture)));
                Assert.That(definition.ProjectileArrivalTime, Is.EqualTo(float.Parse(values[2], CultureInfo.InvariantCulture)));
            }
            for (var i = 3; i < resourceRows.Length; i++)
            {
                var values = resourceRows[i].Split(',');
                Assert.That(resources.TryGetResource(values[0], out var entry), Is.True);
                Assert.That(entry.ProjectileSpriteId, Is.EqualTo(values[1]));
                Assert.That(entry.CollisionEffectId, Is.EqualTo(values[2]));
                Assert.That(entry.FlightSoundId, Is.EqualTo(values[3]));
                Assert.That(entry.CollisionSoundId, Is.EqualTo(values[4]));
                Assert.That(entry.ProjectileSize, Is.EqualTo(float.Parse(values[5], CultureInfo.InvariantCulture)));
                var expected = AssetDatabase.LoadAssetAtPath<Sprite>($"{SkillResourceImporter.SpriteFolder}/{values[1]}.png");
                if (expected != null)
                    Assert.That(entry.ProjectileSprite, Is.SameAs(expected));
                else
                {
                    Assert.That(entry.ProjectileSprite == null, Is.True);
                    Assert.That(resources.GetProjectileSpriteOrDefault(entry.ProjectileId), Is.SameAs(resources.DefaultProjectileSprite));
                }
            }
            foreach (var skill in skills.Skills)
            {
                Assert.That(projectiles.TryGetProjectile(skill.ProjectileId, out _), Is.True, skill.Id);
                Assert.That(resources.TryGetResource(skill.ProjectileId, out var entry), Is.True, skill.Id);
                if (skillResources.TryGetResource(skill.Id, out var skillResource) &&
                    skillResource.ProjectileSpriteId == entry.ProjectileSpriteId)
                    Assert.That(entry.ProjectileSprite, Is.SameAs(skillResource.ProjectileSprite), skill.Id);
            }
        }

        [Test]
        public void SkillFirstImportJoinsActualIdsPreservesValuesAndSharesSprites()
        {
            ImportSkill(); // Neither projectile SO exists yet. SK_A deliberately maps to PR_OTHER.
            Assert.That(File.Exists(catalogPath), Is.False);
            Import();
            var skill = AssetDatabase.LoadAssetAtPath<SkillCatalog>(skillPath);
            Assert.That(skill.TryGetSkill("SK_A", out var definition), Is.True);
            Assert.That(definition.ProjectileId, Is.EqualTo("PR_OTHER"));
            Assert.That(definition.AttackPower, Is.EqualTo(10));
            Assert.That(Catalog.TryGetProjectile(definition.ProjectileId, out var projectile), Is.True);
            Assert.That(projectile.ProjectileArrivalTime, Is.EqualTo(0.75f));
            Assert.That(projectile.ProjectileRotationSpeed, Is.EqualTo(2.25f));
            Assert.That(Resources.TryGetResource(definition.ProjectileId, out var resource), Is.True);
            Assert.That(resource.ProjectileSize, Is.EqualTo(1.25f));
            Assert.That(resource.ProjectileSpriteId, Is.EqualTo("SPR_TEST"));
            Assert.That(resource.CollisionEffectId, Is.EqualTo("VFX_HIT"));
            Assert.That(resource.FlightSoundId, Is.EqualTo("SFX_FLY"));
            Assert.That(resource.CollisionSoundId, Is.EqualTo("SFX_HIT"));
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(spritePath);
            Assert.That(sprite, Is.Not.Null);
            Assert.That(resource.ProjectileSprite, Is.SameAs(sprite));
            Assert.That(Resources.GetProjectileSpriteOrDefault("PR_OTHER"), Is.SameAs(sprite));
            Assert.That(((TextureImporter)AssetImporter.GetAtPath(spritePath)).spriteImportMode, Is.EqualTo(SpriteImportMode.Single));

            var skillResourcePath = folder + "/Skill_Resource.csv";
            Write(skillResourcePath, "skill_id,projectile_sprite_id,skill_cast_sound_id,skill_cast_effect_id,skill_unlock_description,skill_description\n" +
                "ID,Sprite,Sound,Effect,Unlock,Description\nstring,string,string,string,string,string\nSK_A,SPR_TEST,,,,\n");
            SkillResourceImporter.ImportFiles(masterPath, skillResourcePath, folder, folder + "/SkillResourceCatalog.asset");
            var skillResources = AssetDatabase.LoadAssetAtPath<SkillResourceCatalog>(folder + "/SkillResourceCatalog.asset");
            Assert.That(skillResources.GetProjectileSpriteOrDefault("SK_A"), Is.SameAs(sprite));
            Assert.That(skillResources.DefaultProjectileSprite, Is.SameAs(Resources.DefaultProjectileSprite));
            Assert.That(Catalog.TryGetProjectile(null, out _), Is.False);
            Assert.That(Catalog.TryGetProjectile("pr_other", out _), Is.False);
            Assert.That(Resources.TryGetResource("unknown", out _), Is.False);
            Assert.That(Resources.GetProjectileSpriteOrDefault(null), Is.SameAs(Resources.DefaultProjectileSprite));
        }

        [Test]
        public void ReimportUpdatesInPlaceAndMissingSpritePersistsNullWithSharedFallback()
        {
            Import();
            var catalog = Catalog;
            var resources = Resources;
            var catalogGuid = AssetDatabase.AssetPathToGUID(catalogPath);
            var resourceGuid = AssetDatabase.AssetPathToGUID(resourceCatalogPath);
            var defaultGuid = AssetDatabase.AssetPathToGUID(folder + "/DefaultProjectileSprite.png");
            Write(definitionPath, DefinitionHeader + "PR_OTHER,0,2\n");
            Write(resourcePath, ResourceHeader + ResourceRow.Replace("SPR_TEST", "SPR_MISSING").Replace("1.25", "2.5"));
            LogAssert.Expect(LogType.Warning, new Regex("Projectile_Resource.csv line 4, projectile_Id 'PR_OTHER', projectile_sprite_id 'SPR_MISSING': PNG file not found"));
            Import();
            Assert.That(Catalog, Is.SameAs(catalog));
            Assert.That(Resources, Is.SameAs(resources));
            AssetDatabase.ImportAsset(catalogPath, ImportAssetOptions.ForceUpdate);
            AssetDatabase.ImportAsset(resourceCatalogPath, ImportAssetOptions.ForceUpdate);
            Assert.That(AssetDatabase.AssetPathToGUID(catalogPath), Is.EqualTo(catalogGuid));
            Assert.That(AssetDatabase.AssetPathToGUID(resourceCatalogPath), Is.EqualTo(resourceGuid));
            Assert.That(AssetDatabase.AssetPathToGUID(folder + "/DefaultProjectileSprite.png"), Is.EqualTo(defaultGuid));
            Assert.That(Catalog.Projectiles[0].ProjectileArrivalTime, Is.EqualTo(2));
            Assert.That(Catalog.Projectiles[0].ProjectileRotationSpeed, Is.Zero);
            Assert.That(Resources.Entries[0].ProjectileSize, Is.EqualTo(2.5f));
            Assert.That(Resources.Entries[0].ProjectileSprite, Is.Null);
            Assert.That(Resources.DefaultProjectileSprite, Is.Not.Null);
            Assert.That(Resources.GetProjectileSpriteOrDefault("PR_OTHER"), Is.SameAs(Resources.DefaultProjectileSprite));
        }

        [TestCase("arrival", "0")]
        [TestCase("arrival", "-1")]
        [TestCase("arrival", "NaN")]
        [TestCase("arrival", "Infinity")]
        [TestCase("arrival", "1e50")]
        [TestCase("rotation", "-1")]
        [TestCase("rotation", "NaN")]
        [TestCase("rotation", "Infinity")]
        [TestCase("size", "0")]
        [TestCase("size", "-1")]
        [TestCase("size", "NaN")]
        [TestCase("size", "Infinity")]
        [TestCase("size", "1e50")]
        public void InvalidNumberPreservesBothSavedAndLoadedCatalogs(string field, string value)
        {
            Import();
            if (field == "size")
                Write(resourcePath, ResourceHeader + ResourceRow.Replace("1.25", value));
            else
                Write(definitionPath, DefinitionHeader + DefinitionRow.Replace(field == "arrival" ? "0.75" : "2.25", value));
            AssertPreserved<FormatException>("'" + value + "'");
        }

        [TestCase("definition header")]
        [TestCase("resource header")]
        [TestCase("definition duplicate")]
        [TestCase("resource duplicate")]
        [TestCase("definition empty ID")]
        [TestCase("resource empty ID")]
        [TestCase("sprite empty ID")]
        [TestCase("unknown reference")]
        [TestCase("missing resource")]
        [TestCase("short row")]
        [TestCase("wrong type")]
        public void InvalidStructureOrReferencePreservesBothCatalogs(string problem)
        {
            Import();
            switch (problem)
            {
                case "definition header": Write(definitionPath, (DefinitionHeader + DefinitionRow).Replace("projectile_id", "id")); break;
                case "resource header": Write(resourcePath, (ResourceHeader + ResourceRow).Replace("projectile_Id", "projectile_id")); break;
                case "definition duplicate": Write(definitionPath, DefinitionHeader + DefinitionRow + DefinitionRow); break;
                case "resource duplicate": Write(resourcePath, ResourceHeader + ResourceRow + ResourceRow); break;
                case "definition empty ID": Write(definitionPath, DefinitionHeader + DefinitionRow.Replace("PR_OTHER", "")); break;
                case "resource empty ID": Write(resourcePath, ResourceHeader + ResourceRow.Replace("PR_OTHER", "")); break;
                case "sprite empty ID": Write(resourcePath, ResourceHeader + ResourceRow.Replace("SPR_TEST", "")); break;
                case "unknown reference": Write(resourcePath, ResourceHeader + ResourceRow.Replace("PR_OTHER", "PR_UNKNOWN")); break;
                case "missing resource": Write(resourcePath, ResourceHeader); break;
                case "short row": Write(resourcePath, ResourceHeader + "PR_OTHER,SPR_TEST\n"); break;
                case "wrong type": Write(definitionPath, (DefinitionHeader + DefinitionRow).Replace("string,float,float", "string,int,float")); break;
            }
            AssertPreserved<FormatException>("line");
        }

        [Test]
        public void RemovedIdsRequireReviewAndPreserveBothCatalogs()
        {
            Import();
            Write(definitionPath, DefinitionHeader);
            Write(resourcePath, ResourceHeader);
            AssertPreserved<InvalidOperationException>("PR_OTHER");
        }

        [TestCase("")]
        [TestCase("PR_UNKNOWN")]
        public void InvalidSkillReferenceReportsValueAndPreservesSkillCatalog(string id)
        {
            ImportSkill();
            var bytes = File.ReadAllBytes(skillPath);
            var guid = AssetDatabase.AssetPathToGUID(skillPath);
            Write(masterPath, MasterHeader + $"SK_A,Example,{id}\n");
            var error = Assert.Throws<FormatException>(ImportSkill);
            Assert.That(error.Message, Does.Contain("Skill_Master.csv line 4").And.Contain("projectile_id").And.Contain("'" + id + "'"));
            Assert.That(File.ReadAllBytes(skillPath), Is.EqualTo(bytes));
            Assert.That(AssetDatabase.AssetPathToGUID(skillPath), Is.EqualTo(guid));
            Assert.That(AssetDatabase.LoadAssetAtPath<SkillCatalog>(skillPath).Skills[0].ProjectileId, Is.EqualTo("PR_OTHER"));
        }

        [Test]
        public void FailedFirstImportCreatesNeitherCatalog()
        {
            Write(resourcePath, ResourceHeader + ResourceRow.Replace("1.25", "0"));
            Assert.Throws<FormatException>(Import);
            Assert.That(File.Exists(catalogPath), Is.False);
            Assert.That(File.Exists(resourceCatalogPath), Is.False);
        }

        private void AssertPreserved<T>(string detail) where T : Exception
        {
            var definitionBytes = File.ReadAllBytes(catalogPath);
            var resourceBytes = File.ReadAllBytes(resourceCatalogPath);
            var definition = Catalog.Projectiles[0];
            var resource = Resources.Entries[0];
            var error = Assert.Throws<T>(Import);
            Assert.That(error.Message, Does.Contain(detail));
            Assert.That(File.ReadAllBytes(catalogPath), Is.EqualTo(definitionBytes));
            Assert.That(File.ReadAllBytes(resourceCatalogPath), Is.EqualTo(resourceBytes));
            Assert.That(Catalog.Projectiles[0], Is.SameAs(definition));
            Assert.That(Resources.Entries[0], Is.SameAs(resource));
        }

        private ProjectileCatalog Catalog => AssetDatabase.LoadAssetAtPath<ProjectileCatalog>(catalogPath);
        private ProjectileResourceCatalog Resources => AssetDatabase.LoadAssetAtPath<ProjectileResourceCatalog>(resourceCatalogPath);
        private void Import() => ProjectileDataImporter.ImportFiles(definitionPath, resourcePath, folder, catalogPath, resourceCatalogPath);
        private void ImportSkill() => SkillDataImporter.ImportFiles(masterPath, statusPath, skillPath, definitionPath);
        private static void Write(string path, string text) => File.WriteAllText(path, text, new UTF8Encoding(true));
    }
}
