using UnityEngine;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    /// <summary>구멍을 뺀 영역을 사각형 4개로 덮습니다. 구멍 안의 입력은 아래 UI로 통과합니다.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class TutorialMaskGraphic : MaskableGraphic, ICanvasRaycastFilter
    {
        private Rect? hole;
        private bool blocksInput = true;

        public bool BlocksInput
        {
            get => blocksInput;
            set => blocksInput = value;
        }

        /// <summary>true면 구멍 안의 입력을 아래 UI로 통과시킵니다. false면 구멍은 그리기만 하고 전체를 막습니다.</summary>
        public bool HolePassesInput { get; set; } = true;

        public Rect? Hole => hole;

        /// <summary>마스크 RectTransform의 로컬 좌표로 구멍을 지정합니다. null이면 전체를 덮습니다.</summary>
        public void SetHole(Rect? holeInLocalSpace)
        {
            if (hole == holeInLocalSpace) return;
            hole = holeInLocalSpace;
            SetVerticesDirty();
        }

        public static bool IsBlocked(Rect area, Rect? hole, Vector2 localPoint)
        {
            if (!area.Contains(localPoint)) return false;
            return !(hole.HasValue && hole.Value.Contains(localPoint));
        }

        public bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
        {
            if (!blocksInput) return false;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, screenPoint, eventCamera,
                    out var local))
                return false;
            return IsBlocked(rectTransform.rect, HolePassesInput ? hole : null, local);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var area = rectTransform.rect;
            if (!hole.HasValue)
            {
                AddQuad(vh, area.xMin, area.yMin, area.xMax, area.yMax);
                return;
            }

            var h = hole.Value;
            var left = Mathf.Clamp(h.xMin, area.xMin, area.xMax);
            var right = Mathf.Clamp(h.xMax, area.xMin, area.xMax);
            var bottom = Mathf.Clamp(h.yMin, area.yMin, area.yMax);
            var top = Mathf.Clamp(h.yMax, area.yMin, area.yMax);
            AddQuad(vh, area.xMin, area.yMin, area.xMax, bottom);
            AddQuad(vh, area.xMin, top, area.xMax, area.yMax);
            AddQuad(vh, area.xMin, bottom, left, top);
            AddQuad(vh, right, bottom, area.xMax, top);
        }

        private void AddQuad(VertexHelper vh, float xMin, float yMin, float xMax, float yMax)
        {
            if (xMax <= xMin || yMax <= yMin) return;
            var start = vh.currentVertCount;
            Color32 c = color;
            vh.AddVert(new Vector3(xMin, yMin), c, Vector4.zero);
            vh.AddVert(new Vector3(xMin, yMax), c, Vector4.zero);
            vh.AddVert(new Vector3(xMax, yMax), c, Vector4.zero);
            vh.AddVert(new Vector3(xMax, yMin), c, Vector4.zero);
            vh.AddTriangle(start, start + 1, start + 2);
            vh.AddTriangle(start + 2, start + 3, start);
        }
    }
}
