using NUnit.Framework;
using ThrowingWorld.Unity;

// 지도 골드 표기(기획서 7.2.4): 실제 소지 골드를 천 단위 쉼표로, K·M 축약 없이 표시합니다.
public class MapGoldFormatTests
{
    [TestCase(0, "0")]
    [TestCase(999, "999")]
    [TestCase(1000, "1,000")]
    [TestCase(999999, "999,999")]
    [TestCase(1234567, "1,234,567")]
    public void GoldUsesThousandsSeparatorsWithoutAbbreviation(int gold, string expected)
    {
        Assert.That(MapGoldView.FormatGold(gold), Is.EqualTo(expected));
    }
}
