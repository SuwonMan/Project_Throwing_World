using System;
using System.Collections.Generic;

namespace ThrowingWorld.StageMap
{
    [Serializable]
    public sealed class StageRegionDefinition
    {
        public string themeId, themeName, regionId, regionName;
        // Lore display name per floor (CSV region_display_name). Empty falls back to regionName.
        public string regionDisplayName;
        public int order;
    }

    public static class StageRunProgress
    {
        public static bool HasRun(StageSaveData data) => !string.IsNullOrEmpty(data.runId);
        public static bool BossCompleted(StageSaveData data) => data.completed != null && data.completed.Exists(n => n != null && n.row == 9 && n.col == 0);

        public static void ValidateCatalog(StageRegionDefinition[] rows)
        {
            if (rows == null || rows.Length != 3) throw new ArgumentException("The prototype requires the three LAND regions.");
            var ids = new HashSet<string>();
            foreach (string theme in new[] { "LAND" })
            {
                string name = null;
                for (int order = 1; order <= 3; order++)
                {
                    var matches = Array.FindAll(rows, r => r != null && r.themeId == theme && r.order == order);
                    if (matches.Length != 1 || string.IsNullOrEmpty(matches[0].themeName) ||
                        string.IsNullOrEmpty(matches[0].regionId) || string.IsNullOrEmpty(matches[0].regionName) || !ids.Add(matches[0].regionId))
                        throw new ArgumentException("Missing or duplicate theme/region entry.");
                    if (name != null && name != matches[0].themeName) throw new ArgumentException("Inconsistent theme name.");
                    name = matches[0].themeName;
                }
            }
        }

        public static void Start(StageSaveData data, StageRegionDefinition[] rows)
        {
            if (HasRun(data) || data.completed.Count != 0 || data.hasPending) throw new InvalidOperationException("Only a fresh map can start a run.");
            ValidateCatalog(rows);
            data.themeId = "LAND";
            data.profileId = "prototype_land_v1";
            data.regionIds = new string[3]; data.regionNames = new string[3];
            for (int order = 1; order <= 3; order++)
            {
                var row = Array.Find(rows, r => r.themeId == data.themeId && r.order == order);
                data.themeName = row.themeName;
                data.regionIds[order - 1] = row.regionId; data.regionNames[order - 1] = row.regionName;
            }
            data.runId = data.stageId; data.layer = 1; data.completedLayers = 0;
            Validate(data);
        }

        /// <summary>
        /// 테스트 시작용: 저장된 첫 경로를 따라 보스 노드까지 모두 클리어한 지도로 만듭니다.
        /// 중간 계층에서 시작하는 런이 건너뛴 이전 계층에 쓰며, 복원 검증(연결된 경로·보스 완료)을 통과합니다.
        /// </summary>
        public static void MarkCleared(StageSaveData data)
        {
            if (data?.routes == null || data.routes.Count == 0 || data.routes[0]?.columns == null)
                throw new ArgumentException("A saved route is required to mark the stage cleared.", nameof(data));
            var columns = data.routes[0].columns;
            var path = new List<StageSavedCoordinate>(columns.Length + 1);
            for (int i = 0; i < columns.Length; i++) path.Add(new StageSavedCoordinate(i + 1, columns[i]));
            path.Add(new StageSavedCoordinate(9, 0));
            data.completed = path;
            data.pending = null;
            data.hasPending = data.contentActive = data.resultPending = false;
            data.completedLayers = data.layer;
        }

        public static void UpdateCompletion(StageSaveData data)
        {
            if (!HasRun(data)) return;
            if (data.abandoned) data.runOutcome = "abandoned";
            else if (data.outcome == "defeat") data.runOutcome = "defeat";
            else if (BossCompleted(data))
            {
                data.completedLayers = data.layer;
                if (data.layer == 3) data.runOutcome = "success";
            }
        }

        public static bool CanAdvance(StageSaveData data) => HasRun(data) && BossCompleted(data) &&
            data.completedLayers == data.layer && data.layer < 3 && !data.hasPending && !data.resultPending &&
            !data.abandoned && string.IsNullOrEmpty(data.runOutcome);

        public static void ConfirmNext(StageSaveData data)
        {
            if (!CanAdvance(data) || data.nextLayerConfirmed) throw new InvalidOperationException("Next layer is not awaiting confirmation.");
            data.nextLayerConfirmed = true;
        }

        public static void Advance(StageSaveData data, string newStageId,
            List<StageSavedRoute> routes, List<StageSavedContent> content)
        {
            if (!CanAdvance(data) || !data.nextLayerConfirmed || newStageId == data.stageId || string.IsNullOrEmpty(newStageId))
                throw new InvalidOperationException("A saved next-layer confirmation is required.");
            data.layer++; data.stageId = newStageId;
            data.routes = routes; data.content = content; data.completed = new List<StageSavedCoordinate>();
            data.pending = null; data.hasPending = data.contentActive = data.resultPending = data.followUpComplete = false;
            data.outcome = null; data.events = new List<StageSavedEvent>(); data.nextLayerConfirmed = false; data.nextRoutes = new List<StageSavedRoute>();
            Validate(data);
        }

        public static void Validate(StageSaveData data)
        {
            if (!HasRun(data)) return; // Preserve pre-theme checkpoints without inventing a theme.
            if (data.themeId != "LAND" || data.profileId != "prototype_land_v1") throw new ArgumentException("Unknown theme.");
            if (data.layer < 1 || data.layer > 3 || data.regionIds == null || data.regionNames == null ||
                data.regionIds.Length != 3 || data.regionNames.Length != 3 || string.IsNullOrEmpty(data.themeName))
                throw new ArgumentException("Invalid run region sequence.");
            var ids = new HashSet<string>();
            for (int i = 0; i < 3; i++)
                if (string.IsNullOrEmpty(data.regionIds[i]) || string.IsNullOrEmpty(data.regionNames[i]) || !ids.Add(data.regionIds[i]))
                    throw new ArgumentException("Incomplete run region sequence.");
            if (data.completedLayers != data.layer - (BossCompleted(data) ? 0 : 1)) throw new ArgumentException("Invalid completed layer count.");
            if (data.nextLayerConfirmed && !CanAdvance(data)) throw new ArgumentException("Invalid next layer checkpoint.");
            if (data.runOutcome == "success" && (data.layer != 3 || !BossCompleted(data))) throw new ArgumentException("Run success requires the final boss checkpoint.");
            if (!string.IsNullOrEmpty(data.runOutcome) && data.runOutcome != "success" && data.runOutcome != "defeat" && data.runOutcome != "abandoned")
                throw new ArgumentException("Unknown run outcome.");
        }
    }
}
