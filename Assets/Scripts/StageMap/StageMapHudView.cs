using System;
using ThrowingWorld.Core;
using ThrowingWorld.StageMap;
using ThrowingWorld.Unity;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 지도 상단 HUD입니다(기획서 7.2.3·7.2.7). 초상화 → 체력 → 계층 정보 → (골드) → 상태창 → 환경 설정 순서로 표시합니다.
/// 정보만 보여 주며 런 데이터를 바꾸지 않습니다. 지도 씬은 콘텐츠에서 돌아올 때마다 새로 열리므로
/// 시작할 때 현재 런을 한 번 읽고, 이후에는 GameManager.RunStatsChanged만 받습니다(매 프레임 갱신 없음).
/// 골드는 기존 MapGoldView를 HUD 오른쪽 그룹에 배치해 씁니다(H1 확정).
/// </summary>
public sealed class StageMapHudView : MonoBehaviour
{
    public const string RootName = "StageMapHud";
    private const float HudHeight = StageMapLayout.HudHeight;
    // 기획서 7.2.3 기준 좌표(Safe Area 좌상단·우상단 기준)와 크기입니다.
    private static readonly Vector2 PortraitCenter = new Vector2(76, -60), PortraitSize = new Vector2(104, 104);
    private const float HpBarLeft = 152f, HpBarCenterY = -68f, HpBarHeight = 44f, HpBarMaxWidth = 360f, HpBarMinWidth = 240f;
    private static readonly Vector2 StatusCenter = new Vector2(-204, -60), SettingsCenter = new Vector2(-76, -60), ButtonSize = new Vector2(88, 88);
    private const int FloorMaxFont = 40, FloorMinFont = 28, HpValueFont = 28, HpLabelFont = 22;
    private const float FloorTextHeight = 52f, SafeGap = 24f, ButtonIconInset = 8f;

    // 체력 안내 문구는 확정(2026-12-02)입니다.
    private const string HpLabel = "체력";
    // 버튼 아이콘(Resources/StageMap, 임포트 도구: Tools/Stage Map/Import HUD Images). 없으면 아래 문구로 표시합니다.
    public const string StatusIconPath = "StageMap/Backpack_Icon", SettingsIconPath = "StageMap/Setting_Icon";
    public const string PanelPath = "StageMap/HUD_Panel";
    // 체력 막대 테두리(2026-12-04 사용자 제작, 막대 1개). 9분할이라 막대 폭이 바뀌어도 모서리는 그대로입니다. 없으면 테두리 없이 표시합니다.
    public const string HpFramePath = "StageMap/Status_Bar_Icon";
    // 초상화 틀과 체력 구간별 얼굴(_0 51~100%, _1 11~50%, _2 10% 이하)입니다. 모든 캐릭터가 같은 얼굴을 씁니다.
    public const string PortraitFramePath = "StageMap/Player_HUD_Pannel", PortraitFacePath = "StageMap/PlayerTransformHP_Icon";
    private const float PortraitFaceInset = 12f;
    // TEMP(U1): 아직 미정인 값입니다. 문구는 아이콘이 없을 때만 쓰고, HUD 색은 미정, 버튼 바탕은 당분간 단색 사각형입니다.
    private const string TempStatusLabel = "상태", TempSettingsLabel = "설정";
    // HUD 배경: 패널 이미지(HUD_Panel)가 없을 때만 쓰는 단색입니다. 밝은 글자와의 명도 대비 약 5.5:1입니다.
    private static readonly Color TempHudBackground = new Color32(120, 86, 56, 235);
    private static readonly Color TempHpBack = new Color32(40, 24, 20, 255), TempHpFill = new Color32(196, 64, 54, 255);
    private static readonly Color TempPortraitFrame = new Color32(214, 178, 122, 255), TempPortrait = new Color32(120, 110, 100, 255);
    private static readonly Color TempButton = new Color32(245, 227, 196, 255), TempText = new Color32(245, 233, 210, 255);
    private static readonly Color TempButtonText = new Color32(56, 43, 53, 255);

    private RectTransform fixedUi, hpBar, hpFill;
    private Text floorText, hpValue;
    private Image portrait;
    private Button statusButton, settingsButton;
    private Action openStatus, openSettings;
    private Sprite[] portraitFaces;
    private GameManager manager;
    private Rect laidOutSafeArea;
    private Vector2Int laidOutScreen;

    public Button StatusButton => statusButton;
    public Button SettingsButton => settingsButton;

    /// <summary>고정 UI 루트에 HUD를 만듭니다. 이미 있으면 그대로 돌려줍니다.</summary>
    public static StageMapHudView Create(RectTransform fixedUi, RectTransform safeArea)
    {
        if (fixedUi == null) throw new ArgumentNullException(nameof(fixedUi));
        if (safeArea == null) throw new ArgumentNullException(nameof(safeArea));
        var existing = safeArea.Find(RootName);
        if (existing != null && existing.TryGetComponent<StageMapHudView>(out var found)) return found;

        var font = GameFont.Current != null ? GameFont.Current : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        // 상단 HUD 배경은 Safe Area와 관계없이 화면 전체 너비입니다. 지도 고정 UI 중 가장 뒤에 그립니다.
        // 패널 이미지(1920×120)를 9분할로 써서 좌우 장식은 그대로 두고 가운데만 화면 너비만큼 늘립니다. 없으면 단색입니다.
        var background = TopStrip(MakeRect("HudBackground", fixedUi));
        background.SetSiblingIndex(0);
        var panel = LoadIcon(PanelPath);
        var backgroundImage = AddImage(background, panel != null ? Color.white : TempHudBackground);
        if (panel != null)
        {
            backgroundImage.sprite = panel;
            backgroundImage.type = Image.Type.Sliced;
        }
        else Debug.LogWarning("HUD 패널 이미지가 없어 단색 배경으로 표시합니다: " + PanelPath);

        // 계층 정보는 Safe Area가 아니라 화면 정중앙 기준입니다.
        var floorRect = MakeRect("FloorInfo", fixedUi);
        floorRect.anchorMin = floorRect.anchorMax = new Vector2(0.5f, 1f);
        floorRect.pivot = new Vector2(0.5f, 0.5f);
        floorRect.anchoredPosition = new Vector2(0f, -HudHeight / 2f);
        floorRect.sizeDelta = new Vector2(800f, FloorTextHeight);
        floorRect.SetSiblingIndex(1);
        var floor = AddText(floorRect, font, FloorMaxFont, TextAnchor.MiddleCenter, TempText);
        // 한 줄·줄바꿈 없음(기획서 7.2.3). 글자 크기는 줄바꿈 자동 맞춤이 아니라 ApplyLayout이 40~28에서 직접 고릅니다.
        floor.resizeTextForBestFit = false;
        floor.horizontalOverflow = HorizontalWrapMode.Overflow;
        floor.verticalOverflow = VerticalWrapMode.Overflow;
        // 골드 표시와 같은 검은색 3px 테두리입니다(2026-12-04 사용자 결정).
        var floorOutline = floorRect.gameObject.AddComponent<Outline>();
        floorOutline.effectColor = Color.black;
        floorOutline.effectDistance = new Vector2(3f, -3f);

        var root = TopStrip(MakeRect(RootName, safeArea));
        var hud = root.gameObject.AddComponent<StageMapHudView>();
        hud.fixedUi = fixedUi;
        hud.floorText = floor;

        // 초상화: 금색 틀 안에 현재 체력 구간의 얼굴을 보여 줍니다. 이미지가 없으면 단색 임시 틀·얼굴입니다.
        var frame = Box(root, "Portrait", new Vector2(0, 1), PortraitCenter, PortraitSize);
        var frameSprite = LoadIcon(PortraitFramePath);
        var frameImage = AddImage(frame, frameSprite != null ? Color.white : TempPortraitFrame);
        frameImage.sprite = frameSprite;
        frameImage.preserveAspect = frameSprite != null;
        if (frameSprite == null) Debug.LogWarning("초상화 틀 이미지가 없어 단색으로 표시합니다: " + PortraitFramePath);
        var portraitRect = MakeRect("Image", frame);
        portraitRect.anchorMin = Vector2.zero; portraitRect.anchorMax = Vector2.one;
        float inset = frameSprite != null ? PortraitFaceInset : 6f;
        portraitRect.offsetMin = new Vector2(inset, inset); portraitRect.offsetMax = new Vector2(-inset, -inset);
        hud.portraitFaces = LoadFaces(PortraitFacePath);
        hud.portrait = AddImage(portraitRect, hud.portraitFaces != null ? Color.white : TempPortrait);
        hud.portrait.preserveAspect = true;
        if (hud.portraitFaces == null) Debug.LogWarning("체력 구간별 초상화 이미지(3칸)가 없어 단색으로 표시합니다: " + PortraitFacePath);

        var label = MakeRect("HpLabel", root);
        label.anchorMin = label.anchorMax = new Vector2(0, 1);
        label.pivot = new Vector2(0f, 0.5f);
        label.anchoredPosition = new Vector2(HpBarLeft, HpBarCenterY + HpBarHeight / 2f + 16f);
        label.sizeDelta = new Vector2(HpBarMaxWidth, 28f);
        AddText(label, font, HpLabelFont, TextAnchor.MiddleLeft, TempText).text = HpLabel;

        hud.hpBar = Box(root, "HpBar", new Vector2(0, 1), new Vector2(HpBarLeft + HpBarMaxWidth / 2f, HpBarCenterY),
            new Vector2(HpBarMaxWidth, HpBarHeight));
        AddImage(hud.hpBar, TempHpBack);
        // 체력 비율만큼 왼쪽부터 채웁니다. 줄어들면 오른쪽에서 왼쪽으로 감소합니다. 지도에서는 애니메이션이 없습니다.
        hud.hpFill = MakeRect("Fill", hud.hpBar);
        hud.hpFill.anchorMin = Vector2.zero; hud.hpFill.anchorMax = Vector2.one;
        hud.hpFill.offsetMin = hud.hpFill.offsetMax = Vector2.zero;
        AddImage(hud.hpFill, TempHpFill);
        var value = MakeRect("HpValue", hud.hpBar);
        value.anchorMin = Vector2.zero; value.anchorMax = Vector2.one;
        value.offsetMin = value.offsetMax = Vector2.zero;
        hud.hpValue = AddText(value, font, HpValueFont, TextAnchor.MiddleCenter, Color.white);
        var hpFrameSprite = LoadIcon(HpFramePath);
        if (hpFrameSprite != null)
        {
            var frameRect = MakeRect("Frame", hud.hpBar);
            frameRect.anchorMin = Vector2.zero; frameRect.anchorMax = Vector2.one;
            frameRect.offsetMin = frameRect.offsetMax = Vector2.zero;
            var hpFrameImage = AddImage(frameRect, Color.white);
            hpFrameImage.sprite = hpFrameSprite;
            hpFrameImage.type = Image.Type.Sliced;
            hpFrameImage.pixelsPerUnitMultiplier = hpFrameSprite.rect.height / HpBarHeight;
        }

        // 상태창·환경 설정 버튼은 여는 동작이 연결되기 전까지 비활성입니다(기획서 7.2.6, 14.4).
        hud.statusButton = MakeButton(root, "StatusButton", StatusCenter, font, TempStatusLabel, LoadIcon(StatusIconPath));
        hud.settingsButton = MakeButton(root, "SettingsButton", SettingsCenter, font, TempSettingsLabel, LoadIcon(SettingsIconPath));
        hud.statusButton.onClick.AddListener(() => hud.openStatus?.Invoke());
        hud.settingsButton.onClick.AddListener(() => hud.openSettings?.Invoke());
        hud.SetStatusAction(null);
        hud.SetSettingsAction(null);
        return hud;
    }

    // 우측 그룹(골드 → 상태창 → 설정)에서 가장 왼쪽에 오는 골드 그룹입니다. 자릿수가 늘면 왼쪽으로 넓어집니다.
    private RectTransform goldGroup;
    private bool layoutDirty;

    /// <summary>골드 그룹을 우측 그룹에 포함해 계층 정보 최대 너비(DR)를 계산합니다(기획서 7.2.3·7.2.4).</summary>
    public void SetGoldGroup(RectTransform group)
    {
        goldGroup = group;
        layoutDirty = true;
    }

    private void OnGoldChanged(RunData _) => layoutDirty = true;

    /// <summary>상태창 열기 동작을 연결합니다. null이면 버튼을 비활성으로 둡니다.</summary>
    public void SetStatusAction(Action open)
    {
        openStatus = open;
        statusButton.interactable = open != null;
    }

    /// <summary>환경 설정 열기 동작을 연결합니다. null이면 버튼을 비활성으로 둡니다.</summary>
    public void SetSettingsAction(Action open)
    {
        openSettings = open;
        settingsButton.interactable = open != null;
    }

    public void Refresh(RunData run)
    {
        if (run == null || run.Character == null) return;
        Show(run.Floor, run.ThemeId, run.Character.CharacterId, run.Character.CurrentHp, run.Character.MaxHp);
    }

    /// <summary>표시 값만 바꿉니다. 런 데이터는 읽기만 합니다.</summary>
    public void Show(int floor, string themeId, string characterId, float currentHp, float maxHp)
    {
        float ratio = maxHp > 0f ? Mathf.Clamp01(currentHp / maxHp) : 0f;
        hpFill.anchorMax = new Vector2(ratio, 1f);
        hpFill.gameObject.SetActive(ratio > 0f);
        // 전투 HUD(CombatantResourceUI)와 같은 반올림·표기입니다.
        hpValue.text = $"{DisplayedHp(currentHp)} / {DisplayedHp(maxHp)}";

        string region = ResolveRegionName(themeId, floor);
        if (region == null) Debug.LogWarning($"계층 {floor}의 지역명을 찾지 못했습니다(테마 {themeId}). 계층만 표시합니다.", this);
        // 세계관 표시명(예: 잔잔한 평원)을 쓰고, 최소 글자 크기로도 넘치면 기본 지역명(평원)으로 대체합니다.
        floorFull = FloorText(floor, ResolveRegionDisplayName(themeId, floor));
        floorFallback = FloorText(floor, region);
        floorText.text = floorFull;

        // 화면에 보이는 체력 숫자 구간에 맞는 얼굴입니다. 캐릭터별 초상화가 생기기 전까지 모든 캐릭터가 같은 얼굴을 씁니다.
        portrait.enabled = true;
        if (portraitFaces != null) portrait.sprite = portraitFaces[PortraitStage(currentHp, maxHp)];
        ApplyLayout();
    }

    /// <summary>지역 카탈로그에서 테마와 계층 순서로 기본 지역명을 찾습니다(C2). 없으면 null입니다.</summary>
    public static string ResolveRegionName(string themeId, int floor)
    {
        var region = FindRegion(themeId, floor);
        return region == null || string.IsNullOrEmpty(region.regionName) ? null : region.regionName;
    }

    /// <summary>계층별 세계관 표시명입니다(CSV region_display_name). 비어 있으면 기본 지역명, 지역이 없으면 null입니다.</summary>
    public static string ResolveRegionDisplayName(string themeId, int floor)
    {
        var region = FindRegion(themeId, floor);
        if (region == null) return null;
        return string.IsNullOrEmpty(region.regionDisplayName) ? ResolveRegionName(themeId, floor) : region.regionDisplayName;
    }

    private static StageRegionDefinition FindRegion(string themeId, int floor)
    {
        if (string.IsNullOrEmpty(themeId)) return null;
        var catalog = Resources.Load<StageRegionCatalog>(StageRegionCatalog.ResourcePath);
        if (catalog == null || catalog.regions == null) return null;
        foreach (var region in catalog.regions)
            if (region != null && region.order == floor && string.Equals(region.themeId, themeId, StringComparison.OrdinalIgnoreCase))
                return region;
        return null;
    }

    // 지역명을 찾지 못했을 때는 계층만 표시합니다(확정).
    public static string FloorText(int floor, string regionName) =>
        string.IsNullOrEmpty(regionName) ? $"{floor}계층" : $"{floor}계층 : {regionName}";

    /// <summary>계층 정보 최대 너비 W = 2 × min(DL, DR). 모두 같은 좌표계의 X 값입니다.</summary>
    public static float MaxFloorWidth(float centerX, float leftGroupRight, float rightGroupLeft) =>
        Mathf.Max(0f, 2f * Mathf.Min(centerX - leftGroupRight - SafeGap, rightGroupLeft - SafeGap - centerX));

    /// <summary>계층 정보(최소 글자 크기 기준 너비)가 들어가도록 체력 바를 360~240 사이로 줄입니다(기획서 7.2.7).</summary>
    public static float FitHpBarWidth(float centerX, float barLeft, float floorTextWidth) =>
        Mathf.Clamp(centerX - SafeGap - floorTextWidth / 2f - barLeft, HpBarMinWidth, HpBarMaxWidth);

    // 화면·Safe Area·골드가 바뀌었을 때만 다시 배치합니다.
    // 부록 A 17.1 순서: 체력 바 360에서 글자 축소(40~28) → 기본 지역명 대체 → (간격 축소: 미구현) → 체력 바 축소(360~240).
    // 입력은 원래 표시명·기본 지역명과 현재 공간뿐이라, 직전에 무엇을 표시했든 같은 조건이면 같은 결과가 나옵니다.
    private void ApplyLayout()
    {
        laidOutSafeArea = Screen.safeArea;
        laidOutScreen = new Vector2Int(Screen.width, Screen.height);
        Canvas.ForceUpdateCanvases();
        float center = fixedUi.rect.center.x;
        float barLeft = LocalX(hpBar, 0f);
        float rightGroupLeft = LocalX((RectTransform)statusButton.transform, 0f);
        if (goldGroup != null) rightGroupLeft = Mathf.Min(rightGroupLeft, LocalX(goldGroup, 0f));

        float width = HpBarMaxWidth;
        float maxWidth = MaxFloorWidth(center, barLeft + width, rightGroupLeft);
        string text = floorFull;
        int size = FitFont(text, maxWidth);
        if (size == 0 && floorFallback != floorFull)
        {
            text = floorFallback;
            size = FitFont(text, maxWidth);
        }
        if (size == 0 && !string.IsNullOrEmpty(text))
        {
            // 기본 지역명도 안 들어가면 그 글자가 최소 크기로 들어가도록 체력 바를 줄입니다.
            width = FitHpBarWidth(center, barLeft, PreferredWidth(floorText, text, FloorMinFont));
            maxWidth = MaxFloorWidth(center, barLeft + width, rightGroupLeft);
            size = FitFont(text, maxWidth);
        }
        if (size == 0)
        {
            size = FloorMinFont;
            if (!warnedFloorOverflow && !string.IsNullOrEmpty(text))
            {
                warnedFloorOverflow = true;
                Debug.LogWarning($"계층 정보가 최소 글자 크기에서도 한 줄에 들어가지 않습니다: {text} (가용 너비 {maxWidth:0})", this);
            }
        }

        hpBar.sizeDelta = new Vector2(width, HpBarHeight);
        hpBar.anchoredPosition = new Vector2(HpBarLeft + width / 2f, HpBarCenterY);
        floorText.rectTransform.sizeDelta = new Vector2(maxWidth, FloorTextHeight);
        if (text != null) floorText.text = text;
        floorText.fontSize = size;
        layoutDirty = false;
    }

    private int FitFont(string text, float maxWidth) =>
        string.IsNullOrEmpty(text) ? FloorMaxFont : PickFloorFontSize(s => PreferredWidth(floorText, text, s), maxWidth);

    // 요소 안의 가로 위치(0 왼쪽, 1 오른쪽)를 고정 UI 루트 좌표로 바꿉니다.
    private float LocalX(RectTransform rect, float normalized)
    {
        var r = rect.rect;
        var world = rect.TransformPoint(new Vector3(r.xMin + r.width * normalized, r.center.y, 0f));
        return fixedUi.InverseTransformPoint(world).x;
    }

    private string floorFull, floorFallback;
    private bool warnedFloorOverflow;

    /// <summary>40부터 28까지 한 줄 너비가 maxWidth 안에 드는 가장 큰 글자 크기입니다. 28로도 넘치면 0입니다.</summary>
    public static int PickFloorFontSize(Func<int, float> widthAtSize, float maxWidth)
    {
        for (int size = FloorMaxFont; size >= FloorMinFont; size--)
            if (widthAtSize(size) <= maxWidth) return size;
        return 0;
    }

    private static float PreferredWidth(Text text, string value, int size)
    {
        if (string.IsNullOrEmpty(value) || text.font == null) return 0f;
        var settings = text.GetGenerationSettings(new Vector2(float.MaxValue, FloorTextHeight));
        settings.resizeTextForBestFit = false;
        settings.fontSize = size;
        settings.horizontalOverflow = HorizontalWrapMode.Overflow;
        settings.scaleFactor = 1f;
        return new TextGenerator().GetPreferredWidth(value, settings);
    }

    private void OnEnable()
    {
        manager = GameManager.Instance;
        if (manager != null)
        {
            manager.RunStatsChanged += Refresh;
            manager.RunGoldChanged += OnGoldChanged;
        }
    }

    private void Start()
    {
        if (manager != null) Refresh(manager.CurrentRun);
    }

    private void OnDisable()
    {
        if (manager != null)
        {
            manager.RunStatsChanged -= Refresh;
            manager.RunGoldChanged -= OnGoldChanged;
        }
        manager = null;
    }

    private void LateUpdate()
    {
        if (floorText != null && (layoutDirty || Screen.safeArea != laidOutSafeArea || Screen.width != laidOutScreen.x || Screen.height != laidOutScreen.y))
            ApplyLayout();
    }

    private static RectTransform MakeRect(string name, Transform parent)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.gameObject.layer = parent.gameObject.layer;
        return rect;
    }

    private static RectTransform TopStrip(RectTransform rect)
    {
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(0f, HudHeight);
        return rect;
    }

    private static RectTransform Box(Transform parent, string name, Vector2 anchor, Vector2 position, Vector2 size)
    {
        var rect = MakeRect(name, parent);
        rect.anchorMin = rect.anchorMax = anchor;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        return rect;
    }

    private static Image AddImage(RectTransform rect, Color color)
    {
        var image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static Text AddText(RectTransform rect, Font font, int size, TextAnchor alignment, Color color)
    {
        var text = rect.gameObject.AddComponent<Text>();
        text.font = font;
        text.fontSize = size;
        text.alignment = alignment;
        text.color = color;
        text.raycastTarget = false;
        return text;
    }

    /// <summary>
    /// 초상화 단계입니다: 51~100% → 0, 11~50% → 1, 10% 이하 → 2.
    /// 화면에 보이는 체력 숫자(반올림한 현재/최대)로 판정해 숫자와 얼굴이 어긋나지 않게 합니다(2026-12-02 결정).
    /// 정수끼리 비교하므로 정확히 50%·10%에서 부동소수 오차가 없습니다.
    /// </summary>
    public static int PortraitStage(float currentHp, float maxHp)
    {
        long current = DisplayedHp(currentHp), max = DisplayedHp(maxHp);
        if (max <= 0) return 2;
        if (current * 2 > max) return 0;
        return current * 10 > max ? 1 : 2;
    }

    // 전투 HUD(CombatantResourceUI)와 같은 반올림입니다.
    private static long DisplayedHp(float hp) => (long)Math.Round(hp, MidpointRounding.AwayFromZero);

    // 가로 3칸으로 잘린 얼굴 스프라이트(_0·_1·_2)를 이름순으로 읽습니다. 3칸이 아니면 null입니다.
    private static Sprite[] LoadFaces(string resourcePath)
    {
        var sprites = Resources.LoadAll<Sprite>(resourcePath);
        if (sprites.Length != 3) return null;
        Array.Sort(sprites, (a, b) => string.CompareOrdinal(a.name, b.name));
        return sprites;
    }

    /// <summary>Resources의 아이콘 스프라이트입니다(한 칸으로 잘린 Multiple 스프라이트). 없으면 null입니다.</summary>
    public static Sprite LoadIcon(string resourcePath)
    {
        var sprites = Resources.LoadAll<Sprite>(resourcePath);
        return sprites.Length > 0 ? sprites[0] : null;
    }

    private static Button MakeButton(Transform parent, string name, Vector2 position, Font font, string caption, Sprite icon)
    {
        var rect = Box(parent, name, new Vector2(1, 1), position, ButtonSize);
        var image = rect.gameObject.AddComponent<Image>();
        // 아이콘이 있으면 베이지 상자 없이 아이콘만 보입니다. 투명한 바탕이 88×88 전체에서 누르기를 받습니다.
        image.color = icon != null ? new Color(1f, 1f, 1f, 0f) : TempButton;
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        if (icon != null)
        {
            // 아이콘은 버튼 안쪽 8 여백(72×72)에 비율을 유지해 그리고, 누르기는 버튼 바탕이 받습니다.
            var iconRect = MakeRect("Icon", rect);
            iconRect.anchorMin = Vector2.zero; iconRect.anchorMax = Vector2.one;
            iconRect.offsetMin = new Vector2(ButtonIconInset, ButtonIconInset);
            iconRect.offsetMax = new Vector2(-ButtonIconInset, -ButtonIconInset);
            var iconImage = AddImage(iconRect, Color.white);
            iconImage.sprite = icon;
            iconImage.preserveAspect = true;
            // 눌림·비활성 색 변화는 보이는 아이콘에 줍니다.
            button.targetGraphic = iconImage;
            return button;
        }
        Debug.LogWarning($"HUD 버튼 아이콘이 없어 문구로 표시합니다: {name}");
        var label = MakeRect("Label", rect);
        label.anchorMin = Vector2.zero; label.anchorMax = Vector2.one;
        label.offsetMin = label.offsetMax = Vector2.zero;
        AddText(label, font, 26, TextAnchor.MiddleCenter, TempButtonText).text = caption;
        return button;
    }
}
