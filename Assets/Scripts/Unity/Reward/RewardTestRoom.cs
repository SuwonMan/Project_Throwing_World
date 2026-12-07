using System;
using UnityEngine;
using ThrowingWorld.Core;

namespace ThrowingWorld.Unity
{
    // 테스트 전용 세션은 실제 플레이 세이브와 별개의 파일을 씁니다.
    public sealed class RewardTestRoom : RewardCanvasView
    {
        public RewardCatalog catalog;
        [SerializeField, Range(3, 5)] private int mainSlots = 3;
        [SerializeField, Range(3, 5)] private int subSlots = RunSkillData.DefaultSubSlots;
        public static Action<RewardRun, RewardCatalog> LaunchBattle { get; set; }
        private RewardSession session;
        private RewardPopup popup;
        private RectTransform controls;
        private UnityEngine.UI.Text balance;
        private UnityEngine.UI.Button spend;
        private int floor = 1;
        private const string SessionKey = "ThrowingWorld.RewardTestRoom.Session";

        private void Start()
        {
            var goldCatalog = GoldCatalog.Load();
            if (goldCatalog == null)
            {
                ShowSessionError(GoldCatalog.MissingDataMessage);
                return;
            }
            RewardCatalog.ValidateDropSkills(catalog.startingLoadout, catalog.projectiles, catalog.entries, catalog.weapons);
            string key = PlayerPrefs.GetString(SessionKey);
            var id = Guid.TryParse(key, out var existing) ? existing : Guid.NewGuid();
            try { session = new RewardSession(id, catalog, goldCatalog, () => CreateNewRun(goldCatalog.MaxGold), ConfigureSkills); }
            catch (RunGoldLimitException error) { ShowSessionError(error.Message); return; }
            PlayerPrefs.SetString(SessionKey, id.ToString());
            PlayerPrefs.Save();
            controls = Box(transform, "Test controls", 0, 0, 1300, 670, Navy);
            balance = Label(Box(transform, "Gold balance", -680, 438, 400, 90, Navy), "");
            var layer = Box(transform, "Reward overlay", 0, 0, 1920, 1080, new Color(0,0,0,0.65f));
            popup = layer.gameObject.AddComponent<RewardPopup>();
            layer.gameObject.SetActive(false);
            balance.transform.parent.SetAsLastSibling();
            Tile(controls, "일반 전투 승리", -400, 90, 330, 120, Blue, () => Trigger("battle_normal"));
            Tile(controls, "엘리트 전투 승리", 0, 90, 330, 120, Blue, () => Trigger("battle_event"));
            Tile(controls, "보스 전투 승리", 400, 90, 330, 120, Blue, () => Trigger("battle_boss"));
            Tile(controls, "전투 패배", -400, -80, 330, 120, Red, () => UpdateStatus("전투 패배 · 보상 없음"));
            Tile(controls, "이벤트 골드 상승", 0, -80, 330, 120, Gold, () => Trigger("event", "EARN"));
            spend = Tile(controls, "이벤트 골드 하락", 400, -80, 330, 120, Gold, () => Trigger("event", "SPENT"));
            var floorButton = Tile(controls, "", 0, 250, 240, 70, Blue, () => {});
            var floorLabel = floorButton.GetComponentInChildren<UnityEngine.UI.Text>();
            floorLabel.text = "테스트 층 · 1층";
            floorButton.onClick.AddListener(() => {
                floor = floor % 3 + 1;
                floorLabel.text = $"테스트 층 · {floor}층";
                UpdateStatus();
            });
            var launch = LaunchBattle;
            if (launch != null)
                Tile(controls, "조합 전투 테스트", 0, -245, 360, 96, Blue, () => launch(session.Snapshot, catalog));
            if (session.Snapshot.pending != null) ShowRewards();
            else UpdateStatus();
        }

        private void ShowSessionError(string message) =>
            Label(Box(transform, "Reward session error", 0, 0, 1000, 100, Navy), message);

        // 새 세션에서만 시작 장비를 직접 채웁니다. 저장을 열 때는 이미 교체한 장비를 보존합니다.
        private RewardRun CreateNewRun(int maxGold)
        {
            var starters = catalog.NewRunWeapons();
            var run = new RewardRun {
                gold = Math.Min(50, maxGold), hp = 100, capacity = RunSkillData.StorageSlots,
                mainSlots = starters.Length, subSlots = subSlots
            };
            for (int main = 0; main < run.mainSlots; main++)
                run.Equip(main, starters[main]);
            return run;
        }

        private bool ConfigureSkills(RewardRun run)
        {
            // 인스펙터의 Main Slots 값이 항상 우선합니다. 저장된 세션이 있어도 이 값으로 바뀝니다.
            int mains = mainSlots;
            bool changed = run.mainSlots != mains || run.subSlots != subSlots ||
                run.capacity != RunSkillData.StorageSlots;
            run.mainSlots = mains;
            run.subSlots = subSlots;
            run.capacity = RunSkillData.StorageSlots;
            for (int main = 0; main < run.mainSlots; main++)
                if (string.IsNullOrEmpty(run.At(main)))
                {
                    string id = main == 0 ? "SK_CARROT" : catalog.startingLoadout.GetSkillId(main + 1);
                    run.Equip(main, string.IsNullOrEmpty(id) ? "SK_CARROT" : id);
                    changed = true;
                }
            return changed;
        }

        // 버튼마다 고유 노드 ID를 만들어 같은 테스트를 여러 번 눌러도 다른 전투로 처리합니다.
        private void Trigger(string sequenceType, string outcome = null)
        {
            try { session.Begin(Guid.NewGuid().ToString("N"), floor, sequenceType, session.Snapshot.hp,
                outcome == null ? null : $"GD_F{floor}_EVENT_{outcome}", sequenceType == "event"); }
            catch (System.IO.IOException e) { Debug.LogException(e); }
            catch (UnauthorizedAccessException e) { Debug.LogException(e); }
            ShowRewards();
        }

        private void ShowRewards()
        {
            controls.gameObject.SetActive(false);
            popup.Open(session, catalog, () => UpdateStatus());
        }

        private void UpdateStatus(string message = "")
        {
            var run = session.Snapshot;
            balance.text = $"현재 골드 : {run.gold}\n{message}";
            spend.interactable = session.CanChooseEvent(floor, $"GD_F{floor}_EVENT_SPENT", run.gold);
            controls.gameObject.SetActive(!session.NeedsSave && run.pending == null);
        }
    }
}
