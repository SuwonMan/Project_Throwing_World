using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Pose = ThrowingWorld.Editor.RigPose;

namespace ThrowingWorld.Editor
{
    // 용암 골렘(3계층 보스)의 파츠 PNG로 전투용 클립·Controller·Prefab을 만듭니다. 다시 실행해도 같은 에셋을 갱신합니다.
    // 동작 값은 이 파일이 원본입니다. 좌표는 원본 180x120 이미지 기준(왼쪽 위 원점, 아래가 +Y)이고 각도는 Unity와 같이 반시계가 +입니다.
    // 클립 구성과 타이밍은 협곡 골렘(SiegeGolemSetup)과 같고, 공격은 화면 왼쪽의 불타는 주먹이 합니다.
    public static class LavaGolemSetup
    {
        private const string Torso = "Body";
        private const string Head = "Head";
        private const string ArmL = "ArmLeft";
        private const string ArmR = "ArmRight";
        private const string LegL = "LegLeft";
        private const string LegR = "LegRight";

        private static readonly RigSpec Spec = new()
        {
            Name = "LavaGolem",
            RigObjectName = "GolemRig",
            Label = "Lava golem",
            // 발바닥 중앙. 오른쪽 끝(피격 밀림 포함)이 몬스터 위치 오른쪽 화면 여유 안에 들어오도록 원본 그림 중심보다 오른쪽에 둡니다.
            FootOrigin = new Vector2(104f, 108f),
            PrefabName = "Golem_Lava",
            ShadowCenterX = 99f,
            ShadowWidth = 100f,
            VisualScale = 0.95f,
            Parts = new[]
            {
                // 부모를 자식보다 먼저 나열합니다. Order는 뒤에서 앞 순서입니다. Left/Right는 화면 기준입니다(PNG 이름과 반대).
                NewPart(Torso, "body", null, 54, 10, 90f, 82f, 2),
                NewPart(LegR, "leg_right", null, 108, 83, 122f, 85f, 0),
                NewPart(LegL, "leg_left", null, 59, 83, 74f, 84f, 1),
                NewPart(Head, "head", Torso, 58, 38, 76f, 76f, 3),
                NewPart(ArmL, "arm_left", Torso, 9, 8, 62f, 38f, 4),
                NewPart(ArmR, "arm_right", Torso, 96, 20, 118f, 42f, 5)
            }
        };

        private static RigPart NewPart(string name, string file, string parent, float x, float y, float pivotX,
            float pivotY, int order) => new()
        {
            Name = name, File = file, Parent = parent, Placement = new Vector2(x, y),
            Pivot = new Vector2(pivotX, pivotY), Order = order
        };

        [MenuItem("Tools/Throwing World/Configure Lava Golem")]
        public static void Configure()
        {
            Spec.AdjustSample = pose => KeepAboveGround(Spec, pose);
            PartRigBuilder.Configure(Spec, new[]
            {
                Motion("Idle", 1.2f, IdlePose, true),
                Motion("AttackHigh", 0.5f, Keyed(AttackKeys(-72f, -6f, 3f))),
                Motion("AttackMiddle", 0.5f, Keyed(AttackKeys(-46f, -2f, 5f))),
                Motion("AttackLow", 0.5f, Keyed(AttackKeys(-18f, 1f, 8f))),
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

        private static Vector3 V(float x, float y, float angle) => new(x, y, angle);

        // 머리는 몸통에 붙어 따라가므로 head는 몸통 기준의 추가 움직임입니다.
        private static Pose P(Vector3 body = default, Vector3 armLeft = default, Vector3 armRight = default,
            Vector3 legLeft = default, Vector3 legRight = default, Vector3 head = default) => new()
        {
            [Torso] = body, [ArmL] = armLeft, [ArmR] = armRight, [LegL] = legLeft, [LegR] = legRight, [Head] = head
        };

        // 몸통이 떠올랐다 내려오고, 팔은 조금 늦게 따라옵니다. 다리는 제자리입니다.
        private static Pose IdlePose(float time)
        {
            float Wave(float delay) => (1f - Mathf.Cos(2f * Mathf.PI * (time / 1.2f - delay))) / 2f;
            return P(
                body: V(0f, -2.6f * Wave(0f), 0f),
                head: V(0f, 1.6f * (Wave(0.12f) - Wave(0f)), 2f * Wave(0.16f)),
                armLeft: V(0f, 2.4f * (Wave(0.14f) - Wave(0f)), 3f * Wave(0.1f)),
                armRight: V(0f, 2f * (Wave(0.2f) - Wave(0f)), -2.5f * Wave(0.18f)));
        }

        // 투사체가 t=0에 나가므로 첫 키부터 주먹이 대부분 뻗어 있습니다. swing이 클수록 주먹이 높이 올라갑니다.
        private static Key[] AttackKeys(float swing, float lift, float lean)
        {
            var start = P(V(-1f, -1f, lean * 0.7f), V(-7f, lift * 0.75f, swing * 0.75f), V(1f, 0f, 3f), V(-1f, 0f, 0f),
                head: V(-1f, 0f, lean * 0.3f));
            var full = P(V(-4f, -2f, lean), V(-13f, lift, swing), V(2f, 0f, 6f), V(-2f, 0f, 0f), V(1f, 0f, 0f),
                V(-2f, 0f, lean * 0.5f));
            var recoil = P(V(5f, -1f, -4f), V(0f, Mathf.Min(lift * 0.5f, 0f) - 6f, swing * 0.55f), V(-2f, 0f, -8f),
                head: V(1f, 0f, -4f));
            var back = P(V(1f, -1f, -1f), V(0f, -2f, swing * 0.15f), V(0f, 0f, -3f), head: V(0f, 0f, -1f));
            return new[]
            {
                new Key(0f, start), new Key(0.06f, full, EaseOut), new Key(0.2f, full),
                new Key(0.3f, recoil, EaseOut), new Key(0.4f, back), new Key(0.5f, P())
            };
        }

        private static Key[] HitKeys() => new[]
        {
            new Key(0f, P(V(4f, 0f, -4f), V(1f, 0f, 6f), V(0f, 0f, -6f), V(1f, 0f, 0f), V(1f, 0f, 0f), V(1f, 0f, -5f))),
            new Key(0.07f, P(V(9f, 1f, -8f), V(3f, 1f, 14f), V(-2f, 1f, -12f), V(3f, 0f, 0f), V(3f, 0f, 0f),
                V(2f, 1f, -10f)), EaseOut),
            new Key(0.2f, P(V(3f, 0f, -2f), V(1f, 0f, 3f), V(0f, 0f, -3f), V(1f, 0f, 0f), V(1f, 0f, 0f), V(0f, 0f, -3f))),
            new Key(0.3f, P())
        };

        // 튕겨 나갔다가 잠깐 일어서는 듯하더니 왼쪽 앞으로 주저앉습니다. 마지막 자세를 유지합니다.
        private static Key[] DeathKeys() => new[]
        {
            new Key(0f, P()),
            new Key(0.12f, P(V(7f, 0f, -6f), V(3f, 0f, 12f), V(-3f, 0f, -14f), V(3f, 0f, 0f), V(3f, 0f, 0f),
                V(2f, 0f, -12f)), EaseOut),
            new Key(0.34f, P(V(-2f, -5f, 4f), V(-2f, -4f, -14f), V(2f, -3f, 10f), head: V(0f, -2f, 6f))),
            new Key(0.42f, P(V(-3f, -6f, 5f), V(-2f, -5f, -18f), V(2f, -4f, 12f), head: V(0f, -3f, 8f))),
            new Key(0.74f, P(V(-12f, 10f, 15f), V(-3f, 6f, 8f), V(5f, 6f, -14f), V(-4f, 0f, 18f), V(4f, 0f, -18f),
                V(-2f, 2f, 12f)), Fall),
            new Key(0.84f, P(V(-13f, 10f, 17f), V(-4f, 6f, 10f), V(6f, 6f, -16f), V(-4f, 0f, 20f), V(4f, 0f, -20f),
                V(-2f, 2f, 14f)), EaseOut),
            new Key(1f, P(V(-14f, 10f, 16f), V(-5f, 7f, 9f), V(6f, 7f, -15f), V(-5f, 0f, 22f), V(5f, 0f, -22f),
                V(-3f, 2f, 13f)), Fall)
        };

        private static Func<float, Pose> Keyed(Key[] keys) => time =>
        {
            var next = 1;
            while (next < keys.Length - 1 && time >= keys[next].Time) next++;
            var from = keys[next - 1];
            var to = keys[next];
            var u = to.Ease(Mathf.Clamp01((time - from.Time) / (to.Time - from.Time)));
            var pose = new Pose();
            foreach (var part in Spec.Parts)
                pose[part.Name] = Vector3.LerpUnclamped(from.Pose[part.Name], to.Pose[part.Name], u);
            return pose;
        };

        // 정지 자세의 가장 낮은 픽셀보다 아래로 내려가는 파츠를 그만큼 올립니다. 왼쪽 주먹의 늘어진 용암 방울처럼
        // 정지 자세에서 이미 발바닥 선 아래에 있는 부분은 그 위치까지 허용합니다. Body를 먼저 처리해야 자식 파츠의 계산이 맞습니다.
        private static void KeepAboveGround(RigSpec spec, Pose pose)
        {
            var torso = spec.Parts.Single(part => part.Name == Torso);
            foreach (var part in spec.Parts)
            {
                var allowed = Lowest(part, torso, new Pose());
                var lowest = Lowest(part, torso, pose);
                var over = lowest - allowed;
                if (over <= 0.05f) continue;
                var shift = new Vector2(0f, -over);
                if (part.Parent != null) shift = PartRigBuilder.Rotate(shift, -pose[torso.Name].z);
                pose[part.Name] = pose[part.Name] + (Vector3)shift;
            }
        }

        private static float Lowest(RigPart part, RigPart torso, Pose pose)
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
            return lowest;
        }
    }
}
