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
        // 단독 씬에는 런이 없으므로 보상 표 조회에 쓸 층과 입장 골드를 테스트 입력으로 받습니다.
        public static int Floor = 1;
        public static int Gold = 50;
        public const string RewardCatalogPath = "Assets/Data/RewardCatalog.asset";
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
        private static readonly System.Random random = new System.Random();
        // script_id → changes, unresolved, choice_cost, gold_drop
        private static Dictionary<string,List<string>> outcomes;
        // 현재 선택지 화면에서 뽑아 둔 지출 금액. script_id → 금액, 선택지 번호 → 금액
        private static readonly Dictionary<string,int> rolledCosts = new Dictionary<string,int>();
        private static int?[] choiceCosts = new int?[0];
        private static int rolledFloor;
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
            // Play 종료 중 인스펙터가 다시 그려져도 사라질 뷰에 재연결하지 않습니다.
            if(!EditorApplication.isPlayingOrWillChangePlaymode) return;
            var next=UnityEngine.Object.FindFirstObjectByType<StageEventView>();
            if(next==null || (view!=null && next==view)) return;
            StageEventResultSetup.RepairView(next);
            Cleanup(); view=next;
            outcomes=CsvFileReader.ReadRows(CsvFileReader.ReadText("Assets/Data/CommonEvents/PreviewChanges.csv"))
                .Skip(1).ToDictionary(r=>r.Fields[0],r=>r.Fields);
            catalog=AssetDatabase.LoadAssetAtPath<RewardCatalog>(RewardCatalogPath);
            if(catalog==null) throw new InvalidOperationException("Missing reward tables. Run Tools/Throwing World/Import Reward Tables.");
            view.EventDisplayed+=DisplayChoiceCosts;
            view.ResultDisplayed+=Display; view.InteractionRequested+=Interact;
            if(view.CurrentEventId!=null && view.CurrentResultId==null) DisplayChoiceCosts(view.CurrentEventId);
        }
        private static bool IsWeapon(EventResultPresentation r) => r.sequenceType.Replace(" ","")=="무기획득";
        private static string GoldKind(EventResultPresentation r) => outcomes[r.scriptId][4].Trim();
        private static GoldRule Rule(string kind) =>
            string.IsNullOrEmpty(kind) ? null : catalog.Find(Floor,EventRewardRules.EventNodeType,EventRewardRules.GoldRuleId(Floor,kind));
        private static void DisplayChoiceCosts(string id)
        {
            var source=AssetDatabase.LoadAssetAtPath<StageEventCatalog>(StageEventSetup.CatalogPath);
            var choices=source.Find(id).data.choices;
            var costs=new string[choices.Length];
            rolledCosts.Clear(); choiceCosts=new int?[choices.Length]; rolledFloor=Floor;
            for(int i=0;i<choices.Length;i++)
            {
                var c=choices[i];
                // A conditional result is not an unconditional choice cost.
                var direct=c.results.Select(r=>outcomes[r.scriptId][3]).Distinct().ToArray();
                var parts=new List<string>();
                // 지출 금액은 선택지를 보여 줄 때 한 번 뽑고, 그 값을 표시·판정·지급에 그대로 씁니다.
                if(c.results.Any(r=>GoldKind(r)=="SPENT"))
                {
                    int amount=EventRewardRules.RollGold(Rule("SPENT"),random);
                    foreach(var r in c.results) if(GoldKind(r)=="SPENT") rolledCosts[r.scriptId]=amount;
                    choiceCosts[i]=amount;
                    if(c.results.All(r=>GoldKind(r)=="SPENT")) parts.Add($"골드 {amount:+#;-#;0}");
                }
                if(direct.Length==1 && !string.IsNullOrWhiteSpace(direct[0])) parts.Add(direct[0]);
                costs[i]=string.Join(" · ",parts);
            }
            view.SetChoiceCosts(costs);
            ApplyAvailability();
        }
        // 테스트 층·입장 골드 입력이 바뀌었을 때 호출합니다. 층이 바뀌면 다시 뽑고, 골드만 바뀌면 판정만 갱신합니다.
        public static void RefreshChoices()
        {
            if(view==null || view.CurrentEventId==null || view.CurrentResultId!=null) return;
            if(Floor!=rolledFloor) DisplayChoiceCosts(view.CurrentEventId);
            else ApplyAvailability();
        }
        private static void ApplyAvailability()
        {
            for(int i=0;i<choiceCosts.Length;i++)
                view.SetChoiceAvailable(i,choiceCosts[i]==null || (long)Gold+choiceCosts[i].Value>=0);
        }
        private static GoldRule ResultRule(EventResultPresentation r,string kind)
        {
            var rule=Rule(kind);
            return rule!=null && rolledFloor==Floor && rolledCosts.TryGetValue(r.scriptId,out int amount) ? EventRewardRules.Fixed(rule,amount) : rule;
        }
        private static void StartSession(RewardRun run)
        {
            var guid=Guid.NewGuid(); ownedFile=Path.Combine(Application.persistentDataPath,"rewards-"+guid.ToString("N")+".json");
            run.pending.node="event-preview-"+guid.ToString("N");
            session=new RewardSession(guid,catalog,()=>run);
        }
        private static RewardRun NewRun() => new RewardRun { capacity=25,gold=Gold,hp=100,weapons=new List<string> { "SK_CARROT" } };
        private static void Display(string id,EventResultPresentation result)
        {
            if(overlay!=null) overlay.SetActive(false);
            DeleteOwnedReward();
            LastAction="결과 확인 대기";
            var row=outcomes[result.scriptId];
            Unresolved=row[2];
            string changeText; string weaponId=null;
            if(UseTableChanges)
            {
                var parts=new List<string>();
                // 전투 결과의 골드(ELITE)는 전투 승리 후 지급이므로 여기서 뽑지 않습니다.
                string kind=result.sequenceType=="전투" ? null : GoldKind(result);
                if(!string.IsNullOrEmpty(kind) || IsWeapon(result))
                {
                    var run=NewRun();
                    try
                    {
                        var reward=EventRewardRules.Roll(run,"event-preview",Floor,ResultRule(result,kind),IsWeapon(result),catalog.weapons,catalog.entries,random);
                        StartSession(run);
                        if(reward.gold!=0) parts.Add($"골드 {reward.gold:+#;-#;0}");
                        if(IsWeapon(result)) weaponId=reward.groups[0].choices[0];
                    }
                    catch(InvalidOperationException e) { LastAction="보상 표 적용 불가: "+e.Message; }
                }
                if(!string.IsNullOrWhiteSpace(row[1])) parts.Add(row[1]);
                changeText=string.Join("\n",parts);
            }
            else
            {
                changeText=ChangeText;
                if(IsWeapon(result))
                {
                    weaponId=WeaponId;
                    var run=NewRun();
                    run.pending=new NodeReward { goldTaken=true,hp=100,
                        groups=new List<RewardGroup> { new RewardGroup { choices=new List<string>{WeaponId} } } };
                    StartSession(run);
                }
            }
            view.SetOutcomeDetails(result.scriptId,changeText,weaponId);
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
            if(IsWeapon(result))
            {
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
                    if(session==null || session.Snapshot.pending!=null) return;
                    Gold=session.Snapshot.gold;
                    LastAction=$"장착 확인 완료 · 테스트 골드 {Gold} · 이벤트 표시 종료 (테스트)";
                    view.SetPresentationVisible(false);
                });
            }
            else if(session!=null)
            {
                session.Claim(); Gold=session.Snapshot.gold;
                LastAction=$"골드 반영 완료 · 테스트 골드 {Gold} · 이벤트 표시 종료 (테스트)";
                view.SetPresentationVisible(false);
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
        }
        private static void Cleanup()
        {
            if(view!=null) { view.EventDisplayed-=DisplayChoiceCosts; view.ResultDisplayed-=Display; view.InteractionRequested-=Interact; }
            view=null; DeleteOwnedReward(); catalog=null;
            foreach(var component in hidden) if(component!=null) component.enabled=true;
            hidden.Clear(); BattleLoad=null;
            if(overlay!=null) UnityEngine.Object.DestroyImmediate(overlay);
            overlay=null;
        }
    }
}
