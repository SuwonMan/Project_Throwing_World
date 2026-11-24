using System;
using System.Linq;
using System.Reflection;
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
            var footer = canvas.transform.Find("StageStartControls");
            Assert.That(footer, Is.Not.Null);
            Assert.That(footer.GetComponentInParent<ScrollRect>(), Is.Null);
            var confirm = footer.GetComponentInChildren<Button>();
            Assert.That(footer.GetComponent<Image>(), Is.Null, "No full-width background panel.");
            Assert.That(footer.Find("SelectionStatus"), Is.Null);
            Assert.That(footer.GetComponentsInChildren<Text>().Length, Is.EqualTo(1));
            Assert.That(confirm.GetComponentInChildren<Text>().text, Is.EqualTo("이동 확정"));
            var developerStatus = viewType.GetField("developmentStatus", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.That(developerStatus.GetValue(view), Is.EqualTo("시작 노드를 선택하세요"));
            Assert.That(confirm.interactable, Is.False);
            starts[0].onClick.Invoke();
            var circle = starts[0].transform.Find("SelectionCircle").GetComponent<Image>();
            Assert.That(circle.raycastTarget, Is.False);
            Assert.That(circle.sprite.name, Is.EqualTo("SelectionCircle_00"));
            Assert.That(circle.rectTransform.sizeDelta.x, Is.EqualTo(165f));
            var advance = viewType.GetMethod("AdvanceCircle", BindingFlags.NonPublic | BindingFlags.Instance);
            for (int frame = 1; frame < 8; frame++)
            {
                advance.Invoke(view, new object[] { 0.06f });
                Assert.That(circle.sprite.name, Is.EqualTo($"SelectionCircle_{frame:D2}"));
            }
            advance.Invoke(view, new object[] { 10f });
            Assert.That(circle.sprite.name, Is.EqualTo("SelectionCircle_07"));
            Assert.That(confirm.interactable, Is.True);
            starts[1].onClick.Invoke();
            Assert.That(starts[0].transform.Find("SelectionCircle"), Is.Null);
            Assert.That(circle.transform.parent, Is.EqualTo(starts[1].transform));
            Assert.That(circle.sprite.name, Is.EqualTo("SelectionCircle_00"));
            advance.Invoke(view, new object[] { 1f });
            int requests = 0;
            int requestedRow = 0, requestedCol = 0;
            Action<int, int> handler = (row, col) => { requests++; requestedRow = row; requestedCol = col; };
            viewType.GetEvent("ConfirmationRequested").AddEventHandler(view, handler);
            confirm.onClick.Invoke();
            confirm.onClick.Invoke();
            starts[0].onClick.Invoke();
            Assert.That(requests, Is.EqualTo(1));
            Assert.That(circle.sprite.name, Is.EqualTo("SelectionCircle_07"));
            Assert.That(requestedRow, Is.EqualTo(1));
            Assert.That(requestedCol, Is.EqualTo(4));
            Assert.That(confirm.interactable, Is.False);
            Assert.That(nodeButtons.All(button => !button.interactable), Is.True);
            Assert.That(footer.GetComponentsInChildren<Text>().Any(text => text.text == "처리 대기"), Is.True);
            Assert.That((bool)viewType.GetMethod("ConfirmSaved").Invoke(view, new object[] { 1, 1 }), Is.False);
            Assert.That((bool)viewType.GetMethod("ConfirmSaved").Invoke(view, new object[] { 1, 4 }), Is.True);
            Assert.That(footer.GetComponentsInChildren<Text>().Any(text => text.text == "확정 완료"), Is.True);
            Assert.That((bool)viewType.GetMethod("CompleteSavedContent").Invoke(view, new object[] { 1, 4 }), Is.False);
            Assert.That((bool)viewType.GetMethod("BeginPreparedContent").Invoke(view, new object[] { 1, 4 }), Is.True);
            Assert.That(nodeButtons.All(button => !button.interactable), Is.True);
            Assert.That((bool)viewType.GetMethod("CompleteSavedContent").Invoke(view, new object[] { 1, 4 }), Is.True);
            Assert.That(circle.gameObject.activeSelf, Is.False);
            var firstCompleted = starts[1].transform.Find("CompletedCircle").GetComponent<Image>();
            Assert.That(firstCompleted.sprite.name, Is.EqualTo("SelectionCircle_07"));
            Assert.That(firstCompleted.raycastTarget, Is.False);
            Assert.That(firstCompleted.gameObject.activeInHierarchy, Is.True);
            Assert.That(starts[0].transform.Find("CompletedCircle"), Is.Null, "Merely selecting a node must not mark it completed.");
            var available = nodeButtons.Where(button => button.interactable).OrderBy(button => button.name).ToArray();
            Assert.That(available.Length, Is.EqualTo(3));
            Assert.That(available[0].name, Does.StartWith("Node_R2_C3"));
            Assert.That(available[1].name, Does.StartWith("Node_R2_C4"));
            Assert.That(available[2].name, Does.StartWith("Node_R2_C5"));
            Assert.That(confirm.interactable, Is.False);
            available[0].onClick.Invoke();
            Assert.That(circle.gameObject.activeSelf, Is.True);
            Assert.That(circle.sprite.name, Is.EqualTo("SelectionCircle_00"));
            Assert.That(confirm.interactable, Is.True);
            confirm.onClick.Invoke();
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
            Assert.That(footer.GetComponentsInChildren<Text>().Length, Is.EqualTo(1));
        }
        finally { EditorSceneManager.CloseScene(scene, true); }
    }
}
