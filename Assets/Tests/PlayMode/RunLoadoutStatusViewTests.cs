using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using ThrowingWorld.Core;
using ThrowingWorld.Unity;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// 상태창 = 기존 무기 장착 UI의 정보 조회 모드(기획서 7.2.5, D1 1안).
// 실제 메인 칸 수만큼 표시하고, 슬롯을 고르면 현재 정보만 보여 주며, 장착 버튼·변경 전후 비교가 없고 데이터를 바꾸지 않습니다.
public class RunLoadoutStatusViewTests
{
    private GameObject canvasObject;
    private RewardCatalog catalog;

    [SetUp]
    public void SetUp()
    {
        canvasObject = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas));
        catalog = AssetDatabase.LoadAssetAtPath<RewardCatalog>("Assets/Resources/RewardCatalog.asset");
        Assert.That(catalog, Is.Not.Null);
    }

    [TearDown]
    public void TearDown() => Object.Destroy(canvasObject);

    private static RunSkillData Loadout()
    {
        var loadout = new RunSkillData { mainSlots = 4, subSlots = RunSkillData.DefaultSubSlots };
        loadout.Equip(0, "SK_RADISH");
        loadout.Equip(RunSkillData.SubIndex(0, 0), "SK_CARROT");
        return loadout;
    }

    private Transform Find(string name) =>
        canvasObject.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);

    private string[] Texts() => canvasObject.GetComponentsInChildren<Text>(true).Select(t => t.text).ToArray();

    [Test]
    public void StatusShowsEveryMainSlotWithoutEquipControls()
    {
        var view = RunLoadoutStatusView.Create(canvasObject.transform);
        view.Open(catalog, Loadout(), () => { });

        Assert.That(Texts(), Has.Member(RunLoadoutStatusView.TempTitle), "Inspect title instead of '장착 위치 선택'.");
        Assert.That(Texts().Any(t => t.Contains("장착 위치 선택")), Is.False);
        for (int i = 1; i <= 4; i++) Assert.That(Find($"메인 {i}"), Is.Not.Null, $"메인 {i}");
        Assert.That(Find("메인 5"), Is.Null, "Only the run's actual main slots are shown.");
        Assert.That(Find("장착하기"), Is.Null, "No equip button in inspect mode.");
        Assert.That(Texts().Any(t => t.Contains("장착할 칸을 선택하세요")), Is.False);
    }

    // 장착 화면은 다시 그릴 때 이전 칸을 Destroy하므로, 누를 때마다 한 프레임 기다립니다.
    [UnityTest]
    public IEnumerator SelectingASlotShowsItsCurrentInfoOnlyAndChangesNothing()
    {
        var loadout = Loadout();
        var before = loadout.weapons.ToArray();
        var view = RunLoadoutStatusView.Create(canvasObject.transform);
        view.Open(catalog, loadout, () => { });
        string radish = catalog.startingLoadout.Catalog.TryGetSkill("SK_RADISH", out var skill) ? skill.DisplayName : "SK_RADISH";

        Find("메인 1").GetComponent<Button>().onClick.Invoke();
        yield return null;
        Assert.That(Texts(), Has.Member($"메인 1 : {radish}"));
        Assert.That(Texts().Any(t => t.Contains("→")), Is.False, "No before/after comparison.");
        Assert.That(Texts(), Has.Member("공격력"), "The existing stat rows are reused.");

        Find("메인 2").GetComponent<Button>().onClick.Invoke();
        yield return null;
        Assert.That(Texts(), Has.Member("메인 2 : 빈 슬롯"), "An empty slot shows as not equipped.");

        Find("Sub").GetComponent<Button>().onClick.Invoke();
        yield return null;
        Find("메인 1의 서브 1").GetComponent<Button>().onClick.Invoke();
        yield return null;
        Assert.That(Texts().Any(t => t.StartsWith("메인 1의 서브 1 : ")), Is.True, "Sub slots can be inspected too.");

        CollectionAssert.AreEqual(before, loadout.weapons, "Inspecting never changes the loadout.");
        Assert.That(Find("장착하기"), Is.Null);
    }

    // 상태창은 장착 실수를 막을 필요가 없으므로 X는 단계별로 되돌리지 않고 바로 지도로 나갑니다.
    [UnityTest]
    public IEnumerator CloseLeavesTheStatusAtOnce()
    {
        int closed = 0;
        var view = RunLoadoutStatusView.Create(canvasObject.transform);
        view.Open(catalog, Loadout(), () => closed++);
        Find("Sub").GetComponent<Button>().onClick.Invoke();
        yield return null;
        Find("메인 1의 서브 1").GetComponent<Button>().onClick.Invoke();
        yield return null;
        Find("닫기").GetComponent<Button>().onClick.Invoke();
        Assert.That(closed, Is.EqualTo(1), "One X closes the status even with a sub slot selected.");
    }

    // 장착하기 버튼이 없는 자리를 비워 두지 않고, 정보 패널이 슬롯 영역 너비만큼 가운데에 꽉 찹니다.
    [Test]
    public void InfoPanelSpansTheWindowWithoutTheEquipButtonGap()
    {
        var view = RunLoadoutStatusView.Create(canvasObject.transform);
        view.Open(catalog, Loadout(), () => { });
        var info = (RectTransform)Find("Info");
        Assert.That(info.anchoredPosition.x, Is.EqualTo(0f), "Centered in the window.");
        Assert.That(info.sizeDelta.x, Is.EqualTo(1461f).Within(0.5f), "From the old info panel's left edge to the old equip button's right edge.");
    }
}
