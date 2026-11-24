using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ThrowingWorld.Core;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ThrowingWorld.Editor
{
    // Editor-only harness. Its temporary reward file is never a live run's save.
    [InitializeOnLoad]
    public static class StageEventResultPreview
    {
        public static string WeaponId = "SK_CARROT";
        public static string ChangeText = "";
        public static bool UseTableChanges = true;
        public static string Unresolved { get; private set; } = "";
        public static string LastAction { get; private set; } = "";
        private static StageEventView view;
        private static GameObject overlay;
        private static RewardSession session;
        private static RewardCatalog catalog;
        private static string ownedFile;
        private static Scene battle;
        public static AsyncOperation BattleLoad { get; private set; }
        private static readonly List<Behaviour> hidden = new List<Behaviour>();
        private static Dictionary<string,string> choiceCosts;
        static StageEventResultPreview()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if(state==PlayModeStateChange.EnteredPlayMode) Attach();
                if(state==PlayModeStateChange.ExitingPlayMode) Cleanup();
            };
            SceneManager.sceneLoaded += (scene,mode) => { if(Application.isPlaying && scene.path==StageEventSetup.ScenePath) Attach(); };
        }
        public static void Attach()
        {
            var next=UnityEngine.Object.FindFirstObjectByType<StageEventView>();
            if(next==view || next==null) return;
            StageEventResultSetup.RepairView(next);
            Cleanup(); view=next;
            choiceCosts=CsvFileReader.ReadRows(CsvFileReader.ReadText("Assets/Data/CommonEvents/PreviewChanges.csv"))
                .Skip(1).ToDictionary(r=>r.Fields[0],r=>r.Fields[3]);
            view.EventDisplayed+=DisplayChoiceCosts;
            view.ResultDisplayed+=Display; view.InteractionRequested+=Interact;
            if(view.CurrentEventId!=null) DisplayChoiceCosts(view.CurrentEventId);
        }
        private static void DisplayChoiceCosts(string id)
        {
            var source=AssetDatabase.LoadAssetAtPath<StageEventCatalog>(StageEventSetup.CatalogPath);
            // A conditional result is not an unconditional choice cost.
            var costs=source.Find(id).data.choices.Select(c=>
            {
                var values=c.results.Select(r=>choiceCosts[r.scriptId]).Distinct().ToArray();
                return values.Length==1 ? values[0] : "";
            }).ToArray();
            view.SetChoiceCosts(costs);
        }
        private static void Display(string id,EventResultPresentation result)
        {
            if(overlay!=null) overlay.SetActive(false);
            LastAction="결과 확인 대기";
            string changeText=ChangeText; Unresolved="";
            if(UseTableChanges)
            {
                var rows=CsvFileReader.ReadRows(CsvFileReader.ReadText("Assets/Data/CommonEvents/PreviewChanges.csv"));
                var match=rows.Skip(1).Single(r=>r.Fields[0]==result.scriptId).Fields;
                changeText=match[1]; Unresolved=match[2];
            }
            view.SetOutcomeDetails(result.scriptId,changeText,
                result.sequenceType.Replace(" ","")=="무기획득" ? WeaponId : null);
        }
        public static void ApplyDetails()
        {
            Attach();
            if(view==null || view.CurrentResultId==null) return;
            var source=AssetDatabase.LoadAssetAtPath<StageEventCatalog>(StageEventSetup.CatalogPath);
            var result=source.Find(view.CurrentEventId).data.choices.SelectMany(c=>c.results).Single(r=>r.scriptId==view.CurrentResultId);
            Display(view.CurrentEventId,result);
        }
        private static void Interact(string id,EventResultPresentation result)
        {
            if(result.sequenceType=="전투")
            {
                if(battle.IsValid() && battle.isLoaded) return;
                LastAction="일반 Battle 씬 전환 확인 중 (행상인 전투·승패 연동 아님)";
                view.SetPresentationVisible(false);
                foreach(var root in view.gameObject.scene.GetRootGameObjects())
                    foreach(var component in root.GetComponentsInChildren<Behaviour>())
                        if(component.enabled && (component is Camera || component is UnityEngine.EventSystems.EventSystem))
                        { hidden.Add(component); component.enabled=false; }
                var load=BattleLoad=EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Battle.unity",new LoadSceneParameters(LoadSceneMode.Additive));
                load.completed+=operation=>
                {
                    battle=SceneManager.GetSceneByPath("Assets/Scenes/Battle.unity");
                    SceneManager.SetActiveScene(battle);
                    foreach(var root in battle.GetRootGameObjects())
                        foreach(var camera in root.GetComponentsInChildren<Camera>()) camera.depth=10;
                };
                return;
            }
            if(result.sequenceType.Replace(" ","")=="무기획득")
            {
                DeleteOwnedReward();
                var skills=AssetDatabase.LoadAssetAtPath<SkillCatalog>("Assets/Data/Generated/SkillCatalog.asset");
                catalog=ScriptableObject.CreateInstance<RewardCatalog>();
                catalog.entries=skills.Skills.Select(s=>new WeaponCandidate { skill=s.Id,displayName=s.DisplayName,attack=s.AttackPower,durability=s.InitialDurability }).ToArray();
                var guid=Guid.NewGuid(); ownedFile=Path.Combine(Application.persistentDataPath,"rewards-"+guid.ToString("N")+".json");
                session=new RewardSession(guid,catalog,()=>new RewardRun { capacity=25,gold=0,hp=100,
                    weapons=new List<string> { "SK_CARROT" },
                    pending=new NodeReward { node="event-preview-"+guid.ToString("N"),goldTaken=true,hp=100,
                        groups=new List<RewardGroup> { new RewardGroup { choices=new List<string>{view.DisplayedWeaponId} } } } });
                if(overlay==null)
                {
                    overlay=new GameObject("EventEquipmentPreview",typeof(RectTransform),typeof(Image),typeof(RewardPopup));
                    var rect=overlay.GetComponent<RectTransform>(); rect.SetParent(view.transform,false);
                    rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.offsetMin=rect.offsetMax=Vector2.zero;
                    overlay.GetComponent<Image>().color=new Color(0,0,0,.65f);
                }
                LastAction="기존 RewardPopup 장착 화면";
                overlay.GetComponent<RewardPopup>().OpenEquipment(session,catalog,view.DisplayedWeaponId,()=>
                {
                    if(session.Snapshot.pending==null) { LastAction="장착 확인 완료 · 이벤트 표시 종료 (테스트)"; view.SetPresentationVisible(false); }
                });
            }
            else { LastAction="상호작용 후 이벤트 표시 종료 (테스트)"; view.SetPresentationVisible(false); }
        }
        public static void Reset()
        {
            if(BattleLoad!=null && !BattleLoad.isDone) return;
            if(battle.IsValid() && battle.isLoaded) SceneManager.UnloadSceneAsync(battle);
            foreach(var component in hidden) if(component!=null) component.enabled=true;
            hidden.Clear(); BattleLoad=null;
            if(view!=null) { SceneManager.SetActiveScene(view.gameObject.scene); view.ShowEvent(view.CurrentEventId ?? "M_EV_01"); }
            if(overlay!=null) overlay.SetActive(false);
            DeleteOwnedReward(); LastAction="";
        }
        private static void DeleteOwnedReward()
        {
            session=null;
            if(ownedFile!=null) { if(File.Exists(ownedFile)) File.Delete(ownedFile); if(File.Exists(ownedFile+".tmp")) File.Delete(ownedFile+".tmp"); ownedFile=null; }
            if(catalog!=null) UnityEngine.Object.DestroyImmediate(catalog);
            catalog=null;
        }
        private static void Cleanup()
        {
            if(view!=null) { view.EventDisplayed-=DisplayChoiceCosts; view.ResultDisplayed-=Display; view.InteractionRequested-=Interact; }
            view=null; DeleteOwnedReward();
            foreach(var component in hidden) if(component!=null) component.enabled=true;
            hidden.Clear(); BattleLoad=null;
            if(overlay!=null) UnityEngine.Object.DestroyImmediate(overlay);
            overlay=null;
        }
    }
}
