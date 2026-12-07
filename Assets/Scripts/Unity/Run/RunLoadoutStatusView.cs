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
        // 상태창 제목(2026-12-02 확정).
        public const string Title = "상태창";
        // 장착 창에서 실제로 보이고 눌러야 하는 영역입니다. 배경(1750×900)보다 닫기 버튼(중심 X 850, 너비 130 → 오른쪽 끝 915)과
        // 제목(중심 Y 440, 높이 133 → 위쪽 끝 506.5)이 바깥으로 나오므로, 가운데 기준 ±915 × ±506.5를 씁니다.
        // Safe Area보다 크면 이 영역 전체가 들어가도록 균일하게 줄입니다(16:10·4:3 등).
        public static readonly Vector2 InteractiveSize = new Vector2(1830, 1013);
        private static Vector2 DesignSize => InteractiveSize;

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
            DrawEquipment(transform, catalog, loadout, null, Title, RunSkillData.StorageSlots, Draw, null,
                () => close?.Invoke(), inspect: true);
        }

        private bool fitToSlot;

        /// <summary>
        /// 조작 영역이 슬롯(팝업 Safe Area)에 들어가도록 균일하게 줄이고, 이후 슬롯 크기가 바뀔 때마다 다시 맞춥니다.
        /// 창은 슬롯을 가득 채우므로 자기 크기 변경 알림으로 슬롯 변경을 받습니다(자기 배율은 크기에 영향 없음).
        /// </summary>
        public void FitToSlot()
        {
            fitToSlot = true;
            ApplyFit();
        }

        private void OnRectTransformDimensionsChange()
        {
            if (fitToSlot) ApplyFit();
        }

        private void ApplyFit() =>
            transform.localScale = Vector3.one * StageMapPopupHost.FitScale(DesignSize, ((RectTransform)transform).rect.size);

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
            view.FitToSlot();
            return view;
        }
    }
}
