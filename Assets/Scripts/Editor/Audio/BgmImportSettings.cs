using ThrowingWorld.Core;
using UnityEditor;
using UnityEngine;

namespace ThrowingWorld.Editor
{
    // BGM 12곡을 Android 메모리에 맞게 스트리밍·Vorbis로 임포트합니다(BGM 설계 문서 R2).
    // 다시 실행해도 이미 맞는 파일은 건드리지 않습니다.
    public static class BgmImportSettings
    {
        private const string Folder = "Assets/Resources/Audio/BGM/";
        private const float Quality = 0.7f;

        [MenuItem("Tools/Throwing World/Configure BGM Import")]
        public static void Configure()
        {
            int changed = 0, ok = 0;
            foreach (var id in BgmTracks.All)
            {
                var path = Folder + id + ".mp3";
                if (!(AssetImporter.GetAtPath(path) is AudioImporter importer))
                {
                    Debug.LogError($"BGM file is missing: {path}");
                    continue;
                }

                var settings = importer.defaultSampleSettings;
                bool same = settings.loadType == AudioClipLoadType.Streaming
                            && settings.compressionFormat == AudioCompressionFormat.Vorbis
                            && Mathf.Approximately(settings.quality, Quality)
                            && !settings.preloadAudioData;
                if (same)
                {
                    ok++;
                    continue;
                }

                settings.loadType = AudioClipLoadType.Streaming;
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                settings.quality = Quality;
                settings.preloadAudioData = false;
                importer.defaultSampleSettings = settings;
                importer.SaveAndReimport();
                changed++;
            }

            Debug.Log($"BGM import: {changed} updated, {ok} already configured.");
        }
    }
}
