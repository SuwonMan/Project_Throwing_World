using System;
using System.Collections.Generic;
using System.Globalization;
using ThrowingWorld.Core;
using ThrowingWorld.StageMap;
using ThrowingWorld.Unity;
using static ThrowingWorld.Editor.CsvTableLayout;

namespace ThrowingWorld.Editor
{
    /// <summary>TutorialRun.csv의 여섯 표를 읽고 검증합니다. 실패하면 FormatException이며 아무것도 쓰지 않습니다.</summary>
    public static class TutorialRunCsvReader
    {
        private static readonly string[] TableNames =
            { "tutorial_run", "tutorial_node", "tutorial_battle", "tutorial_shop_item", "tutorial_shop_stat", "tutorial_step" };

        private static readonly string[][] Columns =
        {
            new[] { "character_id", "initial_gold", "main_slot_1_skill_id", "main_slot_2_skill_id", "main_slot_3_skill_id", "sub_slot_count" },
            new[] { "node_id", "node_order", "node_type", "ref_id" },
            new[]
            {
                "battle_id", "monster_id", "monster_level", "monster_max_hp", "character_max_stamina",
                "character_stamina_recovery_per_sec", "slot_1_cooldown_sec", "extra_monster_skill_id", "reward_skill_id", "reward_gold"
            },
            new[] { "slot_index", "skill_id", "price" },
            new[] { "stat_id", "price" },
            new[]
            {
                "section_id", "step_id", "step_order", "speaker", "portrait_id", "text", "text_style", "time_mode",
                "target_id", "cursor", "completion", "entry_action", "entry_arg", "entry_delay_sec", "origin", "text_position"
            }
        };

        private static readonly string[][] Types =
        {
            new[] { "string", "int", "string", "string", "string", "int" },
            new[] { "string", "int", "string", "string" },
            new[] { "string", "string", "int", "int", "int", "float", "float", "string", "string", "int" },
            new[] { "int", "string", "int" },
            new[] { "string", "int" },
            new[] { "string", "string", "int", "string", "string", "string", "string", "string", "string", "string", "string", "string", "string", "float", "string", "string" }
        };

        private static readonly HashSet<string> TargetIds = new(StringComparer.Ordinal)
        {
            "", "player_stamina", "skill_slot_1", "skill_slot_2", "skill_slot_3", "enemy_projectile",
            "map_node_1", "map_node_2", "map_node_3", "map_node_4", "map_legend", "map_status_button", "status_close",
            "reward_panel", "reward_take_all", "equip_main_row", "equip_main_3", "equip_confirm", "equip_sub_row",
            "equip_sub_open_3", "equip_sub_1", "equip_preview", "event_choice_4", "event_continue",
            "shop_weapon_button", "shop_item_1", "shop_confirm", "shop_back", "shop_stat_button", "shop_stat_max_hp", "shop_exit"
        };

        public static TutorialRunContent ReadFile(string path, Func<string, bool> skillExists = null,
            Action<string, int> validateMonster = null)
        {
            try { return Parse(CsvFileReader.ReadText(path), skillExists, validateMonster); }
            catch (FormatException error) { throw new FormatException($"{path}: {error.Message}", error); }
        }

        public static TutorialRunContent Parse(string text, Func<string, bool> skillExists = null,
            Action<string, int> validateMonster = null)
        {
            var rows = CsvFileReader.ReadRows(text);
            var layout = new CsvTableLayout(rows, "TutorialRun");
            var starts = new int[TableNames.Length];
            for (var t = 0; t < TableNames.Length; t++)
            {
                starts[t] = layout.FindTable(TableNames[t]);
                layout.ValidateTable(TableNames[t], starts[t], Columns[t], Types[t]);
            }

            var records = new List<Record>[TableNames.Length];
            for (var t = 0; t < records.Length; t++) records[t] = new List<Record>();
            foreach (var (line, fields) in rows)
            {
                layout.ValidateRow(fields, line, "TutorialRun");
                if (line <= rows[2].Line) continue;
                for (var t = 0; t < TableNames.Length; t++)
                    if (HasRecord(fields, starts[t], Columns[t].Length))
                        records[t].Add(new Record(fields, starts[t], Columns[t], $"{TableNames[t]} row {line}"));
            }
            for (var t = 0; t < records.Length; t++)
                if (records[t].Count == 0) throw new FormatException($"{TableNames[t]}: missing required record.");

            string Skill(Record r, string column, bool required)
            {
                var id = r.Text(column, required);
                if (id.Length > 0 && skillExists != null && !skillExists(id))
                    throw r.Error($"unknown skill '{id}' in {column}.");
                return id;
            }

            if (records[0].Count != 1) throw new FormatException("tutorial_run: expected exactly one record.");
            var run = records[0][0];
            var config = new TutorialRunConfig
            {
                characterId = run.Text("character_id"),
                initialGold = run.Int("initial_gold", 0),
                mainSkillIds = new[]
                {
                    Skill(run, "main_slot_1_skill_id", true), Skill(run, "main_slot_2_skill_id", true),
                    Skill(run, "main_slot_3_skill_id", true)
                },
                subSlotCount = run.Int("sub_slot_count", 3)
            };
            if (config.subSlotCount > 5) throw run.Error("sub_slot_count must be 3 to 5.");

            var battles = new List<TutorialRunBattle>();
            foreach (var r in records[2])
            {
                var battle = new TutorialRunBattle
                {
                    battleId = r.Text("battle_id"),
                    monsterId = r.Text("monster_id"),
                    monsterLevel = r.Int("monster_level", 1),
                    monsterMaxHp = r.OptionalInt("monster_max_hp", 1, 0),
                    characterMaxStamina = r.OptionalInt("character_max_stamina", 1, 0),
                    characterStaminaRecoveryPerSec = r.OptionalFloat("character_stamina_recovery_per_sec", -1f),
                    slot1CooldownSec = r.OptionalFloat("slot_1_cooldown_sec", -1f),
                    extraMonsterSkillId = Skill(r, "extra_monster_skill_id", false),
                    rewardSkillId = Skill(r, "reward_skill_id", false),
                    rewardGold = r.Int("reward_gold", 0)
                };
                if (battles.Exists(b => b.battleId == battle.battleId)) throw r.Error($"duplicate battle_id '{battle.battleId}'.");
                // 고정 지도의 모든 전투는 하나의 몬스터 풀에서 뽑으므로 같은 몬스터여야 합니다.
                if (battles.Count > 0 && (battles[0].monsterId != battle.monsterId || battles[0].monsterLevel != battle.monsterLevel))
                    throw r.Error("all tutorial battles must use the same monster and level.");
                if (validateMonster != null)
                {
                    try { validateMonster(battle.monsterId, battle.monsterLevel); }
                    catch (Exception error) { throw r.Error(error.Message); }
                }
                battles.Add(battle);
            }

            var nodes = new List<TutorialRunNode>();
            foreach (var r in records[1])
            {
                var node = new TutorialRunNode { nodeId = r.Text("node_id"), nodeType = r.Text("node_type"), refId = r.Text("ref_id") };
                if (nodes.Exists(n => n.nodeId == node.nodeId)) throw r.Error($"duplicate node_id '{node.nodeId}'.");
                if (r.Int("node_order", 1) != nodes.Count + 1) throw r.Error("node_order must count up from 1.");
                switch (node.nodeType)
                {
                    case "battle":
                        if (!battles.Exists(b => b.battleId == node.refId)) throw r.Error($"unknown battle '{node.refId}'.");
                        break;
                    case "event":
                        try { StagePrototypeEvents.Name(node.refId); }
                        catch (ArgumentException) { throw r.Error($"unknown event '{node.refId}'."); }
                        break;
                    case "shop":
                        break;
                    default:
                        throw r.Error($"unknown node_type '{node.nodeType}'.");
                }
                nodes.Add(node);
            }
            if (nodes.Count > StageMapStructure.RouteRowCount) throw new FormatException("tutorial_node: too many nodes.");
            if (nodes[0].nodeType != "battle") throw new FormatException("tutorial_node: the first node must be a battle.");
            if (nodes.FindAll(n => n.nodeType == "event").Count > 1)
                throw new FormatException("tutorial_node: only one event node is supported.");

            var items = new List<TutorialRunShopItem>();
            foreach (var r in records[3])
            {
                var item = new TutorialRunShopItem { skillId = Skill(r, "skill_id", true), price = r.Int("price", 0) };
                if (r.Int("slot_index", 1) != items.Count + 1) throw r.Error("slot_index must count up from 1.");
                if (items.Exists(i => i.skillId == item.skillId)) throw r.Error($"duplicate shop skill '{item.skillId}'.");
                items.Add(item);
            }
            if (items.Count > 3) throw new FormatException("tutorial_shop_item: at most 3 items.");

            var prices = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var r in records[4])
            {
                var id = r.Text("stat_id");
                if (id != "max_hp" && id != "max_stamina" && id != "stamina_recovery") throw r.Error($"unknown stat_id '{id}'.");
                if (!prices.TryAdd(id, r.Int("price", 0))) throw r.Error($"duplicate stat_id '{id}'.");
            }
            if (prices.Count != 3) throw new FormatException("tutorial_shop_stat: all three stats are required.");

            var steps = new List<TutorialRunStep>();
            var stepIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var r in records[5])
            {
                var step = new TutorialRunStep
                {
                    sectionId = r.Text("section_id"),
                    stepId = r.Text("step_id"),
                    stepOrder = r.Int("step_order", int.MinValue),
                    speaker = r.Text("speaker", false),
                    portraitId = r.Text("portrait_id", false),
                    text = r.Text("text", false),
                    textStyle = r.Text("text_style"),
                    timeMode = r.Text("time_mode"),
                    targetId = r.Text("target_id", false),
                    cursor = r.Text("cursor", false),
                    completion = r.Text("completion"),
                    entryAction = r.Text("entry_action", false),
                    entryArg = r.Text("entry_arg", false),
                    entryDelaySec = r.OptionalFloat("entry_delay_sec", 0f),
                    origin = r.Text("origin"),
                    textPosition = r.Text("text_position", false)
                };
                if (!stepIds.Add(step.stepId)) throw r.Error($"duplicate step_id '{step.stepId}'.");
                if (steps.Count > 0 && step.stepOrder <= steps[steps.Count - 1].stepOrder)
                    throw r.Error("step_order must be strictly ascending.");
                if (step.textStyle != "normal" && step.textStyle != "shout") throw r.Error($"unknown text_style '{step.textStyle}'.");
                if (step.textPosition != "" && step.textPosition != "top" && step.textPosition != "bottom")
                    throw r.Error($"unknown text_position '{step.textPosition}'.");
                if (!TargetIds.Contains(step.targetId)) throw r.Error($"unknown target_id '{step.targetId}'.");
                if (step.cursor != "" && step.cursor != "finger") throw r.Error($"unknown cursor '{step.cursor}'.");
                if (step.cursor == "finger" && step.targetId == "") throw r.Error("a finger cursor needs a target_id.");
                try
                {
                    TutorialStepParser.ParseTime(step.timeMode);
                    TutorialStepParser.ParseCompletion(step.completion);
                    var action = TutorialStepParser.ParseAction(step.entryAction);
                    if (action == TutorialEntryAction.FireEnemy &&
                        (step.entryArg == "" || (skillExists != null && !skillExists(step.entryArg))))
                        throw new FormatException($"fire_enemy needs a known skill: '{step.entryArg}'.");
                    if (action == TutorialEntryAction.ShowImage && step.entryArg != "lane_guide")
                        throw new FormatException($"unknown image '{step.entryArg}'.");
                    if (action == TutorialEntryAction.MonsterAi && step.entryArg != "on")
                        throw new FormatException($"monster_ai takes 'on': '{step.entryArg}'.");
                }
                catch (FormatException error) { throw r.Error(error.Message); }
                steps.Add(step);
            }

            return new TutorialRunContent
            {
                config = config,
                nodes = nodes.ToArray(),
                battles = battles.ToArray(),
                shopItems = items.ToArray(),
                statPrices = new TutorialRunStatPrices
                {
                    maxHp = prices["max_hp"], maxStamina = prices["max_stamina"], staminaRecovery = prices["stamina_recovery"]
                },
                steps = steps.ToArray()
            };
        }

        private sealed class Record
        {
            private readonly List<string> fields;
            private readonly int start;
            private readonly string[] columns;
            private readonly string context;

            public Record(List<string> fields, int start, string[] columns, string context)
            {
                this.fields = fields;
                this.start = start;
                this.columns = columns;
                this.context = context;
            }

            public FormatException Error(string message) => new($"{context}: {message}");

            public string Text(string column, bool required = true)
            {
                var text = Cell(fields, start + Array.IndexOf(columns, column)).Trim();
                if (required && text.Length == 0) throw Error($"missing {column}.");
                return text;
            }

            public int Int(string column, int min)
            {
                var text = Text(column);
                if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) || value < min)
                    throw Error($"invalid {column} '{text}'.");
                return value;
            }

            public int OptionalInt(string column, int min, int fallback) =>
                Text(column, false).Length == 0 ? fallback : Int(column, min);

            public float OptionalFloat(string column, float fallback)
            {
                var text = Text(column, false);
                if (text.Length == 0) return fallback;
                if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ||
                    !float.IsFinite(value) || value < 0f)
                    throw Error($"invalid {column} '{text}'.");
                return value;
            }
        }
    }
}
