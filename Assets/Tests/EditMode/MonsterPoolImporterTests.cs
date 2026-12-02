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
            Assert.That(actual.Items.All(item => item.MonsterLevel == 1), Is.True);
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
        Assert.That(imported.Where(pool => pool.AreaId is not ("PLANE" or "VALLEY")).All(pool => pool.Items.Count == 0), Is.True);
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
