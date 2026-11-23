using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ThrowingWorld.Core;
using UnityEngine;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    // 전투나 이벤트 씬의 Canvas(화면 UI를 담는 오브젝트) 아래 보상 패널에 붙이는 컴포넌트입니다.
    public sealed class RewardPanel : MonoBehaviour
    {
        // Inspector에서 heading에는 제목 Text, choices에는 버튼을 나열할 부모, buttonTemplate에는 복제할 Button을 연결합니다.
        [SerializeField] private Text heading;
        [SerializeField] private Transform choices;
        [SerializeField] private Button buttonTemplate;
        private readonly List<Button> buttons = new List<Button>();
        private RewardSession session;
        private RewardCatalog catalog;
        private Action completed;
        private string replacement;

        // 보상 창을 열고 현재 단계의 버튼을 표시합니다. onCompleted는 수령을 마쳤을 때 호출할 함수입니다.
        public void Open(RewardSession activeSession, RewardCatalog tables, Action onCompleted)
        {
            session = activeSession;
            catalog = tables;
            completed = onCompleted;
            replacement = null;
            buttonTemplate.gameObject.SetActive(false);
            gameObject.SetActive(true);
            Refresh();
        }

        // 저장 상태에 따라 지금 보여 줄 버튼을 다시 만듭니다. 이전 단계의 버튼은 먼저 숨겨 중복 클릭을 막습니다.
        private void Refresh()
        {
            foreach (var button in buttons)
            {
                button.gameObject.SetActive(false);
                Destroy(button.gameObject);
            }
            buttons.Clear();
            // 저장이 실패했다면 같은 결과를 다시 저장할 수 있는 버튼을 표시합니다.
            if (session.NeedsSave)
            {
                heading.text = "저장에 실패했습니다";
                ButtonFor("다시 저장", session.RetrySave);
                return;
            }
            var run = session.Snapshot;
            var reward = run.pending;
            // 저장된 진행 보상이 없으면 창을 닫고, 호출자가 넘겨 준 완료 함수를 실행합니다.
            if (reward == null)
            {
                gameObject.SetActive(false);
                completed?.Invoke();
                return;
            }
            heading.text = $"골드 {reward.gold:+#;-#;0}";
            if (reward.nextGroup == reward.groups.Count)
            {
                ButtonFor("보상 수령", session.Claim);
                return;
            }
            // 보스의 두 번째 보상을 고를 때 첫 번째 선택까지 반영된 장착 칸을 보여 주기 위한 임시 목록입니다.
            var slots = new List<string>(run.weapons);
            foreach (var previous in reward.groups.Take(reward.nextGroup))
            {
                if (previous.replaceSlot < 0) slots.Add(previous.selected);
                else slots[previous.replaceSlot] = previous.selected;
            }
            // 무기를 받을 자리가 없으면 기존 무기 목록을 버튼으로 보여 줍니다. 고른 칸이 새 무기로 교체됩니다.
            if (replacement != null)
            {
                heading.text += " · 교체할 무기 선택";
                for (int i = 0; i < slots.Count; i++)
                {
                    int slot = i;
                    ButtonFor(NameOf(slots[i]), () => Select(replacement, slot));
                }
                ButtonFor("다시 선택", () => replacement = null);
                return;
            }
            foreach (string skill in reward.groups[reward.nextGroup].choices)
                ButtonFor(NameOf(skill), () =>
                {
                    if (slots.Count == run.capacity) replacement = skill;
                    else Select(skill, -1);
                });
        }

        // 내부 ID를 표에 있는 무기 이름으로 바꿉니다. 이름을 찾지 못하면 ID를 그대로 표시합니다.
        private string NameOf(string id) => catalog.entries.FirstOrDefault(e => e.skill == id)?.displayName ?? id;

        // 교체 화면에서 고르던 상태를 정리하고, 선택한 무기와 칸 번호를 저장 담당자에게 전달합니다.
        private void Select(string skill, int slot)
        {
            replacement = null;
            session.Select(skill, slot);
        }

        // 버튼 원본을 복제하고 글자와 클릭 동작을 연결합니다. 클릭 처리가 끝나면 화면을 현재 단계에 맞춰 갱신합니다.
        private void ButtonFor(string label, Action action)
        {
            var button = Instantiate(buttonTemplate, choices);
            button.GetComponentInChildren<Text>(true).text = label;
            button.onClick.AddListener(() =>
            {
                try { action(); }
                catch (IOException error) { Debug.LogException(error); }
                catch (UnauthorizedAccessException error) { Debug.LogException(error); }
                Refresh();
            });
            buttons.Add(button);
            button.gameObject.SetActive(true);
        }
    }
}
