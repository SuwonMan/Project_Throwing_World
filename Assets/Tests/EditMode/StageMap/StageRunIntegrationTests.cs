using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ThrowingWorld.StageMap;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

public class StageRunIntegrationTests
{
    private const string MapPath = "Assets/Scenes/Tests/StageSystem_Test.unity";
    private static Type T(string name) => Type.GetType(name + ", Assembly-CSharp", true);
    private Component View => (Component)UnityEngine.Object.FindFirstObjectByType(T("StageStartSelectionView"));
    private Component Run => View.GetComponent(T("StageRunController"));
    private Component UI => View.GetComponent(T("StageResumeController"));
    private object Read(Component obj, string property) => obj.GetType().GetProperty(property).GetValue(obj);
    private object Call(Component obj, string method, params object[] args) => obj.GetType().GetMethod(method).Invoke(obj, args);
    private StageSaveData Data => (StageSaveData)Read(View, "SavedData");
    private string State => (string)Read(UI, "State");

    [UnityTest]
    public IEnumerator ThreeLayerPrototypePreservesSnapshotsAndWaitsForConfirmation()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        yield return new EnterPlayMode();
        string dir = Path.Combine(Path.GetTempPath(), "StageRun_" + Guid.NewGuid().ToString("N"));
        T("StageSaveSession").GetField("TestDirectoryOverride").SetValue(null, dir);
        yield return EditorSceneManager.LoadSceneAsyncInPlayMode(MapPath, new LoadSceneParameters(LoadSceneMode.Additive));
        yield return null;
        Assert.That(Data.themeId, Is.EqualTo("LAND"));
        CollectionAssert.AreEqual(new[] { "평원", "협곡", "화산" }, Data.regionNames);
        string runId = Data.runId;
        for (int layer = 1; layer <= 3; layer++)
        {
            Assert.That(Data.layer, Is.EqualTo(layer)); Assert.That(Data.runId, Is.EqualTo(runId));
            string mapId = Data.stageId;
            string frozen = JsonUtility.ToJson(Data);
            if (SceneManager.sceneCount == 1) SceneManager.CreateScene("StageRunTestHost");
            yield return SceneManager.UnloadSceneAsync(SceneManager.GetSceneByPath(MapPath));
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(MapPath, new LoadSceneParameters(LoadSceneMode.Additive));
            yield return null;
            Assert.That(JsonUtility.ToJson(Data), Is.EqualTo(frozen), "Reload must preserve map and event situations.");
            Call(UI, "AcceptResume");
            for (int row = 1; row <= 9; row++)
            {
                var button = View.GetComponentsInChildren<Button>().Where(b => b.interactable).OrderBy(b => b.name).First();
                button.onClick.Invoke(); Call(View, "RequestConfirmation");
                var node = ((int row, int col)?)Read(View, "RequestedNode");
                Assert.That(Call(View, "BeginPreparedContent", node.Value.row, node.Value.col), Is.True);
                Assert.That(Call(View, "CompleteSavedContent", node.Value.row, node.Value.col), Is.True);
            }
            Assert.That(Data.stageId, Is.EqualTo(mapId)); Assert.That(Data.completedLayers, Is.EqualTo(layer));
            Assert.That(View.GetComponentsInChildren<Button>().All(b => !b.interactable), Is.True);
            if (layer == 3)
            {
                Assert.That(State, Is.EqualTo("RunSuccess")); Assert.That(Data.runOutcome, Is.EqualTo("success"));
                Call(Run, "ConfirmNextLayer"); Assert.That(Data.stageId, Is.EqualTo(mapId));
                break;
            }
            Assert.That(State, Is.EqualTo("LayerComplete"));
            if (SceneManager.sceneCount == 1) SceneManager.CreateScene("StageRunTestHost");
            yield return SceneManager.UnloadSceneAsync(SceneManager.GetSceneByPath(MapPath));
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(MapPath, new LoadSceneParameters(LoadSceneMode.Additive));
            yield return null; Call(UI, "AcceptResume");
            Assert.That(State, Is.EqualTo("LayerComplete")); Assert.That(Data.stageId, Is.EqualTo(mapId));
            if (layer == 1)
            {
                string path = Path.Combine(dir, "FiveRoutes.json");
                using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
                    Call(Run, "ConfirmNextLayer");
                Assert.That(State, Is.EqualTo("LayerFailure")); Assert.That(Data.layer, Is.EqualTo(1));
                Assert.That(Data.nextLayerConfirmed, Is.False);
                Call(Run, "EnterNextLayer");
            }
            else Call(Run, "ConfirmNextLayer");
            float end = Time.realtimeSinceStartup + 40;
            while (Time.realtimeSinceStartup < end && (View == null || Data.layer != layer + 1 || State != "Idle")) yield return null;
            Assert.That(Data.layer, Is.EqualTo(layer + 1)); Assert.That(State, Is.EqualTo("Idle"));
            Assert.That(Data.stageId, Is.Not.EqualTo(mapId)); Assert.That(Data.completed.Count, Is.Zero);
        }
    }

    [UnityTearDown]
    public IEnumerator Cleanup()
    {
        string dir = (string)T("StageSaveSession").GetField("TestDirectoryOverride").GetValue(null);
        T("StageSaveSession").GetField("TestDirectoryOverride").SetValue(null, null);
        if (Application.isPlaying) yield return new ExitPlayMode();
        if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) Directory.Delete(dir, true);
    }
}
