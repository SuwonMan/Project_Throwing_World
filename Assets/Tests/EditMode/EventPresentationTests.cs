using System;
using NUnit.Framework;
using ThrowingWorld.Core;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using System.Collections;

public sealed class EventPresentationTests
{
    [UnityTest]
    public IEnumerator ChoiceCostsShowOnlyDirectDecreasesAcrossRepeatedPlay()
    {
        for(int run=0;run<2;run++)
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/CommonEvent.unity",new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Additive));
            yield return null;
            var view=UnityEngine.Object.FindFirstObjectByType<StageEventView>();
            ThrowingWorld.Editor.StageEventResultPreview.Floor=1;
            ThrowingWorld.Editor.StageEventResultPreview.Gold=50;
            ThrowingWorld.Editor.StageEventResultPreview.UseTableChanges=true;
            ThrowingWorld.Editor.StageEventResultPreview.Attach();
            // GD_F1_EVENT_SPENT = -10 ± 5 → one drawn value such as "골드 -12"
            const string spend="SPEND";
            string[][] expected={new[]{spend,"",spend,""},new[]{"","","현재 체력 -10",""},new[]{"","","현재 체력 -10",""}};
            for(int e=0;e<3;e++)
            {
                view.ShowEvent("M_EV_0"+(e+1));
                var buttons=view.GetComponentsInChildren<Button>();
                Assert.That(buttons.Length,Is.EqualTo(4));
                for(int i=0;i<4;i++)
                {
                    var cost=buttons[i].transform.Find("Cost").GetComponent<Text>();
                    if(expected[e][i]==spend)
                    {
                        StringAssert.IsMatch(@"^골드 -\d+$",cost.text);
                        Assert.That(int.Parse(cost.text.Substring(3)),Is.InRange(-15,-5));
                    }
                    else Assert.That(cost.text,Is.EqualTo(expected[e][i]));
                    Assert.That(cost.gameObject.activeSelf,Is.EqualTo(expected[e][i]!=""));
                    var label=buttons[i].transform.Find("Label").GetComponent<Text>();
                    Assert.That(label.rectTransform.anchorMax.x,Is.LessThan(cost.rectTransform.anchorMin.x));
                }
            }
            view.ShowEvent("M_EV_01"); view.ShowResult("M_EV_S_01");
            Assert.That(F1Pool(),Does.Contain(view.DisplayedWeaponId));
            Assert.That(view.GetComponentsInChildren<Button>().Length,Is.EqualTo(1));
            yield return new ExitPlayMode();
        }
    }
    // 이벤트 출력 패널은 장착 창 무기 스탯 패널과 같은 그림(infoPanel)을 9분할로 씁니다(2026-12-03 사용자 결정).
    [Test]
    public void StoryPanelUsesTheWeaponStatPanelArt()
    {
        var art=AssetDatabase.LoadAssetAtPath<EquipmentUIArt>("Assets/Data/Generated/EquipmentUIArt.asset");
        Assume.That(art!=null && art.infoPanel!=null,"Equipment info panel art is imported.");
        var scene=EditorSceneManager.OpenScene("Assets/Scenes/CommonEvent.unity",OpenSceneMode.Additive);
        try
        {
            Image panel=null;
            foreach(var root in scene.GetRootGameObjects())
                foreach(var image in root.GetComponentsInChildren<Image>(true))
                    if(image.name=="StoryPanel") panel=image;
            Assert.That(panel,Is.Not.Null);
            Assert.That(panel.sprite,Is.EqualTo(art.infoPanel));
            Assert.That(panel.type,Is.EqualTo(Image.Type.Sliced));
            Assert.That(panel.color,Is.EqualTo(Color.white));
        }
        finally { EditorSceneManager.CloseScene(scene,true); }
    }
    // 선택지 버튼은 사용자가 만든 선택지 그림(EventPannel_Choose_Icon)을 9분할로 씁니다(2026-12-03 사용자 결정).
    [Test]
    public void ChoiceButtonsUseTheChoiceArt()
    {
        var sprite=AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Resources/StageMap/EventPannel_Choose_Icon.png");
        Assume.That(sprite!=null,"Choice art is imported as a single sprite.");
        var scene=EditorSceneManager.OpenScene("Assets/Scenes/CommonEvent.unity",OpenSceneMode.Additive);
        try
        {
            int found=0;
            foreach(var root in scene.GetRootGameObjects())
                foreach(var button in root.GetComponentsInChildren<Button>(true))
                {
                    if(!button.name.StartsWith("Choice")) continue;
                    var image=button.GetComponent<Image>();
                    Assert.That(image.sprite,Is.EqualTo(sprite),button.name);
                    Assert.That(image.type,Is.EqualTo(Image.Type.Sliced),button.name);
                    Assert.That(image.color,Is.EqualTo(Color.white),button.name);
                    found++;
                }
            Assert.That(found,Is.EqualTo(4));
        }
        finally { EditorSceneManager.CloseScene(scene,true); }
    }
    [Test]
    public void MissingResultReferencesAreReboundWithoutDuplicateUI()
    {
        var scene=EditorSceneManager.OpenScene("Assets/Scenes/CommonEvent.unity",OpenSceneMode.Additive);
        try
        {
            StageEventView view=null;
            foreach(var root in scene.GetRootGameObjects()) if(root.GetComponentInChildren<StageEventView>() is StageEventView found) view=found;
            ThrowingWorld.Editor.StageEventResultSetup.RepairView(view);
            var so=new SerializedObject(view);
            string[] fields={"skills","skillResources","resultScroll","changes","weaponRow","weaponName","weaponImage","interactionButton"};
            int children=view.GetComponentsInChildren<Transform>(true).Length;
            foreach(var field in fields) so.FindProperty(field).objectReferenceValue=null;
            so.ApplyModifiedPropertiesWithoutUndo();
            ThrowingWorld.Editor.StageEventResultSetup.RepairView(view);
            ThrowingWorld.Editor.StageEventResultSetup.RepairView(view);
            so.Update();
            foreach(var field in fields) Assert.That(so.FindProperty(field).objectReferenceValue,Is.Not.Null,field);
            Assert.That(view.GetComponentsInChildren<Transform>(true).Length,Is.EqualTo(children));
            view.ShowEvent("M_EV_01"); view.ShowResult("M_EV_S_01");
            Assert.DoesNotThrow(()=>view.SetOutcomeDetails("M_EV_S_01","골드 -100","SK_CARROT"));
        }
        finally { EditorSceneManager.CloseScene(scene,true); }
    }
    [UnityTest]
    public IEnumerator PreviewInteractionOpensExistingEquipmentAndBattleOnlyAfterClick()
    {
        yield return new EnterPlayMode();
        yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/CommonEvent.unity",new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Additive));
        yield return null;
        var view=UnityEngine.Object.FindFirstObjectByType<StageEventView>();
        ThrowingWorld.Editor.StageEventResultPreview.Floor=1;
        ThrowingWorld.Editor.StageEventResultPreview.Gold=50;
        ThrowingWorld.Editor.StageEventResultPreview.UseTableChanges=true;
        ThrowingWorld.Editor.StageEventResultPreview.Attach();
        view.ShowEvent("M_EV_01"); view.ShowResult("M_EV_S_01");
        Assert.That(UnityEngine.Object.FindFirstObjectByType<RewardPopup>(),Is.Null);
        view.Interact(); yield return null;
        var popup=UnityEngine.Object.FindFirstObjectByType<RewardPopup>();
        Assert.That(popup,Is.Not.Null);
        // main 병합 후 보상·장착 화면(RewardSelectionView/EquipmentSelectionView)은 스프라이트 버튼이라 글자가 없는 버튼이 있습니다.
        // 버튼은 오브젝트 이름(칸·카드 제목)으로 찾습니다.
        Button Find(string prefix) => Array.Find(popup.GetComponentsInChildren<Button>(),b=>b.name.StartsWith(prefix))
            ?? throw new AssertionException("Missing button "+prefix);
        Find("메인 1").onClick.Invoke();
        Find("장착하기").onClick.Invoke();
        Find("골드").onClick.Invoke();
        Find("수령 완료").onClick.Invoke();
        Assert.That(ThrowingWorld.Editor.StageEventResultPreview.LastAction,Does.Contain("장착 확인 완료"));
        Assert.That(ThrowingWorld.Editor.StageEventResultPreview.Gold,Is.InRange(35,45),"GD_F1_EVENT_SPENT applied once.");
        ThrowingWorld.Editor.StageEventResultPreview.Reset();
        view.ShowResult("M_EV_S_02");
        Assert.That(UnityEngine.SceneManagement.SceneManager.GetSceneByPath("Assets/Scenes/Battle.unity").isLoaded,Is.False);
        view.Interact();
        Assert.That(ThrowingWorld.Editor.StageEventResultPreview.BattleLoad,Is.Not.Null);
        yield return ThrowingWorld.Editor.StageEventResultPreview.BattleLoad;
        yield return null;
        Assert.That(UnityEngine.SceneManagement.SceneManager.GetSceneByPath("Assets/Scenes/Battle.unity").isLoaded,Is.True);
        Assert.That(UnityEngine.Object.FindFirstObjectByType<BattleSessionInitializer>(),Is.Not.Null);
        ThrowingWorld.Editor.StageEventResultPreview.Reset();
        yield return null;
        view.ShowEvent("M_EV_03"); view.ShowResult("M_EV_S_13");
        Assert.That(ThrowingWorld.Editor.StageEventResultPreview.LastAction,Is.EqualTo("결과 확인 대기"));
        view.Interact(); Assert.That(ThrowingWorld.Editor.StageEventResultPreview.LastAction,Does.Contain("표시 종료"));
        yield return new ExitPlayMode();
    }
    [UnityTest]
    public IEnumerator PlaySceneButtonsDisplayResultsWithoutGameplaySideEffects()
    {
        yield return new EnterPlayMode();
        var operation=EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/CommonEvent.unity",new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Additive));
        yield return operation;
        yield return null;
        var scene=UnityEngine.SceneManagement.SceneManager.GetSceneByPath("Assets/Scenes/CommonEvent.unity");
        StageEventView view=null;
        foreach(var root in scene.GetRootGameObjects())
            if(root.GetComponentInChildren<StageEventView>() is StageEventView candidate) view=candidate;
        Assert.That(view,Is.Not.Null);
        Assert.That(view.CurrentEventId,Is.EqualTo("M_EV_01"));
        // 지출 선택지도 누를 수 있도록 입장 골드를 넉넉히 둡니다(이전 테스트의 정적 입력과 무관하게).
        ThrowingWorld.Editor.StageEventResultPreview.Gold=50;
        ThrowingWorld.Editor.StageEventResultPreview.Attach();
        foreach(var id in new[]{"Main-001","Main-002","Main-003"})
            for(int index=0;index<4;index++)
            {
                view.ShowEvent(id);
                var buttons=view.GetComponentsInChildren<Button>();
                Assert.That(buttons.Length,Is.EqualTo(4));
                buttons[index].onClick.Invoke();
                Assert.That(view.CurrentResultId,Is.Not.Null);
                Assert.That(view.GetComponentsInChildren<Button>().Length,Is.EqualTo(1));
            }
        yield return UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(scene);
        yield return new ExitPlayMode();
    }
    [Test]
    public void ResultDetailsWaitForOneInteractionAndShowOnlyWeaponNameAndImage()
    {
        var scene=EditorSceneManager.OpenScene("Assets/Scenes/CommonEvent.unity",OpenSceneMode.Additive);
        try
        {
            StageEventView view=null;
            foreach(var root in scene.GetRootGameObjects()) if(root.GetComponentInChildren<StageEventView>() is StageEventView candidate) view=candidate;
            int count=0;
            view.InteractionRequested+=(id,result)=>count++;
            view.ShowEvent("Main-001"); view.ShowResult("M_EV_S_01");
            view.Interact(); Assert.That(count,Is.Zero,"No determined weapon yet.");
            view.SetOutcomeDetails("M_EV_S_01","골드 -100","SK_CARROT");
            Assert.That(count,Is.Zero,"Showing a reward cannot advance the event.");
            var texts=view.GetComponentsInChildren<Text>();
            Assert.That(Array.Exists(texts,t=>t.name=="WeaponName" && t.text=="당근"),Is.True);
            Assert.That(Array.Exists(texts,t=>t.text.Contains("공격력") || t.text.Contains("내구도")),Is.False);
            Canvas.ForceUpdateCanvases();
            var body=Array.Find(texts,t=>t.name=="Story"); var changes=Array.Find(texts,t=>t.name=="Changes");
            var storyCorners=new Vector3[4]; var changeCorners=new Vector3[4];
            body.rectTransform.GetWorldCorners(storyCorners); changes.rectTransform.GetWorldCorners(changeCorners);
            Assert.That(storyCorners[0].y,Is.GreaterThan(changeCorners[1].y),"Changes must be below the whole script.");
            view.Interact(); view.Interact(); Assert.That(count,Is.EqualTo(1));
            Assert.Throws<InvalidOperationException>(()=>view.SetOutcomeDetails("M_EV_S_02","x"));
            view.ShowEvent("Main-003"); view.ShowResult("M_EV_S_13");
            Assert.That(count,Is.EqualTo(1)); view.Interact(); Assert.That(count,Is.EqualTo(2));
        }
        finally { EditorSceneManager.CloseScene(scene,true); }
    }
    [Test]
    public void CatalogHasTwelveChoicesAndThirteenLinkedResults()
    {
        var catalog=AssetDatabase.LoadAssetAtPath<StageEventCatalog>("Assets/Data/CommonEvents/StageEventCatalog.asset");
        Assert.That(catalog,Is.Not.Null);
        Assert.That(catalog.events.Length,Is.EqualTo(3));
        int choices=0,results=0;
        foreach(var entry in catalog.events)
        {
            entry.data.Validate();
            Assert.That(catalog.Find(entry.data.savedEventId),Is.SameAs(entry));
            Assert.That(entry.normal,Is.Not.Null);
            choices+=entry.data.choices.Length;
            foreach(var c in entry.data.choices)
            {
                Assert.That(c.text,Does.Not.Contain("결과 분기"));
                foreach(var r in c.results) { results++; Assert.That(entry.Portrait(r.portrait),Is.Not.Null); }
            }
        }
        Assert.That(choices,Is.EqualTo(12)); Assert.That(results,Is.EqualTo(13));
    }
    [Test]
    public void ThreatHasCorrectBoundaryAndRejectsInvalidSamples()
    {
        var catalog=AssetDatabase.LoadAssetAtPath<StageEventCatalog>("Assets/Data/CommonEvents/StageEventCatalog.asset");
        var choice=catalog.Find("Main-001").data.choices[1];
        Assert.That(choice.Pick(0).scriptId,Is.EqualTo("M_EV_S_02"));
        Assert.That(choice.Pick(.499999).portrait,Is.EqualTo("hostile"));
        Assert.That(choice.Pick(.5).scriptId,Is.EqualTo("M_EV_S_03"));
        Assert.That(choice.Pick(.999999).portrait,Is.EqualTo("surprised"));
        Assert.Throws<ArgumentOutOfRangeException>(()=>choice.Pick(1));
        Assert.Throws<ArgumentOutOfRangeException>(()=>choice.Pick(double.NaN));
    }
    [Test]
    public void SceneDisplaysEveryResultAndRejectsForeignResult()
    {
        var before=EditorSceneManager.GetSceneManagerSetup();
        try
        {
            var scene=EditorSceneManager.OpenScene("Assets/Scenes/CommonEvent.unity",OpenSceneMode.Additive);
            StageEventView view=null;
            foreach(var root in scene.GetRootGameObjects())
                if(root.GetComponentInChildren<StageEventView>() is StageEventView candidate) view=candidate;
            Assert.That(view,Is.Not.Null);
            var catalog=AssetDatabase.LoadAssetAtPath<StageEventCatalog>("Assets/Data/CommonEvents/StageEventCatalog.asset");
            foreach(var e in catalog.events)
            {
                view.ShowEvent(e.data.eventId); Assert.That(view.CurrentResultId,Is.Null);
                foreach(var c in e.data.choices) foreach(var r in c.results)
                { view.ShowResult(r.scriptId); Assert.That(view.CurrentResultId,Is.EqualTo(r.scriptId)); }
            }
            view.ShowEvent("M_EV_01");
            Assert.Throws<ArgumentException>(()=>view.ShowResult("M_EV_S_13"));
            // 화면은 선택만 알리고 결과는 정하지 않습니다(EventManager/EventSession 담당).
            var selected=new System.Collections.Generic.List<int>();
            view.ChoiceSelected+=selected.Add;
            view.SelectChoice(2); Assert.That(view.CurrentResultId,Is.Null);
            Assert.That(selected,Is.EqualTo(new[]{2}));
            view.ShowResult("M_EV_S_01"); view.SelectChoice(1);
            Assert.That(selected,Is.EqualTo(new[]{2}),"No selection after a result is shown.");
        }
        finally
        {
            if(Array.Exists(before,s=>s.isActive && s.isLoaded && !string.IsNullOrEmpty(s.path)))
                EditorSceneManager.RestoreSceneManagerSetup(before);
            else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        }
    }
    // 사용자가 씬을 열고 Play를 누르는 흐름: Attach를 직접 부르지 않고, 한 번 진행 후 다시 Play합니다.
    [UnityTest]
    public IEnumerator CostsSurviveReplayAndFollowGoldInput()
    {
        var before=EditorSceneManager.GetSceneManagerSetup();
        EditorSceneManager.OpenScene("Assets/Scenes/CommonEvent.unity",OpenSceneMode.Single);
        ThrowingWorld.Editor.StageEventResultPreview.Floor=1;
        ThrowingWorld.Editor.StageEventResultPreview.Gold=50;
        ThrowingWorld.Editor.StageEventResultPreview.UseTableChanges=true;
        for(int run=0;run<2;run++)
        {
            yield return new EnterPlayMode();
            yield return null; yield return null;
            var view=UnityEngine.Object.FindFirstObjectByType<StageEventView>();
            Assert.That(view.CurrentEventId,Is.EqualTo("M_EV_01"));
            Text Cost(int i)=>view.GetComponentsInChildren<Button>()[i].transform.Find("Cost").GetComponent<Text>();
            Button Choice(int i)=>view.GetComponentsInChildren<Button>()[i];
            Assert.That(Cost(0).gameObject.activeSelf,Is.True,"run "+run);
            var shown=Cost(0).text;
            StringAssert.IsMatch(@"^골드 -\d+$",shown,"run "+run);
            int amount=int.Parse(shown.Substring(3));
            Assert.That(amount,Is.InRange(-15,-5));
            Assert.That(Choice(0).interactable,Is.True);
            // 입장 골드를 바꾸면 즉시 다시 판정합니다. 기준은 최대 지출(1층 15골드)입니다.
            ThrowingWorld.Editor.StageEventResultPreview.Gold=14;
            ThrowingWorld.Editor.StageEventResultPreview.RefreshChoices();
            Assert.That(Choice(0).interactable,Is.False);
            Assert.That(Cost(0).text,Is.EqualTo(shown),"Gold input must not reroll the cost.");
            ThrowingWorld.Editor.StageEventResultPreview.Gold=15;
            ThrowingWorld.Editor.StageEventResultPreview.RefreshChoices();
            Assert.That(Choice(0).interactable,Is.True);
            // 표시된 비용 그대로 결과와 지급에 쓰입니다.
            ThrowingWorld.Editor.StageEventResultPreview.Gold=50;
            ThrowingWorld.Editor.StageEventResultPreview.RefreshChoices();
            Choice(0).onClick.Invoke();
            Assert.That(view.CurrentResultId,Is.EqualTo("M_EV_S_01"));
            var changes=Array.Find(view.GetComponentsInChildren<Text>(),t=>t.name=="Changes");
            Assert.That(changes.text,Is.EqualTo("골드 "+amount));
            ThrowingWorld.Editor.StageEventResultPreview.Reset();
            Assert.That(Cost(0).gameObject.activeSelf,Is.True,"after reset, run "+run);
            yield return new ExitPlayMode();
        }
        ThrowingWorld.Editor.StageEventResultPreview.Gold=50;
        if(Array.Exists(before,s=>s.isLoaded && !string.IsNullOrEmpty(s.path))) EditorSceneManager.RestoreSceneManagerSetup(before);
    }
    // 통합 쪽이 쓰게 될 진입점: Begin → 선택 → ResultShown → 결과 확인 시 ResultConfirmed 한 번, 이후 완료.
    [UnityTest]
    public IEnumerator EventManagerRunsOneEventFromBeginToConfirmation()
    {
        yield return new EnterPlayMode();
        yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/CommonEvent.unity",new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Additive));
        yield return null;
        var manager=UnityEngine.Object.FindFirstObjectByType<EventManager>();
        Assert.That(manager,Is.Not.Null,"CommonEvent scene must carry an EventManager.");
        EventSession started=null,shown=null,confirmed=null; int confirmations=0;
        manager.EventStarted+=s=>started=s;
        manager.ResultShown+=s=>shown=s;
        manager.ResultConfirmed+=s=>{confirmed=s;confirmations++;};
        manager.Begin("Main-003");
        Assert.That(started,Is.SameAs(manager.Session));
        Assert.That(started.Data.eventId,Is.EqualTo("M_EV_03"));
        manager.View.GetComponentsInChildren<Button>()[3].onClick.Invoke();
        Assert.That(shown,Is.SameAs(started));
        Assert.That(shown.Result.scriptId,Is.EqualTo("M_EV_S_13"));
        Assert.That(started.IsCompleted,Is.False);
        manager.View.Interact(); manager.View.Interact();
        Assert.That(confirmations,Is.EqualTo(1));
        Assert.That(confirmed,Is.SameAs(started));
        Assert.That(started.IsCompleted,Is.True);
        ThrowingWorld.Editor.StageEventResultPreview.Reset();
        yield return new ExitPlayMode();
    }
    private static string[] F1Pool()
    {
        var rewards=AssetDatabase.LoadAssetAtPath<RewardCatalog>(ThrowingWorld.Editor.StageEventResultPreview.RewardCatalogPath);
        return Array.ConvertAll(Array.FindAll(rewards.entries,e=>e.pool=="POOL_F1_BASE"),e=>e.skill);
    }
    // 통합 런은 에디터 CSV를 읽지 않으므로, 결과별 골드 종류가 카탈로그 에셋에 들어 있어야 합니다.
    [Test]
    public void ImportedEventResultsCarryTheirGoldKindFromPreviewChanges()
    {
        var catalog=AssetDatabase.LoadAssetAtPath<StageEventCatalog>(ThrowingWorld.Editor.StageEventSetup.CatalogPath);
        var rows=Array.ConvertAll(System.IO.File.ReadAllLines("Assets/Data/CommonEvents/PreviewChanges.csv"),l=>l.TrimStart('﻿').Split(','));
        int checkedRows=0;
        for(int i=1;i<rows.Length;i++)
        {
            if(rows[i].Length<5) continue;
            EventResult found=null;
            foreach(var e in catalog.events) found??=e.data.FindResult(rows[i][0]);
            Assert.That(found,Is.Not.Null,rows[i][0]);
            Assert.That(found.goldDrop??"",Is.EqualTo(rows[i][4].Trim()),"Run Tools/Throwing World/Events/Import Common Event Data. "+rows[i][0]);
            string cost=rows[i][3].Trim();
            Assert.That(found.hpCost,Is.EqualTo(cost.Length==0 ? 0 : int.Parse(cost.Replace("현재 체력 -",""))),rows[i][0]);
            Assert.That(found.statLevelUp??"",Is.EqualTo(rows[i].Length>5 ? rows[i][5].Trim() : ""),rows[i][0]);
            checkedRows++;
        }
        Assert.That(checkedRows,Is.EqualTo(13));
    }
    [Test]
    public void RunCostRuleUsesTheFloorSpentRuleOnlyForSpendingResults()
    {
        var rewards=AssetDatabase.LoadAssetAtPath<RewardCatalog>(ThrowingWorld.Editor.StageEventResultPreview.RewardCatalogPath);
        for(int floor=1;floor<=3;floor++)
        {
            var rule=RunEventEntry.CostRuleFor(rewards,floor);
            var spent=rule(new EventResult{scriptId="pay",goldDrop=EventResult.SpentGold});
            Assert.That(spent.id,Is.EqualTo($"GD_F{floor}_EVENT_SPENT"));
            Assert.That(spent.amount,Is.LessThan(0));
            Assert.That(rule(new EventResult{scriptId="earn",goldDrop="EARN"}),Is.Null);
            Assert.That(rule(new EventResult{scriptId="elite",goldDrop="ELITE"}),Is.Null);
            Assert.That(rule(new EventResult{scriptId="none",goldDrop=""}),Is.Null);
        }
        // 1층 지출(-10±5)은 최대 지출 15골드가 있어야 선택할 수 있습니다.
        var f1=RunEventEntry.CostRuleFor(rewards,1)(new EventResult{goldDrop=EventResult.SpentGold});
        Assert.That(f1.CanAfford(14),Is.False);
        Assert.That(f1.CanAfford(15),Is.True);
    }
    [Test]
    public void EveryEventGoldKindResolvesToARewardTableRuleOnEveryFloor()
    {
        var rewards=AssetDatabase.LoadAssetAtPath<RewardCatalog>(ThrowingWorld.Editor.StageEventResultPreview.RewardCatalogPath);
        Assert.That(rewards,Is.Not.Null,"Run Tools/Throwing World/Import Reward Tables.");
        // PreviewChanges.csv has no quoted commas.
        var rows=Array.ConvertAll(System.IO.File.ReadAllLines("Assets/Data/CommonEvents/PreviewChanges.csv"),l=>l.TrimStart('﻿').Split(','));
        Assert.That(rows[0][4],Is.EqualTo("gold_drop"));
        int linked=0;
        for(int i=1;i<rows.Length;i++)
        {
            if(rows[i].Length<5) continue;
            string kind=rows[i][4];
            if(string.IsNullOrWhiteSpace(kind)) continue;
            linked++;
            for(int floor=1;floor<=3;floor++)
                Assert.DoesNotThrow(()=>rewards.Find(floor,EventRewardRules.EventNodeType,EventRewardRules.GoldRuleId(floor,kind)),rows[i][0]);
            Assert.That(rows[i][1],Does.Not.Contain("골드"),"Gold amounts come from GoldDrop, not fixed text.");
        }
        Assert.That(linked,Is.EqualTo(4));
    }
    [UnityTest]
    public IEnumerator GoldOnlyResultClaimsTableGoldAndUnaffordableSpendIsBlocked()
    {
        yield return new EnterPlayMode();
        yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/CommonEvent.unity",new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Additive));
        yield return null;
        var view=UnityEngine.Object.FindFirstObjectByType<StageEventView>();
        ThrowingWorld.Editor.StageEventResultPreview.Floor=1;
        ThrowingWorld.Editor.StageEventResultPreview.Gold=0;
        ThrowingWorld.Editor.StageEventResultPreview.UseTableChanges=true;
        ThrowingWorld.Editor.StageEventResultPreview.Attach();
        view.ShowEvent("M_EV_01");
        var buttons=view.GetComponentsInChildren<Button>();
        Assert.That(buttons[0].interactable,Is.False,"F1 spend needs 15 entry gold.");
        Assert.That(buttons[1].interactable,Is.True);
        Assert.That(buttons[2].interactable,Is.False);
        view.SelectChoice(0); Assert.That(view.CurrentResultId,Is.Null);
        view.ShowEvent("M_EV_02"); view.ShowResult("M_EV_S_07");
        var changes=Array.Find(view.GetComponentsInChildren<Text>(),t=>t.name=="Changes");
        StringAssert.StartsWith("골드 +",changes.text);
        view.Interact();
        Assert.That(ThrowingWorld.Editor.StageEventResultPreview.Gold,Is.InRange(19,33),"GD_F1_EVENT_EARN = 26 ± 7");
        Assert.That(ThrowingWorld.Editor.StageEventResultPreview.LastAction,Does.Contain("골드 반영 완료"));
        ThrowingWorld.Editor.StageEventResultPreview.Gold=50;
        ThrowingWorld.Editor.StageEventResultPreview.Reset();
        yield return new ExitPlayMode();
    }
}
