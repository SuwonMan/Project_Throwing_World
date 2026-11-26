using System;
using System.Collections.Generic;
using ThrowingWorld.StageMap;

namespace ThrowingWorld.Core
{
    public enum RunPhase { Map, Battle, Reward, Shop, Event, NextFloor, PreparingFloor, Ended, Main }
    public enum RunOutcome { None, Success, Defeat, Abandoned }

    public readonly struct RunContentTicket : IEquatable<RunContentTicket>
    {
        public string RunId { get; }
        public string SessionId { get; }
        public string NodeId { get; }
        public StageContent NodeType { get; }

        public RunContentTicket(string runId, string sessionId, string nodeId, StageContent nodeType)
        {
            RunId = runId;
            SessionId = sessionId;
            NodeId = nodeId;
            NodeType = nodeType;
        }

        public bool Equals(RunContentTicket other) =>
            RunId == other.RunId && SessionId == other.SessionId &&
            NodeId == other.NodeId && NodeType == other.NodeType;

        public override bool Equals(object obj) => obj is RunContentTicket other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(RunId, SessionId, NodeId, NodeType);
    }

    public readonly struct BattleGoldReward
    {
        public string RuleId { get; }
        public int Amount { get; }
        public bool Taken { get; }

        internal BattleGoldReward(string ruleId, int amount, bool taken)
        {
            RuleId = ruleId;
            Amount = amount;
            Taken = taken;
        }
    }

    public sealed class BattleStartData
    {
        public RunContentTicket Ticket { get; }
        public string RunId => Ticket.RunId;
        public string BattleSessionId => Ticket.SessionId;
        public string NodeId => Ticket.NodeId;
        public StageContent NodeType => Ticket.NodeType;
        public string MonsterId { get; }
        public int MonsterLevel { get; }
        public CharacterData Character { get; }
        public IReadOnlyList<SkillInstanceData> Slots { get; }

        public RunSkillData Loadout { get; }

        public BattleStartData(RunContentTicket ticket, string monsterId, int monsterLevel,
            CharacterData character, IReadOnlyList<SkillInstanceData> slots, RunSkillData loadout = null)
        {
            Ticket = ticket;
            MonsterId = monsterId;
            MonsterLevel = monsterLevel;
            Character = character;
            Slots = slots;
            Loadout = loadout;
        }
    }

    public readonly struct BattleResult
    {
        public RunContentTicket Ticket { get; }
        public string RunId => Ticket.RunId;
        public string BattleSessionId => Ticket.SessionId;
        public string NodeId => Ticket.NodeId;
        public bool Victory { get; }
        public float RemainingHp { get; }

        public BattleResult(RunContentTicket ticket, bool victory, float remainingHp)
        {
            Ticket = ticket;
            Victory = victory;
            RemainingHp = remainingHp;
        }
    }

    /// <summary>Zero player HP is a defeat, including when both combatants are down.</summary>
    public sealed class BattleResolution
    {
        private bool resolving;
        public bool IsResolved { get; private set; }

        public bool TryResolve(bool monsterDied, bool playerDepleted, Func<bool, bool> accept, out bool victory)
        {
            victory = monsterDied && !playerDepleted;
            if (IsResolved || resolving) return false;
            resolving = true;
            try
            {
                IsResolved = accept(victory);
                return IsResolved;
            }
            finally { resolving = false; }
        }
    }
}
