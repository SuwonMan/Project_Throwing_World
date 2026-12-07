using System;
using ThrowingWorld.StageMap;

/// <summary>
/// 수평 지도의 화면 배치 수치입니다(기획서 7.2.1·7.2.8). 기준 해상도 1920×1080의 Canvas 논리 픽셀이며,
/// 지도 생성 규칙(행·열·노드 ID)에는 영향을 주지 않습니다. 논리적 행은 화면 X, 열은 화면 Y에 대응합니다.
/// </summary>
public static class StageMapLayout
{
    // 상단 HUD를 뺀 지도 영역과 Content 기준 크기입니다.
    public const float HudHeight = 120f;
    public const float ContentHeight = 960f;

    // 노드 중심 좌표: X = 220 + (행 − 1) × 280, Y = 150 + (열 − 1) × 165 (Content 좌상단 기준).
    public const float FirstRowX = 220f;
    public const float RowSpacing = 280f;
    public const float FirstColumnY = 150f;
    public const float ColumnSpacing = 165f;

    // 보스는 열이 없는 공통 노드라 화면에서는 3열 높이(세로 중앙)에 둡니다. 보스 중심 뒤 여백은 460입니다.
    public const int BossDisplayColumn = 3;
    public const float BossNodeSize = 130f;
    public const float BossTrailingMargin = 460f;

    // 3분할 양피지: 좌·우 외곽과 반복되는 중앙 조각의 너비입니다.
    public const float ParchmentEdgeWidth = 180f;
    public const float ParchmentCenterTileWidth = 640f;

    public static float NodeX(int row) => FirstRowX + (row - 1) * RowSpacing;

    public static float NodeY(int column) => FirstColumnY + (column - 1) * ColumnSpacing;

    /// <summary>보스 이후 여백에 오른쪽 Safe Area 여백(Canvas 단위)을 더한 Content 너비입니다(기획서 7.2.7).</summary>
    public static float ContentWidth(float rightSafeInset) =>
        NodeX(StageMapStructure.Boss.row) + BossTrailingMargin + Math.Max(0f, rightSafeInset);

    public static float MaxScroll(float contentWidth, float viewportWidth) => Math.Max(0f, contentWidth - viewportWidth);

    /// <summary>
    /// 지도 진입 시 스크롤 거리입니다. 완료 노드가 없으면 0, 있으면 완료 노드를 화면 왼쪽 1/3에 둡니다(기획서 7.2.8).
    /// </summary>
    public static float ReturnScroll(int? completedRow, float viewportWidth, float maxScroll)
    {
        if (!completedRow.HasValue) return 0f;
        float target = NodeX(completedRow.Value) - viewportWidth / 3f;
        return Math.Min(Math.Max(target, 0f), Math.Max(0f, maxScroll));
    }

    /// <summary>
    /// 노드가 [visibleLeft, visibleRight] 안에 다 보이도록 스크롤을 최소한으로 보정합니다(기획서 7.2.8).
    /// 오른쪽(범례)에 가리면 오른쪽으로, 왼쪽 끝을 벗어나면 왼쪽으로 옮기고 0~maxScroll로 제한합니다.
    /// 좌표는 모두 Content·Viewport 왼쪽 끝 기준입니다.
    /// </summary>
    public static float RevealScroll(float scroll, float nodeLeft, float nodeRight, float visibleLeft, float visibleRight, float maxScroll)
    {
        if (nodeRight - scroll > visibleRight) scroll = nodeRight - visibleRight;
        if (nodeLeft - scroll < visibleLeft) scroll = nodeLeft - visibleLeft;
        return Math.Min(Math.Max(scroll, 0f), Math.Max(0f, maxScroll));
    }
}
