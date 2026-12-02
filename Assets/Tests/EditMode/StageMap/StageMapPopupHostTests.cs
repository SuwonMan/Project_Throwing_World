using System.Linq;
using NUnit.Framework;
using ThrowingWorld.Unity;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// 지도 팝업 공통 규칙(기획서 7.2.6): 전체 화면 반투명 배경, 뒤쪽 입력 차단, 중복 호출 차단,
// 바깥 터치로 닫히지 않음, 뒤로 가기는 팝업 닫기 우선, 팝업 UI는 Safe Area 안.
public class StageMapPopupHostTests
{
    private GameObject canvasObject;
    private RectTransform fixedUi;

    [SetUp]
    public void SetUp()
    {
        canvasObject = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas));
        fixedUi = new GameObject("StageMapFixedUI", typeof(RectTransform)).GetComponent<RectTransform>();
        fixedUi.SetParent(canvasObject.transform, false);
        new GameObject("HUD", typeof(RectTransform)).transform.SetParent(fixedUi, false);
    }

    [TearDown]
    public void TearDown() => Object.DestroyImmediate(canvasObject);

    [Test]
    public void CreateBuildsAClosedFullScreenDimAboveTheFixedUi()
    {
        var host = StageMapPopupHost.Create(fixedUi);
        var root = (RectTransform)host.transform;
        Assert.That(root.parent, Is.SameAs(fixedUi));
        Assert.That(root.GetSiblingIndex(), Is.EqualTo(fixedUi.childCount - 1), "Popups draw above the map HUD.");
        Assert.That(root.gameObject.activeSelf, Is.False, "Closed until opened.");
        Assert.That(host.IsOpen, Is.False);

        var dim = root.Find("Dim").GetComponent<Image>();
        Assert.That(dim.rectTransform.anchorMin, Is.EqualTo(Vector2.zero));
        Assert.That(dim.rectTransform.anchorMax, Is.EqualTo(Vector2.one));
        Assert.That(dim.raycastTarget, Is.True, "The dim blocks input behind the popup.");
        Assert.That(dim.color.r + dim.color.g + dim.color.b, Is.EqualTo(0f), "Black overlay.");
        Assert.That(dim.color.a, Is.InRange(0.2f, 0.3f), "Recommended 20~30% until confirmed on screen.");
        Assert.That(dim.GetComponents<Component>().OfType<IPointerClickHandler>(), Is.Empty, "Touching outside does not close.");
        Assert.That(root.Find("PopupSafeArea").GetComponent<SafeAreaFitter>(), Is.Not.Null, "Popup UI stays inside the Safe Area.");

        Assert.That(StageMapPopupHost.Create(fixedUi), Is.SameAs(host), "Creating again reuses the host.");
    }

    [Test]
    public void OpenShowsTheContentAndBlocksASecondPopup()
    {
        var host = StageMapPopupHost.Create(fixedUi);
        int opened = 0, built = 0;
        host.Opened += () => opened++;
        Assert.That(host.Open(slot => { built++; new GameObject("Content", typeof(RectTransform)).transform.SetParent(slot, false); }), Is.True);
        Assert.That(host.IsOpen, Is.True);
        Assert.That(host.gameObject.activeSelf, Is.True);
        Assert.That(opened, Is.EqualTo(1));
        Assert.That(host.Open(slot => built++), Is.False, "A second popup is refused while one is open.");
        Assert.That(built, Is.EqualTo(1));
        Assert.That(opened, Is.EqualTo(1));
    }

    [Test]
    public void OpenIsRefusedWhenTheMapCannotOpenPopups()
    {
        var host = StageMapPopupHost.Create(fixedUi);
        host.CanOpen = () => false;
        Assert.That(host.Open(slot => { }), Is.False);
        Assert.That(host.IsOpen, Is.False);
        Assert.That(host.gameObject.activeSelf, Is.False);
    }

    [Test]
    public void CloseRemovesTheContentAndTheDim()
    {
        var host = StageMapPopupHost.Create(fixedUi);
        int closed = 0;
        host.Closed += () => closed++;
        host.Open(slot => new GameObject("Content", typeof(RectTransform)).transform.SetParent(slot, false));
        host.Close();
        Assert.That(host.IsOpen, Is.False);
        Assert.That(host.gameObject.activeSelf, Is.False, "The dim is gone after closing.");
        Assert.That(host.Slot.childCount, Is.EqualTo(0));
        Assert.That(closed, Is.EqualTo(1));
        host.Close();
        Assert.That(closed, Is.EqualTo(1), "Closing twice notifies once.");
    }

    // 팝업 내용을 만들다 예외가 나면 배경·내용·열린 상태를 남기지 않고 되돌립니다(지도 입력이 잠긴 채 남지 않게).
    [Test]
    public void AFailedBuildLeavesNoHalfOpenPopup()
    {
        var host = StageMapPopupHost.Create(fixedUi);
        int opened = 0;
        host.Opened += () => opened++;
        Assert.Throws<System.InvalidOperationException>(() => host.Open(slot =>
        {
            new GameObject("Partial", typeof(RectTransform)).transform.SetParent(slot, false);
            throw new System.InvalidOperationException("build failed");
        }));
        Assert.That(host.IsOpen, Is.False);
        Assert.That(host.gameObject.activeSelf, Is.False);
        Assert.That(host.Slot.childCount, Is.EqualTo(0));
        Assert.That(opened, Is.EqualTo(0));
        Assert.That(host.Open(slot => { }), Is.True, "The popup can open again afterwards.");
    }

    [Test]
    public void BackClosesAnOpenPopupFirst()
    {
        var host = StageMapPopupHost.Create(fixedUi);
        Assert.That(host.HandleBack(), Is.False, "Nothing to close.");
        host.Open(slot => { });
        Assert.That(host.HandleBack(), Is.True);
        Assert.That(host.IsOpen, Is.False);
    }

    [Test]
    public void PopupShrinksOnlyWhenItDoesNotFitTheSafeArea()
    {
        // 장착 창(1750×900)은 16:10(1728 너비)에서 넘칩니다.
        Assert.That(StageMapPopupHost.FitScale(new Vector2(1750, 900), new Vector2(1728, 1080)), Is.EqualTo(1728f / 1750f).Within(1e-4f));
        Assert.That(StageMapPopupHost.FitScale(new Vector2(1750, 900), new Vector2(2340, 1080)), Is.EqualTo(1f));
        Assert.That(StageMapPopupHost.FitScale(new Vector2(1750, 900), new Vector2(1800, 800)), Is.EqualTo(800f / 900f).Within(1e-4f));
    }
}
