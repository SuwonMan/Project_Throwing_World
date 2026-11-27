using System;
using System.Collections.Generic;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    public sealed partial class BattleManager
    {
        private bool resolved => resolution.IsResolved;
        private CombatantView defeated;
        private bool effectsPaused;
        private long sequence;
        private readonly List<BattleProjectile> stepShots = new();
        private readonly List<Contact> contacts = new();
        internal long NextSequence() => ++sequence;
        internal bool EffectsPaused => effectsPaused || projectileResumeFrame == Time.frameCount;

        private readonly struct Contact : IComparable<Contact>
        {
            internal readonly BattleProjectile A, B;
            internal readonly float Time;
            internal readonly Vector2 Point;
            internal Contact(BattleProjectile a, BattleProjectile b, float time, Vector2 point)
            {
                A = a;
                B = b;
                Time = time;
                Point = point;
            }
            public int CompareTo(Contact other)
            {
                int order = Time.CompareTo(other.Time);
                if (order != 0) return order;
                order = (B == null).CompareTo(other.B == null);
                if (order != 0) return order;
                order = A.Sequence.CompareTo(other.A.Sequence);
                return order != 0 || B == null ? order : B.Sequence.CompareTo(other.B.Sequence);
            }
        }

        internal void TickProjectiles()
        {
            if (!CanAdvanceProjectile || Time.deltaTime <= 0 || projectiles.Count == 0) return;
            stepShots.Clear();
            contacts.Clear();
            Physics2D.SyncTransforms();
            float dt = Time.deltaTime;
            foreach (var shot in projectiles)
            {
                if (shot == null || !shot.Ready) continue;
                if (shot.BodyContact(Mathf.Min(dt, shot.Remaining), out var time, out var point))
                    contacts.Add(new Contact(shot, null, time, point));
                foreach (var previous in stepShots)
                {
                    if (previous.LaneId != shot.LaneId || previous.Owner == shot.Owner ||
                        (previous.EndPoint.x - previous.StartPoint.x) * (shot.EndPoint.x - shot.StartPoint.x) >= 0) continue;
                    var a = previous.Sequence < shot.Sequence ? previous : shot;
                    var b = a == shot ? previous : shot;
                    if (PairContact(a, b, Mathf.Min(dt, Mathf.Min(a.Remaining, b.Remaining)), out time))
                        contacts.Add(new Contact(a, b, time, default));
                }
                stepShots.Add(shot);
            }
            contacts.Sort();
            foreach (var c in contacts)
            {
                if (!CanAdvanceProjectile) break;
                if (!projectiles.Contains(c.A) || !c.A.Ready) continue;
                if (c.B == null) c.A.Hit(c.Time, c.Point);
                else if (projectiles.Contains(c.B) && c.B.Ready)
                {
                    int before = c.A.CurrentDurability;
                    // 내구도가 더 높은 투사체의 충돌음과 이펙트를 재생합니다. 같으면 나중에 발사한 쪽입니다.
                    var stronger = c.A.CurrentDurability > c.B.CurrentDurability ||
                        (c.A.CurrentDurability == c.B.CurrentDurability && c.A.Sequence > c.B.Sequence) ? c.A : c.B;
                    var clashPoint = (c.A.After(c.Time) + c.B.After(c.Time)) * 0.5f;
                    Initializer.EffectPlayer.PlayCollision(stronger.ProjectileId,
                        new Vector3(clashPoint.x, clashPoint.y, c.A.transform.position.z), this);
                    c.A.Clash(c.B.CurrentDurability, c.Time);
                    c.B.Clash(before, c.Time);
                }
            }
            foreach (var shot in stepShots)
                if (CanAdvanceProjectile && projectiles.Contains(shot) && shot.Ready) shot.CompleteStep(dt);
            stepShots.Clear();
            contacts.Clear();
        }

        private static bool PairContact(BattleProjectile a, BattleProjectile b, float dt, out float time)
        {
            int steps = Mathf.Max(a.Segments(dt), b.Segments(dt));
            var start = a.After(0) - b.After(0);
            for (int i = 0; i < steps; i++)
            {
                float t = dt * (i + 1) / steps;
                var end = a.After(t) - b.After(t);
                var delta = end - start;
                double gap = (double)start.x * start.x + (double)start.y * start.y - 1d;
                if (gap <= 0) { time = dt * i / steps; return true; }
                double dot = (double)start.x * delta.x + (double)start.y * delta.y;
                double length = (double)delta.x * delta.x + (double)delta.y * delta.y;
                double disc = dot * dot - length * gap;
                if (dot < 0 && disc >= 0)
                {
                    double fraction = gap / (-dot + Math.Sqrt(disc));
                    if (fraction <= 1) { time = (float)(dt * (i + fraction) / steps); return true; }
                }
                start = end;
            }
            time = 0;
            return false;
        }
    }
}
