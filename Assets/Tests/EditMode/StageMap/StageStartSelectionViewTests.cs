using System;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class StageStartSelectionViewTests
{
    [Test]
    public void ActualD2SceneCreatesSelectionControlsAndDispatchesOnlyOneRequest()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/Tests/StageSystem_Test.unity", OpenSceneMode.Additive);
        try
        {
            var generatorType = Type.GetType("NodeMapStartGenerator, Assembly-CSharp", true);
            var generator = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren(generatorType, true)).Single();
            var mode = generatorType.GetField("_previewMode", BindingFlags.NonPublic | BindingFlags.Instance);
            mode.SetValue(generator, Enum.Parse(mode.FieldType, "FallbackD2"));
            generatorType.GetMethod("Start", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(generator, null);
            var viewType = Type.GetType("StageStartSelectionView, Assembly-CSharp", true);
            var view = generator.GetComponent(viewType);
            Assert.That(view, Is.Not.Null);
            var nodeButtons = generator.GetComponentsInChildren<Button>();
            Assert.That(nodeButtons.Length, Is.EqualTo(28));
            var starts = nodeButtons.Where(button => button.interactable).OrderBy(button => button.name).ToArray();
            Assert.That(starts.Length, Is.EqualTo(2));
            var canvas = generator.GetComponentInParent<Canvas>();
            // 확정 버튼·하단 안내 없이, 선택한 노드를 다시 눌러 진입합니다. 조작 설명은 튜토리얼이 맡습니다.
            Assert.That(canvas.transform.Find("StageStartControls"), Is.Null);
            Assert.That(canvas.GetComponentsInChildren<Transform>(true).Any(t => t.name == "ConfirmMove"), Is.False);
            Assert.That(starts.All(button => button.transform.localScale.x > 1.1f), Is.True, "Start nodes are enlarged.");
            Assert.That(nodeButtons.Where(button => !button.interactable).All(button => button.transform.localScale.x == 1f), Is.True);
            Assert.That(nodeButtons.Where(button => !button.interactable)
                .All(button => button.GetComponent<CanvasGroup>().alpha < 1f), Is.True, "Nodes that cannot be chosen now are faded.");
            Assert.That(nodeButtons.Where(button => !button.interactable).Select(button => button.GetComponent<Image>().sprite.name),
                Has.All.EndsWith("_Dim"), "Nodes that cannot be chosen now use the gray icon sheet.");
            Assert.That(starts.Select(button => button.GetComponent<Image>().sprite.name), Has.None.EndsWith("_Dim"));
            var developerStatus = viewType.GetField("developmentStatus", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.That(developerStatus.GetValue(view), Is.EqualTo("시작 노드를 선택하세요"));
            starts[0].onClick.Invoke();
            var circle = starts[0].transform.Find("SelectionCircle").GetComponent<Image>();
            Assert.That(circle.raycastTarget, Is.False);
            Assert.That(circle.sprite.name, Is.EqualTo("SelectionCircle_00"));
            Assert.That(circle.rectTransform.sizeDelta.x, Is.EqualTo(154f).Within(0.001f), "Selection circle is 1.4x the node (110).");
            var advance = viewType.GetMethod("AdvanceCircle", BindingFlags.NonPublic | BindingFlags.Instance);
            for (int frame = 1; frame < 8; frame++)
            {
                advance.Invoke(view, new object[] { 0.06f });
                Assert.That(circle.sprite.name, Is.EqualTo($"SelectionCircle_{frame:D2}"));
            }
            advance.Invoke(view, new object[] { 10f });
            Assert.That(circle.sprite.name, Is.EqualTo("SelectionCircle_07"));
            starts[1].onClick.Invoke();
            Assert.That(starts[0].transform.Find("SelectionCircle"), Is.Null);
            Assert.That(circle.transform.parent, Is.EqualTo(starts[1].transform));
            Assert.That(circle.sprite.name, Is.EqualTo("SelectionCircle_00"));
            advance.Invoke(view, new object[] { 1f });
            int requests = 0;
            int requestedRow = 0, requestedCol = 0;
            Action<int, int> handler = (row, col) => { requests++; requestedRow = row; requestedCol = col; };
            viewType.GetEvent("ConfirmationRequested").AddEventHandler(view, handler);
            starts[1].onClick.Invoke();
            Assert.That(requests, Is.EqualTo(0), "A second tap right after selecting is ignored.");
            // 이후 단계는 대기 시간 없이 검사합니다(에디트 모드에서는 시간이 흐르지 않음).
            viewType.GetField("entryDelay", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(view, 0f);
            starts[1].onClick.Invoke();
            starts[1].onClick.Invoke();
            starts[0].onClick.Invoke();
            Assert.That(requests, Is.EqualTo(1));
            Assert.That(circle.sprite.name, Is.EqualTo("SelectionCircle_07"));
            Assert.That(requestedRow, Is.EqualTo(1));
            Assert.That(requestedCol, Is.EqualTo(4));
            Assert.That(nodeButtons.All(button => !button.interactable), Is.True);
            Assert.That((bool)viewType.GetMethod("ConfirmSaved").Invoke(view, new object[] { 1, 1 }), Is.False);
            Assert.That((bool)viewType.GetMethod("ConfirmSaved").Invoke(view, new object[] { 1, 4 }), Is.True);
            Assert.That((bool)viewType.GetMethod("CompleteSavedContent").Invoke(view, new object[] { 1, 4 }), Is.False);
            Assert.That((bool)viewType.GetMethod("BeginPreparedContent").Invoke(view, new object[] { 1, 4 }), Is.True);
            Assert.That(nodeButtons.All(button => !button.interactable), Is.True);
            Assert.That((bool)viewType.GetMethod("CompleteSavedContent").Invoke(view, new object[] { 1, 4 }), Is.True);
            Assert.That(circle.gameObject.activeSelf, Is.False);
            var firstCompleted = starts[1].transform.Find("CompletedCircle").GetComponent<Image>();
            Assert.That(firstCompleted.sprite.name, Is.EqualTo("SelectionCircle_07"));
            Assert.That(firstCompleted.raycastTarget, Is.False);
            Assert.That(firstCompleted.rectTransform.sizeDelta.x, Is.EqualTo(154f).Within(0.001f), "Completed circle uses the same 1.4x scale.");
            Assert.That(firstCompleted.gameObject.activeInHierarchy, Is.True);
            Assert.That(starts[0].transform.Find("CompletedCircle"), Is.Null, "Merely selecting a node must not mark it completed.");
            var available = nodeButtons.Where(button => button.interactable).OrderBy(button => button.name).ToArray();
            Assert.That(available.Length, Is.EqualTo(3));
            Assert.That(available[0].name, Does.StartWith("Node_R2_C3"));
            Assert.That(available[1].name, Does.StartWith("Node_R2_C4"));
            Assert.That(available[2].name, Does.StartWith("Node_R2_C5"));
            var pathGroups = generator.GetComponentsInChildren<CanvasGroup>().Where(group => group.name.StartsWith("Path_")).ToArray();
            var fromCurrent = pathGroups.Where(group => group.name.StartsWith($"Path_{starts[1].name}_to_")).ToArray();
            var fromSkipped = pathGroups.Where(group => group.name.StartsWith($"Path_{starts[0].name}_to_")).ToArray();
            Assert.That(fromCurrent, Is.Not.Empty);
            Assert.That(fromCurrent.All(group => group.alpha == 1f), Is.True, "Paths to the next choices stay dark.");
            Assert.That(fromSkipped.All(group => group.alpha < 0.5f), Is.True, "Paths from the skipped start fade out.");
            Assert.That(pathGroups.All(group => !group.blocksRaycasts), Is.True);
            // 점선은 첫 레이아웃 때 만들어집니다. 고를 수 없는 경로는 회색 점선, 다음 선택지 경로는 검정 점선입니다.
            generatorType.GetMethod("LateUpdate", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(generator, null);
            var skippedDashes = fromSkipped.SelectMany(group => group.GetComponentsInChildren<RawImage>(true)).ToArray();
            var currentDashes = fromCurrent.SelectMany(group => group.GetComponentsInChildren<RawImage>(true)).ToArray();
            Assert.That(skippedDashes, Is.Not.Empty);
            Assert.That(currentDashes, Is.Not.Empty);
            Assert.That(skippedDashes.All(dash => dash.texture.name == "노드 경로 선(회색)"), Is.True);
            Assert.That(currentDashes.All(dash => dash.texture.name == "노드 경로 선(검정)"), Is.True);
            Assert.That(generator.GetComponentsInChildren<Text>(true), Is.Empty, "No text labels on the map nodes.");
            Assert.That(starts[1].GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f), "The visited node is not faded.");
            Assert.That(firstCompleted.color, Is.EqualTo(Color.white), "The visited circle keeps its original black.");
            Assert.That(starts[0].GetComponent<CanvasGroup>().alpha, Is.LessThan(0.5f), "The skipped start can no longer be reached.");
            available[0].onClick.Invoke();
            Assert.That(circle.gameObject.activeSelf, Is.True);
            Assert.That(circle.sprite.name, Is.EqualTo("SelectionCircle_00"));
            Assert.That(requests, Is.EqualTo(1), "The first tap only selects.");
            available[0].onClick.Invoke();
            Assert.That(requests, Is.EqualTo(2));
            Assert.That(requestedRow, Is.EqualTo(2));
            Assert.That(requestedCol, Is.EqualTo(3));
            Assert.That(firstCompleted.gameObject.activeInHierarchy, Is.True);
            Assert.That(firstCompleted.sprite.name, Is.EqualTo("SelectionCircle_07"));
            Assert.That(available[0].transform.Find("CompletedCircle"), Is.Null);
            Assert.That((bool)viewType.GetMethod("ConfirmSaved").Invoke(view, new object[] { 2, 3 }), Is.True);
            Assert.That((bool)viewType.GetMethod("BeginPreparedContent").Invoke(view, new object[] { 2, 3 }), Is.True);
            Assert.That((bool)viewType.GetMethod("CompleteSavedContent").Invoke(view, new object[] { 2, 3 }), Is.True);
            Assert.That((bool)viewType.GetMethod("CompleteSavedContent").Invoke(view, new object[] { 2, 3 }), Is.False);
            Assert.That(firstCompleted.gameObject.activeInHierarchy, Is.True);
            var secondCompleted = available[0].transform.Find("CompletedCircle").GetComponent<Image>();
            Assert.That(secondCompleted.sprite.name, Is.EqualTo("SelectionCircle_07"));
            Assert.That(secondCompleted.raycastTarget, Is.False);
            Assert.That(generator.GetComponentsInChildren<Image>().Count(image => image.name == "CompletedCircle"), Is.EqualTo(2));
            Assert.That(developerStatus.GetValue(view), Is.EqualTo("완료 · 연결된 다음 노드를 선택하세요"));
            Assert.That(secondCompleted.color, Is.EqualTo(Color.white));
            Assert.That(starts[1].GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
        }
        finally { EditorSceneManager.CloseScene(scene, true); }
    }

    // 기획서 7.2.1: 행은 화면 X, 열은 화면 Y. Content 좌상단 기준 X = 220 + (행−1)×280, Y = 150 + (열−1)×165.
    [Test]
    public void NodesSitOnTheHorizontalLayoutFromTheContentTopLeft()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/Tests/StageSystem_Test.unity", OpenSceneMode.Additive);
        try
        {
            var generator = StartD2Map(scene);
            var nodes = generator.GetComponentsInChildren<Button>();
            Assert.That(nodes.Length, Is.EqualTo(28));
            foreach (var node in nodes)
            {
                var rect = (RectTransform)node.transform;
                Assert.That(rect.anchorMin, Is.EqualTo(new Vector2(0, 1)), node.name);
                Assert.That(rect.anchorMax, Is.EqualTo(new Vector2(0, 1)), node.name);
                if (node.name.StartsWith("Boss_R9"))
                {
                    Assert.That(rect.anchoredPosition, Is.EqualTo(new Vector2(2460, -480)), "Boss sits at row 9, vertical center.");
                    Assert.That(rect.sizeDelta, Is.EqualTo(new Vector2(130, 130)));
                    continue;
                }
                var match = Regex.Match(node.name, @"R(\d)_C(\d)");
                Assert.That(match.Success, Is.True, node.name);
                int row = int.Parse(match.Groups[1].Value), col = int.Parse(match.Groups[2].Value);
                Assert.That(rect.anchoredPosition, Is.EqualTo(new Vector2(220 + (row - 1) * 280, -(150 + (col - 1) * 165))), node.name);
                Assert.That(rect.sizeDelta, Is.EqualTo(new Vector2(110, 110)), node.name);
            }
        }
        finally { EditorSceneManager.CloseScene(scene, true); }
    }

    // 기획서 7.2.9: 선택한 뒤 지도가 움직였다면(드래그·관성) 같은 노드를 다시 눌러도 진입하지 않고 다시 선택한 것으로 봅니다.
    [Test]
    public void RetapAfterTheMapMovedOnlyReselects()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/Tests/StageSystem_Test.unity", OpenSceneMode.Additive);
        try
        {
            var generator = StartD2Map(scene);
            var viewType = Type.GetType("StageStartSelectionView, Assembly-CSharp", true);
            var view = generator.GetComponent(viewType);
            viewType.GetField("entryDelay", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(view, 0f);
            int requests = 0;
            Action<int, int> handler = (row, col) => requests++;
            viewType.GetEvent("ConfirmationRequested").AddEventHandler(view, handler);
            var start = generator.GetComponentsInChildren<Button>().First(button => button.interactable);
            var scroll = generator.GetComponentInParent<ScrollRect>();

            start.onClick.Invoke();
            scroll.onValueChanged.Invoke(new Vector2(0.3f, 0f));
            start.onClick.Invoke();
            Assert.That(requests, Is.EqualTo(0), "The tap after the map moved does not enter.");
            Assert.That(start.transform.Find("SelectionCircle"), Is.Not.Null, "The node stays selected.");
            start.onClick.Invoke();
            Assert.That(requests, Is.EqualTo(1), "A tap without movement enters as before.");
        }
        finally { EditorSceneManager.CloseScene(scene, true); }
    }

    // 기획서 7.2.6: 팝업을 열면 임시 선택과 재탭 판정을 지우고, 열려 있는 동안 노드 입력을 받지 않습니다.
    [Test]
    public void OpeningAPopupClearsTheTemporarySelectionAndPausesNodeInput()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/Tests/StageSystem_Test.unity", OpenSceneMode.Additive);
        try
        {
            var generator = StartD2Map(scene);
            var viewType = Type.GetType("StageStartSelectionView, Assembly-CSharp", true);
            var view = generator.GetComponent(viewType);
            viewType.GetField("entryDelay", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(view, 0f);
            int requests = 0;
            Action<int, int> handler = (row, col) => requests++;
            viewType.GetEvent("ConfirmationRequested").AddEventHandler(view, handler);
            var start = generator.GetComponentsInChildren<Button>().First(button => button.interactable);
            bool CanOpen() => (bool)viewType.GetProperty("CanOpenPopup").GetValue(view);

            Assert.That(CanOpen(), Is.True);
            start.onClick.Invoke();
            Assert.That(start.transform.Find("SelectionCircle").gameObject.activeSelf, Is.True);
            var scroll = generator.GetComponentInParent<ScrollRect>();
            viewType.GetMethod("OnPopupOpened").Invoke(view, null);
            // 팝업 전에 시작한 드래그·관성도 끊고, 열린 동안 지도가 움직이지 않게 ScrollRect를 끕니다.
            Assert.That(scroll.enabled, Is.False, "The map stops scrolling, including a drag started before the popup.");
            Assert.That(start.GetComponentsInChildren<Image>(true).Single(i => i.name == "SelectionCircle").gameObject.activeSelf, Is.False,
                "The temporary selection is cleared.");
            Assert.That(start.interactable, Is.True, "Visited and unlocked state is unchanged.");
            start.onClick.Invoke();
            start.onClick.Invoke();
            Assert.That(requests, Is.EqualTo(0), "Nodes ignore input while a popup is open.");
            Assert.That(start.GetComponentsInChildren<Image>(true).Single(i => i.name == "SelectionCircle").gameObject.activeSelf, Is.False);

            viewType.GetMethod("OnPopupClosed").Invoke(view, null);
            Assert.That(scroll.enabled, Is.True, "Scrolling comes back after the popup closes.");
            start.onClick.Invoke();
            Assert.That(requests, Is.EqualTo(0), "After closing, the first tap only selects again.");
            start.onClick.Invoke();
            Assert.That(requests, Is.EqualTo(1));
            Assert.That(CanOpen(), Is.False, "No popup while a move is being requested.");
        }
        finally { EditorSceneManager.CloseScene(scene, true); }
    }

    private static Component StartD2Map(Scene scene)
    {
        var generatorType = Type.GetType("NodeMapStartGenerator, Assembly-CSharp", true);
        var generator = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren(generatorType, true)).Single();
        var mode = generatorType.GetField("_previewMode", BindingFlags.NonPublic | BindingFlags.Instance);
        mode.SetValue(generator, Enum.Parse(mode.FieldType, "FallbackD2"));
        generatorType.GetMethod("Start", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(generator, null);
        return generator;
    }
}
