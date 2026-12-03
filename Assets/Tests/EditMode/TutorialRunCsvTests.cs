using System;
using System.Linq;
using NUnit.Framework;
using ThrowingWorld.Core;
using ThrowingWorld.Editor;
using ThrowingWorld.Unity;

namespace ThrowingWorld.Tests
{
    public sealed class TutorialRunCsvTests
    {
        private static string Shipped => System.IO.File.ReadAllText(TutorialRunImporter.CsvPath).TrimStart('﻿');

        [Test]
        public void ShippedCsvReadsTheFixedRun()
        {
            var content = TutorialRunCsvReader.Parse(Shipped);

            Assert.That(content.config.mainSkillIds, Is.EqualTo(new[] { "SK_RUSTYDAGGER", "SK_RUSTYSWORD", "SK_OLDCLUB" }));
            Assert.That(content.config.initialGold, Is.EqualTo(50));
            Assert.That(content.nodes.Select(n => n.nodeType), Is.EqualTo(new[] { "battle", "event", "shop", "battle" }));
            Assert.That(content.FindBattle("battle_1").rewardSkillId, Is.EqualTo("SK_CLUB"));
            Assert.That(content.FindBattle("battle_1").rewardGold, Is.EqualTo(100));
            Assert.That(content.FindBattle("battle_2").monsterMaxHp, Is.Zero, "빈 칸은 원본 값");
            Assert.That(content.shopItems[0].skillId, Is.EqualTo("SK_FRYINGPAN"));
            Assert.That(content.statPrices.maxHp, Is.EqualTo(100));
            Assert.That(content.steps, Has.Length.EqualTo(69));
            Assert.That(content.steps.Count(s => s.cursor == "finger"), Is.EqualTo(26));
            Assert.That(content.steps.Where(s => s.origin == "added").All(s => s.text == "" && s.speaker == ""), Is.True);
        }

        [Test]
        public void ShippedStepsConvertToRunnerSteps()
        {
            var data = UnityEngine.ScriptableObject.CreateInstance<TutorialRunData>();
            try
            {
                data.SetImportedData(TutorialRunCsvReader.Parse(Shipped));
                var steps = data.CreateSteps();
                Assert.DoesNotThrow(() => new TutorialRunner(steps));
                Assert.That(steps.Single(s => s.Id == "ev_shout").TextStyle, Is.EqualTo("shout"));
                Assert.That(steps.Single(s => s.Id == "b2_enemy_throw").ActionArg, Is.EqualTo("SK_WOODLOG"));
                Assert.That(steps.Single(s => s.Id == "map1_enter_battle").FingerCursor, Is.True);
            }
            finally { UnityEngine.Object.DestroyImmediate(data); }
        }

        [TestCase("b1_stamina,", "b1_press_slot_1,", "duplicate step_id")]
        [TestCase(",player_stamina,", ",nowhere,", "unknown target_id")]
        [TestCase("elapsed:0.2", "elapsed:0", "seconds")]
        [TestCase("shop_page:weapons", "shop_page:armor", "shop page")]
        [TestCase(",map_node_1,finger,", ",map_node_1,hand,", "unknown cursor")]
        [TestCase(",map_node_1,finger,", ",,finger,", "needs a target_id")]
        [TestCase(",node_2,2,event,Main-003", ",node_2,2,event,Main-999", "unknown event")]
        [TestCase("fire_enemy,SK_WOODLOG", "fire_enemy,", "fire_enemy")]
        [TestCase(",script,top", ",script,middle", "text_position")]
        public void InvalidDataIsRejected(string find, string replace, string message)
        {
            var text = Shipped;
            Assert.That(text, Does.Contain(find), "test fixture");
            var index = text.IndexOf(find, StringComparison.Ordinal);
            var broken = text.Substring(0, index) + replace + text.Substring(index + find.Length);

            var error = Assert.Throws<FormatException>(() => TutorialRunCsvReader.Parse(broken));
            Assert.That(error.Message, Does.Contain(message));
        }

        [Test]
        public void UnknownSkillIsRejected()
        {
            var error = Assert.Throws<FormatException>(() =>
                TutorialRunCsvReader.Parse(Shipped, id => id != "SK_FRYINGPAN"));
            Assert.That(error.Message, Does.Contain("SK_FRYINGPAN"));
        }
    }
}
