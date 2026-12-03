using UnityEngine;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    /// <summary>
    /// BGM·SFX 볼륨 막대 두 줄(0~100)입니다. 지도 환경 설정과 전투 일시정지 창이 함께 씁니다(전투 일시정지 설계 문서).
    /// 막대를 움직이면 AudioVolume에 바로 반영하고, 디스크 저장은 창이 닫힐 때 합니다.
    /// 좌표는 부모(설정 창 본문 880×360) 중심 기준입니다.
    /// </summary>
    public sealed class VolumeSettingsRows : RewardCanvasView
    {
        private const float RowWidth = 880f, RowHeight = 80f;
        private static readonly Color Clear = new Color(1f, 1f, 1f, 0f);
        private static readonly Color Track = new Color32(90, 70, 60, 255);
        private const string HandleIconPath = "StageMap/Slidehandle_Icon";

        public static VolumeSettingsRows Create(RectTransform parent)
        {
            var go = new GameObject("Volume", typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(RowWidth, RowHeight * 2f);
            var rows = go.AddComponent<VolumeSettingsRows>();
            rows.AddRow("BgmRow", "BGM", RowHeight / 2f, AudioVolume.BgmPercent, AudioVolume.SetBgm);
            rows.AddRow("SfxRow", "SFX", -RowHeight / 2f, AudioVolume.SfxPercent, AudioVolume.SetSfx);
            return rows;
        }

        private void AddRow(string name, string title, float y, int percent, System.Action<int> apply)
        {
            var row = Box(transform, name, 0f, y, RowWidth, RowHeight, Clear);
            row.GetComponent<Image>().raycastTarget = false;

            var titleBox = Box(row, "Name", -340f, 0f, 160f, RowHeight, Clear);
            titleBox.GetComponent<Image>().raycastTarget = false;
            var titleText = Label(titleBox, title);
            titleText.fontSize = 36;
            titleText.fontStyle = FontStyle.Bold;

            // 숫자는 행 바로 아래 "Value"로 둡니다(같은 글꼴·색).
            var value = new GameObject("Value", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            var valueRect = value.rectTransform;
            valueRect.SetParent(row, false);
            valueRect.sizeDelta = new Vector2(120f, RowHeight);
            valueRect.anchoredPosition = new Vector2(360f, 0f);
            value.font = titleText.font;
            value.color = titleText.color;
            value.fontSize = 34;
            value.alignment = TextAnchor.MiddleCenter;
            value.raycastTarget = false;
            value.text = percent.ToString();

            var slider = CreateSlider(row);
            slider.SetValueWithoutNotify(percent);
            slider.onValueChanged.AddListener(v =>
            {
                int whole = Mathf.RoundToInt(v);
                apply(whole);
                value.text = whole.ToString();
            });
        }

        // 손가락으로 잡기 쉽도록 누르는 영역은 행 높이(80) 전체, 손잡이는 72×72로 두고 보이는 막대만 얇게 그립니다(AGENTS 6.2).
        private static Slider CreateSlider(RectTransform row)
        {
            var go = DefaultControls.CreateSlider(new DefaultControls.Resources());
            go.name = "Slider";
            var rect = (RectTransform)go.transform;
            rect.SetParent(row, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(480f, RowHeight);
            rect.anchoredPosition = new Vector2(20f, 0f);
            var hit = go.AddComponent<Image>();
            hit.color = Clear; // 투명하지만 터치는 받습니다.

            var slider = go.GetComponent<Slider>();
            slider.minValue = 0f;
            slider.maxValue = 100f;
            slider.wholeNumbers = true;
            var background = (RectTransform)rect.Find("Background");
            background.anchorMin = new Vector2(0f, 0.4f);
            background.anchorMax = new Vector2(1f, 0.6f);
            background.GetComponent<Image>().color = Track;
            var fillArea = (RectTransform)rect.Find("Fill Area");
            fillArea.anchorMin = new Vector2(0f, 0.4f);
            fillArea.anchorMax = new Vector2(1f, 0.6f);
            slider.fillRect.GetComponent<Image>().color = Gold;
            var handle = slider.handleRect;
            handle.sizeDelta = new Vector2(72f, 72f - RowHeight); // 세로는 행 높이에 맞춰 늘어나므로 72가 되게 줄입니다.
            var handleImage = handle.GetComponent<Image>();
            handleImage.color = Color.white;
            // 사용자 손잡이 그림(세로로 긴 양피지 조각)을 비율 그대로 씁니다. 없으면 흰 사각형으로 둡니다.
            var handleArt = Resources.LoadAll<Sprite>(HandleIconPath);
            if (handleArt.Length > 0)
            {
                handleImage.sprite = handleArt[0];
                handleImage.preserveAspect = true;
            }
            return slider;
        }
    }
}
