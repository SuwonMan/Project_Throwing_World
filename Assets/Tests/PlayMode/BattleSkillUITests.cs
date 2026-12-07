#if UNITY_EDITOR
using System;
using System.Collections;
using Object = UnityEngine.Object;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ThrowingWorld.Core;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ThrowingWorld.Tests
{
    public sealed class BattleSkillUITests
    {
        private const string SamplePath = "Assets/Data/Generated/SampleCharacterSkillLoadout.asset";
        private const string SkillResourcePath = "Assets/Data/Generated/SkillResourceCatalog.asset";

        [UnityTest]
        public IEnumerator PreviewAndLiveSessionsLayOutThreeFourAndFiveSlots()
        {
            yield return SceneManager.LoadSceneAsync("Battle");
            yield return null;

            var session = Object.FindFirstObjectByType<BattleSessionInitializer>();
            var ui = Object.FindFirstObjectByType<UIManager>();
            var scaler = ui.GetComponent<CanvasScaler>();
            Assert.That(scaler.enabled, Is.False);
            var sample = AssetDatabase.LoadAssetAtPath<CharacterSkillLoadout>(SamplePath);
            Assert.That(sample, Is.Not.Null);
            Assert.That(session.CharacterSkills.IsRunning, Is.True);

            // 저장된 장착은 수동 테스트로 바뀔 수 있으므로 카탈로그만 빌리고 장착은 테스트에서 고정합니다.
            var loadout = Object.Instantiate(sample);
            SetSkills(loadout, "SK_RADISH", "SK_POTATO", "SK_RADISH", "SK_POTLID", "SK_CARROT");
            try
            {
                var expected = Enumerable.Range(1, 5).Select(loadout.GetSkillId).ToArray();
                foreach (var count in new[] { 4, 5, 3, 5 })
                {
                    session.Events.EndBattle();
                    SetCount(loadout, count);
                    Assert.That(Enumerable.Range(1, 5).Select(loadout.GetSkillId), Is.EqualTo(expected));
                    session.SetSkillLoadout(loadout);
                    session.Initialize("pc_hero", new CharacterStatLevels(1, 1, 1), 23, "mon_devilsl_default", 1);
                    yield return null;
                    AssertRow(ui, loadout, count);
                }

                var group = (RectTransform)GetButtons(ui)[0].transform.parent;
                var battleArea = (RectTransform)group.parent;
                Canvas.ForceUpdateCanvases();
                var corners = new Vector3[4];
                battleArea.GetWorldCorners(corners);
                var pixelRect = Camera.main.pixelRect;
                Assert.That(corners[0].x, Is.EqualTo(pixelRect.xMin).Within(0.01f));
                Assert.That(corners[0].y, Is.EqualTo(pixelRect.yMin).Within(0.01f));
                Assert.That(corners[2].x, Is.EqualTo(pixelRect.xMax).Within(0.01f));
                Assert.That(corners[2].y, Is.EqualTo(pixelRect.yMax).Within(0.01f));
                Assert.That(ui.GetComponent<Canvas>().scaleFactor, Is.EqualTo(pixelRect.height / 1080f).Within(0.001f));
                Assert.That(group.localScale, Is.EqualTo(Vector3.one));
            }
            finally
            {
                session.Events.EndBattle();
                Object.Destroy(loadout);
            }
        }

        [UnityTest]
        public IEnumerator InitialCooldownPausesAndRevealsClockwiseFromTwelve()
        {
            yield return SceneManager.LoadSceneAsync("Battle");
            yield return null;

            var session = Object.FindFirstObjectByType<BattleSessionInitializer>();
            var ui = Object.FindFirstObjectByType<UIManager>();
            var loadout = CreateLoadout(3f, out var catalog);
            var resources = ScriptableObject.CreateInstance<SkillResourceCatalog>();
            var texture = new Texture2D(15, 12) { filterMode = FilterMode.Point };
            var sprite = Sprite.Create(texture, new Rect(0f, 0f, 15f, 12f), new Vector2(0.5f, 0.5f));
            resources.SetImportedData(new[] { new SkillResourceEntry("A", "TEST", "", "", "", "", sprite) }, null);
            UseResources(ui, resources);
            try
            {
                Restart(session, loadout);
                var buttons = GetButtons(ui);
                var button = buttons[0];
                var cover = button.transform.Find("CooldownCover").GetComponent<Image>();
                var seconds = Label(button, "CooldownSeconds");
                var icon = SkillIcon(button);
                var iconPosition = icon.rectTransform.anchoredPosition;
                var iconSize = icon.rectTransform.rect.size;
                Assert.That(icon.sprite, Is.SameAs(sprite));
                // No silhouette record: the whole 15×12 frame is fitted, limited to the 4× pixel scale.
                Assert.That(iconSize.x, Is.EqualTo(60f).Within(0.001f));
                Assert.That(iconSize.y, Is.EqualTo(48f).Within(0.001f));
                Assert.That(iconPosition, Is.EqualTo(new Vector2(0f, 8f)));
                Assert.That(SkillIcon(buttons[1]).enabled, Is.False);
                Assert.That(Label(buttons[1], "SkillName").text, Is.EqualTo("냄비"));
                Assert.That(cover.type, Is.EqualTo(Image.Type.Filled));
                Assert.That(cover.fillMethod, Is.EqualTo(Image.FillMethod.Radial360));
                Assert.That(cover.sprite, Is.Not.Null);
                Assert.That(cover.fillAmount, Is.EqualTo(1f));
                Assert.That(seconds.text, Is.EqualTo("3"));
                Assert.That(button.interactable, Is.False);
                Assert.That(icon.enabled, Is.True);
                Assert.That(icon.transform.GetSiblingIndex(), Is.LessThan(cover.transform.GetSiblingIndex()));
                Assert.That(cover.transform.GetSiblingIndex(), Is.LessThan(seconds.transform.GetSiblingIndex()));
                Assert.That(buttons[1].interactable, Is.True);
                Assert.That(Label(buttons[1], "CooldownSeconds").enabled, Is.False);
                Assert.That(Label(button, "StaminaCost").text, Is.EqualTo("3"));

                session.SetPaused(true);
                Assert.That(buttons[1].interactable, Is.False);
                Assert.That(ui.RequestSkillUse(2), Is.EqualTo(SkillUseResult.BattleInactive));
                yield return new WaitForSecondsRealtime(0.1f);
                Assert.That(session.CharacterSkills.GetRemainingCooldown(1), Is.EqualTo(3f));

                session.SetPaused(false);
                session.CharacterSkills.TickCooldowns(0.75f, Time.frameCount + 1);
                session.SetPaused(true);
                Assert.That(cover.fillAmount, Is.EqualTo(0.75f).Within(0.001f));
                Canvas.ForceUpdateCanvases();
                var mesh = cover.canvasRenderer.GetMesh();
                Assert.That(mesh, Is.Not.Null);
                Assert.That(MeshCovers(mesh, new Vector2(58, 58)), Is.False);
                Assert.That(MeshCovers(mesh, new Vector2(58, -58)), Is.True);
                Assert.That(MeshCovers(mesh, new Vector2(-58, 58)), Is.True);

                session.SetPaused(false);
                session.CharacterSkills.TickCooldowns(2.05f, Time.frameCount + 1);
                session.SetPaused(true);
                Assert.That(seconds.text, Is.EqualTo("1"));
                Assert.That(seconds.enabled && cover.enabled, Is.True);
                Assert.That(icon.enabled, Is.True);
                session.SetPaused(false);
                yield return new WaitForSeconds(0.25f);
                Assert.That(button.interactable && icon.enabled, Is.True);
                Assert.That(icon.sprite, Is.SameAs(sprite));
                Assert.That(icon.rectTransform.anchoredPosition, Is.EqualTo(iconPosition));
                Assert.That(icon.rectTransform.rect.size, Is.EqualTo(iconSize));
                Assert.That(cover.enabled || seconds.enabled, Is.False);
            }
            finally
            {
                session.Events.EndBattle();
                Object.Destroy(loadout);
                Object.Destroy(catalog);
                Object.Destroy(resources);
                Object.Destroy(sprite);
                Object.Destroy(texture);
            }
        }

        [UnityTest]
        public IEnumerator UnusableIconsShowTheNameOrId()
        {
            yield return SceneManager.LoadSceneAsync("Battle");
            yield return null;

            var session = Object.FindFirstObjectByType<BattleSessionInitializer>();
            var ui = Object.FindFirstObjectByType<UIManager>();
            var loadout = CreateLoadout(0f, out var catalog);
            catalog.SetImportedData(new[]
            {
                new SkillDefinition("A", "당근", 1, 1, 1, 0f, 0f, "PR_CARROT"),
                new SkillDefinition("B", "냄비", 1, 1, 2, 0f, 0f, "PR_COOKINGPOT"),
                new SkillDefinition("C", "나무", 1, 1, 3, 0f, 0f, "PR_WOODLOG")
            });
            var texture = new Texture2D(15, 12);
            var sprite = Sprite.Create(texture, new Rect(0f, 0f, 15f, 12f), new Vector2(0.5f, 0.5f));
            var fallback = Sprite.Create(texture, new Rect(0f, 0f, 15f, 12f), new Vector2(0.5f, 0.5f));
            var resources = ScriptableObject.CreateInstance<SkillResourceCatalog>();
            // A is fully transparent, B has no resource and C points at the projectile fallback.
            resources.SetImportedData(new[] { Entry("A", sprite), Entry("C", fallback) }, fallback,
                new[] { new SkillSpriteSilhouette(sprite, Rect.zero) });
            UseResources(ui, resources);
            try
            {
                Restart(session, loadout);
                var buttons = GetButtons(ui);
                var names = new[] { "당근", "냄비", "나무" };
                for (var i = 0; i < names.Length; i++)
                {
                    Assert.That(SkillIcon(buttons[i]).enabled, Is.False, names[i]);
                    Assert.That(SkillIcon(buttons[i]).sprite, Is.Null, names[i]);
                    var label = Label(buttons[i], "SkillName");
                    Assert.That(label.enabled, Is.True, names[i]);
                    Assert.That(label.text, Is.EqualTo(names[i]));
                }

                // Loadout validation rejects an empty name, so bind that definition to a button directly.
                var view = buttons[2].GetComponent<BattleSkillButton>();
                var bindIcon = typeof(BattleSkillButton).GetMethod("BindIcon",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var presentation = new SerializedObject(ui).FindProperty("presentation").objectReferenceValue;
                bindIcon.Invoke(view, new object[]
                    { new SkillDefinition("C", "", 1, 1, 3, 0f, 0f), null, null, presentation });
                Assert.That(Label(buttons[2], "SkillName").text, Is.EqualTo("C"));
            }
            finally
            {
                session.Events.EndBattle();
                Object.Destroy(loadout);
                Object.Destroy(catalog);
                Object.Destroy(resources);
                Object.Destroy(sprite);
                Object.Destroy(fallback);
                Object.Destroy(texture);
            }
        }

        [UnityTest]
        public IEnumerator DuplicateSlotsShareTheIconAndModesDoNotKeepEachOthersLayout()
        {
            yield return SceneManager.LoadSceneAsync("Battle");
            yield return null;

            var session = Object.FindFirstObjectByType<BattleSessionInitializer>();
            var ui = Object.FindFirstObjectByType<UIManager>();
            var loadout = CreateLoadout(3f, out var catalog);
            var loadoutData = new SerializedObject(loadout);
            loadoutData.FindProperty("skillIds").GetArrayElementAtIndex(1).stringValue = "A";
            loadoutData.ApplyModifiedPropertiesWithoutUndo();
            var texture = new Texture2D(15, 12);
            var sprite = Sprite.Create(texture, new Rect(0f, 0f, 15f, 12f), new Vector2(0.5f, 0.5f));
            var resources = ScriptableObject.CreateInstance<SkillResourceCatalog>();
            // A 6×3 silhouette in the lower left of the 15×12 frame.
            resources.SetImportedData(new[] { Entry("A", sprite) }, null,
                new[] { new SkillSpriteSilhouette(sprite, new Rect(0f, 0f, 0.4f, 0.25f)) });
            UseResources(ui, resources);
            var fitted = new SerializedObject(ui).FindProperty("presentation").objectReferenceValue;
            var pixelArt = Object.Instantiate((BattlePresentation)fitted);
            var pixelData = new SerializedObject(pixelArt);
            pixelData.FindProperty("fitSkillIcons").boolValue = false;
            pixelData.ApplyModifiedPropertiesWithoutUndo();
            try
            {
                Restart(session, loadout);
                var buttons = GetButtons(ui);
                foreach (var button in new[] { buttons[0], buttons[1] })
                {
                    var icon = SkillIcon(button);
                    Assert.That(icon.sprite, Is.SameAs(sprite));
                    // The small silhouette is limited to 4× and moved to the center of the icon area.
                    Assert.That(icon.rectTransform.rect.size.x, Is.EqualTo(60f).Within(0.001f));
                    Assert.That(icon.rectTransform.rect.size.y, Is.EqualTo(48f).Within(0.001f));
                    Assert.That(icon.rectTransform.anchoredPosition.x, Is.EqualTo(18f).Within(0.001f));
                    Assert.That(icon.rectTransform.anchoredPosition.y, Is.EqualTo(26f).Within(0.001f));
                }

                session.CharacterSkills.TickCooldowns(3f, Time.frameCount + 1);
                Assert.That(ui.RequestSkillUse(1), Is.EqualTo(SkillUseResult.Success));
                Assert.That(session.CharacterSkills.GetRemainingCooldown(1), Is.GreaterThan(0f));
                Assert.That(session.CharacterSkills.GetRemainingCooldown(2), Is.Zero);
                Assert.That(Label(buttons[0], "CooldownSeconds").enabled, Is.True);
                Assert.That(Label(buttons[1], "CooldownSeconds").enabled, Is.False);

                SetPresentation(ui, pixelArt);
                Restart(session, loadout);
                var pixelIcon = SkillIcon(GetButtons(ui)[0]);
                Assert.That(pixelIcon.rectTransform.rect.size, Is.EqualTo(new Vector2(60f, 48f)));
                Assert.That(pixelIcon.rectTransform.anchoredPosition, Is.EqualTo(Vector2.zero));
            }
            finally
            {
                session.Events.EndBattle();
                SetPresentation(ui, fitted);
                Object.Destroy(loadout);
                Object.Destroy(catalog);
                Object.Destroy(resources);
                Object.Destroy(pixelArt);
                Object.Destroy(sprite);
                Object.Destroy(texture);
            }
        }

        [UnityTest]
        public IEnumerator MouseAndTouchUseTheSceneButtonsAndRestartDoesNotDuplicateRequests()
        {
            yield return SceneManager.LoadSceneAsync("Battle");
            yield return null;

            var session = Object.FindFirstObjectByType<BattleSessionInitializer>();
            var ui = Object.FindFirstObjectByType<UIManager>();
            var loadout = CreateLoadout(3f, out var catalog);
            var backgroundBehavior = InputSystem.settings.backgroundBehavior;
            var editorInputBehavior = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            var mouse = InputSystem.AddDevice<Mouse>();
            var touch = InputSystem.AddDevice<Touchscreen>();
            var timeScale = Time.timeScale;
            try
            {
                // Keep the fixed clock still while testing individual input results across rendered frames.
                Time.timeScale = 0f;
                Restart(session, loadout);
                var buttons = GetButtons(ui);
                var hero = session.Character.State;
                var monster = session.Monster.State;
                var initialMonsterStamina = monster.CurrentStamina;
                Assert.That(hero.TrySpendStamina(hero.CurrentStamina - 5f), Is.True);
                session.CharacterSkills.TickCooldowns(3f, Time.frameCount + 1);
                session.SetPaused(false);
                yield return Click(mouse, buttons[0]);
                Assert.That(hero.CurrentStamina, Is.EqualTo(5f - 2.6f));
                Assert.That(Object.FindObjectsByType<BattleProjectile>(FindObjectsSortMode.None), Has.Length.EqualTo(1));
                Assert.That(monster.CurrentStamina, Is.EqualTo(initialMonsterStamina));
                Assert.That(session.CharacterSkills.GetRemainingCooldown(1), Is.GreaterThan(0f));
                Assert.That(buttons[0].interactable, Is.False);

                var cost = Label(buttons[1], "StaminaCost");
                var normal = cost.color;
                var icon = SkillIcon(buttons[1]);
                var iconColor = icon.color;
                yield return Tap(touch, buttons[1], 1);
                Assert.That(hero.CurrentStamina, Is.EqualTo(5f - 2.6f));
                Assert.That(Object.FindObjectsByType<BattleProjectile>(FindObjectsSortMode.None), Has.Length.EqualTo(1));
                Assert.That(session.CharacterSkills.GetRemainingCooldown(2), Is.Zero);
                Assert.That(buttons[1].interactable, Is.True);
                Assert.That(cost.color, Is.Not.EqualTo(normal));
                Assert.That(icon.color, Is.EqualTo(iconColor));
                yield return new WaitForSecondsRealtime(0.25f);
                Assert.That(cost.color, Is.EqualTo(normal));
                yield return Tap(touch, buttons[1], 2);
                Assert.That(cost.color, Is.Not.EqualTo(normal));

                var oldButton = buttons[1];
                var oldSkills = session.CharacterSkills;
                Restart(session, loadout);
                buttons = GetButtons(ui);
                hero = session.Character.State;
                Assert.That(oldButton.gameObject.activeSelf, Is.False);
                Assert.That(Object.FindObjectsByType<BattleProjectile>(FindObjectsSortMode.None), Is.Empty);
                Assert.That(oldSkills.TryUseSkill(2, Time.frameCount), Is.EqualTo(SkillUseResult.BattleInactive));
                Assert.That(session.CharacterSkills.GetRemainingCooldown(1), Is.EqualTo(3f));
                oldButton.onClick.Invoke();
                Assert.That(hero.CurrentStamina, Is.EqualTo(hero.MaxStamina));
                yield return Click(mouse, buttons[1]);
                Assert.That(hero.CurrentStamina, Is.EqualTo(hero.MaxStamina - 2.6f));

                session.Events.PublishDeath(session.Character.UnitId);
                Assert.That(buttons[1].interactable, Is.False);
                Assert.That(ui.RequestSkillUse(2), Is.EqualTo(SkillUseResult.OwnerDead));
            }
            finally
            {
                session.Events.EndBattle();
                InputSystem.RemoveDevice(mouse);
                InputSystem.RemoveDevice(touch);
                Time.timeScale = timeScale;
                InputSystem.settings.backgroundBehavior = backgroundBehavior;
                InputSystem.settings.editorInputBehaviorInPlayMode = editorInputBehavior;
                Object.Destroy(loadout);
                Object.Destroy(catalog);
            }
        }

        [UnityTest]
        public IEnumerator ResourcePanelsBindBothSidesAndOnlyRefreshTheChangedBars()
        {
            yield return SceneManager.LoadSceneAsync("Battle");
            yield return null;

            var session = Object.FindFirstObjectByType<BattleSessionInitializer>();
            var ui = Object.FindFirstObjectByType<UIManager>();
            var panels = ui.GetComponentsInChildren<CombatantResourceUI>();
            var characterPanel = panels.Single(panel => panel.name == "CharacterResources");
            var monsterPanel = panels.Single(panel => panel.name == "MonsterResources");

            AssertPanel(characterPanel, new Vector2(0f, 1f), 76f);
            AssertPanel(monsterPanel, new Vector2(1f, 1f), -76f);
            Assert.That(characterPanel.transform.parent, Is.SameAs(monsterPanel.transform.parent));
            Assert.That(characterPanel.transform.parent.name, Is.EqualTo("SafeArea"));
            AssertBars(characterPanel, monsterPanel, 50f, 50f);

            var loadout = CreateLoadout(0f, out var catalog);
            try
            {
                Restart(session, loadout);
                var hero = session.Character.State;
                var monster = session.Monster.State;
                AssertBars(characterPanel, monsterPanel, 23f, 50f);

                // Verify the fill geometry as well as fillAmount, including the fill's left origin.
                var fill = characterPanel.transform.Find("HP/Fill").GetComponent<Image>();
                var mesh = fill.canvasRenderer.GetMesh();
                var pixelRect = fill.GetPixelAdjustedRect();
                Assert.That(mesh.vertices.Min(vertex => vertex.x), Is.EqualTo(pixelRect.xMin).Within(0.1f));
                Assert.That(mesh.vertices.Max(vertex => vertex.x),
                    Is.EqualTo(pixelRect.xMin + pixelRect.width * 23f / 50f).Within(0.1f));

                Assert.That(hero.TrySpendStamina(hero.CurrentStamina - 3f), Is.True);
                Assert.That(hero.TrySpendStamina(0.4f), Is.True);
                Assert.That(hero.CurrentStamina, Is.EqualTo(2.6f));
                AssertBars(characterPanel, monsterPanel, 23f, 2.6f);
                var button = GetButtons(ui)[1];
                Assert.That(Label(button, "StaminaCost").text, Is.EqualTo("3"));
                button.onClick.Invoke();
                Assert.That(hero.CurrentStamina, Is.Zero);
                AssertBars(characterPanel, monsterPanel, 23f, 0f);

                Assert.That(ui.RequestSkillUse(2), Is.EqualTo(SkillUseResult.InsufficientStamina));
                AssertBars(characterPanel, monsterPanel, 23f, 0f);

                characterPanel.gameObject.SetActive(false);
                hero.SetCurrentHp(19.5f);
                AssertBar(characterPanel, "HP", 23f, 50f);
                characterPanel.gameObject.SetActive(true);
                AssertBar(characterPanel, "HP", 19.5f, 50f);
                AssertBar(monsterPanel, "HP", 80f, 80f);
                monster.SetCurrentHp(40f);
                AssertBar(monsterPanel, "HP", 40f, 80f);
                AssertBar(characterPanel, "HP", 19.5f, 50f);

                session.Events.EndBattle();
                Assert.That(characterPanel.gameObject.activeSelf || monsterPanel.gameObject.activeSelf, Is.False);
                hero.SetCurrentHp(17f);
                AssertBar(characterPanel, "HP", 19.5f, 50f);
                Restart(session, loadout);
                hero.SetCurrentHp(7f);
                monster.SetCurrentHp(10f);
                Assert.That(monster.TrySpendStamina(10f), Is.True);
                AssertBars(characterPanel, monsterPanel, 23f, 50f);
            }
            finally
            {
                session.Events.EndBattle();
                Object.Destroy(loadout);
                Object.Destroy(catalog);
            }
        }

        [UnityTest]
        public IEnumerator NameLabelsFollowTheAssignedCombatantsAcrossBattles()
        {
            yield return SceneManager.LoadSceneAsync("Battle");
            yield return null;

            var session = Object.FindFirstObjectByType<BattleSessionInitializer>();
            var ui = Object.FindFirstObjectByType<UIManager>();
            var panels = ui.GetComponentsInChildren<CombatantResourceUI>();
            var characterPanel = panels.Single(panel => panel.name == "CharacterResources");
            var monsterPanel = panels.Single(panel => panel.name == "MonsterResources");
            var combatants = AssetDatabase.LoadAssetAtPath<CombatantCatalog>("Assets/Data/Generated/CombatantCatalog.asset");
            var heroName = combatants.Characters.Single(entry => entry.Id == "pc_hero").DisplayName;
            var characterLabel = characterPanel.transform.Find("Name").GetComponent<Text>();
            var monsterLabel = monsterPanel.transform.Find("Name").GetComponent<Text>();
            try
            {
                foreach (var monster in combatants.Monsters)
                {
                    session.Events.EndBattle();
                    Assert.That(characterLabel.text, Is.Empty);
                    Assert.That(monsterLabel.text, Is.Empty);

                    int level = combatants.MonsterLevels.First(row => row.Id == monster.Id).Level;
                    session.Initialize("pc_hero", new CharacterStatLevels(1, 1, 1), 23, monster.Id, level);
                    Canvas.ForceUpdateCanvases();
                    Assert.That(session.Monster.UnitId, Is.EqualTo(monster.Id));
                    Assert.That(monster.DisplayName, Is.Not.Empty);
                    AssertName(characterLabel, heroName);
                    AssertName(monsterLabel, monster.DisplayName);
                }

                // 표시 이름이 비어 있으면 이전 이름을 남기지 않습니다.
                foreach (var empty in new[] { "", null })
                {
                    monsterPanel.Bind(session.Monster.State, "이전 이름");
                    monsterPanel.Bind(session.Monster.State, empty);
                    Assert.That(monsterLabel.text, Is.Empty);
                }
            }
            finally
            {
                session.Events.EndBattle();
            }
        }

        private static void AssertName(Text label, string expected)
        {
            Assert.That(label.text, Is.EqualTo(expected));
            Assert.That(label.fontSize, Is.EqualTo(40));
            Assert.That(label.resizeTextForBestFit, Is.False);
            Assert.That(label.alignment, Is.EqualTo(TextAnchor.MiddleLeft));
            Assert.That(label.font,
                Is.SameAs(AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/PFStardust-ExtraBold.ttf")));
            Assert.That(label.color, Is.EqualTo(Color.black));

            var rect = label.rectTransform;
            var panel = (RectTransform)rect.parent;
            Assert.That(rect.rect.size, Is.EqualTo(new Vector2(panel.rect.width, 56f)));
            Assert.That(panel.InverseTransformPoint(rect.TransformPoint(new Vector3(0f, rect.rect.yMin))).y,
                Is.EqualTo(panel.rect.yMax).Within(0.01f));

            foreach (var character in expected.Where(character => !char.IsWhiteSpace(character)))
                Assert.That(label.font.HasCharacter(character), Is.True, $"'{label.font.name}' lacks '{character}'.");

            var settings = label.GetGenerationSettings(rect.rect.size);
            settings.scaleFactor = 1f;
            using var generator = new TextGenerator();
            Assert.That(generator.Populate(expected, settings), Is.True);
            var left = generator.verts.Min(vertex => vertex.position.x);
            Assert.That(left, Is.EqualTo(rect.rect.xMin).Within(6f), $"'{expected}' does not start at the left edge.");
            Assert.That(generator.verts.Max(vertex => vertex.position.x), Is.LessThanOrEqualTo(rect.rect.xMax));
        }

        [UnityTest]
        public IEnumerator BothSidesRecoverOnFixedStepsAndKeepProgressThroughPause()
        {
            yield return SceneManager.LoadSceneAsync("Battle");
            yield return null;

            var session = Object.FindFirstObjectByType<BattleSessionInitializer>();
            var ui = Object.FindFirstObjectByType<UIManager>();
            var panels = ui.GetComponentsInChildren<CombatantResourceUI>();
            var characterPanel = panels.Single(panel => panel.name == "CharacterResources");
            var monsterPanel = panels.Single(panel => panel.name == "MonsterResources");
            var loadout = CreateLoadout(0f, out var catalog);
            var fixedDeltaTime = Time.fixedDeltaTime;
            try
            {
                Time.fixedDeltaTime = 0.05f;
                Restart(session, loadout);
                var hero = session.Character.State;
                var monster = session.Monster.State;
                Assert.That(hero.StaminaRegenPerSec, Is.EqualTo(10f));
                Assert.That(monster.StaminaRegenPerSec, Is.EqualTo(10f));
                Assert.That(ui.RequestSkillUse(2), Is.EqualTo(SkillUseResult.Success));
                Assert.That(monster.TrySpendStamina(4f), Is.True);
                yield return new WaitForFixedUpdate();
                AssertBar(characterPanel, "Stamina", 47.4f, 50f);
                AssertBar(monsterPanel, "Stamina", 46f, 50f);

                session.SetPaused(true);
                for (var i = 0; i < 4; i++) yield return new WaitForFixedUpdate();
                Assert.That(hero.CurrentStamina, Is.EqualTo(47.4f).Within(0.0001f));
                Assert.That(monster.CurrentStamina, Is.EqualTo(46f));

                session.SetPaused(false);
                yield return new WaitForFixedUpdate();
                AssertBar(characterPanel, "Stamina", 48.4f, 50f);
                AssertBar(monsterPanel, "Stamina", 47f, 50f);
                yield return new WaitForFixedUpdate();
                yield return new WaitForFixedUpdate();
                AssertBar(characterPanel, "Stamina", 49.4f, 50f);
                AssertBar(monsterPanel, "Stamina", 48f, 50f);
                AssertBar(characterPanel, "HP", 23f, 50f);
                AssertBar(monsterPanel, "HP", 80f, 80f);

                session.Events.PublishDeath(session.Monster.UnitId);
                session.SetPaused(true);
                session.SetPaused(false);
                for (var i = 0; i < 4; i++) yield return new WaitForFixedUpdate();
                AssertBar(characterPanel, "Stamina", 49.4f, 50f);
                AssertBar(monsterPanel, "Stamina", 48f, 50f);

                Restart(session, loadout);
                AssertBars(characterPanel, monsterPanel, 23f, 50f);
                for (var i = 0; i < 3; i++) yield return new WaitForFixedUpdate();
                Assert.That(session.Character.State.TrySpendStamina(1f), Is.True);
                yield return new WaitForFixedUpdate();
                AssertBar(characterPanel, "Stamina", 49f, 50f);
                yield return new WaitForFixedUpdate();
                AssertBar(characterPanel, "Stamina", 50f, 50f);

                var endedHero = session.Character.State;
                Assert.That(endedHero.TrySpendStamina(1f), Is.True);
                session.Events.EndBattle();
                yield return new WaitForFixedUpdate();
                yield return new WaitForFixedUpdate();
                Assert.That(endedHero.CurrentStamina, Is.EqualTo(49f));
                Assert.That(hero.CurrentStamina, Is.EqualTo(49.4f).Within(0.0001f));
                Assert.That(monster.CurrentStamina, Is.EqualTo(48f));
            }
            finally
            {
                Time.fixedDeltaTime = fixedDeltaTime;
                session.Events.EndBattle();
                Object.Destroy(loadout);
                Object.Destroy(catalog);
            }
        }

        [UnityTest]
        public IEnumerator InvalidLoadoutReportsSlotIdsAndKeepsInputClosed()
        {
            yield return SceneManager.LoadSceneAsync("Battle");
            yield return null;

            var session = Object.FindFirstObjectByType<BattleSessionInitializer>();
            var ui = Object.FindFirstObjectByType<UIManager>();
            var loadout = CreateLoadout(0f, out var catalog);
            try
            {
                var data = new SerializedObject(loadout);
                var ids = data.FindProperty("skillIds");
                ids.GetArrayElementAtIndex(0).stringValue = "";
                ids.GetArrayElementAtIndex(1).stringValue = "unknown-skill";
                data.ApplyModifiedPropertiesWithoutUndo();

                session.Events.EndBattle();
                session.SetSkillLoadout(loadout);
                var error = Assert.Throws<InvalidOperationException>(() =>
                    session.Initialize("pc_hero", new CharacterStatLevels(1, 1, 1), 23, "mon_devilsl_default", 1));
                Assert.That(error.Message, Does.Contain("Slot 1 (skill_id '')"));
                Assert.That(error.Message, Does.Contain("Slot 2 (skill_id 'unknown-skill')"));
                Assert.That(GetButtons(ui), Is.Empty);
                Assert.That(ui.RequestSkillUse(2), Is.EqualTo(SkillUseResult.BattleInactive));
            }
            finally
            {
                session.Events.EndBattle();
                Object.Destroy(loadout);
                Object.Destroy(catalog);
            }
        }

        private static void AssertPanel(CombatantResourceUI panel, Vector2 corner, float x)
        {
            var rect = (RectTransform)panel.transform;
            Assert.That(rect.anchorMin, Is.EqualTo(corner));
            Assert.That(rect.anchorMax, Is.EqualTo(corner));
            Assert.That(rect.pivot, Is.EqualTo(corner));
            Assert.That(rect.anchoredPosition, Is.EqualTo(new Vector2(x, -194f)));
            Assert.That(((RectTransform)rect.Find("HP")).anchoredPosition.y, Is.Zero);
            Assert.That(((RectTransform)rect.Find("Stamina")).anchoredPosition.y, Is.EqualTo(-40f));
            Assert.That(panel.GetComponentsInChildren<Graphic>(), Has.Length.EqualTo(8), "Seven original graphics plus the shared bar frame.");
            Assert.That(panel.GetComponentsInChildren<Graphic>().All(graphic => !graphic.raycastTarget), Is.True);

            Canvas.ForceUpdateCanvases();
            foreach (var barName in new[] { "HP", "Stamina" })
            {
                var bar = (RectTransform)rect.Find(barName);
                Assert.That(bar.rect.size, Is.EqualTo(new Vector2(428f, 26f)));
                var label = bar.Find("Value").GetComponent<Text>();
                Assert.That(label.alignment, Is.EqualTo(TextAnchor.MiddleCenter));
                Assert.That(label.rectTransform.anchoredPosition, Is.EqualTo(Vector2.zero));
                foreach (var scale in new[] { 0.5f, 1f })
                {
                    var settings = label.GetGenerationSettings(label.rectTransform.rect.size);
                    settings.scaleFactor = scale;
                    using var generator = new TextGenerator();
                    generator.Populate(label.text, settings);
                    Assert.That(generator.vertexCount, Is.GreaterThan(0),
                        $"{panel.name}/{barName} value has no rendered glyphs at scale {scale}.");
                }
                var events = EventSystem.current;
                var hits = new List<RaycastResult>();
                var point = RectTransformUtility.WorldToScreenPoint(null, bar.TransformPoint(bar.rect.center));
                events.RaycastAll(new PointerEventData(events) { position = point }, hits);
                Assert.That(hits.Any(hit => hit.gameObject.transform.IsChildOf(rect)), Is.False);
            }
        }

        private static void AssertBars(CombatantResourceUI character, CombatantResourceUI monster, float hp, float stamina)
        {
            AssertBar(character, "HP", hp, 50f);
            AssertBar(character, "Stamina", stamina, 50f);
            AssertBar(monster, "HP", 80f, 80f);
            AssertBar(monster, "Stamina", 50f, 50f);
        }

        private static void AssertBar(CombatantResourceUI panel, string name, float current, float maximum)
        {
            var bar = panel.transform.Find(name);
            var fill = bar.Find("Fill").GetComponent<Image>();
            var text = bar.Find("Value").GetComponent<Text>();
            Assert.That(fill.type, Is.EqualTo(Image.Type.Filled));
            Assert.That(fill.fillMethod, Is.EqualTo(Image.FillMethod.Horizontal));
            Assert.That(fill.fillOrigin, Is.EqualTo((int)Image.OriginHorizontal.Left));
            Assert.That(fill.fillAmount, Is.EqualTo(current / maximum).Within(0.0001f));
            Assert.That(text.text, Is.EqualTo(
                $"{Math.Round(current, MidpointRounding.AwayFromZero):0} / {maximum:0}"));
        }

        private static void AssertRow(UIManager ui, CharacterSkillLoadout loadout, int count)
        {
            Canvas.ForceUpdateCanvases();
            var buttons = GetButtons(ui);
            var resources = AssetDatabase.LoadAssetAtPath<SkillResourceCatalog>(SkillResourcePath);
            Assert.That(resources, Is.Not.Null);
            Assert.That(buttons.Length, Is.EqualTo(count));
            var group = (RectTransform)buttons[0].transform.parent;
            Assert.That(group.rect.width, Is.EqualTo(192f * count + 32f * (count - 1)));
            Assert.That(group.anchorMin, Is.EqualTo(new Vector2(0.5f, 0f)));
            Assert.That(group.anchoredPosition.y, Is.EqualTo(32f));
            for (var i = 0; i < count; i++)
            {
                var button = (RectTransform)buttons[i].transform;
                Assert.That(button.rect.size, Is.EqualTo(Vector2.one * 192f));
                Assert.That(button.anchoredPosition.x + 960f - 96f,
                    Is.EqualTo(640f - (count - 3) * 112f + i * 224f).Within(0.01f));
                Assert.That(1080f - (button.anchoredPosition.y + group.anchoredPosition.y + button.rect.height),
                    Is.EqualTo(856f));
                var skillId = loadout.GetSkillId(i + 1);
                Assert.That(loadout.Catalog.TryGetSkill(skillId, out var skill), Is.True);
                Assert.That(resources.TryGetResource(skillId, out var resource), Is.True, skillId);
                Assert.That(resource.ProjectileSprite, Is.Not.Null, skillId);
                AssertFittedIcon(buttons[i], resources, resource.ProjectileSprite);
                Assert.That(Label(buttons[i], "SkillName").enabled, Is.False, skillId);
                var lane = Label(buttons[i], "Lane");
                Assert.That(lane.text, Is.EqualTo(new[] { "↑", "↗", "→" }[skill.LaneId - 1]));
                Assert.That(lane.font.HasCharacter(lane.text[0]), Is.True);
                Assert.That(lane.canvasRenderer.GetMesh().vertexCount, Is.GreaterThan(0));
                Assert.That(lane.font, Is.SameAs(GameFont.Current));
                Assert.That(lane.rectTransform.anchoredPosition, Is.EqualTo(new Vector2(-64f, 64f)));
                Assert.That(lane.rectTransform.rect.size, Is.EqualTo(new Vector2(32f, 40f)));
                Assert.That(lane.horizontalOverflow, Is.EqualTo(HorizontalWrapMode.Overflow));
                Assert.That(lane.preferredWidth, Is.LessThanOrEqualTo(32f), lane.text);
                Assert.That(Label(buttons[i], "StaminaCost").canvasRenderer.GetMesh().vertexCount, Is.GreaterThan(0));
                Assert.That(Label(buttons[i], "SlotNumber").text, Is.EqualTo((i + 1).ToString()));
            }
        }

        private static void AssertFittedIcon(Button button, SkillResourceCatalog resources, Sprite sprite)
        {
            var icon = SkillIcon(button);
            Assert.That(icon.enabled, Is.True, sprite.name);
            Assert.That(icon.sprite, Is.SameAs(sprite));
            Assert.That(icon.type, Is.EqualTo(Image.Type.Simple));
            Assert.That(icon.preserveAspect, Is.True);
            Assert.That(icon.raycastTarget, Is.False);
            Assert.That(resources.TryGetSilhouette(sprite, out var silhouette), Is.True, sprite.name);
            Assert.That(silhouette.IsTransparent, Is.False, sprite.name);

            var size = icon.rectTransform.rect.size;
            Assert.That(size.x / size.y, Is.EqualTo(sprite.rect.width / sprite.rect.height).Within(0.001f));
            var shownSize = Vector2.Scale(size, silhouette.Area.size);
            var center = icon.rectTransform.anchoredPosition +
                Vector2.Scale(silhouette.Area.center - Vector2.one * 0.5f, size);
            Assert.That(center.x, Is.EqualTo(0f).Within(0.51f), sprite.name);
            Assert.That(center.y, Is.EqualTo(8f + Mathf.Max(0f, shownSize.y - 104f) / 2f).Within(1.01f), sprite.name);
            Assert.That(size.x / sprite.rect.width, Is.EqualTo(3f).Or.EqualTo(4f), sprite.name);
            // Rounding may exceed the 112×104 area by at most half a scale step.
            Assert.That(shownSize.x, Is.LessThanOrEqualTo(136f), sprite.name);
            Assert.That(shownSize.y, Is.LessThanOrEqualTo(126f), sprite.name);

            var opaque = OpaquePixels(icon, sprite);
            foreach (var name in new[] { "Lane", "StaminaCost", "SlotNumber" })
            {
                var label = Label(button, name).rectTransform;
                // The icon reaches into the label rectangles, so compare the drawn glyphs.
                var glyph = Label(button, name).canvasRenderer.GetMesh().bounds;
                var bounds = new Rect(label.anchoredPosition + (Vector2)glyph.min, glyph.size);
                // Touching edges are allowed, including float error at a shared edge.
                bounds.xMin += 0.01f;
                bounds.xMax -= 0.01f;
                bounds.yMin += 0.01f;
                bounds.yMax -= 0.01f;
                Assert.That(opaque.Exists(pixel => pixel.Overlaps(bounds)), Is.False, $"{sprite.name} overlaps {name}");
            }
        }

        // 프레임의 투명한 모서리는 글자를 가리지 않으므로, 실제로 보이는 원본 픽셀의 화면 영역만 비교합니다.
        private static List<Rect> OpaquePixels(Image icon, Sprite sprite)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                Assert.That(texture.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(sprite))), Is.True, sprite.name);
                var size = icon.rectTransform.rect.size;
                var step = new Vector2(size.x / texture.width, size.y / texture.height);
                var origin = icon.rectTransform.anchoredPosition - size / 2f;
                var pixels = texture.GetPixels32();
                var result = new List<Rect>();
                for (var i = 0; i < pixels.Length; i++)
                    if (pixels[i].a > 8)
                        result.Add(new Rect(origin + Vector2.Scale(new Vector2(i % texture.width, i / texture.width), step), step));
                return result;
            }
            finally
            {
                Object.DestroyImmediate(texture);
            }
        }

        private static SkillResourceEntry Entry(string skillId, Sprite sprite) =>
            new(skillId, "TEST", "", "", "", "", sprite);

        private static void UseResources(UIManager ui, SkillResourceCatalog resources)
        {
            var data = new SerializedObject(ui.GetComponentInChildren<CharacterSkillUI>(true));
            data.FindProperty("skillResourceCatalog").objectReferenceValue = resources;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetPresentation(UIManager ui, Object presentation)
        {
            var data = new SerializedObject(ui);
            data.FindProperty("presentation").objectReferenceValue = presentation;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static CharacterSkillLoadout CreateLoadout(float cooldown, out SkillCatalog catalog)
        {
            catalog = ScriptableObject.CreateInstance<SkillCatalog>();
            catalog.SetImportedData(new[]
            {
                new SkillDefinition("A", "당근", 1, 1, 1, cooldown, 2.6f, "PR_CARROT"),
                new SkillDefinition("B", "냄비", 1, 1, 2, 0f, 2.6f, "PR_COOKINGPOT"),
                new SkillDefinition("C", "나무", 1, 1, 3, 0f, 0f, "PR_WOODLOG")
            });
            var loadout = ScriptableObject.CreateInstance<CharacterSkillLoadout>();
            var data = new SerializedObject(loadout);
            data.FindProperty("catalog").objectReferenceValue = catalog;
            var ids = data.FindProperty("skillIds");
            for (var i = 0; i < 3; i++)
                ids.GetArrayElementAtIndex(i).stringValue = catalog.Skills[i].Id;
            data.ApplyModifiedPropertiesWithoutUndo();
            return loadout;
        }

        private static void SetSkills(CharacterSkillLoadout loadout, params string[] skillIds)
        {
            var data = new SerializedObject(loadout);
            var ids = data.FindProperty("skillIds");
            for (var i = 0; i < skillIds.Length; i++)
                ids.GetArrayElementAtIndex(i).stringValue = skillIds[i];
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetCount(CharacterSkillLoadout loadout, int count)
        {
            var data = new SerializedObject(loadout);
            data.FindProperty("slotCount").intValue = count;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Restart(BattleSessionInitializer session, CharacterSkillLoadout loadout)
        {
            session.Events.EndBattle();
            session.SetSkillLoadout(loadout);
            session.Initialize("pc_hero", new CharacterStatLevels(1, 1, 1), 23, "mon_gob_default", 1);
            Canvas.ForceUpdateCanvases();
        }

        private static Button[] GetButtons(UIManager ui) => ui.GetComponentsInChildren<Button>();
        private static Text Label(Button button, string name) => button.transform.Find(name).GetComponent<Text>();
        private static Image SkillIcon(Button button) => button.transform.Find("SkillIcon").GetComponent<Image>();
        private static Vector2 ScreenPoint(Button button)
        {
            Canvas.ForceUpdateCanvases();
            Assert.That(button.IsInteractable(), Is.True);
            var point = RectTransformUtility.WorldToScreenPoint(null, button.transform.position);
            var events = EventSystem.current;
            Assert.That(events.GetComponent<InputSystemUIInputModule>().leftClick.action.enabled, Is.True);
            var hits = new List<RaycastResult>();
            events.RaycastAll(new PointerEventData(events) { position = point }, hits);
            var graphic = button.targetGraphic;
            Assert.That(hits.Select(hit => hit.gameObject), Does.Contain(button.gameObject),
                $"No raycast hit at {point} in {Screen.width}×{Screen.height}. " +
                $"Graphic depth {graphic.depth}, culled {graphic.canvasRenderer.cull}.");
            return point;
        }

        private static IEnumerator Click(Mouse mouse, Button button)
        {
            yield return null;
            var point = ScreenPoint(button);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = point });
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = point }.WithButton(MouseButton.Left));
            yield return null;
            Assert.That(mouse.leftButton.isPressed, Is.True);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = point });
            yield return null;
            yield return null;
        }

        private static IEnumerator Tap(Touchscreen touch, Button button, int id)
        {
            var point = ScreenPoint(button);
            var state = new TouchState { touchId = id, position = point, phase = UnityEngine.InputSystem.TouchPhase.Began };
            InputSystem.QueueStateEvent(touch, state);
            yield return null;
            state.phase = UnityEngine.InputSystem.TouchPhase.Ended;
            InputSystem.QueueStateEvent(touch, state);
            yield return null;
            yield return null;
        }

        private static bool MeshCovers(Mesh mesh, Vector2 point)
        {
            var vertices = mesh.vertices;
            var triangles = mesh.triangles;
            for (var i = 0; i < triangles.Length; i += 3)
            {
                Vector2 a = vertices[triangles[i]], b = vertices[triangles[i + 1]], c = vertices[triangles[i + 2]];
                var ab = Cross(b - a, point - a);
                var bc = Cross(c - b, point - b);
                var ca = Cross(a - c, point - c);
                if ((ab >= 0 && bc >= 0 && ca >= 0) || (ab <= 0 && bc <= 0 && ca <= 0)) return true;
            }

            return false;
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
    }
}
#endif
