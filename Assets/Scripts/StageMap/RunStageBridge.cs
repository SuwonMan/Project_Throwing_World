using UnityEngine;
using ThrowingWorld.Unity;

/// <summary>Connects the existing map generator in Assembly-CSharp to the run lobby or the build main menu.</summary>
public sealed class RunStageBridge : MonoBehaviour
{
    [SerializeField] private TextAsset fallbackMap;

    private void Awake()
    {
        if (TryGetComponent(out RunTestView testView))
            testView.ConfigureMap(Prepare, NodeMapStartGenerator.RestoreRunStage);
        else if (TryGetComponent(out BuildMainView mainView))
            mainView.ConfigureMap(Prepare, NodeMapStartGenerator.RestoreRunStage);
        else
            Debug.LogError("RunStageBridge needs a RunTestView or a BuildMainView on the same object.", this);
    }

    private ThrowingWorld.StageMap.StageSaveData Prepare() => NodeMapStartGenerator.PrepareRunStage(fallbackMap);
}
