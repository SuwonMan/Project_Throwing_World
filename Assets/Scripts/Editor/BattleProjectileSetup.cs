using System;
using System.Linq;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEngine.UI;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ThrowingWorld.Editor
{
    public static class BattleProjectileSetup
    {
        private const string ScenePath = "Assets/Scenes/Battle.unity";

        [MenuItem("Tools/Throwing World/Configure Battle Projectiles")]
        public static void Configure()
        {
            var projectiles = AssetDatabase.LoadAssetAtPath<ProjectileCatalog>(ProjectileDataImporter.AssetPath);
            var resources = AssetDatabase.LoadAssetAtPath<ProjectileResourceCatalog>(ProjectileDataImporter.ResourceAssetPath);
            if (projectiles == null || resources == null)
                throw new InvalidOperationException("Import the projectile catalogs before configuring Battle.");

            var scene = SceneManager.GetSceneByPath(ScenePath);
            var openedHere = !scene.isLoaded;
            if (openedHere) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            try
            {
                var initializer = scene.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<BattleSessionInitializer>(true)).Single();
                var session = new SerializedObject(initializer);
                session.FindProperty("projectilePrefab").objectReferenceValue = ProjectilePrefab();
                session.FindProperty("feedbackPrefab").objectReferenceValue = FeedbackPrefab();
                var catalogField = session.FindProperty("projectileCatalog");
                var resourcesField = session.FindProperty("projectileResourceCatalog");
                if (catalogField.objectReferenceValue == null) catalogField.objectReferenceValue = projectiles;
                if (resourcesField.objectReferenceValue == null) resourcesField.objectReferenceValue = resources;

                if (session.ApplyModifiedPropertiesWithoutUndo() && !EditorSceneManager.SaveScene(scene))
                    throw new InvalidOperationException($"Could not save '{ScenePath}'.");

                Debug.Log($"Battle projectile catalogs are assigned in '{ScenePath}'.");
            }
            finally
            {
                if (openedHere) EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static BattleProjectile ProjectilePrefab()
        {
            const string path = "Assets/Prefabs/BattleProjectile.prefab";
            var saved = AssetDatabase.LoadAssetAtPath<BattleProjectile>(path);
            if (saved != null) return saved;
            var root = new GameObject("BattleProjectile", typeof(CircleCollider2D), typeof(BattleProjectile));
            try
            {
                var circle = root.GetComponent<CircleCollider2D>();
                circle.radius = 0.5f;
                circle.isTrigger = true;
                return PrefabUtility.SaveAsPrefabAsset(root, path).GetComponent<BattleProjectile>();
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static BattleFeedback FeedbackPrefab()
        {
            const string path = "Assets/Prefabs/BattleFeedback.prefab";
            var saved = AssetDatabase.LoadAssetAtPath<BattleFeedback>(path);
            if (saved != null) return saved;
            var root = new GameObject("BattleFeedback", typeof(Canvas), typeof(BattleFeedback));
            try
            {
                var canvas = root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.sortingOrder = 100;
                root.transform.localScale = Vector3.one * 0.01f;
                var bar = new GameObject("Durability", typeof(Image)).GetComponent<Image>();
                bar.transform.SetParent(root.transform, false);
                bar.rectTransform.sizeDelta = new Vector2(90, 9);
                bar.color = Color.red;
                bar.raycastTarget = false;
                var label = new GameObject("Damage", typeof(Text)).GetComponent<Text>();
                label.transform.SetParent(root.transform, false);
                label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                label.fontSize = 44;
                label.alignment = TextAnchor.MiddleCenter;
                label.rectTransform.sizeDelta = new Vector2(320, 80);
                label.raycastTarget = false;
                var so = new SerializedObject(root.GetComponent<BattleFeedback>());
                so.FindProperty("bar").objectReferenceValue = bar;
                so.FindProperty("number").objectReferenceValue = label;
                so.ApplyModifiedPropertiesWithoutUndo();
                return PrefabUtility.SaveAsPrefabAsset(root, path).GetComponent<BattleFeedback>();
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
    }
}
