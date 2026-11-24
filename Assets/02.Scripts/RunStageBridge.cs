using UnityEngine;
using ThrowingWorld.Unity;

/// <summary>Connects the existing map generator in Assembly-CSharp to the run lobby.</summary>
[RequireComponent(typeof(RunTestView))]
public sealed class RunStageBridge : MonoBehaviour
{
    [SerializeField] private TextAsset fallbackMap;

    private void Awake()
    {
        GetComponent<RunTestView>().ConfigureMap(
            () => NodeMapStartGenerator.PrepareRunStage(fallbackMap),
            NodeMapStartGenerator.RestoreRunStage);
    }
}
