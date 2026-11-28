using System;
using UnityEngine;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    // 중앙을 기준으로 배치합니다. 좌표 단위는 CanvasScaler의 기준 해상도(1920×1080) 픽셀입니다.
    public abstract class RewardCanvasView : MonoBehaviour
    {
        // 보상·장착 화면 공통 색상: 장착 창의 어두운 보라/갈색 바탕과 양피지·금색 스프라이트에 맞춘 팔레트입니다.
        protected static readonly Color Navy = new Color32(56, 43, 53, 255);
        protected static readonly Color Blue = new Color32(122, 84, 52, 255);
        protected static readonly Color Red = new Color32(196, 84, 74, 255);
        protected static readonly Color Gold = new Color32(176, 128, 48, 255);
        [SerializeField] private Font labelFont;
        private Font font;

        protected RectTransform Box(Transform parent, string name, float x, float y, float w, float h, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = new Vector2(w, h);
            rect.anchoredPosition = new Vector2(x, y);
            go.GetComponent<Image>().color = color;
            return rect;
        }

        protected Text Label(RectTransform box, string value)
        {
            var go = new GameObject("Label", typeof(RectTransform), typeof(Text));
            var rect = (RectTransform)go.transform;
            rect.SetParent(box, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var text = go.GetComponent<Text>();
            if (!font)
            {
                // 게임 공통 글꼴(GameFont)이 우선이고, 없을 때만 인스펙터 글꼴과 OS 글꼴을 씁니다.
                font = GameFont.Current;
                if (!font) font = labelFont;
                if (!font) font = Font.CreateDynamicFontFromOSFont(new[] {"Malgun Gothic","Apple SD Gothic Neo","Noto Sans CJK KR","Noto Sans CJK KR Regular","Droid Sans Fallback"}, 16);
                if (!font) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }
            text.font = font;
            text.text = value;
            text.fontSize = 32;
            text.color = box.GetComponent<Image>().color.grayscale > 0.54f ? Color.black : Color.white;
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            return text;
        }

        protected Button Tile(Transform parent, string title, float x, float y, float w, float h, Color color, Action click)
        {
            var rect = Box(parent, title, x, y, w, h, color);
            if (color.grayscale > 0.54f)
            {
                var edge = rect.gameObject.AddComponent<Outline>();
                edge.effectColor = Color.black;
                edge.effectDistance = new Vector2(1, -1);
            }
            Label(rect, title);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = rect.GetComponent<Image>();
            button.onClick.AddListener(() => click());
            return button;
        }

        // 이전 화면이 같은 프레임에 입력을 또 받지 않도록 먼저 숨깁니다.
        protected void ClearView()
        {
            foreach (Transform child in transform)
            {
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }
        }
    }
}
