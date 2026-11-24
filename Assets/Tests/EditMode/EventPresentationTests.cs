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
            ThrowingWorld.Editor.StageEventResultPreview.Attach();
            string[][] expected={new[]{"골드 -100","","골드 -100",""},new[]{"","","현재 체력 -10",""},new[]{"","","현재 체력 -10",""}};
            for(int e=0;e<3;e++)
            {
                view.ShowEvent("M_EV_0"+(e+1));
                var buttons=view.GetComponentsInChildren<Button>();
                Assert.That(buttons.Length,Is.EqualTo(4));
                for(int i=0;i<4;i++)
                {
                    var cost=buttons[i].transform.Find("Cost").GetComponent<Text>();
                    Assert.That(cost.text,Is.EqualTo(expected[e][i]));
                    Assert.That(cost.gameObject.activeSelf,Is.EqualTo(expected[e][i]!=""));
                    var label=buttons[i].transform.Find("Label").GetComponent<Text>();
                    Assert.That(label.rectTransform.anchorMax.x,Is.LessThan(cost.rectTransform.anchorMin.x));
                }
            }
            view.ShowEvent("M_EV_01"); view.ShowResult("M_EV_S_01");
            Assert.That(view.DisplayedWeaponId,Is.EqualTo("SK_CARROT"));
            Assert.That(view.GetComponentsInChildren<Button>().Length,Is.EqualTo(1));
            yield return new ExitPlayMode();
        }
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
        ThrowingWorld.Editor.StageEventResultPreview.Attach();
        view.ShowEvent("M_EV_01"); view.ShowResult("M_EV_S_01");
        Assert.That(UnityEngine.Object.FindFirstObjectByType<RewardPopup>(),Is.Null);
        view.Interact(); yield return null;
        var popup=UnityEngine.Object.FindFirstObjectByType<RewardPopup>();
        Assert.That(popup,Is.Not.Null);
        Button Find(string prefix) => Array.Find(popup.GetComponentsInChildren<Button>(),b=>b.GetComponentInChildren<Text>().text.StartsWith(prefix));
        Find("메인 1\n").onClick.Invoke();
        Find("이 칸에 장착").onClick.Invoke();
        Find("수령 완료").onClick.Invoke();
        Assert.That(ThrowingWorld.Editor.StageEventResultPreview.LastAction,Does.Contain("장착 확인 완료"));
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
            view.SelectChoice(0); string selected=view.CurrentResultId;
            view.SelectChoice(1); Assert.That(view.CurrentResultId,Is.EqualTo(selected));
        }
        finally
        {
            if(Array.Exists(before,s=>s.isActive && s.isLoaded && !string.IsNullOrEmpty(s.path)))
                EditorSceneManager.RestoreSceneManagerSetup(before);
            else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        }
    }
}
