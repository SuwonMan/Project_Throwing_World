using System;
using System.Collections.Generic;

namespace ThrowingWorld.Core
{
    public enum SkillUseResult
    {
        Success,
        BattleInactive,
        OwnerDead,
        InvalidSlot,
        Cooldown,
        InsufficientStamina,
        RequestInProgress,
        ProjectileUnavailable
    }

    public readonly struct SkillSlotSettings
    {
        public float StaminaCost { get; }
        public float MaxCooldownSec { get; }

        public SkillSlotSettings(float staminaCost, float maxCooldownSec)
        {
            if (!(staminaCost >= 0 && staminaCost < float.PositiveInfinity))
                throw new ArgumentOutOfRangeException(nameof(staminaCost));
            if (!(maxCooldownSec >= 0 && maxCooldownSec < float.PositiveInfinity))
                throw new ArgumentOutOfRangeException(nameof(maxCooldownSec));

            StaminaCost = staminaCost;
            MaxCooldownSec = maxCooldownSec;
        }
    }

    public sealed class SkillManager
    {
        private enum BattlePhase { Ready, Running, Paused, Ended }

        private struct Slot
        {
            public readonly SkillSlotSettings Settings;
            public float RemainingCooldown;
            public int? LastUsedFrame;

            public Slot(SkillSlotSettings settings, bool ready)
            {
                Settings = settings;
                RemainingCooldown = ready ? 0f : settings.MaxCooldownSec;
                LastUsedFrame = null;
            }
        }

        private readonly Combatant owner;
        private readonly Slot[] slots;
        private BattlePhase phase;
        private int runningSinceFrame;
        private bool ownerDefeated;
        private bool processingRequest;

        public bool IsRunning => phase == BattlePhase.Running;
        private bool OwnerAlive => owner.CurrentHp > 0 && !ownerDefeated;

        public SkillManager(Combatant owner, IReadOnlyList<SkillSlotSettings> settings, bool startReady = false)
        {
            this.owner = owner ?? throw new ArgumentNullException(nameof(owner));
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            slots = new Slot[settings.Count];
            for (var i = 0; i < slots.Length; i++)
                slots[i] = new Slot(settings[i], startReady);
        }

        public void StartBattle(int frame)
        {
            if (phase != BattlePhase.Ready) return;
            phase = BattlePhase.Running;
            runningSinceFrame = frame;
        }

        public void SetPaused(bool paused, int frame)
        {
            if (paused && phase == BattlePhase.Running)
                phase = BattlePhase.Paused;
            else if (!paused && phase == BattlePhase.Paused)
            {
                phase = BattlePhase.Running;
                runningSinceFrame = frame;
            }
        }

        public void MarkOwnerDefeated() => ownerDefeated = true;
        public void Stop() => phase = BattlePhase.Ended;

        public float GetRemainingCooldown(int slotId) => slots[slotId - 1].RemainingCooldown;

        public bool IsInputReady(int slotId) =>
            IsRunning && OwnerAlive && IsValidSlot(slotId) && GetRemainingCooldown(slotId) == 0f;

        public SkillUseResult TryUseSkill(int slotId, int frame) => TryUseSkill(slotId, frame, null);

        public SkillUseResult TryUseSkill(int slotId, int frame, Func<bool> prepareUse)
        {
            if (!IsRunning) return SkillUseResult.BattleInactive;
            if (processingRequest) return SkillUseResult.RequestInProgress;
            if (!OwnerAlive) return SkillUseResult.OwnerDead;
            if (!IsValidSlot(slotId)) return SkillUseResult.InvalidSlot;

            ref var slot = ref slots[slotId - 1];
            if (slot.RemainingCooldown > 0f) return SkillUseResult.Cooldown;
            processingRequest = true;
            var previous = slot;
            try
            {
                if (prepareUse != null && !prepareUse()) return SkillUseResult.ProjectileUnavailable;

                // The stamina notification is synchronous and observes the committed cooldown.
                slot.RemainingCooldown = slot.Settings.MaxCooldownSec;
                slot.LastUsedFrame = frame;
                if (owner.TrySpendStamina(slot.Settings.StaminaCost)) return SkillUseResult.Success;

                slot = previous;
                return SkillUseResult.InsufficientStamina;
            }
            finally
            {
                processingRequest = false;
            }
        }

        public void TickCooldowns(float deltaTime, int frame)
        {
            if (!IsRunning || frame == runningSinceFrame || !(deltaTime > 0f && deltaTime < float.PositiveInfinity))
                return;

            for (var i = 0; i < slots.Length; i++)
            {
                ref var slot = ref slots[i];
                if (slot.RemainingCooldown > 0f && slot.LastUsedFrame != frame)
                    slot.RemainingCooldown = Math.Max(0f, slot.RemainingCooldown - deltaTime);
            }
        }

        private bool IsValidSlot(int slotId) => slotId >= 1 && slotId <= slots.Length;
    }
}
