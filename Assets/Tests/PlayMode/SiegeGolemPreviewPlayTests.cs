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
    public sealed class SiegeGolemPreviewPlayTests
    {
        private const string Label = "SiegeGolem_Preview";

        [UnityTest]
        public IEnumerator BattleTestMenuShowsTheGolemWithAllThreeLaneAttacks()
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
            Assert.That(monsters, Is.Not.Null, "The golem must be listed in the monster dropdown.");

            monsters.value = monsters.options.FindIndex(option => option.text == Label);
            yield return null;

            var session = Object.FindFirstObjectByType<BattleSessionInitializer>();
            var golem = session.Monster;
            Assert.That(golem.name, Does.StartWith(Label));
            Assert.That(golem.UnitId, Is.EqualTo("mon_troll_default"));
            Assert.That(session.MonsterSkills.Values.Select(entry => entry.Skill.LaneId).Distinct(),
                Is.EquivalentTo(new[] { 1, 2, 3 }));

            var animator = golem.GetComponent<SpumCombatantVisual>().Animator;
            var arm = golem.GetComponentsInChildren<Transform>().Single(item => item.name == "ArmRam");
            var seen = new HashSet<int>();
            session.SetPaused(true);
            yield return null;
            foreach (var attack in new[] { BattleAttack.Magic, BattleAttack.Slash, BattleAttack.Shoot })
            {
                golem.PlayHit();
                yield return new WaitForSeconds(0.5f);
                session.Events.PublishAttack(golem.UnitId, attack);
                yield return null;
                Assert.That(Mathf.DeltaAngle(0f, arm.localEulerAngles.z), Is.LessThan(-20f), attack.ToString());
                seen.Add(animator.GetCurrentAnimatorStateInfo(0).fullPathHash);
                yield return new WaitForSeconds(0.7f);
                Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Idle"), Is.True, attack + " returns to Idle");
            }
            Assert.That(seen.Count, Is.EqualTo(3));

            golem.PlayDeath();
            yield return new WaitForSeconds(1.5f);
            Assert.That(animator.GetCurrentAnimatorStateInfo(0).IsName("Death"), Is.True);
        }
    }
}
#endif
