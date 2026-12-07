using System;
using System.IO;
using NUnit.Framework;
using ThrowingWorld.Editor;
using ThrowingWorld.Unity;

public sealed class BuildSaveResetTests
{
    private string root;
    private string saves;
    private string previousOverride;

    [SetUp]
    public void IsolateSaves()
    {
        root = Path.Combine(Path.GetTempPath(), "BuildSaveReset_" + Guid.NewGuid().ToString("N"));
        saves = Path.Combine(root, "RunProgress");
        previousOverride = RunSaveStore.TestDirectoryOverride;
        RunSaveStore.TestDirectoryOverride = saves;
    }

    [TearDown]
    public void CleanUp()
    {
        RunSaveStore.TestDirectoryOverride = previousOverride;
        if (Directory.Exists(root)) Directory.Delete(root, true);
    }

    [Test]
    public void DeletesRunSavesAndTutorialRecordOnly()
    {
        Directory.CreateDirectory(Path.Combine(saves, "Corrupt"));
        File.WriteAllText(Path.Combine(saves, "LayerUnlock.json"), "{}");
        File.WriteAllText(Path.Combine(saves, "Corrupt", "old.json"), "{}");
        TutorialRecord.MarkCompleted();
        var other = Path.Combine(root, "other.txt");
        File.WriteAllText(other, "keep");

        Assert.That(BuildSaveReset.Existing(), Is.EqualTo(new[] { saves, TutorialRecord.FilePath }));
        BuildSaveReset.Delete();

        Assert.That(Directory.Exists(saves), Is.False);
        Assert.That(TutorialRecord.Completed, Is.False);
        Assert.That(File.Exists(other), Is.True);
        Assert.That(BuildSaveReset.Existing(), Is.Empty);
    }

    [Test]
    public void DoesNothingWithoutSaves()
    {
        Assert.That(BuildSaveReset.Existing(), Is.Empty);
        Assert.DoesNotThrow(BuildSaveReset.Delete);
    }
}
