#if UNITY_EDITOR
using System;
using System.Collections;
using Object = UnityEngine.Object;
using System.Collections.Generic;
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
            AssertRow(ui, sample, sample.SlotCount);

            var loadout = Object.Instantiate(sample);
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
            var skills = ui.GetComponentInChildren<CharacterSkillUI>();
            var resources = ScriptableObject.CreateInstance<SkillResourceCatalog>();
            var texture = new Texture2D(15, 12) { filterMode = FilterMode.Point };
            var sprite = Sprite.Create(texture, new Rect(0f, 0f, 15f, 12f), new Vector2(0.5f, 0.5f));
            resources.SetImportedData(new[] { new SkillResourceEntry("A", "TEST", "", "", "", "", sprite) }, null);
            var skillData = new SerializedObject(skills);
            skillData.FindProperty("skillResourceCatalog").objectReferenceValue = resources;
            skillData.ApplyModifiedPropertiesWithoutUndo();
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
                Assert.That(iconSize, Is.EqualTo(new Vector2(60f, 48f)));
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
                AssertBar(monsterPanel, "HP", 50f, 50f);
                monster.SetCurrentHp(40f);
                AssertBar(monsterPanel, "HP", 40f, 50f);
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
                AssertBar(monsterPanel, "HP", 50f, 50f);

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
            Assert.That(panel.GetComponentsInChildren<Graphic>(), Has.Length.EqualTo(6));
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
            AssertBar(monster, "HP", 50f, 50f);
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
                var icon = SkillIcon(buttons[i]);
                Assert.That(icon.sprite, Is.Null, skillId);
                Assert.That(icon.enabled, Is.False);
                Assert.That(Label(buttons[i], "SkillName").text, Is.EqualTo(skill.DisplayName));
                var lane = Label(buttons[i], "Lane");
                Assert.That(lane.text, Is.EqualTo(new[] { "↑", "↗", "→" }[skill.LaneId - 1]));
                Assert.That(lane.font.HasCharacter(lane.text[0]), Is.True);
                Assert.That(lane.canvasRenderer.GetMesh().vertexCount, Is.GreaterThan(0));
                Assert.That(Label(buttons[i], "StaminaCost").canvasRenderer.GetMesh().vertexCount, Is.GreaterThan(0));
                Assert.That(Label(buttons[i], "SlotNumber").text, Is.EqualTo((i + 1).ToString()));
            }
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
