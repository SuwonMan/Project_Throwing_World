using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public class StageMapLegendViewTests
{
    [Test]
    public void MapShowsOneScreenFixedLegendWithTheSameIconsAsNodes()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/Tests/StageSystem_Test.unity", OpenSceneMode.Additive);
        try
        {
            var generatorType = Type.GetType("NodeMapStartGenerator, Assembly-CSharp", true);
            var generator = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren(generatorType, true)).Single();
            var flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var mode = generatorType.GetField("_previewMode", flags);
            mode.SetValue(generator, Enum.Parse(mode.FieldType, "FallbackD2"));
            var start = generatorType.GetMethod("Start", flags);
            start.Invoke(generator, null);

            var canvas = generator.GetComponentInParent<Canvas>().rootCanvas;
            // 고정 UI 루트(기획서 7.2.7): 전체 화면 루트 → Safe Area → 상단 HUD를 뺀 지도 영역.
            var fixedUi = (RectTransform)canvas.transform.Find("StageMapFixedUI");
            Assert.That(fixedUi, Is.Not.Null);
            Assert.That(fixedUi.anchorMin, Is.EqualTo(Vector2.zero));
            Assert.That(fixedUi.anchorMax, Is.EqualTo(Vector2.one));
            Assert.That(fixedUi.GetSiblingIndex(), Is.GreaterThan(canvas.transform.Find("MapScrollView").GetSiblingIndex()),
                "Fixed UI draws above the map.");
            var safeArea = fixedUi.Find("SafeArea");
            Assert.That(safeArea.GetComponent("SafeAreaFitter"), Is.Not.Null);
            Assert.That(canvas.GetComponentsInChildren(Type.GetType("ThrowingWorld.Unity.SafeAreaFitter, ThrowingWorld.Unity", true), true)
                .Count(fitter => fitter.transform.IsChildOf(fixedUi)), Is.EqualTo(1), "Only one Safe Area root for map UI.");
            var mapArea = (RectTransform)safeArea.Find("MapArea");
            Assert.That(mapArea.offsetMax, Is.EqualTo(new Vector2(0, -120)), "Map area excludes the 120 HUD.");
            Assert.That(mapArea.offsetMin, Is.EqualTo(Vector2.zero));

            var legend = mapArea.Find("StageMapLegend");
            Assert.That(legend, Is.Not.Null);
            Assert.That(legend.GetComponentInParent<ScrollRect>(), Is.Null, "Legend must not scroll with the parchment.");
            Assert.That(legend.GetComponentsInChildren<Component>(true).Any(c => c.GetType().Name == "SafeAreaFitter"), Is.False,
                "Legend relies on the shared Safe Area root.");

            var panel = legend.Find("Panel");
            var background = panel.GetComponent<Image>().sprite;
            Assert.That(background, Is.Not.Null);
            Assert.That(background.name, Is.EqualTo("양피지 픽셀"), "Legend uses the parchment panel image.");
            var rows = Enumerable.Range(0, panel.childCount).Select(panel.GetChild).ToArray();
            Assert.That(rows.Select(r => r.Find("Label").GetComponent<Text>().text), Is.EqualTo(new[] { "전투", "이벤트", "상점", "보스" }));

            string[] fields = { "_battleIcon", "_eventIcon", "_shopIcon", "_bossIcon" };
            for (int i = 0; i < fields.Length; i++)
            {
                var expected = (Sprite)generatorType.GetField(fields[i], flags).GetValue(generator);
                Assert.That(expected, Is.Not.Null, fields[i] + " must be assigned in the map scene.");
                Assert.That(rows[i].Find("Icon").GetComponent<Image>().sprite, Is.SameAs(expected), fields[i]);
            }

            // 배경이 입력을 막아 범례 뒤 노드가 눌리지 않습니다(기획서 7.2.2). 아이콘·글자는 입력을 받지 않습니다.
            Assert.That(panel.GetComponent<Image>().raycastTarget, Is.True, "The legend background blocks input behind it.");
            Assert.That(panel.GetComponentsInChildren<Graphic>(true).Where(g => g.transform != panel).All(g => !g.raycastTarget), Is.True);
            Assert.That(legend.GetComponentsInChildren<Selectable>(true), Is.Empty);
            Assert.That(rows.Select(r => r.Find("Label").GetComponent<Text>().font.name), Has.All.EqualTo("PFStardust"), "Game font.");

            // 지도 영역 오른쪽 가운데, 여백 24, 270×400.
            var panelRect = (RectTransform)panel;
            Assert.That(panelRect.anchorMin, Is.EqualTo(new Vector2(1f, 0.5f)));
            Assert.That(panelRect.anchorMax, Is.EqualTo(new Vector2(1f, 0.5f)));
            Assert.That(panelRect.pivot, Is.EqualTo(new Vector2(1f, 0.5f)));
            Assert.That(panelRect.anchoredPosition, Is.EqualTo(new Vector2(-24f, 0f)));
            Assert.That(panelRect.sizeDelta, Is.EqualTo(new Vector2(270f, 400f)));

            // 다시 만들어도 고정 UI 루트와 범례는 하나만 존재합니다.
            var again = (Transform)generatorType.GetMethod("EnsureFixedUi", flags).Invoke(generator, null);
            Assert.That(again, Is.SameAs(mapArea));
            var legendType = Type.GetType("StageMapLegendView, Assembly-CSharp", true);
            var view = generator.GetComponent(legendType);
            legendType.GetMethod("Show").Invoke(view, new object[] { mapArea }
                .Concat(fields.Select(f => generatorType.GetField(f, flags).GetValue(generator))).ToArray());
            Assert.That(Enumerable.Range(0, canvas.transform.childCount).Count(i => canvas.transform.GetChild(i).name == "StageMapFixedUI"), Is.EqualTo(1));
            Assert.That(Enumerable.Range(0, mapArea.childCount).Count(i => mapArea.GetChild(i).name == "StageMapLegend"), Is.EqualTo(1));
        }
        finally { EditorSceneManager.CloseScene(scene, true); }
    }
}
