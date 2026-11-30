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

            var canvas = generator.GetComponentInParent<Canvas>();
            var legend = canvas.transform.Find("StageMapLegend");
            Assert.That(legend, Is.Not.Null);
            Assert.That(legend.GetComponentInParent<ScrollRect>(), Is.Null, "Legend must not scroll with the parchment.");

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

            // 범례는 지도 입력(드래그·노드 클릭)을 가로채지 않습니다.
            Assert.That(legend.GetComponentsInChildren<Graphic>(true).All(g => !g.raycastTarget), Is.True);
            Assert.That(legend.GetComponentsInChildren<Selectable>(true), Is.Empty);

            // 왼쪽 가운데 고정, 하단 이동 확정 영역과 겹치지 않음.
            var panelRect = (RectTransform)panel;
            Assert.That(panelRect.anchorMin, Is.EqualTo(new Vector2(0f, 0.5f)));
            Assert.That(panelRect.anchoredPosition.x, Is.GreaterThan(0f));
            Canvas.ForceUpdateCanvases();
            var footer = (RectTransform)canvas.transform.Find("StageStartControls");
            var panelCorners = new Vector3[4]; var footerCorners = new Vector3[4];
            panelRect.GetWorldCorners(panelCorners); footer.GetWorldCorners(footerCorners);
            Assert.That(panelCorners[0].y, Is.GreaterThan(footerCorners[1].y), "Legend must stay above the footer.");

            // 다시 그려도 범례는 하나만 존재합니다.
            var legendType = Type.GetType("StageMapLegendView, Assembly-CSharp", true);
            var view = generator.GetComponent(legendType);
            legendType.GetMethod("Show").Invoke(view, fields.Select(f => generatorType.GetField(f, flags).GetValue(generator)).ToArray());
            Assert.That(Enumerable.Range(0, canvas.transform.childCount).Count(i => canvas.transform.GetChild(i).name == "StageMapLegend"), Is.EqualTo(1));
        }
        finally { EditorSceneManager.CloseScene(scene, true); }
    }
}
