using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    /// <summary>마우스와 터치의 클릭만 받고 키보드·게임패드의 Submit은 무시하는 버튼입니다.</summary>
    public sealed class PointerOnlyButton : Button
    {
        public override void OnSubmit(BaseEventData eventData) { }
    }
}
