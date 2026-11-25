using System;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    [Serializable]
    public sealed class GoldValue
    {
        [SerializeField] private string id;
        [SerializeField] private float value1F;
        [SerializeField] private float value2F;
        [SerializeField] private float value3F;

        public string Id => id;

        public GoldValue(string id, float value1F, float value2F, float value3F)
        {
            this.id = id;
            this.value1F = value1F;
            this.value2F = value2F;
            this.value3F = value3F;
        }

        public float GetValue(int floor) => floor switch
        {
            1 => value1F,
            2 => value2F,
            3 => value3F,
            _ => throw new ArgumentOutOfRangeException(nameof(floor))
        };
    }

    public sealed class GoldCatalog : ScriptableObject
    {
        public const string MissingDataMessage = "골드 설정이 없습니다. 운영 데이터를 입력한 뒤 Gold CSV를 임포트하세요.";

        [SerializeField] private int maxGold;
        [SerializeField] private string goldValueId;
        [SerializeField] private GoldValue[] values = Array.Empty<GoldValue>();

        public int MaxGold
        {
            get
            {
                if (maxGold < 0) throw new InvalidOperationException("GoldCatalog: invalid max_gold.");
                GetValue(goldValueId);
                return maxGold;
            }
        }

        public float GetFloorValue(int floor) => GetValue(goldValueId).GetValue(floor);

        public GoldValue GetValue(string id)
        {
            var value = Array.Find(values, entry => entry != null && entry.Id == id);
            return value ?? throw new InvalidOperationException($"GoldCatalog: unknown gold_value_id '{id}'.");
        }

        public static GoldCatalog Load() => Resources.Load<GoldCatalog>("GoldCatalog");

#if UNITY_EDITOR
        public void SetImportedData(int limit, string valueId, GoldValue[] entries)
        {
            maxGold = limit;
            goldValueId = valueId;
            values = entries;
        }
#endif
    }
}
