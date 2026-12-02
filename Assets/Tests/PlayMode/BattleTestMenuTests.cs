#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using ThrowingWorld.Core;
using ThrowingWorld.Unity;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ThrowingWorld.Tests
{
    public sealed class BattleTestMenuTests
    {
        [UnityTest]
        public IEnumerator RuntimeLoadoutControlsChangeButtonsAndProjectilesWithoutEditingAsset()
        {
            var source = UnityEditor.AssetDatabase.LoadAssetAtPath<CharacterSkillLoadout>(
                "Assets/Data/Generated/SampleCharacterSkillLoadout.asset");
            var original = UnityEditor.EditorJsonUtility.ToJson(source);
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Tests/BattleTest.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            var menu = Object.FindFirstObjectByType<BattleTestMenu>();
            var fields = menu.GetComponentsInChildren<Dropdown>(true).ToDictionary(d => d.name);
            var timeout = Time.realtimeSinceStartup + 10;
            while (fields["slotSkill1"].options.Count != source.Catalog.Skills.Count && Time.realtimeSinceStartup < timeout)
                yield return null;
            var session = Object.FindFirstObjectByType<BattleSessionInitializer>();
            var ui = Object.FindFirstObjectByType<UIManager>();
            var count = fields["slotCount"];
            Assert.That(count.value + 3, Is.EqualTo(source.SlotCount));
            var fifth = fields["slotSkill5"];
            var carrot = source.Catalog.Skills.ToList().FindIndex(skill => skill.Id == "SK_CARROT");
            count.value = 1;
            Assert.That(ui.GetComponentsInChildren<BattleSkillButton>(), Has.Length.EqualTo(4));
            count.value = 2;
            Assert.That(fifth.gameObject.activeInHierarchy);
            fifth.value = carrot;
            count.value = 0;
            Assert.That(fifth.gameObject.activeInHierarchy, Is.False);
            Assert.That(ui.GetComponentsInChildren<BattleSkillButton>(), Has.Length.EqualTo(3));
            count.value = 2;
            fields["maxHpLevel"].value = 1;
            Assert.That(ui.GetComponentsInChildren<BattleSkillButton>(), Has.Length.EqualTo(5));
            session.CharacterSkills.TickCooldowns(100, Time.frameCount + 1);
            Assert.That(ui.RequestSkillUse(5), Is.EqualTo(ThrowingWorld.Core.SkillUseResult.Success));
            Assert.That(Object.FindFirstObjectByType<BattleProjectile>().SkillId, Is.EqualTo("SK_CARROT"));
            Assert.That(UnityEditor.EditorJsonUtility.ToJson(source), Is.EqualTo(original));

            yield return SceneManager.LoadSceneAsync("Battle", LoadSceneMode.Single);
            yield return null;
            ui = Object.FindFirstObjectByType<UIManager>();
            Assert.That(ui.GetComponentsInChildren<BattleSkillButton>(), Has.Length.EqualTo(source.SlotCount));
            Assert.That(UnityEditor.EditorJsonUtility.ToJson(source), Is.EqualTo(original));
        }

        [UnityTest]
        public IEnumerator ChangingDropdownsReplacesCombatantsAndRebindsSkillUI()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Tests/BattleTest.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            var overlay = SceneManager.GetSceneByPath("Assets/Scenes/Tests/BattleTest.unity");
            Assert.That(overlay.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BattleSessionInitializer>(true)), Is.Empty);
            var timeout = Time.realtimeSinceStartup + 10f;
            var menu = Object.FindFirstObjectByType<BattleTestMenu>();
            while (menu.GetComponentInChildren<Dropdown>().options.Count != 1 && Time.realtimeSinceStartup < timeout)
                yield return null;
            var session = Object.FindFirstObjectByType<BattleSessionInitializer>();
            Assert.That(session.gameObject.scene.path, Is.EqualTo("Assets/Scenes/Battle.unity"));
            Assert.That(menu.gameObject.scene, Is.EqualTo(overlay));
            Assert.That(Object.FindObjectsByType<UnityEngine.EventSystems.EventSystem>(FindObjectsSortMode.None), Has.Length.EqualTo(1));
            var fields = menu.GetComponentsInChildren<Dropdown>().ToDictionary(d => d.name);
            var initial = session.Monster;
            Assert.That(fields["character"].options.Count, Is.EqualTo(1));
            Assert.That(fields["maxHpLevel"].options.Count, Is.EqualTo(5));
            Assert.That(fields["maxStaminaLevel"].options.Count, Is.EqualTo(5));
            Assert.That(fields["staminaRegenLevel"].options.Count, Is.EqualTo(5));
            Assert.That(initial.UnitId, Is.EqualTo("mon_gob_default"));
            var monster = fields["monster"];
            // 카탈로그의 SPUM 몬스터 9종, 기존 시트 외형의 레거시 미리보기 8개, 공성 골렘과 샌드웜 미리보기 2개입니다.
            Assert.That(monster.options.Count, Is.EqualTo(19));
            Assert.That(monster.options.Skip(9).Select(option => option.text), Is.EqualTo(new[]
            {
                "[Legacy] Goblin_1", "[Legacy] Kobold_1", "[Legacy] Bandit_1", "[Legacy] GoblinArcher_1",
                "[Legacy] KoboldArcher_1", "[Legacy] BanditArcher_1", "[Legacy] Troll_1", "[Legacy] DevilSL_1",
                "SiegeGolem_Preview", "Sandworm_Preview"
            }));
            monster.Show();
            yield return null;
            var list = menu.GetComponentInParent<Canvas>().GetComponentsInChildren<Toggle>()
                .First(t => t.name.StartsWith("Item 1:"));
            list.isOn = true;
            Assert.That(session.Monster.UnitId, Is.EqualTo("mon_kobold_default"));
            Assert.That(initial.gameObject.activeSelf, Is.False);
            Assert.That(fields["monsterLevel"].options.Select(option => option.text), Is.EqualTo(new[] { "1" }));
            Assert.That(session.Monster.State.MaxHp, Is.EqualTo(60));
            fields["maxHpLevel"].value = 0;
            fields["maxStaminaLevel"].value = 1;
            fields["staminaRegenLevel"].value = 2;
            Assert.That(session.Character.State.CurrentHp, Is.EqualTo(session.Character.State.MaxHp));
            Assert.That(session.Character.State.MaxHp, Is.EqualTo(50));
            Assert.That(session.Character.State.MaxStamina, Is.EqualTo(60));
            Assert.That(session.Character.State.StaminaRegenPerSec, Is.EqualTo(14));
            var hero = session.Character;
            Assert.That(menu.TryRestart(new CharacterStatLevels(1, 6, 3)), Is.False);
            StringAssert.Contains("max_stamina", GameObject.Find("Battle Test Input Error").GetComponent<Text>().text);
            Assert.That(session.Character, Is.SameAs(hero));
            fields["maxHpLevel"].value = 4;
            Assert.That(session.Character.State.MaxHp, Is.EqualTo(150));
            Assert.That(GameObject.Find("Battle Test Input Error").GetComponent<Text>().text, Is.Empty);
            monster.value = 7;
            Assert.That(session.Monster.UnitId, Is.EqualTo("mon_kinggob_default"));
            Assert.That(session.Monster.State.MaxHp, Is.EqualTo(100));
            session.CharacterSkills.TickCooldowns(100, Time.frameCount + 1);
            Assert.That(Object.FindFirstObjectByType<UIManager>().RequestSkillUse(1),
                Is.EqualTo(ThrowingWorld.Core.SkillUseResult.Success));
            var battle = session.gameObject.scene;
            // Keep an unrelated scene loaded so the test can observe both owned scenes unloading.
            var next = SceneManager.CreateScene("AfterBattleTest");
            SceneManager.SetActiveScene(next);
            yield return SceneManager.UnloadSceneAsync(overlay);
            timeout = Time.realtimeSinceStartup + 10f;
            while (battle.isLoaded && Time.realtimeSinceStartup < timeout) yield return null;
            Assert.That(battle.isLoaded, Is.False);
        }
    }
}
#endif
