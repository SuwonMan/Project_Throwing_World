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

    // x는 첫 번째 시작 열, y는 두 번째 시작 열입니다.
    private static readonly Vector2Int[] StartColumnPairs =
    {
        new Vector2Int(1, 3),
        new Vector2Int(2, 4),
        new Vector2Int(3, 5),
        new Vector2Int(1, 4),
        new Vector2Int(2, 5)
    };

    private void Start()
    {
        if (_nodePrefab == null)
        {
            Debug.LogError("Node Prefab에 MapNode 프리팹을 연결해 주세요.", this);
            return;
        }

        var manager = GameManager.Instance;
        if (manager != null && manager.TryGetRunMap(gameObject.scene, out var snapshot))
        {
            var (runRoutes, runGraph, runStarts, runContent) = ReadStage(snapshot);
            var view = DrawMap(runRoutes, runGraph, runStarts, runContent, null, true, true);
            view.RestoreRunProgress(runGraph.Next, snapshot);
            view.ConfirmationRequested += (row, col) => manager.EnterNode(snapshot.stageId, row, col, view.MapScrollPosition);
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
        var routes = new List<int[]>(routeCount);
        Vector2Int starts = default;

        StageGraph graph = null;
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
                    (routes, graph, starts, stageContent) = ReadStage(snapshot);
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
            ready = TryGenerateRoutes(routeCount, fullRoute ? 8 : 2, _previewMode == PreviewMode.FiveRoutes,
                routes, out graph, out starts, warning => Debug.LogWarning(warning, this));
        if (!ready)
        {
            if (routeCount != 5)
            {
                Debug.LogError("미리보기 생성 시도 6회 소진.", this);
                return;
            }
            if (!previewFallback)
                Debug.LogWarning("지도 생성 시도 6회 소진. D-2 대체 지도를 불러옵니다.", this);
            string error = LoadFallback(_fallbackMap == null ? null : _fallbackMap.text, routes, out graph, out starts);
            if (error != null)
            {
                Debug.LogError($"D-2 복구 실패: {error}. 지도 표시를 중단합니다.", this);
                return;
            }
        }

        ThrowingWorld.StageMap.StageContentAllocation allocation = null;
        if (graph != null && !restored)
        {
            try
            {
                allocation = Allocate(graph);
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
                var candidate = StageSaveBinding.Create(routes, stageContent);
                var catalog = Resources.Load<StageRegionCatalog>("StageMap/RegionCatalog");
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
        var preview = DrawMap(routes, graph, starts, stageContent, allocation, ready, fullRoute);
        if (preview == null) return;
        if (save != null) preview.AttachSave(save, graph.Next);
#if UNITY_EDITOR
        gameObject.AddComponent<StageBattlePreview>().Initialize(preview, stageContent);
#endif
        var resume = gameObject.AddComponent<StageResumeController>();
        resume.Initialize(preview, save, stageContent);
        if (save != null) gameObject.AddComponent<StageRunController>().Initialize(preview, save, this, resume);
    }

    public static StageSaveData PrepareRunStage(TextAsset fallback)
    {
        var routes = new List<int[]>(5);
        if (!TryGenerateRoutes(5, 8, true, routes, out var graph, out _, Debug.LogWarning))
        {
            string error = LoadFallback(fallback == null ? null : fallback.text, routes, out graph, out _);
            if (error != null) throw new InvalidDataException("D-2 복구 실패: " + error);
        }
        return StageSaveBinding.Create(routes, Allocate(graph).Content);
    }

    public static StageStartSelection RestoreRunStage(StageSaveData stage)
    {
        var (_, graph, _, _) = ReadStage(stage);
        return StageStartSelection.Restore(graph.Next, stage);
    }

    private static (List<int[]> routes, StageGraph graph, Vector2Int starts, Dictionary<(int row, int col), StageContent> content)
        ReadStage(StageSaveData snapshot)
    {
        if (snapshot.routes == null || snapshot.routes.Count != 5)
            throw new InvalidDataException("Saved routes missing.");
        var csv = new System.Text.StringBuilder("Row1,Row2,Row3,Row4,Row5,Row6,Row7,Row8\n");
        foreach (var route in snapshot.routes)
        {
            if (route == null || route.columns == null || route.columns.Length != 8)
                throw new InvalidDataException("Invalid saved route.");
            csv.AppendLine(string.Join(",", route.columns));
        }
        var routes = new List<int[]>(5);
        string error = LoadFallback(csv.ToString(), routes, out var graph, out var starts);
        if (error != null) throw new InvalidDataException(error);
        return (routes, graph, starts, StageSaveBinding.ValidateContentAndProgress(snapshot, graph.Next));
    }

    private static bool TryGenerateRoutes(int routeCount, int rows, bool validateGraph, List<int[]> routes,
        out StageGraph graph, out Vector2Int starts, System.Action<string> warn)
    {
        starts = default;
        graph = null;
        for (int attempt = 1; attempt <= 6; attempt++)
        {
            starts = StartColumnPairs[Random.Range(0, StartColumnPairs.Length)];
            if (!TryBuildRoutes(starts.x, starts.y, routeCount, rows, Random.Range, routes))
            {
                warn($"지도 시도 {attempt}/6: 중복 없는 경로 생성 한도 초과");
                continue;
            }
            if (validateGraph)
            {
                graph = StageGraph.Merge(routes);
                string error = graph.Validate(routes, starts.x, starts.y);
                if (error != null)
                {
                    warn($"구조 검증 실패 ({attempt}/6): {error}");
                    continue;
                }
            }
            return true;
        }
        return false;
    }

    private static StageContentAllocation Allocate(StageGraph graph)
    {
        // Independent streams: recovery never consumes the search stream.
        var searchRandom = new System.Random(Random.Range(0, int.MaxValue));
        var recoveryRandom = new System.Random(Random.Range(0, int.MaxValue));
        return StageContentAllocator.Allocate(graph.Next, searchRandom.Next, recoveryRandom.Next);
    }

    private StageStartSelectionView DrawMap(List<int[]> routes, StageGraph graph, Vector2Int starts,
        Dictionary<(int row, int col), StageContent> stageContent, StageContentAllocation allocation, bool ready, bool fullRoute)
    {
        _firstNode = GetNode(1, starts.x);
        GetNode(1, starts.y);
        if (graph == null)
        {
            foreach (var route in routes) ShowRoute(route, fullRoute);
        }
        else
        {
            // 검증한 연결을 그대로 그립니다. 같은 연결은 한 번만 존재합니다.
            foreach (var pair in graph.Next)
                foreach (var target in pair.Value)
                    AddSegment(GetNode(pair.Key.row, pair.Key.col), GetNode(target.row, target.col));

            var lines = routes.ConvertAll(route => string.Join(" → ", route) + " → 보스");
            string source = ready ? "구조 검증 통과" : "D-2 대체 지도 검증 통과";
            Debug.Log(source + " | 생성 경로 5개\n" + string.Join("\n", lines), this);
            var placement = graph.GetPlacementOrder(out int totalPaths);
            var report = new System.Text.StringBuilder($"실제 완주 경로 {totalPaths}개 | 콘텐츠 배치 순서");
            for (int i = 0; i < placement.Count; i++)
            {
                var node = placement[i];
                report.Append($"\n{i + 1}. {node.row}행 {node.col}열 · {node.paths}개 경로 통과");
            }
            Debug.Log(report.ToString(), this);
            foreach (var pair in stageContent)
            {
                if (pair.Key.row == 1 || pair.Key.row == 9) continue;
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
            selectionView.Initialize(_nodes, graph.Next);
        }

        Canvas.ForceUpdateCanvases();
        _layoutDirty = true;
        return selectionView;
    }

    public void PrepareNextLayer(StageSaveSession save)
    {
        if (!ThrowingWorld.StageMap.StageRunProgress.CanAdvance(save.Data) || !save.Data.nextLayerConfirmed)
            throw new System.InvalidOperationException("Saved next-layer confirmation is required.");
        var routes = new List<int[]>();
        StageGraph graph = null;
        Vector2Int starts = default;
        if (save.Data.nextRoutes != null && save.Data.nextRoutes.Count > 0)
        {
            var csv = new System.Text.StringBuilder("Row1,Row2,Row3,Row4,Row5,Row6,Row7,Row8\n");
            foreach (var route in save.Data.nextRoutes)
            {
                if (route == null || route.columns == null || route.columns.Length != 8)
                    throw new System.IO.InvalidDataException("Invalid prepared layer structure.");
                csv.AppendLine(string.Join(",", route.columns));
            }
            string error = LoadFallback(csv.ToString(), routes, out graph, out starts);
            if (error != null) throw new System.IO.InvalidDataException(error);
        }
        else
        {
            // Reuse the current generator's route builder, validator and D2 fallback.
            bool ready = false;
            for (int attempt = 0; _previewMode != PreviewMode.FallbackD2 && attempt < 6; attempt++)
            {
                starts = StartColumnPairs[Random.Range(0, StartColumnPairs.Length)];
                if (!TryBuildRoutes(starts.x, starts.y, 5, 8, Random.Range, routes)) continue;
                graph = StageGraph.Merge(routes);
                if (graph.Validate(routes, starts.x, starts.y) == null) { ready = true; break; }
            }
            if (!ready)
            {
                string error = LoadFallback(_fallbackMap == null ? null : _fallbackMap.text, routes, out graph, out starts);
                if (error != null) throw new System.IO.InvalidDataException(error);
            }
            // Persist verified structure before placement so placement retries never reroll it.
            var checkpoint = save.CopyData(); checkpoint.nextRoutes = new List<ThrowingWorld.StageMap.StageSavedRoute>();
            foreach (var route in routes) checkpoint.nextRoutes.Add(new ThrowingWorld.StageMap.StageSavedRoute { columns = (int[])route.Clone() });
            save.Save(checkpoint);
        }
        var search = new System.Random(Random.Range(0, int.MaxValue));
        var recovery = new System.Random(Random.Range(0, int.MaxValue));
        var allocation = ThrowingWorld.StageMap.StageContentAllocator.Allocate(graph.Next, search.Next, recovery.Next);
        var next = StageSaveBinding.Create(routes, allocation.Content);
        var candidate = save.CopyData();
        ThrowingWorld.StageMap.StageRunProgress.Advance(candidate, next.stageId, next.routes, next.content);
        ThrowingWorld.StageMap.StagePrototypeEvents.Assign(candidate, Random.Range);
        StageSaveBinding.ValidateContentAndProgress(candidate, graph.Next);
        save.Save(candidate);
    }

    private static string LoadFallback(string csv, List<int[]> routes, out StageGraph graph, out Vector2Int starts)
    {
        routes.Clear();
        graph = null;
        starts = default;
        if (string.IsNullOrWhiteSpace(csv)) return "Fallback Map CSV 누락";

        using (var reader = new System.IO.StringReader(csv.TrimStart('\uFEFF')))
        {
            if (reader.ReadLine()?.Trim() != "Row1,Row2,Row3,Row4,Row5,Row6,Row7,Row8")
                return "CSV 헤더 오류";
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                if (routes.Count == 5) return "경로 수 초과";
                string[] cells = line.Split(',');
                if (cells.Length != 8) return $"경로 {routes.Count + 1}의 행 수 오류";
                var route = new int[8];
                for (int i = 0; i < cells.Length; i++)
                {
                    if (!int.TryParse(cells[i], out route[i]) || route[i] < 1 || route[i] > 5)
                        return $"경로 {routes.Count + 1}, {i + 1}행의 열 값 오류";
                }
                routes.Add(route);
            }
        }
        if (routes.Count != 5) return "생성 경로 5개 필요";
        // CSV의 첫 두 줄은 왼쪽과 오른쪽 시작점의 기본 경로입니다.
        starts = new Vector2Int(routes[0][0], routes[1][0]);
        var candidate = StageGraph.Merge(routes);
        string error = candidate.Validate(routes, starts.x, starts.y);
        if (error == null) graph = candidate;
        return error;
    }

    private static bool TryBuildRoutes(int left, int right, int count, int rows,
        System.Func<int, int, int> pick, List<int[]> routes)
    {
        routes.Clear();
        for (int i = 0; i < count; i++)
        {
            int startColumn;
            if (i == 0) startColumn = left;
            else if (i == 1) startColumn = right;
            else startColumn = pick(0, 2) == 0 ? left : right;

            // 재시도할 때도 이번 경로에 배정된 시작점은 유지합니다.
            for (int attempt = 0; attempt < 21; attempt++)
            {
                var candidate = BuildRoute(startColumn, rows, routes, pick);
                if (routes.Exists(route => System.Linq.Enumerable.SequenceEqual(route, candidate)))
                    continue;
                routes.Add(candidate);
                break;
            }
            if (routes.Count != i + 1) return false;
        }
        return true;
    }

    private static int[] BuildRoute(int startColumn, int rowCount, List<int[]> accepted, System.Func<int, int, int> pick)
    {
        var columns = new int[rowCount];
        columns[0] = startColumn;
        for (int i = 1; i < rowCount; i++)
        {
            int from = columns[i - 1];
            int min = System.Math.Max(1, from - 1);
            int max = System.Math.Min(5, from + 1);

            // 서로 다른 출발점에서 열 순서가 뒤집히면 두 선이 중간에서 교차합니다.
            // 같은 곳에 도착하거나 같은 곳에서 갈라지는 연결은 허용합니다.
            foreach (var previous in accepted)
            {
                if (from < previous[i - 1]) max = System.Math.Min(max, previous[i]);
                if (from > previous[i - 1]) min = System.Math.Max(min, previous[i]);
            }
            columns[i] = pick(min, max + 1);
        }
        return columns;
    }

    private sealed class StageGraph
    {
        public readonly Dictionary<(int row, int col), HashSet<(int row, int col)>> Next =
            new Dictionary<(int, int), HashSet<(int, int)>>();

        public static StageGraph Merge(List<int[]> routes)
        {
            var graph = new StageGraph();
            graph.Next.Add((9, 0), new HashSet<(int, int)>());
            foreach (var route in routes)
            {
                for (int i = 0; i < route.Length; i++)
                {
                    var key = (i + 1, route[i]);
                    if (!graph.Next.TryGetValue(key, out var targets))
                    {
                        targets = new HashSet<(int, int)>();
                        graph.Next.Add(key, targets);
                    }
                    targets.Add(i + 1 == route.Length ? (9, 0) : (i + 2, route[i + 1]));
                }
            }
            return graph;
        }

        public List<(int row, int col, int paths)> GetPlacementOrder(out int totalPaths)
        {
            return ThrowingWorld.StageMap.StagePlacementOrder.GetPlacementOrder(Next, out totalPaths);
        }

        public string Validate(List<int[]> routes, int left, int right)
        {
            if (!System.Array.Exists(StartColumnPairs, pair => pair.x == left && pair.y == right))
                return "허용되지 않은 시작 열 조합";
            if (routes.Count != 5) return "생성 경로 수 오류";
            if (!Next.TryGetValue((9, 0), out var bossExits) || bossExits.Count != 0)
                return "공통 보스 누락 또는 보스 후속 연결";
            if (!Next.ContainsKey((1, left)) || !Next.ContainsKey((1, right)))
                return "시작 노드 누락";

            foreach (var pair in Next)
            {
                var from = pair.Key;
                if (from == (9, 0)) continue;
                if (from.row < 1 || from.row > 8 || from.col < 1 || from.col > 5)
                    return $"노드 좌표 오류: {from}";
                if (from.row == 1 && from.col != left && from.col != right)
                    return $"추가 시작점 발견: {from}";
                if (from.row == 8 && !pair.Value.SetEquals(new[] { (9, 0) }))
                    return $"8행 보스 연결 오류: {from}";
                if (pair.Value.Count < 1 || pair.Value.Count > 3)
                    return $"후속 연결 수 오류: {from}";
                foreach (var to in pair.Value)
                {
                    if (!Next.ContainsKey(to) || to.row != from.row + 1)
                        return $"목적지 또는 행 연결 오류: {from} → {to}";
                    if (from.row == 8) continue;
                    int delta = to.col - from.col;
                    if (System.Math.Abs(delta) > 1) return $"열 이동 범위 초과: {from} → {to}";
                    // 한 칸 대각선의 반대편 대각선이 같은 행 사이에 있으면 X자입니다.
                    if (delta != 0 && Next.TryGetValue((from.row, to.col), out var opposite)
                        && opposite.Contains((to.row, from.col)))
                        return $"연결선 교차: {from} → {to}";
                }
            }

            var signatures = new HashSet<string>();
            var usedNodes = new HashSet<(int, int)> { (9, 0) };
            var usedEdges = new HashSet<(int row, int col, int targetCol)>();
            foreach (var route in routes)
            {
                if (route.Length != 8) return "생성 경로의 행 수 오류";
                if (!signatures.Add(string.Join(",", route))) return "완전히 중복된 생성 경로";
                for (int i = 0; i < route.Length; i++)
                {
                    var from = (i + 1, route[i]);
                    var to = i == 7 ? (9, 0) : (i + 2, route[i + 1]);
                    if (!Next.TryGetValue(from, out var exits) || !exits.Contains(to))
                        return $"생성 경로 연결 누락: {from} → {to}";
                    usedNodes.Add(from);
                    usedEdges.Add((i + 1, route[i], to.Item2));
                }
            }
            // 모든 노드·연결이 시작→보스 완주 경로에 속하는지 확인합니다.
            if (usedNodes.Count != Next.Count) return "완주 경로에 속하지 않는 노드";
            int edgeCount = 0;
            foreach (var exits in Next.Values) edgeCount += exits.Count;
            if (edgeCount != usedEdges.Count) return "생성 경로에 없는 연결";
            return null;
        }
    }

    private RectTransform GetNode(int row, int column)
    {
        var key = (row, column);
        if (!_nodes.TryGetValue(key, out var node))
        {
            node = row == 9 ? CreateNode(9, 3, "Boss_R9") : CreateNode(row, column);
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
        if (includeBoss) AddSegment(from, GetNode(9, 0));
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
        for (int row = 1; row <= 8; row++)
        {
            for (int column = 1; column <= 5; column++)
            {
                CreateNode(row, column, $"Preview_R{row}_C{column}");
            }
        }

        // 보스는 열 좌표가 없는 공통 노드이며, 화면에서는 가운데에 표시합니다.
        CreateNode(9, 3, "Preview_R9_Boss");
    }

    private RectTransform CreateNode(int row, int column, string displayName = null)
    {
        RectTransform node = Instantiate(_nodePrefab, transform, false);
        node.name = displayName ?? (row == 1 ? $"StartNode_R1_C{column}" : $"Node_R{row}_C{column}");

        // 행의 높이는 양피지 전체 높이에 비례합니다. 1행은 10%, 9행은 90%입니다.
        Vector2 anchor = new Vector2(0.5f, row / 10f);
        node.anchorMin = anchor;
        node.anchorMax = anchor;
        node.anchoredPosition = new Vector2((column - 3) * 180f, 0f);

        Sprite icon = null;
        if (row == 1) icon = _battleIcon;
        if (row == 9)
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

    private void LateUpdate()
    {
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
    }
}
