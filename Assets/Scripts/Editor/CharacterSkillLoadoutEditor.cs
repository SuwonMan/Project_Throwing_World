using System.Collections.Generic;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEngine;

namespace ThrowingWorld.Editor
{
    [CustomEditor(typeof(CharacterSkillLoadout))]
    public sealed class CharacterSkillLoadoutEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            var catalogProperty = serializedObject.FindProperty("catalog");
            var count = serializedObject.FindProperty("slotCount");
            var ids = serializedObject.FindProperty("skillIds");

            EditorGUILayout.PropertyField(catalogProperty);
            EditorGUILayout.PropertyField(count);
            if (ids.arraySize < 5) ids.arraySize = 5;

            var labels = new List<string> { "—" };
            var skillIds = new List<string> { "" };
            if (catalogProperty.objectReferenceValue is SkillCatalog catalog)
            {
                foreach (var skill in catalog.Skills)
                {
                    if (skill == null || string.IsNullOrWhiteSpace(skill.Id)) continue;
                    labels.Add($"{skill.DisplayName} ({skill.Id})");
                    skillIds.Add(skill.Id);
                }
            }

            for (var i = 0; i < Mathf.Clamp(count.intValue, 3, 5); i++)
            {
                var property = ids.GetArrayElementAtIndex(i);
                var selected = skillIds.IndexOf(property.stringValue);
                var options = new List<string>(labels);
                if (selected < 0)
                {
                    selected = options.Count;
                    options.Add($"Missing ({property.stringValue})");
                }

                using (new EditorGUI.DisabledScope(catalogProperty.objectReferenceValue == null))
                {
                    var next = EditorGUILayout.Popup($"Slot {i + 1}", selected, options.ToArray());
                    if (next != selected) property.stringValue = skillIds[next];
                }
            }

            serializedObject.ApplyModifiedProperties();

            var loadout = (CharacterSkillLoadout)target;
            for (var slotId = 1; slotId <= Mathf.Clamp(loadout.SlotCount, 3, 5); slotId++)
            {
                var error = loadout.GetSlotError(slotId, out _);
                if (error != null) EditorGUILayout.HelpBox(error, MessageType.Error);
            }
        }
    }
}
