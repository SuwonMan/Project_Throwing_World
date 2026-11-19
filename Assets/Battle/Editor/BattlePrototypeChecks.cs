using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ThrowingWorld.Battle.Editor
{
    public static class BattlePrototypeChecks
    {
        static void Check(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException(description);
        }

        [MenuItem("Tools/Battle/Verify prototype")]
        public static void Run()
        {
            var data = AssetDatabase.LoadAssetAtPath<BattleData>("Assets/Battle/Resources/Prototype.battlecsv");
            Check(data != null, "CSV import");
            data.Validate();
            var roots = new System.Collections.Generic.List<GameObject>();
            BattleManager Create(BattleData source, int? seed = null)
            {
                var battle = BattleSessionInitializer.Initialize(source, seed: seed);
                roots.Add(battle.gameObject);
                return battle;
            }
            Projectile Spawn(BattleManager battle, bool player, int index, float? durability = null, Vector2? position = null, float age = 0)
            {
                var owner = player ? battle.Player : battle.Enemy;
                var shot = battle.PrepareProjectile(owner, owner.Slots[index]);
                shot.gameObject.SetActive(true);
                shot.Durability = durability ?? shot.Durability;
                shot.Position = position ?? shot.Position;
                shot.Age = age;
                return shot;
            }
            try
            {
                var session = Create(data, seed: 1);
                Check(!session.QueueSlot(0), "Initial cooldown");
                for (int i = 0; i < 120; i++) session.Tick();
                Check(session.QueueSlot(0) && !session.QueueSlot(0), "Readiness at two seconds and pending lock");
                session.Tick();
                Check(session.Player.Stamina == 7 && session.Player.Slots[0].ReadyAt == session.Frame + 120, "Atomic cost and cooldown");
                for (int i = 0; i < 30; i++) session.Tick();
                Check(session.Player.Stamina == 8, "Half-second recovery");

                session = Create(data, seed: 7);
                var a = Spawn(session,true,0);
                var b = Spawn(session,false,0,15);
                for (int i = 0; i < 38; i++) session.Tick();
                Check(session.Shots.Count == 1 && a.Durability == 15, "30 versus 15");
                for (int i = 0; i < 34; i++) session.Tick();
                Check(session.Enemy.Hp == 48, "Survivor deals original damage");

                session = Create(data, seed: 7);
                Spawn(session,true,1);
                Spawn(session,false,1);
                for (int i = 0; i < 40; i++) session.Tick();
                Check(session.Shots.Count == 0, "Equal durability cancellation");

                session = Create(data, seed: 3);
                for (int i = 0; i < 120; i++) session.Tick();
                Check(session.RequestSlot(session.Id, 21, "Slot_01") == "pending", "Request accepted");
                Check(session.RequestSlot(session.Id, 21, "Slot_01") == "pending", "Duplicate while pending");
                session.Tick();
                Check(session.RequestSlot(session.Id, 21, "Slot_01") == "success" && session.Player.Stamina == 7, "Duplicate after commit");
                session.Player.Stamina = 0;
                for (int i = 0; i < 120; i++) session.Tick();
                session.Player.Stamina = 0;
                long ready = session.Player.Slots[0].ReadyAt;
                session.RequestSlot(session.Id, 22, "Slot_01");
                session.Tick();
                Check(session.RequestSlot(session.Id, 22, "Slot_01") == "insufficient_stamina" && session.Player.Slots[0].ReadyAt == ready, "Failed request keeps cooldown");

                session = Create(data, seed: 3);
                session.Enemy.Stamina = 2;
                session.Tick();
                Check(session.Recovering, "AI enters recovery at boundary");
                session.Enemy.Stamina = 4;
                session.Tick();
                Check(!session.Recovering, "AI leaves recovery at boundary");

                session = Create(data, seed: 3);
                var low = session.Player.Slots[2];
                var opposing = session.Enemy.Slots[2];
                a = Spawn(session,true,2,30,Vector2.zero,.4f);
                b = Spawn(session,false,2,15,Vector2.zero,.4f);
                var c = Spawn(session,false,2,20,Vector2.zero,.4f);
                session.Tick();
                Check(session.Shots.Count == 1 && c.Durability == 5, "Sequential contacts use surviving durability");
                session.Shots.Clear();
                session.Player.Hp = session.Enemy.Hp = 5;
                Spawn(session,true,2,position: new Vector2(5.6f,0),age: .79f);
                Spawn(session,false,2,position: new Vector2(-5.6f,0),age: .79f);
                session.Tick();
                Check(session.Player.Hp == 5 && session.Enemy.Hp == 0, "First lethal hit invalidates later damage");

                foreach (bool attack in new[] { true, false })
                {
                    session = Create(data, seed: 42);
                    for (int i = 0; i < 36000 && !session.Finished; i++)
                    {
                        if (attack)
                            for (int slot = 0; slot < session.Player.Slots.Length; slot++) session.QueueSlot(slot);
                        session.Tick();
                    }
                    Check(session.Finished && (attack ? session.Enemy.Hp == 0 : session.Player.Hp == 0), "Win and defeat");
                    long frame = session.Frame;
                    session.Tick();
                    Check(session.Shots.Count == 0 && frame == session.Frame && !session.QueueSlot(0), "Session ended");
                }

                var copy = UnityEngine.Object.Instantiate(data);
                try
                {
                    for (int count = 4; count <= 5; count++)
                    {
                        var skill = JsonUtility.FromJson<Skill>(JsonUtility.ToJson(copy.skills[0]));
                        skill.id = "Skill_0" + count;
                        copy.skills.Add(skill);
                        copy.slots.Add(new Slot { loadout = "Player", slot_id = "Slot_0" + count, skill_id = skill.id });
                        Check(Create(copy).Player.Slots.Length == count, "Expanded loadout");
                    }
                }
                finally { UnityEngine.Object.DestroyImmediate(copy); }
                Debug.Log("Battle prototype checks passed.");
            }
            finally { foreach (var root in roots) UnityEngine.Object.DestroyImmediate(root); }
        }
    }
}
