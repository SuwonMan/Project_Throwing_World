using System.Collections;
using NUnit.Framework;
using ThrowingWorld.Core;
using ThrowingWorld.Unity;
using UnityEngine;
using UnityEngine.TestTools;

namespace ThrowingWorld.Tests
{
    // BGM 재생기의 페이드·즉시 정지·볼륨 낮춤·중복 방지를 실제 클립으로 확인합니다(BGM 설계 문서 6.2, 7.1).
    public sealed class BgmPlayerTests
    {
        private const float BaseVolume = 0.6f;
        private BgmPlayer player;

        [SetUp]
        public void SetUp() => player = BgmTestUtility.FreshPlayer();

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = 1f;
            BgmTestUtility.DestroyPlayer();
        }

        [UnityTest]
        public IEnumerator PlaysRequestedTrackAfterFadeIn()
        {
            BgmPlayer.Request(BgmCue.Play("Map_Basement"));
            yield return new WaitForSecondsRealtime(1.0f);

            Assert.That(player.TargetTrackId, Is.EqualTo("Map_Basement"));
            Assert.That(player.PlayingTrackId, Is.EqualTo("Map_Basement"));
            Assert.That(player.IsAudible, Is.True);
            Assert.That(player.Volume, Is.EqualTo(BaseVolume).Within(0.02f));
        }

        [UnityTest]
        public IEnumerator FadeInStartsQuietAndRises()
        {
            BgmPlayer.Request(BgmCue.Play("Map_Basement"));
            yield return new WaitForSecondsRealtime(0.2f);

            Assert.That(player.Volume, Is.GreaterThan(0f).And.LessThan(BaseVolume * 0.6f));
        }

        [UnityTest]
        public IEnumerator SameTrackRequestKeepsPlaybackPosition()
        {
            BgmPlayer.Request(BgmCue.Play("Map_Basement"));
            yield return new WaitForSecondsRealtime(1.5f);

            BgmPlayer.Request(BgmCue.Play("Map_Basement"));
            yield return new WaitForSecondsRealtime(0.2f);

            Assert.That(player.PlaybackTime, Is.GreaterThanOrEqualTo(1.5f));
            Assert.That(player.Volume, Is.EqualTo(BaseVolume).Within(0.02f));
        }

        // 오디오 장치가 바뀌면(이어폰 연결·해제) Unity가 소스를 멈출 수 있습니다. 같은 곡을 다시 요청하면 되살아나야 합니다.
        [UnityTest]
        public IEnumerator SameTrackRequestRestartsAStoppedSource()
        {
            BgmPlayer.Request(BgmCue.Play("Map_Basement"));
            yield return new WaitForSecondsRealtime(1.0f);
            player.GetComponent<AudioSource>().Stop();

            BgmPlayer.Request(BgmCue.Play("Map_Basement"));
            yield return new WaitForSecondsRealtime(1.0f);

            Assert.That(player.IsAudible, Is.True);
            Assert.That(player.PlayingTrackId, Is.EqualTo("Map_Basement"));
            Assert.That(player.Volume, Is.EqualTo(BaseVolume).Within(0.02f));
        }

        [UnityTest]
        public IEnumerator SwitchFadesOutThenIn()
        {
            BgmPlayer.Request(BgmCue.Play("Map_Basement"));
            yield return new WaitForSecondsRealtime(1.0f);

            BgmPlayer.Request(BgmCue.Play("Map_Shop"));
            yield return new WaitForSecondsRealtime(0.15f);
            Assert.That(player.PlayingTrackId, Is.EqualTo("Map_Basement"), "The old track fades out first.");
            Assert.That(player.Volume, Is.LessThan(BaseVolume - 0.1f));

            yield return new WaitForSecondsRealtime(1.3f);
            Assert.That(player.PlayingTrackId, Is.EqualTo("Map_Shop"));
            Assert.That(player.Volume, Is.EqualTo(BaseVolume).Within(0.02f));
        }

        [UnityTest]
        public IEnumerator MidFadeRequestEndsOnLatestTrackOnly()
        {
            BgmPlayer.Request(BgmCue.Play("Map_Basement"));
            yield return new WaitForSecondsRealtime(1.0f);

            BgmPlayer.Request(BgmCue.Play("Map_Shop"));
            yield return null;
            BgmPlayer.Request(BgmCue.Play("Map_Event"));
            yield return new WaitForSecondsRealtime(1.5f);

            Assert.That(player.TargetTrackId, Is.EqualTo("Map_Event"));
            Assert.That(player.PlayingTrackId, Is.EqualTo("Map_Event"));
            Assert.That(player.GetComponents<AudioSource>().Length, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator RequestDuringFadeInFadesOutFromCurrentVolume()
        {
            BgmPlayer.Request(BgmCue.Play("Map_Basement"));
            yield return new WaitForSecondsRealtime(0.4f);
            float before = player.Volume;

            BgmPlayer.Request(BgmCue.Play("Map_Shop"));
            yield return null;
            Assert.That(player.Volume, Is.LessThanOrEqualTo(before + 0.01f), "Volume must not jump back up.");

            yield return new WaitForSecondsRealtime(1.3f);
            Assert.That(player.PlayingTrackId, Is.EqualTo("Map_Shop"));
        }

        [UnityTest]
        public IEnumerator SilenceStopsImmediatelyAndAllowsReplayingTheSameTrack()
        {
            BgmPlayer.Request(BgmCue.Play("Map_Event"));
            yield return new WaitForSecondsRealtime(1.0f);

            BgmPlayer.Request(BgmCue.Silence);
            Assert.That(player.IsAudible, Is.False, "Silence must not fade.");
            Assert.That(player.TargetTrackId, Is.Null);

            yield return new WaitForSecondsRealtime(0.5f);
            Assert.That(player.IsAudible, Is.False, "Silence lasts until the next request.");

            BgmPlayer.Request(BgmCue.Play("Map_Event"));
            yield return new WaitForSecondsRealtime(1.0f);
            Assert.That(player.IsAudible, Is.True);
            Assert.That(player.Volume, Is.EqualTo(BaseVolume).Within(0.02f));
        }

        [UnityTest]
        public IEnumerator SilenceCancelsAFadeInProgress()
        {
            BgmPlayer.Request(BgmCue.Play("Map_Event"));
            yield return new WaitForSecondsRealtime(0.3f);

            BgmPlayer.Request(BgmCue.Silence);
            yield return new WaitForSecondsRealtime(1.0f);

            Assert.That(player.IsAudible, Is.False);
        }

        [UnityTest]
        public IEnumerator KeepChangesNothing()
        {
            BgmPlayer.Request(BgmCue.Play("Map_Basement"));
            yield return new WaitForSecondsRealtime(1.0f);

            BgmPlayer.Request(BgmCue.Keep);
            yield return new WaitForSecondsRealtime(0.3f);

            Assert.That(player.PlayingTrackId, Is.EqualTo("Map_Basement"));
            Assert.That(player.Volume, Is.EqualTo(BaseVolume).Within(0.02f));
        }

        [UnityTest]
        public IEnumerator MissingClipFallsSilentWithAWarning()
        {
            BgmPlayer.Request(BgmCue.Play("Map_Basement"));
            yield return new WaitForSecondsRealtime(1.0f);

            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("No_Such_Track"));
            BgmPlayer.Request(BgmCue.Play("No_Such_Track"));
            yield return new WaitForSecondsRealtime(1.0f);

            Assert.That(player.IsAudible, Is.False);
        }

        [UnityTest]
        public IEnumerator DuckLowersAndRestoresVolume()
        {
            BgmPlayer.Request(BgmCue.Play("Map_Basement"));
            yield return new WaitForSecondsRealtime(1.0f);

            BgmPlayer.SetDucked(true);
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.That(player.Volume, Is.EqualTo(BaseVolume * 0.3f).Within(0.02f));

            BgmPlayer.SetDucked(false);
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.That(player.Volume, Is.EqualTo(BaseVolume).Within(0.02f));
        }

        [UnityTest]
        public IEnumerator DuckSurvivesATrackChange()
        {
            BgmPlayer.Request(BgmCue.Play("Map_Basement"));
            yield return new WaitForSecondsRealtime(1.0f);
            BgmPlayer.SetDucked(true);

            BgmPlayer.Request(BgmCue.Play("Map_Shop"));
            yield return new WaitForSecondsRealtime(1.5f);

            Assert.That(player.PlayingTrackId, Is.EqualTo("Map_Shop"));
            Assert.That(player.Volume, Is.EqualTo(BaseVolume * 0.3f).Within(0.02f));
        }

        [UnityTest]
        public IEnumerator ClearDuckRestoresFullVolumeAtOnce()
        {
            BgmPlayer.Request(BgmCue.Play("Map_Basement"));
            yield return new WaitForSecondsRealtime(1.0f);
            BgmPlayer.SetDucked(true);
            yield return new WaitForSecondsRealtime(0.3f);

            BgmPlayer.ClearDuck();
            yield return null;

            Assert.That(player.Volume, Is.EqualTo(BaseVolume).Within(0.02f));
        }

        [UnityTest]
        public IEnumerator FadeCompletesWhileTimeScaleIsZero()
        {
            Time.timeScale = 0f;
            BgmPlayer.Request(BgmCue.Play("Map_Basement"));
            yield return new WaitForSecondsRealtime(1.0f);

            Assert.That(player.Volume, Is.EqualTo(BaseVolume).Within(0.02f));
        }

        [UnityTest]
        public IEnumerator DuplicatePlayerIsDestroyedAndTheFirstStays()
        {
            new GameObject("ExtraBgmPlayer").AddComponent<BgmPlayer>();
            yield return null;

            Assert.That(Object.FindObjectsByType<BgmPlayer>(FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(BgmPlayer.Instance, Is.SameAs(player));
        }

        [Test]
        public void StaticCallsAreSafeWithoutAPlayer()
        {
            BgmTestUtility.DestroyPlayer();

            Assert.DoesNotThrow(() =>
            {
                BgmPlayer.Request(BgmCue.Play("Map_Basement"));
                BgmPlayer.SetDucked(true);
                BgmPlayer.ClearDuck();
                BgmPlayer.SetListenerFallback(false);
            });
            Assert.That(Object.FindObjectsByType<BgmPlayer>(FindObjectsSortMode.None), Is.Empty);
        }

        [Test]
        public void ListenerFallbackTurnsOnOnlyWhenTheSceneHasNone()
        {
            var listener = player.GetComponent<AudioListener>();

            BgmPlayer.SetListenerFallback(sceneHasListener: false);
            Assert.That(listener.enabled, Is.True);

            BgmPlayer.SetListenerFallback(sceneHasListener: true);
            Assert.That(listener.enabled, Is.False);
        }
    }

    // 테스트 전용: 재생기를 지우고 새로 만듭니다. 운영 코드에는 테스트용 메서드를 두지 않습니다.
    public static class BgmTestUtility
    {
        public static BgmPlayer FreshPlayer()
        {
            DestroyPlayer();
            return new GameObject("BgmPlayer (Test)").AddComponent<BgmPlayer>();
        }

        public static void DestroyPlayer()
        {
            foreach (var existing in Object.FindObjectsByType<BgmPlayer>(FindObjectsSortMode.None))
                Object.DestroyImmediate(existing.gameObject);
        }
    }
}
