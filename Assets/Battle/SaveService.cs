using System;
using System.IO;
using UnityEngine;

namespace ThrowingWorld.Battle
{
    public static class SaveService
    {
        [Serializable] public sealed class Result
        {
            public string session_id, monster_id;
            public bool is_defeated;
            public float character_remaining_hp;
        }
        static string SavePath => Path.Combine(Application.persistentDataPath, "battle-prototype.json");

        public static float? ReadHitPoints()
        {
            if (!File.Exists(SavePath)) return null;
            var prior = JsonUtility.FromJson<Result>(File.ReadAllText(SavePath));
            if (prior == null || string.IsNullOrEmpty(prior.session_id)) throw new InvalidDataException("Invalid battle save");
            return prior.is_defeated ? (float?)null : prior.character_remaining_hp;
        }

        public static void Write(Result result)
        {
            string path = SavePath;
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonUtility.ToJson(result));
            if (File.Exists(path)) File.Replace(temp,path,null);
            else File.Move(temp,path);
        }
    }
}
