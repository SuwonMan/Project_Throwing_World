using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    /// <summary>실제 투사체 궤적을 따라 라인을 점선으로 그립니다. 점은 이 RectTransform의 로컬 좌표입니다.</summary>
    public sealed class TutorialLaneGraphic : MaskableGraphic
    {
        private const float Width = 12f;
        private const float DashLength = 34f;
        private const float GapLength = 18f;

        private readonly List<(Vector2[] points, Color32 color)> lanes = new();

        public void SetLanes(IReadOnlyList<Vector2[]> paths, IReadOnlyList<Color> colors)
        {
            if (paths == null || colors == null || paths.Count != colors.Count)
                throw new ArgumentException("Each lane needs a color.");
            lanes.Clear();
            for (var i = 0; i < paths.Count; i++) lanes.Add((paths[i], colors[i]));
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper helper)
        {
            helper.Clear();
            foreach (var (points, color) in lanes)
            {
                // 곡선의 길이를 따라 칠하는 구간과 비우는 구간을 번갈아 둡니다.
                var travelled = 0f;
                for (var i = 1; i < points.Length; i++)
                {
                    var from = points[i - 1];
                    var length = Vector2.Distance(from, points[i]);
                    if (length <= 0f) continue;
                    var direction = (points[i] - from) / length;
                    for (var done = 0f; done < length;)
                    {
                        var phase = travelled % (DashLength + GapLength);
                        var drawing = phase < DashLength;
                        var step = Mathf.Min(length - done, (drawing ? DashLength : DashLength + GapLength) - phase);
                        step = Mathf.Max(step, 0.01f);
                        if (drawing) AddSegment(helper, from + direction * done, from + direction * (done + step), color);
                        done += step;
                        travelled += step;
                    }
                }
            }
        }

        private static void AddSegment(VertexHelper helper, Vector2 from, Vector2 to, Color32 color)
        {
            var side = (to - from).normalized;
            side = new Vector2(-side.y, side.x) * (Width * 0.5f);
            var first = helper.currentVertCount;
            helper.AddVert(from - side, color, Vector2.zero);
            helper.AddVert(from + side, color, Vector2.zero);
            helper.AddVert(to + side, color, Vector2.zero);
            helper.AddVert(to - side, color, Vector2.zero);
            helper.AddTriangle(first, first + 1, first + 2);
            helper.AddTriangle(first, first + 2, first + 3);
        }
    }
}
