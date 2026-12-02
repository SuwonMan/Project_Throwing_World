using System;
using NUnit.Framework;
using ThrowingWorld.Unity;
using UnityEngine;
using Object = UnityEngine.Object;

// 지도 팝업의 Play 중 동작: Destroy가 프레임 끝에 일어나도 같은 프레임에 다시 열면 이전 내용이 남지 않아야 하고,
// 열린 팝업은 Safe Area가 바뀌면 배율을 다시 맞춥니다(크기 변경 알림은 Play 중에만 옵니다).
public class StageMapPopupHostPlayTests
{
    private GameObject canvasObject;
    private StageMapPopupHost host;

    [SetUp]
    public void SetUp()
    {
        canvasObject = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas));
        var fixedUi = new GameObject("StageMapFixedUI", typeof(RectTransform)).GetComponent<RectTransform>();
        fixedUi.SetParent(canvasObject.transform, false);
        host = StageMapPopupHost.Create(fixedUi);
    }

    [TearDown]
    public void TearDown() => Object.Destroy(canvasObject);

    private static void Add(RectTransform slot, string name) =>
        new GameObject(name, typeof(RectTransform)).transform.SetParent(slot, false);

    [Test]
    public void FailedBuildLeavesNothingForASameFrameRetry()
    {
        Assert.Throws<InvalidOperationException>(() => host.Open(slot =>
        {
            Add(slot, "Partial");
            throw new InvalidOperationException("build failed");
        }));
        Assert.That(host.Open(slot => Add(slot, "Second")), Is.True);
        Assert.That(host.Slot.childCount, Is.EqualTo(1));
        Assert.That(host.Slot.GetChild(0).name, Is.EqualTo("Second"));
    }

    [Test]
    public void CloseLeavesNothingForASameFrameReopen()
    {
        host.Open(slot => Add(slot, "First"));
        host.Close();
        host.Open(slot => Add(slot, "Second"));
        Assert.That(host.Slot.childCount, Is.EqualTo(1));
        Assert.That(host.Slot.GetChild(0).name, Is.EqualTo("Second"));
    }

    // 열린 뒤 Safe Area가 줄면 X까지 포함한 창(1080×690)이 다시 들어가도록 배율을 다시 계산합니다.
    [Test]
    public void SettingsRescalesWhenTheSafeAreaChangesWhileOpen()
    {
        canvasObject.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        ((RectTransform)canvasObject.transform).sizeDelta = new Vector2(1920f, 1080f);
        var fixedUi = (RectTransform)host.transform.parent;
        fixedUi.anchorMin = Vector2.zero;
        fixedUi.anchorMax = Vector2.one;
        fixedUi.offsetMin = fixedUi.offsetMax = Vector2.zero;
        MapSettingsView view = null;
        host.Open(slot => view = MapSettingsView.Show(slot, host.Close));
        var fitter = host.GetComponentInChildren<SafeAreaFitter>();
        fitter.Apply(new Rect(0f, 0f, 1920f, 1080f), new Vector2(1920f, 1080f));
        Assert.That(view.transform.localScale.x, Is.EqualTo(1f).Within(1e-4f));

        fitter.Apply(new Rect(480f, 135f, 960f, 810f), new Vector2(1920f, 1080f));
        Assert.That(view.transform.localScale.x, Is.EqualTo(960f / 1080f).Within(1e-3f), "Shrinks with the Safe Area.");

        fitter.Apply(new Rect(0f, 0f, 1920f, 1080f), new Vector2(1920f, 1080f));
        Assert.That(view.transform.localScale.x, Is.EqualTo(1f).Within(1e-4f), "Grows back when there is room again.");
    }
}
