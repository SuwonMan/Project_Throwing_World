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
        // 씬을 넘어 남는 전환 연출(ScreenWipe)이 덮이거나 걷히는 중이면 다음 테스트의 입력 판정을 가리므로 함께 지웁니다.
        if (Object.FindAnyObjectByType<ScreenWipe>() is { } wipe) Object.Destroy(wipe.gameObject);
        yield return null;
        Time.timeScale = timeScale;
        RunSaveStore.TestDirectoryOverride = null;
        if (Directory.Exists(saveRoot)) Directory.Delete(saveRoot, true);
        File.Delete(saveRoot + "TutorialCompleted.txt");
    }

    [UnityTest]
    public IEnumerator NewGameRunsTheWholeGuideAndThenStartsTheRealRun()
    {
        yield return RunScenes.LoadAsync(RunScenes.Build.Lobby);
        yield return null;
        // 완료 기록이 없는 새 게임은 튜토리얼부터 시작합니다.
        yield return PressMenu("New Game");
        yield return PressMenu("New Game");
        yield return WaitForScene(RunScenes.Tutorial.Map);

        // 지도 1: 인사와 지도 설명을 들은 뒤 첫 노드를 가리킵니다. 같은 노드를 두 번 눌러 진입합니다.
        foreach (var (id, target) in new[]
                 {
                     ("map1_welcome", ""), ("map1_no_time", ""), ("map1_why", ""), ("map1_boss", "map_node_4"),
                     ("map1_route", ""), ("map1_legend", "map_legend")
                 })
        {
            yield return Step(id);
            Assert.That(Guide.Overlay.DialogueVisible, Is.True, id);
            Assert.That(Guide.Overlay.CursorVisible, Is.False, id);
            // ???의 대사는 위, 나레이션은 아래에 둡니다.
            var narration = id is "map1_route" or "map1_legend";
            Assert.That(narration ? Guide.Overlay.DialogueAtBottom : Guide.Overlay.DialogueAtTop, Is.True, id);
            Assert.That(Guide.Overlay.SpeakerVisible, Is.EqualTo(id is not ("map1_route" or "map1_legend")), id);
            Assert.That(Time.timeScale, Is.EqualTo(timeScale), id);
            Assert.That(Blocked("map_node_1"), Is.True, id);
            if (target.Length > 0) Assert.That(TutorialTargets.TryGet(target, out _), Is.True, target);
            Tap();
        }
        yield return Step("map1_enter_battle");
        Assert.That(Guide.Overlay.CursorVisible, Is.True);
        Assert.That(Guide.Overlay.DialogueVisible, Is.True);
        Assert.That(Guide.Overlay.DialogueAtBottom, Is.True);
        Assert.That(NodeIcon("map_node_4"), Does.Contain("Boss"), "마지막 노드는 보스 모양입니다.");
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

        // 지도 4
        yield return Step("map4_enter_battle");
        yield return EnterNode("map_node_4");

        // 전투 2: 통나무가 화면 중앙에 오면 멈추고, 곤봉으로 막습니다.
        yield return Step("b2_intro");
        var second = Object.FindAnyObjectByType<BattleSessionInitializer>();
        var player = second.Character.State;
        var boss = second.Monster.State;
        Assert.That(Time.timeScale, Is.Zero);
        Assert.That(boss.MaxHp, Is.EqualTo(80));
        Tap();
        yield return Step("b2_scared");
        Assert.That(Time.timeScale, Is.Zero);
        var shots = Object.FindObjectsByType<BattleProjectile>(FindObjectsSortMode.None);
        Assert.That(shots, Has.Length.EqualTo(1), "안내하는 동안 고블린은 지시한 공격만 합니다.");
        var log = shots[0];
        Assert.That(log.SkillId, Is.EqualTo("SK_WOODLOG"));
        Assert.That(log.ElapsedTime / log.ArrivalTime, Is.InRange(0.5f, 0.7f));
        Tap();
        yield return Step("b2_intercept");
        Assert.That(TutorialTargets.TryGet("enemy_projectile", out var marker), Is.True);
        var onScreen = Camera.main.WorldToScreenPoint(log.GetComponentInChildren<SpriteRenderer>().bounds.center);
        Assert.That(RectTransformUtility.RectangleContainsScreenPoint(marker, onScreen, null), Is.True,
            "강조 영역이 투사체를 따라갑니다.");
        Tap();
        yield return Step("b2_lanes");
        Assert.That(Guide.Overlay.LanesVisible, Is.True);
        AssertLanesFollowTheRealPath(second, log);
        Tap();
        yield return Step("b2_counter");
        Assert.That(Guide.Overlay.LanesVisible, Is.False);
        Assert.That(Blocked("skill_slot_1"), Is.True);
        yield return Press("skill_slot_3");
        yield return Step("b2_durability");
        Assert.That(log == null || log.CurrentDurability == 0, Is.True, "통나무는 상쇄되어 파괴됩니다.");
        Assert.That(player.CurrentHp, Is.EqualTo(player.MaxHp).Or.GreaterThan(0));
        // 서브(후라이팬) 70% 반영: 공격력 27 × 남은 내구도 5/15 = 9
        Assert.That(boss.CurrentHp, Is.EqualTo(71f));
        Tap();

        // 자유 전투: 마스크가 사라지고 고블린이 스스로 공격합니다. 주인공은 체력 1 아래로 내려가지 않습니다.
        yield return Step("b2_free_fight");
        Assert.That(Guide.Overlay.IsShown, Is.False);
        Assert.That(Time.timeScale, Is.EqualTo(timeScale));
        yield return Until(() => GoblinAttacks(second), "goblin attack");
        player.ApplyDamage(9999f);
        Assert.That(player.CurrentHp, Is.EqualTo(1f));
        // 날아오던 공격이 사라진 뒤에도 같은 전투에서 고블린이 계속 공격합니다.
        yield return Until(() => !GoblinAttacks(second), "first goblin attack to end");
        yield return Until(() => GoblinAttacks(second), "next goblin attack");
        Assert.That(player.CurrentHp, Is.EqualTo(1f));
        Assert.That(Object.FindAnyObjectByType<BattleSessionInitializer>(), Is.SameAs(second));
        Assert.That(Guide.Finished, Is.False);

        // 새 게임에서 시작한 튜토리얼에는 즉시 처치 버튼이 없습니다. 테스트는 같은 처치 경로를 직접 부릅니다.
        Assert.That(GameObject.Find("몬스터 즉시 처치"), Is.Null);
        typeof(BattleManager).GetMethod("DefeatMonsterForTest",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(second.Manager, null);

        // 승리하면 보상 화면 위에서 종료 대사를 보여 주고, 넘기면 바로 실제 런을 시작합니다.
        yield return Step("end_message");
        Assert.That(Guide.Overlay.DialogueVisible, Is.True);
        Assert.That(GameObject.Find("전부 수령"), Is.Not.Null);
        Assert.That(TutorialRecord.Completed, Is.False, "종료 대사를 넘기기 전에는 완료가 아닙니다.");
        Tap();
        yield return WaitForScene(RunScenes.Build.Map);
        yield return null;
        Assert.That(TutorialRecord.Completed, Is.True);
        Assert.That(TutorialDirector.Current == null, Is.True);
        Assert.That(Manager.Mode, Is.EqualTo(RunMode.Build));
        Assert.That(Manager.CurrentRun.Phase, Is.EqualTo(RunPhase.Map));
        Assert.That(Manager.CurrentRun.Slots[2].SkillId, Is.Not.EqualTo("SK_CLUB"), "튜토리얼 장비는 넘어오지 않습니다.");
        Assert.That(Time.timeScale, Is.EqualTo(timeScale));
    }

    // 라인은 통나무가 실제로 날아가는 곡선 위에 그려져야 합니다. 위에서부터 상단·중단·하단입니다.
    private static void AssertLanesFollowTheRealPath(BattleSessionInitializer battle, BattleProjectile log)
    {
        var upper = Guide.Overlay.LaneScreenPoints(0);
        var middle = Guide.Overlay.LaneScreenPoints(1);
        var lower = Guide.Overlay.LaneScreenPoints(2);
        var half = upper.Count / 2;
        Assert.That(upper[half].y, Is.GreaterThan(middle[half].y));
        Assert.That(middle[half].y, Is.GreaterThan(lower[half].y));
        Assert.That(lower[half].y, Is.EqualTo(lower[0].y).Within(Screen.height * 0.1f));
        var start = (Vector2)Camera.main.WorldToScreenPoint(log.StartPoint);
        var end = (Vector2)Camera.main.WorldToScreenPoint(log.EndPoint);
        Assert.That(Vector2.Distance(upper[0], start), Is.LessThan(2f));
        Assert.That(Vector2.Distance(upper[upper.Count - 1], end), Is.LessThan(2f));
        var at = (Vector2)Camera.main.WorldToScreenPoint(log.transform.position);
        var nearest = float.MaxValue;
        for (var i = 0; i < upper.Count; i++) nearest = Mathf.Min(nearest, Vector2.Distance(upper[i], at));
        Assert.That(nearest, Is.LessThan(Screen.width * 0.03f), "통나무는 상단 라인 위에 있습니다.");
    }

    private static bool GoblinAttacks(BattleSessionInitializer battle) =>
        Array.Exists(Object.FindObjectsByType<BattleProjectile>(FindObjectsSortMode.None),
            shot => shot.Owner == battle.Monster);

    private static IEnumerator Until(Func<bool> condition, string what)
    {
        float deadline = Time.realtimeSinceStartup + 25;
        while (!condition())
        {
            Assert.Less(Time.realtimeSinceStartup, deadline, "Waiting for " + what);
            yield return null;
        }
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
        // 씬 전환 연출(ScreenWipe)이 걷히는 동안은 그 입력 차단판이 안내 오버레이보다 위에서 모든 터치를 받습니다.
        while (ScreenWipe.Active)
        {
            Assert.Less(Time.realtimeSinceStartup, deadline, $"Waiting for the screen wipe on {id}");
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

    private static string NodeIcon(string targetId)
    {
        Assert.That(TutorialTargets.TryGet(targetId, out var node), Is.True, targetId);
        return node.GetComponent<UnityEngine.UI.Image>().sprite.name;
    }

    private static IEnumerator PressMenu(string name)
    {
        GameObject button = null;
        yield return Until(() => (button = GameObject.Find(name)) != null, name);
        ExecuteEvents.Execute(button, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
        yield return null;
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
