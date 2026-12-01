using System;
using System.Reflection;
using NUnit.Framework;

// 수평 지도 배치 수치(기획서 7.2.1·7.2.8, 부록 A 4·15·19장)를 검증합니다.
// StageMapLayout은 Assembly-CSharp에 있어 다른 지도 테스트처럼 리플렉션으로 호출합니다.
public class StageMapLayoutTests
{
    private static readonly Type Layout = Type.GetType("StageMapLayout, Assembly-CSharp", true);

    private static float Call(string name, params object[] args) =>
        Convert.ToSingle(Layout.GetMethod(name, BindingFlags.Public | BindingFlags.Static).Invoke(null, args));

    [Test]
    public void RowsMapToScreenXFromTheLeftAndBossSitsAt2460()
    {
        float[] expected = { 220, 500, 780, 1060, 1340, 1620, 1900, 2180, 2460 };
        for (int row = 1; row <= 9; row++)
            Assert.That(Call("NodeX", row), Is.EqualTo(expected[row - 1]), $"row {row}");
    }

    [Test]
    public void ColumnsMapToContentYFromTheTop()
    {
        float[] expected = { 150, 315, 480, 645, 810 };
        for (int column = 1; column <= 5; column++)
            Assert.That(Call("NodeY", column), Is.EqualTo(expected[column - 1]), $"column {column}");
    }

    [Test]
    public void ContentWidthIsBossPlusTrailingMarginPlusRightSafeArea()
    {
        Assert.That(Call("ContentWidth", 0f), Is.EqualTo(2920f));
        Assert.That(Call("ContentWidth", 48f), Is.EqualTo(2968f));
        Assert.That(Call("ContentWidth", -10f), Is.EqualTo(2920f), "A negative inset never shrinks the map.");
    }

    [Test]
    public void MaxScrollDependsOnTheActualViewportWidth()
    {
        // 15.3: 16:9, 18:9, 19.5:9, 20:9, 16:10, 4:3 (Match = 1, height 1080).
        float[] widths = { 1920, 2160, 2340, 2400, 1728, 1440 };
        float[] expected = { 1000, 760, 580, 520, 1192, 1480 };
        for (int i = 0; i < widths.Length; i++)
            Assert.That(Call("MaxScroll", 2920f, widths[i]), Is.EqualTo(expected[i]), $"viewport {widths[i]}");
        Assert.That(Call("MaxScroll", 2920f, 3000f), Is.EqualTo(0f), "A viewport wider than the map cannot scroll.");
    }

    [Test]
    public void ReturnScrollPutsTheCompletedNodeAtTheLeftThird()
    {
        // 19.4: 1920 viewport, max scroll 1000.
        float[] expected = { 0, 0, 140, 420, 700, 980, 1000, 1000 };
        for (int row = 1; row <= 8; row++)
            Assert.That(Call("ReturnScroll", (int?)row, 1920f, 1000f), Is.EqualTo(expected[row - 1]), $"row {row}");
    }

    [Test]
    public void ReturnScrollStartsAtTheLeftWithoutACompletedNode()
    {
        Assert.That(Call("ReturnScroll", null, 1920f, 1000f), Is.EqualTo(0f));
    }
}
