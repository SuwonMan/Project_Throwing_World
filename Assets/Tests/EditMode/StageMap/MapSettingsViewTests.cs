using System.Linq;
using NUnit.Framework;
using ThrowingWorld.Unity;
using UnityEngine;
using UnityEngine.UI;

// 환경 설정 팝업(2026-12-02 확정): 상태창처럼 지도 위 팝업으로 열리고 X로 바로 닫힙니다. 설정 항목 세부는 미정입니다.
public class MapSettingsViewTests
{
    private GameObject canvasObject;
    private RectTransform fixedUi;

    [SetUp]
    public void SetUp()
    {
        canvasObject = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas));
        fixedUi = new GameObject("StageMapFixedUI", typeof(RectTransform)).GetComponent<RectTransform>();
        fixedUi.SetParent(canvasObject.transform, false);
    }

    [TearDown]
    public void TearDown() => Object.DestroyImmediate(canvasObject);

    [Test]
    public void SettingsOpensInThePopupSlotWithTitleAndCloses()
    {
        var host = StageMapPopupHost.Create(fixedUi);
        MapSettingsView view = null;
        Assert.That(host.Open(slot => view = MapSettingsView.Show(slot, host.Close)), Is.True);

        Assert.That(view, Is.Not.Null);
        Assert.That(view.transform.IsChildOf(host.Slot), Is.True);
        var texts = view.GetComponentsInChildren<Text>(true).Select(t => t.text).ToArray();
        Assert.That(texts, Has.Member(MapSettingsView.TempTitle));
        var close = view.GetComponentsInChildren<Button>(true).Single(b => b.name == "닫기");

        close.onClick.Invoke();
        Assert.That(host.IsOpen, Is.False, "One X closes the settings popup.");
        Assert.That(host.Slot.childCount, Is.Zero);
    }
}
