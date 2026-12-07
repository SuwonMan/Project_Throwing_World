using System;
using System.Linq;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ThrowingWorld.Editor
{
    internal static class BattlePresentationSetup
    {
        private const string SettingsPath = "Assets/Data/Generated/BattlePresentation.asset";
        internal const string BattleScenePath = "Assets/Scenes/Battle.unity";
        internal const string RunBattleScenePath = "Assets/Scenes/RunBuild/BuildRunBattle.unity";

        internal static BattlePresentation LoadOrCreate()
        {
            var settings = AssetDatabase.LoadAssetAtPath<BattlePresentation>(SettingsPath);
            if (settings != null) return settings;
            settings = ScriptableObject.CreateInstance<BattlePresentation>();
            AssetDatabase.CreateAsset(settings, SettingsPath);
            return settings;
        }

        internal static bool ConfigureScene(Scene scene, BattleSessionInitializer initializer, UIManager ui,
            BattlePresentation presentation)
        {
            var camera = scene.GetRootGameObjects().Select(root => root.GetComponent<Camera>()).Single(item => item != null);
            var changed = !camera.orthographic || camera.orthographicSize != BattlePresentation.OrthographicSize;
            camera.orthographic = true;
            camera.orthographicSize = BattlePresentation.OrthographicSize;

            var session = new SerializedObject(initializer);
            var hero = (Transform)session.FindProperty("heroSlot").objectReferenceValue;
            var monster = (Transform)session.FindProperty("enemySlot").objectReferenceValue;
            changed |= PlaceSlot(hero, camera, presentation, presentation.HeroFootPosition);
            changed |= PlaceSlot(monster, camera, presentation, presentation.MonsterFootPosition);

            var ground = scene.GetRootGameObjects().SingleOrDefault(root => root.name == "BattleGround");
            if (ground != null && ground.TryGetComponent<SpriteRenderer>(out var renderer))
            {
                var displacement = hero.position.y - renderer.bounds.max.y;
                if (Mathf.Abs(displacement) > 0.0001f)
                {
                    ground.transform.position += Vector3.up * displacement;
                    changed = true;
                }
            }

            var data = new SerializedObject(ui);
            data.FindProperty("presentation").objectReferenceValue = presentation;
            data.FindProperty("battleCamera").objectReferenceValue = camera;
            foreach (var (field, name) in new[] { ("leftBar", "Left Matte"), ("rightBar", "Right Matte"),
                         ("bottomBar", "Bottom Matte"), ("topBar", "Top Matte") })
            {
                var property = data.FindProperty(field);
                if (property.objectReferenceValue != null) continue;
                var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                image.color = Color.black;
                image.raycastTarget = false;
                image.rectTransform.SetParent(ui.transform, false);
                image.rectTransform.sizeDelta = Vector2.zero;
                property.objectReferenceValue = image.rectTransform;
                changed = true;
            }

            changed |= DisableScaler(ui.GetComponent<CanvasScaler>());
            return data.ApplyModifiedPropertiesWithoutUndo() || changed;
        }

        internal static bool PlaceSlot(Transform slot, Camera camera, BattlePresentation presentation, Vector2 position)
        {
            var world = presentation.ToWorld(camera, position, slot.position);
            if (slot.position == world && slot.localScale == Vector3.one) return false;
            slot.position = world;
            slot.localScale = Vector3.one;
            return true;
        }

        internal static bool ConfigureTestOverlay(BattleTestMenu menu)
        {
            var canvas = menu.GetComponentInParent<Canvas>();
            var changed = DisableScaler(canvas.GetComponent<CanvasScaler>());
            var data = new SerializedObject(menu);
            var areaProperty = data.FindProperty("battleArea");
            if (areaProperty.objectReferenceValue != null) return changed;

            var area = new GameObject("Battle Area", typeof(RectTransform)).GetComponent<RectTransform>();
            area.SetParent(canvas.transform, false);
            area.anchorMin = Vector2.zero;
            area.anchorMax = Vector2.one;
            area.offsetMin = area.offsetMax = Vector2.zero;
            menu.transform.SetParent(area, false);
            areaProperty.objectReferenceValue = area;
            return data.ApplyModifiedPropertiesWithoutUndo() || changed;
        }

        private static bool DisableScaler(CanvasScaler scaler)
        {
            if (scaler == null || !scaler.enabled) return false;
            scaler.enabled = false;
            return true;
        }
    }
}
