using System;
using System.Linq;
using ThrowingWorld.Unity;
using UnityEditor;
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
    }
}
