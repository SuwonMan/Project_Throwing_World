using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ThrowingWorld.Editor;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ThrowingWorld.Tests
{
    public sealed class SpumMonsterAssetTests
    {
        private const string UnitClips = "Assets/SPUM/Resources/Addons/Legacy/0_Unit/1_Animation/";
        private const string HorseClips = "Assets/SPUM/Resources/Addons/Legacy/1_Horse/1_Animation/";
        private const string GoblinPrefab = "Assets/Prefabs/SpumBattle/SPUM_Goblin_Default.prefab";

        // 승인된 매핑입니다. 몬스터 ID마다 이름이 대응하는 SPUM 원본을 사용합니다.
        private static IEnumerable<TestCaseData> Roster()
        {
            yield return Case("mon_gob_default", "SPUM_Goblin_Default", "MOB_GOB_DEFAULT", false);
            yield return Case("mon_kobold_default", "SPUM_Kobold_Default", "MOB_KOBOLD_DEFAULT", false);
            yield return Case("mon_bandit_default", "SPUM_Bandit_Default", "MOB_BANDIT_DEFAULT", false);
            yield return Case("mon_gob_archer", "SPUM_Goblin_Archer", "MOB_GOB_ARCHER", false);
            yield return Case("mon_kobold_archer", "SPUM_Kobold_Archer", "MOB_KOBOLD_ARCHER", false);
            yield return Case("mon_bandit_archer", "SPUM_Bandit_Archer", "MOB_BANDIT_ARCHER", true);
            yield return Case("mon_troll_default", "SPUM_Troll_Default", "MOB_TROLL_DEFAULT", false);
            yield return Case("mon_kinggob_default", "SPUM_Goblin_King", "MOB_GOB_KING", false);
            yield return Case("mon_devilsl_default", "SPUM_DevilSL_Default", "MOB_DEVILSL_DEFAULT", true);
            yield return Case("mon_devilsc_default", "SPUM_DevilSC_Default", "MOB_DEVELSC_DEFAULT", false);
            yield return Case("mon_lizardman_default", "SPUM_Lizardman_Default", "MOB_LIZARDMAN_DEFAULT", false);
            yield return Case("mon_lizardman_solder", "SPUM_Lizardman_Soldier", "MOB_LIZARDMAN_SOLDIER", false);

            static TestCaseData Case(string id, string prefab, string source, bool mounted) =>
                new TestCaseData(id, prefab, source, mounted);
        }

        [TestCaseSource(nameof(Roster))]
        public void CsvCatalogAndPrefabUseTheMonstersOwnSpumResource(string id, string prefabId, string sourceName, bool mounted)
        {
            var csv = CombatantCsvReader.ReadFile(CombatantDataImporter.MonsterCsvPath, true);
            Assert.That(csv.Definitions.Single(item => item.Id == id).PrefabId, Is.EqualTo(prefabId));
            var definition = Catalog().Monsters.Single(item => item.Id == id);
            Assert.That(definition.PrefabId, Is.EqualTo(prefabId));
            Assert.That(AssetDatabase.GetAssetPath(definition.BattleViewPrefab), Is.EqualTo($"Assets/Prefabs/SpumBattle/{prefabId}.prefab"));
            Assert.That(definition.AppearanceData, Is.Null);

            Assert.That(Sprites(definition.BattleViewPrefab), Is.EqualTo(Sprites(Source(sourceName))));
        }

        [TestCaseSource(nameof(Roster))]
        public void GamePrefabIsValidAndMatchesItsSourceRig(string id, string prefabId, string sourceName, bool mounted)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/SpumBattle/{prefabId}.prefab");
            var view = prefab.GetComponent<CombatantView>();
            var spum = prefab.GetComponent<CombatantVisual>();
            Assert.That(view.FindPrefabIssue(), Is.Null);
            foreach (var node in prefab.GetComponentsInChildren<Transform>(true))
                Assert.That(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(node.gameObject), Is.Zero, node.name);
            Assert.That(prefab.GetComponentsInChildren<MonoBehaviour>(true).Select(item => item.GetType()),
                Is.EquivalentTo(new[] { typeof(CombatantView), typeof(CombatantVisual) }));
            foreach (var renderer in prefab.GetComponentsInChildren<SpriteRenderer>(true))
                Assert.That(renderer.sharedMaterial.shader.name, Does.StartWith("Universal Render Pipeline/"), renderer.name);
            Assert.That(prefab.GetComponentInChildren<Animator>(true).writeDefaultValuesOnDisable, Is.True);
            Assert.That(prefab.transform.Find("Model").localScale.x, Is.EqualTo(4f * 32f * (10f / 1080f) / 0.8f).Within(0.00001f));
            Assert.That(AssetDatabase.GetAssetPath(spum.Animator.runtimeAnimatorController),
                Is.EqualTo(mounted ? "Assets/Prefabs/SpumBattle/SpumHorseBattleView.controller" : "Assets/Prefabs/SpumBattle/SpumBattleView.controller"));

            var sourceAnimator = Source(sourceName).GetComponentInChildren<Animator>(true).gameObject;
            foreach (var state in new[] { "Idle", "AttackHigh", "AttackMiddle", "AttackLow", "Hit", "Death" })
            {
                // 말 클립의 일부 예전 경로는 원본에서도 해소되지 않습니다. 게임용 계층은 원본과 같은 바인딩을 해소해야 합니다.
                var bindings = AnimationUtility.GetCurveBindings(spum.ClipFor(state));
                var original = bindings.Where(b => AnimationUtility.GetAnimatedObject(sourceAnimator, b) != null)
                    .Select(b => $"{b.path}:{b.propertyName}").ToArray();
                var game = bindings.Where(b => AnimationUtility.GetAnimatedObject(spum.Animator.gameObject, b) != null)
                    .Select(b => $"{b.path}:{b.propertyName}").ToArray();
                Assert.That(game, Is.EqualTo(original), state);
                Assert.That(game.Any(path => path.Contains("Root/BodySet/P_Body")), Is.True, state + " must animate the character body.");
                if (!mounted) Assert.That(game.Length, Is.EqualTo(bindings.Length), state);
                else Assert.That(game.Any(path => path.StartsWith("Pivot_Main/")), Is.True, state);
            }
        }

        [TestCaseSource(nameof(Roster))]
        public void OriginalSpumPrefabHasNoMissingScriptsOrBrokenReferences(string id, string prefabId, string sourceName, bool mounted)
        {
            var source = Source(sourceName);
            foreach (var node in source.GetComponentsInChildren<Transform>(true))
                Assert.That(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(node.gameObject), Is.Zero, node.name);
            foreach (var component in source.GetComponentsInChildren<Component>(true))
            {
                var property = new SerializedObject(component).GetIterator();
                while (property.Next(true))
                    if (property.propertyType == SerializedPropertyType.ObjectReference)
                        Assert.That(property.objectReferenceValue == null && property.objectReferenceInstanceIDValue != 0,
                            Is.False, $"{component.name}.{property.propertyPath}");
            }
        }

        // 16비트 형식은 Linear 색 공간에서 색을 밝게 만들고, 손실 압축은 작은 픽셀 아트의 색을 바꿉니다.
        [TestCaseSource(nameof(Roster))]
        public void MonsterTexturesKeepSourceColorsOnAndroid(string id, string prefabId, string sourceName, bool mounted)
        {
            var textures = Sprites(AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/SpumBattle/{prefabId}.prefab"))
                .Select(sprite => AssetDatabase.GetAssetPath(sprite.texture)).Distinct().ToArray();
            Assert.That(textures, Is.Not.Empty);
            foreach (var path in textures)
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                Assert.That(importer.sRGBTexture, Is.True, path);
                var android = importer.GetPlatformTextureSettings("Android");
                if (android.overridden)
                    Assert.That(android.format is TextureImporterFormat.RGBA32 or TextureImporterFormat.RGB24, Is.True, path);
                else
                    Assert.That(importer.GetDefaultPlatformTextureSettings().textureCompression,
                        Is.EqualTo(TextureImporterCompression.Uncompressed), path);
            }
        }

        [TestCase(false, "Idle", "00_Idle/0_idle.anim")]
        [TestCase(false, "AttackHigh", "02_Attack/02_MagicAttack/0_Attack_Magic.anim")]
        [TestCase(false, "AttackMiddle", "02_Attack/00_MeleeAttack/0_Attack_Normal.anim")]
        [TestCase(false, "AttackLow", "02_Attack/01_LongRangeAttack/0_Attack_Bow.anim")]
        [TestCase(false, "Hit", "03_Damaged/0_Damaged.anim")]
        [TestCase(false, "Death", "04_Death/0_Die.anim")]
        [TestCase(true, "Idle", "00_Idle/0_idle.anim")]
        [TestCase(true, "AttackHigh", "02_Attack/02_MagicAttack/2_Attack_Magic.anim")]
        [TestCase(true, "AttackMiddle", "02_Attack/00_MeleeAttack/2_Attack_Normal.anim")]
        [TestCase(true, "AttackLow", "02_Attack/01_LongRangeAttack/2_Attack_Bow.anim")]
        [TestCase(true, "Hit", "03_Damaged/3_damaged.anim")]
        [TestCase(true, "Death", "04_Death/4_Death.anim")]
        public void ControllerStateUsesTheOriginalClipWithoutEvents(bool mounted, string stateName, string path)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>((mounted ? HorseClips : UnitClips) + path);
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(
                mounted ? "Assets/Prefabs/SpumBattle/SpumHorseBattleView.controller" : "Assets/Prefabs/SpumBattle/SpumBattleView.controller");
            var state = controller.layers.Single().stateMachine.states.Single(child => child.state.name == stateName).state;
            Assert.That(clip, Is.Not.Null);
            Assert.That(state.motion, Is.SameAs(clip));
            Assert.That(AnimationUtility.GetAnimationEvents(clip), Is.Empty);
            Assert.That(controller.parameters, Is.Empty, "The battle controller is driven only by Animator.Play.");
            var loops = AnimationUtility.GetAnimationClipSettings(clip).loopTime;
            if (stateName == "Idle") Assert.That(loops, Is.True);
            if (stateName == "Death") Assert.That(loops, Is.False);
            var returnsToIdle = stateName is not ("Idle" or "Death");
            Assert.That(state.transitions.Select(t => t.destinationState.name),
                Is.EqualTo(returnsToIdle ? new[] { "Idle" } : System.Array.Empty<string>()));
            if (returnsToIdle) Assert.That((state.transitions[0].hasExitTime, state.transitions[0].exitTime), Is.EqualTo((true, 1f)));
        }

        [Test]
        public void EveryCatalogMonsterHasItsOwnPrefabAndNoLegacySheetPrefab()
        {
            var prefabs = Catalog().Monsters.Select(monster => monster.BattleViewPrefab).ToArray();
            Assert.That(prefabs, Has.Length.EqualTo(23));
            // 변종 샌드웜과 협곡 코볼트 2종은 기존 몬스터의 프리팹을 의도적으로 공유합니다. 3계층 Lv.2 몬스터 5종도 원본 프리팹을 그대로 씁니다.
            Assert.That(prefabs.Distinct().Count(), Is.EqualTo(15), "The sandworm variant, valley kobolds and the Lv.2 monsters share prefabs; the lava golem has its own.");
            Assert.That(prefabs.All(prefab => prefab.GetComponent<CombatantVisual>() != null), Is.True);
            Assert.That(prefabs.Any(prefab => prefab.GetComponent<PixemSaveCharacter>() != null), Is.False);
        }

        [Test]
        public void OnlyBattleTestKeepsTheLegacySheetMonsters()
        {
            const string testScene = "Assets/Scenes/Tests/BattleTest.unity";
            var legacy = new[]
            {
                "Goblin_1", "Kobold_1", "Bandit_1", "GoblinArcher_1", "KoboldArcher_1", "BanditArcher_1", "Troll_1", "DevilSL_1"
            }.Select(name => $"Assets/Prefabs/{name}.prefab").ToArray();
            Assert.That(AssetDatabase.GetDependencies(testScene, false), Is.SupersetOf(legacy));

            var others = AssetDatabase.FindAssets("t:Scene t:Prefab t:ScriptableObject", new[] { "Assets" })
                .Select(AssetDatabase.GUIDToAssetPath).Distinct().Where(path => path != testScene);
            foreach (var path in others)
                Assert.That(AssetDatabase.GetDependencies(path, false).Intersect(legacy), Is.Empty, path);

            var scene = EditorSceneManager.OpenPreviewScene(testScene);
            try
            {
                var menu = scene.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<BattleTestMenu>(true)).Single();
                var previews = new SerializedObject(menu).FindProperty("monsterPreviewPrefabs");
                Assert.That(Enumerable.Range(0, previews.arraySize).Select(i =>
                    AssetDatabase.GetAssetPath(previews.GetArrayElementAtIndex(i).objectReferenceValue)),
                    Is.EqualTo(legacy));
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [TestCase("animator", "animator is missing")]
        [TestCase("scaleRoot", "scaleRoot must reference")]
        [TestCase("attackHigh", "missing the AttackHigh clip")]
        [TestCase("death", "missing the Death clip")]
        public void MissingSpumReferenceIsDiagnosedSpecifically(string field, string message)
        {
            var instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(GoblinPrefab));
            try
            {
                using var data = new SerializedObject(instance.GetComponent<CombatantVisual>());
                data.FindProperty(field).objectReferenceValue = null;
                data.ApplyModifiedPropertiesWithoutUndo();
                Assert.That(instance.GetComponent<CombatantView>().FindPrefabIssue(), Does.Contain(message));
            }
            finally { Object.DestroyImmediate(instance); }
        }

        [Test]
        public void SubstitutedClipAndMixedRepresentationsAreRejected()
        {
            var instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(GoblinPrefab));
            try
            {
                var visual = instance.GetComponent<CombatantVisual>();
                var view = instance.GetComponent<CombatantView>();
                using (var data = new SerializedObject(visual))
                {
                    data.FindProperty("attackLow").objectReferenceValue =
                        AssetDatabase.LoadAssetAtPath<AnimationClip>(UnitClips + "02_Attack/01_LongRangeAttack/1_Skill_Bow.anim");
                    data.ApplyModifiedPropertiesWithoutUndo();
                }
                Assert.That(view.FindPrefabIssue(), Does.Contain("does not contain the AttackLow clip"));
                instance.AddComponent<PixemSaveCharacter>();
                Assert.That(view.FindPrefabIssue(), Does.Contain("not both"));
            }
            finally { Object.DestroyImmediate(instance); }
        }

        private static CombatantCatalog Catalog() =>
            AssetDatabase.LoadAssetAtPath<CombatantCatalog>(CombatantDataImporter.AssetPath);

        private static GameObject Source(string name)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/SPUM/Resources/Units/{name}.prefab");
            Assert.That(source, Is.Not.Null, name);
            return source;
        }

        private static Sprite[] Sprites(GameObject prefab) => prefab.GetComponentsInChildren<SpriteRenderer>(true)
            .Where(renderer => renderer.sprite != null).Select(renderer => renderer.sprite).ToArray();
    }
}
