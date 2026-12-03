using System;
using System.Collections.Generic;
using ThrowingWorld.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ThrowingWorld.Unity
{
    /// <summary>
    /// 튜토리얼 마스크와 대사창을 모든 캔버스 위에 그립니다. 좌표 단위는 기준 해상도(1920×1080)입니다.
    /// 타이핑은 Time.unscaledDeltaTime으로 진행하므로 timeScale이 0이어도 동작합니다.
    /// </summary>
    public sealed class TutorialOverlay : MonoBehaviour
    {
        private const int SortingOrder = 200;
        private const float DimAlpha = 0.65f;
        private const float CharsPerSecond = 30f;
        private const float HolePadding = 12f;
        private const float BoxMargin = 60f;
        private const float BoxEdge = 40f;
        private const float BoxHeight = 280f;
        private const float BoxPadding = 30f;
        private const float PortraitSize = 256f;
        private const int BodyFontSize = 40;
        // text_style이 shout인 대사는 2배 크기의 굵은 글씨입니다.
        private const string ShoutStyle = "shout";
        private const string PortraitPath = "TutorialPortraits/";
        // 나레이션은 인게임 대사가 아니므로 화자 이름과 스프라이트를 표시하지 않습니다.
        public const string Narrator = "나레이션";
        // 주인공은 초상화 대신 인게임 idle 첫 프레임(64px, 4배)을 씁니다.
        private const string HeroPortraitId = "hero";
        private const string HeroSheet = "Charactors/Hero_1/Character_2_Sheet";
        private const string HeroFrame = "Idle_0";
        private const float HeroCrop = 32f;
        private const float HeroCropBelowFeet = 4f;
        private const string CursorPath = "TutorialUI/finger";
        private const float CursorSize = 170f;
        private const float CursorBob = 10f;
        // 라인 이름을 붙이는 궤적상의 위치입니다. 가운데에는 설명 중인 투사체가 있어 피합니다.
        private const float LaneLabelAt = 0.28f;
        private const float LaneLabelRise = 34f;
        // 위에서부터 상단·중단·하단입니다.
        private static readonly string[] LaneNames = { "상단", "중단", "하단" };
        private static readonly Color[] LaneColors =
        {
            new Color32(232, 90, 70, 255), new Color32(255, 196, 60, 255), new Color32(80, 170, 255, 255)
        };
        // 손가락 그림(498px)에서 검지 끝의 위치입니다.
        private static readonly Vector2 CursorTip = new(0.38f, 0.80f);

        private static readonly Color BoxColor = new Color32(30, 24, 30, 235);
        private static readonly Color SpeakerColor = new Color32(232, 184, 92, 255);
        private static readonly Color[] PortraitBlocks =
        {
            new Color32(122, 84, 52, 255),
            new Color32(70, 110, 160, 255),
            new Color32(150, 70, 70, 255),
            new Color32(80, 130, 90, 255)
        };

        private readonly Vector3[] corners = new Vector3[4];
        private readonly List<string> prefixes = new();

        private enum DialoguePlacement { Bottom, Middle, Top }

        private static readonly DialoguePlacement[] TopFirst =
            { DialoguePlacement.Top, DialoguePlacement.Middle, DialoguePlacement.Bottom };
        private static readonly DialoguePlacement[] BottomFirst =
            { DialoguePlacement.Bottom, DialoguePlacement.Middle, DialoguePlacement.Top };
        // 대사창이 피해야 하는 스킬 버튼의 강조 ID입니다(스킬 칸 1~5). 매 프레임 문자열을 만들지 않도록 미리 둡니다.
        private static readonly string[] SkillSlotIds =
            { "skill_slot_1", "skill_slot_2", "skill_slot_3", "skill_slot_4", "skill_slot_5" };
        // 날아오는 적 투사체를 설명하는 동안에는 대사창이 투사체도 가리지 않게 합니다.
        private const string ProjectileId = "enemy_projectile";
        private readonly Rect[] avoid = new Rect[SkillSlotIds.Length + 3];
        // 전투 화면의 실제 궤적 위에 그리는 라인 미리보기입니다.
        private TutorialLaneGraphic lanes;
        private readonly Text[] laneLabels = new Text[3];
        private Vector2[][] laneScreenPoints;
        private Sprite heroPortrait;
        private RectTransform cursor;
        private bool showCursor;
        private Rect cursorArea;

        private GameObject root;
        private TutorialMaskGraphic mask;
        private RectTransform maskRect;
        private GameObject dialogue;
        private RectTransform dialogueRect;
        private Image portrait;
        private Text speaker;
        private Text body;

        private RectTransform target;
        private Camera targetCamera;
        private bool acceptTap;
        private bool typing;
        private float typedChars;
        private int shownChars;
        private DialoguePlacement? dialoguePlacement;
        // 데이터가 위치를 지정한 단계의 대사창 위치입니다.
        private DialoguePlacement? fixedPlacement;

        private EventSystem navigationSystem;
        private bool previousNavigation;

        public event Action TapAdvanced;

        public TutorialMaskGraphic Mask => mask;
        public bool IsShown => root.activeSelf;
        public bool DialogueVisible => dialogue.activeSelf;
        public string DisplayedText => body.text;
        public bool CursorVisible => cursor.gameObject.activeInHierarchy;
        public bool SpeakerVisible => speaker.gameObject.activeInHierarchy;
        public Sprite PortraitSprite => portrait.gameObject.activeInHierarchy ? portrait.sprite : null;
        public bool PortraitMirrored => portrait.rectTransform.localScale.x < 0f;
        public int BodyTextSize => body.fontSize;
        public bool BodyBold => body.fontStyle == FontStyle.Bold;
        public bool DialogueAtTop => dialoguePlacement == DialoguePlacement.Top;
        public bool DialogueAtBottom => dialoguePlacement == DialoguePlacement.Bottom;
        public bool LanesVisible => lanes.gameObject.activeInHierarchy;
        /// <summary>보이는 라인 미리보기의 화면 좌표입니다(0 상단, 1 중단, 2 하단).</summary>
        public IReadOnlyList<Vector2> LaneScreenPoints(int index) => laneScreenPoints?[index];

        private void Awake()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SortingOrder;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            gameObject.AddComponent<GraphicRaycaster>();

            root = Stretch("Root", transform).gameObject;

            // 마스크는 Safe Area와 상관없이 화면 전체를 덮습니다.
            maskRect = Stretch("Mask", root.transform);
            mask = maskRect.gameObject.AddComponent<TutorialMaskGraphic>();
            mask.color = Color.clear;
            var tap = maskRect.gameObject.AddComponent<Button>();
            tap.transition = Selectable.Transition.None;
            tap.navigation = new Navigation { mode = Navigation.Mode.None };
            tap.targetGraphic = mask;
            tap.onClick.AddListener(HandleTap);

            var laneRect = new GameObject("Lane Preview", typeof(RectTransform), typeof(CanvasRenderer)).GetComponent<RectTransform>();
            laneRect.SetParent(root.transform, false);
            BuildLanes(laneRect);

            // 화면 전체인 Root 아래에만 SafeAreaFitter를 둡니다.
            var safeArea = Stretch("SafeArea", root.transform);
            safeArea.gameObject.AddComponent<SafeAreaFitter>();
            BuildDialogue(safeArea);
            BuildCursor(root.transform);

            root.SetActive(false);
        }

        private void BuildLanes(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            lanes = rect.gameObject.AddComponent<TutorialLaneGraphic>();
            lanes.raycastTarget = false;
            for (var i = 0; i < laneLabels.Length; i++)
            {
                var label = Label("Lane " + LaneNames[i], rect, 34, LaneColors[i]);
                label.alignment = TextAnchor.MiddleCenter;
                label.fontStyle = FontStyle.Bold;
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
                label.text = LaneNames[i];
                label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                label.rectTransform.sizeDelta = new Vector2(120f, 48f);
                label.gameObject.AddComponent<Outline>().effectDistance = new Vector2(3f, -3f);
                laneLabels[i] = label;
            }
            GameFont.Apply(rect.gameObject);
            rect.gameObject.SetActive(false);
        }

        /// <summary>
        /// 전투 화면의 라인을 실제 궤적 위에 겹쳐 그립니다. paths는 상단·중단·하단 순서의 화면 좌표이며,
        /// 각 경로는 던지는 쪽에서 맞는 쪽으로 이어집니다. 다음 Show나 Hide에서 사라집니다.
        /// </summary>
        public void ShowLanes(Vector2[][] paths)
        {
            if (paths == null || paths.Length != LaneNames.Length)
                throw new ArgumentException("Three lane paths are required.", nameof(paths));
            laneScreenPoints = paths;
            lanes.gameObject.SetActive(true);
            var local = new Vector2[paths.Length][];
            for (var i = 0; i < paths.Length; i++)
            {
                local[i] = new Vector2[paths[i].Length];
                for (var j = 0; j < paths[i].Length; j++)
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(maskRect, paths[i][j], null, out local[i][j]);
                var at = local[i][Mathf.RoundToInt((local[i].Length - 1) * LaneLabelAt)];
                laneLabels[i].rectTransform.anchoredPosition = at - maskRect.rect.center + new Vector2(0f, LaneLabelRise);
            }
            lanes.SetLanes(local, LaneColors);
            UpdateHole();
        }

        private void BuildDialogue(RectTransform parent)
        {
            dialogueRect = new GameObject("Dialogue", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            dialogueRect.SetParent(parent, false);
            dialogue = dialogueRect.gameObject;
            var box = dialogue.GetComponent<Image>();
            box.color = BoxColor;
            box.raycastTarget = false;

            var portraitRect = new GameObject("Portrait", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            portraitRect.SetParent(dialogueRect, false);
            portraitRect.anchorMin = portraitRect.anchorMax = new Vector2(0f, 0.5f);
            // 좌우반전해도 자리가 유지되도록 pivot은 가운데에 둡니다.
            portraitRect.pivot = new Vector2(0.5f, 0.5f);
            portraitRect.sizeDelta = new Vector2(PortraitSize, PortraitSize);
            portraitRect.anchoredPosition = new Vector2(BoxPadding + PortraitSize * 0.5f, 0f);
            portrait = portraitRect.GetComponent<Image>();
            portrait.preserveAspect = true;
            portrait.raycastTarget = false;

            var textLeft = BoxPadding * 2f + PortraitSize;
            speaker = Label("Speaker", dialogueRect, 36, SpeakerColor);
            var speakerRect = speaker.rectTransform;
            speakerRect.anchorMin = new Vector2(0f, 1f);
            speakerRect.anchorMax = Vector2.one;
            speakerRect.pivot = new Vector2(0.5f, 1f);
            speakerRect.offsetMin = new Vector2(textLeft, -BoxPadding - 44f);
            speakerRect.offsetMax = new Vector2(-BoxPadding, -BoxPadding * 0.6f);

            body = Label("Body", dialogueRect, BodyFontSize, Color.white);
            var bodyRect = body.rectTransform;
            bodyRect.anchorMin = Vector2.zero;
            bodyRect.anchorMax = Vector2.one;
            bodyRect.offsetMin = new Vector2(textLeft, BoxPadding);
            bodyRect.offsetMax = new Vector2(-BoxPadding, -BoxPadding - 56f);

            GameFont.Apply(dialogue);
            PlaceDialogue(DialoguePlacement.Bottom);
        }

        // 눌러야 할 곳을 가리키는 손가락입니다. 검지 끝을 pivot으로 두며 터치를 가로채지 않습니다.
        private void BuildCursor(Transform parent)
        {
            cursor = new GameObject("Finger Cursor", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            cursor.SetParent(parent, false);
            cursor.anchorMin = cursor.anchorMax = new Vector2(0.5f, 0.5f);
            cursor.pivot = CursorTip;
            cursor.sizeDelta = new Vector2(CursorSize, CursorSize);
            var image = cursor.GetComponent<Image>();
            image.sprite = Resources.Load<Sprite>(CursorPath);
            image.preserveAspect = true;
            image.raycastTarget = false;
            if (image.sprite == null) Debug.LogError("Tutorial cursor sprite is missing: " + CursorPath);
            cursor.gameObject.SetActive(false);
        }

        private Sprite LoadPortrait(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (id != HeroPortraitId) return Resources.Load<Sprite>(PortraitPath + id);
            if (heroPortrait == null) heroPortrait = CropHero();
            return heroPortrait;
        }

        // idle 프레임(64px)은 여백이 커서, 발 위치(pivot) 주변 32px만 잘라 전신이 대사창에서 보이게 합니다.
        private static Sprite CropHero()
        {
            var frame = Array.Find(Resources.LoadAll<Sprite>(HeroSheet), sprite => sprite.name == HeroFrame);
            if (frame == null)
            {
                Debug.LogError($"Tutorial hero sprite is missing: {HeroSheet}/{HeroFrame}");
                return null;
            }
            var x = Mathf.Clamp(frame.pivot.x - HeroCrop * 0.5f, 0f, frame.rect.width - HeroCrop);
            var y = Mathf.Clamp(frame.pivot.y - HeroCropBelowFeet, 0f, frame.rect.height - HeroCrop);
            var cropped = Sprite.Create(frame.texture, new Rect(frame.rect.x + x, frame.rect.y + y, HeroCrop, HeroCrop),
                new Vector2(0.5f, 0.5f), frame.pixelsPerUnit, 0, SpriteMeshType.FullRect);
            cropped.name = frame.name;
            return cropped;
        }

        private static Text Label(string name, Transform parent, int size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var text = go.GetComponent<Text>();
            // GameFont가 없을 때를 대비한 기본 글꼴입니다. GameFont.Apply가 덮어씁니다.
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = size;
            text.color = color;
            text.alignment = TextAnchor.UpperLeft;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.supportRichText = false;
            text.raycastTarget = false;
            text.text = string.Empty;
            return text;
        }

        private static RectTransform Stretch(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        public void Show(TutorialStep step, RectTransform highlight)
        {
            if (step == null) throw new ArgumentNullException(nameof(step));

            var hasText = !string.IsNullOrEmpty(step.Text);
            mask.color = new Color(0f, 0f, 0f, hasText || highlight != null ? DimAlpha : 0f);
            mask.BlocksInput = true;

            acceptTap = false;
            for (var i = 0; i < step.Completion.Count; i++)
                if (step.Completion[i].Kind == TutorialSignalKind.Tap) acceptTap = true;
            // 터치 진행 단계에서는 구멍 안의 터치도 아래 UI로 보내지 않고 화면 터치로 받습니다.
            mask.HolePassesInput = !acceptTap;

            dialogue.SetActive(hasText);
            var narration = step.Speaker == Narrator;
            speaker.gameObject.SetActive(!narration);
            portrait.gameObject.SetActive(!narration);
            speaker.text = narration ? string.Empty : step.Speaker ?? string.Empty;
            var sprite = narration ? null : LoadPortrait(step.PortraitId);
            // 주인공은 대사 쪽(오른쪽)을 보도록 좌우반전합니다.
            portrait.rectTransform.localScale = new Vector3(step.PortraitId == HeroPortraitId ? -1f : 1f, 1f, 1f);
            portrait.sprite = sprite;
            // 일러스트가 없으면 화자별 단색 블록을 보입니다.
            portrait.color = sprite != null ? Color.white : BlockColor(step.Speaker);
            var textLeft = narration ? BoxPadding : BoxPadding * 2f + PortraitSize;
            body.rectTransform.offsetMin = new Vector2(textLeft, BoxPadding);
            body.rectTransform.offsetMax = new Vector2(-BoxPadding, narration ? -BoxPadding : -BoxPadding - 56f);
            var shout = step.TextStyle == ShoutStyle;
            body.fontSize = shout ? BodyFontSize * 2 : BodyFontSize;
            body.fontStyle = shout ? FontStyle.Bold : FontStyle.Normal;
            StartTyping(hasText ? step.Text : string.Empty);
            fixedPlacement = step.TextPosition switch
            {
                "top" => DialoguePlacement.Top,
                "bottom" => DialoguePlacement.Bottom,
                _ => null
            };
            showCursor = step.FingerCursor && highlight != null;
            cursor.gameObject.SetActive(false);
            // 라인 미리보기는 실제 궤적을 아는 TutorialGuide가 이어서 ShowLanes로 켭니다.
            lanes.gameObject.SetActive(false);

            target = highlight;
            targetCamera = null;
            if (highlight != null)
            {
                var canvas = highlight.GetComponentInParent<Canvas>();
                var rootCanvas = canvas != null ? canvas.rootCanvas : null;
                if (rootCanvas != null && rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
                    targetCamera = rootCanvas.worldCamera;
            }

            root.SetActive(true);
            DisableNavigation();
            UpdateHole();
        }

        public void Hide()
        {
            root.SetActive(false);
            target = null;
            targetCamera = null;
            typing = false;
            acceptTap = false;
            showCursor = false;
            cursor.gameObject.SetActive(false);
            lanes.gameObject.SetActive(false);
            mask.SetHole(null);
            RestoreNavigation();
        }

        /// <summary>테스트에서 마스크 터치를 흉내 냅니다.</summary>
        public void SimulateTapForTest() => HandleTap();

        private void HandleTap()
        {
            if (!root.activeSelf || !acceptTap) return;
            if (typing)
            {
                // 타이핑 중의 터치는 문장을 모두 보여 주기만 합니다.
                ShowChars(prefixes.Count - 1);
                typing = false;
                return;
            }
            TapAdvanced?.Invoke();
        }

        private void StartTyping(string text)
        {
            // 타이핑 중 Update에서 문자열을 만들지 않도록 문장의 앞부분을 미리 만들어 둡니다.
            prefixes.Clear();
            prefixes.Add(string.Empty);
            for (var i = 1; i < text.Length; i++)
                prefixes.Add(char.IsHighSurrogate(text[i - 1]) ? prefixes[i - 1] : text.Substring(0, i));
            if (text.Length > 0) prefixes.Add(text);

            typedChars = 0f;
            shownChars = -1;
            ShowChars(0);
            typing = text.Length > 0;
        }

        private void ShowChars(int count)
        {
            if (count == shownChars) return;
            shownChars = count;
            body.text = prefixes[count];
        }

        private void Update()
        {
            if (!typing) return;
            var last = prefixes.Count - 1;
            typedChars += Time.unscaledDeltaTime * CharsPerSecond;
            var count = typedChars >= last ? last : (int)typedChars;
            ShowChars(count);
            if (count >= last) typing = false;
        }

        private void LateUpdate()
        {
            if (root.activeSelf) UpdateHole();
        }

        private void UpdateHole()
        {
            Rect? hole = null;
            var targetInLowerHalf = false;
            if (target != null && TryGetMaskRect(target, targetCamera, out var targetRect, out var screenCenterY))
            {
                hole = new Rect(targetRect.min - new Vector2(HolePadding, HolePadding),
                    targetRect.size + new Vector2(HolePadding * 2f, HolePadding * 2f));
                targetInLowerHalf = screenCenterY < Screen.height * 0.5f;
            }
            mask.SetHole(hole);
            PlaceCursor(hole);
            // 라인은 화면 가운데를 가로지르므로 미리보기 중의 대사창은 아래에 둡니다.
            if (dialogue.activeSelf)
                PlaceDialogue(lanes.gameObject.activeSelf ? DialoguePlacement.Bottom
                    : fixedPlacement ?? ChoosePlacement(hole, targetInLowerHalf));
        }

        // 손가락은 대상 아래에서 위를 가리키고, 화면 아래로 벗어나면 위에서 아래를 가리킵니다.
        private void PlaceCursor(Rect? hole)
        {
            var visible = showCursor && hole.HasValue;
            if (cursor.gameObject.activeSelf != visible) cursor.gameObject.SetActive(visible);
            if (!visible) return;
            var area = hole.Value;
            var tip = new Vector2(area.center.x, area.center.y - area.height * 0.15f);
            var fromAbove = tip.y - CursorSize * CursorTip.y - CursorBob < maskRect.rect.yMin;
            if (fromAbove) tip.y = area.center.y + area.height * 0.15f;
            var bob = (Mathf.Sin(Time.unscaledTime * 6f) + 1f) * 0.5f * CursorBob;
            var away = fromAbove ? 1f : -1f;
            cursor.localRotation = Quaternion.Euler(0f, 0f, fromAbove ? 180f : 0f);
            cursor.anchoredPosition = tip - maskRect.rect.center + new Vector2(0f, away * bob);
            var height = CursorSize + CursorBob;
            cursorArea = new Rect(tip.x - CursorSize * 0.65f, fromAbove ? tip.y : tip.y - height, CursorSize * 1.3f, height);
        }

        /// <summary>
        /// 대사창이 강조 대상과 스킬 버튼(쿨타임 표시 포함)을 모두 가리지 않는 위치를 고릅니다.
        /// 대상이 아래쪽 절반이면 위 → 가운데 → 아래, 아니면 아래 → 가운데 → 위 순서로 시도하고, 모두 겹치면 첫 후보를 씁니다.
        /// </summary>
        private DialoguePlacement ChoosePlacement(Rect? hole, bool targetInLowerHalf)
        {
            var avoidCount = 0;
            if (hole.HasValue) avoid[avoidCount++] = hole.Value;
            if (showCursor && hole.HasValue) avoid[avoidCount++] = cursorArea;
            for (var i = 0; i < SkillSlotIds.Length; i++)
            {
                if (TutorialTargets.TryGet(SkillSlotIds[i], out var slot) &&
                    TryGetMaskRect(slot, CameraFor(slot), out var slotRect, out _))
                    avoid[avoidCount++] = slotRect;
            }
            if (TutorialTargets.TryGet(ProjectileId, out var shot) && shot.gameObject.activeInHierarchy &&
                TryGetMaskRect(shot, CameraFor(shot), out var shotRect, out _))
                avoid[avoidCount++] = shotRect;

            var order = targetInLowerHalf ? TopFirst : BottomFirst;
            if (avoidCount == 0) return order[0];
            var safe = SafeAreaInMask();
            for (var i = 0; i < order.Length; i++)
            {
                var box = BoxRect(safe, order[i]);
                var clear = true;
                for (var j = 0; j < avoidCount && clear; j++)
                    if (box.Overlaps(avoid[j])) clear = false;
                if (clear) return order[i];
            }
            return order[0];
        }

        // 마스크 RectTransform의 로컬 좌표(기준 해상도 단위)로 대상 영역을 구합니다.
        private bool TryGetMaskRect(RectTransform rect, Camera camera, out Rect local, out float screenCenterY)
        {
            rect.GetWorldCorners(corners);
            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            var screenMinY = float.MaxValue;
            var screenMaxY = float.MinValue;
            for (var i = 0; i < corners.Length; i++)
            {
                var screen = RectTransformUtility.WorldToScreenPoint(camera, corners[i]);
                screenMinY = Mathf.Min(screenMinY, screen.y);
                screenMaxY = Mathf.Max(screenMaxY, screen.y);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(maskRect, screen, null, out var point);
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }
            local = new Rect(min, max - min);
            screenCenterY = (screenMinY + screenMaxY) * 0.5f;
            return true;
        }

        private static Camera CameraFor(RectTransform rect)
        {
            var canvas = rect.GetComponentInParent<Canvas>();
            var rootCanvas = canvas != null ? canvas.rootCanvas : null;
            return rootCanvas != null && rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? rootCanvas.worldCamera : null;
        }

        // Safe Area(대사창의 부모)를 마스크 로컬 좌표로 바꿉니다. 둘은 같은 캔버스에 있습니다.
        private Rect SafeAreaInMask()
        {
            ((RectTransform)dialogueRect.parent).GetWorldCorners(corners);
            Vector2 min = maskRect.InverseTransformPoint(corners[0]);
            Vector2 max = maskRect.InverseTransformPoint(corners[2]);
            return new Rect(min, max - min);
        }

        // PlaceDialogue와 같은 배치 규칙으로 후보 위치의 대사창 영역을 계산합니다.
        private static Rect BoxRect(Rect safe, DialoguePlacement placement)
        {
            var yMin = placement switch
            {
                DialoguePlacement.Top => safe.yMax - BoxEdge - BoxHeight,
                DialoguePlacement.Middle => safe.center.y - BoxHeight * 0.5f,
                _ => safe.yMin + BoxEdge
            };
            return new Rect(safe.xMin + BoxMargin, yMin, safe.width - BoxMargin * 2f, BoxHeight);
        }

        private void PlaceDialogue(DialoguePlacement placement)
        {
            if (dialoguePlacement == placement) return;
            dialoguePlacement = placement;
            var y = placement switch { DialoguePlacement.Top => 1f, DialoguePlacement.Middle => 0.5f, _ => 0f };
            dialogueRect.anchorMin = new Vector2(0f, y);
            dialogueRect.anchorMax = new Vector2(1f, y);
            dialogueRect.pivot = new Vector2(0.5f, y);
            dialogueRect.sizeDelta = new Vector2(-BoxMargin * 2f, BoxHeight);
            dialogueRect.anchoredPosition = new Vector2(0f, placement switch
            {
                DialoguePlacement.Top => -BoxEdge,
                DialoguePlacement.Middle => 0f,
                _ => BoxEdge
            });
        }

        private static Color BlockColor(string name)
        {
            if (string.IsNullOrEmpty(name)) return PortraitBlocks[0];
            var sum = 0;
            for (var i = 0; i < name.Length; i++) sum += name[i];
            return PortraitBlocks[sum % PortraitBlocks.Length];
        }

        private void DisableNavigation()
        {
            if (navigationSystem != null) return;
            var system = EventSystem.current;
            if (system == null) return;
            // 키보드·게임패드 Submit이 막힌 버튼을 누르지 못하게 합니다.
            navigationSystem = system;
            previousNavigation = system.sendNavigationEvents;
            system.sendNavigationEvents = false;
        }

        private void RestoreNavigation()
        {
            if (navigationSystem != null) navigationSystem.sendNavigationEvents = previousNavigation;
            navigationSystem = null;
        }

        private void OnDestroy()
        {
            if (heroPortrait != null) Destroy(heroPortrait);
            RestoreNavigation();
        }
    }
}
