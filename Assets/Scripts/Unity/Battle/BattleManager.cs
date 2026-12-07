using System;
using System.Collections.Generic;
using ThrowingWorld.Core;
using UnityEngine;

namespace ThrowingWorld.Unity
{
    public sealed partial class BattleManager
    {
        internal event Action<BattleManager, bool, float> Result;
        private readonly BattleStartData entry;
        private readonly Func<BattleResult, Action, bool> acceptRunResult;
        private readonly BattleResolution resolution = new();
        private enum RegenPhase { Inactive, Running, Paused }

        private RegenPhase regenPhase;
        private MonsterSkillPattern decisions;
        private SkillManager monsterCooldowns;
        private ResolvedMonsterSkill[] monsterSlots;
        private int monsterStep;
        private bool monsterAiEnabled = true;
        private Func<int, bool> useMonsterSlot;
        private int projectileResumeFrame = -1;
        private SkillDefinition[] equippedSkills;
        private BoxCollider2D characterHitbox;
        private BoxCollider2D monsterHitbox;
        private readonly HashSet<BattleProjectile> projectiles = new();

        public CombatantView Character { get; private set; }
        public CombatantView Monster { get; private set; }
        public SkillManager CharacterSkills { get; private set; }
        public MonsterPattern MonsterPattern { get; private set; }
        public IReadOnlyDictionary<string, ResolvedMonsterSkill> MonsterSkills { get; private set; }

        internal BattleSessionInitializer Initializer { get; }
        // 몬스터가 마지막으로 발사한 투사체입니다. 사라졌으면 Unity null입니다(튜토리얼 안내가 추적합니다).
        internal BattleProjectile LatestMonsterShot { get; private set; }
        private BattleViewEvents Events => Initializer.Events;

        internal BattleManager(BattleSessionInitializer initializer, CombatantView hero, CombatantView enemy,
            SkillManager skills, SkillDefinition[] definitions, MonsterPattern pattern,
            IReadOnlyDictionary<string, ResolvedMonsterSkill> slots, ResolvedMonsterSkill[] aiSlots,
            SkillManager cooldowns, MonsterSkillPattern ai, BattleStartData entry, Func<BattleResult, Action, bool> acceptRunResult)
        {
            Initializer = initializer;
            this.entry = entry;
            this.acceptRunResult = acceptRunResult;
            Character = hero;
            Monster = enemy;
            CharacterSkills = skills;
            equippedSkills = definitions;
            MonsterPattern = pattern;
            MonsterSkills = slots;
            monsterSlots = aiSlots;
            monsterCooldowns = cooldowns;
            decisions = ai;
            useMonsterSlot = TryUseMonsterSlot;
            characterHitbox = hero.GetComponent<BoxCollider2D>();
            monsterHitbox = enemy.GetComponent<BoxCollider2D>();
            Events.Attacked += OnAttacked;
            Events.Hit += OnHit;
            Events.Died += OnDied;
            Events.BattleEnded += OnBattleEnded;
        }

        internal void Begin()
        {
            CharacterSkills?.StartBattle(Time.frameCount);
            monsterCooldowns.StartBattle(0);
            regenPhase = RegenPhase.Running;
            Initializer.RefreshUI();
        }

        private void OnBattleEnded()
        {
            if (Initializer.Manager == this) Initializer.DisposePartial();
        }

        public void SetPaused(bool paused)
        {
            effectsPaused = paused;
            if (!paused && regenPhase == RegenPhase.Paused)
                projectileResumeFrame = Time.frameCount;
            if (regenPhase != RegenPhase.Inactive)
                regenPhase = paused ? RegenPhase.Paused : RegenPhase.Running;

            CharacterSkills?.SetPaused(paused, Time.frameCount);
            foreach (var projectile in projectiles) projectile.SetFlightSoundPaused(paused);
            Initializer.RefreshUI();
        }

        public SkillUseResult TryUseCharacterSkill(int slotId) => TryUseSkill(false, slotId, Time.frameCount);

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal void DefeatMonsterForTest()
        {
            var target = Monster;
            if (entry == null || resolved || target == null || target.State.CurrentHp <= 0f) return;
            target.State.SetCurrentHp(0f);
            if (Initializer.Manager == this) Events.PublishDeath(target.UnitId);
        }
#endif

        private SkillUseResult TryUseSkill(bool enemy, int slotId, int step)
        {
            var owner = enemy ? Monster : Character;
            if (resolved) return owner == defeated ? SkillUseResult.OwnerDead : SkillUseResult.BattleInactive;
            var skills = enemy ? monsterCooldowns : CharacterSkills;
            if (skills == null) return SkillUseResult.BattleInactive;

            BattleProjectile prepared = null;
            var activated = false;
            try
            {
                var result = skills.TryUseSkill(slotId, step,
                    () => TryPrepareSlotProjectile(enemy, slotId, out prepared));
                if (result != SkillUseResult.Success) return result;
                // A synchronous stamina listener can end or replace the session.
                if (Initializer.Manager != this || resolved ||
                    (enemy ? monsterCooldowns : CharacterSkills) != skills) return SkillUseResult.BattleInactive;

                var attack = AttackForLane(prepared.LaneId);
                // 시전 소리 → 시전 이펙트 → 투사체 사출 순서입니다.
                var caster = enemy ? monsterHitbox : characterHitbox;
                Initializer.EffectPlayer.PlayCast(prepared.SkillId, caster.bounds.center, this);
                prepared.Activate();
                activated = true;
                if (enemy) LatestMonsterShot = prepared;
                Events.PublishAttack(owner.UnitId, attack);
                return SkillUseResult.Success;
            }
            finally
            {
                if (!activated && prepared != null && projectiles.Remove(prepared))
                    BattleSessionInitializer.Release(prepared.gameObject);
            }
        }

        private bool TryPrepareSlotProjectile(bool enemy, int slotId, out BattleProjectile projectile)
        {
            projectile = null;
            if (enemy)
            {
                var entry = monsterSlots[slotId - 1];
                return TryPrepareProjectile(true, entry.Skill, entry.Projectile, entry.Sprite, entry.Size, out projectile);
            }
            var skill = equippedSkills[slotId - 1];
            return Initializer.TryResolveProjectile(skill.ProjectileId, out var definition, out var sprite, out var size)
                && TryPrepareProjectile(false, skill, definition, sprite, size, out projectile);
        }

        private bool TryPrepareProjectile(bool enemy, SkillDefinition skill, ProjectileDefinition definition,
            Sprite sprite, float size, out BattleProjectile projectile)
        {
            projectile = null;
            if (Initializer.ProjectilePrefab == null || skill.LaneId < 1 || skill.LaneId > 3 || sprite == null || !(size > 0f && float.IsFinite(size)) ||
                !(definition.ProjectileArrivalTime > 0f && float.IsFinite(definition.ProjectileArrivalTime)) ||
                !(definition.ProjectileRotationSpeed >= 0f && float.IsFinite(definition.ProjectileRotationSpeed)) ||
                !TryGetLanePath(enemy, skill.LaneId, out var start, out var end, out var height)) return false;

            projectile = BattleProjectile.Prepare(this, enemy ? Monster : Character, enemy ? Character : Monster,
                enemy ? characterHitbox : monsterHitbox, skill, definition, sprite, size, start, end, height);
            projectiles.Add(projectile);
            return true;
        }

        // 지정한 쪽에서 던지는 라인의 실제 시작점·끝점·높이입니다. 발사와 튜토리얼의 라인 미리보기가 함께 씁니다.
        internal bool TryGetLanePath(bool enemy, int lane, out Vector2 start, out Vector2 end, out float height)
        {
            start = end = default;
            height = 0f;
            if (!IsActiveHitbox(characterHitbox) || !IsActiveHitbox(monsterHitbox)) return false;

            Physics2D.SyncTransforms();
            var source = (enemy ? monsterHitbox : characterHitbox).bounds;
            var target = (enemy ? characterHitbox : monsterHitbox).bounds;
            if (source.size.x <= 0f || source.size.y <= 0f || target.size.x <= 0f || target.size.y <= 0f)
                return false;

            start = new Vector2(source.max.x, source.center.y);
            end = new Vector2(target.max.x, target.center.y);
            height = lane switch { 1 => Initializer.UpperLaneHeight, 2 => Initializer.MiddleLaneHeight, _ => 0f };
            return true;
        }

        private static bool IsActiveHitbox(BoxCollider2D hitbox) =>
            hitbox != null && hitbox.isActiveAndEnabled && hitbox.isTrigger;

        internal bool CanAdvanceProjectile =>
            regenPhase == RegenPhase.Running && Time.frameCount != projectileResumeFrame;

        internal void FinishProjectile(BattleProjectile projectile, Vector2? contact)
        {
            if (!projectiles.Remove(projectile)) return;
            try
            {
                if (!contact.HasValue || !CanAdvanceProjectile) return;
                var enemyHit = projectile.Owner == Monster && projectile.Target == Character;
                if (enemyHit || (projectile.Owner == Character && projectile.Target == Monster))
                {
                    var target = projectile.Target;
                    float damage = projectile.Damage;
                    target.State.ApplyDamage(damage);
                    if (target != Character && target != Monster) return;
                    bool lethal = target.State.CurrentHp <= 0f;
                    if (lethal) Events.PublishDeath(target.UnitId);
                    if (target != Character && target != Monster) return;
                    Initializer.NewFeedback(target.transform).ShowDamage(damage, this);
                    Events.PublishProjectileHit(projectile, contact.Value);
                    if (!resolved) Events.PublishHit(target.UnitId);
                }

            }
            finally
            {
                BattleSessionInitializer.Release(projectile.gameObject);
            }
        }

        private bool CanTickRegen =>
            regenPhase == RegenPhase.Running && Character != null && Monster != null &&
            Character.State.CurrentHp > 0f && Monster.State.CurrentHp > 0f;

        internal void TickFixed()
        {
            if (!CanTickRegen) return;

            var monster = Monster;
            Character.State.TickRegen(Time.fixedDeltaTime);
            if (Monster == monster && CanTickRegen)
                monster.State.TickRegen(Time.fixedDeltaTime);
            if (Monster != monster || !CanTickRegen) return;
            monsterCooldowns.TickCooldowns(Time.fixedDeltaTime, ++monsterStep);
            if (monsterAiEnabled)
                decisions.Tick(Time.fixedDeltaTime, monster.State, monsterCooldowns, useMonsterSlot);
        }

        // false면 몬스터가 스스로 스킬을 고르지 않습니다. 쿨타임과 회복은 계속 진행됩니다.
        public void SetMonsterAiEnabled(bool enabled) => monsterAiEnabled = enabled;

        // 지정한 스킬의 첫 칸을 AI와 같은 발사 경로로 사용합니다. 칸이 없거나 사용할 수 없으면 false입니다.
        public bool TryFireMonsterSkill(string skillId)
        {
            var slots = monsterSlots;
            if (slots == null || resolved || string.IsNullOrEmpty(skillId)) return false;
            for (var i = 0; i < slots.Length; i++)
                if (slots[i]?.Skill?.Id == skillId) return TryUseMonsterSlot(i);
            return false;
        }

        internal void TickCharacterCooldowns()
        {
            if (!resolved) CharacterSkills?.TickCooldowns(Time.deltaTime, Time.frameCount);
        }

        private bool TryUseMonsterSlot(int index)
        {
            if (!CanTickRegen) return false;
            // AI weights use zero-based pattern indices. Runtime slots follow the same order, starting at one.
            return TryUseSkill(true, index + 1, monsterStep) == SkillUseResult.Success;
        }

        private static BattleAttack AttackForLane(int lane) => lane switch
        {
            1 => BattleAttack.Magic,
            2 => BattleAttack.Slash,
            3 => BattleAttack.Shoot,
            _ => throw new InvalidOperationException("Prepared projectile has an invalid lane.")
        };

        internal void Dispose()
        {
            regenPhase = RegenPhase.Inactive;

            Events.Attacked -= OnAttacked;
            Events.Hit -= OnHit;
            Events.Died -= OnDied;
            Events.BattleEnded -= OnBattleEnded;

            CharacterSkills?.Stop();
            CharacterSkills = null;
            equippedSkills = null;
            monsterCooldowns?.Stop();
            monsterCooldowns = null;
            monsterSlots = null;
            decisions = null;
            useMonsterSlot = null;
            MonsterSkills = null;
            MonsterPattern = null;
            characterHitbox = null;
            monsterHitbox = null;
            projectileResumeFrame = -1;
            foreach (var projectile in projectiles)
                if (projectile != null) BattleSessionInitializer.Release(projectile.gameObject);
            projectiles.Clear();

            if (Character != null) BattleSessionInitializer.Release(Character.gameObject);
            if (Monster != null) BattleSessionInitializer.Release(Monster.gameObject);
            Character = null;
            Monster = null;
        }

        private CombatantView FindView(string unitId)
        {
            if (Character != null && Character.UnitId == unitId) return Character;
            if (Monster != null && Monster.UnitId == unitId) return Monster;
            return null;
        }

        private void OnAttacked(string unitId, BattleAttack attack) => FindView(unitId)?.PlayAttack(attack, Monster != null && unitId == Monster.UnitId);
        private void OnHit(string unitId)
        {
            if (!resolved) FindView(unitId)?.PlayHit();
        }
        private void OnDied(string unitId)
        {
            var view = FindView(unitId);
            if (view == null || resolved || (entry != null && view.State.CurrentHp > 0)) return;
            float hp = Character.State.CurrentHp;
            if (!resolution.TryResolve(view == Monster, hp <= 0f, won =>
                    entry == null || acceptRunResult(new BattleResult(entry.Ticket, won, hp), () => OnDied(unitId)),
                    out bool victory)) return;

            defeated = victory ? Monster : Character;
            if (victory) CharacterSkills?.Stop();
            monsterCooldowns?.Stop();
            foreach (var shot in projectiles) if (shot != null) BattleSessionInitializer.Release(shot.gameObject);
            projectiles.Clear();
            regenPhase = RegenPhase.Inactive;
            if (defeated == Character)
            {
                CharacterSkills?.MarkOwnerDefeated();
                Initializer.RefreshUI();
            }
            defeated.PlayDeath();
            if (entry == null) Result?.Invoke(this, victory, hp);
        }
    }
}
