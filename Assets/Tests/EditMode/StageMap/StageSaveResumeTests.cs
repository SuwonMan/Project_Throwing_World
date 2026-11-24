using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

public class StageSaveResumeTests
{
    private static Type Store => Type.GetType("StageSaveSession, Assembly-CSharp", true);
    private static Type View => Type.GetType("StageStartSelectionView, Assembly-CSharp", true);
    private static Type Generator => Type.GetType("NodeMapStartGenerator, Assembly-CSharp", true);
    private const string ScenePath = "Assets/Scenes/Tests/StageSystem_Test.unity";

    [UnityTest]
    public IEnumerator ReloadPreservesMapAndCompletionThenLocksInterruptedTarget()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        yield return new EnterPlayMode();
        string directory = Path.Combine(Path.GetTempPath(), "StageResume_" + Guid.NewGuid().ToString("N"));
        Store.GetField("TestDirectoryOverride").SetValue(null, directory);
        yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
        yield return null;
        var view = (Component)UnityEngine.Object.FindFirstObjectByType(View);
        var buttons = view.GetComponentsInChildren<Button>();
        var first = buttons.Where(b => b.interactable).OrderBy(b => b.name).First();
        first.onClick.Invoke();
        var circle = first.transform.Find("SelectionCircle");
        var generator = (Component)UnityEngine.Object.FindFirstObjectByType(Generator);
        string path = (string)Generator.GetProperty("StageSavePath").GetValue(generator);
        var names = buttons.Select(b => b.name).OrderBy(n => n).ToArray();
        View.GetMethod("RequestConfirmation").Invoke(view, null);
        var pending = ((int row, int col)?)View.GetProperty("RequestedNode").GetValue(view);
        Assert.That((bool)View.GetMethod("BeginPreparedContent").Invoke(view, new object[] { pending.Value.row, pending.Value.col }), Is.True);
        Assert.That((bool)View.GetMethod("CompleteSavedContent").Invoke(view, new object[] { pending.Value.row, pending.Value.col }), Is.True);
        string completedSave = File.ReadAllText(path);
        yield return SceneManager.UnloadSceneAsync(SceneManager.GetSceneByPath(ScenePath));
        yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
        yield return null;
        view = (Component)UnityEngine.Object.FindFirstObjectByType(View);
        CollectionAssert.AreEqual(names, view.GetComponentsInChildren<Button>().Select(b => b.name).OrderBy(n => n).ToArray());
        Assert.That(File.ReadAllText(path), Is.EqualTo(completedSave), "Loading must not rewrite or reroll a saved map.");
        Assert.That(view.GetComponentsInChildren<Image>().Count(i => i.name == "CompletedCircle"), Is.EqualTo(1));
        var resumeType = Type.GetType("StageResumeController, Assembly-CSharp", true);
        resumeType.GetMethod("AcceptResume").Invoke(view.GetComponent(resumeType), null);
        var next = view.GetComponentsInChildren<Button>().First(b => b.interactable);
        next.onClick.Invoke();
        View.GetMethod("RequestConfirmation").Invoke(view, null);
        var interrupted = ((int row, int col)?)View.GetProperty("RequestedNode").GetValue(view);
        yield return SceneManager.UnloadSceneAsync(SceneManager.GetSceneByPath(ScenePath));
        yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
        yield return null;
        view = (Component)UnityEngine.Object.FindFirstObjectByType(View);
        Assert.That(View.GetProperty("RequestedNode").GetValue(view), Is.EqualTo(interrupted));
        Assert.That(view.GetComponentsInChildren<Button>().All(b => !b.interactable), Is.True);
        Assert.That((bool)View.GetMethod("CompleteSavedContent").Invoke(view, new object[] { interrupted.Value.row, interrupted.Value.col }), Is.False);
        Assert.That(view.GetComponentsInChildren<Image>().Count(i => i.name == "CompletedCircle"), Is.EqualTo(1));
    }

    [UnityTearDown]
    public IEnumerator Cleanup()
    {
        string directory = (string)Store.GetField("TestDirectoryOverride").GetValue(null);
        Store.GetField("TestDirectoryOverride").SetValue(null, null);
        if (Application.isPlaying) yield return new ExitPlayMode();
        if (!string.IsNullOrEmpty(directory) && Directory.Exists(directory)) Directory.Delete(directory, true);
    }
}
