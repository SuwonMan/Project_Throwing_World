using System;
using System.Collections.Generic;
using NUnit.Framework;
using ThrowingWorld.StageMap;

public class StageRunProgressTests
{
    private StageRegionDefinition[] Catalog() => new[] {
        new StageRegionDefinition { themeId = "LAND", themeName = "육지", order = 1, regionId = "LAND_01", regionName = "평원" },
        new StageRegionDefinition { themeId = "LAND", themeName = "육지", order = 2, regionId = "LAND_02", regionName = "협곡" },
        new StageRegionDefinition { themeId = "LAND", themeName = "육지", order = 3, regionId = "LAND_03", regionName = "화산" }
    };
    private StageSaveData Fresh()
    {
        var data = new StageSaveData { stageId = "map1" };
        StageRunProgress.Start(data, Catalog()); return data;
    }
    private void FinishBoss(StageSaveData data)
    {
        data.completed.Add(new StageSavedCoordinate(9, 0)); StageRunProgress.UpdateCompletion(data);
    }

    [Test]
    public void PrototypeStartsOnLandWithFrozenRegionOrder()
    {
        var catalog = Catalog(); var data = new StageSaveData { stageId = "map" };
        StageRunProgress.Start(data, catalog);
        catalog[1].regionName = "changed";
        Assert.That(data.themeId, Is.EqualTo("LAND")); Assert.That(data.layer, Is.EqualTo(1));
        CollectionAssert.AreEqual(new[] { "평원", "협곡", "화산" }, data.regionNames);
        Assert.Throws<InvalidOperationException>(() => StageRunProgress.Start(data, Catalog()));
    }

    [Test]
    public void BossAndResultAcknowledgementAndConfirmationAreRequired()
    {
        var data = Fresh(); Assert.That(StageRunProgress.CanAdvance(data), Is.False);
        Assert.Throws<InvalidOperationException>(() => StageRunProgress.ConfirmNext(data));
        FinishBoss(data); data.resultPending = true;
        Assert.That(StageRunProgress.CanAdvance(data), Is.False);
        data.resultPending = false;
        Assert.Throws<InvalidOperationException>(() => StageRunProgress.Advance(data, "map2", data.routes, data.content));
        StageRunProgress.ConfirmNext(data);
        Assert.Throws<InvalidOperationException>(() => StageRunProgress.ConfirmNext(data));
    }

    [Test]
    public void ThreeLayersPreserveRunAndHpAndEndWithoutFourthLayer()
    {
        var data = Fresh(); data.hasBattleVitals = true; data.playerHp = 17; data.playerMaxHp = 50;
        for (int layer = 1; layer <= 3; layer++)
        {
            Assert.That(data.layer, Is.EqualTo(layer)); FinishBoss(data);
            if (layer < 3)
            {
                Assert.That(data.runOutcome, Is.Null); StageRunProgress.ConfirmNext(data);
                StageRunProgress.Advance(data, "map" + (layer + 1), new List<StageSavedRoute>(), new List<StageSavedContent>());
                Assert.That(data.completed.Count, Is.Zero); Assert.That(data.runId, Is.EqualTo("map1"));
                Assert.That(data.playerHp, Is.EqualTo(17)); Assert.That(data.nextLayerConfirmed, Is.False);
            }
        }
        Assert.That(data.runOutcome, Is.EqualTo("success")); Assert.That(data.completedLayers, Is.EqualTo(3));
        Assert.That(StageRunProgress.CanAdvance(data), Is.False);
        Assert.Throws<InvalidOperationException>(() => StageRunProgress.ConfirmNext(data));
    }

    [Test]
    public void DefeatAbandonAndLegacySaveNeverAdvance()
    {
        var data = Fresh(); data.outcome = "defeat"; StageRunProgress.UpdateCompletion(data);
        Assert.That(data.runOutcome, Is.EqualTo("defeat")); Assert.That(StageRunProgress.CanAdvance(data), Is.False);
        data.abandoned = true; StageRunProgress.UpdateCompletion(data);
        Assert.That(data.runOutcome, Is.EqualTo("abandoned"));
        var legacy = new StageSaveData(); FinishBoss(legacy);
        Assert.That(StageRunProgress.HasRun(legacy), Is.False); Assert.That(StageRunProgress.CanAdvance(legacy), Is.False);
    }

    [Test]
    public void InvalidCatalogAndProgressAreRejected()
    {
        var rows = Catalog(); rows[1].order = 1;
        Assert.Throws<ArgumentException>(() => StageRunProgress.ValidateCatalog(rows));
        var data = Fresh(); data.layer = 4;
        Assert.Throws<ArgumentException>(() => StageRunProgress.Validate(data));
        data = Fresh(); data.nextLayerConfirmed = true;
        Assert.Throws<ArgumentException>(() => StageRunProgress.Validate(data));
    }

    [Test]
    public void PrototypeEventsUseOnlyThreeEqualTicketsAndAllowDuplicates()
    {
        var data = Fresh();
        for (int col = 1; col <= 5; col++) data.content.Add(new StageSavedContent { row = 2, col = col, type = StageContent.Event });
        int ticket = 0;
        StagePrototypeEvents.Assign(data, (min, max) => { Assert.That(min, Is.Zero); Assert.That(max, Is.EqualTo(3)); return ticket++ % 3; });
        CollectionAssert.AreEqual(new[] { "Main-001", "Main-002", "Main-003", "Main-001", "Main-002" }, data.events.ConvertAll(e => e.eventId));
        StagePrototypeEvents.Validate(data);
        Assert.Throws<InvalidOperationException>(() => StagePrototypeEvents.Assign(data, (min, max) => 2));
        data.events[0].eventId = "Land-01";
        Assert.Throws<ArgumentException>(() => StagePrototypeEvents.Validate(data));
    }
}
