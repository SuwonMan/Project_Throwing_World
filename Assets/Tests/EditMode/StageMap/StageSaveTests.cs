using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ThrowingWorld.StageMap;
using UnityEditor;
using UnityEngine;

public class StageSaveTests
{
    private string directory;
    private Dictionary<(int row, int col), HashSet<(int row, int col)>> graph;
    private List<int[]> routes;
    private Type sessionType;
    private Type bindingType;

    [SetUp]
    public void Setup()
    {
        directory = Path.Combine(Path.GetTempPath(), "StageSaveTests_" + Guid.NewGuid().ToString("N"));
        sessionType = Type.GetType("StageSaveSession, Assembly-CSharp", true);
        bindingType = Type.GetType("StageSaveBinding, Assembly-CSharp", true);
        var generator = Type.GetType("NodeMapStartGenerator, Assembly-CSharp", true);
        routes = new List<int[]>();
        var args = new object[] { AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/05.Data/FallbackMap_D2.csv").text, routes, null, default(Vector2Int) };
        Assert.That(generator.GetMethod("LoadFallback", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, args), Is.Null);
        graph = (Dictionary<(int, int), HashSet<(int, int)>>)args[2].GetType().GetField("Next").GetValue(args[2]);
    }

    [TearDown]
    public void Cleanup() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }

    private object Session() => Activator.CreateInstance(sessionType, Path.Combine(directory, "progress.json"));
    private object Invoke(object session, string method, params object[] args) => sessionType.GetMethod(method).Invoke(session, args);
    private StageSaveData Create()
    {
        var content = StageContentAllocator.Allocate(graph, new System.Random(123).Next, new System.Random(456).Next).Content;
        return (StageSaveData)bindingType.GetMethod("Create").Invoke(null, new object[] { routes, content });
    }
    private void Complete(StageStartSelection state, (int row, int col) node)
    {
        Assert.That(state.TrySelect(node), Is.True); state.TryRequestConfirmation(); state.TryConfirmSaved(node);
        state.TryBeginContent(node); state.TryCompleteSaved(node);
    }

    [Test]
    public void RoundTripPreservesMapContentAndCompletedPath()
    {
        var session = Session();
        var data = Create();
        Invoke(session, "Save", data);
        var state = new StageStartSelection(graph);
        Complete(state, (1, 4)); Complete(state, (2, 3));
        Invoke(session, "SaveProgress", state, null);
        var loaded = (StageSaveData)Invoke(Session(), "Load");
        Assert.That(loaded.stageId, Is.EqualTo(data.stageId));
        CollectionAssert.AreEqual(data.content.Select(n => (n.row, n.col, n.type)), loaded.content.Select(n => (n.row, n.col, n.type)));
        for (int i = 0; i < 5; i++) CollectionAssert.AreEqual(routes[i], loaded.routes[i].columns);
        var restored = StageStartSelection.Restore(graph, loaded);
        Assert.That(restored.Current, Is.EqualTo((2, 3)));
        Assert.That(restored.IsCompleted((1, 4)), Is.True);
        Assert.That(restored.CanSelect((3, 3)), Is.True);
        Assert.That(restored.CanSelect((1, 1)), Is.False);
        Assert.That(File.Exists(Path.Combine(directory, "progress.json.tmp")), Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void PendingTargetIsRestoredWithoutCompletingIt(bool active)
    {
        var session = Session(); Invoke(session, "Save", Create());
        var state = new StageStartSelection(graph);
        state.TrySelect((1, 1)); state.TryRequestConfirmation(); state.TryConfirmSaved((1, 1));
        if (active) state.TryBeginContent((1, 1));
        Invoke(session, "SaveProgress", state, active ? "victory" : null);
        var loaded = (StageSaveData)Invoke(Session(), "Load");
        var restored = StageStartSelection.Restore(graph, loaded);
        Assert.That(restored.Confirmed, Is.EqualTo((1, 1)));
        Assert.That(restored.ContentActive, Is.EqualTo(active));
        Assert.That(restored.IsCompleted((1, 1)), Is.False);
        Assert.That(restored.CanSelect((1, 4)), Is.False);
    }

    [Test]
    public void CorruptAndUnsupportedSavesAreRejectedWithoutOverwrite()
    {
        var session = Session(); var data = Create(); Invoke(session, "Save", data);
        string path = Path.Combine(directory, "progress.json");
        string broken = File.ReadAllText(path).Replace(data.stageId, "tampered");
        File.WriteAllText(path, broken);
        Assert.Throws<TargetInvocationException>(() => Invoke(Session(), "Load"));
        Assert.That(File.ReadAllText(path), Is.EqualTo(broken));
        data.version = 99; Invoke(session, "Save", data);
        Assert.Throws<TargetInvocationException>(() => Invoke(Session(), "Load"));
    }

    [Test]
    public void FailedCommitDoesNotChangePublishedDataAndInterruptedInitialSaveIsNotNewGame()
    {
        var session = Session(); var data = Create(); Invoke(session, "Save", data);
        string path = Path.Combine(directory, "progress.json");
        string before = File.ReadAllText(path);
        var candidate = Create();
        using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Throws<TargetInvocationException>(() => Invoke(session, "Save", candidate));
        Assert.That(File.ReadAllText(path), Is.EqualTo(before));
        Assert.That(((StageSaveData)sessionType.GetProperty("Data").GetValue(session)).stageId, Is.EqualTo(data.stageId));
        File.Delete(path);
        Assert.Throws<TargetInvocationException>(() => Invoke(Session(), "Load"));
    }

    [Test]
    public void InvalidCompletedPathAndPendingTargetAreRejected()
    {
        var data = Create();
        data.completed.Add(new StageSavedCoordinate(2, 3));
        Assert.Throws<ArgumentException>(() => StageStartSelection.Restore(graph, data));
        data.completed.Clear(); data.hasPending = true; data.pending = new StageSavedCoordinate(5, 4);
        Assert.Throws<ArgumentException>(() => StageStartSelection.Restore(graph, data));
    }

    [Test]
    public void CorruptedPrimaryRecoversPreviousSnapshotAndPreservesBackup()
    {
        var session = Session(); var first = Create(); Invoke(session, "Save", first);
        var second = Create(); Invoke(session, "Save", second);
        string path = Path.Combine(directory, "progress.json");
        string backup = File.ReadAllText(path + ".bak");
        File.WriteAllText(path, "broken");
        var recovery = Session();
        var data = (StageSaveData)Invoke(recovery, "Load");
        Assert.That(data.stageId, Is.EqualTo(first.stageId));
        Assert.That((bool)sessionType.GetProperty("RecoveredBackup").GetValue(recovery), Is.True);
        Invoke(recovery, "Save", data);
        Assert.That(File.ReadAllText(path + ".bak"), Is.EqualTo(backup));
        Assert.That(((StageSaveData)Invoke(Session(), "Load")).stageId, Is.EqualTo(first.stageId));
    }

    [Test]
    public void AbandonTombstoneSurvivesRecoveryOfOlderBackup()
    {
        var session = Session(); Invoke(session, "Save", Create());
        Invoke(session, "Abandon");
        File.WriteAllText(Path.Combine(directory, "progress.json"), "broken");
        Assert.That(((StageSaveData)Invoke(Session(), "Load")).abandoned, Is.True);
    }

    [Test]
    public void SemanticallyInvalidPrimaryAlsoRecoversValidatedBackup()
    {
        var store = Session(); var first = Create(); Invoke(store, "Save", first);
        var invalid = Create(); Invoke(store, "Save", invalid);
        var reader = Session();
        sessionType.GetProperty("ValidateSnapshot").SetValue(reader, (Action<StageSaveData>)(data =>
        { if (data.stageId == invalid.stageId) throw new InvalidDataException("Invalid graph fixture"); }));
        var recovered = (StageSaveData)Invoke(reader, "Load");
        Assert.That(recovered.stageId, Is.EqualTo(first.stageId));
        Assert.That(recovered.hasPending, Is.False, "Never manufacture a lost move target.");
    }

    [Test]
    public void ConfirmedLayerPreparationResumesSavedStructureWithoutReplayingBoss()
    {
        var data = Create();
        var catalog = new[] {
            new StageRegionDefinition { themeId="LAND", themeName="육지", order=1, regionId="LAND_01", regionName="평원" },
            new StageRegionDefinition { themeId="LAND", themeName="육지", order=2, regionId="LAND_02", regionName="협곡" },
            new StageRegionDefinition { themeId="LAND", themeName="육지", order=3, regionId="LAND_03", regionName="화산" }
        };
        StageRunProgress.Start(data, catalog); StagePrototypeEvents.Assign(data, (min,max) => min);
        var store = Session(); Invoke(store, "Save", data);
        var selection = new StageStartSelection(graph);
        for (int row = 1; row <= 8; row++) Complete(selection, (row, routes[0][row-1]));
        Complete(selection, (9,0)); Invoke(store, "SaveProgress", selection, null);
        var checkpoint = (StageSaveData)Invoke(store, "CopyData");
        StageRunProgress.ConfirmNext(checkpoint);
        checkpoint.nextRoutes = checkpoint.routes;
        Invoke(store, "Save", checkpoint);
        var resumed = Session(); var loaded = (StageSaveData)Invoke(resumed, "Load");
        Assert.That(loaded.nextLayerConfirmed, Is.True); Assert.That(loaded.completedLayers, Is.EqualTo(1));
        var go = new GameObject("LayerPreparationTest");
        try
        {
            var generatorType = Type.GetType("NodeMapStartGenerator, Assembly-CSharp", true);
            var generator = go.AddComponent(generatorType);
            generatorType.GetMethod("PrepareNextLayer").Invoke(generator, new[] { resumed });
            var next = (StageSaveData)Invoke(Session(), "Load");
            Assert.That(next.layer, Is.EqualTo(2)); Assert.That(next.runId, Is.EqualTo(data.runId));
            Assert.That(next.stageId, Is.Not.EqualTo(data.stageId)); Assert.That(next.completed.Count, Is.Zero);
            for (int row=0; row<5; row++) CollectionAssert.AreEqual(routes[row], next.routes[row].columns);
            StagePrototypeEvents.Validate(next);
        }
        finally { UnityEngine.Object.DestroyImmediate(go); }
    }
}
