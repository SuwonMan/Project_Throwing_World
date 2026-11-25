using System;
using System.Collections.Generic;
using UnityEngine;
using ThrowingWorld.Core;

namespace ThrowingWorld.Unity
{
    // 테스트 전용 세션은 실제 플레이 세이브와 별개의 파일을 씁니다.
    public sealed class RewardTestRoom : RewardCanvasView
    {
        public RewardCatalog catalog;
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
            string key = PlayerPrefs.GetString(SessionKey);
            if (!Guid.TryParse(key, out var id))
            {
                id = Guid.NewGuid();
                PlayerPrefs.SetString(SessionKey, id.ToString());
                PlayerPrefs.Save();
            }
            try
            {
                session = new RewardSession(id, catalog, goldCatalog, () => new RewardRun {
                    gold = GoldRules.Calculate(0, 50, goldCatalog.MaxGold).After,
                    hp = 100, capacity = 25, weapons = new List<string>(new string[25]) });
            }
            catch (RunGoldLimitException error)
            {
                ShowSessionError(error.Message);
                return;
            }
            controls = Box(transform, "Test controls", 0, 0, 1300, 670, Navy);
            balance = Label(Box(transform, "Gold balance", -680, 438, 400, 90, Navy), "", 24);
            var layer = Box(transform, "Reward overlay", 0, 0, 1920, 1080, new Color(0,0,0,0.65f));
            popup = layer.gameObject.AddComponent<RewardPopup>();
            layer.gameObject.SetActive(false);
            balance.transform.parent.SetAsLastSibling();
            Tile(controls, "일반 전투 승리", -400, 90, 330, 120, Blue, () => Trigger(1));
            Tile(controls, "엘리트 전투 승리", 0, 90, 330, 120, Blue, () => Trigger(2, "ELITE"));
            Tile(controls, "보스 전투 승리", 400, 90, 330, 120, Blue, () => Trigger(3));
            Tile(controls, "전투 패배", -400, -80, 330, 120, Red, () => UpdateStatus("전투 패배 · 보상 없음"));
            Tile(controls, "이벤트 골드 상승", 0, -80, 330, 120, Gold, () => Trigger(2, "EARN", true));
            spend = Tile(controls, "이벤트 골드 하락", 400, -80, 330, 120, Gold, () => Trigger(2, "SPENT", true));
            var floorButton = Tile(controls, "", 0, 250, 240, 70, Blue, () => {});
            var floorLabel = floorButton.GetComponentInChildren<UnityEngine.UI.Text>();
            floorLabel.text = "테스트 층 · 1층";
            floorButton.onClick.AddListener(() => {
                floor = floor % 3 + 1;
                floorLabel.text = $"테스트 층 · {floor}층";
                UpdateStatus();
            });
            if (session.Snapshot.pending != null) ShowRewards();
            else UpdateStatus();
        }

        private void ShowSessionError(string message) =>
            Label(Box(transform, "Reward session error", 0, 0, 1000, 100, Navy), message, 24);

        // 버튼마다 고유 노드 ID를 만들어 같은 테스트를 여러 번 눌러도 다른 전투로 처리합니다.
        private void Trigger(int type, string outcome = null, bool goldOnly = false)
        {
            try { session.Begin(Guid.NewGuid().ToString("N"), floor, type, session.Snapshot.hp,
                outcome == null ? null : $"GD_F{floor}_EVENT_{outcome}", goldOnly); }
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
