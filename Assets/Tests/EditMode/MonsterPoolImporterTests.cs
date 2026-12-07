using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ThrowingWorld.Core;
using ThrowingWorld.Editor;
using ThrowingWorld.Unity;
using UnityEditor;

public sealed class MonsterPoolImporterTests
{
    internal const string Header =
        "pool_master,,,,pool_items,,\n" +
        "pool_id,battle_type,area_id,,pool_id,mon_id,mon_level\n" +
        "string,string,string,,string,string,int\n";

    private static CombatantCatalog Combatants => AssetDatabase.LoadAssetAtPath<CombatantCatalog>(CombatantDataImporter.AssetPath);

    [Test]
    public void ShippedCatalogMatchesTheTwoCsvTables()
    {
        var current = MonsterPoolCatalog.Load();
        Assert.That(current, Is.Not.Null);
        var imported = MonsterPoolImporter.Read(File.ReadAllText(MonsterPoolImporter.CsvPath), Combatants.ValidateEncounterMonster);
        Assert.That(imported.Count, Is.EqualTo(9));
        foreach (var pool in imported)
        {
            var actual = current.Find(pool.AreaId, pool.BattleType);
            Assert.That(actual.Id, Is.EqualTo(pool.Id));
            Assert.That(actual.Items, Is.EqualTo(pool.Items));
            var expectedLevel = pool.AreaId == "VOLCANO" && pool.BattleType == MonsterBattleType.NORMAL ? 2 : 1;
            Assert.That(actual.Items.All(item => item.MonsterLevel == expectedLevel), Is.True);
        }

        Assert.That(current.Find("PLANE", MonsterBattleType.NORMAL).Items.Select(item => item.MonsterId),
            Is.EquivalentTo(new[] { "mon_gob_default", "mon_kobold_default", "mon_bandit_default",
                "mon_gob_archer", "mon_kobold_archer", "mon_bandit_archer" }));
        Assert.That(current.Find("PLANE", MonsterBattleType.ELITE).Items.Single().MonsterId, Is.EqualTo("mon_troll_default"));
        Assert.That(current.Find("PLANE", MonsterBattleType.BOSS).Items.Select(item => item.MonsterId),
            Is.EquivalentTo(new[] { "mon_kinggob_default", "mon_devilsl_default" }));
        Assert.That(current.Find("VALLEY", MonsterBattleType.NORMAL).Items.Select(item => item.MonsterId),
            Is.EquivalentTo(new[] { "mon_lizardman_default", "mon_sandworm_default", "mon_devilsc_default",
                "mon_vkobold_default", "mon_lizardman_solder", "mon_vkobold_archer" }));
        Assert.That(current.Find("VALLEY", MonsterBattleType.ELITE).Items.Single().MonsterId, Is.EqualTo("mon_sandworm_mutant"));
        Assert.That(current.Find("VALLEY", MonsterBattleType.BOSS).Items.Single().MonsterId, Is.EqualTo("mon_golem_valley"));
        Assert.That(current.Find("VOLCANO", MonsterBattleType.NORMAL).Items.Select(item => item.MonsterId),
            Is.EquivalentTo(new[] { "mon_troll_lv2", "mon_devilsc_lv2", "mon_devilsl_lv2",
                "mon_lizardman_solder_lv2", "mon_sandworm_mutant_lv2" }));
        Assert.That(current.Find("VOLCANO", MonsterBattleType.BOSS).Items.Single().MonsterId, Is.EqualTo("mon_golem_lava"));
        Assert.That(imported.Single(pool => pool.AreaId == "VOLCANO" && pool.BattleType == MonsterBattleType.ELITE).Items.Count,
            Is.Zero);
    }

    // 3계층 일반 몬스터: 밸런스 확정안 v3의 3F 체력(하 227/중 280/상 347/최상 420)과 원본 스태미나를 Lv.2로 등록하고,
    // 원본 패턴의 슬롯 구성·확률은 그대로 두며 스킬만 같은 라인·같은 역할군의 3계층 스킬로 바꾼다.
    [TestCase("mon_troll_lv2", "pat_troll_lv2", 227, 60, 12, "SK_BOOMSTICK,SK_SMITHTONGS,SK_REBAR")]
    [TestCase("mon_devilsc_lv2", "pat_devilsc_lv2", 227, 60, 12, "SK_BOOMSTICK,SK_SMITHTONGS,SK_REBAR")]
    [TestCase("mon_devilsl_lv2", "pat_devilsl_lv2", 280, 80, 16, "SK_BOOMSTICK,SK_SHURIKEN,SK_SMITHTONGS,SK_GREATSWORD")]
    [TestCase("mon_lizardman_solder_lv2", "pat_lizardman_solder_lv2", 347, 40, 8, "SK_BOOMSTICK,SK_SMITHTONGS,SK_REBAR")]
    [TestCase("mon_sandworm_mutant_lv2", "pat_sandworm_mutant_lv2", 420, 60, 12,
        "SK_BOOMSTICK,SK_SMITHTONGS,SK_REBAR,SK_GREATSWORD,SK_GREATHAMMER")]
    // 3계층 보스 용암 골렘: 협곡 골렘(530 → 3F 보스 784)의 스태미나와 패턴을 그대로 쓰고 스킬만 3계층 스킬이다.
    [TestCase("mon_golem_lava", "pat_golem_lava", 784, 80, 16,
        "SK_BOOMSTICK,SK_SMITHTONGS,SK_REBAR,SK_SHURIKEN,SK_GREATSWORD,SK_GREATHAMMER")]
    public void TierThreeNormalMonstersUseLevelTwoStatsAndTierThreeSkills(
        string monsterId, string patternId, float hp, float stamina, float regen, string skills)
    {
        var data = Combatants.LoadMonster(monsterId, monsterId.EndsWith("_lv2") ? 2 : 1);
        Assert.That((data.PatternId, data.MaxHp, data.MaxStamina, data.StaminaRegenPerSec),
            Is.EqualTo((patternId, hp, stamina, regen)));
        var pattern = Combatants.MonsterPatterns.Find(data);
        Assert.That(pattern.Slots.Select(slot => slot.SkillId), Is.EqualTo(skills.Split(',')));
        Assert.That(Combatants.MonsterPatterns.ResolveSkills(pattern), Has.Count.EqualTo(pattern.Slots.Count));
    }

    [Test]
    public void JoinsByPoolIdAcrossRowsAndPermitsTheSameMonsterInDifferentPools()
    {
        const string rows = "boss,BOSS,PLANE,,normal,mon_gob_default,1\n" +
            "normal,NORMAL,PLANE,,boss,mon_gob_default,1\n" +
            ",,,,normal,mon_kobold_default,1\n";
        var pools = MonsterPoolImporter.Read(Header + rows, Combatants.ValidateEncounterMonster);
        Assert.That(pools.Single(pool => pool.Id == "normal").Items.Select(item => item.MonsterId),
            Is.EqualTo(new[] { "mon_gob_default", "mon_kobold_default" }));
        Assert.That(pools.Single(pool => pool.Id == "boss").Items.Single().MonsterId, Is.EqualTo("mon_gob_default"));
    }

    [TestCase("a,NORMAL,PLANE,,a,mon_missing,1", "invalid monster")]
    [TestCase("a,NORMAL,PLANE,,a,mon_gob_default,2", "level 2")]
    [TestCase("a,NORMAL,PLANE,,a,mon_gob_default,0", "positive integer")]
    [TestCase("a,NORMAL,PLANE,,a,mon_gob_default,1\n,,,,a,mon_gob_default,2", "duplicate monster")]
    [TestCase("a,NORMAL,PLANE\na,BOSS,PLANE", "duplicate pool_id")]
    [TestCase("a,NORMAL,PLANE\nb,NORMAL,PLANE", "duplicate pool for")]
    [TestCase("a,MINIBOSS,PLANE", "invalid battle_type")]
    [TestCase("a,0,PLANE", "invalid battle_type")]
    [TestCase("a,BOSS,VALU", "unknown area_id")]
    [TestCase("a,BOSS,PLANE,,b,mon_gob_default,1", "unknown pool_id")]
    [TestCase("a,BOSS,PLANE,,a,,1", "missing mon_id")]
    [TestCase("a,BOSS,", "missing area_id")]
    public void RejectsInvalidRows(string rows, string expected)
    {
        var error = Assert.Throws<FormatException>(() => MonsterPoolImporter.Read(Header + rows, Combatants.ValidateEncounterMonster));
        Assert.That(error.Message, Does.Contain(expected));
    }

    [Test]
    public void ChecksRequiredColumnsAndDefaultResources()
    {
        var error = Assert.Throws<FormatException>(() => MonsterPoolImporter.Read(
            Header.Replace("mon_level", "level") + "a,NORMAL,PLANE", Combatants.ValidateEncounterMonster));
        Assert.That(error.Message, Does.Contain("mon_level"));

        error = Assert.Throws<FormatException>(() => MonsterPoolImporter.Read(Header + "a,NORMAL,PLANE",
            (_, _) => throw new InvalidOperationException("Missing battle prefab.")));
        Assert.That(error.Message, Does.Contain("default monster").And.Contain("Missing battle prefab"));
    }

    [Test]
    public void FailedReimportPreservesTheExistingAssetAndSuccessfulReimportKeepsItsGuid()
    {
        string asset = $"Assets/MonsterPoolImportTest_{Guid.NewGuid():N}.asset";
        string csv = Path.GetTempFileName();
        try
        {
            File.WriteAllText(csv, Header + "a,NORMAL,PLANE,,a,mon_gob_default,1");
            MonsterPoolImporter.ImportFile(csv, asset, Combatants.ValidateEncounterMonster);
            string guid = AssetDatabase.AssetPathToGUID(asset);
            var original = AssetDatabase.LoadAssetAtPath<MonsterPoolCatalog>(asset);

            File.WriteAllText(csv, Header + "a,NORMAL,PLANE,,a,mon_missing,1");
            Assert.Throws<FormatException>(() => MonsterPoolImporter.ImportFile(csv, asset, Combatants.ValidateEncounterMonster));
            Assert.That(original.Find("PLANE", MonsterBattleType.NORMAL).Items.Single().MonsterId, Is.EqualTo("mon_gob_default"));
            Assert.That(AssetDatabase.AssetPathToGUID(asset), Is.EqualTo(guid));

            File.WriteAllText(csv, Header + "a,NORMAL,PLANE,,a,mon_kobold_default,1");
            MonsterPoolImporter.ImportFile(csv, asset, Combatants.ValidateEncounterMonster);
            Assert.That(AssetDatabase.LoadAssetAtPath<MonsterPoolCatalog>(asset), Is.SameAs(original));
            Assert.That(AssetDatabase.AssetPathToGUID(asset), Is.EqualTo(guid));
            Assert.That(original.Find("PLANE", MonsterBattleType.NORMAL).Items.Single().MonsterId, Is.EqualTo("mon_kobold_default"));
        }
        finally
        {
            AssetDatabase.DeleteAsset(asset);
            File.Delete(csv);
        }
    }
}
