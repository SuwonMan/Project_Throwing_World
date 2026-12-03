#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using ThrowingWorld.Unity;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ThrowingWorld.Tests
{
    // 전투 효과음이 SFX 볼륨 설정(AudioVolume.Sfx)을 따르는지 확인합니다(전투 일시정지 설계 문서).
    // 사용자 에디터의 저장값을 지키기 위해 원래 값을 기억했다가 되돌립니다.
    public sealed class BattleSfxVolumeTests
    {
        private BattleSessionInitializer session;
        private int savedSfx;

        [UnitySetUp]
        public IEnumerator OpenBattle()
        {
            savedSfx = AudioVolume.SfxPercent;
            yield return SceneManager.LoadSceneAsync("Battle");
            yield return null;
            session = Object.FindFirstObjectByType<BattleSessionInitializer>();
        }

        [UnityTearDown]
        public IEnumerator CleanUp()
        {
            AudioVolume.SetSfx(savedSfx);
            if (session != null) session.Events.EndBattle();
            yield return null;
        }

        [UnityTest]
        public IEnumerator EffectSourceFollowsSfxVolume()
        {
            // 효과음 재생기는 처음 쓰일 때 만들어지므로 스킬을 한 번 써서 생기게 합니다.
            session.TryUseCharacterSkill(1);
            BattleEffectPlayer effects = null;
            float deadline = Time.realtimeSinceStartup + 5f;
            while (effects == null && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                effects = Object.FindFirstObjectByType<BattleEffectPlayer>();
            }
            Assert.That(effects, Is.Not.Null);
            var source = effects.GetComponent<AudioSource>();
            Assert.That(source.volume, Is.EqualTo(AudioVolume.Sfx).Within(0.001f));

            AudioVolume.SetSfx(AudioVolume.SfxPercent == 40 ? 41 : 40);
            AudioVolume.SetSfx(40);
            Assert.That(source.volume, Is.EqualTo(0.4f).Within(0.001f));
            yield return null;
        }

        [UnityTest]
        public IEnumerator FlightSoundStartsAtSfxVolume()
        {
            AudioVolume.SetSfx(30);
            session.TryUseCharacterSkill(1);

            AudioSource flight = null;
            float deadline = Time.realtimeSinceStartup + 5f;
            while (flight == null && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                flight = Object.FindObjectsByType<BattleProjectile>(FindObjectsSortMode.None)
                    .Select(p => p.GetComponent<AudioSource>())
                    .FirstOrDefault(s => s != null);
            }
            Assume.That(flight, Is.Not.Null, "No projectile with a flight sound clip was launched.");
            Assert.That(flight.volume, Is.EqualTo(0.3f).Within(0.001f));
        }
    }
}
#endif
