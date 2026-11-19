using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ThrowingWorld.Battle
{
    public sealed class Projectile : MonoBehaviour
    {
        public long Id;
        public bool FromPlayer;
        public SkillSlot Slot;
        public float Durability, Age, StepFraction;
        public Vector2 Position { get => transform.localPosition; set => transform.localPosition = value; }
        public Vector2 Next;
        public float AttackPower, InitialDurability, FlightDuration;
        internal void Initialize(long id, bool player, SkillSlot slot, float distance)
        {
            Id = id;
            FromPlayer = player;
            Slot = slot;
            InitialDurability = Durability = slot.Skill.durability;
            AttackPower = slot.Skill.attack_power;
            FlightDuration = slot.Skill.flight_duration_sec;
            Position = new Vector2(player ? -distance : distance, 0);
        }
        public void Advance(float dt, float distance)
        {
            float duration = FlightDuration;
            StepFraction = Mathf.Clamp01((duration - Age) / dt);
            Age = Mathf.Min(duration, Age + dt);
            float p = Age / duration;
            Next = new Vector2((FromPlayer ? 1 : -1) * distance * (2 * p - 1), 4 * Slot.Lane.arc_height * p * (1 - p));
        }
        public Vector2 Velocity => StepFraction > 0 ? (Next - Position) / StepFraction : Vector2.zero;
    }
}
