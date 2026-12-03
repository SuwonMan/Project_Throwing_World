using System;
using System.IO;
using System.Text;
using NUnit.Framework;
using ThrowingWorld.Editor;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ThrowingWorld.Tests
{
    public sealed class SkillResourceImportTests
    {
        private const string Header =
            "skill_id,projectile_sprite_id,skill_cast_sound_id,skill_cast_effect_id,skill_unlock_description,skill_description\n" +
            "ID,스프라이트,사운드,이펙트,해금 조건,스킬 설명\n" +
            "string,string,string,string,string,string\n";
        private const string ValidRow = "SK_A,SPR_CARROT,SFX_CAST_S,VFX_CAST_NORMAL,기본 해금,\"당근, \"\"신선함\"\"\"\n";
        private const string DefaultName = "DefaultProjectileSprite.png";

        private string folder;
        private string masterPath;
        private string resourcePath;
        private string catalogPath;
        private string spritePath;

        [SetUp]
        public void SetUp()
        {
            var name = "SkillResourceImportTest-" + Guid.NewGuid().ToString("N");
            folder = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets", name));
            masterPath = folder + "/Skill_Master.csv";
            resourcePath = folder + "/Skill_Resource.csv";
            catalogPath = folder + "/SkillResourceCatalog.asset";
            spritePath = folder + "/SPR_CARROT.png";
            File.WriteAllText(masterPath, "skill_id\nID\nstring\nSK_A\nSK_B\n", new UTF8Encoding(true));
        }

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(folder);
        }

        [Test]
        public void ImportsExactMappingAndPreservesCsvStrings()
        {
            var guid = WriteSpritePng(spritePath);
            var unlistedPath = folder + "/SPR_UNLISTED.png";
            WriteSpritePng(unlistedPath);
            var importer = (TextureImporter)AssetImporter.GetAtPath(spritePath);
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spritePixelsPerUnit = 42f;
            settings.filterMode = FilterMode.Point;
            settings.spriteAlignment = (int)SpriteAlignment.Custom;
            settings.spritePivot = new Vector2(0.25f, 0.75f);
            importer.SetTextureSettings(settings);
            var android = importer.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.maxTextureSize = 1024;
            importer.SetPlatformTextureSettings(android);
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();

            var catalog = Import(Header + ValidRow);

            Assert.That(catalog.Entries.Count, Is.EqualTo(1));
            var entry = FindEntry(catalog, "SK_A");
            Assert.That(entry.SkillId, Is.EqualTo("SK_A"));
            Assert.That(entry.ProjectileSpriteId, Is.EqualTo("SPR_CARROT"));
            Assert.That(entry.SkillCastSoundId, Is.EqualTo("SFX_CAST_S"));
            Assert.That(entry.SkillCastEffectId, Is.EqualTo("VFX_CAST_NORMAL"));
            Assert.That(entry.SkillUnlockDescription, Is.EqualTo("기본 해금"));
            Assert.That(entry.SkillDescription, Is.EqualTo("당근, \"신선함\""));
            Assert.That(entry.ProjectileSprite, Is.SameAs(AssetDatabase.LoadAssetAtPath<Sprite>(spritePath)));
            Assert.That(catalog.GetProjectileSpriteOrDefault("SK_A"), Is.SameAs(entry.ProjectileSprite));
            Assert.That(AssetDatabase.AssetPathToGUID(spritePath), Is.EqualTo(guid));

            importer = (TextureImporter)AssetImporter.GetAtPath(spritePath);
            Assert.That(importer.spritePixelsPerUnit, Is.EqualTo(42f));
            Assert.That(importer.spritePivot, Is.EqualTo(new Vector2(0.25f, 0.75f)));
            Assert.That(importer.filterMode, Is.EqualTo(FilterMode.Point));
            Assert.That(importer.textureCompression, Is.EqualTo(TextureImporterCompression.Uncompressed));
            android = importer.GetPlatformTextureSettings("Android");
            Assert.That(android.overridden, Is.True);
            Assert.That(android.maxTextureSize, Is.EqualTo(1024));
            AssertSingle(unlistedPath);
            AssertSingle(spritePath);
            AssertDefault(catalog);
        }

        [Test]
        public void LegacySkFilenameIsNotUsedForSprId()
        {
            WriteSpritePng(folder + "/SK_CARROT.png");
            LogAssert.Expect(LogType.Warning, "Skill_Resource.csv line 4, skill_id 'SK_A', " +
                $"projectile_sprite_id 'SPR_CARROT': PNG file not found. Expected path: '{spritePath}'.");

            var catalog = Import(Header + ValidRow);

            Assert.That(FindEntry(catalog, "SK_A").ProjectileSprite, Is.Null);
            Assert.That(catalog.GetProjectileSpriteOrDefault("SK_A"), Is.SameAs(catalog.DefaultProjectileSprite));
        }

        [Test]
        public void ProjectCatalogReferencesMatchRenamedSpriteAssets()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<SkillResourceCatalog>(SkillResourceImporter.AssetPath);
            Assert.That(catalog, Is.Not.Null);
            Assert.That(catalog.Entries, Is.Not.Empty);
            foreach (var entry in catalog.Entries)
            {
                var expectedPath = $"{SkillResourceImporter.SpriteFolder}/{entry.ProjectileSpriteId}.png";
                Assert.That(entry.ProjectileSpriteId, Does.StartWith("SPR_"));
                Assert.That(entry.ProjectileSprite, Is.Not.Null, entry.SkillId);
                Assert.That(AssetDatabase.GetAssetPath(entry.ProjectileSprite), Is.EqualTo(expectedPath), entry.SkillId);
                Assert.That(Resources.Load<Sprite>($"Skills/Sprites/{entry.ProjectileSpriteId}"),
                    Is.SameAs(entry.ProjectileSprite), entry.SkillId);
            }
        }

        [Test]
        public void EmptyAndInvalidIdsPreserveEntriesAndReturnTheSharedDefault()
        {
            WriteSpritePng(spritePath);
            LogAssert.Expect(LogType.Warning, "Skill_Resource.csv line 4, skill_id 'SK_A', " +
                "projectile_sprite_id '': projectile_sprite_id is empty.");
            LogAssert.Expect(LogType.Warning, "Skill_Resource.csv line 5, skill_id 'SK_B', " +
                "projectile_sprite_id 'SK_CARROT': expected SPR_<name> with a valid PNG filename.");
            var catalog = Import(Header + "SK_A,,,,,\nSK_B,SK_CARROT,,,,\n");

            Assert.That(catalog.Entries.Count, Is.EqualTo(2));
            Assert.That(FindEntry(catalog, "SK_A").ProjectileSpriteId, Is.Empty);
            Assert.That(FindEntry(catalog, "SK_B").ProjectileSpriteId, Is.EqualTo("SK_CARROT"));
            Assert.That(catalog.TryGetResource("unknown", out var missing), Is.False);
            Assert.That(missing, Is.Null);
            Assert.That(catalog.GetProjectileSpriteOrDefault("unknown"), Is.SameAs(catalog.DefaultProjectileSprite));
            Assert.That(catalog.GetProjectileSpriteOrDefault("SK_A"), Is.SameAs(catalog.DefaultProjectileSprite));
            Assert.That(catalog.GetProjectileSpriteOrDefault("SK_B"), Is.SameAs(catalog.DefaultProjectileSprite));
            Assert.That(FindEntry(catalog, "SK_A").ProjectileSprite, Is.Null);
            Assert.That(FindEntry(catalog, "SK_B").ProjectileSprite, Is.Null);
        }

        [Test]
        public void MissingFileClearsExistingLinkAndRecoveryKeepsCatalogAndDefaultGuids()
        {
            var original = ImportWithSprite();
            var catalogGuid = AssetDatabase.AssetPathToGUID(catalogPath);
            var defaultGuid = AssetDatabase.AssetPathToGUID(folder + "/" + DefaultName);

            // Retain the originally linked Sprite in the project while the exact path is missing.
            var movedPath = folder + "/SPR_OTHER.png";
            Assert.That(AssetDatabase.MoveAsset(spritePath, movedPath), Is.Empty);
            LogAssert.Expect(LogType.Warning, "Skill_Resource.csv line 4, skill_id 'SK_A', " +
                $"projectile_sprite_id 'SPR_CARROT': PNG file not found. Expected path: '{spritePath}'.");
            var missing = Import(Header + ValidRow);
            Assert.That(missing, Is.SameAs(original));
            Assert.That(FindEntry(missing, "SK_A").ProjectileSprite, Is.Null);
            Assert.That(missing.GetProjectileSpriteOrDefault("SK_A"), Is.SameAs(missing.DefaultProjectileSprite));

            Assert.That(AssetDatabase.MoveAsset(movedPath, spritePath), Is.Empty);
            Import(Header + ValidRow);
            AssetDatabase.ImportAsset(catalogPath, ImportAssetOptions.ForceUpdate);

            var restored = AssetDatabase.LoadAssetAtPath<SkillResourceCatalog>(catalogPath);
            Assert.That(AssetDatabase.AssetPathToGUID(catalogPath), Is.EqualTo(catalogGuid));
            Assert.That(AssetDatabase.AssetPathToGUID(folder + "/" + DefaultName), Is.EqualTo(defaultGuid));
            Assert.That(FindEntry(restored, "SK_A").ProjectileSprite, Is.SameAs(AssetDatabase.LoadAssetAtPath<Sprite>(spritePath)));
        }

        [TestCase("missing header", "Missing required header")]
        [TestCase("short row", "expected 6 fields, got 2")]
        [TestCase("duplicate", "Duplicate ID 'SK_A'")]
        [TestCase("unknown skill", "missing from Skill_Master.csv")]
        public void InvalidCsvLeavesSavedCatalogUntouched(string problem, string message)
        {
            var catalog = ImportWithSprite();
            var bytes = File.ReadAllBytes(catalogPath);
            var csv = problem switch
            {
                "missing header" => (Header + ValidRow).Replace("skill_description", "description"),
                "short row" => Header + "SK_A,SPR_CARROT\n",
                "duplicate" => Header + ValidRow + ValidRow,
                _ => Header + ValidRow.Replace("SK_A", "SK_UNKNOWN")
            };

            Assert.That(() => Import(csv), Throws.TypeOf<FormatException>().With.Message.Contains(message));
            Assert.That(File.ReadAllBytes(catalogPath), Is.EqualTo(bytes));
            Assert.That(FindEntry(catalog, "SK_A").ProjectileSprite, Is.Not.Null);
        }

        [Test]
        public void UnusableDefaultLeavesSavedCatalogUntouched()
        {
            ImportWithSprite();
            var bytes = File.ReadAllBytes(catalogPath);
            WriteSpritePng(folder + "/" + DefaultName);

            Assert.That(() => Import(Header + ValidRow.Replace("SFX_CAST_S", "SFX_NEW")),
                Throws.TypeOf<InvalidOperationException>().With.Message.Contains("default projectile PNG"));
            Assert.That(File.ReadAllBytes(catalogPath), Is.EqualTo(bytes));
        }

        [Test]
        public void MigratesMultipleSpriteReferencesInPrefabSceneAndScriptableObject()
        {
            var guid = WriteSpritePng(spritePath);
            var importer = (TextureImporter)AssetImporter.GetAtPath(spritePath);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.SaveAndReimport();

            var factories = new SpriteDataProviderFactories();
            factories.Init();
            var provider = factories.GetSpriteEditorDataProviderFromObject(importer);
            provider.InitSpriteEditorDataProvider();
            var first = new SpriteRect { name = "slice1", rect = new Rect(0, 0, 2, 4), spriteID = GUID.Generate() };
            var second = new SpriteRect { name = "slice2", rect = new Rect(2, 0, 2, 4), spriteID = GUID.Generate() };
            provider.SetSpriteRects(new[] { first, second });
            provider.GetDataProvider<ISpriteNameFileIdDataProvider>().SetNameFileIdPairs(new[]
            {
                new SpriteNameFileIdPair(first.name, first.spriteID),
                new SpriteNameFileIdPair(second.name, second.spriteID)
            });
            provider.Apply();
            importer.SaveAndReimport();
            var slices = Array.FindAll(AssetDatabase.LoadAllAssetsAtPath(spritePath), asset => asset is Sprite);
            Assert.That(slices.Length, Is.EqualTo(2));

            var holderPath = folder + "/Holder.asset";
            var holder = ScriptableObject.CreateInstance<SkillResourceCatalog>();
            holder.SetImportedData(new[] { new SkillResourceEntry("SK_A", "SPR_CARROT", "", "", "", "", (Sprite)slices[0]) },
                (Sprite)slices[1]);
            AssetDatabase.CreateAsset(holder, holderPath);

            var scenePath = folder + "/Temporary.unity";
            var prefabPath = folder + "/Renderer.prefab";
            var savedSetup = Array.FindAll(EditorSceneManager.GetSceneManagerSetup(), setup => !string.IsNullOrEmpty(setup.path));
            try
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var root = new GameObject("Prefab source");
                root.AddComponent<SpriteRenderer>().sprite = (Sprite)slices[0];
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                Object.DestroyImmediate(root);

                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                var overridden = instance.GetComponent<SpriteRenderer>();
                overridden.sprite = (Sprite)slices[1];
                PrefabUtility.RecordPrefabInstancePropertyModifications(overridden);

                var separate = new GameObject("Scene Sprite");
                separate.AddComponent<SpriteRenderer>().sprite = (Sprite)slices[1];
                Assert.That(EditorSceneManager.SaveScene(scene, scenePath), Is.True);

                // Keep a saved scene open so the test exercises migration of a closed scene asset.
                var anchor = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                Assert.That(EditorSceneManager.SaveScene(anchor, folder + "/Anchor.unity"), Is.True);

                Import(Header + ValidRow);
                AssertSingle(spritePath);
                Assert.That(AssetDatabase.AssetPathToGUID(spritePath), Is.EqualTo(guid));
                var single = AssetDatabase.LoadAssetAtPath<Sprite>(spritePath);
                Assert.That(single, Is.Not.Null);
                AssetDatabase.ImportAsset(holderPath, ImportAssetOptions.ForceUpdate);
                holder = AssetDatabase.LoadAssetAtPath<SkillResourceCatalog>(holderPath);
                Assert.That(FindEntry(holder, "SK_A").ProjectileSprite, Is.SameAs(single));
                Assert.That(holder.DefaultProjectileSprite, Is.SameAs(single));
                var prefabSprite = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath).GetComponent<SpriteRenderer>().sprite;
                Assert.That(prefabSprite, Is.SameAs(single));

                scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                foreach (var sceneRoot in scene.GetRootGameObjects())
                    Assert.That(sceneRoot.GetComponent<SpriteRenderer>().sprite, Is.SameAs(single), sceneRoot.name);
            }
            finally
            {
                if (savedSetup.Length > 0)
                    EditorSceneManager.RestoreSceneManagerSetup(savedSetup);
                else
                    EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            }
        }

        [Test]
        public void SilhouetteIgnoresFaintPixelsAndUsesBottomLeftOrigin()
        {
            // 10×8 image, rows listed from the bottom. Alpha 8 is noise and alpha 9 is visible.
            var pixels = new Color32[80];
            pixels[0] = pixels[79] = new Color32(255, 255, 255, SkillResourceImporter.SilhouetteAlphaThreshold);
            pixels[5 * 10 + 2] = new Color32(0, 0, 0, 9);
            pixels[6 * 10 + 4] = new Color32(0, 0, 0, 255);

            var area = SkillResourceImporter.MeasureSilhouette(pixels, 10, 8);

            AssertArea(area, new Rect(0.2f, 0.625f, 0.3f, 0.25f));
        }

        [Test]
        public void ImportStoresSilhouettesWithoutChangingTheImportAndRefreshesThemOnReimport()
        {
            // Visible pixels sit near the top left of the PNG, which is a high Y in Unity.
            WriteSpritePng(spritePath, 64, 16, new RectInt(8, 10, 24, 4));
            var importer = (TextureImporter)AssetImporter.GetAtPath(spritePath);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.maxTextureSize = 32;
            importer.SaveAndReimport();
            var meta = File.ReadAllText(spritePath + ".meta");
            var png = File.ReadAllBytes(spritePath);

            var catalog = Import(Header + ValidRow);

            var sprite = FindEntry(catalog, "SK_A").ProjectileSprite;
            Assert.That(sprite.rect.size, Is.EqualTo(new Vector2(32f, 8f)), "The imported Sprite should be downscaled.");
            Assert.That(catalog.TryGetSilhouette(sprite, out var silhouette), Is.True);
            Assert.That(silhouette.IsTransparent, Is.False);
            AssertArea(silhouette.Area, new Rect(0.125f, 0.625f, 0.375f, 0.25f));
            Assert.That(((TextureImporter)AssetImporter.GetAtPath(spritePath)).isReadable, Is.False);
            Assert.That(File.ReadAllText(spritePath + ".meta"), Is.EqualTo(meta));
            Assert.That(File.ReadAllBytes(spritePath), Is.EqualTo(png));

            var guid = AssetDatabase.AssetPathToGUID(catalogPath);
            WriteSpritePng(spritePath, 64, 16, new RectInt(32, 0, 32, 8));
            catalog = Import(Header + ValidRow);
            Assert.That(catalog.TryGetSilhouette(FindEntry(catalog, "SK_A").ProjectileSprite, out silhouette), Is.True);
            AssertArea(silhouette.Area, new Rect(0.5f, 0f, 0.5f, 0.5f));
            Assert.That(AssetDatabase.AssetPathToGUID(catalogPath), Is.EqualTo(guid));
        }

        [Test]
        public void FullyTransparentRecordDiffersFromAMissingRecord()
        {
            WriteSpritePng(spritePath, 4, 4, new RectInt(0, 0, 4, 4), SkillResourceImporter.SilhouetteAlphaThreshold);

            var catalog = Import(Header + ValidRow);

            var sprite = FindEntry(catalog, "SK_A").ProjectileSprite;
            Assert.That(catalog.TryGetSilhouette(sprite, out var silhouette), Is.True);
            Assert.That(silhouette.IsTransparent, Is.True);
            Assert.That(catalog.TryGetSilhouette(catalog.DefaultProjectileSprite, out silhouette), Is.False);
            Assert.That(silhouette, Is.Null);
            catalog.SetImportedData(new[] { FindEntry(catalog, "SK_A") }, catalog.DefaultProjectileSprite);
            Assert.That(catalog.TryGetSilhouette(sprite, out _), Is.False);
        }

        [Test]
        public void ProjectCatalogSilhouettesMatchTheCurrentWeaponPngs()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<SkillResourceCatalog>(SkillResourceImporter.AssetPath);
            foreach (var entry in catalog.Entries)
            {
                // Missing links are covered by the reference test above and use the skill name.
                if (entry.ProjectileSprite == null) continue;
                Assert.That(catalog.TryGetSilhouette(entry.ProjectileSprite, out var silhouette), Is.True, entry.SkillId);
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                try
                {
                    var path = AssetDatabase.GetAssetPath(entry.ProjectileSprite);
                    Assert.That(texture.LoadImage(File.ReadAllBytes(path)), Is.True, path);
                    AssertArea(silhouette.Area,
                        SkillResourceImporter.MeasureSilhouette(texture.GetPixels32(), texture.width, texture.height));
                }
                finally
                {
                    Object.DestroyImmediate(texture);
                }
            }

            var aliases = ShopCatalog.Load();
            Assert.That(aliases, Is.Not.Null);
            var checkedAliases = 0;
            foreach (var entry in catalog.Entries)
            {
                foreach (var candidate in aliases.Aliases)
                {
                    if (candidate.sourceSkillId != entry.SkillId) continue;
                    var resource = FindEntry(catalog, candidate.skillId);
                    if (resource.ProjectileSprite == null) continue;
                    Assert.That(catalog.TryGetSilhouette(resource.ProjectileSprite, out var aliasArea), Is.True);
                    Assert.That(catalog.TryGetSilhouette(entry.ProjectileSprite, out var sourceArea), Is.True);
                    Assert.That(aliasArea, Is.SameAs(sourceArea), candidate.skillId);
                    checkedAliases++;
                }
            }
            Assert.That(checkedAliases, Is.GreaterThan(0));
        }

        [Test]
        public void ProjectWeaponSpritesUsePixelArtImportSettings()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<SkillResourceCatalog>(SkillResourceImporter.AssetPath);
            foreach (var entry in catalog.Entries)
            {
                var sprite = entry.ProjectileSprite;
                if (sprite == null || sprite == catalog.DefaultProjectileSprite) continue;
                var path = AssetDatabase.GetAssetPath(sprite);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                Assert.That(settings.filterMode, Is.EqualTo(FilterMode.Point), path);
                Assert.That(settings.mipmapEnabled, Is.False, path);
                Assert.That(settings.spriteMeshType, Is.EqualTo(SpriteMeshType.FullRect), path);
                Assert.That(importer.textureCompression, Is.EqualTo(TextureImporterCompression.Uncompressed), path);
            }
        }

        private static void AssertArea(Rect actual, Rect expected)
        {
            Assert.That(actual.x, Is.EqualTo(expected.x).Within(0.00001f));
            Assert.That(actual.y, Is.EqualTo(expected.y).Within(0.00001f));
            Assert.That(actual.width, Is.EqualTo(expected.width).Within(0.00001f));
            Assert.That(actual.height, Is.EqualTo(expected.height).Within(0.00001f));
        }

        private static void WriteSpritePng(string path, int width, int height, RectInt visible, byte alpha = 255)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            try
            {
                var pixels = new Color32[width * height];
                for (var y = visible.yMin; y < visible.yMax; y++)
                    Array.Fill(pixels, new Color32(255, 255, 255, alpha), y * width + visible.xMin, visible.width);
                texture.SetPixels32(pixels);
                texture.Apply();
                File.WriteAllBytes(path, texture.EncodeToPNG());
            }
            finally
            {
                Object.DestroyImmediate(texture);
            }

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
        }

        private SkillResourceCatalog ImportWithSprite()
        {
            WriteSpritePng(spritePath);
            return Import(Header + ValidRow);
        }

        private SkillResourceCatalog Import(string csv)
        {
            File.WriteAllText(resourcePath, csv, new UTF8Encoding(true));
            SkillResourceImporter.ImportFiles(masterPath, resourcePath, folder, catalogPath);
            return AssetDatabase.LoadAssetAtPath<SkillResourceCatalog>(catalogPath);
        }

        private static string WriteSpritePng(string path)
        {
            var texture = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            try
            {
                var pixels = new Color32[16];
                Array.Fill(pixels, new Color32(255, 255, 255, 255));
                texture.SetPixels32(pixels);
                texture.Apply();
                File.WriteAllBytes(path, texture.EncodeToPNG());
            }
            finally
            {
                Object.DestroyImmediate(texture);
            }

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            return AssetDatabase.AssetPathToGUID(path);
        }

        private static SkillResourceEntry FindEntry(SkillResourceCatalog catalog, string skillId)
        {
            Assert.That(catalog.TryGetResource(skillId, out var entry), Is.True, skillId);
            return entry;
        }

        private static void AssertSingle(string path)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            Assert.That(importer.textureType, Is.EqualTo(TextureImporterType.Sprite));
            Assert.That(importer.spriteImportMode, Is.EqualTo(SpriteImportMode.Single));
        }

        private void AssertDefault(SkillResourceCatalog catalog)
        {
            var defaultPath = folder + "/" + DefaultName;
            AssertSingle(defaultPath);
            Assert.That(AssetDatabase.GetAssetPath(catalog.DefaultProjectileSprite), Is.EqualTo(defaultPath));
            var importer = (TextureImporter)AssetImporter.GetAtPath(defaultPath);
            Assert.That(importer.spritePixelsPerUnit, Is.EqualTo(100f));
            Assert.That(importer.filterMode, Is.EqualTo(FilterMode.Bilinear));
            Assert.That(catalog.DefaultProjectileSprite.rect.size, Is.EqualTo(new Vector2(1312f, 1199f)));
            Assert.That(catalog.DefaultProjectileSprite.pivot, Is.EqualTo(new Vector2(656f, 599.5f)));

            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                Assert.That(texture.LoadImage(File.ReadAllBytes(defaultPath)), Is.True);
                var pixels = texture.GetPixels32();
                for (var y = 0; y < texture.height; y++)
                {
                    for (var x = 0; x < texture.width; x++)
                    {
                        var expected = x >= 56 && x < 1255 ? new Color32(0, 0, 0, 255) : new Color32(0, 0, 0, 0);
                        if (!pixels[y * texture.width + x].Equals(expected))
                            Assert.Fail($"Unexpected default projectile pixel at ({x}, {y}).");
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(texture);
            }
        }
    }
}
