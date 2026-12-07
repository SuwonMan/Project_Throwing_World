using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ThrowingWorld.Editor
{
    internal sealed class SkillSpriteReferenceMigration
    {
        private readonly struct Reference
        {
            public readonly int OwnerIndex;
            public readonly string PropertyPath;
            public readonly string SpritePath;
            public readonly long SpriteId;

            public Reference(int ownerIndex, string propertyPath, string spritePath, long spriteId)
            {
                OwnerIndex = ownerIndex;
                PropertyPath = propertyPath;
                SpritePath = spritePath;
                SpriteId = spriteId;
            }
        }

        private readonly Dictionary<string, List<Reference>> references = new(StringComparer.Ordinal);

        public SkillSpriteReferenceMigration(HashSet<string> changedPaths)
        {
            if (changedPaths.Count == 0)
                return;

            foreach (var path in AssetDatabase.GetAllAssetPaths())
            {
                if (!IsOwnerAsset(path) || !Array.Exists(AssetDatabase.GetDependencies(path, false), changedPaths.Contains))
                    continue;

                VisitOwners(path, owners =>
                {
                    var found = CaptureReferences(owners, changedPaths);
                    if (found.Count > 0)
                        references.Add(path, found);
                    return false;
                });

                if (references.ContainsKey(path))
                    EnsureWritable(path);
            }
        }

        public void RebindAndVerify(bool useSingleSprites)
        {
            var sprites = new Dictionary<(string Path, long Id), Sprite>();
            foreach (var patches in references.Values)
            {
                foreach (var patch in patches)
                {
                    var key = (patch.SpritePath, useSingleSprites ? 0 : patch.SpriteId);
                    if (!sprites.ContainsKey(key))
                        sprites.Add(key, LoadSprite(patch, useSingleSprites));
                }
            }

            // Update prefab sources before saving scenes that can contain instances of them.
            foreach (var (path, patches) in references)
            {
                if (!IsScene(path))
                    Apply(path, patches, sprites, useSingleSprites);
            }
            foreach (var (path, patches) in references)
            {
                if (IsScene(path))
                    Apply(path, patches, sprites, useSingleSprites);
            }

            foreach (var (path, patches) in references)
                VisitOwners(path, owners => UpdateReferences(path, owners, patches, sprites, useSingleSprites, verify: true));
        }

        private static bool IsScene(string path) => path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase);

        private static bool IsPrefab(string path) => path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase);

        private static bool IsOwnerAsset(string path)
        {
            return path.StartsWith("Assets/", StringComparison.Ordinal) &&
                (IsScene(path) || IsPrefab(path) || path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase) ||
                    typeof(ScriptableObject).IsAssignableFrom(AssetDatabase.GetMainAssetTypeAtPath(path)));
        }

        private static List<Reference> CaptureReferences(List<Object> owners, HashSet<string> changedPaths)
        {
            var found = new List<Reference>();
            for (var index = 0; index < owners.Count; index++)
            {
                using var serialized = new SerializedObject(owners[index]);
                using var property = serialized.GetIterator();
                var inPrefabInstance = PrefabUtility.GetCorrespondingObjectFromSource(owners[index]) != null;
                var managedIds = new HashSet<long>();
                var enterChildren = true;
                while (property.Next(enterChildren))
                {
                    enterChildren = property.propertyType != SerializedPropertyType.ManagedReference ||
                        managedIds.Add(property.managedReferenceId);
                    if (property.propertyType != SerializedPropertyType.ObjectReference ||
                        !(property.objectReferenceValue is Sprite sprite) ||
                        (inPrefabInstance && !property.prefabOverride))
                        continue;

                    var spritePath = AssetDatabase.GetAssetPath(sprite);
                    if (changedPaths.Contains(spritePath) &&
                        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(sprite, out _, out long id))
                        found.Add(new Reference(index, property.propertyPath, spritePath, id));
                }
            }

            return found;
        }

        private static void EnsureWritable(string path)
        {
            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (!AssetDatabase.IsOpenForEdit(path) ||
                (IsScene(path) && SceneManager.GetSceneByPath(path).isDirty) ||
                (stage != null && stage.assetPath == path && stage.scene.isDirty))
                throw new InvalidOperationException($"Save or make '{path}' writable before migrating its skill Sprite references.");
        }

        private static Sprite LoadSprite(Reference patch, bool useSingleSprites)
        {
            if (useSingleSprites)
            {
                var single = AssetDatabase.LoadAssetAtPath<Sprite>(patch.SpritePath);
                if (single != null)
                    return single;
            }
            else
            {
                foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(patch.SpritePath))
                {
                    if (asset is Sprite sprite &&
                        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(sprite, out _, out long id) && id == patch.SpriteId)
                        return sprite;
                }
            }

            throw new InvalidOperationException($"Could not resolve the replacement Sprite at '{patch.SpritePath}'.");
        }

        private static void Apply(string path, List<Reference> patches, Dictionary<(string, long), Sprite> sprites,
            bool useSingleSprites)
        {
            VisitOwners(path, owners => UpdateReferences(path, owners, patches, sprites, useSingleSprites, verify: false));
        }

        private static bool UpdateReferences(string path, List<Object> owners, List<Reference> patches,
            Dictionary<(string, long), Sprite> sprites, bool useSingleSprites, bool verify)
        {
            var changed = false;
            foreach (var patch in patches)
            {
                using var serialized = new SerializedObject(owners[patch.OwnerIndex]);
                using var property = serialized.FindProperty(patch.PropertyPath);
                var sprite = sprites[(patch.SpritePath, useSingleSprites ? 0 : patch.SpriteId)];
                if (property == null || property.propertyType != SerializedPropertyType.ObjectReference)
                    throw new InvalidOperationException($"Could not find '{patch.PropertyPath}' in '{path}'.");
                if (property.objectReferenceValue == sprite)
                    continue;
                if (verify)
                    throw new InvalidOperationException($"Sprite reference verification failed for '{patch.PropertyPath}' in '{path}'.");

                property.objectReferenceValue = sprite;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                changed = true;
            }

            return changed;
        }

        private static void VisitOwners(string path, Func<List<Object>, bool> visit)
        {
            var owners = new List<Object>();
            if (IsScene(path))
            {
                var scene = SceneManager.GetSceneByPath(path);
                var openedHere = !scene.isLoaded;
                if (openedHere)
                    scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                try
                {
                    foreach (var root in scene.GetRootGameObjects())
                        AddHierarchyOwners(root, owners);
                    if (visit(owners) && !EditorSceneManager.SaveScene(scene))
                        throw new IOException($"Could not save migrated skill Sprite references in '{path}'.");
                }
                finally
                {
                    if (openedHere)
                        EditorSceneManager.CloseScene(scene, true);
                }
            }
            else if (IsPrefab(path))
            {
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    AddHierarchyOwners(root, owners);
                    if (visit(owners) && PrefabUtility.SaveAsPrefabAsset(root, path) == null)
                        throw new IOException($"Could not save migrated skill Sprite references in '{path}'.");
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }
            else
            {
                foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
                {
                    if (asset is ScriptableObject)
                        owners.Add(asset);
                }
                owners.Sort((left, right) => LocalId(left).CompareTo(LocalId(right)));
                if (visit(owners))
                    AssetDatabase.SaveAssetIfDirty(new GUID(AssetDatabase.AssetPathToGUID(path)));
            }
        }

        private static void AddHierarchyOwners(GameObject root, List<Object> owners)
        {
            foreach (var transform in root.GetComponentsInChildren<Transform>(true))
            {
                owners.Add(transform.gameObject);
                foreach (var component in transform.GetComponents<Component>())
                {
                    if (component != null)
                        owners.Add(component);
                }
            }
        }

        private static long LocalId(Object asset)
        {
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out _, out long id);
            return id;
        }

    }
}
