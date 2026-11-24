using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ThrowingWorld.StageMap;
using ThrowingWorld.Unity;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

public class StageRecoveryIntegrationTests
{
    private const string MapPath = "Assets/Scenes/Tests/StageSystem_Test.unity";
    private const string BattlePath = "Assets/Scenes/Battle.unity";
    private static Type T(string name) => Type.GetType(name + ", Assembly-CSharp", true);
    private Component View => (Component)UnityEngine.Object.FindFirstObjectByType(T("StageStartSelectionView"));
    private Component Resume => View.GetComponent(T("StageResumeController"));
    private Component Preview => View.GetComponent(T("StageBattlePreview"));
    private object Call(Component obj, string method, params object[] args) => obj.GetType().GetMethod(method).Invoke(obj, args);
    private object Read(Component obj, string property) => obj.GetType().GetProperty(property).GetValue(obj);
    private string State => (string)Read(Resume, "State");
    private StageSaveData Data => (StageSaveData)Read(View, "SavedData");

    private IEnumerator WaitFor(Func<bool> condition)
    {
        float end = Time.realtimeSinceStartup + 40;
        while (!condition() && Time.realtimeSinceStartup < end) yield return null;
        Assert.That(condition(), Is.True);
    }
    [UnityTest]
    public IEnumerator RestartPreservesPlayerHpResetsEnemyAndHonorsPauseAndThreeSeconds()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        yield return new EnterPlayMode();
        T("StageSaveSession").GetField("TestDirectoryOverride").SetValue(null, Path.Combine(Path.GetTempPath(), "StageRecovery_" + Guid.NewGuid().ToString("N")));
        yield return EditorSceneManager.LoadSceneAsyncInPlayMode(MapPath, new LoadSceneParameters(LoadSceneMode.Additive));
        yield return null;
        Assert.That(View, Is.Not.Null);
        View.GetComponentsInChildren<Button>().First(b => b.interactable).onClick.Invoke();
        Call(View, "RequestConfirmation");
        Assert.That(Call(Preview, "SimulateEntrySaved"), Is.True);
        yield return WaitFor(() => (bool)Read(Preview, "BattleReady"));
        var battle = UnityEngine.Object.FindFirstObjectByType<BattleSessionInitializer>();
        battle.Character.State.SetCurrentHp(33);
        battle.Monster.State.SetCurrentHp(2);
        Call(Resume, "PauseContent");
        Assert.That(State, Is.EqualTo("Paused")); Assert.That(Time.timeScale, Is.Zero);
        Call(Resume, "ResumePaused");
        Assert.That(battle.Character.State.CurrentHp, Is.EqualTo(33));
        Assert.That(battle.Monster.State.CurrentHp, Is.EqualTo(2));
        Assert.That(Time.timeScale, Is.EqualTo(1));
        var target = Read(View, "RequestedNode");
        if (SceneManager.GetSceneByName("StageBattleResult").isLoaded)
            yield return SceneManager.UnloadSceneAsync(SceneManager.GetSceneByName("StageBattleResult"));
        if (SceneManager.GetSceneByPath(BattlePath).isLoaded)
            yield return SceneManager.UnloadSceneAsync(SceneManager.GetSceneByPath(BattlePath));
        yield return SceneManager.UnloadSceneAsync(SceneManager.GetSceneByPath(MapPath));
        yield return EditorSceneManager.LoadSceneAsyncInPlayMode(MapPath, new LoadSceneParameters(LoadSceneMode.Additive));
        yield return null;
        Assert.That(View, Is.Not.Null);
        Assert.That(State, Is.EqualTo("Prompt"));
        Call(Resume, "RequestAbandon"); Assert.That(State, Is.EqualTo("ConfirmAbandon"));
        Assert.That(Data.abandoned, Is.False);
        Call(Resume, "ShowPrompt");
        float started = Time.realtimeSinceStartup; Call(Resume, "AcceptResume");
        Assert.That(State, Is.EqualTo("Countdown"));
        Assert.That(View.GetComponentsInChildren<Button>().All(b => !b.interactable), Is.True);
        Assert.That(View.GetComponentInParent<ScrollRect>().enabled, Is.True);
        Call(View, "SelectNode", 1, 5); Call(View, "RequestConfirmation");
        Assert.That(Read(View, "RequestedNode"), Is.EqualTo(target));
        yield return new WaitForSecondsRealtime(1);
        Assert.That(State, Is.EqualTo("Countdown"));
        yield return WaitFor(() => (bool)Read(Preview, "BattleReady"));
        Assert.That(Time.realtimeSinceStartup - started, Is.GreaterThanOrEqualTo(3));
        battle = UnityEngine.Object.FindFirstObjectByType<BattleSessionInitializer>();
        Assert.That(battle.Character.State.CurrentHp, Is.EqualTo(33));
        Assert.That(battle.Monster.State.CurrentHp, Is.EqualTo(battle.Monster.State.MaxHp));

        Assert.That(Call(Preview, "SimulateOutcome", true), Is.True);
        var pending = ((int row, int col)?)Read(View, "RequestedNode");
        Assert.That(Call(View, "CompleteSavedContent", pending.Value.row, pending.Value.col), Is.False);
        if (SceneManager.GetSceneByName("StageBattleResult").isLoaded)
            yield return SceneManager.UnloadSceneAsync(SceneManager.GetSceneByName("StageBattleResult"));
        if (SceneManager.GetSceneByPath(BattlePath).isLoaded)
            yield return SceneManager.UnloadSceneAsync(SceneManager.GetSceneByPath(BattlePath));
        yield return SceneManager.UnloadSceneAsync(SceneManager.GetSceneByPath(MapPath));
        yield return EditorSceneManager.LoadSceneAsyncInPlayMode(MapPath, new LoadSceneParameters(LoadSceneMode.Additive));
        yield return null;
        Assert.That(View, Is.Not.Null); Call(Resume, "AcceptResume");
        Assert.That(SceneManager.GetSceneByPath(BattlePath).isLoaded, Is.False);
        Assert.That((bool)Read(Preview, "AwaitingFollowUp"), Is.True);
        // Test signal: external follow-up checkpoint succeeded, but node completion was interrupted.
        Assert.That(Call(View, "SaveCheckpoint", (Action<StageSaveData>)(d => d.followUpComplete = true)), Is.True);
        if (SceneManager.GetSceneByName("StageBattleResult").isLoaded)
            yield return SceneManager.UnloadSceneAsync(SceneManager.GetSceneByName("StageBattleResult"));
        if (SceneManager.GetSceneByPath(BattlePath).isLoaded)
            yield return SceneManager.UnloadSceneAsync(SceneManager.GetSceneByPath(BattlePath));
        yield return SceneManager.UnloadSceneAsync(SceneManager.GetSceneByPath(MapPath));
        yield return EditorSceneManager.LoadSceneAsyncInPlayMode(MapPath, new LoadSceneParameters(LoadSceneMode.Additive));
        yield return null;
        Assert.That(View, Is.Not.Null); Call(Resume, "AcceptResume");
        yield return WaitFor(() => State == "Result");
        Assert.That(View.GetComponentInParent<Canvas>().enabled, Is.False);
        Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("StageBattleResult"));
        Assert.That(UnityEngine.Object.FindFirstObjectByType<BattleSessionInitializer>(), Is.Null);
        Assert.That(Data.completed.Count, Is.EqualTo(1));
        Assert.That(Call(Preview, "SimulateFollowUpAndCompletionSaved"), Is.False);
        if (SceneManager.GetSceneByName("StageBattleResult").isLoaded)
            yield return SceneManager.UnloadSceneAsync(SceneManager.GetSceneByName("StageBattleResult"));
        if (SceneManager.GetSceneByPath(BattlePath).isLoaded)
            yield return SceneManager.UnloadSceneAsync(SceneManager.GetSceneByPath(BattlePath));
        yield return SceneManager.UnloadSceneAsync(SceneManager.GetSceneByPath(MapPath));
        yield return EditorSceneManager.LoadSceneAsyncInPlayMode(MapPath, new LoadSceneParameters(LoadSceneMode.Additive));
        yield return null;
        Assert.That(View, Is.Not.Null); Call(Resume, "AcceptResume");
        Assert.That(State, Is.EqualTo("Result"));
        Assert.That(View.GetComponentInParent<Canvas>().enabled, Is.False);
        Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("StageBattleResult"));
        Assert.That(UnityEngine.Object.FindFirstObjectByType<BattleSessionInitializer>(), Is.Null);
        Assert.That(Data.completed.Count, Is.EqualTo(1));
        Call(Resume, "AcknowledgeResult");
        yield return WaitFor(() => !(bool)Read(Preview, "IsBusy"));
        Assert.That(View.GetComponentInParent<Canvas>().enabled, Is.True);
        Assert.That(Data.resultPending, Is.False);
        Assert.That(View.GetComponentsInChildren<Button>().Any(b => b.interactable), Is.True);
    }

    [UnityTest]
    public IEnumerator OnePercentBattleForcesDefeatAndAbandonNeedsSecondConfirmation()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        yield return new EnterPlayMode();
        T("StageSaveSession").GetField("TestDirectoryOverride").SetValue(null, Path.Combine(Path.GetTempPath(), "StageRecovery_" + Guid.NewGuid().ToString("N")));
        yield return EditorSceneManager.LoadSceneAsyncInPlayMode(MapPath, new LoadSceneParameters(LoadSceneMode.Additive));
        yield return null;
        Assert.That(View, Is.Not.Null);
        View.GetComponentsInChildren<Button>().First(b => b.interactable).onClick.Invoke();
        Call(View, "RequestConfirmation");
        Assert.That(Call(Preview, "SimulateEntrySaved"), Is.True);
        yield return WaitFor(() => (bool)Read(Preview, "BattleReady"));
        var battle = UnityEngine.Object.FindFirstObjectByType<BattleSessionInitializer>();
        battle.Character.State.SetCurrentHp(battle.Character.State.MaxHp * 0.01f);
        if (SceneManager.GetSceneByName("StageBattleResult").isLoaded)
            yield return SceneManager.UnloadSceneAsync(SceneManager.GetSceneByName("StageBattleResult"));
        if (SceneManager.GetSceneByPath(BattlePath).isLoaded)
            yield return SceneManager.UnloadSceneAsync(SceneManager.GetSceneByPath(BattlePath));
        yield return SceneManager.UnloadSceneAsync(SceneManager.GetSceneByPath(MapPath));
        yield return EditorSceneManager.LoadSceneAsyncInPlayMode(MapPath, new LoadSceneParameters(LoadSceneMode.Additive));
        yield return null;
        Assert.That(View, Is.Not.Null); Call(Resume, "AcceptResume");
        Assert.That(State, Is.EqualTo("Defeated"));
        Assert.That(Data.outcome, Is.EqualTo("defeat")); Assert.That(Data.completed.Count, Is.Zero);
        Assert.That(SceneManager.GetSceneByPath(BattlePath).isLoaded, Is.False);
        if (SceneManager.GetSceneByName("StageBattleResult").isLoaded)
            yield return SceneManager.UnloadSceneAsync(SceneManager.GetSceneByName("StageBattleResult"));
        if (SceneManager.GetSceneByPath(BattlePath).isLoaded)
            yield return SceneManager.UnloadSceneAsync(SceneManager.GetSceneByPath(BattlePath));
        yield return SceneManager.UnloadSceneAsync(SceneManager.GetSceneByPath(MapPath));
        yield return EditorSceneManager.LoadSceneAsyncInPlayMode(MapPath, new LoadSceneParameters(LoadSceneMode.Additive));
        yield return null;
        Assert.That(View, Is.Not.Null); Call(Resume, "RequestAbandon"); Call(Resume, "ConfirmAbandon");
        Assert.That(State, Is.EqualTo("Abandoned"));
        if (SceneManager.GetSceneByName("StageBattleResult").isLoaded)
            yield return SceneManager.UnloadSceneAsync(SceneManager.GetSceneByName("StageBattleResult"));
        if (SceneManager.GetSceneByPath(BattlePath).isLoaded)
            yield return SceneManager.UnloadSceneAsync(SceneManager.GetSceneByPath(BattlePath));
        yield return SceneManager.UnloadSceneAsync(SceneManager.GetSceneByPath(MapPath));
        yield return EditorSceneManager.LoadSceneAsyncInPlayMode(MapPath, new LoadSceneParameters(LoadSceneMode.Additive));
        yield return null;
        Assert.That(View, Is.Not.Null); Assert.That(State, Is.EqualTo("Abandoned"));
        Assert.That(Data.abandoned, Is.True);
    }

    [UnityTearDown]
    public IEnumerator Cleanup()
    {
        string dir = (string)T("StageSaveSession").GetField("TestDirectoryOverride").GetValue(null);
        T("StageSaveSession").GetField("TestDirectoryOverride").SetValue(null, null);
        Time.timeScale = 1;
        if (Application.isPlaying) yield return new ExitPlayMode();
        if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) Directory.Delete(dir, true);
    }
}
