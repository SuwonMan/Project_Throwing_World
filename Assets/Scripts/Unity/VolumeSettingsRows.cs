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

        // 손가락으로 잡기 쉽도록 막대와 손잡이를 기본보다 크게 만듭니다.
        private static Slider CreateSlider(RectTransform row)
        {
            var go = DefaultControls.CreateSlider(new DefaultControls.Resources());
            go.name = "Slider";
            var rect = (RectTransform)go.transform;
            rect.SetParent(row, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(480f, 28f);
            rect.anchoredPosition = new Vector2(20f, 0f);

            var slider = go.GetComponent<Slider>();
            slider.minValue = 0f;
            slider.maxValue = 100f;
            slider.wholeNumbers = true;
            var background = rect.Find("Background").GetComponent<Image>();
            background.color = Track;
            slider.fillRect.GetComponent<Image>().color = Gold;
            var handle = slider.handleRect;
            handle.sizeDelta = new Vector2(48f, 36f);
            handle.GetComponent<Image>().color = Color.white;
            return slider;
        }
    }
}
