using System;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    public sealed class BattleSessionInitializer : MonoBehaviour
    {
        [SerializeField] private CombatantCatalog catalog;
        public CombatantView Character { get; private set; }
        public CombatantView Monster { get; private set; }
        public void Initialize(string characterId, int characterLevel, float currentHp, string monsterId, int monsterLevel)
        {
            if (Character != null || Monster != null) throw new InvalidOperationException("Dispose the existing session before initializing again.");
            Validate();
            // Resolve both records before creating objects: invalid input leaves no partial session.
            var character = catalog.LoadCharacter(characterId, characterLevel, currentHp).CreateCombatant();
            var monster = catalog.LoadMonster(monsterId, monsterLevel).CreateCombatant();
            try
            {
                Character = CreateView("Character_" + characterId, character);
                Monster = CreateView("Monster_" + monsterId, monster);
            }
            catch { DisposePartial(); throw; }
        }

        public void SetCatalog(CombatantCatalog value)
        {
            if (Character != null || Monster != null) throw new InvalidOperationException("Cannot replace data during a session.");
            catalog = value != null ? value : throw new ArgumentNullException(nameof(value));
        }

        public void Validate()
        {
            if (catalog == null) throw new InvalidOperationException("A converted CombatantCatalog is required.");
        }

        private CombatantView CreateView(string objectName, Core.Combatant state)
        {
            var instance = new GameObject(objectName);
            try
            {
                instance.transform.SetParent(transform, false);
                var view = instance.AddComponent<CombatantView>();
                view.Initialize(state);
                return view;
            }
            catch { Release(instance); throw; }
        }

        public void DisposePartial()
        {
            if (Character != null) Release(Character.gameObject);
            if (Monster != null) Release(Monster.gameObject);
            Character = null;
            Monster = null;
        }

        private static void Release(GameObject instance)
        {
            instance.SetActive(false);
            if (Application.isPlaying) Destroy(instance);
            else DestroyImmediate(instance);
        }
    }
}
