using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ThrowingWorld.Battle
{
    public sealed class MonsterAIManager : MonoBehaviour
    {
        BattleManager _battle;
        Combatant Enemy => _battle.Enemy;
        long Frame => _battle.Frame;
        System.Random _random;
        Pattern _pattern;
        float[,] _weights;
        int _previous, _nextChoice;
        long _blockedUntil;
        public bool Recovering { get; private set; }

        internal void Initialize(BattleManager battle, BattleData data, System.Random random)
        {
            _battle = battle;
            _random = random;
            _pattern = data.patterns.Single(x => x.id == Enemy.Data.pattern);
            int count = Enemy.Slots.Length;
            _weights = new float[count + 1, count];
            foreach (var w in data.weights.Where(x => x.pattern == _pattern.id))
            {
                int row = Array.FindIndex(Enemy.Slots, x => x.Id == w.previous_slot) + 1;
                int col = Array.FindIndex(Enemy.Slots, x => x.Id == w.next_slot);
                _weights[row, col] = w.weight;
            }
            if (!EvaluateState() && !Recovering) DrawInterval();
        }

        void DrawInterval() => _nextChoice = _random.Next(_pattern.min_frames, _pattern.max_frames + 1);

        internal void Tick(bool enteredAttack)
        {
            if (!Recovering && !enteredAttack && --_nextChoice == 0)
            {
                if (Frame >= _blockedUntil) ChooseSkill();
                if (!Recovering) DrawInterval();
            }

        }
        internal bool EvaluateState()
        {
            float ratio = Enemy.Stamina / Enemy.Data.max_stamina;
            if (Recovering && ratio >= _pattern.exit)
            {
                Recovering = false;
                DrawInterval();
                return true;
            }
            if (!Recovering && ratio <= _pattern.enter) { Recovering = true; _nextChoice = 0; }
            return false;
        }
        void ChooseSkill()
        {
            float total = 0;
            for (int i = 0; i < Enemy.Slots.Length; i++) total += EligibleWeight(i);
            if (total <= 0) return;
            double target = _random.NextDouble() * total;
            for (int i = 0; i < Enemy.Slots.Length; i++)
            {
                target -= EligibleWeight(i);
                if (target >= 0) continue;
                _battle.QueueMonsterSkill(i);
                break;
            }
        }
        internal void OnUseResult(int slot, string reason)
        {
            if (reason != null) return;
            _previous = slot + 1;
            _blockedUntil = Frame + Enemy.Slots[slot].Skill.use_duration_frames;
            EvaluateState();
        }

        float EligibleWeight(int i)
        {
            var slot = Enemy.Slots[i];
            return Frame >= slot.ReadyAt && Enemy.Stamina >= slot.Skill.stamina_cost ? _weights[_previous, i] : 0;
        }


    }
}
