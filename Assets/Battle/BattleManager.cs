using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ThrowingWorld.Battle
{
    public sealed class BattleManager : MonoBehaviour
    {
        public readonly string Id = Guid.NewGuid().ToString("N");
        public Combatant Player { get; private set; }
        public Combatant Enemy { get; private set; }
        public MonsterAIManager AI { get; private set; }
        public Config Config { get; private set; }
        public readonly List<Projectile> Shots = new();
        public long Frame { get; private set; }
        public bool Finished { get; private set; }
        public event Action BattleEnded;
        public bool Recovering => AI.Recovering;
        public event Action<bool, float> Hit;
        public event Action<int, string> RequestResolved;
        readonly Queue<(SkillManager skills, long id, int slot)> _requests = new();
        readonly Dictionary<long, string> _requestResults = new();
        long _localRequestId;
        readonly HashSet<int> _pending = new();
        readonly List<Contact> _contacts = new();
        long _sequence;
        public static BattleManager Instance { get; private set; }
        internal void Bind(Config config, Combatant player, Combatant enemy, MonsterAIManager ai)
        {
            Config = config;
            Player = player;
            Enemy = enemy;
            AI = ai;
            player.Died += OnDeath;
            enemy.Died += OnDeath;
            Finished = player.Hp <= 0;
            if (Application.isPlaying) Instance = this;
        }
        void OnDeath() => Finished = true;

        void OnDestroy()
        {
            if (Player) Player.Died -= OnDeath;
            if (Enemy) Enemy.Died -= OnDeath;
            if (Instance == this) Instance = null;
        }
        public Projectile PrepareProjectile(Combatant owner, SkillSlot slot)
        {
            var go = new GameObject(slot.Skill.id);
            go.SetActive(false);
            go.transform.SetParent(transform, false);
            var shot = go.AddComponent<Projectile>();
            shot.Initialize(++_sequence, owner == Player, slot, Config.half_distance);
            Shots.Add(shot);
            return shot;
        }
        internal void QueueMonsterSkill(int index) => _requests.Enqueue((Enemy.Skills, -1, index));

        public bool Pending(int index) => _pending.Contains(index);
        public bool QueueSlot(int index)
        {
            if (index < 0 || index >= Player.Slots.Length) return false;
            return Submit(Id, --_localRequestId, index) == "pending";
        }

        // External callers use nonnegative IDs. Replaying a request returns its first result.
        public string RequestSlot(string sessionId, long requestId, string slotId)
        {
            if (requestId < 0) return "invalid_request";
            return Submit(sessionId, requestId, Array.FindIndex(Player.Slots, slot => slot.Id == slotId));
        }

        string Submit(string sessionId, long requestId, int index)
        {
            if (sessionId != Id) return "battle_inactive";
            if (_requestResults.TryGetValue(requestId, out string prior)) return prior;
            string result;
            if (Finished) result = "battle_inactive";
            else if (index < 0) result = "invalid_slot";
            else if (Player.Slots[index].ReadyAt > Frame) result = "cooldown";
            else if (!_pending.Add(index)) result = "action_blocked";
            else
            {
                _requests.Enqueue((Player.Skills, requestId, index));
                result = "pending";
            }
            // Locally generated button requests never retry an ID.
            if (requestId >= 0) _requestResults.Add(requestId,result);
            return result;
        }

        public void ClearInput()
        {
            while (_requests.Count > 0)
            {
                var request = _requests.Dequeue();
                if (request.id >= 0) _requestResults[request.id] = "battle_inactive";
            }
            _pending.Clear();
        }

        public void Tick()
        {
            if (Finished) return;
            Frame++;
            double dt = 1d / Config.simulation_fps;
            Player.Recover(dt);
            Enemy.Recover(dt);
            AI.Tick(AI.EvaluateState());
            while (_requests.Count > 0)
            {
                var request = _requests.Dequeue();
                int i = request.slot;
                string reason = request.skills.TryUseSkill(this, i);
                if (request.skills == Enemy.Skills)
                {
                    AI.OnUseResult(i, reason);
                    continue;
                }
                if (request.id >= 0) _requestResults[request.id] = reason ?? "success";
                _pending.Remove(i);
                RequestResolved?.Invoke(i, reason);
            }
            ResolveMovement((float)dt);
            if (Finished) { ClearInput(); BattleEnded?.Invoke(); }
        }

        struct Contact : IComparable<Contact>
        {
            public Projectile A, B;
            public float Time;
            public int CompareTo(Contact other)
            {
                int order = Time.CompareTo(other.Time);
                if (order == 0) order = (B == null).CompareTo(other.B == null);
                if (order == 0) order = A.Id.CompareTo(other.A.Id);
                if (order == 0) order = (B?.Id ?? 0).CompareTo(other.B?.Id ?? 0);
                return order;
            }
        }

        static bool FirstContact(Vector2 offset, Vector2 velocity, float radius, float limit, out float time)
        {
            float c = offset.sqrMagnitude - radius * radius;
            time = 0;
            if (c <= 0) return true;
            float a = velocity.sqrMagnitude;
            float b = Vector2.Dot(offset, velocity);
            float disc = b * b - a * c;
            if (a <= 0 || b >= 0 || disc < 0) return false;
            time = c / (-b + Mathf.Sqrt(disc));
            return time <= limit;
        }

        void ResolveMovement(float dt)
        {
            _contacts.Clear();
            foreach (var shot in Shots) shot.Advance(dt, Config.half_distance);
            for (int i = 0; i < Shots.Count; i++)
            {
                var a = Shots[i];
                Vector2 end = (a.FromPlayer ? Enemy : Player).transform.localPosition;
                if (FirstContact(a.Position - end, a.Velocity, Config.projectile_collision_radius + Config.hit_radius, a.StepFraction, out float time))
                    _contacts.Add(new Contact { A = a, Time = time });
                for (int j = i + 1; j < Shots.Count; j++)
                {
                    var b = Shots[j];
                    if (a.FromPlayer == b.FromPlayer || a.Slot.Lane != b.Slot.Lane) continue;
                    if (FirstContact(a.Position - b.Position, a.Velocity - b.Velocity, Config.projectile_collision_radius * 2, Mathf.Min(a.StepFraction, b.StepFraction), out time))
                        _contacts.Add(new Contact { A = a, B = b, Time = time });
                }
            }
            _contacts.Sort();
            foreach (var contact in _contacts)
            {
                var a = contact.A;
                var b = contact.B;
                if (a.Durability <= 0) continue;
                if (b != null)
                {
                    if (b.Durability <= 0) continue;
                    float difference = a.Durability - b.Durability;
                    a.Durability = Mathf.Max(0, difference);
                    b.Durability = Mathf.Max(0, -difference);
                }
                else
                {
                    var target = a.FromPlayer ? Enemy : Player;
                    target.ApplyDamage(a.AttackPower);
                    a.Durability = 0;
                    Hit?.Invoke(!a.FromPlayer, a.AttackPower);
                    if (Finished) break;
                }
            }
            foreach (var shot in Shots) shot.Position = shot.Next;
            for (int i = Shots.Count - 1; i >= 0; i--)
            {
                var shot = Shots[i];
                if (!Finished && shot.Durability > 0 && shot.Age < shot.FlightDuration) continue;
                Shots.RemoveAt(i);
                shot.gameObject.SetActive(false);
                if (Application.isPlaying) Destroy(shot.gameObject);
                else DestroyImmediate(shot.gameObject);
            }
        }
    }
}
