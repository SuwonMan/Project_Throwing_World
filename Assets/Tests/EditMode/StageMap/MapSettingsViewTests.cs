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

    // 설정 창은 상태창과 같은 창 그림(바탕·제목판·X)을 씁니다. 크기는 지금 설정 창(1000×600) 그대로입니다.
    [Test]
    public void SettingsUsesTheStatusWindowArtAtItsOwnSize()
    {
        var catalog = Resources.Load<RewardCatalog>("RewardCatalog");
        Assume.That(catalog != null && catalog.equipmentArt != null, "Reward catalog art is imported.");
        var host = StageMapPopupHost.Create(fixedUi);
        MapSettingsView view = null;
        host.Open(slot => view = MapSettingsView.Show(slot, host.Close));

        var panel = view.transform.Find("Settings");
        var panelImage = panel.GetComponent<Image>();
        Assert.That(((RectTransform)panel).sizeDelta, Is.EqualTo(new Vector2(1000, 600)));
        Assert.That(panelImage.sprite, Is.Not.Null);
        Assert.That(panelImage.sprite.texture, Is.EqualTo(catalog.equipmentArt.windowPanel.texture));
        Assert.That(panelImage.type, Is.EqualTo(Image.Type.Sliced), "Corners keep the status window's size.");
        Assert.That(panelImage.sprite.border.x, Is.GreaterThan(0f));
        Assert.That(panelImage.color, Is.EqualTo(Color.white));

        var title = panel.Find("Title").GetComponent<Image>();
        Assert.That(title.sprite, Is.EqualTo(catalog.equipmentArt.windowTitle));
        Assert.That(((RectTransform)title.transform).sizeDelta, Is.EqualTo(new Vector2(600, 133)));
        var close = panel.Find("닫기").GetComponent<Image>();
        Assert.That(close.sprite, Is.EqualTo(catalog.exitButton));

        host.Close();
    }
}
