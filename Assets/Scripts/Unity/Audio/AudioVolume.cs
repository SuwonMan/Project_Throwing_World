using System;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    // BGM·SFX 볼륨의 유일한 출처입니다(전투 일시정지 설계 문서). 0~100 정수로 기기에 저장하고,
    // 지도 환경 설정과 전투 일시정지 창이 같은 값을 씁니다. 재생하는 쪽은 Bgm·Sfx 배율(0~1)을 곱합니다.
    public static class AudioVolume
    {
        public const string BgmKey = "volume.bgm";
        public const string SfxKey = "volume.sfx";
        private const int Max = 100;

        private static bool loaded;
        private static int bgmPercent = Max, sfxPercent = Max;

        // 값이 실제로 바뀌었을 때만 알립니다. 구독한 MonoBehaviour는 OnDestroy에서 해제합니다.
        public static event Action Changed;

        public static int BgmPercent { get { Load(); return bgmPercent; } }
        public static int SfxPercent { get { Load(); return sfxPercent; } }
        public static float Bgm => BgmPercent / (float)Max;
        public static float Sfx => SfxPercent / (float)Max;

        public static void SetBgm(int percent) => Set(ref bgmPercent, BgmKey, percent);
        public static void SetSfx(int percent) => Set(ref sfxPercent, SfxKey, percent);

        // 디스크 기록은 비용이 있어 창이 닫히거나 일시정지에 들어갈 때만 부릅니다.
        public static void Save() => PlayerPrefs.Save();

        private static void Set(ref int field, string key, int percent)
        {
            Load();
            int value = Mathf.Clamp(percent, 0, Max);
            if (value == field) return;
            field = value;
            PlayerPrefs.SetInt(key, value);
            Changed?.Invoke();
        }

        private static void Load()
        {
            if (loaded) return;
            loaded = true;
            bgmPercent = Mathf.Clamp(PlayerPrefs.GetInt(BgmKey, Max), 0, Max);
            sfxPercent = Mathf.Clamp(PlayerPrefs.GetInt(SfxKey, Max), 0, Max);
        }
    }
}
