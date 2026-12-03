#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using ThrowingWorld.Core;
using ThrowingWorld.Unity;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

// 안내가 켜진 상태에서 지도 1 → 전투 1 → 보상 → 3번 슬롯 장착을 지납니다.
// 조작 단계는 강조 대상의 화면 위치에 레이캐스트해서 누르므로, 마스크가 막으면 실패합니다.
public sealed class TutorialGuidePlayTests
{
    private string saveRoot;
    private float timeScale;

    private static GameManager Manager => GameManager.Instance;
    private static TutorialGuide Guide => TutorialDirector.Current.Guide;

    [SetUp]
    public void IsolateSaves()
    {
        saveRoot = Path.Combine(Path.GetTempPath(), "TutorialGuide_" + Guid.NewGuid().ToString("N"));
        RunSaveStore.TestDirectoryOverride = saveRoot;
        timeScale = Time.timeScale;
    }

    [UnityTearDown]
    public IEnumerator CleanUp()
    {
        if (TutorialDirector.Current != null) Object.Destroy(TutorialDirector.Current.gameObject);
        if (Manager != null) Object.Destroy(Manager.gameObject);
        yield return null;
        Time.timeScale = timeScale;
        RunSaveStore.TestDirectoryOverride = null;
        if (Directory.Exists(saveRoot)) Directory.Delete(saveRoot, true);
    }

    [UnityTest]
    public IEnumerator GuideRunsFromTheFirstMapThroughTheShop()
    {
        yield return RunScenes.LoadAsync(RunScenes.Build.Lobby);
        yield return null;
        TutorialDirector.Launch();
        yield return WaitForScene(RunScenes.Tutorial.Map);

        // 지도 1: 대사 없이 첫 노드를 가리킵니다. 같은 노드를 두 번 눌러 진입합니다.
        yield return Step("map1_enter_battle");
        Assert.That(Guide.Overlay.CursorVisible, Is.True);
        Assert.That(Guide.Overlay.DialogueVisible, Is.False);
        yield return EnterNode("map_node_1");

        yield return Step("b1_press_slot_1");
        var battle = Object.FindAnyObjectByType<BattleSessionInitializer>();
        var hero = battle.Character.State;
        var goblin = battle.Monster.State;
        Assert.That(Time.timeScale, Is.Zero);
        Assert.That(goblin.MaxHp, Is.EqualTo(20));
        Assert.That(hero.MaxStamina, Is.EqualTo(20));
        Assert.That(Guide.Overlay.CursorVisible, Is.True);
        Assert.That(Guide.Overlay.SpeakerVisible, Is.False, "나레이션은 화자 이름이 없습니다.");
        Assert.That(Guide.Overlay.PortraitSprite, Is.Null);
        Assert.That(Blocked("skill_slot_2"), Is.True, "안내하지 않은 슬롯은 눌리지 않습니다.");
        yield return Press("skill_slot_1");

        yield return Step("b1_stamina");
        Assert.That(Time.timeScale, Is.Zero);
        Assert.That(hero.CurrentStamina, Is.LessThan(15));
        Assert.That(Guide.Overlay.CursorVisible, Is.False);
        Tap();

        yield return Step("b1_press_slot_2");
        Assert.That(Time.timeScale, Is.Zero);
        Assert.That(hero.CurrentStamina, Is.GreaterThanOrEqualTo(15));
        Assert.That(hero.CurrentHp, Is.EqualTo(hero.MaxHp), "첫 전투의 고블린은 공격하지 않습니다.");
        yield return Press("skill_slot_2");

        // 승리하면 보상 화면에서 대화가 이어집니다.
        var speakers = new List<(string id, bool speaker, string sprite)>();
        foreach (var id in new[] { "r1_found", "r1_hesitate", "r1_justify", "r1_silence", "r1_explain" })
        {
            yield return Step(id);
            Assert.That(Time.timeScale, Is.Zero);
            speakers.Add((id, Guide.Overlay.SpeakerVisible, Guide.Overlay.PortraitSprite?.name));
            if (id == "r1_found") Assert.That(Guide.Overlay.PortraitMirrored, Is.False);
            if (id == "r1_hesitate") Assert.That(Guide.Overlay.PortraitMirrored, Is.True, "주인공만 좌우반전합니다.");
            Tap();
        }
        Assert.That(speakers[0].sprite, Is.EqualTo("mystery"));
        Assert.That(speakers[1].sprite, Is.EqualTo("Idle_0"));
        Assert.That(speakers[4].speaker, Is.False);

        yield return Step("r1_take_all");
        Assert.That(Guide.Overlay.CursorVisible, Is.True);
        yield return Press("reward_take_all");

        yield return Step("e1_slots");
        Tap();
        yield return Step("e1_pick_slot_3");
        Assert.That(Blocked("equip_main_1"), Is.True);
        yield return Press("equip_main_3");
        yield return Step("e1_confirm");
        Assert.That(Guide.Overlay.DialogueVisible, Is.False);
        yield return Press("equip_confirm");

        // 지도 2: 상태창을 열고 닫은 뒤 이벤트 노드로 갑니다. 지도에서는 시간을 멈추지 않습니다.
        yield return Step("map2_clear");
        Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(RunScenes.Tutorial.Map));
        Assert.That(Time.timeScale, Is.EqualTo(timeScale));
        Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(150));
        Assert.That(Manager.CurrentRun.Slots[2].SkillId, Is.EqualTo("SK_CLUB"));
        Tap();
        yield return Step("map2_open_status");
        Assert.That(Blocked("map_node_2"), Is.True);
        yield return Press("map_status_button");
        yield return Step("map2_close_status");
        Assert.That(Guide.Overlay.CursorVisible, Is.True);
        yield return Press("status_close");
        yield return Step("map2_enter_event");
        yield return EnterNode("map_node_2");

        // 이벤트: 대화 뒤에 버튼을 누르고 결과를 확인합니다.
        foreach (var id in new[] { "ev_look", "ev_agree", "ev_shout", "ev_trap", "ev_really", "ev_excuse", "ev_doubt", "ev_hurry" })
        {
            yield return Step(id);
            Assert.That(Guide.Overlay.BodyTextSize, Is.EqualTo(id == "ev_shout" ? 80 : 40), id);
            Assert.That(Guide.Overlay.BodyBold, Is.EqualTo(id == "ev_shout"), id);
            Tap();
        }
        yield return Step("ev_choose");
        Assert.That(Guide.Overlay.DialogueVisible, Is.False);
        yield return Press("event_choice_4");
        yield return Step("ev_result");
        Tap();
        yield return Step("ev_leave");
        yield return Press("event_continue");

        // 지도 3: 상점으로 들어갑니다.
        yield return Step("map3_enter_shop");
        Assert.That(Manager.CurrentRun.StatLevels.MaxHpLevel, Is.EqualTo(1), "떠나면 능력치가 오르지 않습니다.");
        yield return EnterNode("map_node_3");

        // 상점: 후라이팬을 사서 곤봉의 서브에 조합합니다.
        yield return Step("s_intro");
        Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(RunScenes.Tutorial.Shop));
        Assert.That(Time.timeScale, Is.EqualTo(timeScale));
        Tap();
        yield return Step("s_open_weapons");
        Assert.That(Blocked("shop_exit"), Is.True);
        Assert.That(Blocked("shop_stat_button"), Is.True);
        yield return Press("shop_weapon_button");
        yield return Step("s_buy_pan");
        yield return Press("shop_item_1");
        yield return Step("s_buy_confirm");
        yield return Press("shop_confirm");
        yield return Step("e2_sub_area");
        Tap();
        yield return Step("e2_open_sub_3");
        yield return Press("equip_sub_open_3");
        yield return Step("e2_pick_sub");
        Assert.That(Blocked("equip_sub_2"), Is.True);
        yield return Press("equip_sub_1");
        yield return Step("e2_preview");
        Tap();
        yield return Step("e2_confirm");
        yield return Press("equip_confirm");

        // 능력치: 최대 체력을 사고 상점에서 나갑니다.
        yield return Step("ss_back");
        Assert.That(Manager.CurrentRun.Gold, Is.EqualTo(100));
        yield return Press("shop_back");
        yield return Step("ss_open_stats");
        yield return Press("shop_stat_button");
        yield return Step("ss_intro");
        Tap();
        yield return Step("ss_buy_hp");
        yield return Press("shop_stat_max_hp");
        yield return Step("ss_buy_confirm");
        yield return Press("shop_confirm");
        yield return Step("ss_levelup_close");
        yield return Press("shop_confirm");
        yield return Step("ss_done");
        Tap();
        yield return Step("ss_mutter");
        Tap();
        yield return Step("ss_exit");
        Assert.That(Manager.CurrentRun.Gold, Is.Zero);
        Assert.That(Manager.CurrentRun.StatLevels.MaxHpLevel, Is.EqualTo(2));
        var loadout = (RewardRun)typeof(GameManager).GetProperty("ShopLoadout",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(Manager);
        Assert.That(loadout.At(RunSkillData.SubIndex(2, 0)), Is.EqualTo("SK_FRYINGPAN"));
        yield return Press("shop_exit");

        yield return WaitForScene(RunScenes.Tutorial.Map);
        float deadline = Time.realtimeSinceStartup + 20;
        while (!Guide.Finished)
        {
            Assert.Less(Time.realtimeSinceStartup, deadline, $"guide still showing '{Guide.ShownStepId}'");
            yield return null;
        }
        Assert.That(Guide.Overlay.IsShown, Is.False);
        Assert.That(Time.timeScale, Is.EqualTo(timeScale));
    }

    // 첫 탭은 선택, 같은 노드를 다시 누르면 진입합니다. 오입력 방지 대기 시간은 테스트에서 끕니다.
    private static IEnumerator EnterNode(string targetId)
    {
        var viewType = Type.GetType("StageStartSelectionView, Assembly-CSharp", true);
        viewType.GetField("entryDelay", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
            .SetValue(Object.FindFirstObjectByType(viewType), 0f);
        yield return Press(targetId);
        yield return Press(targetId);
    }

    private static IEnumerator Step(string id)
    {
        float deadline = Time.realtimeSinceStartup + 20;
        while (Guide.ShownStepId != id)
        {
            Assert.That(Guide.Finished, Is.False, "guide stopped while waiting for " + id);
            Assert.Less(Time.realtimeSinceStartup, deadline, $"Waiting for {id}, showing '{Guide.ShownStepId}'");
            yield return null;
        }
        // 강조 구멍은 LateUpdate에서 놓입니다.
        yield return null;
        yield return null;
    }

    // 첫 터치는 타이핑을 끝내고, 다음 터치가 넘어갑니다.
    private static void Tap()
    {
        var step = Guide.ShownStepId;
        Guide.Overlay.SimulateTapForTest();
        if (Guide.ShownStepId == step) Guide.Overlay.SimulateTapForTest();
    }

    private static GameObject HitAt(string targetId, out PointerEventData pointer)
    {
        Assert.That(TutorialTargets.TryGet(targetId, out var rect), Is.True, targetId);
        var corners = new Vector3[4];
        rect.GetWorldCorners(corners);
        var canvas = rect.GetComponentInParent<Canvas>().rootCanvas;
        var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        pointer = new PointerEventData(EventSystem.current)
        {
            position = RectTransformUtility.WorldToScreenPoint(camera, (corners[0] + corners[2]) * 0.5f),
            button = PointerEventData.InputButton.Left
        };
        var hits = new List<RaycastResult>();
        EventSystem.current.RaycastAll(pointer, hits);
        return hits.Count > 0 ? hits[0].gameObject : null;
    }

    private static bool Blocked(string targetId)
    {
        var hit = HitAt(targetId, out _);
        return hit != null && hit.transform.IsChildOf(Guide.Overlay.transform);
    }

    private static IEnumerator Press(string targetId)
    {
        var hit = HitAt(targetId, out var pointer);
        Assert.That(hit, Is.Not.Null, targetId);
        Assert.That(hit.transform.IsChildOf(Guide.Overlay.transform), Is.False, targetId + " is covered by the mask");
        var handler = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit) ?? ExecuteEvents.GetEventHandler<IPointerDownHandler>(hit);
        Assert.That(handler, Is.Not.Null, targetId);
        ExecuteEvents.Execute(handler, pointer, ExecuteEvents.pointerDownHandler);
        ExecuteEvents.Execute(handler, pointer, ExecuteEvents.pointerUpHandler);
        ExecuteEvents.Execute(handler, pointer, ExecuteEvents.pointerClickHandler);
        yield return null;
    }

    private static IEnumerator WaitForScene(string scene)
    {
        float deadline = Time.realtimeSinceStartup + 20;
        while (SceneManager.GetActiveScene().name != scene)
        {
            Assert.Less(Time.realtimeSinceStartup, deadline, "Waiting for " + scene);
            yield return null;
        }
        yield return null;
    }
}
#endif
