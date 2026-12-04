using System;
using System.Collections.Generic;
using System.IO;

namespace ThrowingWorld.StageMap
{
    /// <summary>
    /// 노드 지도 한 장의 구조(생성 경로, 시작 열, 연결 그래프)를 만들고 검증하는 순수 규칙이다.
    /// 화면 표시, 저장, 콘텐츠 배치, 런 진행은 담당하지 않는다.
    /// 생성 규칙: 가로 5열, 경로 1~8행 + 공통 보스(9행), 시작 열 5조합 균등 추첨,
    /// 기본 경로 2개 + 추가 경로 3개, 경로별 총 21회·지도 총 6회 시도, 연결선 교차 금지.
    /// </summary>
    public sealed class StageMapStructure
    {
        public const int ColumnCount = 5;
        public const int RouteRowCount = 8;
        public const int RouteCount = 5;
        public const int MaxMapAttempts = 6;
        public const int MaxRouteAttempts = 21;
        public const string CsvHeader = "Row1,Row2,Row3,Row4,Row5,Row6,Row7,Row8";
        public static readonly (int row, int col) Boss = (9, 0);

        // left는 첫 번째 시작 열, right는 두 번째 시작 열입니다.
        private static readonly (int left, int right)[] StartColumnPairs =
        {
            (1, 3), (2, 4), (3, 5), (1, 4), (2, 5)
        };
        public static IReadOnlyList<(int left, int right)> StartPairs => StartColumnPairs;

        /// <summary>생성에 사용한 경로. 각 배열은 1~8행의 열 번호다.</summary>
        public List<int[]> Routes { get; }
        public int LeftStart { get; }
        public int RightStart { get; }
        /// <summary>검증된 연결 그래프. 구조 검증을 생략한 미리보기 모드에서는 null이다.</summary>
        public Dictionary<(int row, int col), HashSet<(int row, int col)>> Next { get; }

        private StageMapStructure(List<int[]> routes, int left, int right,
            Dictionary<(int row, int col), HashSet<(int row, int col)>> next)
        {
            Routes = routes;
            LeftStart = left;
            RightStart = right;
            Next = next;
        }

        /// <summary>가운데 열을 따라 갈림길과 보스 없이 이어지는 고정 지도입니다(튜토리얼).</summary>
        internal static StageMapStructure Linear(int length)
        {
            if (length < 1 || length > RouteRowCount) throw new ArgumentOutOfRangeException(nameof(length));
            const int column = (ColumnCount + 1) / 2;
            var route = new int[length];
            var next = new Dictionary<(int row, int col), HashSet<(int row, int col)>>();
            for (int row = 1; row <= length; row++)
            {
                route[row - 1] = column;
                var exits = new HashSet<(int row, int col)>();
                if (row < length) exits.Add((row + 1, column));
                next.Add((row, column), exits);
            }
            return new StageMapStructure(new List<int[]> { route }, column, column, next);
        }

        /// <summary>
        /// 시작 열 추첨부터 경로 생성·구조 검증까지 최대 6회 시도한다.
        /// 실패하면 false를 반환하며, 대체 지도 사용 여부는 호출자가 결정한다.
        /// </summary>
        public static bool TryGenerate(int routeCount, int rows, bool validateGraph,
            Func<int, int, int> pick, Action<string> warn, out StageMapStructure result)
        {
            if (pick == null) throw new ArgumentNullException(nameof(pick));
            result = null;
            for (int attempt = 1; attempt <= MaxMapAttempts; attempt++)
            {
                var starts = StartColumnPairs[pick(0, StartColumnPairs.Length)];
                var routes = new List<int[]>(routeCount);
                if (!TryBuildRoutes(starts.left, starts.right, routeCount, rows, pick, routes))
                {
                    warn?.Invoke($"지도 시도 {attempt}/{MaxMapAttempts}: 중복 없는 경로 생성 한도 초과");
                    continue;
                }
                Dictionary<(int row, int col), HashSet<(int row, int col)>> next = null;
                if (validateGraph)
                {
                    next = Merge(routes);
                    string error = Validate(routes, starts.left, starts.right, next);
                    if (error != null)
                    {
                        warn?.Invoke($"구조 검증 실패 ({attempt}/{MaxMapAttempts}): {error}");
                        continue;
                    }
                }
                result = new StageMapStructure(routes, starts.left, starts.right, next);
                return true;
            }
            return false;
        }

        /// <summary>D2 대체 지도 CSV를 읽어 검증된 구조를 만든다. 성공하면 null, 실패하면 오류 문구를 반환한다.</summary>
        public static string FromCsv(string csv, out StageMapStructure result)
        {
            result = null;
            if (string.IsNullOrWhiteSpace(csv)) return "Fallback Map CSV 누락";
            var routes = new List<int[]>(RouteCount);
            using (var reader = new StringReader(csv.TrimStart('﻿')))
            {
                if (reader.ReadLine()?.Trim() != CsvHeader) return "CSV 헤더 오류";
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    if (routes.Count == RouteCount) return "경로 수 초과";
                    string[] cells = line.Split(',');
                    if (cells.Length != RouteRowCount) return $"경로 {routes.Count + 1}의 행 수 오류";
                    var route = new int[RouteRowCount];
                    for (int i = 0; i < cells.Length; i++)
                    {
                        if (!int.TryParse(cells[i], out route[i]) || route[i] < 1 || route[i] > ColumnCount)
                            return $"경로 {routes.Count + 1}, {i + 1}행의 열 값 오류";
                    }
                    routes.Add(route);
                }
            }
            return FromRoutes(routes, out result);
        }

        /// <summary>저장된 경로를 문자열 변환 없이 복원·검증한다. 입력 배열은 복사해 사용한다.</summary>
        public static string FromSaved(IReadOnlyList<StageSavedRoute> saved, out StageMapStructure result)
        {
            result = null;
            if (saved == null) return "생성 경로 5개 필요";
            var routes = new List<int[]>(saved.Count);
            for (int r = 0; r < saved.Count; r++)
            {
                var columns = saved[r]?.columns;
                if (columns == null || columns.Length != RouteRowCount) return $"경로 {r + 1}의 행 수 오류";
                for (int i = 0; i < columns.Length; i++)
                    if (columns[i] < 1 || columns[i] > ColumnCount) return $"경로 {r + 1}, {i + 1}행의 열 값 오류";
                routes.Add((int[])columns.Clone());
            }
            return FromRoutes(routes, out result);
        }

        // CSV·저장 데이터의 첫 두 경로는 왼쪽과 오른쪽 시작점의 기본 경로입니다.
        private static string FromRoutes(List<int[]> routes, out StageMapStructure result)
        {
            result = null;
            if (routes.Count != RouteCount) return "생성 경로 5개 필요";
            int left = routes[0][0], right = routes[1][0];
            var next = Merge(routes);
            string error = Validate(routes, left, right, next);
            if (error == null) result = new StageMapStructure(routes, left, right, next);
            return error;
        }

        /// <summary>시작점별 기본 경로 2개와 추가 경로를 생성한다. 경로마다 최대 21회 시도한다.</summary>
        public static bool TryBuildRoutes(int left, int right, int count, int rows,
            Func<int, int, int> pick, List<int[]> routes)
        {
            routes.Clear();
            for (int i = 0; i < count; i++)
            {
                int startColumn;
                if (i == 0) startColumn = left;
                else if (i == 1) startColumn = right;
                else startColumn = pick(0, 2) == 0 ? left : right;

                // 재시도할 때도 이번 경로에 배정된 시작점은 유지합니다.
                for (int attempt = 0; attempt < MaxRouteAttempts; attempt++)
                {
                    var candidate = BuildRoute(startColumn, rows, routes, pick);
                    if (routes.Exists(route => SameRoute(route, candidate))) continue;
                    routes.Add(candidate);
                    break;
                }
                if (routes.Count != i + 1) return false;
            }
            return true;
        }

        private static bool SameRoute(int[] a, int[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        private static int[] BuildRoute(int startColumn, int rowCount, List<int[]> accepted, Func<int, int, int> pick)
        {
            var columns = new int[rowCount];
            columns[0] = startColumn;
            for (int i = 1; i < rowCount; i++)
            {
                int from = columns[i - 1];
                int min = Math.Max(1, from - 1);
                int max = Math.Min(ColumnCount, from + 1);

                // 서로 다른 출발점에서 열 순서가 뒤집히면 두 선이 중간에서 교차합니다.
                // 같은 곳에 도착하거나 같은 곳에서 갈라지는 연결은 허용합니다.
                foreach (var previous in accepted)
                {
                    if (from < previous[i - 1]) max = Math.Min(max, previous[i]);
                    if (from > previous[i - 1]) min = Math.Max(min, previous[i]);
                }
                columns[i] = pick(min, max + 1);
            }
            return columns;
        }

        /// <summary>생성 경로들을 공유 노드·연결로 합친다. 8행의 모든 노드는 공통 보스로 연결된다.</summary>
        public static Dictionary<(int row, int col), HashSet<(int row, int col)>> Merge(List<int[]> routes)
        {
            var next = new Dictionary<(int row, int col), HashSet<(int row, int col)>>
            {
                { Boss, new HashSet<(int row, int col)>() }
            };
            foreach (var route in routes)
            {
                for (int i = 0; i < route.Length; i++)
                {
                    var key = (i + 1, route[i]);
                    if (!next.TryGetValue(key, out var targets))
                    {
                        targets = new HashSet<(int row, int col)>();
                        next.Add(key, targets);
                    }
                    targets.Add(i + 1 == route.Length ? Boss : (i + 2, route[i + 1]));
                }
            }
            return next;
        }

        /// <summary>지도 구조 조건을 검사한다. 통과하면 null, 실패하면 오류 문구를 반환한다.</summary>
        public static string Validate(List<int[]> routes, int left, int right,
            Dictionary<(int row, int col), HashSet<(int row, int col)>> next)
        {
            if (Array.IndexOf(StartColumnPairs, (left, right)) < 0) return "허용되지 않은 시작 열 조합";
            if (routes.Count != RouteCount) return "생성 경로 수 오류";
            if (!next.TryGetValue(Boss, out var bossExits) || bossExits.Count != 0)
                return "공통 보스 누락 또는 보스 후속 연결";
            if (!next.ContainsKey((1, left)) || !next.ContainsKey((1, right)))
                return "시작 노드 누락";

            foreach (var pair in next)
            {
                var from = pair.Key;
                if (from == Boss) continue;
                if (from.row < 1 || from.row > RouteRowCount || from.col < 1 || from.col > ColumnCount)
                    return $"노드 좌표 오류: {from}";
                if (from.row == 1 && from.col != left && from.col != right)
                    return $"추가 시작점 발견: {from}";
                if (from.row == RouteRowCount && !pair.Value.SetEquals(new[] { Boss }))
                    return $"8행 보스 연결 오류: {from}";
                if (pair.Value.Count < 1 || pair.Value.Count > 3)
                    return $"후속 연결 수 오류: {from}";
                foreach (var to in pair.Value)
                {
                    if (!next.ContainsKey(to) || to.row != from.row + 1)
                        return $"목적지 또는 행 연결 오류: {from} → {to}";
                    if (from.row == RouteRowCount) continue;
                    int delta = to.col - from.col;
                    if (Math.Abs(delta) > 1) return $"열 이동 범위 초과: {from} → {to}";
                    // 한 칸 대각선의 반대편 대각선이 같은 행 사이에 있으면 X자입니다.
                    if (delta != 0 && next.TryGetValue((from.row, to.col), out var opposite)
                        && opposite.Contains((to.row, from.col)))
                        return $"연결선 교차: {from} → {to}";
                }
            }

            var signatures = new HashSet<string>();
            var usedNodes = new HashSet<(int, int)> { Boss };
            var usedEdges = new HashSet<(int row, int col, int targetCol)>();
            foreach (var route in routes)
            {
                if (route.Length != RouteRowCount) return "생성 경로의 행 수 오류";
                if (!signatures.Add(string.Join(",", route))) return "완전히 중복된 생성 경로";
                for (int i = 0; i < route.Length; i++)
                {
                    var from = (i + 1, route[i]);
                    var to = i == RouteRowCount - 1 ? Boss : (i + 2, route[i + 1]);
                    if (!next.TryGetValue(from, out var exits) || !exits.Contains(to))
                        return $"생성 경로 연결 누락: {from} → {to}";
                    usedNodes.Add(from);
                    usedEdges.Add((i + 1, route[i], to.Item2));
                }
            }
            // 모든 노드·연결이 시작→보스 완주 경로에 속하는지 확인합니다.
            if (usedNodes.Count != next.Count) return "완주 경로에 속하지 않는 노드";
            int edgeCount = 0;
            foreach (var exits in next.Values) edgeCount += exits.Count;
            if (edgeCount != usedEdges.Count) return "생성 경로에 없는 연결";
            return null;
        }
    }
}
