using UnityEditor;
using UnityEngine;

namespace ThrowingWorld.Editor
{
    // 효과음 앞부분의 무음 길이를 Console에 출력합니다(2026-12-07, 피격음이 늦게 들리는 원인 확인용).
    // 소리가 "맞은 순간보다 늦게" 들리면 파일 앞의 무음이 원인인지 이 값으로 판단합니다. 에셋은 바꾸지 않습니다.
    public static class SfxLeadSilenceReport
    {
        private const string Folder = "Audio/SFX";
        // 이 크기(약 -34dB)를 처음 넘는 지점을 소리의 시작으로 봅니다.
        private const float Threshold = 0.02f;

        [MenuItem("Tools/Throwing World/Report SFX Lead Silence")]
        private static void Report()
        {
            var clips = Resources.LoadAll<AudioClip>(Folder);
            System.Array.Sort(clips, (a, b) => string.CompareOrdinal(a.name, b.name));
            foreach (var clip in clips)
            {
                if (clip.loadState != AudioDataLoadState.Loaded) clip.LoadAudioData();
                var data = new float[clip.samples * clip.channels];
                if (clip.samples == 0 || !clip.GetData(data, 0))
                {
                    Debug.LogWarning($"{clip.name}: 샘플을 읽지 못했습니다(Load Type이 Streaming이면 측정할 수 없습니다).");
                    continue;
                }
                int first = -1;
                for (int i = 0; i < data.Length; i++)
                    if (Mathf.Abs(data[i]) > Threshold) { first = i / clip.channels; break; }
                string lead = first < 0 ? "전부 무음" : $"{first * 1000f / clip.frequency:0} ms";
                Debug.Log($"{clip.name}: 앞 무음 {lead} · 길이 {clip.length * 1000f:0} ms");
            }
        }
    }
}
