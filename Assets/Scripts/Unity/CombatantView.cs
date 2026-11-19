using System;
using ThrowingWorld.Core;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    public sealed class CombatantView : MonoBehaviour
    {
        public Combatant State { get; private set; }
        public void Initialize(Combatant state)
        {
            if (State != null) throw new InvalidOperationException("CombatantView is already initialized.");
            State = state ?? throw new ArgumentNullException(nameof(state));
        }
    }
}
