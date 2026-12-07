using System;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    public sealed class PrototypeBackgroundCatalog : ScriptableObject
    {
        public const string ResourcePath = "Backgrounds/PrototypeBackgroundCatalog";

        [Serializable]
        public sealed class Layers
        {
            [SerializeField] private Texture2D panel;
            [SerializeField] private Texture2D floor;

            public Texture2D Panel => panel;
            public Texture2D Floor => floor;

            public Layers(Texture2D panel, Texture2D floor)
            {
                this.panel = panel;
                this.floor = floor;
            }
        }

        [SerializeField, Tooltip("Show the floor image in battle and shop.")]
        private bool showFloor;
        [SerializeField] private Layers[] floorLayers = Array.Empty<Layers>();

        internal static Layers LoadForFloor(int floor, out bool showFloor)
        {
            var catalog = Resources.Load<PrototypeBackgroundCatalog>(ResourcePath);
            showFloor = catalog != null && catalog.showFloor;
            if (catalog == null || floor < 1 || floor > catalog.floorLayers.Length) return null;
            var layers = catalog.floorLayers[floor - 1];
            return layers?.Panel != null && layers.Floor != null ? layers : null;
        }

#if UNITY_EDITOR
        public void SetImportedData(Layers[] layers) => floorLayers = layers;
#endif
    }
}
