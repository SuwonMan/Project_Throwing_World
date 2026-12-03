using System;
using System.Collections.Generic;
using ThrowingWorld.StageMap;

namespace ThrowingWorld.Core
{
    // BGM을 고를 때 보는 화면 종류입니다. 씬 이름을 이 값으로 바꾸는 일은 Unity 계층(BgmDirector)이 합니다.
    public enum BgmScreen { Title, Map, Shop, Event, Battle, Intermission, Other }

    public enum BgmCueKind { Keep, Play, Silence }

    // 재생기에 보낼 요청입니다. Keep은 지금 곡 유지, Silence는 즉시 정지입니다.
    public readonly struct BgmCue : IEquatable<BgmCue>
    {
        public BgmCueKind Kind { get; }
        public string TrackId { get; }

        private BgmCue(BgmCueKind kind, string trackId)
        {
            Kind = kind;
            TrackId = trackId;
        }

        public static BgmCue Keep => new BgmCue(BgmCueKind.Keep, null);
        public static BgmCue Silence => new BgmCue(BgmCueKind.Silence, null);
        public static BgmCue Play(string trackId) => new BgmCue(BgmCueKind.Play, trackId);

        public bool Equals(BgmCue other) => Kind == other.Kind && TrackId == other.TrackId;
        public override bool Equals(object obj) => obj is BgmCue other && Equals(other);
        public override int GetHashCode() => ((int)Kind * 397) ^ (TrackId?.GetHashCode() ?? 0);
        public override string ToString() => Kind == BgmCueKind.Play ? "Play(" + TrackId + ")" : Kind.ToString();
    }

    public readonly struct BgmContext
    {
        public BgmScreen Screen { get; }
        public RunPhase Phase { get; }
        public int Floor { get; }
        public StageContent NodeType { get; }
        public string MonsterId { get; }
        public bool EventBattlePending { get; }

        public BgmContext(BgmScreen screen, RunPhase phase, int floor, StageContent nodeType, string monsterId,
            bool eventBattlePending)
        {
            Screen = screen;
            Phase = phase;
            Floor = floor;
            NodeType = nodeType;
            MonsterId = monsterId;
            EventBattlePending = eventBattlePending;
        }
    }

    // 곡 ID는 Resources/Audio/BGM 아래 파일 이름(확장자 제외)과 같습니다.
    public static class BgmTracks
    {
        public const string MainTitle = "Main_Title";
        public const string MapBasement = "Map_Basement";
        public const string MapShop = "Map_Shop";
        public const string MapEvent = "Map_Event";
        public const string BattleEvent = "Battle_Event";
        public const string BattlePlains = "Battle_Plains";
        public const string BattleCanyon = "Battle_Canyon";
        public const string BattleVolcano = "Battle_Volcano";
        public const string BossPlains = "Boss_Plains";
        public const string BossCanyonG = "Boss_Canyon_G";
        public const string BossCanyonL = "Boss_Canyon_L";
        public const string BossVolcano = "Boss_Volcano";

        public static readonly IReadOnlyList<string> All = new[]
        {
            MainTitle, MapBasement, MapShop, MapEvent, BattleEvent, BattlePlains,
            BattleCanyon, BattleVolcano, BossPlains, BossCanyonG, BossCanyonL, BossVolcano
        };
    }

    // 화면·단계·계층·노드·몬스터로 곡을 고릅니다(BGM 설계 문서 2절).
    public static class BgmRules
    {
        // 계층(1부터)별 곡. 인덱스 0은 1계층입니다.
        // 2계층 보스는 지금 골렘뿐이므로 Boss_Canyon_G를 씁니다(2026-12-03 확정).
        private static readonly string[] BattleByFloor = { BgmTracks.BattlePlains, BgmTracks.BattleCanyon, BgmTracks.BattleVolcano };
        private static readonly string[] BossByFloor = { BgmTracks.BossPlains, BgmTracks.BossCanyonG, BgmTracks.BossVolcano };

        // 보스 몬스터별 예외 곡. 없으면 계층 보스 곡을 씁니다.
        // 리자드맨킹(Boss_Canyon_L)은 몬스터 데이터에 추가되면 ID와 함께 한 줄을 넣습니다.
        private static readonly Dictionary<string, string> BossOverrides = new Dictionary<string, string>
        {
            { "mon_golem_valley", BgmTracks.BossCanyonG },
        };

        public static BgmCue Select(BgmContext context)
        {
            switch (context.Screen)
            {
                case BgmScreen.Title: return BgmCue.Play(BgmTracks.MainTitle);
                case BgmScreen.Map: return BgmCue.Play(BgmTracks.MapBasement);
                case BgmScreen.Shop: return BgmCue.Play(BgmTracks.MapShop);
                case BgmScreen.Event:
                    return context.EventBattlePending ? BgmCue.Silence : BgmCue.Play(BgmTracks.MapEvent);
                case BgmScreen.Battle: return SelectBattle(context);
                case BgmScreen.Intermission:
                    return context.Phase == RunPhase.NextFloor || context.Phase == RunPhase.PreparingFloor
                        ? BgmCue.Play(BgmTracks.MapBasement)
                        : BgmCue.Keep;
                default: return BgmCue.Keep;
            }
        }

        private static BgmCue SelectBattle(BgmContext context)
        {
            if (context.Phase != RunPhase.Battle && context.Phase != RunPhase.Reward) return BgmCue.Keep;
            if (context.NodeType == StageContent.Event) return BgmCue.Play(BgmTracks.BattleEvent);
            if (context.Floor < 1 || context.Floor > BattleByFloor.Length) return BgmCue.Keep;
            if (context.NodeType != StageContent.Boss) return BgmCue.Play(BattleByFloor[context.Floor - 1]);
            if (context.MonsterId != null && BossOverrides.TryGetValue(context.MonsterId, out var track))
                return BgmCue.Play(track);
            return BgmCue.Play(BossByFloor[context.Floor - 1]);
        }
    }
}
