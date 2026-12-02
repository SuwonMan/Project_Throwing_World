using ThrowingWorld.StageMap;
using UnityEngine;

/// <summary>Static data imported from CSV in the Editor, never reparsed during gameplay.</summary>
public sealed class StageRegionCatalog : ScriptableObject
{
    /// <summary>Resources 기준 경로입니다(Assets/Resources/StageMap/RegionCatalog.asset).</summary>
    public const string ResourcePath = "StageMap/RegionCatalog";

    public StageRegionDefinition[] regions;
}
