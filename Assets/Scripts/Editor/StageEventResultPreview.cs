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
    // 이벤트 흐름(비용 추첨·선택 판정·결과 확정)은 EventManager/EventSession이 맡고,
    // 여기서는 보상 매니저가 생기기 전까지 보상 표 연결과 결과 이후 화면(장착·전투 씬)만 임시로 처리합니다.
    [InitializeOnLoad]
    public static class StageEventResultPreview
    {
        public static string WeaponId = "SK_CARROT";
        public static string ChangeText = "";
        public static bool UseTableChanges = true;
        // 단독 씬에는 런이 없으므로 보상 표 조회에 쓸 층과 입장 골드를 테스트 입력으로 받습니다.
        public static int Floor = 1;
        public static int Gold = 50;
        // main 통합 이후 보상 표는 Resources에 하나만 둡니다(통합 런과 같은 에셋).
        public const string RewardCatalogPath = RewardCatalogImporter.AssetPath;
        public static string Unresolved { get; private set; } = "";
        public static string LastAction { get; private set; } = "";
        private static EventManager manager;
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
            // 통합 런에서 띄운 이벤트(RunEventEntry)에는 끼어들지 않습니다. 단독 CommonEvent 씬에서만 동작합니다.
            if(GameManager.Instance!=null && GameManager.Instance.CurrentRun!=null) return;
            var next=UnityEngine.Object.FindFirstObjectByType<StageEventView>();
            if(next==null) return;
            // 이미 연결된 화면이면 테스트 층·골드 입력만 다시 맞춥니다.
            if(view!=null && next==view) { RefreshChoices(); return; }
            // 씬을 자동으로 고치지 않습니다. 구성이 빠졌으면 메뉴로 보정하도록 안내합니다.
            var nextManager=next.GetComponent<EventManager>();
            if(nextManager==null) throw new InvalidOperationException("EventManager missing. Run Tools/Throwing World/Events/Upgrade Result Layout.");
            Cleanup(); view=next; manager=nextManager;
            outcomes=CsvFileReader.ReadRows(CsvFileReader.ReadText("Assets/Data/CommonEvents/PreviewChanges.csv"))
                .Skip(1).ToDictionary(r=>r.Fields[0],r=>r.Fields);
            catalog=AssetDatabase.LoadAssetAtPath<RewardCatalog>(RewardCatalogPath);
            if(catalog==null) throw new InvalidOperationException("Missing reward tables. Run Tools/Throwing World/Import Reward Tables.");
            // 보상 매니저 전까지의 임시 연결: 지출 규칙과 체력 문구는 PreviewChanges.csv에서 넣어 줍니다.
            manager.CostRule=r=>GoldKind(r)=="SPENT" ? Rule("SPENT") : null;
            manager.ChoiceNote=c=>
            {
                var direct=c.results.Select(r=>outcomes[r.scriptId][3]).Distinct().ToArray();
                // A conditional result is not an unconditional choice cost.
                return direct.Length==1 && !string.IsNullOrWhiteSpace(direct[0]) ? direct[0] : null;
            };
            manager.Floor=Floor; manager.SetEntryGold(Gold);
            manager.ResultShown+=Display; manager.ResultConfirmed+=Interact;
            // 매니저가 이미 이벤트를 띄웠다면 위 규칙으로 다시 시작해 비용을 뽑습니다.
            if(view.CurrentEventId!=null && view.CurrentResultId==null) manager.Begin(view.CurrentEventId);
        }
        private static string GoldKind(EventResult r) => outcomes[r.scriptId][4].Trim();
        private static GoldRule Rule(string kind) =>
            string.IsNullOrEmpty(kind) ? null : catalog.Find(Floor,EventRewardRules.EventNodeType,EventRewardRules.GoldRuleId(Floor,kind));
        // 테스트 층·입장 골드 입력이 바뀌었을 때 호출합니다. 층이 바뀌면 다시 뽑고, 골드만 바뀌면 판정만 갱신합니다.
        public static void RefreshChoices()
        {
            if(manager==null) return;
            manager.SetFloor(Floor);
            manager.SetEntryGold(Gold);
        }
        private static void StartSession(RewardRun run)
        {
            var guid=Guid.NewGuid(); ownedFile=Path.Combine(Application.persistentDataPath,"rewards-"+guid.ToString("N")+".json");
            run.pending.node="event-preview-"+guid.ToString("N");
            // main 통합 이후 보상 세션은 골드 상한(GoldCatalog.MaxGold)을 함께 받습니다.
            var gold=GoldCatalog.Load() ?? throw new InvalidOperationException(GoldCatalog.MissingDataMessage);
            session=new RewardSession(guid,catalog,gold,()=>run);
        }
        private static RewardRun NewRun() => new RewardRun { capacity=25,gold=Gold,hp=100,weapons=new List<string> { "SK_CARROT" } };
        private static void Display(EventSession eventSession)
        {
            var result=eventSession.Result;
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
                string kind=result.IsBattle ? null : GoldKind(result);
                if(!string.IsNullOrEmpty(kind) || result.IsWeapon)
                {
                    var run=NewRun();
                    try
                    {
                        // 선택지에서 보여 준 비용(PaidGold)이 있으면 그 금액 그대로 씁니다.
                        var rule=Rule(kind);
                        var paid=eventSession.PaidGold;
                        if(rule!=null && paid.HasValue && eventSession.Floor==Floor) rule=EventRewardRules.Fixed(rule,paid.Value);
                        var reward=EventRewardRules.Roll(run,"event-preview",Floor,rule,result.IsWeapon,catalog.weapons,catalog.entries,random);
                        StartSession(run);
                        if(reward.gold!=0) parts.Add($"골드 {reward.gold:+#;-#;0}");
                        if(result.IsWeapon) weaponId=reward.groups[0].choices[0];
                    }
                    catch(InvalidOperationException e) { LastAction="보상 표 적용 불가: "+e.Message; }
                }
                if(!string.IsNullOrWhiteSpace(row[1])) parts.Add(row[1]);
                if(result.StatLevelUp is CharacterStat stat) parts.Add(RunEventEntry.StatLevelUpText(stat));
                changeText=string.Join("\n",parts);
            }
            else
            {
                changeText=ChangeText;
                if(result.IsWeapon)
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
            if(manager==null || manager.Session?.Result==null) return;
            Display(manager.Session);
        }
        private static void Interact(EventSession eventSession)
        {
            var result=eventSession.Result;
            if(result.IsBattle)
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
            if(result.IsWeapon)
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
            if(manager!=null)
            {
                SceneManager.SetActiveScene(view.gameObject.scene);
                manager.SetEntryGold(Gold);
                manager.Begin(view.CurrentEventId ?? view.InitialEventId);
            }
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
            if(manager!=null)
            {
                manager.ResultShown-=Display; manager.ResultConfirmed-=Interact;
                manager.CostRule=null; manager.ChoiceNote=null;
            }
            manager=null; view=null; DeleteOwnedReward(); catalog=null;
            foreach(var component in hidden) if(component!=null) component.enabled=true;
            hidden.Clear(); BattleLoad=null;
            if(overlay!=null) UnityEngine.Object.DestroyImmediate(overlay);
            overlay=null;
        }
    }
}
