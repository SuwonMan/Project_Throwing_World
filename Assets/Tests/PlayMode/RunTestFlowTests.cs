using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ThrowingWorld.Unity;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

public class RunTestFlowTests
{
    private static Button ButtonNamed(string name) => GameObject.Find(name).GetComponent<Button>();
    private static string Status => GameObject.Find("Run Data").GetComponent<Text>().text;

    private static void Click(Button button)
    {
        ExecuteEvents.Execute(button.gameObject, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
    }

    private static IEnumerator WaitForScene(string name)
    {
        float deadline = Time.realtimeSinceStartup + 30;
        while (SceneManager.GetActiveScene().name != name)
        {
            Assert.Less(Time.realtimeSinceStartup, deadline, "Waiting for " + name);
            yield return null;
        }
        yield return null;
    }

#if UNITY_EDITOR
    private string testSaveDirectory;

    [SetUp]
    public void IsolateRunSaves()
    {
        testSaveDirectory = Path.Combine(Path.GetTempPath(), "BattleTestFlow_" + System.Guid.NewGuid().ToString("N"));
        RunSaveStore.TestDirectoryOverride = testSaveDirectory;
    }
#endif

    [UnityTearDown]
    public IEnumerator Cleanup()
    {
        if (GameManager.Instance != null) Object.Destroy(GameManager.Instance.gameObject);
        // 씬을 넘어 남는 전환 연출(ScreenWipe)이 덮이거나 걷히는 중이면 다음 테스트의 입력 판정을 가리므로 함께 지웁니다.
        if (Object.FindAnyObjectByType<ScreenWipe>() is { } wipe) Object.Destroy(wipe.gameObject);
        yield return null;
#if UNITY_EDITOR
        RunSaveStore.TestDirectoryOverride = null;
        if (Directory.Exists(testSaveDirectory)) Directory.Delete(testSaveDirectory, true);
#endif
    }

    [UnityTest]
    public IEnumerator ButtonsCarryDamageThroughVictoryDefeatAndRestart()
    {
        yield return RunScenes.LoadAsync(GameManager.Lobby);
        yield return null;
        Assert.IsFalse(ButtonNamed("Enter Battle").IsInteractable());
        Click(ButtonNamed("Battle Test Start"));
        var manager = GameManager.Instance;
        var run = manager.CurrentRun;
        StringAssert.Contains("pc_hero    Phase: Battle Test", Status);
        StringAssert.Contains("HP  50 / 50", Status);
        StringAssert.Contains("Max HP  Lv. 1 / 5    50", Status);
        StringAssert.Contains("Max stamina  Lv. 1 / 5    50", Status);
        StringAssert.Contains("Stamina regen  Lv. 1 / 5    10/s", Status);
        var view = Object.FindAnyObjectByType<RunTestView>();
        var catalog = (CombatantCatalog)typeof(RunTestView)
            .GetField("catalog", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(view);
        int initialGold = catalog.GetInitialCharacterGold(run.Character.CharacterId);
        Assert.That(run.Gold, Is.EqualTo(initialGold));
        var rewards = RewardCatalog.Load();
        var expectedIds = rewards.NewRunWeapons();
        var expectedSkills = expectedIds.Select(id =>
        {
            Assert.That(rewards.startingLoadout.Catalog.TryGetSkill(id, out var skill), Is.True);
            return skill;
        }).ToArray();
        Assert.That(run.Slots.Select(slot => slot.SkillId), Is.EqualTo(expectedIds));
        StringAssert.Contains($"Gold  {initialGold}     Slots  {expectedSkills.Length}", Status);
        for (int i = 0; i < run.Slots.Count; i++)
        {
            var slot = run.Slots[i];
            StringAssert.Contains($"Slot {i + 1}    {slot.SkillId}    #{slot.InstanceId}    Enhance +0    Combo None", Status);
        }
        Assert.That(run.Slots.Select(slot => slot.InstanceId).Distinct().Count(), Is.EqualTo(expectedSkills.Length));
        var enter = ButtonNamed("Enter Battle");
        Click(enter);
        Click(enter);
        yield return WaitForScene(GameManager.Arena);
        var battle = Object.FindAnyObjectByType<BattleSessionInitializer>();
        var buttons = Object.FindAnyObjectByType<CharacterSkillUI>().GetComponentsInChildren<Button>();
        Assert.AreEqual(run.Slots.Count, buttons.Length);
        Assert.AreEqual(run.Character.CurrentHp, battle.Character.State.CurrentHp);
        float deadline = Time.realtimeSinceStartup + 40;
        while (battle.Character.State.CurrentHp == run.Character.MaxHp || !buttons[0].IsInteractable())
        {
            Assert.Less(Time.realtimeSinceStartup, deadline, "Waiting for damage and a ready skill");
            yield return null;
        }
        Click(buttons[0]);
        Assert.Greater(battle.CharacterSkills.GetRemainingCooldown(1), 0);
        Assert.AreEqual(0, battle.CharacterSkills.GetRemainingCooldown(3));
        battle.Monster.State.SetCurrentHp(0);
        battle.Events.PublishDeath(battle.Monster.UnitId);
        yield return WaitForScene(GameManager.Lobby);
        Assert.AreSame(manager, GameManager.Instance);
        Assert.AreSame(run, manager.CurrentRun);
        StringAssert.Contains("Victory", Status);
        float hp = run.Character.CurrentHp;
        Assert.That(hp, Is.InRange(1f, run.Character.MaxHp - 1));
        StringAssert.Contains($"HP  {hp} / 50", Status);
        Debug.Log($"RunTest verified victory HP {hp}/50.");
        var initialCooldowns = new float[run.Slots.Count];
        void RecordCooldowns(Scene scene, LoadSceneMode mode)
        {
            if (scene.name != GameManager.Arena) return;
            var skills = Object.FindAnyObjectByType<BattleSessionInitializer>().CharacterSkills;
            for (int i = 0; i < initialCooldowns.Length; i++)
                initialCooldowns[i] = skills.GetRemainingCooldown(i + 1);
        }
        SceneManager.sceneLoaded += RecordCooldowns;
        try
        {
            Click(ButtonNamed("Enter Battle"));
            yield return WaitForScene(GameManager.Arena);
        }
        finally { SceneManager.sceneLoaded -= RecordCooldowns; }
        CollectionAssert.AreEqual(expectedSkills.Select(skill => skill.MaxCooldownSec).ToArray(), initialCooldowns);
        battle = Object.FindAnyObjectByType<BattleSessionInitializer>();
        Assert.AreEqual(hp, battle.Character.State.CurrentHp);
        Assert.AreEqual(run.Character.MaxStamina, battle.Character.State.CurrentStamina);
        yield return WaitForScene(GameManager.Lobby);
        StringAssert.Contains("Defeat", Status);
        StringAssert.Contains("HP  0 / 50", Status);
        Assert.IsFalse(ButtonNamed("Enter Battle").IsInteractable());
        Click(ButtonNamed("Battle Test Start"));
        Assert.AreNotSame(run, manager.CurrentRun);
        StringAssert.Contains("HP  50 / 50", Status);
        Assert.IsTrue(ButtonNamed("Enter Battle").IsInteractable());
    }

    [UnityTest]
    public IEnumerator OriginalBattleStartsIndependently()
    {
        yield return SceneManager.LoadSceneAsync("Battle");
        yield return null;
        var battle = Object.FindAnyObjectByType<BattleSessionInitializer>();
        Assert.AreEqual("pc_hero", battle.Character.UnitId);
        Assert.AreEqual(battle.Character.State.MaxHp, battle.Character.State.CurrentHp);
        Assert.IsNotNull(battle.Monster);
        Assert.IsTrue(battle.CharacterSkills.IsRunning);
        Assert.IsTrue(GameManager.Instance == null);
    }
}
