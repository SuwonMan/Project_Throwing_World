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
    private int savedBgm, savedSfx;

    [SetUp]
    public void SetUp()
    {
        // 볼륨 막대 테스트가 사용자 에디터의 저장값을 바꾸지 않도록 기억했다가 되돌립니다.
        savedBgm = AudioVolume.BgmPercent;
        savedSfx = AudioVolume.SfxPercent;
        canvasObject = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas));
        fixedUi = new GameObject("StageMapFixedUI", typeof(RectTransform)).GetComponent<RectTransform>();
        fixedUi.SetParent(canvasObject.transform, false);
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(canvasObject);
        AudioVolume.SetBgm(savedBgm);
        AudioVolume.SetSfx(savedSfx);
    }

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
        Assert.That(catalog.closeButton, Is.Not.Null);
        Assert.That(close.sprite, Is.EqualTo(catalog.closeButton));

        host.Close();
    }

    // 전투 일시정지 설계: 지도 환경 설정과 일시정지 창이 같은 BGM·SFX 볼륨 막대(0~100)를 씁니다.
    [Test]
    public void SettingsShowsBgmAndSfxSlidersWithSavedValues()
    {
        AudioVolume.SetBgm(70);
        AudioVolume.SetSfx(85);
        var view = OpenSettings(out var host);

        Assert.That(SliderIn(view, "BgmRow").value, Is.EqualTo(70f));
        Assert.That(SliderIn(view, "SfxRow").value, Is.EqualTo(85f));
        Assert.That(ValueIn(view, "BgmRow").text, Is.EqualTo("70"));
        Assert.That(ValueIn(view, "SfxRow").text, Is.EqualTo("85"));
        var slider = SliderIn(view, "BgmRow");
        Assert.That(slider.minValue, Is.EqualTo(0f));
        Assert.That(slider.maxValue, Is.EqualTo(100f));
        Assert.That(slider.wholeNumbers, Is.True);
        host.Close();
    }

    [Test]
    public void MovingASliderChangesTheVolume()
    {
        AudioVolume.SetBgm(70);
        var view = OpenSettings(out var host);

        SliderIn(view, "BgmRow").value = 30;

        Assert.That(AudioVolume.BgmPercent, Is.EqualTo(30));
        Assert.That(ValueIn(view, "BgmRow").text, Is.EqualTo("30"));
        host.Close();
    }

    [Test]
    public void MapSettingsHasNoContinueButton()
    {
        var view = OpenSettings(out var host);

        Assert.That(Named(view, "Divider"), Is.Null);
        Assert.That(view.GetComponentsInChildren<Button>(true).Any(b => b.name == "계속하기"), Is.False);
        host.Close();
    }

    [Test]
    public void ContinueVariantShowsTitleDividerAndContinue()
    {
        var host = StageMapPopupHost.Create(fixedUi);
        int continued = 0;
        MapSettingsView view = null;
        host.Open(slot => view = MapSettingsView.Show(slot, host.Close, "일시 정지", () => continued++));

        var texts = view.GetComponentsInChildren<Text>(true).Select(t => t.text).ToArray();
        Assert.That(texts, Has.Member("일시 정지"));
        Assert.That(texts, Has.No.Member(MapSettingsView.TempTitle));
        Assert.That(Named(view, "Divider"), Is.Not.Null);
        Assert.That(view.GetComponentsInChildren<Button>(true).Any(b => b.name == "닫기"), Is.False,
            "The pause window has no X; 계속하기 or back resumes.");
        view.GetComponentsInChildren<Button>(true).Single(b => b.name == "계속하기").onClick.Invoke();
        Assert.That(continued, Is.EqualTo(1));
        host.Close();
    }

    // Android에서 손가락으로 잡기 쉽도록 막대의 누르는 영역과 손잡이를 72 이상으로 둡니다(AGENTS 6.2).
    [Test]
    public void SliderTouchAreaIsLargeEnough()
    {
        var view = OpenSettings(out var host);
        var slider = SliderIn(view, "BgmRow");
        var rect = (RectTransform)slider.transform;

        Assert.That(rect.rect.height, Is.GreaterThanOrEqualTo(72f));
        var hit = slider.GetComponent<Image>();
        Assert.That(hit, Is.Not.Null, "The whole slider area receives touches.");
        Assert.That(hit.raycastTarget, Is.True);
        Assert.That(slider.handleRect.rect.width, Is.GreaterThanOrEqualTo(72f));
        Assert.That(slider.handleRect.rect.height, Is.GreaterThanOrEqualTo(72f));
        host.Close();
    }

    // 막대와 숫자가 잘 보이도록 장착 창의 무기 스탯 패널 그림(infoPanel)을 바탕으로 깝니다(2026-12-03 사용자 결정).
    [Test]
    public void VolumeRowsSitOnTheWeaponStatPanel()
    {
        var catalog = Resources.Load<RewardCatalog>("RewardCatalog");
        Assume.That(catalog != null && catalog.equipmentArt != null && catalog.equipmentArt.infoPanel != null,
            "Equipment info panel art is imported.");
        var view = OpenSettings(out var host);

        var panel = Named(view, "VolumePanel");
        Assert.That(panel, Is.Not.Null);
        var image = panel.GetComponent<Image>();
        Assert.That(image.sprite, Is.EqualTo(catalog.equipmentArt.infoPanel));
        Assert.That(image.color, Is.EqualTo(Color.white));
        Assert.That(Named(view, "BgmRow").IsChildOf(panel), Is.True);
        Assert.That(Named(view, "SfxRow").IsChildOf(panel), Is.True);
        host.Close();
    }

    // 볼륨 막대 손잡이는 사용자가 만든 손잡이 그림(Slidehandle_Icon)을 비율 그대로 씁니다(2026-12-03).
    [Test]
    public void SliderHandleUsesTheHandleIcon()
    {
        var sprites = Resources.LoadAll<Sprite>("StageMap/Slidehandle_Icon");
        Assume.That(sprites.Length, Is.EqualTo(1), "Handle icon is imported as one sprite.");
        var view = OpenSettings(out var host);

        var handle = SliderIn(view, "SfxRow").handleRect.GetComponent<Image>();
        Assert.That(handle.sprite, Is.EqualTo(sprites[0]));
        Assert.That(handle.preserveAspect, Is.True);
        Assert.That(handle.color, Is.EqualTo(Color.white));
        host.Close();
    }

    private MapSettingsView OpenSettings(out StageMapPopupHost host)
    {
        host = StageMapPopupHost.Create(fixedUi);
        MapSettingsView view = null;
        var popups = host;
        host.Open(slot => view = MapSettingsView.Show(slot, popups.Close));
        return view;
    }

    private static Transform Named(Component root, string name) =>
        root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);

    private static Slider SliderIn(Component root, string row) => Named(root, row).Find("Slider").GetComponent<Slider>();
    private static Text ValueIn(Component root, string row) => Named(root, row).Find("Value").GetComponent<Text>();
}
