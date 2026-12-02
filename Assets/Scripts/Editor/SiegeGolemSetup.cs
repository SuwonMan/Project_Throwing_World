using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Pose = ThrowingWorld.Editor.RigPose;

namespace ThrowingWorld.Editor
{
    // 공성 골렘의 파츠 PNG로 BattleTest 미리보기용 클립·Controller·Prefab을 만듭니다. 다시 실행해도 같은 에셋을 갱신합니다.
    // 동작 값은 이 파일이 원본입니다. 좌표는 원본 70x64 이미지 기준(왼쪽 위 원점, 아래가 +Y)이고 각도는 Unity와 같이 반시계가 +입니다.
    // 에셋을 만드는 공통 처리는 PartRigBuilder에 있습니다.
    public static class SiegeGolemSetup
    {
        private static readonly RigSpec Spec = new()
        {
            Name = "SiegeGolem",
            RigObjectName = "GolemRig",
            Label = "Siege golem",
            FootOrigin = new Vector2(31f, 59f),
            // 세 라인을 모두 쓰는 몬스터를 빌려야 세 가지 발사 모션을 볼 수 있습니다.
            PreviewDataMonsterId = "mon_troll_default",
            ShadowCenterX = 33f,
            ShadowWidth = 56f,
            Parts = new[]
            {
                // Order는 뒤에서 앞 순서입니다. 던지는 팔(ArmRam)은 머리와 몸통 앞에 그립니다.
                NewPart("Torso", "torso", null, 16, 25, 28.5f, 43.5f, 3),
                NewPart("LegFar", "leg_far", null, 30, 41, 35.5f, 47.5f, 0),
                NewPart("LegNear", "leg_near", null, 11, 40, 22.5f, 44.5f, 2),
                NewPart("ArmFar", "arm_far", "Torso", 4, 25, 15.5f, 30.5f, 1),
                NewPart("ArmRam", "arm_ram", "Torso", 32, 13, 39.5f, 26.5f, 5),
                NewPart("Head", "head", "Torso", 12, 6, 25.5f, 33.5f, 4)
            }
        };

        private static RigPart NewPart(string name, string file, string parent, float x, float y, float pivotX,
            float pivotY, int order) => new()
        {
            Name = name, File = file, Parent = parent, Placement = new Vector2(x, y),
            Pivot = new Vector2(pivotX, pivotY), Order = order
        };

        [MenuItem("Tools/Throwing World/Configure Siege Golem Preview")]
        public static void Configure()
        {
            Spec.AdjustSample = pose => KeepAboveGround(Spec, pose);
            PartRigBuilder.Configure(Spec, new[]
            {
                Motion("Idle", 1.2f, IdlePose, true),
                Motion("AttackHigh", 0.5f, Keyed(AttackKeys(-98f, -6f, 4f))),
                Motion("AttackMiddle", 0.5f, Keyed(AttackKeys(-70f, -1f, 7f))),
                Motion("AttackLow", 0.5f, Keyed(AttackKeys(-42f, -5f, 11f))),
                Motion("Hit", 0.3f, Keyed(HitKeys())),
                Motion("Death", 1f, Keyed(DeathKeys()))
            });
        }

        private static RigMotion Motion(string state, float length, Func<float, Pose> pose, bool loop = false) =>
            new() { State = state, Length = length, Pose = pose, Loop = loop };

        // ---- 동작 ----

        private readonly struct Key
        {
            internal readonly float Time;
            internal readonly Pose Pose;
            internal readonly Func<float, float> Ease; // 이 키로 들어오는 보간

            internal Key(float time, Pose pose, Func<float, float> ease = null)
            {
                Time = time;
                Pose = pose;
                Ease = ease ?? Smooth;
            }
        }

        private static float Smooth(float u) => u * u * (3f - 2f * u);
        private static float EaseOut(float u) => 1f - (1f - u) * (1f - u) * (1f - u);
        private static float Fall(float u) => u * u;

        private static Pose P(Vector3 torso = default, Vector3 head = default, Vector3 ram = default,
            Vector3 far = default, Vector3 legNear = default, Vector3 legFar = default) => new()
        {
            ["Torso"] = torso, ["Head"] = head, ["ArmRam"] = ram, ["ArmFar"] = far,
            ["LegNear"] = legNear, ["LegFar"] = legFar
        };

        private static Vector3 V(float x, float y, float angle) => new(x, y, angle);

        private static Pose IdlePose(float time)
        {
            float Wave(float delay) => (1f - Mathf.Cos(2f * Mathf.PI * (time / 1.2f - delay))) / 2f;
            return P(
                torso: V(0f, 1.3f * Wave(0f), 0f),
                head: V(0f, 0.8f * (Wave(0.14f) - Wave(0f)), 0f),
                ram: V(0f, 1.1f * (Wave(0.12f) - Wave(0f)), -2.5f * Wave(0.1f)),
                far: V(0f, 1.2f * (Wave(0.2f) - Wave(0f)), 5f * Wave(0.18f)));
        }

        // 투사체가 t=0에 나가므로 첫 키부터 팔이 대부분 뻗어 있습니다.
        private static Key[] AttackKeys(float swing, float lift, float lean)
        {
            var start = P(V(-1f, 1f, lean * 0.7f), V(0f, 0f, 0f), V(-10f, lift * 0.75f, swing * 0.75f), V(2f, 0f, -10f));
            var full = P(V(-2f, 1f, lean), V(-1f, 0f, -lean * 0.5f), V(-15f, lift, swing), V(3f, 0f, -14f));
            var recoil = P(V(3f, 1f, -5f), V(2f, 1f, -7f), V(0f, Mathf.Min(lift * 0.5f, 0f) - 5f, swing * 0.55f),
                V(-1f, 0f, 10f));
            var back = P(V(1f, 1f, -1f), V(0f, 0f, -1f), V(0f, -1f, swing * 0.15f), V(0f, 0f, 3f));
            return new[]
            {
                new Key(0f, start), new Key(0.06f, full, EaseOut), new Key(0.2f, full),
                new Key(0.3f, recoil, EaseOut), new Key(0.4f, back), new Key(0.5f, P())
            };
        }

        private static Key[] HitKeys() => new[]
        {
            new Key(0f, P(V(3f, 0f, -6f), V(2f, -1f, -10f), V(-1f, 0f, 3f), V(2f, -1f, -16f))),
            new Key(0.07f, P(V(5f, 1f, -10f), V(3f, -1f, -15f), V(-2f, 0f, 5f), V(3f, -2f, -25f)), EaseOut),
            new Key(0.2f, P(V(2f, 2f, -4f), V(0f, 1f, 3f), V(-1f, 0f, 1f), V(0f, 0f, -6f))),
            new Key(0.3f, P())
        };

        private static Key[] DeathKeys() => new[]
        {
            new Key(0f, P()),
            new Key(0.12f, P(V(3f, 0f, -9f), V(2f, -1f, -14f), V(1f, 0f, 10f), V(2f, -1f, -20f)), EaseOut),
            new Key(0.34f, P(V(-1f, 3f, 7f), V(-1f, 1f, 10f), V(0f, 1f, -8f), V(-1f, 1f, 14f))),
            new Key(0.42f, P(V(-1f, 4f, 8f), V(-2f, 1f, 14f), V(1f, 1f, -6f), V(-2f, 1f, 18f))),
            new Key(0.74f, P(V(-8f, 19f, 10f), V(-15f, 30f, 22f), V(8f, 22f, 62f), V(-7f, 24f, 70f),
                V(-4f, 3f, 18f), V(3f, 3f, -22f)), Fall),
            new Key(0.84f, P(V(-9f, 17f, 9f), V(-18f, 24f, 30f), V(9f, 26f, 74f), V(-9f, 20f, 82f),
                V(-4f, 3f, 20f), V(3f, 3f, -24f)), EaseOut),
            new Key(1f, P(V(-10f, 19f, 9f), V(-20f, 34f, 27f), V(10f, 36f, 82f), V(-10f, 26f, 90f),
                V(-5f, 4f, 22f), V(4f, 4f, -26f)), Fall)
        };

        private static Func<float, Pose> Keyed(Key[] keys) => time =>
        {
            var next = 1;
            while (next < keys.Length - 1 && time >= keys[next].Time) next++;
            var from = keys[next - 1];
            var to = keys[next];
            var u = to.Ease(Mathf.Clamp01((time - from.Time) / (to.Time - from.Time)));
            var pose = new Pose();
            foreach (var name in new[] { "Torso", "Head", "ArmRam", "ArmFar", "LegNear", "LegFar" })
                pose[name] = Vector3.LerpUnclamped(from.Pose[name], to.Pose[name], u);
            return pose;
        };

        // 바닥(발바닥 선)을 뚫는 파츠를 그만큼 올립니다. Torso를 먼저 처리해야 자식 파츠의 계산이 맞습니다.
        private static void KeepAboveGround(RigSpec spec, Pose pose)
        {
            var torso = spec.Parts.Single(part => part.Name == "Torso");
            foreach (var part in spec.Parts)
            {
                var own = pose[part.Name];
                var lowest = float.MinValue;
                foreach (var pixel in part.Pixels)
                {
                    var point = part.Pivot + PartRigBuilder.Rotate(pixel - part.Pivot, own.z) + (Vector2)own;
                    if (part.Parent != null)
                    {
                        var parent = pose[torso.Name];
                        point = torso.Pivot + PartRigBuilder.Rotate(point - torso.Pivot, parent.z) + (Vector2)parent;
                    }
                    lowest = Mathf.Max(lowest, point.y + 0.5f);
                }

                var over = lowest - spec.FootOrigin.y;
                if (over <= 0.05f) continue;
                var shift = new Vector2(0f, -over);
                if (part.Parent != null) shift = PartRigBuilder.Rotate(shift, -pose[torso.Name].z);
                pose[part.Name] = own + (Vector3)shift;
            }
        }
    }
}
