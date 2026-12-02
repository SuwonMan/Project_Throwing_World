#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ThrowingWorld.Unity;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ThrowingWorld.Tests
{
    public sealed class SandwormPreviewPlayTests
    {
        private const string Label = "Sandworm_Preview";

        private BattleSessionInitializer session;
        private CombatantView worm;
        private Animator animator;
        private Transform middle, body;

        private IEnumerator ShowSandworm()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Tests/BattleTest.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            var menu = Object.FindFirstObjectByType<BattleTestMenu>();
            Dropdown monsters = null;
            var timeout = Time.realtimeSinceStartup + 30f;
            while (monsters == null && Time.realtimeSinceStartup < timeout)
            {
                yield return null;
                monsters = menu.GetComponentsInChildren<Dropdown>(true)
                    .SingleOrDefault(field => field.options.Any(option => option.text == Label));
            }
            Assert.That(monsters, Is.Not.Null, "The sandworm must be listed in the monster dropdown.");

            monsters.value = monsters.options.FindIndex(option => option.text == Label);
            yield return null;

            session = Object.FindFirstObjectByType<BattleSessionInitializer>();
            worm = session.Monster;
            animator = worm.GetComponent<SpumCombatantVisual>().Animator;
            middle = Part("Middle");
            body = Part("Base");
            session.SetPaused(true);
            yield return null;
        }

        [UnityTest]
        public IEnumerator BattleTestMenuShowsTheSandwormWithAllThreeLaneAttacks()
        {
            yield return ShowSandworm();
            Assert.That(worm.name, Does.StartWith(Label));
            Assert.That(worm.UnitId, Is.EqualTo("mon_troll_default"));
            Assert.That(session.MonsterSkills.Values.Select(entry => entry.Skill.LaneId).Distinct(),
                Is.EquivalentTo(new[] { 1, 2, 3 }));

            var seen = new HashSet<int>();
            foreach (var attack in new[] { BattleAttack.Magic, BattleAttack.Slash, BattleAttack.Shoot })
            {
                worm.PlayHit();
                yield return new WaitForSeconds(0.6f);
                var before = Angle(middle);
                session.Events.PublishAttack(worm.UnitId, attack);
                yield return null;
                // 자세가 튀지 않고 현재 자세에서 겹쳐 넘어갑니다.
                Assert.That(animator.IsInTransition(0), Is.True, attack + " blends in");
                Assert.That(Mathf.Abs(Angle(middle) - before), Is.LessThan(3f), attack.ToString());
                yield return new WaitForSeconds(0.2f);
                Assert.That(Angle(middle), Is.GreaterThan(1f), attack + " leans forward");
                seen.Add(animator.GetCurrentAnimatorStateInfo(0).fullPathHash);
                yield return new WaitForSeconds(1.1f);
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Idle"), Is.True, attack + " returns to Idle");
            }
            Assert.That(seen.Count, Is.EqualTo(3));
        }

        [UnityTest]
        public IEnumerator HitRepeatAttackAndDeathInterruptABlendingAttack()
        {
            yield return ShowSandworm();
            worm.PlayHit();
            yield return new WaitForSeconds(0.5f);

            // 겹치는 도중의 피격
            session.Events.PublishAttack(worm.UnitId, BattleAttack.Shoot);
            yield return null;
            worm.PlayHit();
            yield return null;
            Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Hit"), Is.True);
            Assert.That(animator.IsInTransition(0), Is.False);
            yield return new WaitForSeconds(0.5f);

            // 발사 중에 같은 라인을 다시 발사하면 처음부터 다시 재생합니다.
            session.Events.PublishAttack(worm.UnitId, BattleAttack.Shoot);
            yield return new WaitForSeconds(0.45f);
            session.Events.PublishAttack(worm.UnitId, BattleAttack.Shoot);
            yield return new WaitForSeconds(0.2f);
            Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("AttackLow"), Is.True);
            Assert.That(animator.GetCurrentAnimatorStateInfo(0).normalizedTime, Is.LessThan(0.6f));
            Assert.That(Angle(middle), Is.GreaterThan(15f));

            // 겹치는 도중의 사망
            session.Events.PublishAttack(worm.UnitId, BattleAttack.Slash);
            yield return null;
            worm.PlayDeath();
            yield return new WaitForSeconds(2f);
            Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Death"), Is.True);
            Assert.That(Angle(body), Is.EqualTo(12f).Within(0.5f));
            Assert.That(Angle(middle), Is.EqualTo(34f).Within(0.5f));
        }

        private Transform Part(string name) =>
            worm.GetComponentsInChildren<Transform>().Single(item => item.name == name);

        private static float Angle(Transform part) => Mathf.DeltaAngle(0f, part.localEulerAngles.z);
    }
}
#endif
