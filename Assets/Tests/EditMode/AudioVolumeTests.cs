using NUnit.Framework;
using ThrowingWorld.Unity;
using UnityEngine;

// BGM·SFX 공통 볼륨(0~100, 기기 저장)을 확인합니다(전투 일시정지 설계 문서).
// 사용자 에디터의 저장값을 지키기 위해 원래 값을 기억했다가 되돌립니다.
public sealed class AudioVolumeTests
{
    private int bgm, sfx;

    [SetUp]
    public void Remember()
    {
        bgm = AudioVolume.BgmPercent;
        sfx = AudioVolume.SfxPercent;
    }

    [TearDown]
    public void Restore()
    {
        AudioVolume.SetBgm(bgm);
        AudioVolume.SetSfx(sfx);
    }

    [Test]
    public void SetClampsToZeroAndHundred()
    {
        AudioVolume.SetBgm(150);
        AudioVolume.SetSfx(-5);
        Assert.AreEqual(100, AudioVolume.BgmPercent);
        Assert.AreEqual(0, AudioVolume.SfxPercent);
    }

    [Test]
    public void ScaleIsPercentOverHundred()
    {
        AudioVolume.SetBgm(70);
        Assert.AreEqual(0.7f, AudioVolume.Bgm, 0.0001f);
    }

    [Test]
    public void ValuesArePersisted()
    {
        AudioVolume.SetSfx(42);
        Assert.AreEqual(42, PlayerPrefs.GetInt(AudioVolume.SfxKey));
    }

    [Test]
    public void ChangedFiresOnlyOnRealChange()
    {
        AudioVolume.SetBgm(bgm == 55 ? 56 : 55);
        int count = 0;
        void Count() => count++;
        AudioVolume.Changed += Count;
        try
        {
            AudioVolume.SetBgm(33);
            AudioVolume.SetBgm(33);
        }
        finally
        {
            AudioVolume.Changed -= Count;
        }
        Assert.AreEqual(1, count);
    }
}
