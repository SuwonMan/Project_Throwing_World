using System;
using ThrowingWorld.Unity;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 지도 영역 오른쪽 가운데에 노드 종류 범례([아이콘] 이름)를 표시합니다(기획서 7.2.2). 화면 표시만 담당하며 지도 상태를 바꾸지 않습니다.
/// 아이콘은 NodeMapStartGenerator가 노드에 쓰는 Sprite를 그대로 받아 지도와 항상 같게 유지합니다.
/// Safe Area는 부모(고정 UI 루트의 MapArea)가 맡으므로 범례는 따로 계산하지 않습니다.
/// </summary>
public sealed class StageMapLegendView : MonoBehaviour
{
    public const string RootName = "StageMapLegend";
    // 기획 확정 명칭이 정해지면 여기만 바꿉니다. 순서는 StageContent(Battle, Event, Shop, Boss)와 같습니다.
    public static readonly string[] Labels = { "전투", "이벤트", "상점", "보스" };

    // 패널 배경(양피지 1024x1536)의 비율에 맞춘 크기와, 찢어진 테두리 안쪽으로 들어가는 여백입니다.
    public const string BackgroundPath = "StageMap/양피지 픽셀";
    private const float Width = 270f, RowHeight = 78f, PadX = 36f, PadY = 44f, IconSize = 56f, Margin = 24f;
    private static readonly Color LabelColor = new Color(0.29f, 0.18f, 0.08f, 1f);

    private RectTransform panel;

    public RectTransform Panel => panel;

    // 지도 영역(MapArea)에 범례를 만듭니다. 다시 호출하면 기존 범례를 지우고 하나만 남깁니다.
    public void Show(Transform mapArea, Sprite battle, Sprite eventIcon, Sprite shop, Sprite boss)
    {
        if (mapArea == null) throw new ArgumentNullException(nameof(mapArea));
        var existing = mapArea.Find(RootName);
        if (existing != null) Release(existing.gameObject);

        var root = MakeRect(RootName, mapArea);
        root.anchorMin = Vector2.zero; root.anchorMax = Vector2.one;
        root.offsetMin = root.offsetMax = Vector2.zero;

        var icons = new[] { battle, eventIcon, shop, boss };
        panel = MakeRect("Panel", root);
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(1f, 0.5f);
        panel.anchoredPosition = new Vector2(-Margin, 0f);
        panel.sizeDelta = new Vector2(Width, PadY * 2 + RowHeight * Labels.Length);
        var background = panel.gameObject.AddComponent<Image>();
        // 밝은 양피지 위에 검은 분필 아이콘이 잘 보이도록 합니다.
        background.sprite = Resources.Load<Sprite>(BackgroundPath);
        if (background.sprite == null)
            throw new InvalidOperationException("Legend background sprite missing: Resources/" + BackgroundPath);
        // 배경이 입력을 받아 범례 뒤쪽 노드가 눌리지 않게 합니다. 범례 위에서 시작한 드래그는 막힐 수 있습니다.
        background.raycastTarget = true;

        var font = GameFont.Current != null ? GameFont.Current : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        for (int i = 0; i < Labels.Length; i++)
        {
            var row = MakeRect("Row_" + Labels[i], panel);
            row.anchorMin = new Vector2(0f, 1f); row.anchorMax = new Vector2(1f, 1f); row.pivot = new Vector2(0.5f, 1f);
            row.sizeDelta = new Vector2(-PadX * 2, RowHeight);
            row.anchoredPosition = new Vector2(0f, -PadY - RowHeight * i);

            var iconRect = MakeRect("Icon", row);
            iconRect.anchorMin = iconRect.anchorMax = iconRect.pivot = new Vector2(0f, 0.5f);
            iconRect.sizeDelta = new Vector2(IconSize, IconSize);
            var icon = iconRect.gameObject.AddComponent<Image>();
            icon.sprite = icons[i];
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            icon.enabled = icons[i] != null;

            var labelRect = MakeRect("Label", row);
            labelRect.anchorMin = Vector2.zero; labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(IconSize + 20f, 0f); labelRect.offsetMax = Vector2.zero;
            var label = labelRect.gameObject.AddComponent<Text>();
            label.font = font;
            label.fontSize = 30;
            label.alignment = TextAnchor.MiddleLeft;
            label.color = LabelColor;
            label.raycastTarget = false;
            label.text = Labels[i];
        }
    }

    // 에디터 테스트처럼 Play가 아닐 때도 지도를 그리므로 두 경우 모두 정리합니다.
    private static void Release(GameObject target)
    {
        if (Application.isPlaying) Destroy(target);
        else DestroyImmediate(target);
    }

    private static RectTransform MakeRect(string name, Transform parent)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.gameObject.layer = parent.gameObject.layer;
        return rect;
    }
}
