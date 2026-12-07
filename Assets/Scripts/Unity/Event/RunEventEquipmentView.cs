using System;
using ThrowingWorld.Core;
using UnityEngine;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    // 통합 런 이벤트에서 받은 무기의 장착 칸을 고르는 화면입니다. 전투 보상·상점과 같은 장착 화면(EquipmentSelectionView)을 씁니다.
    // X(닫기)는 상점처럼 "받지 않기"이며, 전투 보상의 넘기기와 같은 모양의 확인창을 거칩니다.
    // 칸을 고르거나 받지 않기로 하면 결과를 알리기만 하고, 저장은 RunEventEntry가 합니다.
    public sealed class RunEventEquipmentView : EquipmentSelectionView
    {
        // 전투 보상 넘기기 확인창(RewardSelectionView)과 같은 양피지 색입니다.
        private static readonly Color Parchment = new Color32(233, 205, 160, 255);
        // 장착 화면의 밝은 카드 색과 같습니다.
        private static readonly Color CancelColor = new Color32(245, 227, 196, 255);

        private RewardCatalog catalog;
        private RunSkillData loadout;
        private string weapon;
        private Action<int> equip;
        private Action decline;
        private bool warning;

        public string Weapon => weapon;
        public bool IsWarningShown => gameObject.activeSelf && warning;

        // 통합 런 이벤트 화면 위에 꽉 찬 캔버스 자식으로 만듭니다.
        public static RunEventEquipmentView Create(Transform canvas)
        {
            var go = new GameObject("Run Event Equipment", typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(canvas, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            rect.SetAsLastSibling();
            go.SetActive(false);
            return go.AddComponent<RunEventEquipmentView>();
        }

        public void Open(RewardCatalog rewards, RunSkillData current, string weaponId, Action<int> onEquip, Action onDecline)
        {
            catalog = rewards ?? throw new ArgumentNullException(nameof(rewards));
            loadout = current ?? throw new ArgumentNullException(nameof(current));
            weapon = string.IsNullOrEmpty(weaponId) ? throw new ArgumentException("Missing weapon.") : weaponId;
            equip = onEquip; decline = onDecline;
            warning = false;
            ResetEquipmentSelection();
            transform.SetAsLastSibling();
            gameObject.SetActive(true);
            Draw();
        }

        public void Close()
        {
            warning = false;
            ClearView();
            gameObject.SetActive(false);
        }

        // 테스트·자동화용: 화면의 버튼과 같은 경로로 결과를 알립니다.
        public void Choose(int slot) { if (gameObject.activeSelf && !warning && loadout.CanEquip(slot)) equip?.Invoke(slot); }
        public void RequestDecline() { if (gameObject.activeSelf) { warning = true; Draw(); } }
        public void CancelDecline() { if (IsWarningShown) { warning = false; Draw(); } }
        public void ConfirmDecline() { if (IsWarningShown) decline?.Invoke(); }

        private void Draw()
        {
            ClearView();
            if (warning)
            {
                var box = Box(transform, "Decline warning", 0, 0, 700, 300, Parchment);
                var edge = box.gameObject.AddComponent<Outline>();
                edge.effectColor = new Color32(96, 64, 40, 255);
                edge.effectDistance = new Vector2(4, -4);
                Label(Box(box, "Question", 0, 70, 630, 90, Parchment), "무기를 받지 않고 넘어갈까요? 골드·체력 변화는 그대로 반영됩니다.");
                // 취소와 확인을 확인창 안에 나란히 둡니다(왼쪽 취소, 오른쪽 확인).
                Tile(box, "취소", -140, -60, 240, 85, CancelColor, CancelDecline);
                Tile(box, "받지 않기 확인", 140, -60, 240, 85, Red, ConfirmDecline);
                return;
            }
            string name = catalog.startingLoadout.Catalog.TryGetSkill(weapon, out var skill) ? skill.DisplayName : weapon;
            // X는 비교·서브 칸이 열려 있으면 한 단계씩 닫고, 마지막에 받지 않기 확인창을 엽니다.
            DrawEquipment(transform, catalog, loadout, weapon, name, RunSkillData.StorageSlots, Draw, Choose, RequestDecline);
        }
    }
}
