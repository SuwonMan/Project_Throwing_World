using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// 지도 상단 HUD(기획서 7.2.3·7.2.7). StageMapHudView는 Assembly-CSharp에 있어 리플렉션으로 호출합니다.
// 런 데이터 대신 표시 값을 직접 넣어 검사하고, 통합 런 연결은 PlayMode 테스트가 확인합니다.
public class StageMapHudViewTests
{
    private static readonly Type Hud = Type.GetType("StageMapHudView, Assembly-CSharp", true);
    private GameObject canvasObject;
    private RectTransform fixedUi, safeArea;

    [SetUp]
    public void SetUp()
    {
        canvasObject = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas));
        fixedUi = Child("StageMapFixedUI", canvasObject.transform);
        safeArea = Child("SafeArea", fixedUi);
        Child("MapArea", safeArea);
    }

    [TearDown]
    public void TearDown() => Object.DestroyImmediate(canvasObject);

    private static RectTransform Child(string name, Transform parent)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        return rect;
    }

    private static object Static(string name, params object[] args) =>
        Hud.GetMethod(name, BindingFlags.Public | BindingFlags.Static).Invoke(null, args);

    private Component Create() => (Component)Static("Create", fixedUi, safeArea);

    [Test]
    public void RegionNameComesFromTheCatalogByThemeAndFloor()
    {
        Assert.That(Static("ResolveRegionName", "land", 1), Is.EqualTo("평원"));
        Assert.That(Static("ResolveRegionName", "LAND", 2), Is.EqualTo("협곡"));
        Assert.That(Static("ResolveRegionName", "land", 3), Is.EqualTo("화산"));
        Assert.That(Static("ResolveRegionName", "sea", 1), Is.Null, "Only the LAND rows exist in the catalog for now.");
    }

    // 세계관 표시명(2026-12-02 확정): 계층별 표시명을 쓰고, 표시명이 비면 기본 지역명으로 대체합니다.
    [Test]
    public void RegionDisplayNameComesFromTheCatalogByThemeAndFloor()
    {
        Assert.That(Static("ResolveRegionDisplayName", "land", 1), Is.EqualTo("잔잔한 평원"));
        Assert.That(Static("ResolveRegionDisplayName", "LAND", 2), Is.EqualTo("바람부는 협곡"));
        Assert.That(Static("ResolveRegionDisplayName", "land", 3), Is.EqualTo("폭발하는 화산"));
        Assert.That(Static("ResolveRegionDisplayName", "sea", 1), Is.Null);
    }

    [Test]
    public void FloorTextIsOneLineWithTheRegionName()
    {
        Assert.That(Static("FloorText", 1, "평원"), Is.EqualTo("1계층 : 평원"));
        Assert.That(Static("FloorText", 2, null), Is.EqualTo("2계층"), "Confirmed fallback while the region is missing.");
    }

    [Test]
    public void FloorWidthIsSymmetricAroundTheScreenCenter()
    {
        // 16:9: 체력 바 오른쪽 끝 512, 상태창 버튼 왼쪽 끝 1672 → DL 424, DR 688 → W = 848.
        Assert.That(Convert.ToSingle(Static("MaxFloorWidth", 960f, 512f, 1672f)), Is.EqualTo(848f));
    }

    // 기획서 7.2.3: 한 줄로 40부터 28까지 가장 큰 크기를 고르고, 28로도 넘치면 0(기본 지역명으로 대체)입니다.
    [Test]
    public void FloorFontIsTheLargestSizeThatFitsOnOneLine()
    {
        Func<int, float> widthAt = size => size * 10f;
        Assert.That(Static("PickFloorFontSize", widthAt, 500f), Is.EqualTo(40));
        Assert.That(Static("PickFloorFontSize", widthAt, 350f), Is.EqualTo(35));
        Assert.That(Static("PickFloorFontSize", widthAt, 280f), Is.EqualTo(28));
        Assert.That(Static("PickFloorFontSize", widthAt, 279f), Is.EqualTo(0), "Does not fit even at 28.");
    }

    [Test]
    public void HpBarShrinksFrom360To240OnlyWhenTheFloorTextNeedsRoom()
    {
        Assert.That(Convert.ToSingle(Static("FitHpBarWidth", 960f, 152f, 400f)), Is.EqualTo(360f));
        Assert.That(Convert.ToSingle(Static("FitHpBarWidth", 720f, 152f, 400f)), Is.EqualTo(344f));
        Assert.That(Convert.ToSingle(Static("FitHpBarWidth", 720f, 152f, 700f)), Is.EqualTo(240f));
    }

    [Test]
    public void CreateLaysOutTheHudInTheTop120()
    {
        var hud = Create();
        var background = (RectTransform)fixedUi.Find("HudBackground");
        Assert.That(background.GetSiblingIndex(), Is.EqualTo(0), "Full-width background behind the map UI.");
        Assert.That(background.anchorMin, Is.EqualTo(new Vector2(0, 1)));
        Assert.That(background.anchorMax, Is.EqualTo(new Vector2(1, 1)));
        Assert.That(background.sizeDelta.y, Is.EqualTo(120f));

        var floor = fixedUi.Find("FloorInfo").GetComponent<Text>();
        Assert.That(floor.rectTransform.anchorMin, Is.EqualTo(new Vector2(0.5f, 1f)), "Centered on the screen, not the Safe Area.");
        Assert.That(floor.rectTransform.anchoredPosition, Is.EqualTo(new Vector2(0f, -60f)));
        Assert.That(floor.horizontalOverflow, Is.EqualTo(HorizontalWrapMode.Overflow), "One line: wrapping is off.");
        Assert.That(floor.resizeTextForBestFit, Is.False, "The size is chosen to fit one line, not by wrapping best fit.");
        Assert.That(floor.alignment, Is.EqualTo(TextAnchor.MiddleCenter));

        var top = (RectTransform)safeArea.Find("StageMapHud");
        Assert.That(top, Is.SameAs(hud.transform));
        AssertBox(top, "Portrait", new Vector2(0, 1), new Vector2(76, -60), new Vector2(104, 104));
        AssertBox(top, "HpBar", new Vector2(0, 1), new Vector2(332, -68), new Vector2(360, 44));
        AssertBox(top, "StatusButton", new Vector2(1, 1), new Vector2(-204, -60), new Vector2(88, 88));
        AssertBox(top, "SettingsButton", new Vector2(1, 1), new Vector2(-76, -60), new Vector2(88, 88));

        Assert.That(top.Find("SettingsButton").GetComponent<Button>().interactable, Is.False, "No settings popup connected yet: disabled.");
        Assert.That(top.Find("StatusButton").GetComponent<Button>().interactable, Is.False, "No status popup connected yet: disabled.");
        var info = new[] { top.Find("Portrait"), top.Find("HpBar"), fixedUi.Find("FloorInfo"), fixedUi.Find("HudBackground") };
        Assert.That(info.SelectMany(t => t.GetComponentsInChildren<Graphic>(true)).All(g => !g.raycastTarget), Is.True,
            "Information elements take no input.");
        Assert.That(info.SelectMany(t => t.GetComponentsInChildren<Selectable>(true)), Is.Empty, "Information elements are not buttons.");

        Assert.That(Static("Create", fixedUi, safeArea), Is.SameAs(hud), "Creating again reuses the HUD.");
    }

    [Test]
    public void ShowUpdatesHpAndFloorWithoutChangingData()
    {
        UseCanvasWidth(1920f);
        var hud = Create();
        var show = Hud.GetMethod("Show");
        show.Invoke(hud, new object[] { 2, "land", "pc_hero", 29.6f, 120f });
        var top = hud.transform;
        Assert.That(top.Find("HpBar/HpValue").GetComponent<Text>().text, Is.EqualTo("30 / 120"));
        Assert.That(((RectTransform)top.Find("HpBar/Fill")).anchorMax.x, Is.EqualTo(29.6f / 120f).Within(1e-4f));
        Assert.That(((RectTransform)top.Find("HpBar/Fill")).anchorMin.x, Is.EqualTo(0f), "Decreases from right to left.");
        Assert.That(fixedUi.Find("FloorInfo").GetComponent<Text>().text, Is.EqualTo("2계층 : 바람부는 협곡"));

        show.Invoke(hud, new object[] { 1, "land", "pc_hero", 500f, 120f });
        Assert.That(((RectTransform)top.Find("HpBar/Fill")).anchorMax.x, Is.EqualTo(1f));
        show.Invoke(hud, new object[] { 1, "land", "pc_hero", 0f, 0f });
        Assert.That(((RectTransform)top.Find("HpBar/Fill")).anchorMax.x, Is.EqualTo(0f));
        Assert.That(top.Find("Portrait/Image").GetComponent<Image>().enabled, Is.True, "A placeholder portrait is shown.");
    }

    // 기획서 7.2.3: 표시명이 최소 글자 크기로도 한 줄에 안 들어가면 기본 지역명으로 대체합니다.
    [Test]
    public void FloorFallsBackToTheBaseRegionNameWhenTheDisplayNameDoesNotFit()
    {
        UseCanvasWidth(1000f);
        var hud = Create();
        Hud.GetMethod("Show").Invoke(hud, new object[] { 2, "land", "pc_hero", 50f, 120f });
        Assert.That(fixedUi.Find("FloorInfo").GetComponent<Text>().text, Is.EqualTo("2계층 : 협곡"));
    }

    // 부록 A 17.1 순서: 글자 축소 → 기본 지역명 대체 → (간격 축소) → 체력 바 축소.
    // 체력 바 360에서 표시명은 안 들어가고 기본 지역명은 들어가는 너비면, 체력 바를 줄이지 않고 기본 지역명을 씁니다.
    [Test]
    public void FloorSwitchesToTheBaseNameBeforeShrinkingTheHpBar()
    {
        var hud = Create();
        var floor = fixedUi.Find("FloorInfo").GetComponent<Text>();
        float full = Measure(floor, "2계층 : 바람부는 협곡", 28), basic = Measure(floor, "2계층 : 협곡", 28);
        Assert.That(full, Is.GreaterThan(basic));
        // 체력 바 360일 때 계층 정보 최대 너비 = 캔버스 너비 − 1072(왼쪽 152+360+24, 중앙 기준 대칭).
        UseCanvasWidth(1072f + (full + basic) / 2f);
        Hud.GetMethod("Show").Invoke(hud, new object[] { 2, "land", "pc_hero", 50f, 120f });
        Assert.That(floor.text, Is.EqualTo("2계층 : 협곡"));
        Assert.That(((RectTransform)hud.transform.Find("HpBar")).sizeDelta.x, Is.EqualTo(360f), "The HP bar is not shrunk first.");
    }

    // 다시 배치해도 직전에 표시한 문자열이 아니라 원래 표시명·기본 지역명과 현재 공간만으로 결정합니다.
    [Test]
    public void RelayoutDoesNotDependOnThePreviouslyShownText()
    {
        UseCanvasWidth(1000f);
        var hud = Create();
        Hud.GetMethod("Show").Invoke(hud, new object[] { 2, "land", "pc_hero", 50f, 120f });
        var floor = fixedUi.Find("FloorInfo").GetComponent<Text>();
        var bar = (RectTransform)hud.transform.Find("HpBar");
        var first = (floor.text, floor.fontSize, bar.sizeDelta.x);
        Hud.GetMethod("ApplyLayout", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(hud, null);
        Assert.That((floor.text, floor.fontSize, bar.sizeDelta.x), Is.EqualTo(first));
    }

    private static float Measure(Text text, string value, int size)
    {
        var settings = text.GetGenerationSettings(new Vector2(float.MaxValue, 52f));
        settings.resizeTextForBestFit = false;
        settings.fontSize = size;
        settings.horizontalOverflow = HorizontalWrapMode.Overflow;
        settings.scaleFactor = 1f;
        return new TextGenerator().GetPreferredWidth(value, settings);
    }

    // 배치 모드의 화면 크기에 기대지 않도록 기준 높이 1080의 월드 공간 Canvas로 고정합니다.
    private void UseCanvasWidth(float width)
    {
        canvasObject.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        ((RectTransform)canvasObject.transform).sizeDelta = new Vector2(width, 1080f);
    }

    [Test]
    public void StatusButtonIsEnabledOnlyWithAnAction()
    {
        var hud = Create();
        var set = Hud.GetMethod("SetStatusAction");
        var button = hud.transform.Find("StatusButton").GetComponent<Button>();
        int opened = 0;
        set.Invoke(hud, new object[] { (Action)(() => opened++) });
        Assert.That(button.interactable, Is.True);
        button.onClick.Invoke();
        Assert.That(opened, Is.EqualTo(1));
        set.Invoke(hud, new object[] { null });
        Assert.That(button.interactable, Is.False);
    }

    // 환경 설정 버튼(2026-12-02 확정): 상태창과 같이 지도 위 팝업을 엽니다. 동작이 연결될 때만 누를 수 있습니다.
    [Test]
    public void SettingsButtonIsEnabledOnlyWithAnAction()
    {
        var hud = Create();
        var set = Hud.GetMethod("SetSettingsAction");
        var button = hud.transform.Find("SettingsButton").GetComponent<Button>();
        int opened = 0;
        set.Invoke(hud, new object[] { (Action)(() => opened++) });
        Assert.That(button.interactable, Is.True);
        button.onClick.Invoke();
        Assert.That(opened, Is.EqualTo(1));
        set.Invoke(hud, new object[] { null });
        Assert.That(button.interactable, Is.False);
        button.onClick.Invoke();
        Assert.That(opened, Is.EqualTo(1), "The removed action is not called.");
    }

    private static void AssertBox(Transform root, string name, Vector2 anchor, Vector2 position, Vector2 size)
    {
        var rect = (RectTransform)root.Find(name);
        Assert.That(rect, Is.Not.Null, name);
        Assert.That(rect.anchorMin, Is.EqualTo(anchor), name);
        Assert.That(rect.anchorMax, Is.EqualTo(anchor), name);
        Assert.That(rect.anchoredPosition, Is.EqualTo(position), name);
        Assert.That(rect.sizeDelta, Is.EqualTo(size), name);
    }
}
