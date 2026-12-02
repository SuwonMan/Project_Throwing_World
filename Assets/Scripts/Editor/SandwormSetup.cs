using System;
using UnityEditor;
using UnityEngine;
using Pose = ThrowingWorld.Editor.RigPose;

namespace ThrowingWorld.Editor
{
    // 샌드웜의 파츠 PNG로 BattleTest 미리보기용 클립·Controller·Prefab을 만듭니다. 다시 실행해도 같은 에셋을 갱신합니다.
    // 동작 값은 이 파일이 원본입니다. 좌표는 원본 64x70 이미지 기준(왼쪽 위 원점, 아래가 +Y)이고 각도는 Unity와 같이 반시계가 +입니다.
    // 몸통 마디는 Base > Middle > Neck > Head로 중첩해, 마디를 관절에서 돌려도 위 마디가 함께 따라옵니다.
    // 에셋을 만드는 공통 처리는 PartRigBuilder에 있습니다.
    public static class SandwormSetup
    {
        private const int FrameRate = PartRigBuilder.FrameRate;
        private const float IdleLength = 1.6f;
        private const float AttackLength = 44f / FrameRate;
        private const float HitLength = 0.3f;
        private const float DeathLength = 1.3f;

        private static readonly RigSpec Spec = new()
        {
            Name = "Sandworm",
            RigObjectName = "WormRig",
            Label = "Sandworm",
            // 돌의 아랫선이 바닥입니다.
            FootOrigin = new Vector2(35f, 64f),
            // 세 라인을 모두 쓰는 몬스터를 빌려야 세 가지 발사 모션을 볼 수 있습니다.
            PreviewDataMonsterId = "mon_troll_default",
            // 대기 자세에서 겹쳐 넘어가는 시간과, 발사가 끝나고 대기로 섞이는 시간입니다.
            AttackBlendIn = 0.08f,
            AttackBlendOut = 0.25f,
            DeathBlendIn = 0.1f,
            ShadowCenterX = 33f,
            ShadowWidth = 44f,
            Parts = new[]
            {
                // 부모를 자식보다 먼저 적습니다. Order는 뒤에서 앞 순서이며, 돌(Rocks)은 움직이지 않습니다.
                NewPart("Base", null, 23, 43, 28f, 62f, 0, true),
                NewPart("Rocks", null, 12, 54, 35f, 64f, 1, false),
                NewPart("Middle", "Base", 24, 26, 38f, 52f, 2, true),
                NewPart("Neck", "Middle", 23, 16, 37.5f, 36f, 3, true),
                NewPart("Head", "Neck", 10, 2, 34f, 27f, 4, true)
            }
        };

        private static RigPart NewPart(string name, string parent, float x, float y, float pivotX, float pivotY,
            int order, bool animated) => new()
        {
            Name = name, File = name.ToLowerInvariant(), Parent = parent, Placement = new Vector2(x, y),
            Pivot = new Vector2(pivotX, pivotY), Order = order, Animated = animated
        };

        [MenuItem("Tools/Throwing World/Configure Sandworm Preview")]
        public static void Configure() => PartRigBuilder.Configure(Spec, new[]
        {
            Motion("Idle", IdleLength, IdlePose, true),
            Motion("AttackHigh", AttackLength, Attack(3f, 8f, -30f, new Vector2(-2f, -3f))),
            Motion("AttackMiddle", AttackLength, Attack(17f, 15f, -12f, new Vector2(-4f, 0f))),
            Motion("AttackLow", AttackLength, Attack(23f, 23f, 6f, new Vector2(-3f, 1f))),
            Motion("Hit", HitLength, Eased(HitKeys())),
            Motion("Death", DeathLength, DeathPose)
        });

        private static RigMotion Motion(string state, float length, Func<float, Pose> pose, bool loop = false) =>
            new() { State = state, Length = length, Pose = pose, Loop = loop };

        // ---- 동작 ----

        private static readonly string[] Moving = { "Base", "Middle", "Neck", "Head" };

        private readonly struct Key
        {
            internal readonly float Time;
            internal readonly Pose Pose;
            internal readonly Func<float, float> Ease; // 이 키로 들어오는 보간 (Eased에서만 사용)

            internal Key(float time, Pose pose, Func<float, float> ease = null)
            {
                Time = time;
                Pose = pose;
                Ease = ease ?? Smooth;
            }
        }

        private static float Smooth(float u) => u * u * (3f - 2f * u);
        private static float EaseOut(float u) => 1f - (1f - u) * (1f - u) * (1f - u);

        private static Pose P(Vector3 body = default, Vector3 middle = default, Vector3 neck = default,
            Vector3 head = default) => new()
        {
            ["Base"] = body, ["Middle"] = middle, ["Neck"] = neck, ["Head"] = head
        };

        private static Vector3 V(float x, float y, float angle) => new(x, y, angle);
        private static Vector3 Turn(float angle) => new(0f, 0f, angle);

        // 몸 중간 → 목 → 머리 순으로 늦게 따라가는 물결입니다.
        private static Pose IdlePose(float time)
        {
            float Phase(float delay) => 2f * Mathf.PI * (time / IdleLength - delay);
            float Sway(float delay) => Mathf.Sin(Phase(delay));
            float Wave(float delay) => (1f - Mathf.Cos(Phase(delay))) / 2f;
            return P(
                middle: V(0f, 0.9f * Wave(0f), 2.5f * Sway(0f)),
                neck: V(0f, 0.5f * Wave(0.12f), 3.5f * Sway(0.14f)),
                head: V(0f, 0.6f * Wave(0.24f), -4.5f * Sway(0.24f)));
        }

        // 기본 자세에서 출발합니다. 목과 머리가 조금 늦게 움직여 내지르는 힘이 몸을 타고 올라갑니다.
        private static Func<float, Pose> Attack(float middle, float neck, float head, Vector2 headShift)
        {
            Pose Full(float amount) => P(
                middle: Turn(middle) * amount,
                neck: Turn(neck) * amount,
                head: V(headShift.x * 0.35f, headShift.y * 0.35f, head) * amount);
            var keys = new[]
            {
                new Key(0f, P()),
                new Key(0.14f, Full(1f)),
                new Key(0.25f, Full(1.07f)),
                new Key(0.43f, P(middle: Turn(-7f), neck: Turn(-7f), head: Turn(-5f))),
                new Key(0.57f, P(middle: Turn(2f), neck: Turn(2f), head: Turn(2f))),
                new Key(0.68f, P())
            };
            return time =>
            {
                var pose = new Pose();
                pose["Middle"] = Spline(keys, "Middle", time);
                pose["Neck"] = Spline(keys, "Neck", time - 0.025f);
                pose["Head"] = Spline(keys, "Head", time - 0.05f);
                return pose;
            };
        }

        private static Key[] HitKeys() => new[]
        {
            new Key(0f, P(middle: Turn(-8f), neck: Turn(-8f), head: Turn(-12f))),
            new Key(0.07f, P(middle: Turn(-12f), neck: Turn(-13f), head: Turn(-19f)), EaseOut),
            new Key(0.2f, P(middle: Turn(4f), neck: Turn(5f), head: Turn(8f))),
            new Key(0.3f, P())
        };

        // 뒤로 젖혔다가 밑동부터 차례로 기울어 앞으로 넘어집니다. 마디는 관절에서 돌리기만 하고 따로 옮기지 않아
        // 몸이 분리되지 않습니다. Base만 원본 1픽셀 앞으로 밀립니다.
        private static Pose DeathPose(float time)
        {
            const float reelEnd = 0.46f;
            var reel = new[]
            {
                new Key(0f, P()),
                new Key(0.2f, P(Turn(-3f), Turn(-8f), Turn(-9f), Turn(-16f))),
                new Key(reelEnd, P(Turn(-4f), Turn(-6f), Turn(-10f), Turn(-24f)))
            };
            // 검색으로 고른 자세라, 별도의 바닥 보정 없이 머리가 바닥에 닿습니다.
            var down = P(V(-1f, 0f, 12f), Turn(34f), Turn(30f), Turn(-10f));
            var fallLag = new[] { 0f, 0.03f, 0.07f, 0.11f };
            var bounce = new[] { -2f, -3f, -4f, -6f };

            var pose = new Pose();
            for (var i = 0; i < Moving.Length; i++)
            {
                var name = Moving[i];
                var from = Spline(reel, name, Mathf.Min(time, reelEnd));
                var start = reelEnd + fallLag[i];
                var end = 0.98f + fallLag[i] * 0.5f;
                var value = Vector3.Lerp(from, down[name], Mathf.Pow(Mathf.Clamp01((time - start) / (end - start)), 2.2f));
                var rebound = (time - end) / 0.2f;
                if (rebound > 0f && rebound < 1f) value.z += bounce[i] * Mathf.Sin(Mathf.PI * rebound);
                pose[name] = value;
            }
            return pose;
        }

        private static Func<float, Pose> Eased(Key[] keys) => time =>
        {
            var next = 1;
            while (next < keys.Length - 1 && time >= keys[next].Time) next++;
            var from = keys[next - 1];
            var to = keys[next];
            var u = to.Ease(Mathf.Clamp01((time - from.Time) / (to.Time - from.Time)));
            var pose = new Pose();
            foreach (var name in Moving) pose[name] = Vector3.LerpUnclamped(from.Pose[name], to.Pose[name], u);
            return pose;
        };

        private static Vector3 Spline(Key[] keys, string part, float time) => new(
            Spline(keys, part, 0, time), Spline(keys, part, 1, time), Spline(keys, part, 2, time));

        // 단조 3차 보간: 키를 지날 때 속도가 이어져 자세마다 멈추지 않고, 키 값을 넘어서지 않습니다.
        private static float Spline(Key[] keys, string part, int axis, float time)
        {
            var last = keys.Length - 1;
            float Time(int i) => keys[i].Time;
            float Value(int i) => keys[i].Pose[part][axis];
            if (time <= Time(0)) return Value(0);
            if (time >= Time(last)) return Value(last);

            float Slope(int i) => (Value(i + 1) - Value(i)) / (Time(i + 1) - Time(i));
            float Tangent(int i)
            {
                if (i == 0 || i == last) return 0f;
                float before = Slope(i - 1), after = Slope(i);
                if (before * after <= 0f) return 0f;
                float h0 = Time(i) - Time(i - 1), h1 = Time(i + 1) - Time(i);
                float w0 = 2f * h1 + h0, w1 = h1 + 2f * h0;
                return (w0 + w1) / (w0 / before + w1 / after);
            }

            var index = 0;
            while (time >= Time(index + 1)) index++;
            var h = Time(index + 1) - Time(index);
            var u = (time - Time(index)) / h;
            float u2 = u * u, u3 = u2 * u;
            return (2f * u3 - 3f * u2 + 1f) * Value(index) + (u3 - 2f * u2 + u) * h * Tangent(index) +
                (-2f * u3 + 3f * u2) * Value(index + 1) + (u3 - u2) * h * Tangent(index + 1);
        }
    }
}
