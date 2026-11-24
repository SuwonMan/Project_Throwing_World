using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ThrowingWorld.Unity;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

public class StageBattlePreviewTests
{
    private static Type PreviewType => Type.GetType("StageBattlePreview, Assembly-CSharp", true);
    private static Type ViewType => Type.GetType("StageStartSelectionView, Assembly-CSharp", true);
    private static bool Call(Component preview, string method, params object[] args)
        => (bool)PreviewType.GetMethod(method).Invoke(preview, args);
    private static bool Read(Component preview, string property)
        => (bool)PreviewType.GetProperty(property).GetValue(preview);

    private IEnumerator WaitFor(Func<bool> ready)
    {
        float deadline = Time.realtimeSinceStartup + 45;
        while (!ready() && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.That(ready(), Is.True, "Timed out waiting for battle scene transition.");
    }

    private void OpenMap()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/Tests/StageSystem_Test.unity", OpenSceneMode.Single);
        var type = Type.GetType("NodeMapStartGenerator, Assembly-CSharp", true);
        var generator = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren(type)).Single();
        type.GetField("_saveProgress", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(generator, false);
        var mode = type.GetField("_previewMode", BindingFlags.NonPublic | BindingFlags.Instance);
        mode.SetValue(generator, Enum.Parse(mode.FieldType, "FallbackD2"));
    }

    [UnityTest]
    public IEnumerator VictoryWaitsForFollowUpAndReturnsToSameMap()
    {
        OpenMap();
        yield return new EnterPlayMode();
        yield return null;
        var preview = (Component)UnityEngine.Object.FindFirstObjectByType(PreviewType);
        var view = preview.GetComponent(ViewType);
        var mapCanvas = view.GetComponentInParent<Canvas>();
        var nodeNames = view.GetComponentsInChildren<Button>().Select(button => button.name).OrderBy(name => name).ToArray();
        ViewType.GetMethod("SelectNode").Invoke(view, new object[] { 1, 4 });
        ViewType.GetMethod("RequestConfirmation").Invoke(view, null);
        Assert.That(Call(preview, "SimulateEntrySaved"), Is.True);
        Assert.That(Call(preview, "SimulateEntrySaved"), Is.False);
        yield return WaitFor(() => Read(preview, "BattleReady"));
        Assert.That(mapCanvas.enabled, Is.False);
        var session = UnityEngine.Object.FindFirstObjectByType<BattleSessionInitializer>();
        Assert.That(session.Character, Is.Not.Null);
        Assert.That(session.Monster, Is.Not.Null);
        session.Character.State.SetCurrentHp(33f);
        Assert.That(Call(preview, "SimulateFollowUpAndCompletionSaved"), Is.False);
        Assert.That(Call(preview, "SimulateOutcome", true), Is.True);
        Assert.That(Call(preview, "SimulateOutcome", true), Is.False);
        Assert.That(Read(preview, "AwaitingFollowUp"), Is.True);
        Assert.That(mapCanvas.enabled, Is.False);
        Assert.That(view.GetComponentsInChildren<Image>().Any(image => image.name == "CompletedCircle"), Is.False);
        var resumeType = Type.GetType("StageResumeController, Assembly-CSharp", true);
        var resume = view.GetComponent(resumeType);
        Assert.That((string)resumeType.GetProperty("State").GetValue(resume), Is.EqualTo("Result"));
        var move = GameObject.Find("ResumeYes").GetComponent<Button>();
        Assert.That(move.interactable, Is.False, "Follow-up has not finished yet.");
        Assert.That(Call(preview, "SimulateFollowUpAndCompletionSaved"), Is.True);
        Assert.That(Call(preview, "SimulateFollowUpAndCompletionSaved"), Is.False);
        Assert.That(Read(preview, "IsBusy"), Is.True);
        Assert.That(mapCanvas.enabled, Is.False, "Result must keep the map hidden.");
        Assert.That(SceneManager.GetSceneByPath("Assets/Scenes/Battle.unity").isLoaded, Is.True);
        Assert.That(move.interactable, Is.True);
        Assert.That(move.GetComponentInChildren<Text>().text, Is.EqualTo("이동"));
        var rect = (RectTransform)move.transform;
        Assert.That(rect.anchorMin, Is.EqualTo(new Vector2(0.75f, 0.15f)));
        Assert.That(rect.anchorMax, Is.EqualTo(new Vector2(0.98f, 0.85f)));
        Assert.That(((RectTransform)rect.parent).sizeDelta.y, Is.EqualTo(100));
        Canvas.ForceUpdateCanvases();
        var resultCorners = new Vector3[4]; var mapCorners = new Vector3[4];
        rect.GetWorldCorners(resultCorners);
        GameObject.Find("ConfirmMove").GetComponent<RectTransform>().GetWorldCorners(mapCorners);
        for (int i = 0; i < 4; i++)
            Assert.That(Vector2.Distance(resultCorners[i], mapCorners[i]), Is.LessThan(1f), "Move and confirm must share the same screen position.");
        move.onClick.Invoke();
        yield return WaitFor(() => !Read(preview, "IsBusy"));
        Assert.That(mapCanvas.enabled, Is.True);
        var completedNode = GameObject.Find("StartNode_R1_C4").GetComponent<RectTransform>();
        var viewport = view.GetComponentInParent<ScrollRect>().viewport;
        var completedCenter = viewport.InverseTransformPoint(completedNode.TransformPoint(completedNode.rect.center));
        Assert.That(Vector2.Distance(completedCenter, viewport.rect.center), Is.LessThan(1f));
        Assert.That(SceneManager.GetSceneByPath("Assets/Scenes/Battle.unity").isLoaded, Is.False);
        CollectionAssert.AreEqual(nodeNames, view.GetComponentsInChildren<Button>().Select(button => button.name).OrderBy(name => name).ToArray());
        Assert.That(view.GetComponentsInChildren<Image>().Count(image => image.name == "CompletedCircle"), Is.EqualTo(1));
        Assert.That(view.GetComponentsInChildren<Button>().Count(button => button.interactable), Is.EqualTo(3));
        Assert.That((float?)PreviewType.GetField("carriedHp", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(preview), Is.EqualTo(33f));
    }

    [UnityTest]
    public IEnumerator DefeatStaysOnBattleResultWithoutCompletingOrUnlockingMap()
    {
        OpenMap();
        yield return new EnterPlayMode();
        yield return null;
        var preview = (Component)UnityEngine.Object.FindFirstObjectByType(PreviewType);
        var view = preview.GetComponent(ViewType);
        ViewType.GetMethod("SelectNode").Invoke(view, new object[] { 1, 1 });
        ViewType.GetMethod("RequestConfirmation").Invoke(view, null);
        Assert.That(Call(preview, "SimulateEntrySaved"), Is.True);
        yield return WaitFor(() => Read(preview, "BattleReady"));
        Assert.That(Call(preview, "SimulateOutcome", false), Is.True);
        yield return null;
        Assert.That(Read(preview, "IsBusy"), Is.True);
        Assert.That(SceneManager.GetSceneByPath("Assets/Scenes/Battle.unity").isLoaded, Is.True);
        Assert.That(Read(preview, "Defeated"), Is.True);
        Assert.That(Call(preview, "SimulateFollowUpAndCompletionSaved"), Is.False);
        Assert.That(Call(preview, "SimulateEntrySaved"), Is.False);
        Assert.That(view.GetComponentsInChildren<Image>().Any(image => image.name == "CompletedCircle"), Is.False);
        Assert.That(view.GetComponentsInChildren<Button>().All(button => !button.interactable), Is.True);
        Assert.That(view.GetComponentInParent<Canvas>().enabled, Is.False);
    }

    [UnityTearDown]
    public IEnumerator LeavePlayMode()
    {
        if (Application.isPlaying) yield return new ExitPlayMode();
    }
}
