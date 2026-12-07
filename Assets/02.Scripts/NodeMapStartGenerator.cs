using System.Collections.Generic;
using System.IO;
using ThrowingWorld.StageMap;
using ThrowingWorld.Unity;
using UnityEngine;
using UnityEngine.UI;

public class NodeMapStartGenerator : MonoBehaviour
{
    [SerializeField] private RectTransform _nodePrefab;
    [SerializeField] private Sprite _battleIcon;
    [SerializeField] private Sprite _bossIcon;
    [SerializeField, Min(1f)] private float _bossNodeSize = 130f;

    [SerializeField] private RectTransform _pathDashPrefab;
    [SerializeField, Min(0f)] private float _dashGap = 12f;

    [SerializeField] private Sprite _eventIcon;
    [SerializeField] private Sprite _shopIcon;

    // 지금 고를 수 없는 노드의 회색 아이콘입니다. 없으면 투명도만 낮춥니다.
    public const string DimIconSheet = "StageMap/지도 배치 미선택 아이콘";
    // 지금 고를 수 없는 경로의 회색 점선입니다. 검정 점선과 같은 배치라 같은 UV 영역을 씁니다.
    public const string DimPathTexture = "StageMap/노드 경로 선(회색)";
    private StageStartSelectionView _selectionView;

    private enum PreviewMode
    {
        FirstRoute,
        Grid,
        FirstStep,
        TwoBaseRoutes,
        FiveRoutes,
        FallbackD2
    }

    [SerializeField] private PreviewMode _previewMode = PreviewMode.FiveRoutes;
    private readonly Dictionary<(int row, int column), RectTransform> _nodes = new Dictionary<(int, int), RectTransform>();
    private readonly Dictionary<(RectTransform from, RectTransform to), RectTransform> _segments = new Dictionary<(RectTransform, RectTransform), RectTransform>();
    [SerializeField] private TextAsset _fallbackMap;
    [SerializeField] private bool _saveProgress = true;
    public string StageSavePath => System.IO.Path.Combine(StageSaveSession.DirectoryPath, _previewMode + ".json");
    private RectTransform _firstNode;
    private bool _layoutDirty;

    private void Start()
    {
        if (_nodePrefab == null)
        {
            Debug.LogError("Node Prefab에 MapNode 프리팹을 연결해 주세요.", this);
            return;
        }
        FitContentWidth();

        var manager = GameManager.Instance;
        if (manager != null && manager.TryGetRunMap(gameObject.scene, out var snapshot))
        {
            var (runStructure, runContent) = manager.Mode == RunMode.Tutorial ? ReadTutorialStage(snapshot) : ReadStage(snapshot);
            // 튜토리얼 지도의 마지막 전투는 대사에서 보스로 부르므로 보스 모양으로 그립니다. 전투 규칙은 일반 전투 그대로입니다.
            var bossLookRow = manager.Mode == RunMode.Tutorial ? snapshot.content.Count : 0;
            var view = DrawMap(runStructure, runContent, null, true, true, bossLookRow);
            view.RestoreRunProgress(runStructure.Next, snapshot);
            view.ConfirmationRequested += (row, col) => manager.EnterNode(snapshot.stageId, row, col, view.MapScrollPosition);
            // 상단 HUD(초상화·체력·계층 정보·버튼)입니다. 팝업보다 먼저 만들어 팝업 배경 뒤에 그립니다(기획서 7.2.3).
            _hud = StageMapHudView.Create(_fixedUi, _safeArea);
            // 골드는 기존 MapGoldView가 계속 갱신하고, 위치만 HUD 우측 그룹으로 옮깁니다(기획서 7.2.4).
            var gold = _fixedUi.parent.GetComponentInChildren<MapGoldView>(true);
            if (gold != null)
            {
                gold.PlaceInHud((RectTransform)_hud.transform);
                _hud.SetGoldGroup(gold.HudGroup);
            }
            // 상태창·설정 팝업 틀입니다. 열리면 지도 입력을 멈추고 임시 선택을 지웁니다(기획서 7.2.6).
            _popups = StageMapPopupHost.Create(_fixedUi);
            _popups.CanOpen = () => view.CanOpenPopup;
            _popups.Opened += view.OnPopupOpened;
            _popups.Closed += view.OnPopupClosed;
            // 상태창: 기존 무기 장착 화면의 조회 모드를 팝업으로 엽니다(기획서 7.2.5). 환경 설정도 같은 지도 위 팝업입니다.
            var popups = _popups;
            _hud.SetStatusAction(() =>
            {
                if (RunLoadoutStatusView.CanShowCurrentRun)
                    popups.Open(slot => RunLoadoutStatusView.ShowCurrentRun(slot, popups.Close));
            });
            // 환경 설정의 "튜토리얼" 버튼입니다(2026-12-07 연결). 빌드 런의 지도에서만 보이고, 튜토리얼 런·테스트 모드에서는 숨깁니다.
            // 튜토리얼이 끝나면 메인 화면을 거쳐 지금 런으로 돌아옵니다(TutorialReturn). 시작하지 못하면 설정 창에 그대로 머뭅니다.
            System.Action onTutorial = manager.Mode != RunMode.Build ? null : () =>
            {
                if (TutorialReturn.LaunchFromMap(manager)) popups.Close();
            };
            _hud.SetSettingsAction(() => popups.Open(slot => MapSettingsView.Show(slot, popups.Close, onTutorial: onTutorial)));
            // 튜토리얼 안내가 강조할 노드(순번 = 행)·상태창 버튼·범례를 등록하고 지도가 준비됐음을 알립니다.
            if (manager.Mode == RunMode.Tutorial)
            {
                foreach (var node in _nodes) TutorialTargets.Register($"map_node_{node.Key.row}", node.Value);
                TutorialTargets.Register("map_status_button", (RectTransform)_hud.StatusButton.transform);
                TutorialTargets.Register("map_legend", GetComponent<StageMapLegendView>().Panel);
                manager.ReportTutorialMap(popups);
            }
            // 계층 진입(원형 페이드로 들어온 경우)에만 보스 → 시작 노드 연출을 재생합니다. 콘텐츠 복귀(와이프)에는 재생하지 않습니다.
            if (ScreenWipe.OpeningCircle) view.PlayFloorIntro(() => ScreenWipe.Active);
            return;
        }

        if (_previewMode == PreviewMode.Grid)
        {
            CreateGridPreview();
            return;
        }

        bool fullRoute = _previewMode != PreviewMode.FirstStep;
        bool previewFallback = _previewMode == PreviewMode.FallbackD2;
        int routeCount = (_previewMode == PreviewMode.FiveRoutes || previewFallback) ? 5 :
                         _previewMode == PreviewMode.TwoBaseRoutes ? 2 : 1;
        StageMapStructure structure = null;
        bool ready = false;
        bool restored = false;
        StageSaveSession save = null;
        ThrowingWorld.StageMap.StageSaveData saved = null;
        Dictionary<(int row, int col), ThrowingWorld.StageMap.StageContent> stageContent = null;
        if (Application.isPlaying && _saveProgress && routeCount == 5)
        {
            try
            {
                save = new StageSaveSession(StageSavePath);
                save.ValidateSnapshot = snapshot =>
                {
                    (structure, stageContent) = ReadStage(snapshot);
                };
                saved = save.Load();
                restored = ready = saved != null;
            }
            catch (System.Exception error)
            {
                Debug.LogError("스테이지 저장 읽기/검증 실패. 원본을 보존하고 지도 생성을 중단합니다: " + error.Message, this);
                return;
            }
        }
        if (!restored && !previewFallback)
            ready = StageMapStructure.TryGenerate(routeCount, fullRoute ? StageMapStructure.RouteRowCount : 2,
                _previewMode == PreviewMode.FiveRoutes, Random.Range, warning => Debug.LogWarning(warning, this), out structure);
        if (!ready)
        {
            if (routeCount != 5)
            {
                Debug.LogError("미리보기 생성 시도 6회 소진.", this);
                return;
            }
            if (!previewFallback)
                Debug.LogWarning("지도 생성 시도 6회 소진. D-2 대체 지도를 불러옵니다.", this);
            string error = StageMapStructure.FromCsv(_fallbackMap == null ? null : _fallbackMap.text, out structure);
            if (error != null)
            {
                Debug.LogError($"D-2 복구 실패: {error}. 지도 표시를 중단합니다.", this);
                return;
            }
        }

        ThrowingWorld.StageMap.StageContentAllocation allocation = null;
        if (structure.Next != null && !restored)
        {
            try
            {
                allocation = Allocate(structure.Next);
                stageContent = allocation.Content;
            }
            catch (System.Exception error)
            {
                Debug.LogError("콘텐츠 배치 기술 오류. 지도 표시를 중단합니다: " + error, this);
                return;
            }
        }
        if (save != null && !restored)
        {
            try
            {
                var candidate = StageSaveBinding.Create(structure.Routes, stageContent);
                var catalog = Resources.Load<StageRegionCatalog>(StageRegionCatalog.ResourcePath);
                if (catalog == null) throw new System.IO.InvalidDataException("Prototype region catalog is missing.");
                ThrowingWorld.StageMap.StageRunProgress.Start(candidate, catalog.regions);
                ThrowingWorld.StageMap.StagePrototypeEvents.Assign(candidate, Random.Range);
                save.Save(candidate);
            }
            catch (System.Exception error)
            {
                Debug.LogError("스테이지 최초 저장 실패. 지도 표시를 중단합니다: " + error.Message, this);
                return;
            }
        }
        var preview = DrawMap(structure, stageContent, allocation, ready, fullRoute);
        if (preview == null) return;
        if (save != null) preview.AttachSave(save, structure.Next);
#if UNITY_EDITOR
        gameObject.AddComponent<StageBattlePreview>().Initialize(preview, stageContent);
#endif
        var resume = gameObject.AddComponent<StageResumeController>();
        resume.Initialize(preview, save, stageContent);
        if (save != null) gameObject.AddComponent<StageRunController>().Initialize(preview, save, this, resume);
    }

    // main의 RunStageBridge와 통합 런이 호출하는 진입점입니다. 시그니처를 유지합니다.
    public static StageSaveData PrepareRunStage(TextAsset fallback)
    {
        if (!StageMapStructure.TryGenerate(StageMapStructure.RouteCount, StageMapStructure.RouteRowCount, true,
                Random.Range, Debug.LogWarning, out var structure))
        {
            string error = StageMapStructure.FromCsv(fallback == null ? null : fallback.text, out structure);
            if (error != null) throw new InvalidDataException("D-2 복구 실패: " + error);
        }
        var stage = StageSaveBinding.Create(structure.Routes, Allocate(structure.Next).Content);
        // 통합 런에서도 이벤트 노드의 상황을 지도 생성 시점에 확정해 저장합니다.
        StagePrototypeEvents.Assign(stage, Random.Range);
        return stage;
    }

    // main의 RunProgress가 저장된 지도의 이동 규칙을 복원할 때 호출합니다. 시그니처를 유지합니다.
    public static StageStartSelection RestoreRunStage(StageSaveData stage)
    {
        var (structure, _) = ReadStage(stage);
        return StageStartSelection.Restore(structure.Next, stage);
    }

    // 튜토리얼의 고정 지도는 일반 지도의 8행·보스 검증을 거치지 않습니다.
    private static (StageMapStructure structure, Dictionary<(int row, int col), StageContent> content)
        ReadTutorialStage(StageSaveData snapshot)
    {
        var content = new Dictionary<(int row, int col), StageContent>();
        foreach (var node in snapshot.content) content.Add((node.row, node.col), node.type);
        return (TutorialStageMap.Structure(snapshot), content);
    }

    private static (StageMapStructure structure, Dictionary<(int row, int col), StageContent> content)
        ReadStage(StageSaveData snapshot)
    {
        if (snapshot.routes == null || snapshot.routes.Count != StageMapStructure.RouteCount)
            throw new InvalidDataException("Saved routes missing.");
        foreach (var route in snapshot.routes)
            if (route == null || route.columns == null || route.columns.Length != StageMapStructure.RouteRowCount)
                throw new InvalidDataException("Invalid saved route.");
        string error = StageMapStructure.FromSaved(snapshot.routes, out var structure);
        if (error != null) throw new InvalidDataException(error);
        return (structure, StageSaveBinding.ValidateContentAndProgress(snapshot, structure.Next));
    }

    private static StageContentAllocation Allocate(Dictionary<(int row, int col), HashSet<(int row, int col)>> next)
    {
        // Independent streams: recovery never consumes the search stream.
        var searchRandom = new System.Random(Random.Range(0, int.MaxValue));
        var recoveryRandom = new System.Random(Random.Range(0, int.MaxValue));
        return StageContentAllocator.Allocate(next, searchRandom.Next, recoveryRandom.Next);
    }

    private StageStartSelectionView DrawMap(StageMapStructure structure,
        Dictionary<(int row, int col), StageContent> stageContent, StageContentAllocation allocation, bool ready, bool fullRoute,
        int bossLookRow = 0)
    {
        var graph = structure.Next;
        _firstNode = GetNode(1, structure.LeftStart);
        GetNode(1, structure.RightStart);
        if (graph == null)
        {
            // 구조 검증을 생략한 미리보기 모드는 생성 경로만 그립니다.
            foreach (var route in structure.Routes) ShowRoute(route, fullRoute);
        }
        else
        {
            // 검증한 연결을 그대로 그립니다. 같은 연결은 한 번만 존재합니다.
            foreach (var pair in graph)
                foreach (var target in pair.Value)
                    AddSegment(GetNode(pair.Key.row, pair.Key.col), GetNode(target.row, target.col));

            var lines = structure.Routes.ConvertAll(route => string.Join(" → ", route) + " → 보스");
            string source = ready ? "구조 검증 통과" : "D-2 대체 지도 검증 통과";
            Debug.Log(source + " | 생성 경로 5개\n" + string.Join("\n", lines), this);
            var placement = StagePlacementOrder.GetPlacementOrder(graph, out int totalPaths);
            var report = new System.Text.StringBuilder($"실제 완주 경로 {totalPaths}개 | 콘텐츠 배치 순서");
            for (int i = 0; i < placement.Count; i++)
            {
                var node = placement[i];
                report.Append($"\n{i + 1}. {node.row}행 {node.col}열 · {node.paths}개 경로 통과");
            }
            Debug.Log(report.ToString(), this);
            foreach (var pair in stageContent)
            {
                if (pair.Key.row == 1 || pair.Key.row == StageMapStructure.Boss.row) continue;
                Sprite icon = pair.Value == ThrowingWorld.StageMap.StageContent.Event ? _eventIcon :
                    pair.Value == ThrowingWorld.StageMap.StageContent.Shop ? _shopIcon : _battleIcon;
                var node = GetNode(pair.Key.row, pair.Key.col);
                node.name += "_" + pair.Value;
                if (icon != null && node.TryGetComponent<Image>(out var image))
                {
                    image.sprite = icon;
                    image.preserveAspect = true;
                }
            }
            // 회색 아이콘은 밝은 아이콘을 기준으로 고르므로, 선택 화면을 만들기 전에 바꿉니다.
            foreach (var pair in _nodes)
                if (pair.Key.row == bossLookRow) ShowAsBoss(pair.Value);
            if (_eventIcon == null || _shopIcon == null)
                Debug.LogWarning("Event Icon / Shop Icon 참조를 연결해 주세요. 배정 결과는 노드 이름에서도 확인할 수 있습니다.", this);
            if (allocation != null) Debug.Log($"콘텐츠 전체 경로 검증 통과 | 탐색 {allocation.SearchAttempts}회 | 후보 검사 {string.Join(",", allocation.CandidateChecks)} | 즉시 제외 {string.Join(",", allocation.ImmediateRejections)} | 되돌림 {string.Join(",", allocation.Backtracks)} | D 복구 {allocation.UsedRecovery} | 복구 제안/검사/수용 {allocation.RecoveryProposals}/{allocation.RecoveryChecks}/{allocation.RecoveryAccepted}", this);
        }

        if (_pathDashPrefab == null)
            Debug.LogWarning("Path Dash Prefab에 PathDash를 연결해 주세요.", this);

        StageStartSelectionView selectionView = null;
        if (graph != null)
        {
            selectionView = gameObject.AddComponent<StageStartSelectionView>();
            var dim = new Dictionary<string, Sprite>();
            foreach (var sprite in Resources.LoadAll<Sprite>(DimIconSheet)) dim[sprite.name] = sprite;
            Sprite Dim(string name) => dim.TryGetValue(name, out var sprite) ? sprite : null;
            selectionView.Initialize(_nodes, graph, new[]
            {
                (_battleIcon, Dim("Node_Battle_Dim")), (_eventIcon, Dim("Node_Event_Dim")),
                (_shopIcon, Dim("Node_Shop_Dim")), (_bossIcon, Dim("Node_Boss_Dim"))
            });
            var keys = new Dictionary<RectTransform, (int row, int col)>();
            foreach (var pair in _nodes) keys[pair.Value] = (pair.Key.row, pair.Key.column);
            var paths = new List<((int row, int col) from, (int row, int col) to, RectTransform path)>();
            foreach (var segment in _segments) paths.Add((keys[segment.Key.from], keys[segment.Key.to], segment.Value));
            var dash = _pathDashPrefab != null && _pathDashPrefab.TryGetComponent<RawImage>(out var raw) ? raw.texture : null;
            selectionView.ShowPaths(paths, dash, Resources.Load<Texture2D>(DimPathTexture));
            _selectionView = selectionView;
            // 노드 종류 범례: 지도와 같은 아이콘을 지도 영역 오른쪽 가운데에 표시합니다.
            var legend = GetComponent<StageMapLegendView>();
            if (legend == null) legend = gameObject.AddComponent<StageMapLegendView>();
            legend.Show(EnsureFixedUi(), _battleIcon, _eventIcon, _shopIcon, _bossIcon);
            selectionView.SetRightOccluder(legend.Panel);
        }

        Canvas.ForceUpdateCanvases();
        _layoutDirty = true;
        return selectionView;
    }

    public void PrepareNextLayer(StageSaveSession save)
    {
        if (!ThrowingWorld.StageMap.StageRunProgress.CanAdvance(save.Data) || !save.Data.nextLayerConfirmed)
            throw new System.InvalidOperationException("Saved next-layer confirmation is required.");
        StageMapStructure structure = null;
        if (save.Data.nextRoutes != null && save.Data.nextRoutes.Count > 0)
        {
            // 이미 저장한 다음 계층 구조는 재추첨하지 않고 그대로 사용합니다.
            string error = StageMapStructure.FromSaved(save.Data.nextRoutes, out structure);
            if (error != null) throw new System.IO.InvalidDataException("Invalid prepared layer structure: " + error);
        }
        else
        {
            // 최초 지도와 같은 생성·검증·D-2 대체 절차를 사용합니다.
            bool ready = _previewMode != PreviewMode.FallbackD2 && StageMapStructure.TryGenerate(
                StageMapStructure.RouteCount, StageMapStructure.RouteRowCount, true, Random.Range, null, out structure);
            if (!ready)
            {
                string error = StageMapStructure.FromCsv(_fallbackMap == null ? null : _fallbackMap.text, out structure);
                if (error != null) throw new System.IO.InvalidDataException(error);
            }
            // Persist verified structure before placement so placement retries never reroll it.
            var checkpoint = save.CopyData(); checkpoint.nextRoutes = new List<ThrowingWorld.StageMap.StageSavedRoute>();
            foreach (var route in structure.Routes) checkpoint.nextRoutes.Add(new ThrowingWorld.StageMap.StageSavedRoute { columns = (int[])route.Clone() });
            save.Save(checkpoint);
        }
        var allocation = Allocate(structure.Next);
        var next = StageSaveBinding.Create(structure.Routes, allocation.Content);
        var candidate = save.CopyData();
        ThrowingWorld.StageMap.StageRunProgress.Advance(candidate, next.stageId, next.routes, next.content);
        ThrowingWorld.StageMap.StagePrototypeEvents.Assign(candidate, Random.Range);
        StageSaveBinding.ValidateContentAndProgress(candidate, structure.Next);
        save.Save(candidate);
    }

    private RectTransform GetNode(int row, int column)
    {
        var key = (row, column);
        if (!_nodes.TryGetValue(key, out var node))
        {
            int boss = StageMapStructure.Boss.row;
            node = row == boss ? CreateNode(boss, StageMapLayout.BossDisplayColumn, "Boss_R" + boss) : CreateNode(row, column);
            _nodes.Add(key, node);
        }
        return node;
    }

    private void ShowRoute(int[] columns, bool includeBoss)
    {
        var from = GetNode(1, columns[0]);
        for (int i = 1; i < columns.Length; i++)
        {
            var to = GetNode(i + 1, columns[i]);
            AddSegment(from, to);
            from = to;
        }
        // 0은 열이 없는 공통 보스의 키이며 화면 위치는 중앙입니다.
        if (includeBoss) AddSegment(from, GetNode(StageMapStructure.Boss.row, StageMapStructure.Boss.col));
    }

    private void AddSegment(RectTransform from, RectTransform to)
    {
        if (_pathDashPrefab == null || _segments.ContainsKey((from, to))) return;

        var path = new GameObject($"Path_{from.name}_to_{to.name}", typeof(RectTransform))
            .GetComponent<RectTransform>();
        path.SetParent(transform, false);
        path.gameObject.layer = gameObject.layer;
        path.anchorMin = Vector2.zero;
        path.anchorMax = Vector2.one;
        path.offsetMin = Vector2.zero;
        path.offsetMax = Vector2.zero;
        path.SetSiblingIndex(_firstNode.GetSiblingIndex());
        _segments.Add((from, to), path);
    }

    private void CreateGridPreview()
    {
        for (int row = 1; row <= StageMapStructure.RouteRowCount; row++)
        {
            for (int column = 1; column <= StageMapStructure.ColumnCount; column++)
            {
                CreateNode(row, column, $"Preview_R{row}_C{column}");
            }
        }

        // 보스는 열 좌표가 없는 공통 노드이며, 화면에서는 세로 가운데에 표시합니다.
        int boss = StageMapStructure.Boss.row;
        CreateNode(boss, StageMapLayout.BossDisplayColumn, $"Preview_R{boss}_Boss");
    }

    private void ShowAsBoss(RectTransform node)
    {
        node.sizeDelta = Vector2.one * _bossNodeSize;
        if (_bossIcon != null && node.TryGetComponent<Image>(out var image))
        {
            image.sprite = _bossIcon;
            image.preserveAspect = true;
        }
    }

    private RectTransform CreateNode(int row, int column, string displayName = null)
    {
        RectTransform node = Instantiate(_nodePrefab, transform, false);
        node.name = displayName ?? (row == 1 ? $"StartNode_R1_C{column}" : $"Node_R{row}_C{column}");

        // 수평 지도: 행은 왼쪽에서 오른쪽(X), 열은 위에서 아래(Y)입니다. Content 좌상단 기준 좌표입니다.
        node.anchorMin = node.anchorMax = new Vector2(0f, 1f);
        node.anchoredPosition = new Vector2(StageMapLayout.NodeX(row), -StageMapLayout.NodeY(column));

        Sprite icon = null;
        if (row == 1) icon = _battleIcon;
        if (row == StageMapStructure.Boss.row)
        {
            icon = _bossIcon;
            node.sizeDelta = Vector2.one * _bossNodeSize;
        }
        if (icon != null && node.TryGetComponent<Image>(out var image))
        {
            image.sprite = icon;
            image.preserveAspect = true;
        }
        return node;
    }

    private void OnRectTransformDimensionsChange()
    {
        _layoutDirty = true;
    }

    // 지도 위에 고정되는 UI(범례·HUD·팝업)의 공용 루트입니다(기획서 7.2.7).
    // StageMapFixedUI(전체 화면) → SafeArea(SafeAreaFitter, 하나만) → MapArea(상단 HUD 120 제외).
    public const string FixedUiName = "StageMapFixedUI";
    private RectTransform _fixedUi, _safeArea, _mapArea;
    private StageMapPopupHost _popups;
    private StageMapHudView _hud;
    public StageMapHudView Hud => _hud;
    public RectTransform FixedUi => _fixedUi;
    public RectTransform SafeAreaRoot => _safeArea;
    public StageMapPopupHost Popups => _popups;

    private RectTransform EnsureFixedUi()
    {
        var scroll = GetComponentInParent<ScrollRect>();
        if (scroll == null || scroll.transform.parent == null)
            throw new System.InvalidOperationException("A parent map ScrollRect is required.");
        var host = scroll.transform.parent;
        _fixedUi = FixedChild(host, FixedUiName);
        // 지도·기존 골드 표시보다 앞에 그려 팝업 배경이 화면 전체를 덮게 합니다.
        _fixedUi.SetAsLastSibling();
        _safeArea = FixedChild(_fixedUi, "SafeArea");
        if (!_safeArea.TryGetComponent<SafeAreaFitter>(out _)) _safeArea.gameObject.AddComponent<SafeAreaFitter>();
        _mapArea = FixedChild(_safeArea, "MapArea");
        _mapArea.offsetMax = new Vector2(0f, -StageMapLayout.HudHeight);
        return _mapArea;
    }

    private static RectTransform FixedChild(Transform parent, string name)
    {
        var rect = parent.Find(name) as RectTransform;
        if (rect == null)
        {
            rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.gameObject.layer = parent.gameObject.layer;
        }
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        return rect;
    }

    // 보스 이후 여백에 오른쪽 Safe Area 여백(Canvas 단위)을 더해 Content 너비를 맞춥니다(기획서 7.2.7).
    private Rect _fittedSafeArea;
    private Vector2Int _fittedScreen;

    private void FitContentWidth()
    {
        _fittedSafeArea = Screen.safeArea;
        _fittedScreen = new Vector2Int(Screen.width, Screen.height);
        var canvas = GetComponentInParent<Canvas>();
        float scale = canvas != null ? canvas.rootCanvas.scaleFactor : 0f;
        float inset = scale > 0f ? (_fittedScreen.x - _fittedSafeArea.xMax) / scale : 0f;
        var content = (RectTransform)transform;
        float width = StageMapLayout.ContentWidth(inset);
        if (!Mathf.Approximately(content.sizeDelta.x, width))
            content.sizeDelta = new Vector2(width, content.sizeDelta.y);
    }

    private void LateUpdate()
    {
        if (Screen.safeArea != _fittedSafeArea || Screen.width != _fittedScreen.x || Screen.height != _fittedScreen.y)
            FitContentWidth();
        if (!_layoutDirty) return;
        _layoutDirty = false;

        foreach (var segment in _segments)
            LayoutSegment(segment.Value, segment.Key.from, segment.Key.to);
    }

    private void LayoutSegment(RectTransform path, RectTransform startNode, RectTransform endNode)
    {
        Vector2 start = path.InverseTransformPoint(startNode.position);
        Vector2 end = path.InverseTransformPoint(endNode.position);
        Vector2 direction = (end - start).normalized;
        float startRadius = startNode.rect.width * 0.5f;
        float endRadius = endNode.rect.width * 0.5f;
        float usableLength = Vector2.Distance(start, end) - startRadius - endRadius;
        float dashLength = _pathDashPrefab.rect.width;
        int count = dashLength > 0f
            ? Mathf.Max(0, Mathf.FloorToInt((usableLength + _dashGap) / (dashLength + _dashGap)))
            : 0;

        float usedLength = count * dashLength + Mathf.Max(0, count - 1) * _dashGap;
        float firstCenter = startRadius + (usableLength - usedLength + dashLength) * 0.5f;
        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;

        while (path.childCount < count)
            Instantiate(_pathDashPrefab, path, false);

        for (int i = 0; i < path.childCount; i++)
        {
            RectTransform dash = (RectTransform)path.GetChild(i);
            dash.gameObject.SetActive(i < count);
            if (i >= count) continue;

            dash.anchorMin = dash.anchorMax = path.pivot;
            dash.pivot = new Vector2(0.5f, 0.5f);
            dash.anchoredPosition = start + direction * (firstCenter + i * (dashLength + _dashGap));
            dash.localRotation = Quaternion.Euler(0f, 0f, angle);
        }
        // 새로 만든 점선도 진행 상태에 맞는 검정/회색 이미지를 씁니다.
        if (_selectionView != null) _selectionView.ApplyPathLook(path);
    }
}
