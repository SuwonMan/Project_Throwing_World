using System.Collections;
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

    [UnityTearDown]
    public IEnumerator Cleanup()
    {
        if (GameManager.Instance != null) Object.Destroy(GameManager.Instance.gameObject);
        yield return null;
    }

    [UnityTest]
    public IEnumerator ButtonsCarryDamageThroughVictoryDefeatAndRestart()
    {
        yield return SceneManager.LoadSceneAsync(GameManager.Lobby);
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
        StringAssert.Contains($"Gold  {initialGold}     Slots  5", Status);
        for (int i = 0; i < run.Slots.Count; i++)
        {
            var slot = run.Slots[i];
            StringAssert.Contains($"Slot {i + 1}    {slot.SkillId}    #{slot.InstanceId}    Enhance +0    Combo None", Status);
        }
        Assert.AreEqual(5, run.Slots.Count);
        Assert.AreEqual(run.Slots[0].SkillId, run.Slots[2].SkillId);
        Assert.AreNotEqual(run.Slots[0].InstanceId, run.Slots[2].InstanceId);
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
        while (SceneManager.GetActiveScene().name == GameManager.Arena)
        {
            Assert.Less(Time.realtimeSinceStartup, deadline, "Waiting for victory");
            if (buttons[1].IsInteractable()) Click(buttons[1]);
            if (buttons[3].IsInteractable() && battle.Character.State.CurrentStamina >= 25) Click(buttons[3]);
            yield return null;
        }
        yield return null;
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
        CollectionAssert.AreEqual(new[] { 1.5f, 2f, 1.5f, 0.5f, 0.5f }, initialCooldowns);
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
