using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Combat.Core.Battle
{
    internal readonly struct BattleModifierInstance
    {
        private BattleModifierInstance(
            BattleModifierTarget target,
            BattleStatId stat,
            BattleDamageModifierStat damageStat,
            BattleModifierOperation operation,
            BattleScalar value)
        {
            Target = target;
            StatId = stat;
            DamageStat = damageStat;
            Operation = operation;
            Value = value;
        }

        public BattleModifierTarget Target { get; }
        public BattleStatId StatId { get; }
        public BattleDamageModifierStat DamageStat { get; }
        public BattleModifierOperation Operation { get; }
        public BattleScalar Value { get; }

        public static BattleModifierInstance Stat(BattleStatId stat, BattleModifierOperation operation, BattleScalar value)
        {
            return new BattleModifierInstance(BattleModifierTarget.Stat, ValidateStatModifierStat(stat), default, operation, value);
        }

        public static BattleModifierInstance Damage(BattleDamageModifierStat damageStat, BattleModifierOperation operation, BattleScalar value)
        {
            return new BattleModifierInstance(BattleModifierTarget.Damage, default, damageStat, operation, value);
        }

        private static BattleStatId ValidateStatModifierStat(BattleStatId stat)
        {
            switch (stat)
            {
                case BattleStatId.MaxHealth:
                case BattleStatId.MoveSpeed:
                    return stat;
                default:
                    throw new ArgumentOutOfRangeException(nameof(stat), stat, "Unsupported battle stat modifier stat.");
            }
        }
    }

    internal readonly struct BattleReactionEffectInstance
    {
        private BattleReactionEffectInstance(BattleReactionTarget target, BattleEffectData effect)
        {
            Target = target;
            Effect = effect;
        }

        public BattleReactionTarget Target { get; }
        public BattleEffectData Effect { get; }

        public static BattleReactionEffectInstance Create(BattleReactionTarget target, BattleEffectData effect)
        {
            return new BattleReactionEffectInstance(ValidateTarget(target), BattleEffectData.CopyValidated(effect));
        }

        private static BattleReactionTarget ValidateTarget(BattleReactionTarget target)
        {
            switch (target)
            {
                case BattleReactionTarget.Self:
                case BattleReactionTarget.Source:
                case BattleReactionTarget.Target:
                    return target;
                default:
                    throw new ArgumentOutOfRangeException(nameof(target), target, "Unsupported battle reaction target.");
            }
        }
    }

    internal readonly struct BattleTriggerInstance
    {
        private readonly BattleReactionEffectInstance[] _effects;
        private readonly ReadOnlyCollection<BattleReactionEffectInstance> _readOnlyEffects;

        public BattleTriggerInstance(BattleTriggerTiming timing, IReadOnlyList<BattleReactionEffectInstance> effects)
            : this(timing, BattleConditionProgram.AlwaysTrue, effects)
        {
        }

        public BattleTriggerInstance(BattleTriggerTiming timing, BattleConditionGroup conditions, IReadOnlyList<BattleReactionEffectInstance> effects)
            : this(timing, BattleConditionCompiler.Compile(conditions), effects)
        {
        }

        public BattleTriggerInstance(BattleTriggerTiming timing, BattleConditionProgram conditionProgram, IReadOnlyList<BattleReactionEffectInstance> effects)
        {
            Timing = ValidateTiming(timing);
            ConditionProgram = conditionProgram ?? BattleConditionProgram.AlwaysTrue;
            _effects = CopyEffects(effects);
            _readOnlyEffects = new ReadOnlyCollection<BattleReactionEffectInstance>(_effects);
        }

        public BattleTriggerTiming Timing { get; }
        public BattleConditionProgram ConditionProgram { get; }
        public IReadOnlyList<BattleReactionEffectInstance> Effects => _readOnlyEffects ?? EmptyEffects;

        private static readonly ReadOnlyCollection<BattleReactionEffectInstance> EmptyEffects = new ReadOnlyCollection<BattleReactionEffectInstance>(Array.Empty<BattleReactionEffectInstance>());

        private static BattleReactionEffectInstance[] CopyEffects(IReadOnlyList<BattleReactionEffectInstance> effects)
        {
            if (effects == null)
            {
                throw new ArgumentNullException(nameof(effects));
            }

            var copy = new BattleReactionEffectInstance[effects.Count];
            for (var i = 0; i < effects.Count; i++)
            {
                BattleReactionEffectInstance effect = effects[i];
                copy[i] = BattleReactionEffectInstance.Create(effect.Target, effect.Effect);
            }

            return copy;
        }

        private static BattleTriggerTiming ValidateTiming(BattleTriggerTiming timing)
        {
            switch (timing)
            {
                case BattleTriggerTiming.AfterDamageDealt:
                case BattleTriggerTiming.AfterDamageTaken:
                case BattleTriggerTiming.AfterEnemyKilled:
                    return timing;
                default:
                    throw new ArgumentOutOfRangeException(nameof(timing), timing, "Unsupported battle trigger timing.");
            }
        }
    }

    internal readonly struct StatusInstance
    {
        public StatusInstance(StatusRuntimeDefinition definition, EntityId source, int durationRemainingTicks, int ticksUntilNextPeriodicEffect)
            : this(definition, source, durationRemainingTicks, ticksUntilNextPeriodicEffect, stackCount: 1)
        {
        }

        public StatusInstance(
            StatusRuntimeDefinition definition,
            EntityId source,
            int durationRemainingTicks,
            int ticksUntilNextPeriodicEffect,
            int stackCount,
            int? barrierRemaining = null,
            int? barrierMaximum = null)
        {
            Definition = definition;
            Source = source.IsValid ? source : throw new ArgumentException("Status source must be valid.", nameof(source));
            DurationRemainingTicks = durationRemainingTicks > 0 ? durationRemainingTicks : throw new ArgumentOutOfRangeException(nameof(durationRemainingTicks));
            TicksUntilNextPeriodicEffect = ticksUntilNextPeriodicEffect > 0 ? ticksUntilNextPeriodicEffect : throw new ArgumentOutOfRangeException(nameof(ticksUntilNextPeriodicEffect));
            StackCount = stackCount > 0 && stackCount <= definition.MaxStacks ? stackCount : throw new ArgumentOutOfRangeException(nameof(stackCount));
            int initialBarrierMaximum = barrierMaximum
                ?? definition.BarrierCapacity;
            BarrierMaximum = initialBarrierMaximum >= 0
                ? initialBarrierMaximum
                : throw new ArgumentOutOfRangeException(nameof(barrierMaximum));
            int initialBarrier = barrierRemaining
                ?? Math.Min(definition.BarrierCapacity, BarrierMaximum);
            BarrierRemaining = initialBarrier >= 0
                && initialBarrier <= BarrierMaximum
                ? initialBarrier
                : throw new ArgumentOutOfRangeException(nameof(barrierRemaining));
        }

        public StatusInstance(
            string id,
            StatusPolarity polarity,
            EntityId source,
            int durationRemainingTicks,
            int tickIntervalTicks,
            int ticksUntilNextPeriodicEffect,
            int periodicDamage,
            IReadOnlyList<BattleModifierInstance> modifiers,
            IReadOnlyList<BattleTriggerInstance> triggers)
            : this(id, polarity, source, durationRemainingTicks, tickIntervalTicks, ticksUntilNextPeriodicEffect, periodicDamage, modifiers, triggers, stackCount: 1, maxStacks: 1)
        {
        }

        public StatusInstance(
            string id,
            StatusPolarity polarity,
            EntityId source,
            int durationRemainingTicks,
            int tickIntervalTicks,
            int ticksUntilNextPeriodicEffect,
            int periodicDamage,
            IReadOnlyList<BattleModifierInstance> modifiers,
            IReadOnlyList<BattleTriggerInstance> triggers,
            int stackCount,
            int maxStacks)
            : this(
                new StatusRuntimeDefinition(
                    id,
                    polarity,
                    tickIntervalTicks,
                    periodicDamage,
                    maxStacks,
                    StatusStackPolicy.RefreshDurationAndAddStack,
                    modifiers,
                    triggers),
                source,
                durationRemainingTicks,
                ticksUntilNextPeriodicEffect,
                stackCount)
        {
        }

        public StatusRuntimeDefinition Definition { get; }
        public string Id => Definition.Id;
        public StatusPolarity Polarity => Definition.Polarity;
        public EntityId Source { get; }
        public int DurationRemainingTicks { get; }
        public int TickIntervalTicks => Definition.TickIntervalTicks;
        public int TicksUntilNextPeriodicEffect { get; }
        public int PeriodicDamage => Definition.PeriodicDamage;
        public int StackCount { get; }
        public int MaxStacks => Definition.MaxStacks;
        public StatusStackPolicy StackPolicy => Definition.StackPolicy;
        public int BarrierCapacity => Definition.BarrierCapacity;
        public int BarrierRemaining { get; }
        public int BarrierMaximum { get; }
        public bool HasBarrier => BarrierCapacity > 0;
        public StatusTargetingOverride TargetingOverride => Definition.TargetingOverride;
        public int TargetingPriority => Definition.TargetingPriority;
        public int BarrierMaximumBasisPoints =>
            Definition.BarrierMaximumBasisPoints;
        public BattleScalar Potency => Definition.Potency;
        public StatusControlEffect ControlEffect => Definition.ControlEffect;
        public StatusControlCategory ControlCategory =>
            Definition.ControlCategory;
        public BattleActionLocks ControlLocks => Definition.ControlLocks;
        public int ControlProtectionTicks =>
            Definition.ControlProtectionTicks;
        public IReadOnlyList<BattleModifierInstance> Modifiers => Definition.Modifiers;
        public IReadOnlyList<BattleTriggerInstance> Triggers => Definition.Triggers;

        public StatusInstance WithTiming(int durationRemainingTicks, int ticksUntilNextPeriodicEffect)
        {
            return new StatusInstance(
                Definition,
                Source,
                durationRemainingTicks,
                ticksUntilNextPeriodicEffect,
                StackCount,
                BarrierRemaining,
                BarrierMaximum);
        }

        public StatusInstance WithStackCount(int stackCount)
        {
            return new StatusInstance(
                Definition,
                Source,
                DurationRemainingTicks,
                TicksUntilNextPeriodicEffect,
                stackCount,
                BarrierRemaining,
                BarrierMaximum);
        }

        public StatusInstance WithBarrierRemaining(int barrierRemaining)
        {
            return new StatusInstance(
                Definition,
                Source,
                DurationRemainingTicks,
                TicksUntilNextPeriodicEffect,
                StackCount,
                barrierRemaining,
                BarrierMaximum);
        }
    }

    internal readonly struct StatusComponent
    {
        private readonly StatusInstance[] _statuses;
        private readonly ReadOnlyCollection<StatusInstance> _readOnlyStatuses;

        public StatusComponent(IReadOnlyList<StatusInstance> statuses)
            : this(
                statuses,
                controlProtectionRemainingTicks: 0,
                controlResistanceApplications: 0,
                controlResistanceRemainingTicks: 0)
        {
        }

        public StatusComponent(
            IReadOnlyList<StatusInstance> statuses,
            int controlProtectionRemainingTicks,
            int controlResistanceApplications,
            int controlResistanceRemainingTicks)
        {
            if (statuses == null)
            {
                throw new ArgumentNullException(nameof(statuses));
            }

            _statuses = new StatusInstance[statuses.Count];
            for (var i = 0; i < statuses.Count; i++)
            {
                StatusInstance status = statuses[i];
                _statuses[i] = new StatusInstance(
                    status.Definition,
                    status.Source,
                    status.DurationRemainingTicks,
                    status.TicksUntilNextPeriodicEffect,
                    status.StackCount,
                    status.BarrierRemaining,
                    status.BarrierMaximum);
            }

            _readOnlyStatuses = new ReadOnlyCollection<StatusInstance>(_statuses);
            ControlProtectionRemainingTicks =
                controlProtectionRemainingTicks >= 0
                    ? controlProtectionRemainingTicks
                    : throw new ArgumentOutOfRangeException(
                        nameof(controlProtectionRemainingTicks));
            ControlResistanceApplications =
                controlResistanceApplications >= 0
                    ? controlResistanceApplications
                    : throw new ArgumentOutOfRangeException(
                        nameof(controlResistanceApplications));
            ControlResistanceRemainingTicks =
                controlResistanceRemainingTicks >= 0
                    ? controlResistanceRemainingTicks
                    : throw new ArgumentOutOfRangeException(
                        nameof(controlResistanceRemainingTicks));
            if (ControlResistanceRemainingTicks == 0
                && ControlResistanceApplications != 0)
            {
                throw new ArgumentException(
                    "Control resistance applications require an active window.");
            }
        }

        public IReadOnlyList<StatusInstance> Statuses => _readOnlyStatuses ?? EmptyStatuses;
        public int ControlProtectionRemainingTicks { get; }
        public int ControlResistanceApplications { get; }
        public int ControlResistanceRemainingTicks { get; }

        private static readonly ReadOnlyCollection<StatusInstance> EmptyStatuses = new ReadOnlyCollection<StatusInstance>(Array.Empty<StatusInstance>());

        public StatusComponent WithStatuses(IReadOnlyList<StatusInstance> statuses)
        {
            return new StatusComponent(
                statuses,
                ControlProtectionRemainingTicks,
                ControlResistanceApplications,
                ControlResistanceRemainingTicks);
        }

        public StatusComponent WithControlState(
            int controlProtectionRemainingTicks,
            int controlResistanceApplications,
            int controlResistanceRemainingTicks)
        {
            return new StatusComponent(
                Statuses,
                controlProtectionRemainingTicks,
                controlResistanceApplications,
                controlResistanceRemainingTicks);
        }
    }
}
