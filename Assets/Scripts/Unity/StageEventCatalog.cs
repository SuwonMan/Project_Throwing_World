using System;
using ThrowingWorld.Core;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    public sealed class StageEventCatalog : ScriptableObject
    {
        [Serializable] public sealed class Entry
        {
            public EventPresentationData data;
            public Sprite normal, happy, surprised, hostile;
            public Sprite Portrait(string key)
            {
                switch (key)
                {
                    case "normal": return normal;
                    case "happy": return happy;
                    case "surprised": return surprised;
                    case "hostile": return hostile;
                    default: throw new ArgumentException("Unknown portrait: " + key);
                }
            }
        }
        public Entry[] events;
        public Entry Find(string id)
        {
            foreach (var e in events) if (e.data.eventId == id || e.data.savedEventId == id) return e;
            throw new ArgumentException("Unknown common event: " + id);
        }
    }
}
