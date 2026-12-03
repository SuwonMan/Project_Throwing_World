using System;
using System.Collections.Generic;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    /// <summary>튜토리얼이 강조할 UI 영역을 ID로 찾습니다. 같은 ID는 마지막 등록이 우선입니다.</summary>
    public static class TutorialTargets
    {
        private static readonly Dictionary<string, RectTransform> Targets = new();

        public static void Register(string id, RectTransform rect)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("Target id is required.", nameof(id));
            if (rect == null) throw new ArgumentNullException(nameof(rect));
            Targets[id] = rect;
        }

        // 다른 대상이 같은 ID를 다시 등록했다면 그 등록은 그대로 둡니다.
        public static void Unregister(string id, RectTransform rect)
        {
            if (string.IsNullOrEmpty(id)) return;
            if (Targets.TryGetValue(id, out var current) && (current == rect || current == null))
                Targets.Remove(id);
        }

        public static bool TryGet(string id, out RectTransform rect)
        {
            rect = null;
            if (string.IsNullOrEmpty(id) || !Targets.TryGetValue(id, out var found)) return false;
            if (found == null)
            {
                // 파괴된 대상은 Unity null이므로 지웁니다.
                Targets.Remove(id);
                return false;
            }
            rect = found;
            return true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Clear() => Targets.Clear();
    }
}
