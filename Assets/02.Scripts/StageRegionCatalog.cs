using ThrowingWorld.StageMap;
using UnityEngine;

/// <summary>Static data imported from CSV in the Editor, never reparsed during gameplay.</summary>
public sealed class StageRegionCatalog : ScriptableObject
{
    public StageRegionDefinition[] regions;
}
