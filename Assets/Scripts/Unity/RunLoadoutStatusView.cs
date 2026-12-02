using System;
using ThrowingWorld.Core;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    /// <summary>
    /// 지도 상태창입니다(기획서 7.2.5). 기존 무기 장착 화면(EquipmentSelectionView)을 정보 조회 모드로 그립니다.
    /// 현재 장착 사본만 읽고 저장 경로에 연결하지 않으므로 무기 데이터를 바꿀 수 없습니다.
    /// </summary>
    public sealed class RunLoadoutStatusView : EquipmentSelectionView
    {
        // TEMP(U1): 상태창 제목입니다. 기획서 예시 문구이며 확정 전 임시값입니다.
        public const string TempTitle = "현재 무기 장착 상태";
        // 장착 창 디자인 크기입니다. Safe Area보다 크면 균일하게 줄입니다(16:10·4:3 등).
        private static readonly Vector2 DesignSize = new Vector2(1750, 900);

        private RewardCatalog catalog;
        private RunSkillData loadout;
        private Action close;

        public static RunLoadoutStatusView Create(Transform parent)
        {
            var go = new GameObject("Run Loadout Status", typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return go.AddComponent<RunLoadoutStatusView>();
        }

        public void Open(RewardCatalog rewards, RunSkillData current, Action onClose)
        {
            catalog = rewards ?? throw new ArgumentNullException(nameof(rewards));
            loadout = current ?? throw new ArgumentNullException(nameof(current));
            close = onClose;
            ResetEquipmentSelection();
            Draw();
        }

        private void Draw()
        {
            ClearView();
            DrawEquipment(transform, catalog, loadout, null, TempTitle, RunSkillData.StorageSlots, Draw, null,
                () => close?.Invoke(), inspect: true);
        }

        /// <summary>통합 런 지도에서 현재 장착 상태를 열 수 있는지 알려 줍니다.</summary>
        public static bool CanShowCurrentRun
        {
            get
            {
                var manager = GameManager.Instance;
                return manager != null && manager.CurrentRun != null && manager.ShopPresentation != null;
            }
        }

        /// <summary>팝업 슬롯에 현재 런의 장착 상태를 그립니다. 장착 정보는 사본(ShopLoadout)만 읽습니다.</summary>
        public static RunLoadoutStatusView ShowCurrentRun(RectTransform slot, Action onClose)
        {
            if (!CanShowCurrentRun) throw new InvalidOperationException("No run to inspect.");
            var manager = GameManager.Instance;
            var view = Create(slot);
            view.Open(manager.ShopPresentation, manager.ShopLoadout, onClose);
            view.transform.localScale = Vector3.one * StageMapPopupHost.FitScale(DesignSize, slot.rect.size);
            return view;
        }
    }
}
