using NUnit.Framework;
using ThrowingWorld.Core;
using UnityEditor;
using UnityEngine;

// BGM 곡 ID마다 실제 파일이 있고, Android 메모리를 위해 스트리밍으로 임포트되는지 확인합니다(BGM 설계 문서 R2, R3).
public sealed class BgmAssetTests
{
    private const string Folder = "Assets/Resources/Audio/BGM/";

    [Test]
    public void EveryTrackIdHasAClipUnderResources()
    {
        foreach (var id in BgmTracks.All)
            Assert.That(Resources.Load<AudioClip>("Audio/BGM/" + id), Is.Not.Null, id);
    }

    [Test]
    public void EveryTrackStreamsAsVorbisWithoutPreload()
    {
        foreach (var id in BgmTracks.All)
        {
            var importer = (AudioImporter)AssetImporter.GetAtPath(Folder + id + ".mp3");
            Assert.That(importer, Is.Not.Null, id);
            var settings = importer.defaultSampleSettings;
            Assert.That(settings.loadType, Is.EqualTo(AudioClipLoadType.Streaming), id);
            Assert.That(settings.compressionFormat, Is.EqualTo(AudioCompressionFormat.Vorbis), id);
            Assert.That(settings.preloadAudioData, Is.False, id);
        }
    }
}
